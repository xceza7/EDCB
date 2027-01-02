using EpgTimer.Common;
using EpgTimer.DefineClass;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace EpgTimer
{
    /// <summary>
    /// PopupWindow.xaml の相互作用ロジック
    /// </summary>
    public partial class RecLogWindow : Window
    {

        static readonly string _trimWord_Default = @"(
\[[^\]]+\]
| (【[^】]+】)+
| (［[^］]+］)+
| ^(\(５\．１\)|\(5\.1\))
|^▽
| (◆|▼).+$
| ＜[^＞]+＞
| （[^）]+）
| \([^\)]+\)
| 出演：.+$
|「|」|『|』
| 🈟 | 🈞 | 🈔 | 🈑 | 🈖 | 🈕 | 🅍 | 🅊 | 🈙 | 🅂  | 🈡 | 🈓 | 🈥 | 🈠 | 🈚 | 🈢
)+";
        static readonly string _trimWord_NG = @"!";    //  Regexで問題となる文字
        MainWindow _mainWindow = Application.Current.MainWindow as MainWindow;
        EpgEventInfo _epgEventInfo;
        RecFileInfo _recFileInfo;
        /// <summary>検索結果の、全ての録画ログのID（新しい順）。上の欄に出す、選択中の番組は含まない</summary>
        List<long> _resultIDs = new List<long>();
        /// <summary>番組名が似ている録画。最初のページだけに表示する</summary>
        List<RecLogItem> _possibleItems = new List<RecLogItem>();
        /// <summary>表示しているページ（0から）</summary>
        int _page = 0;
        MenuItem _menuItem = new MenuItem() { };
        SolidColorBrush _background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
        SolidColorBrush _background_Selected = new SolidColorBrush(Colors.LightYellow);
        /// <summary>
        /// EPG.IDが一致したRecLogItem
        /// </summary>
        RecLogItem _selectedRecLogItem = null;

        #region - Constructor -
        #endregion

        public RecLogWindow(Window owner0)
        {
            InitializeComponent();
            //
            Owner = owner0;
        }

        #region - Method -
        #endregion

        public static void searchByWeb(string txtKey0)
        {
            string txtKey1 = trimKeyword(txtKey0);
            string uriStr1 = Settings.Instance.MenuSet.SearchURI + System.Uri.EscapeDataString(txtKey1);
            try
            {
                System.Diagnostics.Process.Start(uriStr1);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message + "\r\n" + ex.StackTrace);
                MessageBox.Show("'検索のURI'の設定を確認してください。");
            }
        }

        public void showResult(ReserveData reserveData0)
        {
            reset();
            if (Settings.Instance.RecLog_SearchLog_IsEnabled)
            {
                _selectedRecLogItem = _mainWindow.recLogView.db_RecLog.exists(RecLogItem.RecodeStatuses.ALL,
                   reserveData0.OriginalNetworkID, reserveData0.TransportStreamID, reserveData0.ServiceID, reserveData0.EventID, reserveData0.StartTime);
                if (_selectedRecLogItem != null)
                {
                    switch (_selectedRecLogItem.recodeStatus)
                    {
                        case RecLogItem.RecodeStatuses.録画完了:
                            menuItem_ChangeStatus_NONE.IsEnabled = true;
                            menuItem_ChangeStatus_Recorded.IsEnabled = false;
                            break;
                        default:
                            menuItem_ChangeStatus_NONE.IsEnabled = false;
                            menuItem_ChangeStatus_Recorded.IsEnabled = true;
                            break;
                    }
                }
                search(reserveData0.Title, _selectedRecLogItem, includeSimilarTitles: true, description0: getDescription(_selectedRecLogItem));
            }
            else
            {
                drawText(RecLogView.notEnabledMessage);
            }
            show();
        }

        public void showResult(EpgEventInfo epgEventInfo0)
        {
            reset();
            if (Settings.Instance.RecLog_SearchLog_IsEnabled)
            {
                _epgEventInfo = epgEventInfo0;
                _selectedRecLogItem = _mainWindow.recLogView.db_RecLog.exists(RecLogItem.RecodeStatuses.ALL,
                   epgEventInfo0.original_network_id, epgEventInfo0.transport_stream_id, epgEventInfo0.service_id, epgEventInfo0.event_id, epgEventInfo0.start_time);
                if (_selectedRecLogItem != null)
                {
                    switch (_selectedRecLogItem.recodeStatus)
                    {
                        case RecLogItem.RecodeStatuses.録画完了:
                            menuItem_ChangeStatus_NONE.IsEnabled = true;
                            menuItem_ChangeStatus_Recorded.IsEnabled = false;
                            break;
                        default:
                            menuItem_ChangeStatus_NONE.IsEnabled = false;
                            menuItem_ChangeStatus_Recorded.IsEnabled = true;
                            break;
                    }
                }
                search(epgEventInfo0.ShortInfo.event_name, _selectedRecLogItem, epgEventInfo0.ContentInfo, true, epgEventInfo0.ShortInfo.text_char);
            }
            else
            {
                drawText(RecLogView.notEnabledMessage);
            }
            show();
        }

        public void showResult(RecFileInfo recFileInfo0)
        {
            reset();
            if (Settings.Instance.RecLog_SearchLog_IsEnabled)
            {
                _recFileInfo = recFileInfo0;
                _selectedRecLogItem = _mainWindow.recLogView.db_RecLog.exists(recFileInfo0);
                if (_selectedRecLogItem != null)
                {
                    switch (_selectedRecLogItem.recodeStatus)
                    {
                        case RecLogItem.RecodeStatuses.録画完了:
                            menuItem_ChangeStatus_NONE.IsEnabled = true;
                            menuItem_ChangeStatus_Recorded.IsEnabled = false;
                            break;
                        default:
                            menuItem_ChangeStatus_NONE.IsEnabled = false;
                            menuItem_ChangeStatus_Recorded.IsEnabled = true;
                            break;
                    }
                }
                search(recFileInfo0.Title, _selectedRecLogItem, includeSimilarTitles: true, description0: getDescription(_selectedRecLogItem));
            }
            else
            {
                drawText(RecLogView.notEnabledMessage);
            }
            show();
        }

        /// <param name="includeSimilarTitles">
        /// trueの時は、キーワード検索の結果に、タイトルの表記ゆれを吸収して同じ番組とみなせる録画ログを加える。
        /// 番組名が似ているだけの録画は、別の回のこともあるので、見出しを付けて、結果の下に分けて表示する。
        /// searchWord0が番組のタイトルそのものの時に指定する（利用者が入力したキーワードでは指定しない）。
        /// </param>
        /// <param name="description0">番組の説明。番組名が書き換えられた再放送を見つけるために使う。分からなければnull</param>
        void search(string searchWord0, RecLogItem selectedRecLogItem = null, EpgContentInfo epgContentInfo0 = null, bool includeSimilarTitles = false,
            string description0 = null)
        {
            string searchWord1 = trimKeyword(searchWord0);
            List<KeyValuePair<long, DateTime>> results1 = _mainWindow.recLogView.getRecLogIDs(searchWord1, epgContentInfo0);
            _possibleItems = new List<RecLogItem>();
            if (includeSimilarTitles)
            {
                // キーワード検索では、検索語がつながった形（「…ー選」など）だと、
                // 「選」の有無や前後の空白が違うだけの同じ番組が見つからないため
                HashSet<long> ids1 = new HashSet<long>(results1.Select(x1 => x1.Key));
                foreach (TitleIndexEntry similarItem1 in db_RecLog.searchSimilarTitle(searchWord0, description0, epgContentInfo0, out _possibleItems))
                {
                    if (ids1.Add(similarItem1.ID)) { results1.Add(new KeyValuePair<long, DateTime>(similarItem1.ID, similarItem1.StartTime)); }
                }
                _possibleItems.RemoveAll(x1 => ids1.Contains(x1.ID));
            }
            _resultIDs = results1.OrderByDescending(x1 => x1.Value).Select(x1 => x1.Key).ToList();
            //
            string selectedItem1 = null;
            if (selectedRecLogItem != null && _resultIDs.Remove(selectedRecLogItem.ID))
            {
                selectedItem1 = getLine(selectedRecLogItem);
            }
            richTextBox_SelectedItem.Visibility = Visibility.Visible;
            drawText(richTextBox_SelectedItem, new List<string>() { selectedItem1 }, _background_Selected);
            textBox.Text = searchWord1;
            if (_resultIDs.Count == 0)
            {
                panel_Page.Visibility = Visibility.Collapsed;
                drawText((selectedItem1 == null) ? new List<string>() { "(NOT FOUND)" } : new List<string>());
                addPossibleItems(_possibleItems);
            }
            else
            {
                showPage(0);
            }
        }

        /// <summary>
        /// 検索結果のうち、指定したページの分だけを読んで表示する
        /// </summary>
        /// <param name="page0">0から</param>
        void showPage(int page0)
        {
            int limit1 = Settings.Instance.RecLogWindow_SearchResultLimit;
            int pageSize1 = (0 < limit1) ? limit1 : _resultIDs.Count;
            int pageCount1 = (_resultIDs.Count - 1) / pageSize1 + 1;
            _page = Math.Max(0, Math.Min(page0, pageCount1 - 1));
            List<long> ids1 = _resultIDs.Skip(_page * pageSize1).Take(pageSize1).ToList();
            List<string> lines1 = db_RecLog.getItems(ids1).Select(x1 => getLine(x1)).ToList();
            if (lines1.Count == 0) { lines1.Add("(読み込めませんでした)"); }
            drawText(lines1);
            if (_page == 0) { addPossibleItems(_possibleItems); }
            richTextBox.ScrollToHome();
            //
            string total1 = _resultIDs.Count + "件";
            if (1 < pageCount1)
            {
                int first1 = _page * pageSize1 + 1;
                total1 = first1 + "～" + (first1 + ids1.Count - 1) + " / " + total1;
            }
            textBlock_Page.Text = total1;
            button_Page_Prev.IsEnabled = (0 < _page);
            button_Page_Next.IsEnabled = (_page < pageCount1 - 1);
            button_Page_Prev.Visibility = button_Page_Next.Visibility = (1 < pageCount1) ? Visibility.Visible : Visibility.Hidden;
            panel_Page.Visibility = Visibility.Visible;
        }

        /// <summary>
        /// 番組名が似ている録画を、見出しを付けて、検索結果の下に加える
        /// </summary>
        void addPossibleItems(List<RecLogItem> items0)
        {
            if (items0.Count == 0) { return; }
            richTextBox.Document.Blocks.Add(
                new Paragraph(new Run("▼ 番組名が似ている録画（別の回のこともあります）"))
                {
                    Foreground = Brushes.Firebrick
                });
            foreach (RecLogItem item1 in items0)
            {
                richTextBox.Document.Blocks.Add(new Paragraph(new Run(getLine(item1))) { Background = _background });
            }
        }

        static string getLine(RecLogItem item0)
        {
            return "[" + item0.recodeStatus_Abbr + "]" + "[’" + item0.epgEventInfoR.start_time.ToString("yy/MM/dd") + "] " +
                item0.epgEventInfoR.ShortInfo.event_name;
        }

        /// <summary>
        /// 録画ログに保存してある、番組の説明。無ければnull
        /// </summary>
        static string getDescription(RecLogItem item0)
        {
            return (item0 == null || item0.epgEventInfoR == null || item0.epgEventInfoR.ShortInfo == null) ? null : item0.epgEventInfoR.ShortInfo.text_char;
        }

        /// <summary>
        /// 前後の記号を取り除く
        /// </summary>
        /// <param name="txtKey0"></param>
        /// <returns></returns>
        public static string trimKeyword(string txtKey0, string trimWord0 = "")
        {
            string txtKey1 = txtKey0.Trim();
            if (trimWord0 == "")
            {
                trimWord0 = trimWord;
            }
            trimWord0 = trimWord0.Trim();
            if (!string.IsNullOrEmpty(trimWord0))
            {
                trimWord0 += "|";
            }
            trimWord0 += _trimWord_NG;
            Regex rgx1 = new Regex(trimWord0, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace);
            string txtKey2 = rgx1.Replace(txtKey1, " ").Trim();

            return txtKey2;
        }

        void drawText(string text0)
        {
            drawText(new List<string>() { text0 });
        }

        void drawText(List<string> texts0)
        {
            drawText(richTextBox, texts0, _background);
        }

        void drawText(RichTextBox rtBox0, List<string> texts0, SolidColorBrush background0)
        {
            rtBox0.Document.Blocks.Clear();
            foreach (var text1 in texts0)
            {
                Paragraph paragraph1 =
                    new Paragraph(
                        new Run(text1))
                    {
                        Background = background0
                    };
                rtBox0.Document.Blocks.Add(paragraph1);
            }
        }

        void show() {
            GetCursorPos(out POINT mousePoint);
            // OwnerのDPIスケールを取得
            double dpiScale = 1.0;
            if (Owner != null) {
                PresentationSource source = PresentationSource.FromVisual(Owner);
                if (source != null) {
                    dpiScale = source.CompositionTarget.TransformToDevice.M11;
                }
            }
            // DPIスケールを考慮してWPF座標に変換
            double wpfX = mousePoint.X / dpiScale;
            double wpfY = mousePoint.Y / dpiScale;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = wpfX - 50;
            Top = wpfY - 50;
            base.ShowDialog();
        }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT {
            public int X;
            public int Y;
        }

        void hide()
        {
            this.Visibility = Visibility.Collapsed;
        }

        void reset()
        {
            menuItem_ChangeStatus_Recorded.IsEnabled = true;
            richTextBox_SelectedItem.Visibility = Visibility.Visible;
            _resultIDs.Clear();
            panel_Page.Visibility = Visibility.Collapsed;
            _epgEventInfo = null;
            _recFileInfo = null;
            _selectedRecLogItem = null;
            richTextBox.Document.Blocks.Clear();
        }

        #region - Property -
        #endregion

        double Right
        {
            get { return Left + Width; }
        }

        double Bottom
        {
            get { return Top + Height; }
        }

        DB_RecLog db_RecLog
        {
            get { return _mainWindow.recLogView.db_RecLog; }
        }

        public bool isTrimWordEditor
        {
            get { return this._isTrimWordEditor; }
            set
            {
                this._isTrimWordEditor = value;
                if (value)
                {
                    drawText(trimWord);
                    richTextBox.IsReadOnly = false;
                    panel_Page.Visibility = Visibility.Collapsed;   // ページを変えると、編集中のトリムワードが消える
                    panel_TrimWord.Visibility = Visibility.Visible;
                    richTextBox_SelectedItem.Visibility = Visibility.Visible;
                    if (_epgEventInfo != null)
                    {
                        if (_epgEventInfo.ShortInfo != null)
                        {
                            drawText(richTextBox_SelectedItem, new List<string>() { _epgEventInfo.ShortInfo.event_name }, _background);
                        }
                    }
                    else if (_recFileInfo != null)
                    {
                        drawText(richTextBox_SelectedItem, new List<string>() { _recFileInfo.Title }, _background);
                    }
                }
                else
                {
                    richTextBox.IsReadOnly = true;
                    panel_TrimWord.Visibility = Visibility.Hidden;
                    reset();
                }
            }
        }
        bool _isTrimWordEditor = false;

        static string trimWord
        {
            get
            {
                if (_trimWord == null)
                {
                    if (Settings.Instance.RecLog_TrimWord == null)
                    {
                        _trimWord = _trimWord_Default;
                    }
                    else
                    {
                        _trimWord = Settings.Instance.RecLog_TrimWord;
                    }
                }
                return _trimWord;
            }
            set { _trimWord = value; }
        }
        static string _trimWord = null;

        #region - Event Handler -
        #endregion

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            // EpgTimerとともに終了する
            e.Cancel = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            //
            switch (e.Key)
            {
                case Key.Escape:
                    Hide();
                    break;
            }
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            //
            if (isTrimWordEditor) { return; }
            //
            Point pnt_Client1 = Mouse.GetPosition(this);
            Point pnt_Screen1 = PointToScreen(pnt_Client1);

            double left1 = Left + border.Margin.Left;
            double right1 = Right - border.Margin.Right;
            double top1 = Top + border.Margin.Top;
            double bottom1 = Bottom - border.Margin.Bottom;

            if (pnt_Screen1.X < left1 || right1 < pnt_Screen1.X || pnt_Screen1.Y < top1 || bottom1 < pnt_Screen1.Y)
            {
                hide();
            }
        }

        void textBox_KeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    richTextBox_SelectedItem.Visibility = Visibility.Collapsed;
                    menuItem_ChangeStatus_Recorded.IsEnabled = false;
                    search(textBox.Text);
                    break;
            }
        }

        private void button_Page_Prev_Click(object sender, RoutedEventArgs e)
        {
            showPage(_page - 1);
        }

        private void button_Page_Next_Click(object sender, RoutedEventArgs e)
        {
            showPage(_page + 1);
        }

        void menuItem_ChangeStatus_Recorded_Click(object sender, RoutedEventArgs e)
        {
            DateTime lastUpdate1 = DateTime.Now;
            RecLogItem recLogItem1 = null;
            if (_epgEventInfo != null)
            {
                recLogItem1 = db_RecLog.exists(_epgEventInfo);
                if (recLogItem1 == null)
                {
                    recLogItem1 = new RecLogItem()
                    {
                        lastUpdate = lastUpdate1,
                        recodeStatus = RecLogItem.RecodeStatuses.録画完了,
                        epgEventInfoR = new EpgEventInfoR(_epgEventInfo, lastUpdate1)
                    };
                    db_RecLog.insert(recLogItem1);
                }
                else
                {
                    recLogItem1.recodeStatus = RecLogItem.RecodeStatuses.録画完了;
                    db_RecLog.update(recLogItem1);
                }
            }
            else if (_recFileInfo != null)
            {
                recLogItem1 = db_RecLog.exists(_recFileInfo);
                if (recLogItem1 == null)
                {
                    recLogItem1 = db_RecLog.insert(_recFileInfo, lastUpdate1);
                }
                else
                {
                    recLogItem1.recodeStatus = RecLogItem.RecodeStatuses.録画完了;
                    db_RecLog.update(recLogItem1);
                }
            }
            if (recLogItem1 != null)
            {
                string line1 = "[録]" + "[’" + recLogItem1.epgEventInfoR.start_time.ToString("yy/MM/dd") + "] " + recLogItem1.epgEventInfoR.ShortInfo.event_name;
                drawText(richTextBox_SelectedItem, new List<string>() { line1 }, _background_Selected);
                menuItem_ChangeStatus_NONE.IsEnabled = true;
                menuItem_ChangeStatus_Recorded.IsEnabled = false;
            }
        }

        private void menuItem_ChangeStatus_NONE_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedRecLogItem != null)
            {
                _selectedRecLogItem.recodeStatus = RecLogItem.RecodeStatuses.NONE;
                db_RecLog.delete(new RecLogItem[] { _selectedRecLogItem });
                drawText(richTextBox_SelectedItem, new List<string>() { "" }, _background_Selected);
                menuItem_ChangeStatus_NONE.IsEnabled = false;
                menuItem_ChangeStatus_Recorded.IsEnabled = true;
            }
        }

        private void richTextBox_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (_recFileInfo != null && 0 < _resultIDs.Count)
            {
                e.Handled = true;
            }
        }

        private void menu_TextBox_TrimWord_Click(object sender, RoutedEventArgs e)
        {
            isTrimWordEditor = true;
        }

        private void button_TrimWord_Save_Click(object sender, RoutedEventArgs e)
        {
            string text1 = new TextRange(richTextBox.Document.ContentStart, richTextBox.Document.ContentEnd).Text;
            Settings.Instance.RecLog_TrimWord = text1;
            Settings.SaveToXmlFile();
            trimWord = text1;

            isTrimWordEditor = false;
        }

        private void button_TrimWord_Test_Click(object sender, RoutedEventArgs e)
        {
            string text1 = new TextRange(richTextBox_SelectedItem.Document.ContentStart, richTextBox_SelectedItem.Document.ContentEnd).Text;
            string rgxStr1 = new TextRange(richTextBox.Document.ContentStart, richTextBox.Document.ContentEnd).Text;
            textBox.Text = trimKeyword(text1, rgxStr1);
        }

        private void button_TrimWord_Default_Click(object sender, RoutedEventArgs e)
        {
            drawText(_trimWord_Default);
        }

        private void button_TrimWord_Cancel_Click(object sender, RoutedEventArgs e)
        {
            isTrimWordEditor = false;
        }

    }
}
