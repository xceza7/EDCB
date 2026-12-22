using EpgTimer.Common;
using Microsoft.Data.SqlClient;
using ModelContextProtocol.Server;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace EdcbLogMcp
{
    /// <summary>
    /// 「検索ログ」の「番組名を録画ログ検索」ボタンと同じ判定を、書き込まずに行う。
    /// 手順は EpgTimer の DB_SearchLog.searchTitleByRecLog と同じ: 録画ログの番組名と、
    /// 表記ゆれを吸収した照合(TitleMatcher)をする。
    /// </summary>
    [McpServerToolType]
    public sealed class RecordedCheckTools
    {
        const int MaxLimit = 200;
        readonly EdcbDb _db;
        readonly RecLogIndex _index;

        public RecordedCheckTools(EdcbDb db, RecLogIndex index)
        {
            _db = db;
            _index = index;
        }

        sealed class Target
        {
            public long Id;
            public DateTime Start;
            public string Title;
            public int[] Genre;
        }

        sealed class Found
        {
            public long RecLogId;
            public int Status;
            public DateTime Start;
            public string Title;
        }

        [McpServerTool(Name = "search_log_check_recorded", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("1つの検索ログについて、EpgTimerの「番組名を録画ログ検索」ボタンと同じ判定をして、結果を返す(何も書き込まないので、" +
                     "検索ログの状態列は変わらない)。「録画済みを除いて」「録画済みか確認して」と頼まれた時は、このツールを使う。" +
                     "判定の対象は、ボタンと同じく、未チェックで状態が「記録なし(NONE)」の番組だけ。状態が付くと、録画ログに同じ番組がある。" +
                     "ただし、状態が「予約済み」「録画異常」「無効登録」「不明」のものは、録画できているとは限らない。" +
                     "既定では、放送が終わっていない番組だけを対象にする。")]
        public async Task<string> SearchLogCheckRecorded(
            [Description("検索ログのID(search_log_list の id)")] long searchLogId,
            [Description("返す番組。found=状態が付くものだけ(既定)、notFound=記録なしのままのものだけ、all=全て")] string show = "found",
            [Description("対象にする番組。notEnded=放送が終わっていない番組だけ(既定)、ended=放送が終わった番組だけ(頼まれた時だけ)、all=全て")] string broadcast = null,
            [Description("件数(1〜200、既定100)")] int limit = 100,
            [Description("読み飛ばす件数(既定0)")] int offset = 0,
            CancellationToken ct = default)
        {
            try
            {
                limit = Out.Clamp(limit, 1, MaxLimit);
                offset = Math.Max(0, offset);
                string show1 = (show ?? "").Trim().ToLowerInvariant();
                if (show1.Length == 0) { show1 = "found"; }
                if (show1 != "found" && show1 != "notfound" && show1 != "all")
                {
                    return Out.Error("show は found / notFound / all のどれかで指定してください: " + show);
                }
                SearchLogTools.ParseBroadcast(broadcast, out string broadcastFilter, out string scope, out string broadcastError);
                if (broadcastError != null) { return Out.Error(broadcastError); }

                List<Target> targets = await _db.QueryAsync(
                    "SELECT slr.ID, eei.start_time, eei.ShortInfo_event_name, eei.ContentInfo " +
                    "FROM searchLogResult slr INNER JOIN EpgEventInfo eei ON slr.epgEventInfoID = eei.ID " +
                    "WHERE slr.searchLogID = @logId AND slr.confirmed = 0 AND slr.recodeStatus = 0" +
                    (broadcastFilter == null ? "" : " AND " + broadcastFilter) +
                    " ORDER BY eei.start_time, slr.ID",
                    r => new Target
                    {
                        Id = Convert.ToInt64(r.GetValue(0)),
                        Start = r.GetDateTime(1),
                        Title = r.IsDBNull(2) ? string.Empty : r.GetString(2),
                        Genre = Genre.ParseLevel1(r.GetValue(3)),
                    }, ct,
                    new SqlParameter("@logId", SqlDbType.BigInt) { Value = searchLogId },
                    SearchLogTools.NowParameter()).ConfigureAwait(false);

                var found = new Dictionary<long, Found>();
                List<RecEntry> index = null;
                foreach (Target target in targets)
                {
                    TitleKey key = TitleMatcher.Parse(target.Title);
                    if (!key.IsComparable) { continue; }
                    if (index == null) { index = await _index.GetAsync(ct, reload: true).ConfigureAwait(false); }
                    // EpgTimer の TitleMatcher.FindSame と同じ条件(TitleIndex.cs)
                    RecEntry e = index.FirstOrDefault(x =>
                        (x.Status & (int)Status.SearchLogTargets) != 0 &&
                        Genre.IsMatch(target.Genre, x.Genre) &&
                        TitleMatcher.IsSame(key, x.Key));
                    if (e != null)
                    {
                        found[target.Id] = new Found { RecLogId = e.Id, Status = e.Status, Start = e.Start, Title = e.Title };
                    }
                }

                var countsByStatus = new SortedDictionary<string, int>();
                foreach (Found f in found.Values)
                {
                    string name = Status.Name(f.Status);
                    countsByStatus[name] = (countsByStatus.TryGetValue(name, out int v) ? v : 0) + 1;
                }

                List<Target> listed = targets.Where(t => show1 == "all" || (show1 == "found" ? found.ContainsKey(t.Id) : !found.ContainsKey(t.Id))).ToList();
                var rows = listed.Skip(offset).Take(limit).Select(t =>
                {
                    found.TryGetValue(t.Id, out Found f);
                    return new
                    {
                        id = t.Id,
                        start = Out.Time(t.Start),
                        title = t.Title,
                        status = f == null ? "NONE" : Status.Name(f.Status),
                        noGenre = t.Genre.Length == 0 ? true : (bool?)null,
                        recLog = f == null ? null : new { id = f.RecLogId, start = Out.Time(f.Start), title = f.Title },
                    };
                }).ToList();

                return Out.Json(new
                {
                    searchLogId,
                    scope,
                    judged = targets.Count,
                    found = found.Count,
                    notFound = targets.Count - found.Count,
                    noGenre = targets.Count(t => t.Genre.Length == 0),
                    foundByStatus = countsByStatus,
                    show = show1 == "notfound" ? "notFound" : show1,
                    total = listed.Count,
                    offset,
                    count = rows.Count,
                    results = rows,
                });
            }
            catch (Exception ex)
            {
                return Out.Error(ex.Message);
            }
        }
    }
}
