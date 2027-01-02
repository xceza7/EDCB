using EpgTimer.DefineClass;
using System;
using System.Collections.Generic;
using System.Linq;

namespace EpgTimer.Common
{
    /// <summary>
    /// 検索ログの「おすすめ番組」。検索ワードが「[おすすめ]」の検索ログでは、番組を言葉で検索する代わりに、
    /// 録画ログと評価から好みを調べて選ぶ（選ぶ処理は Recommender.cs で、AIは使わない）。
    /// 検索ワード以外の条件（ジャンル、放送局、時間帯、Notワードなど）は、ふつうの検索ログと同じように使える。
    /// 1つだけ自動で用意して（DB_SearchLog.pinRecommend）、検索ログ一覧の上に固定する。固定したものは、並び順が0
    /// Recommender.cs はEpgTimerの型に依存しないので、型の変換は、全てここで行う
    /// </summary>
    public static class RecommendSource
    {

        public const string Keyword = "[おすすめ]", LogName = "おすすめ番組";

        public static bool isRecommend(EpgSearchKeyInfo key0)
        {
            return key0 != null && key0.andKey != null && key0.andKey.Trim() == Keyword;
        }

        /// <summary>
        /// 一覧の上に固定する「おすすめ番組」か。並び順は、ほかの検索ログでは1から始まる
        /// </summary>
        public static bool isPinned(SearchLogItem logItem0)
        {
            return logItem0.listOrder == PinnedListOrder && isRecommend(logItem0.epgSearchKeyInfoS);
        }

        public const int PinnedListOrder = 0;

        /// <param name="services0">対象の放送局</param>
        public static SearchLogItem createLogItem(long tabID0, List<long> services0)
        {
            DateTime now1 = DateTime.Now;
            return new SearchLogItem(tabID0)
            {
                name = LogName,
                listOrder = PinnedListOrder,
                lastUpdate = now1,
                epgSearchKeyInfoS = new EpgSearchKeyInfoS() { lastUpdate = now1, andKey = Keyword, serviceList = services0 },
            };
        }

        /// <summary>このEpgTimerで選んだおすすめ。キーはCurrentPgUID()。検索は裏のスレッドで行うので、書き換えずに、丸ごと入れ替える</summary>
        static Dictionary<ulong, RecommendResult> _results = new Dictionary<ulong, RecommendResult>();

        /// <summary>
        /// 画面に出ている理由で選んだ時の、点数などを返す
        /// </summary>
        /// <returns>無ければnull（前に起動した時や、他のPCで選んだもの）</returns>
        public static RecommendResult findResult(EpgEventInfo epg0, string reason0)
        {
            RecommendResult result1;
            return _results.TryGetValue(epg0.CurrentPgUID(), out result1) && result1.Reason == reason0 ? result1 : null;
        }

