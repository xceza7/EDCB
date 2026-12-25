using EpgTimer.Common;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;

namespace EpgTimer.DefineClass
{
    /// <summary>
    /// 
    /// </summary>
    public class SearchLogItem : NotifyPropertyChangedItem, IDBRecord
    {

        static readonly Regex rgxMark = new Regex(@"～|＃| #|\[|\]\（|\）|\(|\)|＜|＞|【|】|「|」");
        static readonly Regex rgxEndsWithWordChar = new Regex(@"\w$");
        static readonly Regex rgxRegexMeta = new Regex(@"[\\*+?|{}\[\]()^$.]");
        Regex _regex_NotWordItem = null;
        Regex _regex_NotWordItem_TitleOnly = null;
        List<LooseText> _looseWords_TitleOnly = new List<LooseText>();
        /// <summary>
        /// 番組の説明も対象とするNotワード(正規表現を除く)。スペースで区切られた単語ごとに分けたもの
        /// </summary>
        readonly List<string[]> _words_TitleAndText = new List<string[]>();
        List<ContentKindInfo> _filter_contentKindInfo = new List<ContentKindInfo>();
        bool _isNotWordItemChanged = false;
        List<SearchLogNotWordItem> _notWordItems = new List<SearchLogNotWordItem>();

        #region - Constructor -
        #endregion

        public SearchLogItem()
        {
            resultItems.CollectionChanged += ResultItems_CollectionChanged;
        }

        public SearchLogItem(long groupID0) : this()
        {
            tabID = groupID0;
        }

        #region - Method -
        #endregion

        public void notWordItem_Add(SearchLogNotWordItem notWordItem0)
        {
            _isNotWordItemChanged = true;
            _notWordItems.Add(notWordItem0);
        }

        public void notWordItem_Replace(ICollection<SearchLogNotWordItem> notWordItems0)
        {
            _isNotWordItemChanged = true;
            _notWordItems.Clear();
            _notWordItems.AddRange(notWordItems0);
        }

        public IEnumerable<SearchLogNotWordItem> notWordItems_Get()
        {
            return _notWordItems;
        }

        public override bool Equals(object obj)
        {
            if (obj == null)
            {
                return false;
            }
            SearchLogItem logItem0 = obj as SearchLogItem;
            if (logItem0 == null)
            {
                return false;
            }

            if (ID < 0)
            {
                // DBに未登録のものは、どれも-1なので、IDでは区別できない
                return ReferenceEquals(this, logItem0);
            }
            return (ID == logItem0.ID);
        }

        public override int GetHashCode()
        {
            return base.GetHashCode();
        }

