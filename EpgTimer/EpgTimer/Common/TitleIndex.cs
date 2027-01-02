using EpgTimer.DefineClass;
using System;
using System.Collections.Generic;
using System.Linq;

namespace EpgTimer.Common
{
    /// <summary>
    /// 録画ログの1件分の、タイトル比較用の情報
    /// </summary>
    public sealed class TitleIndexEntry
    {
        /// <summary>録画ログのID</summary>
        public long ID;
        public RecLogItem.RecodeStatuses Status;
        /// <summary>番組名（加工していないもの）</summary>
        public string Title;
        public DateTime StartTime;
        /// <summary>番組の説明（加工していないもの）</summary>
        public string Description;
        public TitleKey Key;
        public EpgContentInfo Genre;
        /// <summary>放送局とイベントID(CommonManager.Create64PgKey)</summary>
        public ulong ProgramKey;
    }

    /// <summary>
    /// 録画ログの一覧から、同じ番組を探す。
    /// TitleMatcher.cs の判定は EpgTimer の型に依存しないが、ここは録画ログ(RecLogItem)やジャンルに依存する
    /// </summary>
    public static partial class TitleMatcher
    {
        /// <summary>
        /// 録画ログの一覧(新しい順)から、同じ番組のうち最も新しいものを探す。見つからなければnull
        /// </summary>
        public static TitleIndexEntry FindSame(TitleKey query0, EpgContentInfo queryGenre0, List<TitleIndexEntry> index0)
        {
            if (!query0.IsComparable) { return null; }
            foreach (TitleIndexEntry entry1 in index0)
            {
                // 放送中止の記録は、録画済みの根拠にならない（検索結果に表示できる状態でもない）
                if ((entry1.Status & RecLogItem.SearchLogTargets) == RecLogItem.RecodeStatuses.NONE) { continue; }
                if (queryGenre0 != null && !DB_RecLog.isGenreMatch(queryGenre0, entry1.Genre)) { continue; }
                if (IsSame(query0, entry1.Key)) { return entry1; }
            }
            return null;
        }

        /// <summary>
        /// 番組名が書き換えられた再放送について、録画ログの一覧(新しい順)から、番組名が似ていて、番組の説明が同じ、
        /// 録画済みの番組のうち、最も新しいものを探す。見つからなければnull。
        /// FindSameで見つからない時に使う
        /// </summary>
        public static TitleIndexEntry FindSameRerun(TitleKey query0, string queryDescription0, EpgContentInfo queryGenre0, List<TitleIndexEntry> index0)
        {
            if (!query0.IsComparable || !IsRerunOrSelection(query0)) { return null; }
            foreach (TitleIndexEntry entry1 in index0)
            {
                if (entry1.Status != RecLogItem.RecodeStatuses.録画完了 && entry1.Status != RecLogItem.RecodeStatuses.視聴済み) { continue; }
                if (queryGenre0 != null && !DB_RecLog.isGenreMatch(queryGenre0, entry1.Genre)) { continue; }
                if (IsSameRerun(query0, queryDescription0, entry1.Key, entry1.Description)) { return entry1; }
            }
            return null;
        }

        /// <summary>
        /// 録画ログの一覧(新しい順)から、検索結果の状態の根拠にする番組を探す。見つからなければnull。
        /// 同じ番組のうち最も新しいものを採るが、それが「不明」などでも、同じ回をそれより前に録画していれば、録画した方を採る
        /// （録画した後の再放送を録画しなかった時に、録画済みと分からなくなるため）。
        /// これから放送される番組の「不明」「録画異常」は、利用者が手動で付けたもの（録画済みと間違われた番組を
        /// 表示に戻す時など）なので、そのまま採る
        /// </summary>
        public static TitleIndexEntry FindJudged(TitleKey query0, string queryDescription0, EpgContentInfo queryGenre0, List<TitleIndexEntry> index0)
        {
            TitleIndexEntry same1 = FindSame(query0, queryGenre0, index0);
            if (same1 != null)
            {
                if (same1.Status == RecLogItem.RecodeStatuses.録画完了 || same1.Status == RecLogItem.RecodeStatuses.視聴済み) { return same1; }
                if ((same1.Status == RecLogItem.RecodeStatuses.不明 || same1.Status == RecLogItem.RecodeStatuses.録画異常)
                    && DateTime.Now < same1.StartTime) { return same1; }
            }
            return FindRecorded(query0, queryDescription0, queryGenre0, index0) ?? same1;
        }

