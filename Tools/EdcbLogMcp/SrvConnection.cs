using EpgTimer;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace EdcbLogMcp
{
    /// <summary>
    /// EpgTimerSrv への接続(CtrlCmd)。通信の本体は EpgTimer と同じ CtrlCmd.cs。
    ///
    /// 接続先は EpgTimer と同じ:
    ///  ・EpgTimer.exe.xml と同じフォルダに EpgTimerSrv.exe があれば、このPCのサーバー(名前付きパイプ)
    ///  ・無ければ、EpgTimer.exe.xml の NWServerIP / NWServerPort(TCP)
    /// </summary>
    public sealed class SrvConnection
    {
        /// <summary>接続して CtrlCmdUtil を返す。接続先が決められない時は例外。</summary>
        public CtrlCmdUtil Create()
        {
            string xmlPath = Environment.GetEnvironmentVariable("EDCB_EPGTIMER_XML");
            if (string.IsNullOrWhiteSpace(xmlPath))
            {
                throw new InvalidOperationException("EpgTimerSrv につなぐには、環境変数 EDCB_EPGTIMER_XML(EpgTimer.exe.xml のパス)が必要です。");
            }

            var cmd = new CtrlCmdUtil();
            if (File.Exists(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(xmlPath)), "EpgTimerSrv.exe")))
            {
                return cmd;
            }

            XDocument doc = XDocument.Load(xmlPath);
            string host = doc.Descendants("NWServerIP").Select(e => e.Value).FirstOrDefault();
            string portText = doc.Descendants("NWServerPort").Select(e => e.Value).FirstOrDefault();
            if (string.IsNullOrWhiteSpace(host) || !uint.TryParse(portText, out uint port))
            {
                throw new InvalidOperationException("EpgTimer.exe.xml に、EpgTimerSrv の接続先(NWServerIP / NWServerPort)がありません。");
            }

            // IPv4の名前解決を優先する(EpgTimerと同じ)
            IPAddress address = Dns.GetHostAddresses(host)
                .OrderBy(a => a.AddressFamily != AddressFamily.InterNetwork).First();
            cmd.SetSendMode(true);
            cmd.SetNWSetting(address, port);
            return cmd;
        }

        /// <summary>サーバーのチャンネル一覧(ChSet5.txt)の1件。IsSearchTarget は、EpgTimer の番組検索で、最初から選ばれている放送局</summary>
        public sealed record Channel(long ServiceKey, string Name, string Network, bool IsSearchTarget);

        /// <summary>サーバーのチャンネル一覧を読む(EpgTimer の ChSet5 と同じ内容)</summary>
        public static List<Channel> LoadChannels(CtrlCmdUtil cmd)
        {
            ErrCode err = cmd.SendFileCopy("ChSet5.txt", out byte[] bytes);
            if (err != ErrCode.CMD_SUCCESS || bytes == null)
            {
                throw new InvalidOperationException("EpgTimerSrv から、チャンネル一覧(ChSet5.txt)を読めませんでした: " + err);
            }
            var list = new List<Channel>();
            foreach (string line in Decode(bytes).Split('\n'))
            {
                string[] f = line.TrimEnd('\r').Split('\t');
                if (line.StartsWith(';') || f.Length < 9) { continue; }
                if (!ushort.TryParse(f[2], out ushort onid) || !ushort.TryParse(f[3], out ushort tsid) || !ushort.TryParse(f[4], out ushort sid)) { continue; }
                long key = (long)onid << 32 | (long)tsid << 16 | sid;
                list.Add(new Channel(key, f[0], NetworkName(key), f[8] != "0"));
            }
            return list;
        }

        /// <summary>
        /// サーバーのチャンネル一覧を読む。つながらなければ null で、error に理由。
        /// 検索ログ(SQL Server)のように、サーバーが無くても読める一覧に、放送局の名前を付けるため。長くは待たない。
        /// </summary>
        public List<Channel> TryLoadChannels(out string error)
        {
            try
            {
                // CtrlCmdUtil には、TCP の接続を待つ時間の設定が無いので(応答が無いと約20秒)、待つ側で打ち切る
                Task<List<Channel>> task = Task.Run(() => LoadChannels(Create()));
                if (Task.WaitAny(new Task[] { task }, 3000) < 0) { throw new TimeoutException("EpgTimerSrv から応答がありません。"); }
                List<Channel> channels = task.GetAwaiter().GetResult();
                error = null;
                return channels;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        /// <summary>放送の種類(EpgTimer の ChSet5 の IsDttv / IsBS / IsCS と同じ区別)</summary>
        public static string NetworkName(long serviceKey)
        {
            long onid = serviceKey >> 32;
            return 0x7880 <= onid && onid <= 0x7FE8 ? "地デジ" : onid == 4 ? "BS" : onid == 6 || onid == 7 ? "CS" : "その他";
        }

        /// <summary>録画の開始マージンの、サーバーの既定値(秒)</summary>
        public static int LoadStartMargin(CtrlCmdUtil cmd)
        {
            return LoadIni(cmd).TryGetValue("SET", out var set) && set.TryGetValue("StartMargin", out string text) && int.TryParse(text, out int value) ? value : 5;
        }

        /// <summary>
        /// サーバーの正規表現で、後読みを使えるか。使えるのは、VBScript ではなく SRELL を使うサーバーだけ。
        /// サーバーは、どちらを使っているかを UseVBScriptRegExp で返す(返さないサーバーは、VBScript を使う古いもの)。
        /// </summary>
        public static bool SupportsLookbehind(CtrlCmdUtil cmd)
        {
            return LoadIni(cmd).TryGetValue("SET", out var set) && set.TryGetValue("UseVBScriptRegExp", out string text) && text == "0";
        }

        static Dictionary<string, Dictionary<string, string>> LoadIni(CtrlCmdUtil cmd)
        {
            var files = new List<FileData>();
            ErrCode err = cmd.SendFileCopy2(new List<string> { "EpgTimerSrv.ini" }, ref files);
            if (err != ErrCode.CMD_SUCCESS || files.Count == 0 || files[0].Data == null)
            {
                throw new InvalidOperationException("EpgTimerSrv から、設定(EpgTimerSrv.ini)を読めませんでした: " + err);
            }
            return ParseIni(Decode(files[0].Data));
        }

        /// <summary>サーバーの EpgTimerSrv.ini から、録画プリセットを読む(EpgTimer の RecPresetItem と同じ内容)</summary>
        public static Dictionary<int, (string Name, RecSettingData Data)> LoadRecPresets(CtrlCmdUtil cmd)
        {
            var ini = LoadIni(cmd);

            string Get(string section, string key, string def)
            {
                return ini.TryGetValue(section, out var keys) && keys.TryGetValue(key, out string v) ? v : def;
            }
            int GetInt(string section, string key, int def)
            {
                return int.TryParse(Get(section, key, ""), out int v) ? v : def;
            }
            List<RecFileSetInfo> Folders(string section)
            {
                var list = new List<RecFileSetInfo>();
                int count = GetInt(section, "Count", 0);
                for (int i = 0; i < count; i++)
                {
                    string folder = Get(section, i.ToString(), "").Trim(' ');
                    if (folder != "\\") { folder = folder.TrimEnd('\\'); }
                    if (folder.EndsWith(':')) { folder += "\\"; }
                    list.Add(new RecFileSetInfo
                    {
                        RecFolder = folder,
                        WritePlugIn = Get(section, "WritePlugIn" + i, "Write_Default.dll"),
                        RecNamePlugIn = Get(section, "RecNamePlugIn" + i, ""),
                    });
                }
                return list;
            }

            var ids = new List<int> { 0 };
            foreach (string s in Get("SET", "PresetID", "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                if (int.TryParse(s, out int id) && !ids.Contains(id)) { ids.Add(id); }
            }

            var presets = new Dictionary<int, (string, RecSettingData)>();
            // 番号は、EpgTimer と同じく、並び順に 0 から振り直す
            for (int n = 0; n < ids.Count; n++)
            {
                string suffix = ids[n] == 0 ? "" : ids[n].ToString();
                string def = "REC_DEF" + suffix;
                var data = new RecSettingData();
                data.RecMode = (byte)GetInt(def, "RecMode", 1);
                data.IsEnable = data.RecMode / 5 % 2 == 0;
                if (!data.IsEnable) { data.RecMode = (byte)(GetInt(def, "NoRecMode", 1) % 5); }
                data.Priority = (byte)GetInt(def, "Priority", 2);
                data.TuijyuuFlag = (byte)GetInt(def, "TuijyuuFlag", 1);
                data.ServiceMode = (uint)GetInt(def, "ServiceMode", 16);
                data.PittariFlag = (byte)GetInt(def, "PittariFlag", 0);
                data.UnPackBatFilePath(Get(def, "BatFilePath", ""));
                data.RecFolderList = Folders("REC_DEF_FOLDER" + suffix);
                data.PartialRecFolder = Folders("REC_DEF_FOLDER_1SEG" + suffix);
                data.SuspendMode = (byte)GetInt(def, "SuspendMode", 0);
                data.RebootFlag = (byte)GetInt(def, "RebootFlag", 0);
                data.UseMargineFlag = (byte)GetInt(def, "UseMargineFlag", 0);
                data.StartMargine = GetInt(def, "StartMargine", 5);
                data.EndMargine = GetInt(def, "EndMargine", 2);
                data.ContinueRecFlag = (byte)GetInt(def, "ContinueRec", 0);
                data.PartialRecFlag = (byte)GetInt(def, "PartialRec", 0);
                data.TunerID = (uint)GetInt(def, "TunerID", 0);
                presets[n] = (Get(def, "SetName", n == 0 ? "デフォルト" : ""), data);
            }
            return presets;
        }

        static string Decode(byte[] bytes)
        {
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) { return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2); }
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) { return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3); }
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(932).GetString(bytes);
        }

        static Dictionary<string, Dictionary<string, string>> ParseIni(string text)
        {
            var ini = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> section = null;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == ';') { continue; }
                if (line[0] == '[' && line[^1] == ']')
                {
                    string name = line[1..^1];
                    if (!ini.TryGetValue(name, out section)) { ini[name] = section = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); }
                    continue;
                }
                int eq = line.IndexOf('=');
                if (section == null || eq <= 0) { continue; }
                string key = line[..eq].Trim();
                string value = line[(eq + 1)..].Trim();
                // Windows の INI と同じく、値全体を囲む引用符は外し、同じキーは最初のものを使う
                if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[^1] == value[0]) { value = value[1..^1]; }
                section.TryAdd(key, value);
            }
            return ini;
        }
    }
}