        /// <summary>
        /// おすすめの番組を選ぶ。数秒かかる
        /// </summary>
        /// <param name="epgs0">おすすめの番組と、前の検索結果のうち、残しておくもの(チェック済みと予約済み)。
        /// チェックを付けた番組が、次に選んだ時に、未チェックに戻って出てこないようにするため</param>
        /// <param name="reasons0">おすすめの理由。残しておくだけの番組には無い</param>
        public static ErrCode search(SearchLogItem logItem0, ref List<EpgEventInfo> epgs0, out Dictionary<EpgEventInfo, string> reasons0)
        {
            reasons0 = new Dictionary<EpgEventInfo, string>();
            try
            {
                // 言葉の珍しさや、好みのジャンルは、検索条件で絞る前の番組表で調べる
                EpgSearchKeyInfo keyAll1 = new EpgSearchKeyInfo();
                keyAll1.serviceList = getServiceKeys().Select(x1 => (long)x1).Union(logItem0.epgSearchKeyInfoS.serviceList).ToList();
                EpgSearchKeyInfo key1 = ((EpgSearchKeyInfo)logItem0.epgSearchKeyInfoS).DeepClone();
                key1.andKey = string.Empty;
                List<EpgEventInfo> all1 = new List<EpgEventInfo>(), matched1 = new List<EpgEventInfo>();
                ErrCode err1 = CommonManager.CreateSrvCtrl().SendSearchPg(new List<EpgSearchKeyInfo>() { keyAll1 }, ref all1);
                if (err1 == ErrCode.CMD_SUCCESS) { err1 = CommonManager.CreateSrvCtrl().SendSearchPg(new List<EpgSearchKeyInfo>() { key1 }, ref matched1); }
                if (err1 != ErrCode.CMD_SUCCESS) { return err1; }
                //
                List<TitleIndexEntry> recLog1 = new DB_RecLog().loadTitleIndex();
                List<ProgramRatingItem> ratings1 = new DB_ProgramRating().loadWithProgramInfo();
                if (recLog1 == null || ratings1 == null) { return ErrCode.CMD_ERR; }
                //
                DateTime now1 = DateTime.Now;
                HashSet<ulong> matchedKeys1 = new HashSet<ulong>(matched1.Where(x1 => !logItem0.matchFilteringCondition(x1)).Select(x1 => x1.CurrentPgUID()));
                HashSet<ulong> reserved1 = new HashSet<ulong>(CommonManager.Instance.DB.ReserveList.Values.Select(x1 => x1.CurrentPgUID()));
                List<RecommendCandidate> candidates1 = createCandidates(all1.Where(x1 => x1.IsGroupMainEvent && now1 < x1.start_time),
                    reserved1, ratings1, x1 => !matchedKeys1.Contains(x1.CurrentPgUID()));
                // 予約したものなどは、次からは選ばれないが、前の理由のまま検索結果に残る
                Dictionary<ulong, RecommendResult> results1 = _results.Where(x1 => now1 < x1.Value.Candidate.StartTime).ToDictionary(x1 => x1.Key, x1 => x1.Value);
                foreach (RecommendResult result1 in Recommender.Recommend(createHistories(recLog1, ratings1), candidates1, now1))
                {
                    EpgEventInfo epg1 = (EpgEventInfo)result1.Candidate.Tag;
                    epgs0.Add(epg1);
                    reasons0.Add(epg1, result1.Reason);
                    results1[epg1.CurrentPgUID()] = result1;
                }
                _results = results1;
                //
                HashSet<ulong> keys1 = new HashSet<ulong>(epgs0.Select(x1 => x1.CurrentPgUID()));
                HashSet<ulong> kept1 = new HashSet<ulong>(logItem0.resultItems.Where(x1 => x1.confirmed
                    || x1.recodeStatus == RecLogItem.RecodeStatuses.予約済み || x1.recodeStatus == RecLogItem.RecodeStatuses.無効登録)
                    .Select(x1 => x1.epgEventInfoR.CurrentPgUID()));
                epgs0.AddRange(all1.Where(x1 => kept1.Contains(x1.CurrentPgUID()) && matchedKeys1.Contains(x1.CurrentPgUID()) && keys1.Add(x1.CurrentPgUID())));
                return ErrCode.CMD_SUCCESS;
            }
            catch (Exception ex0)
            {
                DB.errLog(ex0);
                return ErrCode.CMD_ERR;
            }
        }

        /// <summary>
        /// 録画ログと評価から、好みの手がかりを作る
        /// </summary>
        /// <param name="ratings0">番組名などを含むもの(DB_ProgramRating.loadWithProgramInfo())</param>
        static List<RecommendHistory> createHistories(List<TitleIndexEntry> recLog0, List<ProgramRatingItem> ratings0)
        {
            ILookup<ulong, ProgramRatingItem> ratings1 = ratings0.ToLookup(x1 => x1.epgEventInfo.Create64PgKey());
            HashSet<ProgramRatingItem> used1 = new HashSet<ProgramRatingItem>();
            List<RecommendHistory> histories1 = new List<RecommendHistory>();
            foreach (TitleIndexEntry entry1 in recLog0)
            {
                // 録画異常と不明も、予約したものなので、興味があったとみなす
                if (entry1.Status == RecLogItem.RecodeStatuses.NONE || entry1.Status == RecLogItem.RecodeStatuses.無効登録
                    || entry1.Status == RecLogItem.RecodeStatuses.放送中止) { continue; }
                //
                ProgramRatingItem rating1 = null;
                if (ratings1.Contains(entry1.ProgramKey))
                {
                    EpgEventInfo epg1 = createKey(entry1);
                    rating1 = ratings1[entry1.ProgramKey].FirstOrDefault(x1 => ProgramRatingItem.isSameBroadcast(x1.epgEventInfo, epg1));
                    if (rating1 != null) { used1.Add(rating1); }
                }
                histories1.Add(new RecommendHistory()
                {
                    Title = entry1.Title,
                    Description = entry1.Description,
                    Key = entry1.Key,
                    StartTime = entry1.StartTime,
                    ServiceKey = getServiceKey(entry1.ProgramKey),
                    Genres = getGenres(entry1.Genre),
                    IsChosen = true,
                    IsRecorded = entry1.Status == RecLogItem.RecodeStatuses.録画完了 || entry1.Status == RecLogItem.RecodeStatuses.視聴済み,
                    Rating = (rating1 == null) ? null : rating1.ratingAfter ?? rating1.ratingBefore,
                });
            }
            // 評価だけを付けて、録画していない番組
            foreach (ProgramRatingItem rating1 in ratings0.Where(x1 => !used1.Contains(x1)))
            {
                histories1.Add(new RecommendHistory()
                {
                    Title = rating1.epgEventInfo.ShortInfo.event_name,
                    Description = rating1.epgEventInfo.ShortInfo.text_char,
                    StartTime = rating1.epgEventInfo.start_time,
                    ServiceKey = getServiceKey(rating1.epgEventInfo.Create64PgKey()),
                    Genres = getGenres(rating1.epgEventInfo.ContentInfo),
                    Rating = rating1.ratingAfter ?? rating1.ratingBefore,
                });
            }
            return histories1;
        }

