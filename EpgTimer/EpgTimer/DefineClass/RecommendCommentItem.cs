using EpgTimer.Common;

namespace EpgTimer.DefineClass
{
    /// <summary>
    /// 「おすすめ番組」へのコメント。DBのレコードで、1つの放送につき1件
    /// </summary>
    public class RecommendCommentItem : IDBRecord
    {

        public const int COMMENT_MAXLENGTH = 1000;

        public long ID
        {
            get { return _ID; }
            set { _ID = value; }
        }
        long _ID = -1;

        /// <summary>
        /// コメントした番組。DBから読んだ時は、放送を見分けるための項目(放送局・イベントIDと開始時刻)だけが入る
        /// </summary>
        public EpgEventInfo epgEventInfo { get; set; }

        public string comment { get; set; }

        /// <summary>コメントした時に、画面に出ていた理由</summary>
        public string reason { get; set; }

        /// <summary>その理由で選んだ時の、点数など。DBから読んだ時と、分からない時はnull</summary>
        public RecommendResult result { get; set; }

        /// <summary>理由が前に保存した時と同じで、点数などが分からないので、DBの内容を残す</summary>
        public bool isResultKept { get; set; }

    }
}
