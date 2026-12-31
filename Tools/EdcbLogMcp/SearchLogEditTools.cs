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
    /// 今ある検索ログの、検索条件(放送局、キーワード、除外キーワード)を変える。検索ログの追加と削除はしない。
    /// </summary>
    [McpServerToolType]
    public sealed class SearchLogEditTools
    {
        const int MaxPrograms = 10;
        const string StationFormat = "放送局名の一部(全角・半角と空白の違いは無視)か、番号(例: 4-16625-101)。「,」で区切ると、複数";

        readonly EdcbDb _db;
        readonly SrvConnection _srv;

        public SearchLogEditTools(EdcbDb db, SrvConnection srv)
        {
            _db = db;
            _srv = srv;
        }

        [McpServerTool(Name = "search_log_edit", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
        [Description("今ある検索ログ1件の、検索条件(対象の放送局、キーワード、除外キーワード)を変える。指定した項目だけを変え、ほかの条件は変えない。検索ログの追加・削除、Notワードやジャンルの変更はできない(EpgTimer の画面で行う)。" +
                     "「検索条件を変えて」「BSも探すようにして」のように頼まれた時だけ使う。apply=false(既定)は、書き込まずに、変更点(changes)と、当たる番組の増減を返す。それを利用者に見せ、了承を得てから、apply=true で書き込む。" +
                     "放送局名は一部でも当たるので、changes の放送局が、意図したものだけかを必ず確かめる。違う時は、番号で指定し直す。" +
                     "matchCount は、放送が終わっていない番組の数で、Notワードで除く前のもの。" +
                     "書き込んでも、検索結果は、EpgTimer が次に検索するまで変わらない。書き込んだ後は、結果の next を利用者に伝える。")]
        public async Task<string> SearchLogEdit(
            [Description("検索ログのID(search_log_list の id)")] long searchLogId,
            [Description("検索ログの名前(search_log_list の name)。取り違えを防ぐため、違う時は、何もしない")] string name,
            [Description("対象に加える放送局。" + StationFormat)] string addStations = null,
            [Description("対象から外す放送局。" + StationFormat)] string removeStations = null,
            [Description("新しいキーワード(全体を置き換える)。空白で区切ると、全てを含む番組。「|」で区切ると、どれかを含む番組。省略すると変えない")] string keyword = null,
            [Description("新しい除外キーワード(全体を置き換える)。空白で区切ると、どれかを含む番組を除く。空の文字列なら、除外を無くす。省略すると変えない")] string notKeyword = null,
            [Description("true で書き込む。既定 false は内容の確認だけ")] bool apply = false,
            CancellationToken ct = default)
        {
            try
            {
                var found = await _db.QueryAsync(
                    "SELECT sl.name AS logName, k.* FROM searchLog sl INNER JOIN EpgSearchKeyInfo k ON sl.EpgSearchKeyInfoID = k.ID WHERE sl.ID = @logId",
                    r => (Name: r.GetString(0).Trim(), KeyId: Convert.ToInt64(r["ID"]), Key: SearchLogTools.ReadSearchKey(r)),
                    ct, new SqlParameter("@logId", SqlDbType.BigInt) { Value = searchLogId }).ConfigureAwait(false);
                if (found.Count == 0) { return Out.Error("ID " + searchLogId + " の検索ログはありません。"); }
                (string logName, long keyId, EpgSearchKeyInfo before) = found[0];
                if (logName != (name ?? string.Empty).Trim()) { return Out.Error("ID " + searchLogId + " の検索ログの名前は「" + logName + "」です。指定された名前と違うので、何もしませんでした。"); }

                CtrlCmdUtil cmd = _srv.Create();
                List<SrvConnection.Channel> channels = SrvConnection.LoadChannels(cmd);
                Dictionary<long, string> stationNames = SearchLogTools.StationNames(channels);

                // 外す局は、今の対象から選ぶ。チャンネル一覧に無くなった局も、番号で外せる
                List<long> remove = SelectStations(removeStations, before.serviceList.Distinct().Select(s => (s, stationNames.GetValueOrDefault(s))).ToList(), "は、この検索ログの対象に");
                List<long> add = SelectStationsToAdd(addStations, channels);
                if (add.Intersect(remove).Any()) { return Out.Error("addStations と removeStations の両方に当たる放送局があります: " + string.Join("、", Describe(add.Intersect(remove), stationNames))); }
                add = add.Except(before.serviceList).ToList();

                EpgSearchKeyInfo after = before.DeepClone();
                after.serviceList = before.serviceList.Except(remove).Concat(add).ToList();
                if (after.serviceList.Count == 0) { return Out.Error("対象の放送局が無くなります。放送局が無いと、何も見つかりません。"); }

                bool regex = before.regExpFlag != 0;
                if (keyword != null)
                {
                    after.andKey = regex ? keyword.Trim() : ProgramTools.NormalizeOr(keyword);
                    if (after.andKey.Length == 0 && before.andKey.Trim().Length > 0) { return Out.Error("キーワードは、空にできません(全ての番組に当たるようになるため)。"); }
                }
                if (notKeyword != null) { after.notKey = notKeyword.Trim(); }
                if (regex)
                {
                    string regexError = (keyword == null ? null : ProgramTools.CheckRegex(after.andKey)) ?? (notKeyword == null ? null : ProgramTools.CheckRegex(after.notKey));
                    if (regexError != null) { return Out.Error("この検索ログは、キーワードを正規表現とみなします。" + regexError); }
                    if ((ProgramTools.NeedsSrell(after.andKey) || ProgramTools.NeedsSrell(after.notKey)) && !SrvConnection.UsesSrell(cmd)) { return Out.Error(ProgramTools.SrellError); }
                }

                bool keywordChanged = after.andKey != before.andKey;
                bool notKeywordChanged = after.notKey != before.notKey;
                if (!keywordChanged && !notKeywordChanged && add.Count == 0 && remove.Count == 0)
                {
                    return Out.Error("変更点がありません。addStations、removeStations、keyword、notKeyword のどれかで、今と違う条件を指定してください。");
                }

                var hits = new List<List<EpgEventInfo>>();
                ErrCode err = cmd.SendSearchPgByKey(new List<EpgSearchKeyInfo> { before, after }, ref hits);
                if (err == ErrCode.CMD_ERR_BUSY) { return Out.Error("サーバーが、番組表を読み込み中です。少し待ってから、もう一度実行してください。"); }
                ReserveListTools.Check(err, "番組の検索結果");
                if (hits.Count != 2) { return Out.Error("EpgTimerSrv から、番組の検索結果を読めませんでした。"); }
                List<EpgEventInfo> hitsBefore = Upcoming(hits[0]);
                List<EpgEventInfo> hitsAfter = Upcoming(hits[1]);

                if (apply && !await _db.UpdateSearchConditionAsync(searchLogId, keyId, before, after, ct).ConfigureAwait(false))
                {
                    return Out.Error("検索条件が、ほかの操作(EpgTimer の画面など)で変わったので、書き込みませんでした。もう一度、apply=false で確かめてください。");
                }

                return Out.Json(new
                {
                    applied = apply,
                    searchLogId,
                    name = logName,
                    changes = new
                    {
                        addedStations = ReserveListTools.NullIfEmpty(Describe(add, stationNames)),
                        removedStations = ReserveListTools.NullIfEmpty(Describe(remove, stationNames)),
                        keyword = keywordChanged ? new { before = before.andKey, after = after.andKey } : null,
                        notKeyword = notKeywordChanged ? new { before = before.notKey, after = after.notKey } : null,
                    },
                    serviceCount = after.serviceList.Count,
                    matchCount = new { before = hitsBefore.Count, after = hitsAfter.Count },
                    newPrograms = Difference(hitsAfter, hitsBefore, stationNames),
                    lostPrograms = Difference(hitsBefore, hitsAfter, stationNames),
                    next = apply ? "検索結果に反映するには、EpgTimer の検索ログのタブで「全て検索」を押す(番組表が更新された後に、タブを開いた時も反映される)。" : null,
                });
            }
            catch (Exception ex)
            {
                return Out.Error(ex.Message);
            }
        }

        static string[] Split(string text)
        {
            return (text ?? string.Empty).Split(new[] { ',', '、' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        /// <summary>「4-16625-101」の形の番号なら、放送局のキーにする</summary>
        static long? ParseKey(string text)
        {
            Match m = Regex.Match(text, @"^([0-9]{1,5})-([0-9]{1,5})-([0-9]{1,5})$");
            if (!m.Success) { return null; }
            long[] v = Enumerable.Range(1, 3).Select(i => long.Parse(m.Groups[i].Value)).ToArray();
            return v.Any(n => 0xFFFF < n) ? null : v[0] << 32 | v[1] << 16 | v[2];
        }

        /// <summary>候補から、番号か、名前(全体が同じものがあれば、それだけ。無ければ一部)で選ぶ。当たるものが無ければ例外</summary>
        static List<long> SelectStations(string text, List<(long Key, string Name)> candidates, string where)
        {
            var list = new List<long>();
            foreach (string word in Split(text))
            {
                long? key = ParseKey(word);
                string n = Stations.NormalizeName(word);
                List<long> match = candidates.Where(c => key != null ? c.Key == key : Stations.NormalizeName(c.Name) == n).Select(c => c.Key).ToList();
                if (match.Count == 0 && key == null) { match = candidates.Where(c => Stations.NormalizeName(c.Name).Contains(n)).Select(c => c.Key).ToList(); }
                if (match.Count == 0) { throw new InvalidOperationException("放送局「" + word + "」" + where + "ありません。"); }
                list.AddRange(match);
            }
            return list.Distinct().ToList();
        }

        /// <summary>加える局は、EpgTimer の番組検索で最初から選ばれている局を優先する(携帯向けの局などが、名前の一部で混ざらないように)</summary>
        static List<long> SelectStationsToAdd(string text, List<SrvConnection.Channel> channels)
        {
            var all = channels.Select(c => (c.ServiceKey, c.Name)).ToList();
            var targets = channels.Where(c => c.IsSearchTarget).Select(c => (c.ServiceKey, c.Name)).ToList();
            return Split(text).SelectMany(word =>
            {
                try { return SelectStations(word, targets, string.Empty); }
                catch (InvalidOperationException) { return SelectStations(word, all, "は、EpgTimerSrv のチャンネル一覧に"); }
            }).Distinct().ToList();
        }

        /// <summary>同じ名前の局があるので、番号も付ける</summary>
        static IEnumerable<string> Describe(IEnumerable<long> keys, Dictionary<long, string> names)
        {
            return keys.Select(k => names.TryGetValue(k, out string name) ? name + "(" + ReserveListTools.ServiceNumber(k) + ")" : ReserveListTools.ServiceName(k, names));
        }

        static List<EpgEventInfo> Upcoming(List<EpgEventInfo> hits)
        {
            return hits.Where(e => !ReserveListTools.IsOver(e)).ToList();
        }

        /// <summary>list にあって other に無い番組。総数と、早いものから10件</summary>
        static object Difference(List<EpgEventInfo> list, List<EpgEventInfo> other, Dictionary<long, string> stationNames)
        {
            HashSet<ulong> keys = other.Select(ReserveListTools.EventKey).ToHashSet();
            List<EpgEventInfo> diff = list.Where(e => !keys.Contains(ReserveListTools.EventKey(e))).OrderBy(e => e.StartTimeFlag == 0 ? DateTime.MaxValue : e.start_time).ToList();
            return diff.Count == 0 ? null : new
            {
                total = diff.Count,
                programs = diff.Take(MaxPrograms).Select(e => new
                {
                    start = e.StartTimeFlag == 0 ? null : Out.Time(e.start_time),
                    title = e.ShortInfo?.event_name,
                    station = stationNames.GetValueOrDefault((long)ReserveListTools.ServiceKey(e.original_network_id, e.transport_stream_id, e.service_id)),
                }),
            };
        }
    }
}