        /// <summary>
        /// 番組表から、おすすめの候補を作る
        /// </summary>
        /// <param name="reservedKeys0">予約済みの番組(CurrentPgUID)</param>
        /// <param name="isExcluded0">検索条件に合わない番組ならtrue</param>
        static List<RecommendCandidate> createCandidates(IEnumerable<EpgEventInfo> epgs0, HashSet<ulong> reservedKeys0, List<ProgramRatingItem> ratings0, Func<EpgEventInfo, bool> isExcluded0)
        {
            ProgramRatingIndex ratings1 = new ProgramRatingIndex();
            foreach (ProgramRatingItem rating1 in ratings0) { ratings1.add(rating1); }
            //
            return epgs0.Where(x1 => x1.StartTimeFlag != 0 && x1.ShortInfo != null && !string.IsNullOrWhiteSpace(x1.ShortInfo.event_name)).Select(x1 =>
            {
                ProgramRatingItem rating1 = ratings1.find(x1);
                return new RecommendCandidate()
                {
                    Title = x1.ShortInfo.event_name,
                    Description = x1.ShortInfo.text_char,
                    StartTime = x1.start_time,
                    DurationSec = (x1.DurationFlag == 0) ? 0 : x1.durationSec,
                    ServiceKey = getServiceKey(x1.Create64PgKey()),
                    Genres = getGenres(x1.ContentInfo),
                    IsPay = x1.FreeCAFlag != 0,
                    IsReserved = reservedKeys0.Contains(x1.CurrentPgUID()),
                    IsExcluded = isRegularNews(x1.ContentInfo) || isExcluded0(x1),
                    Rating = (rating1 == null) ? null : rating1.ratingBefore,
                    Tag = x1,
                };
            }).ToList();
        }

        /// <summary>
        /// 番組検索で最初から選ばれている放送局（無ければ、ワンセグを除く全ての局）
        /// </summary>
        public static HashSet<ulong> getServiceKeys()
        {
            List<EpgServiceInfo> services1 = ChSet5.ChListSelected.Where(x1 => !x1.PartialFlag).ToList();
            List<EpgServiceInfo> targets1 = services1.Where(x1 => x1.SearchFlag).ToList();
            return new HashSet<ulong>((0 < targets1.Count ? targets1 : services1).Select(x1 => x1.Key));
        }

        static EpgEventInfo createKey(TitleIndexEntry entry0)
        {
            return new EpgEventInfo()
            {
                original_network_id = (ushort)(entry0.ProgramKey >> 48),
                transport_stream_id = (ushort)(entry0.ProgramKey >> 32),
                service_id = (ushort)(entry0.ProgramKey >> 16),
                event_id = (ushort)entry0.ProgramKey,
                start_time = entry0.StartTime,
            };
        }

        /// <summary>
        /// 放送局を見分ける値。BSなどでは、同じ局のTSIDが変わることがあるので、TSIDは除く
        /// </summary>
        static ulong getServiceKey(ulong programKey0)
        {
            return (programKey0 >> 48) << 16 | (ushort)(programKey0 >> 16);
        }

        /// <summary>
        /// ジャンルの大分類。CS用のジャンルは、同じ意味の大分類にする
        /// </summary>
        static int[] getGenres(EpgContentInfo genre0)
        {
            if (genre0 == null) { return new int[0]; }
            //
            return genre0.nibbleList.Where(x1 => !x1.IsAttributeInfo).Select(x1 =>
            {
                if (!x1.IsUserNibble) { return (int)x1.content_nibble_level_1; }
                switch (x1.user_nibble_1)
                {
                    case 0: return 1;       // スポーツ(CS)
                    case 1:
                    case 2: return 6;       // 洋画(CS)、邦画(CS)
                    default: return -1;
                }
            }).Where(x1 => 0 <= x1 && x1 <= 15).Distinct().ToArray();
        }

        /// <summary>
        /// 最初のジャンルが「定時・総合」「天気」「交通」か
        /// </summary>
        static bool isRegularNews(EpgContentInfo genre0)
        {
            EpgContentData data1 = (genre0 == null) ? null : genre0.nibbleList.FirstOrDefault(x1 => !x1.IsAttributeInfo);
            return data1 != null && data1.content_nibble_level_1 == 0
                && (data1.content_nibble_level_2 == 0 || data1.content_nibble_level_2 == 1 || data1.content_nibble_level_2 == 10);
        }

    }
}
