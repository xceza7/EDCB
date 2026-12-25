using EpgTimer.DefineClass;
using System;
using System.Collections.Generic;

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
        public TitleKey Key;
        public EpgContentInfo Genre;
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
    }
}
