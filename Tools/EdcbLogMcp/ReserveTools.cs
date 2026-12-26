using EpgTimer;
using Microsoft.Data.SqlClient;
using ModelContextProtocol.Server;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace EdcbLogMcp
{
    /// <summary>
    /// 番組を予約する。検索ログの番組と、番組表の番組(ProgramTools)とで、同じ処理を使う。
    /// </summary>
    [McpServerToolType]
    public sealed class ReserveTools
    {
        readonly EdcbDb _db;
        readonly SrvConnection _srv;

        public ReserveTools(EdcbDb db, SrvConnection srv)
        {
            _db = db;
            _srv = srv;
        }

        [McpServerTool(Name = "search_log_reserve", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("検索ログの番組を、EpgTimerSrv に予約する。" +
                     "「予約して」と頼まれた時だけ使う。apply=false(既定)は、予約せずに、予約する番組と録画プリセットを返す。apply=true で予約する。" +
                     "予約の前に、サーバーの現在の番組情報と照合し、番組名が違う、放送が終わっている、予約済みの場合は、追加しない。" +
                     "結果の warning があれば、必ず利用者に伝える(チューナー不足で録画できない等)。affected があれば、この予約のためにチューナーが足りなくなった、ほかの予約なので、必ず伝え、どちらを録画するかを尋ねる。")]
        public async Task<string> SearchLogReserve(
            [Description("検索結果のID(search_log_results の id)")] long resultId,
            [Description("true で予約する。既定 false は内容の確認だけ")] bool apply = false,
            [Description("録画プリセットの番号(既定0=デフォルト)。使える番号は結果の presets")] int presetId = 0,
            [Description("true で「無効」の予約として登録する(予約一覧に載るが、録画されない)。「無効で」「無効登録」と頼まれた時だけ。既定 false")] bool disabled = false,
            CancellationToken ct = default)
        {
            try
            {
                var rows = await _db.QueryAsync(
                    "SELECT eei.original_network_id, eei.transport_stream_id, eei.service_id, eei.event_id, eei.ShortInfo_event_name " +
                    "FROM searchLogResult slr INNER JOIN EpgEventInfo eei ON slr.epgEventInfoID = eei.ID WHERE slr.ID = @id",
                    r => new { Ids = EventIds.Read(r, 0), Title = r.IsDBNull(4) ? string.Empty : r.GetString(4) },
                    ct, new SqlParameter("@id", SqlDbType.BigInt) { Value = resultId }).ConfigureAwait(false);
                if (rows.Count == 0) { return Out.Error("ID " + resultId + " の検索結果はありません。"); }

                var target = rows[0];
                var id = new ProgramId((ushort)target.Ids.OriginalNetworkId, (ushort)target.Ids.TransportStreamId, (ushort)target.Ids.ServiceId, (ushort)target.Ids.EventId);
                return Reserve(_srv.Create(), id, target.Title, apply, presetId, disabled);
            }
            catch (Exception ex)
            {
                return Out.Error(ex.Message);
            }
        }

        /// <summary>
        /// 番組を予約する。apply=false なら、予約する内容を返すだけ。
        /// イベントIDは使い回されるので、サーバーの現在の番組名が title と同じ時だけ予約する。
        /// </summary>
        internal static string Reserve(CtrlCmdUtil cmd, ProgramId id, string title, bool apply, int presetId, bool disabled)
        {
            var info = new EpgEventInfo();
            ErrCode err = cmd.SendGetPgInfo(id.Key, ref info);
            if (err != ErrCode.CMD_SUCCESS)
            {
                return Out.Error("サーバーの番組表に、この番組がありません(" + err + ")。番組表が更新されたか、サーバーに接続できません。");
            }
            string currentTitle = info.ShortInfo == null ? string.Empty : info.ShortInfo.event_name;
            if (!IsSameTitle(currentTitle, title))
            {
                return Out.Error("サーバーの番組表では、同じIDの番組名が違います。指定: 「" + title + "」 / 現在: 「" + currentTitle + "」。予約していません。");
            }
            if (info.StartTimeFlag == 0) { return Out.Error("開始時刻が未定の番組は、予約できません。"); }
            uint duration = info.DurationFlag == 0 ? 300 : info.durationSec;
            if (info.start_time.AddSeconds(duration) < DateTime.Now) { return Out.Error("放送が終わっています。予約していません。"); }

            var presets = SrvConnection.LoadRecPresets(cmd);
            if (!presets.TryGetValue(presetId, out var preset))
            {
                return Out.Error("録画プリセット " + presetId + " はありません。使える番号: " +
                                 string.Join("、", presets.Select(p => p.Key + "=" + p.Value.Name)));
            }

            var services = new List<EpgServiceInfo>();
            string station = string.Empty;
            if (cmd.SendEnumService(ref services) == ErrCode.CMD_SUCCESS)
            {
                station = services.Where(s => s.ONID == id.Onid && s.TSID == id.Tsid && s.SID == id.Sid)
                                  .Select(s => s.service_name).FirstOrDefault() ?? string.Empty;
            }

            var program = new
            {
                title = currentTitle,
                start = Out.Time(info.start_time),
                durationMinutes = duration / 60,
                station,
            };
            if (disabled) { preset.Data.IsEnable = false; }
            var presetList = presets.Select(p => new { id = p.Key, name = p.Value.Name }).ToList();

            // サブチャンネルなどで同時に放送される同じ番組の予約も、予約済みとみなす
            List<ReserveData> before = ReserveListTools.EnumReserve(cmd);
            ReserveData existing = FindReserve(before, new[] { id.Key }.Concat(ReserveListTools.SharedEventKeys(info)));
            if (existing != null)
            {
                return Out.Json(new { reserved = false, alreadyReserved = true, program, reserve = Describe(existing), warning = Warning(existing) });
            }
            if (!apply)
            {
                return Out.Json(new { reserved = false, apply, program, preset = new { id = presetId, name = preset.Name, recSetting = Settings(preset.Data) }, presets = presetList });
            }

            var reserve = new ReserveData
            {
                Title = currentTitle,
                StartTime = info.start_time,
                StartTimeEpg = info.start_time,
                DurationSecond = duration,
                StationName = station,
                OriginalNetworkID = id.Onid,
                TransportStreamID = id.Tsid,
                ServiceID = id.Sid,
                EventID = id.Eid,
                RecSetting = preset.Data,
            };
            err = cmd.SendAddReserve(new List<ReserveData> { reserve });
            if (err != ErrCode.CMD_SUCCESS) { return Out.Error("予約の追加に失敗しました: " + err); }

            List<ReserveData> after = ReserveListTools.EnumReserve(cmd);
            ReserveData added = FindReserve(after, new[] { id.Key });
            if (added == null) { return Out.Error("予約の追加は受け付けられましたが、予約一覧に見つかりません。EpgTimer で確認してください。"); }
            return Out.Json(new { reserved = true, program, preset = new { id = presetId, name = preset.Name }, reserve = Describe(added), warning = disabled && !added.RecSetting.IsEnable ? null : Warning(added), affected = Affected(before, after, added.ReserveID) });
        }

        /// <summary>[字] [再] などの記号と空白の違いは無視して、番組名を比べる。[前] [後] や [1] は、別の番組の印なので、残して比べる</summary>
        internal static bool IsSameTitle(string a, string b)
        {
            static string Normalize(string title) { return Regex.Replace(title ?? string.Empty, @"\[[^\]前後上中下0-9][^\]]{0,3}\]|\s", string.Empty); }
            return Normalize(a) == Normalize(b);
        }

        static ReserveData FindReserve(List<ReserveData> list, IEnumerable<ulong> keys)
        {
            return keys.Select(k => list.FirstOrDefault(r => ReserveListTools.EventKey(r) == k)).FirstOrDefault(r => r != null);
        }

        static object Describe(ReserveData r)
        {
            return new { reserveId = r.ReserveID, start = Out.Time(r.StartTime), station = r.StationName, recSetting = Settings(r.RecSetting) };
        }

        static readonly string[] RecModeNames = { "全サービス", "指定サービスのみ", "全サービス(デコード処理なし)", "指定サービスのみ(デコード処理なし)", "視聴" };

        /// <summary>録画設定の全項目</summary>
        internal static object Settings(RecSettingData s)
        {
            return new
            {
                enabled = s.IsEnable,
                recMode = s.RecMode < RecModeNames.Length ? RecModeNames[s.RecMode] : s.RecMode.ToString(),
                priority = s.Priority,
                eventRelayFollow = s.TuijyuuFlag != 0,
                pittari = s.PittariFlag != 0,
                serviceMode = s.ServiceMode,
                margin = s.UseMargineFlag == 0 ? (object)"サーバーの既定値" : new { startSeconds = s.StartMargine, endSeconds = s.EndMargine },
                continueRec = s.ContinueRecFlag != 0,
                partialRec = s.PartialRecFlag,
                tunerId = s.TunerID == 0 ? "自動" : s.TunerID.ToString("X8"),
                suspendMode = s.SuspendMode,
                reboot = s.RebootFlag != 0,
                batFile = s.BatFilePath,
                recTag = s.RecTag,
                folders = s.RecFolderList.Select(f => new { folder = f.RecFolder, writePlugIn = f.WritePlugIn, recNamePlugIn = f.RecNamePlugIn }),
            };
        }

        /// <summary>
        /// 予約の追加や、有効に戻したことで、チューナーが足りなくなった、ほかの予約。無ければ null。
        /// 重なった時に、後から入れた予約が優先されて、前からある予約が録画できなくなることがあるため。
        /// </summary>
        internal static object Affected(List<ReserveData> before, List<ReserveData> after, uint changedId)
        {
            Dictionary<uint, byte> old = before.ToDictionary(r => r.ReserveID, r => r.OverlapMode);
            var list = after
                .Where(r => r.ReserveID != changedId && r.RecSetting.IsEnable && old.TryGetValue(r.ReserveID, out byte mode) && mode < r.OverlapMode)
                .Select(r => new { id = r.ReserveID, start = Out.Time(r.StartTime), title = r.Title, station = r.StationName, warning = Warning(r) }).ToList();
            return list.Count == 0 ? null : list;
        }

        internal static string Warning(ReserveData r)
        {
            if (!r.RecSetting.IsEnable) { return "この予約は「無効」なので、録画されません。"; }
            if (r.OverlapMode == 2) { return "チューナーが足りないため、録画できません。"; }
            if (r.OverlapMode == 1) { return "チューナーが足りず、他の予約と重なる部分が録画できません(一部だけの録画になります)。"; }
            return null;
        }
    }
}