        /// <summary>
        /// 録画ログの一覧(新しい順)から、録画済み(録画完了・視聴済み)で、回まで同じと分かる番組のうち、
        /// 最も新しいものを探す。見つからなければnull
        /// </summary>
        public static TitleIndexEntry FindRecorded(TitleKey query0, string queryDescription0, EpgContentInfo queryGenre0, List<TitleIndexEntry> index0)
        {
            if (!query0.IsComparable) { return null; }
            foreach (TitleIndexEntry entry1 in index0)
            {
                if (entry1.Status != RecLogItem.RecodeStatuses.録画完了 && entry1.Status != RecLogItem.RecodeStatuses.視聴済み) { continue; }
                if (queryGenre0 != null && !DB_RecLog.isGenreMatch(queryGenre0, entry1.Genre)) { continue; }
                if (IsSameEpisode(query0, queryDescription0, entry1.Key, entry1.Description)) { return entry1; }
            }
            return FindSameRerun(query0, queryDescription0, queryGenre0, index0);
        }

        /// <summary>
        /// 再放送の印が付いた番組について、録画ログの一覧(新しい順)から、番組名が似ている録画済みの番組のうち、
        /// 最も似ているものを探す。見つからなければnull。
        /// 似ているだけなので、状態の判定には使わず、「録画済みの可能性あり」の印を付けるために使う
        /// </summary>
        public static TitleIndexEntry FindSimilarRerun(TitleKey query0, EpgContentInfo queryGenre0, List<TitleIndexEntry> index0)
        {
            if (!query0.IsRerun || !query0.IsComparable) { return null; }
            TitleIndexEntry best1 = null;
            double bestSimilarity1 = 0;
            foreach (TitleIndexEntry entry1 in index0)
            {
                if (entry1.Status != RecLogItem.RecodeStatuses.録画完了 && entry1.Status != RecLogItem.RecodeStatuses.視聴済み) { continue; }
                if (queryGenre0 != null && !DB_RecLog.isGenreMatch(queryGenre0, entry1.Genre)) { continue; }
                double similarity1 = GetRerunSimilarity(query0, entry1.Key);
                if (MinRerunSimilarity <= similarity1 && bestSimilarity1 < similarity1)
                {
                    best1 = entry1;
                    bestSimilarity1 = similarity1;
                }
            }
            return best1;
        }

        // FindForListが返す、番組名が似ている録画の最大の件数
        const int MaxPossibleItems = 10;

        /// <summary>
        /// 録画ログの一覧(新しい順)から、利用者に見せるために、同じ番組と、番組名が似ている録画を探す。
        /// 判定(FindSameなど)と違い、番組名が書き換えられた再放送は、再放送から元の放送、元の放送から再放送の、どちらでも見つける
        /// </summary>
        /// <param name="count0">同じ番組の最大件数。0以下は無制限</param>
        /// <param name="same0">同じ番組とみなせるもの（新しい順。全ての状態）</param>
        /// <param name="possible0">番組名が似ている、録画完了・視聴済みのもの（似ている順）。別の回のこともある。
        /// 同じ番組が何度も録画されている時は、最も新しいものだけ</param>
        public static void FindForList(TitleKey query0, string queryDescription0, EpgContentInfo queryGenre0, List<TitleIndexEntry> index0, int count0,
            out List<TitleIndexEntry> same0, out List<TitleIndexEntry> possible0)
        {
            same0 = new List<TitleIndexEntry>();
            List<KeyValuePair<double, TitleIndexEntry>> similar1 = new List<KeyValuePair<double, TitleIndexEntry>>();
            foreach (TitleIndexEntry entry1 in index0)
            {
                if (queryGenre0 != null && !DB_RecLog.isGenreMatch(queryGenre0, entry1.Genre)) { continue; }
                if (IsSame(query0, entry1.Key)
                    || IsSameRerun(query0, queryDescription0, entry1.Key, entry1.Description)
                    || IsSameRerun(entry1.Key, entry1.Description, query0, queryDescription0))
                {
                    if (count0 <= 0 || same0.Count < count0) { same0.Add(entry1); }
                    continue;
                }
                if (entry1.Status != RecLogItem.RecodeStatuses.録画完了 && entry1.Status != RecLogItem.RecodeStatuses.視聴済み) { continue; }
                double similarity1 = GetMutualRerunSimilarity(query0, entry1.Key);
                if (similarity1 < MinRerunSimilarity) { continue; }
                if (similar1.Exists(x1 => IsSame(x1.Value.Key, entry1.Key) && IsSame(entry1.Key, x1.Value.Key))) { continue; }
                similar1.Add(new KeyValuePair<double, TitleIndexEntry>(similarity1, entry1));
            }
            // OrderByDescendingは、同じ値のものの順番を変えないので、同じ類似度なら新しい順になる
            possible0 = similar1.OrderByDescending(x1 => x1.Key).Take(MaxPossibleItems).Select(x1 => x1.Value).ToList();
        }
    }
}
