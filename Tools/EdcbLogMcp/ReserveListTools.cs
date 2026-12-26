using EpgTimer;
using EpgTimer.Common;
using ModelContextProtocol.Server;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace EdcbLogMcp
{
    /// <summary>
    /// EpgTimerSrv の予約一覧と、自動予約登録の一覧を読む(何も変更しない)。
    /// </summary>
    [McpServerToolType]
    public sealed class ReserveListTools
    {
        const int MaxServices = 20;
        const int Recorded = (int)(RecStatus.録画完了 | RecStatus.視聴済み);
        const string DayNames = "日月火水木金土";

        readonly RecLogIndex _index;
        readonly SrvConnection _srv;

        public ReserveListTools(RecLogIndex index, SrvConnection srv)
        {
            _index = index;
            _srv = srv;
        }

        [McpServerTool(Name = "reserve_list", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("EpgTimerSrv の予約一覧(これから録画する番組)を、開始時刻の順に返す。読むだけで、何も変更しない。" +
                     "warning があれば利用者に伝える(チューナー不足で録画できない等)。" +
                     "「録画できない予約は?」と聞かれた時は show=warning、「予約のうち録画済みのものは?」と聞かれた時は show=recorded にする。recorded が付いた番組は、録画ログに録画済みの同じ番組がある。" +
                     "ただし recorded.episodeUnknown=true は、予約の番組名に話数も副題も無く、番組の説明も違うので、どの回か分からないもの。連続番組なら別の回のことが多いので、「録画済み」とは言わず、別の回かもしれないと伝える。" +
                     "kind が「キーワード予約」の予約は、消しても条件に合う限りサーバーが作り直すので、録画しないなら「無効」にするよう案内する。")]
        public async Task<string> ReserveList(
            [Description("返す予約。all=全て(既定)、warning=警告のあるもの(チューナー不足など)だけ、recorded=録画済みの同じ番組があるものだけ(checkRecorded=true とみなす)、disabled=無効のものだけ")] string show = "all",
            [Description(ProgramFilter.TitleDescription)] string title = null,
            [Description(ProgramFilter.StationDescription)] string station = null,
            [Description(ProgramFilter.NetworkDescription)] string network = null,
            [Description(ProgramFilter.GenreDescription)] int[] genre = null,
            [Description(TimeFilter.FromDescription)] string from = null,
            [Description(TimeFilter.ToDescription)] string to = null,
            [Description(TimeFilter.DaysDescription)] string days = null,
            [Description(TimeFilter.TimeDescription)] string time = null,
            [Description("true で、同じ番組が録画済み(録画完了・視聴済み)かを、録画ログと照合する。既定 false")] bool checkRecorded = false,
            [Description("true で、録画設定(優先度、マージン、録画フォルダ、録画後の動作など)も返す。既定 false")] bool includeSettings = false,
            [Description(Out.LimitDescription)] int limit = Out.DefaultLimit,
            [Description(Out.OffsetDescription)] int offset = 0,
            CancellationToken ct = default)
        {
            try
            {
                limit = Out.Clamp(limit, 1, Out.MaxLimit);
                offset = Math.Max(0, offset);

                show = string.IsNullOrWhiteSpace(show) ? "all" : show.Trim().ToLowerInvariant();
                if (!new[] { "all", "warning", "recorded", "disabled" }.Contains(show))
                {
                    return Out.Error("show は all / warning / recorded / disabled のどれかで指定してください: " + show);
                }

                CtrlCmdUtil cmd = _srv.Create();
                List<ReserveData> reserves = EnumReserve(cmd);

                ProgramFilter filter = ProgramFilter.Create(title, station, network, genre, from, to, days, time, () => SrvConnection.LoadChannels(cmd));

                // 予約には無い、ジャンルと番組の説明は、必要な時だけサーバーの番組情報から取る
                Dictionary<ulong, EpgEventInfo> events = checkRecorded || show == "recorded" || filter.UsesGenre ? LoadEvents(cmd, reserves) : null;
                EpgEventInfo Info(ReserveData r) { return IsEpgReserve(r) && events != null && events.TryGetValue(EventKey(r), out EpgEventInfo e) ? e : null; }
                int[] GenreOf(ReserveData r) { return Genre.Level1(Info(r)?.ContentInfo?.nibbleList); }

                Dictionary<uint, (RecEntry Entry, bool EpisodeUnknown)> recorded = null;
                if (checkRecorded || show == "recorded") { recorded = await FindRecordedAsync(reserves, Info, ct).ConfigureAwait(false); }

                // 無効の予約は、録画しないものなので、警告とはみなさない
                bool HasWarning(ReserveData r) { return r.RecSetting.IsEnable && ReserveTools.Warning(r) != null; }
                List<ReserveData> listed = reserves.Where(r =>
                    (show == "all" || (show == "warning" ? HasWarning(r) : show == "disabled" ? !r.RecSetting.IsEnable : recorded.ContainsKey(r.ReserveID))) &&
                    filter.IsMatch(r.Title, r.StartTime, ServiceKeyOf(r), () => GenreOf(r))).ToList();
                var rows = listed.Skip(offset).Take(limit).Select(r =>
                {
                    (RecEntry Entry, bool EpisodeUnknown) found = default;
                    recorded?.TryGetValue(r.ReserveID, out found);
                    return new
                    {
                        id = r.ReserveID,
                        start = Out.Time(r.StartTime),
                        durationMinutes = r.DurationSecond / 60,
                        title = r.Title,
                        station = r.StationName,
                        enabled = r.RecSetting.IsEnable,
                        kind = Kind(r),
                        matchedKeyword = MatchedKeyword(r),
                        warning = r.RecSetting.IsEnable ? ReserveTools.Warning(r) : null,
                        recorded = DescribeRecorded(found),
                        recSetting = includeSettings ? ReserveTools.Settings(r.RecSetting) : null,
                    };
                }).ToList();

                object breakdown = null;
                if (Breakdown.IsNeeded(listed.Count, offset, rows.Count))
                {
                    // 番組情報を読めなければ、ジャンルの内訳だけを省く
                    if (events == null) { try { events = LoadEvents(cmd, reserves); } catch (InvalidOperationException) { } }
                    breakdown = Breakdown.Of(listed.Select(r => ((DateTime?)r.StartTime, ServiceKeyOf(r), GenreOf(r))).ToList());
                }

                return Out.Json(new
                {
                    reserveCount = reserves.Count,
                    disabledCount = reserves.Count(r => !r.RecSetting.IsEnable),
                    warningCount = reserves.Count(HasWarning),
                    recordedCount = recorded?.Count,
                    show,
                    total = listed.Count,
                    offset,
                    count = rows.Count,
                    nextOffset = Out.NextOffset(listed.Count, offset, rows.Count),
                    breakdown,
                    reserves = rows,
                });
            }
            catch (Exception ex)
            {
                return Out.Error(ex.Message);
            }
        }

        [McpServerTool(Name = "auto_add_list", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("EpgTimerSrv の自動予約登録の一覧を返す。読むだけで、追加・変更・削除はできない。" +
                     "keywordRules=キーワード自動予約登録(検索条件に合う番組を、サーバーが自動で予約する)。programRules=プログラム自動予約登録(曜日と時刻を決めて予約する)。" +
                     "matchCount は、条件に合う、放送が終わっていない番組の数。reserves は、条件に合う番組の、今ある予約(手動で入れた予約も含む)。" +
                     "enabled=false の登録は、予約を作らない(matchCount は、有効にした場合の数)。")]
        public Task<string> AutoAddList(
            [Description("登録の検索語・メモ・番組名に含まれる語で絞る。空白で区切ると、全てを含むもの。「|」で区切ると、どれかを含むもの")] string keyword = null,
            [Description("返す登録。all=全て(既定)、enabled=有効のものだけ、disabled=無効のものだけ、noMatch=条件に合う番組が無い(matchCount が 0 の)キーワード自動予約登録だけ")] string show = "all",
            [Description("true で、録画設定(優先度、マージン、録画フォルダ、録画後の動作など)も返す。既定 false")] bool includeSettings = false,
            [Description(Out.LimitDescription)] int limit = Out.DefaultLimit,
            [Description(Out.OffsetDescription)] int offset = 0)
        {
            try
            {
                limit = Out.Clamp(limit, 1, Out.MaxLimit);
                offset = Math.Max(0, offset);

                string[] shows = { "all", "enabled", "disabled", "noMatch" };
                show = string.IsNullOrWhiteSpace(show) ? "all" : shows.FirstOrDefault(s => s.Equals(show.Trim(), StringComparison.OrdinalIgnoreCase));
                if (show == null) { return Task.FromResult(Out.Error("show は " + string.Join(" / ", shows) + " のどれかで指定してください。")); }
                var words = new WordFilter(keyword, "keyword");

                CtrlCmdUtil cmd = _srv.Create();
                var rules = new List<EpgAutoAddData>();
                Check(cmd.SendEnumEpgAutoAdd(ref rules), "キーワード自動予約登録");
                var programRules = new List<ManualAutoAddData>();
                Check(cmd.SendEnumManualAdd(ref programRules), "プログラム自動予約登録");
                int keywordCount = rules.Count, programCount = programRules.Count;
                int disabledCount = rules.Count(r => r.searchInfo.keyDisabledFlag != 0) + programRules.Count(r => r.keyDisabledFlag != 0);

                bool IsShown(byte disabledFlag) { return show == "all" || show == "noMatch" || (disabledFlag == 0) == (show == "enabled"); }
                rules = rules.Where(r => IsShown(r.searchInfo.keyDisabledFlag) && words.IsMatch(r.searchInfo.andKey, r.searchInfo.note)).ToList();
                programRules = programRules.Where(r => show != "noMatch" && IsShown(r.keyDisabledFlag) && words.IsMatch(r.title)).ToList();
                if (show == "noMatch")
                {
                    List<List<EpgEventInfo>> all = Search(cmd, rules);
                    if (all == null) { return Task.FromResult(Out.Error("条件に合う番組を、サーバーで検索できませんでした。少し待ってから、もう一度実行してください。")); }
                    rules = rules.Where((r, i) => all[i].All(IsOver)).ToList();
                }

                List<ReserveData> reserves = EnumReserve(cmd);
                var services = new List<EpgServiceInfo>();
                Check(cmd.SendEnumService(ref services), "サービス一覧");
                Dictionary<long, string> serviceNames = services
                    .GroupBy(s => (long)ServiceKey(s.ONID, s.TSID, s.SID))
                    .ToDictionary(g => g.Key, g => g.First().service_name);

                // 2種類の登録を、キーワード、プログラムの順に並べて、続けて数える
                List<EpgAutoAddData> page = rules.Skip(offset).Take(limit).ToList();
                List<ManualAutoAddData> programPage = programRules.Skip(Math.Max(0, offset - rules.Count)).Take(limit - page.Count).ToList();
                List<List<EpgEventInfo>> hits = Search(cmd, page);
                ILookup<ulong, ReserveData> reserveByEvent = reserves.Where(IsEpgReserve).ToLookup(EventKey);

                var keywordRows = page.Select((rule, i) =>
                {
                    EpgSearchKeyInfo key = rule.searchInfo;
                    return new
                    {
                        id = rule.dataID,
                        enabled = key.keyDisabledFlag == 0,
                        keyword = key.andKey,
                        notKeyword = NullIfEmpty(key.notKey),
                        memo = NullIfEmpty(key.note),
                        regex = TrueOrNull(key.regExpFlag != 0),
                        fuzzy = TrueOrNull(key.aimaiFlag != 0),
                        titleOnly = TrueOrNull(key.titleOnlyFlag != 0),
                        caseSensitive = TrueOrNull(key.caseFlag != 0),
                        serviceCount = key.serviceList.Count,
                        services = key.serviceList.Take(MaxServices).Select(s => ServiceName(s, serviceNames)),
                        genres = NullIfEmpty(key.contentList.Select(Genre.FullName)),
                        excludeGenres = TrueOrNull(key.contentList.Count > 0 && key.notContetFlag != 0),
                        times = NullIfEmpty(key.dateList.Select(TimeRange)),
                        excludeTimes = TrueOrNull(key.dateList.Count > 0 && key.notDateFlag != 0),
                        durationMinutes = key.chkDurationMin == 0 && key.chkDurationMax == 0 ? null : new
                        {
                            min = key.chkDurationMin == 0 ? (int?)null : key.chkDurationMin,
                            max = key.chkDurationMax == 0 ? (int?)null : key.chkDurationMax,
                        },
                        broadcastType = key.freeCAFlag == 1 ? "無料のみ" : key.freeCAFlag == 2 ? "有料のみ" : null,
                        videoAudioFilter = TrueOrNull(key.videoList.Count + key.audioList.Count > 0),
                        // 同じ番組名の録画結果があれば、無効で登録する
                        disableIfRecorded = key.chkRecEnd == 0 ? null : new { withinDays = key.chkRecDay, allServices = key.chkRecNoService != 0 },
                        matchCount = hits == null ? (int?)null : hits[i].Count(e => !IsOver(e)),
                        reserves = hits == null ? null : hits[i].SelectMany(e => reserveByEvent[EventKey(e)]).Distinct().OrderBy(r => r.StartTime).Select(Brief),
                        recSetting = includeSettings ? ReserveTools.Settings(rule.recSetting) : null,
                    };
                }).ToList();

                var programRows = programPage.Select(rule => new
                {
                    id = rule.dataID,
                    enabled = rule.keyDisabledFlag == 0,
                    title = rule.title,
                    station = rule.stationName,
                    days = string.Concat(DayNames.Where((c, day) => (rule.dayOfWeekFlag & 1 << day) != 0)),
                    start = (rule.startTime / 3600).ToString("00") + ":" + (rule.startTime / 60 % 60).ToString("00"),
                    durationMinutes = rule.durationSecond / 60,
                    reserves = reserves.Where(r => IsMadeBy(r, rule)).Select(Brief),
                    recSetting = includeSettings ? ReserveTools.Settings(rule.recSetting) : null,
                }).ToList();

                return Task.FromResult(Out.Json(new
                {
                    total = rules.Count + programRules.Count,
                    keywordCount,
                    programCount,
                    disabledCount,
                    show,
                    offset,
                    count = keywordRows.Count + programRows.Count,
                    nextOffset = Out.NextOffset(rules.Count + programRules.Count, offset, keywordRows.Count + programRows.Count),
                    searchFailed = TrueOrNull(hits == null),
                    keywordRules = keywordRows,
                    programRules = programRows,
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(Out.Error(ex.Message));
            }
        }

        /// <summary>予約の番組の、サーバーの番組情報(キーは EventKey)。番組表に無い番組は、含まれない</summary>
        static Dictionary<ulong, EpgEventInfo> LoadEvents(CtrlCmdUtil cmd, List<ReserveData> reserves)
        {
            var events = new Dictionary<ulong, EpgEventInfo>();
            List<ulong> keys = reserves.Where(IsEpgReserve).Select(EventKey).Distinct().ToList();
            if (keys.Count > 0)
            {
                var list = new List<EpgEventInfo>();
                Check(cmd.SendGetPgInfoList(keys, ref list), "番組情報");
                foreach (EpgEventInfo e in list) { events[EventKey(e)] = e; }
            }
            return events;
        }

        /// <summary>予約の番組と同じ番組が、録画済みかを調べる。あった予約だけを返す(キーは予約ID)。info は、サーバーの番組情報(無ければ null)</summary>
        async Task<Dictionary<uint, (RecEntry Entry, bool EpisodeUnknown)>> FindRecordedAsync(List<ReserveData> reserves, Func<ReserveData, EpgEventInfo> info, CancellationToken ct)
        {
            List<RecEntry> index = await _index.GetAsync(ct, reload: true).ConfigureAwait(false);
            var found = new Dictionary<uint, (RecEntry, bool)>();
            foreach (ReserveData r in reserves)
            {
                (RecEntry Entry, bool EpisodeUnknown) result = FindRecorded(index, r.Title, info(r));
                if (result.Entry != null) { found[r.ReserveID] = result; }
            }
            return found;
        }

        /// <summary>同じ番組の、録画済み(録画完了・視聴済み)の記録を探す。無ければ Entry が null。info は、サーバーの番組情報(無ければ null)</summary>
        internal static (RecEntry Entry, bool EpisodeUnknown) FindRecorded(List<RecEntry> index, string title, EpgEventInfo info)
        {
            int[] genre = Genre.Level1(info?.ContentInfo?.nibbleList);
            // 予約そのものも、録画ログに「予約済み」で載っているので、録画済みの状態だけを対象にする
            TitleKey key = TitleMatcher.Parse(title);
            string description = info?.ShortInfo?.text_char ?? string.Empty;
            RecEntry e = RecordedCheckTools.FindSame(index, key, genre.Length == 0 ? null : genre, description, Recorded);
            if (e == null) { return default; }
            // 番組名に話数も副題も無いと、録画済みのどの回とも一致する。番組の説明まで同じなら、同じ回とみなせる
            bool episodeUnknown = key.Episode == null && key.Subtitle.Length == 0 && !TitleMatcher.IsSameDescription(description, e.Description);
            return (e, episodeUnknown);
        }

        internal static object DescribeRecorded((RecEntry Entry, bool EpisodeUnknown) found)
        {
            RecEntry e = found.Entry;
            return e == null ? null : new
            {
                id = e.Id,
                status = Status.Name(e.Status),
                start = Out.Time(e.Start),
                title = e.Title,
                episodeUnknown = TrueOrNull(found.EpisodeUnknown),
            };
        }

        /// <summary>
        /// 自動予約登録の条件ごとに、当たる番組を探す。EpgTimer と同じく、無効の登録も、有効とみなして探す。
        /// サーバーから条件の数だけ結果が返らなければ null。
        /// </summary>
        internal static List<List<EpgEventInfo>> Search(CtrlCmdUtil cmd, List<EpgAutoAddData> rules)
        {
            var hits = new List<List<EpgEventInfo>>();
            if (rules.Count == 0) { return hits; }
            List<EpgSearchKeyInfo> keys = rules.Select(r => r.searchInfo).DeepClone();
            keys.ForEach(k => k.keyDisabledFlag = 0);
            return cmd.SendSearchPgByKey(keys, ref hits) == ErrCode.CMD_SUCCESS && hits.Count == rules.Count ? hits : null;
        }

        internal static List<ReserveData> EnumReserve(CtrlCmdUtil cmd)
        {
            var list = new List<ReserveData>();
            Check(cmd.SendEnumReserve(ref list), "予約一覧");
            return list.OrderBy(r => r.StartTime).ThenBy(r => r.ReserveID).ToList();
        }

        internal static void Check(ErrCode err, string what)
        {
            if (err != ErrCode.CMD_SUCCESS) { throw new InvalidOperationException("EpgTimerSrv から、" + what + "を読めませんでした: " + err); }
        }

        internal static bool IsEpgReserve(ReserveData r) { return r.EventID != 0xFFFF; }

        /// <summary>EpgTimer の「予約方法」と同じ(ReserveDataEx.cs の ReserveMode)</summary>
        internal static string Kind(ReserveData r)
        {
            bool auto = r.Comment.Length > 0 && !r.Comment.EndsWith('$');
            return IsEpgReserve(r) ? (auto ? "キーワード予約" : "個別予約(EPG)") : (auto ? "プログラム自動予約" : "個別予約(プログラム)");
        }

        /// <summary>キーワード予約のコメント「EPG自動予約(キーワード)」から、当たったキーワードを取り出す</summary>
        static string MatchedKeyword(ReserveData r)
        {
            Match m = Regex.Match(r.Comment, @"^EPG自動予約\(([^)]*)\)");
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>プログラム自動予約登録に当たる予約か(EpgTimer の ManualAutoAddData.CheckPgHit と同じ条件)</summary>
        internal static bool IsMadeBy(ReserveData r, ManualAutoAddData rule)
        {
            return !IsEpgReserve(r) &&
                r.OriginalNetworkID == rule.originalNetworkID && r.TransportStreamID == rule.transportStreamID && r.ServiceID == rule.serviceID &&
                rule.startTime == (uint)r.StartTime.TimeOfDay.TotalSeconds && rule.durationSecond == r.DurationSecond &&
                (rule.dayOfWeekFlag & 1 << (int)r.StartTime.DayOfWeek) != 0;
        }

        /// <summary>放送が終わったか。長さが未定なら5分とみなす(検索ログと同じ)</summary>
        internal static bool IsOver(EpgEventInfo e)
        {
            return e.StartTimeFlag != 0 && e.start_time.AddSeconds(e.DurationFlag == 0 ? 300 : e.durationSec) < DateTime.Now;
        }

        static object Brief(ReserveData r)
        {
            return new { id = r.ReserveID, start = Out.Time(r.StartTime), title = r.Title, enabled = r.RecSetting.IsEnable };
        }

        static string TimeRange(EpgSearchDateInfo d)
        {
            return Day(d.startDayOfWeek) + " " + d.startHour.ToString("00") + ":" + d.startMin.ToString("00") + "〜" +
                   Day(d.endDayOfWeek) + " " + d.endHour.ToString("00") + ":" + d.endMin.ToString("00");
        }

        static string Day(int day) { return DayNames[day % 7].ToString(); }

        static string ServiceName(long key, Dictionary<long, string> names)
        {
            return names.TryGetValue(key, out string name) ? name :
                "不明(" + (key >> 32 & 0xFFFF) + "-" + (key >> 16 & 0xFFFF) + "-" + (key & 0xFFFF) + ")";
        }

        internal static ulong ServiceKey(ushort onid, ushort tsid, ushort sid) { return (ulong)onid << 32 | (ulong)tsid << 16 | sid; }
        static long ServiceKeyOf(ReserveData r) { return (long)ServiceKey(r.OriginalNetworkID, r.TransportStreamID, r.ServiceID); }
        internal static ulong EventKey(ReserveData r) { return ServiceKey(r.OriginalNetworkID, r.TransportStreamID, r.ServiceID) << 16 | r.EventID; }
        internal static ulong EventKey(EpgEventInfo e) { return ServiceKey(e.original_network_id, e.transport_stream_id, e.service_id) << 16 | e.event_id; }

        /// <summary>同じ番組として放送されるイベント(サービス2・3 などの同時放送)のID。無ければ空</summary>
        internal static IEnumerable<ulong> SharedEventKeys(EpgEventInfo e)
        {
            return e.EventGroupInfo == null ? Enumerable.Empty<ulong>() :
                e.EventGroupInfo.eventDataList.Select(d => ServiceKey(d.original_network_id, d.transport_stream_id, d.service_id) << 16 | d.event_id);
        }

        // 指定の無い条件は、JSON に出さない(null の項目は出力されない)
        internal static bool? TrueOrNull(bool value) { return value ? true : (bool?)null; }
        static string NullIfEmpty(string value) { return string.IsNullOrEmpty(value) ? null : value; }
        static List<string> NullIfEmpty(IEnumerable<string> values)
        {
            List<string> list = values.ToList();
            return list.Count == 0 ? null : list;
        }
    }
}

namespace EpgTimer.Common
{
    // 番組の説明の比べ方(空白の扱い、最低の長さ)を、再放送の判定(IsSameRerun)と同じにするため、TitleMatcher の一部として書く
    public static partial class TitleMatcher
    {
        /// <summary>番組の説明が同じか(短すぎる説明では、同じとみなさない)</summary>
        public static bool IsSameDescription(string a, string b)
        {
            string text = normalizeDescription(a);
            return MinDescriptionLength <= text.Length && text == normalizeDescription(b);
        }
    }
}