        public bool matchFilteringCondition(EpgEventInfo epg0)
        {
            if (epg0 == null) { return false; }
            //
            if (_isNotWordItemChanged)
            {
                createFilterTools();
                _isNotWordItemChanged = false;
            }
            // Not Genre
            if (epg0.ContentInfo != null)
            {
                foreach (var item1 in _filter_contentKindInfo)
                {
                    foreach (var item2 in epg0.ContentInfo.nibbleList)
                    {
                        if (item1.Data.Key == (item1.Data.IsCategory ? item2.CategoryKey : item2.Key))
                        {
                            return true;
                        }
                    }
                }
            }
            // Not Word
            if (epg0.ShortInfo != null)
            {
                if (_regex_NotWordItem_TitleOnly != null && _regex_NotWordItem_TitleOnly.IsMatch(epg0.ShortInfo.event_name))
                {
                    return true;
                }
                else if (matchLooseWords_TitleOnly(epg0.ShortInfo.event_name))
                {
                    return true;
                }
                else if (matchWords_TitleAndText(epg0.ShortInfo.event_name) || matchWords_TitleAndText(epg0.ShortInfo.text_char)
                    || (epg0.ExtInfo != null && matchWords_TitleAndText(epg0.ExtInfo.text_char)))
                {
                    return true;
                }
                else if (_regex_NotWordItem != null)
                {
                    if (_regex_NotWordItem.IsMatch(epg0.ShortInfo.event_name) || _regex_NotWordItem.IsMatch(epg0.ShortInfo.text_char))
                    {
                        return true;
                    }
                    else if (epg0.ExtInfo != null && _regex_NotWordItem.IsMatch(epg0.ExtInfo.text_char))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 番組名だけを対象とするNotWordを、空白・記号・全角半角の違いを無視して比べる
        /// （「経営者小巻亜矢」のNotWordを「経営者・小巻亜矢」に、「Season2」を「Ｓｅａｓｏｎ２」にマッチさせる）
        /// </summary>
        bool matchLooseWords_TitleOnly(string title0)
        {
            if (_looseWords_TitleOnly.Count == 0) { return false; }
            //
            LooseText title1 = new LooseText(title0);
            return _looseWords_TitleOnly.Exists(x1 => title1.contains(x1));
        }

        /// <summary>
        /// 番組の説明も対象とするNotワードのどれかについて、その単語が全て含まれているか。
        /// 説明は長く、Notワードが多いと正規表現では時間がかかる(300件で、1番組に約1秒)ので、文字列のまま探す
        /// </summary>
        bool matchWords_TitleAndText(string text0)
        {
            if (string.IsNullOrEmpty(text0)) { return false; }
            //
            return _words_TitleAndText.Exists(
                words1 => words1.All(x1 => 0 <= text0.IndexOf(x1, StringComparison.OrdinalIgnoreCase)));
        }

        /// <summary>
        /// NotWordItem内のスペースで句切られた単語はAND条件として扱う
        /// </summary>
        void createFilterTools()
        {
            StringBuilder sb1 = new StringBuilder();
            StringBuilder sb_TitleOnly1 = new StringBuilder();
            _filter_contentKindInfo.Clear();
            _looseWords_TitleOnly.Clear();
            _words_TitleAndText.Clear();
            foreach (var item1 in _notWordItems)
            {
                if (item1.isFilteringByGanre)
                {
                    _filter_contentKindInfo.Add(item1.contentKindInfo);
                }
                else if (string.IsNullOrWhiteSpace(item1.word))     // 空のNotワードは、全ての番組に一致してしまう
                {
                    continue;
                }
                else if (!item1.isTitleOnly && !item1.isRegex)
                {
                    _words_TitleAndText.Add(Regex.Split(item1.word.Trim(), "\\s+"));
                }
                else
                {
                    StringBuilder sb2 = sb1;
                    if (item1.isTitleOnly)
                    {
                        sb2 = sb_TitleOnly1;
                    }
                    if (0 < sb2.Length)
                    {
                        sb2.Append("|");
                    }
                    // 正規表現の記号を使っているものは、書かれたとおりにだけ比べる
                    if (item1.isTitleOnly && (!item1.isRegex || !rgxRegexMeta.IsMatch(item1.word)))
                    {
                        LooseText looseWord1 = new LooseText(item1.word);
                        if (!looseWord1.isEmpty && !looseWord1.isShortLatin)
                        {
                            _looseWords_TitleOnly.Add(looseWord1);
                        }
                    }
                    if (item1.isRegex)
                    {
                        sb2.Append("(" + item1.word + ")");
                    }
                    else
                    {
                        // AND条件
                        StringBuilder sb3 = new StringBuilder();
                        foreach (var w1 in Regex.Split(item1.word, "\\s+"))
                        {
                            sb3.Append("(?=.*" + Regex.Escape(w1));
                            if (item1.isTitleOnly
                                && !rgxMark.IsMatch(w1) // 「」がある(tirmKeywordされていない)ものは対象外。(e.g.「丘みどり、わらふぢなるお、笑福亭松喬」)
                                && rgxEndsWithWordChar.IsMatch(w1)) // 記号で終わるものは対象外。記号と空白の間は単語境界にならず、マッチしなくなる。(e.g.「－医薬情報担当者－」)
                            {
                                //
                                // 番組タイトルだけを対象とする場合、シリーズもののナンバリングタイトルの数字部分を正確にマッチさせるため
                                // 単語境界を設ける（「相棒」または「相棒1」のNotWordに「相棒17」をマッチさせない）
                                //  単語境界が無い（空白文字が無い）単語にマッチさせる場合は「正規表現モード」にチェックする
                                //
                                sb3.Append("\\b");
                            }
                            sb3.Append(")");
                        }
                        sb2.Append("(" + sb3.ToString() + ")");
                    }
                }
            }
            //
            _regex_NotWordItem = null;
            if (0 < sb1.Length)
            {
                _regex_NotWordItem = new Regex(sb1.ToString(), RegexOptions.IgnoreCase);
            }
            _regex_NotWordItem_TitleOnly = null;
            if (0 < sb_TitleOnly1.Length)
            {
                _regex_NotWordItem_TitleOnly = new Regex(sb_TitleOnly1.ToString(), RegexOptions.IgnoreCase);
            }
        }

        /// <summary>
        /// Notワードから、検索ワードを除去
        /// </summary>
        public void removeAndkeyFromNotWords(IEnumerable<SearchLogNotWordItem> notWordItems0)
        {
            foreach (var nwItem1 in notWordItems0)
            {
                if (nwItem1.isFilteringByGanre) { continue; }
                //
                string word1 = removeAndkeyFromNotWord(nwItem1.word);
                if (!string.IsNullOrWhiteSpace(word1))
                {
                    nwItem1.word = word1;
                }
            }
        }

        string removeAndkeyFromNotWord(string word0)
        {
            if (string.IsNullOrWhiteSpace(epgSearchKeyInfoS.andKey)) { return word0; }
            //
            string word1 = word0;
            foreach (var item1 in Regex.Split(epgSearchKeyInfoS.andKey, "\\s+"))
            {
                word1 = Regex.Replace(word1, "\\b" + Regex.Escape(item1) + "\\b", " ");
            }
            word1 = RecLogWindow.trimKeyword(word1);

            return word1;
        }

        public bool addNotWord(out SearchLogNotWordItem notWordItem0, string word0, bool isTitleOnly0)
        {
            string word1 = removeAndkeyFromNotWord(word0);
            if (string.IsNullOrWhiteSpace(word1))
            {
                MessageBox.Show("「" + word0 + "」は、検索ワードを除くと何も残らないため、Notワードに追加できません。", "通知", MessageBoxButton.OK, MessageBoxImage.Exclamation);
                notWordItem0 = null;
                return false;
            }
            foreach (var item in _notWordItems)
            {
                if (item.word == word1)
                {
                    MessageBox.Show("「" + word1 + "」は登録済みです。", "通知", MessageBoxButton.OK, MessageBoxImage.Exclamation);
                    notWordItem0 = null;
                    return false;
                }
            }
            notWordItem0 = new SearchLogNotWordItem(word1)
            {
                searchLogID = ID,
                isTitleOnly = isTitleOnly0
            };
            notWordItem_Add(notWordItem0);

            return true;
        }

        /// <summary>
        /// 未チェックの件数。「録画済みは除く」で隠す番組は数えない（開いても何も表示されない検索ログに、件数が出ないようにする）
        /// </summary>
        public void setResult_NewProperty()
        {
            result_New = resultItems.Where(x => !x.confirmed && !x.isHiddenAsRecorded).Count();
        }

        #region - Property -
        #endregion

        /// <summary>
        /// 
        /// </summary>
        public long ID
        {
            get { return this._ID; }
            set { this._ID = value; }
        }
        long _ID = -1;

        /// <summary>
        /// タブグループ
        /// </summary>
        public long tabID
        {
            get { return this._tabID; }
            set { this._tabID = value; }
        }
        long _tabID = -1;

        /// <summary>
        /// ListViewの行番号
        /// </summary>
        public int listOrder
        {
            get { return this._listOrder; }
            set { this._listOrder = value; }
        }
        int _listOrder = -1;

        /// <summary>
        /// 検索実行時のタイムスタンプ
        /// </summary>
        public DateTime lastUpdate
        {
            get { return this._lastUpdate; }
            set { this._lastUpdate = value; }
        }
        DateTime _lastUpdate = DB.minValue_DateTime;

        /// <summary>
        /// 
        /// </summary>
        public long epgSearchKeyInfoID
        {
            get { return this._epgSearchKeyInfoID; }
            set { this._epgSearchKeyInfoID = value; }
        }
        long _epgSearchKeyInfoID = 0;

        public EpgSearchKeyInfoS epgSearchKeyInfoS
        {
            get { return this._epgSearchKeyInfo; }
            set
            {
                this._epgSearchKeyInfo = value;
                // set andKey Property
                if (value == null)
                {
                    andKey = null;
                }
                else
                {
                    andKey = epgSearchKeyInfoS.andKey;
                }
            }
        }
        EpgSearchKeyInfoS _epgSearchKeyInfo = new EpgSearchKeyInfoS();

        public ObservableCollection<SearchLogResultItem> resultItems { get; private set; } = new ObservableCollection<SearchLogResultItem>();

        /// <summary>
        /// ListViewItem Property
        /// </summary>
        public Brush borderBrush
        {
            get { return ViewUtil.EpgDataContentBrush(epgSearchKeyInfoS.contentList); }
        }

        /// <summary>
        ///  ListViewItem Property
        /// </summary> 
        public string name
        {
            get { return this._name; }
            set
            {
                if (this._name != value)
                {
                    this._name = value;
                    NotifyPropertyChanged();
                }
            }
        }
        string _name = null;

        /// <summary>
        /// ListViewItem Property
        /// </summary>
        public string andKey
        {
            get { return this._andKey; }
            set
            {
                if (this._andKey != value)
                {
                    this._andKey = value;
                    NotifyPropertyChanged();
                }
            }
        }
        string _andKey = null;

        /// <summary>
        /// ListViewItem Property
        /// </summary>
        public int result_New
        {
            get { return this._result_New; }
            set
            {
                if (this._result_New != value)
                {
                    this._result_New = value;
                    NotifyPropertyChanged();
                }
            }
        }
        int _result_New = 0;

        /// <summary>
        /// ListViewItem Property
        /// </summary>
        public int result_Total
        {
            get { return this._result_Total; }
            set
            {
                if (this._result_Total != value)
                {
                    this._result_Total = value;
                    NotifyPropertyChanged();
                }
            }
        }
        int _result_Total = 0;

        #region - Event Handler -
        #endregion

        private void ResultItems_CollectionChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null)
            {
                foreach (SearchLogResultItem resultItem1 in e.NewItems)
                {
                    resultItem1.PropertyChanged += ResultItem1_PropertyChanged;
                }
            }
            if (e.OldItems != null)
            {
                foreach (SearchLogResultItem resultItem1 in e.OldItems)
                {
                    resultItem1.PropertyChanged -= ResultItem1_PropertyChanged;
                }
            }
            setResult_NewProperty();
            result_Total = resultItems.Count;
        }

        private void ResultItem1_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "confirmed" || e.PropertyName == "status" || e.PropertyName == "isHiddenAsRecorded")
            {
                setResult_NewProperty();
            }
        }

    }

    /// <summary>
    /// DBレコード
    /// </summary>
    public class EpgSearchKeyInfoS : EpgSearchKeyInfo, IDBRecord
    {

        #region - Constructor -
        #endregion

        #region - Method -
        #endregion

        #region - Property -
        #endregion

        public long ID
        {
            get { return _ID; }
            set { _ID = value; }
        }
        long _ID = -1;

        /// <summary>
        /// timestanp
        /// </summary>
        public DateTime lastUpdate
        {
            get { return this._lastUpdate; }
            set { this._lastUpdate = value; }
        }
        DateTime _lastUpdate = DB.minValue_DateTime;

        #region - Event Handler -
        #endregion

    }

    /// <summary>
    /// 
    /// </summary>
    public class SearchLogTabInfo : IDBRecord
    {

        #region - Constructor -
        #endregion

        #region - Method -
        #endregion

        #region - Property -
        #endregion

        public long ID
        {
            get { return this._ID; }
            set { this._ID = value; }
        }
        long _ID = -1;

        public string header { get; set; }

        /// <summary>
        /// 
        /// </summary>
        public int tabOrder { get; set; }

        #region - Event Handler -
        #endregion

    }

    /// <summary>
    /// 空白・記号・全角半角・大文字小文字の違いを無視して比べるための文字列
    /// </summary>
    class LooseText
    {
        // 🈑 のような囲み文字(U+1F200〜1F2FF)。NFKCで「字」などの普通の文字に変わってしまうので、先に除く
        static readonly Regex rgxEnclosedMark = new Regex("\uD83C[\uDE00-\uDEFF]");

        readonly string _text;
        // _textの各文字が、元の文字列で語の先頭・末尾だったか（隣が空白・記号、または文字列の端）
        readonly List<bool> _isHead = new List<bool>();
        readonly List<bool> _isTail = new List<bool>();

        #region - Constructor -
        #endregion

        public LooseText(string text0)
        {
            string s1 = rgxEnclosedMark.Replace(text0 ?? string.Empty, " ");
            try
            {
                s1 = s1.Normalize(NormalizationForm.FormKC);
            }
            catch (ArgumentException)
            {
                // 不正なUnicodeの時は、そのまま続ける
            }
            s1 = s1.ToLowerInvariant();
            //
            StringBuilder sb1 = new StringBuilder(s1.Length);
            for (int i1 = 0; i1 < s1.Length; i1++)
            {
                char c1 = s1[i1];
                if (isWordChar(c1))
                {
                    bool isHead1 = (i1 == 0 || !isWordChar(s1[i1 - 1]));
                    if (isHead1 && char.IsDigit(c1) && 0 < sb1.Length && char.IsDigit(sb1[sb1.Length - 1]))
                    {
                        // 数字どうしの区切りは無視しない（「1-7」を「17」と同じにしない）
                        append(sb1, ' ', false, false);
                    }
                    append(sb1, c1, isHead1, i1 == s1.Length - 1 || !isWordChar(s1[i1 + 1]));
                }
                else if ((c1 == '#' || c1 == '♯') && i1 < s1.Length - 1 && char.IsDigit(s1[i1 + 1]))
                {
                    // 話数の「#」は無視しない（「相棒1」のNotWordに「相棒 #1」をマッチさせない）
                    append(sb1, '#', true, true);
                }
            }
            _text = sb1.ToString();
        }

        #region - Method -
        #endregion

        /// <summary>
        /// word0が、語の途中からでも途中まででもなく含まれているか（「相棒」は「相棒17」に含まれない）
        /// </summary>
        public bool contains(LooseText word0)
        {
            if (word0.isEmpty) { return false; }
            //
            int i1 = _text.IndexOf(word0._text, StringComparison.Ordinal);
            while (0 <= i1)
            {
                if (_isHead[i1] && _isTail[i1 + word0._text.Length - 1]) { return true; }
                i1 = _text.IndexOf(word0._text, i1 + 1, StringComparison.Ordinal);
            }
            return false;
        }

        void append(StringBuilder sb0, char c0, bool isHead0, bool isTail0)
        {
            sb0.Append(c0);
            _isHead.Add(isHead0);
            _isTail.Add(isTail0);
        }

        static bool isWordChar(char c0)
        {
            return char.IsLetterOrDigit(c0) || char.IsNumber(c0) || char.IsSurrogate(c0);
        }

        #region - Property -
        #endregion

        public bool isEmpty
        {
            get { return (_text.Length == 0); }
        }

        /// <summary>
        /// 3文字以下の英数字か。記号を除くと、別の語と偶然一致しやすい（「Ｅ．Ｔ．」と「ET-HS」）
        /// </summary>
        public bool isShortLatin
        {
            get { return _text.Length <= 3 && _text.All(x1 => x1 <= '\u007F'); }
        }
    }

    public class SearchLogNotWordItem : IDBRecord
    {

        #region - Constructor -
        #endregion

        public SearchLogNotWordItem() { }

        public SearchLogNotWordItem(string word0)
        {
            word = word0;
        }

        #region - Method -
        #endregion

        public SearchLogNotWordItem clone()
        {
            return (SearchLogNotWordItem)MemberwiseClone();
        }

        #region - Property -
        #endregion

        public long ID
        {
            get { return this._ID; }
            set { this._ID = value; }
        }
        long _ID = -1;


        public long searchLogID
        {
            get { return this._searchLogID; }
            set { this._searchLogID = value; }
        }
        long _searchLogID = -1;

        public string word
        {
            get { return this._word; }
            set { this._word = value; }
        }
        string _word = null;

        public ContentKindInfo contentKindInfo { get; set; }

        public string displayWord
        {
            get
            {
                if (contentKindInfo != null)
                {
                    return "[" + contentKindInfo.ListBoxView + "]";
                }
                else
                {
                    return this.word;
                }
            }
        }

        public bool isFilteringByGanre
        {
            get { return (contentKindInfo != null); }
        }

        public bool isTitleOnly
        {
            get { return this._isTitleOnly; }
            set { this._isTitleOnly = value; }
        }
        bool _isTitleOnly = false;


        public bool isRegex
        {
            get { return this._isRegex; }
            set { this._isRegex = value; }
        }
        bool _isRegex = false;

        #region - Event Handler -
        #endregion

    }

}
