using System;
using System.Collections.Generic;

namespace EpgTimer.DefineClass
{
    /// <summary>
    /// 番組の評価(1〜5)。DBのレコードで、1つの放送につき1件。
    /// 見る前の評価(検索ログで付ける)と、見た後の評価(録画ログで付ける)は、意味が違うので、別々に持つ。
    /// 見た後の評価を付けても、見る前の評価は上書きしない
    /// </summary>
    public class ProgramRatingItem : IDBRecord
    {

        public const int MIN = 1;
        public const int MAX = 5;

        #region - Constructor -
        #endregion

        #region - Method -
        #endregion

        /// <summary>
        /// 評価を変える。同じ評価なら、評価した日時も変えない
        /// </summary>
        /// <param name="isAfter0">true:見た後の評価、false:見る前の評価</param>
        /// <param name="rating0">nullは取り消し</param>
        /// <returns>変わったか</returns>
        public bool setRating(bool isAfter0, int? rating0, DateTime now0)
        {
            if (rating0 != null && (rating0 < MIN || MAX < rating0))
            {
                throw new ArgumentOutOfRangeException("rating0");
            }
            //
            DateTime? rated1 = (rating0 == null) ? (DateTime?)null : now0;
            if (isAfter0)
            {
                if (ratingAfter == rating0) { return false; }
                ratingAfter = rating0;
                ratedAfter = rated1;
            }
            else
            {
                if (ratingBefore == rating0) { return false; }
                ratingBefore = rating0;
                ratedBefore = rated1;
            }
            return true;
        }

        /// <summary>
        /// 一覧に表示する文字。見る前の評価だけの時は、まだ見ていない(見た後の評価ではない)ことが分かるよう、括弧で囲む
        /// </summary>
        public static string getText(int? before0, int? after0)
        {
            if (after0 != null) { return after0.ToString(); }
            if (before0 != null) { return "(" + before0 + ")"; }
            return string.Empty;
        }

        /// <summary>
        /// 評価を選ぶ時の選択肢。5〜1、取り消しの順
        /// </summary>
        /// <param name="isAfter0">true:見た後の評価、false:見る前の評価</param>
        public static string[] getLabels(bool isAfter0)
        {
            return isAfter0 ? _labels_After : _labels_Before;
        }
        static readonly string[] _labels_Before = { "5：ぜひ見たい", "4：見たい", "3：どちらでもよい", "2：あまり見たくない", "1：興味がない", "0：取り消し" };
        static readonly string[] _labels_After = { "5：特に良い", "4：好き", "3：普通", "2：いまいち", "1：合わない", "0：取り消し" };

        /// <summary>
        /// 同じ放送か。イベントIDは別の番組に使い回されるので、放送日時も比べる（放送時刻の変更があるので、1日以内なら同じとみなす。
        /// RecLogItem.equals()と同じ規則）。プログラム予約はイベントIDが全て同じなので、開始時刻が同じものだけを同じとみなす。
        /// DB_ProgramRating.getQuery_NotRatedAfter()も、同じ規則にすること
        /// </summary>
        public static bool isSameBroadcast(EpgEventInfo a0, EpgEventInfo b0)
        {
            if (a0.original_network_id != b0.original_network_id
                || a0.transport_stream_id != b0.transport_stream_id
                || a0.service_id != b0.service_id
                || a0.event_id != b0.event_id)
            {
                return false;
            }
            double minutes1 = Math.Abs((a0.start_time - b0.start_time).TotalMinutes);
            return minutes1 < (a0.event_id == ushort.MaxValue ? 1 : 24 * 60);
        }

        #region - Property -
        #endregion

        public long ID
        {
            get { return _ID; }
            set { _ID = value; }
        }
        long _ID = -1;

        /// <summary>
        /// 評価した番組。DBから読んだ時は、放送を見分けるための項目(放送局・イベントIDと開始時刻)だけが入る
        /// </summary>
        public EpgEventInfo epgEventInfo { get; set; }

        /// <summary>見る前の評価。nullは未評価</summary>
        public int? ratingBefore { get; set; }
        /// <summary>見る前の評価を付けた日時</summary>
        public DateTime? ratedBefore { get; set; }

        /// <summary>見た後の評価。nullは未評価</summary>
        public int? ratingAfter { get; set; }
        /// <summary>見た後の評価を付けた日時</summary>
        public DateTime? ratedAfter { get; set; }

        public bool isEmpty
        {
            get { return ratingBefore == null && ratingAfter == null; }
        }

    }

    /// <summary>
    /// 番組から評価を探すための一覧
    /// </summary>
    public class ProgramRatingIndex
    {

        Dictionary<ulong, List<ProgramRatingItem>> _items = new Dictionary<ulong, List<ProgramRatingItem>>();

        public void add(ProgramRatingItem item0)
        {
            ulong key1 = item0.epgEventInfo.Create64PgKey();
            List<ProgramRatingItem> items1;
            if (!_items.TryGetValue(key1, out items1))
            {
                items1 = new List<ProgramRatingItem>();
                _items.Add(key1, items1);
            }
            items1.Add(item0);
        }

        /// <returns>評価していない番組ならnull</returns>
        public ProgramRatingItem find(EpgEventInfo epg0)
        {
            List<ProgramRatingItem> items1;
            if (epg0 == null || !_items.TryGetValue(epg0.Create64PgKey(), out items1)) { return null; }
            //
            return items1.Find(x1 => ProgramRatingItem.isSameBroadcast(x1.epgEventInfo, epg0));
        }

    }

}
