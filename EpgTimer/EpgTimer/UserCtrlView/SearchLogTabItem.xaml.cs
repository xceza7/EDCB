using EpgTimer.Common;
using EpgTimer.DefineClass;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace EpgTimer.UserCtrlView
{
    /// <summary>
    /// ・DB_RecLogを使用
    /// ・自動予約登録更新に合わせて検索結果を更新
    /// ・
    /// </summary>
    public partial class SearchLogTabItem : UserControl
    {

        public event EventHandler tabHeaderChanged;

        ObservableCollection<SearchLogResultItem> _searchLogResultItems = new ObservableCollection<SearchLogResultItem>();
        List<DateItem> _dateItemList = new List<DateItem>();
        ObservableCollection<ContentKindInfo> _contentKindInfoList = new ObservableCollection<ContentKindInfo>();
        ObservableCollection<ServiceViewItem> _serviceList_Tere = new ObservableCollection<ServiceViewItem>();
        ObservableCollection<ServiceViewItem> _serviceList_BS = new ObservableCollection<ServiceViewItem>();
        ObservableCollection<ServiceViewItem> _serviceList_CS = new ObservableCollection<ServiceViewItem>();
        ObservableCollection<ServiceViewItem> _serviceList_1seg = new ObservableCollection<ServiceViewItem>();
        ObservableCollection<ServiceViewItem> _serviceList_Other = new ObservableCollection<ServiceViewItem>();

        ObservableCollection<SearchLogItem> _searchLogItems = new ObservableCollection<SearchLogItem>();
        DB_ProgramRating _db_ProgramRating = new DB_ProgramRating();
        DB_RecommendComment _db_RecommendComment = new DB_RecommendComment();
        /// <summary>このタブで評価かコメントを変えた回数</summary>
        int _ratingChangedCount = 0;
        /// <summary>「おすすめへのコメント」の欄に表示している番組。欄を出していなければnull</summary>
        SearchLogResultItem _commentItem = null;
        /// <summary>コメントを書き換えて、まだ保存していない</summary>
        bool _isCommentEdited = false;
        /// <summary>
        /// 編集中
        /// </summary>
        SearchLogNotWordItem _notWordItem = null;
        /// <summary>
        /// 編集を始めた時の、検索ログの内容。「検索」を押すと、編集中の条件が検索ログに入るので、キャンセルされたら元に戻す
        /// </summary>
        LogItemBackup _logItem_BeforeEdit = null;
        bool _isSearchedInEditor = false;
        /// <summary>
        /// 編集を始めた時の、DBの内容。保存する時に、他（他のPCのEpgTimer、MCP）で変えられていないかを確かめる
        /// </summary>
        DateTime _keyLastUpdate_BeforeEdit;
        List<SearchLogNotWordItem> _notWordItems_BeforeEdit = new List<SearchLogNotWordItem>();
        /// <summary>
        /// 編集を始めた時に、他で変えられた検索条件を読み込んだ。検索結果は、まだ前の条件のもの
        /// </summary>
        bool _isConditionReloaded = false;
        /// <summary>
        /// ListView.ItemsSource
        /// </summary>
        ObservableCollection<SearchLogNotWordItem> _notWordItems = new ObservableCollection<SearchLogNotWordItem>();
        SolidColorBrush _brush_Transparent = new SolidColorBrush(Colors.Transparent);
        SolidColorBrush _brush_Yellow = new SolidColorBrush(Colors.Yellow);
        BackgroundWorker _bgw_UpdateTabItem = new BackgroundWorker();
        BackgroundWorker _bgw_UpdateSearchResults = new BackgroundWorker();
        BackgroundWorker _bgw_UpdateReserveInfo = new BackgroundWorker();
        BackgroundWorker _bgw_UpdateResultDB = new BackgroundWorker();
        bool _isEpgUpdated = true;
        /// <summary>全て検索で、最後に起きた通信エラー(エラーが無ければCMD_SUCCESS)</summary>
        ErrCode _searchErr = ErrCode.CMD_SUCCESS;
        int _counter_ReserveInfoUpdated = 0;
        /// <summary>検索結果の状態を、予約の状態に合わせ済みか</summary>
        bool _isReserveInfoReflected = false;
        /// <summary>
        /// 録画が終わった知らせから、録画済みかを判定し直すまでの秒数。
        /// 録画ログを更新するのは、同じ知らせを受けた、ネットワークモードではないEpgTimer(別のPCのこともある)で、
        /// いつ終わるかは分からないので、間を空けて繰り返す
        /// </summary>
        static readonly int[] _rejudgeDelays = { 3, 10, 30 };
        /// <summary>録画が終わったので、録画済みかを判定し直す必要がある</summary>
        bool _isRecInfoUpdated = false;
        /// <summary>判定のし直しを始めた回数。繰り返している間に、次の知らせが来たことを見分ける</summary>
        int _rejudgeCount = 0;
        /// <summary>DBへの保存中に、もう一度保存するよう頼まれた(保存が終わったら、もう一度保存する)</summary>
        bool _isUpdateResultDBPending = false;
        /// <summary>隠した番組を選択から外している間は、1件外すごとに起きる選択の変更を処理しない</summary>
        bool _isDeselecting = false;
        SearchLogItem _logItem_Drag = null;
        MenuItem _menuItem_Move2Tab = new MenuItem() { Header = "タブ間移動" };
        MenuItem _menuItem_Move2Tab_None = new MenuItem() { Header = "(なし)" };
        /// <summary>
        /// 検索条件が変更された？
        /// </summary> 
        bool _isSearchLogItemEdited = false;
        /// <summary>
        /// 新しい検索ログを追加するために編集中？（検索を実行するまで、logItem_Editはnull）
        /// </summary> 
        bool _isAddingNew = false;
        MainWindow _mainWindow = Application.Current.MainWindow as MainWindow;

        #region - Constructor -
        #endregion

        public SearchLogTabItem()
        {
            InitializeComponent();
            //
            RegexWarning regexWarning1 = new RegexWarning(textBlock_Editor_RegexWarning, () =>
                RegexChecker.CheckKeywords(textBox_Editor_AndKey.Text, textBox_Editor_NotKey.Text, checkBox_Editor_regExpFlag.IsChecked == true, "検索ワード", "NOTワード"));
            textBox_Editor_AndKey.TextChanged += (sender, e) => regexWarning1.Update();
            textBox_Editor_NotKey.TextChanged += (sender, e) => regexWarning1.Update();
            checkBox_Editor_regExpFlag.Checked += (sender, e) => regexWarning1.Update();
            checkBox_Editor_regExpFlag.Unchecked += (sender, e) => regexWarning1.Update();
            //
            comboBox_Editor_Content.ItemsSource = CommonManager.ContentKindList;
            setServiceListView();
            comboBox_Editor_Filter_Genre.ItemsSource = CommonManager.ContentKindList;
            //
            init_bgw_UpdateResultDB();
            init_bgw_UpdateReserveInfo();
            init_bgw_UpdateTabItem();
            init_bgw_UpdateSearchResults();
            //
            listBox_Editor_Date.ItemsSource = _dateItemList;
            listBox_Editor_Content.ItemsSource = _contentKindInfoList;
            _contentKindInfoList.CollectionChanged += delegate { updateSearchLogName(); };
            listView_Edit_NotWord.ItemsSource = _notWordItems;
            listView_service_Tera.ItemsSource = _serviceList_Tere;
            listView_service_BS.ItemsSource = _serviceList_BS;
            listView_service_CS.ItemsSource = _serviceList_CS;
            //
            listView_serviceEditor_Tera.ItemsSource = _serviceList_Tere;
            listView_serviceEditor_BS.ItemsSource = _serviceList_BS;
            listView_serviceEditor_CS.ItemsSource = _serviceList_CS;
            //
            // 「おすすめ」は、並べ替えやスクロールをしても動かないよう、一覧とは別に、その上に固定する
            listBox_Recommend.ItemsSource = new ListCollectionView(_searchLogItems) { Filter = x1 => RecommendSource.isPinned((SearchLogItem)x1) };
            CollectionViewSource.GetDefaultView(_searchLogItems).Filter = x1 => !RecommendSource.isPinned((SearchLogItem)x1);
            listView_SearchLog.ItemsSource = _searchLogItems;
            listView_Result.ItemsSource = _searchLogResultItems;

            showRecommendReasonColumn(false);
            textBox_RecommendComment.MaxLength = RecommendCommentItem.COMMENT_MAXLENGTH;

            reset_ServiceEditor();
            //
            addMenuItems_OldBroadcasted(listView_SearchLog.ContextMenu);
            addMenuItems_OldBroadcasted(listView_SearchLog.Resources["itemMenu"] as ContextMenu);
        }

        /// <summary>
        /// 選択中の検索ログ。「おすすめ」と、一覧の検索ログを、同時に選択することはない
        /// </summary>
        List<SearchLogItem> getSelectedLogItems()
        {
            return listBox_Recommend.SelectedItems.Cast<SearchLogItem>().Concat(listView_SearchLog.SelectedItems.Cast<SearchLogItem>()).ToList();
        }

        void clearSelectedLogItem()
        {
            listBox_Recommend.SelectedItem = null;
            listView_SearchLog.SelectedItem = null;
        }

        /// <summary>
        /// 一覧での位置に合う並び順。「おすすめ」は数えない
        /// </summary>
        int getListOrder(int index0)
        {
            return index0 + 1 - _searchLogItems.Take(index0).Count(RecommendSource.isPinned);
        }

        /// <summary>
        /// 検索ログを、別の検索ログの位置に移す
        /// </summary>
        void moveSearchLogItem(SearchLogItem logItem0, SearchLogItem target0)
        {
            int index1 = _searchLogItems.IndexOf(target0);
            _searchLogItems.Remove(logItem0);
            _searchLogItems.Insert(index1, logItem0);
            //
            logItem0.listOrder = getListOrder(index1);
            target0.listOrder = getListOrder(_searchLogItems.IndexOf(target0));
            db_SearchLog.update(new List<SearchLogItem>() { logItem0, target0 });
            listView_SearchLog.SelectedItem = logItem0;
        }

        /// <summary>
        /// このタブに「おすすめ」があれば、別のタブに移す。このタブを削除する時に、チェックなどの状態を残すため。
        /// 移した先のタブの一覧には、次に表示した時に入る
        /// </summary>
        public void moveRecommendTo(long tabID0)
        {
            List<SearchLogItem> items1 = _searchLogItems.Where(RecommendSource.isPinned).ToList();
            foreach (SearchLogItem item1 in items1)
            {
                item1.tabID = tabID0;
                _searchLogItems.Remove(item1);
            }
            db_SearchLog.update(items1);
        }

        /// <summary>
        /// 放送が終わって日数が過ぎた検索結果を削除するメニュー(手動で削除、自動で削除の切り替え)を追加する。
        /// どちらも、このタブの、全ての検索ログが対象。
        /// 検索ログ一覧と、タブのタイトルの、右クリックメニューに追加する(SearchLogViewからも呼ぶ)
        /// </summary>
        public void addMenuItems_OldBroadcasted(ContextMenu menu0)
        {
            if (menu0 == null) { return; }
            //
            string days1 = DB_SearchLogResult.RETENTION_DAYS_BROADCASTED.ToString();
            MenuItem menuDelete1 = new MenuItem() { Header = "このタブの、放送後" + days1 + "日を過ぎた結果を削除…(_O)" };
            menuDelete1.Click += menu_SearchLog_DeleteOldBroadcasted_Click;
            MenuItem menuAuto1 = new MenuItem() { Header = "このタブの、放送後" + days1 + "日を過ぎた結果を自動で削除(_A)", IsCheckable = true };
            menuAuto1.Click += menu_SearchLog_AutoDeleteBroadcasted_Click;
            menu0.Items.Add(new Separator());
            menu0.Items.Add(menuDelete1);
            menu0.Items.Add(menuAuto1);
            menu0.Opened += delegate
            {
                menuAuto1.IsChecked = Settings.Instance.RecLog_SearchLog_IsAutoDeleteBroadcasted(tabInfo.ID);
            };
        }

        /// <summary>
        /// 放送が終わって日数が過ぎた検索結果を、このタブの、全ての検索ログから、手動で削除する
        /// </summary>
        private void menu_SearchLog_DeleteOldBroadcasted_Click(object sender, RoutedEventArgs e)
        {
            int days1 = DB_SearchLogResult.RETENTION_DAYS_BROADCASTED;
            long tabID1 = tabInfo.ID;
            string tabName1 = "タブ「" + tabInfo.header + "」";
            int count1 = db_SearchLog.countOldBroadcastedResults(tabID1);
            if (count1 < 0)
            {
                MessageBox.Show("検索結果の件数を数えられませんでした。", "検索結果の削除", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            if (count1 == 0)
            {
                MessageBox.Show(tabName1 + "には、放送が終わって" + days1 + "日が過ぎた検索結果は、ありません。", "検索結果の削除", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (MessageBox.Show(tabName1 + "の全ての検索ログで、放送が終わって" + days1 + "日が過ぎた検索結果が、" + count1 + "件あります。\n削除すると、元には戻せません。削除しますか？",
                "検索結果の削除", MessageBoxButton.OKCancel, MessageBoxImage.Exclamation, MessageBoxResult.Cancel) != MessageBoxResult.OK)
            {
                return;
            }
            Task.Run(() =>
            {
                int deleted1 = db_SearchLog.deleteOldBroadcastedResults(tabID1);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (deleted1 < 0)
                    {
                        MessageBox.Show("検索結果を削除できませんでした。", "検索結果の削除", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                    else
                    {
                        MessageBox.Show(tabName1 + "から、" + deleted1 + "件の検索結果を削除しました。", "検索結果の削除", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }));
            });
        }

        /// <summary>
        /// このタブの検索ログを保存するたびに、放送が終わって日数が過ぎた検索結果を自動で削除するかを切り替える
        /// </summary>
        private void menu_SearchLog_AutoDeleteBroadcasted_Click(object sender, RoutedEventArgs e)
        {
            Settings.Instance.RecLog_SearchLog_SetAutoDeleteBroadcasted(tabInfo.ID, ((MenuItem)sender).IsChecked);
            Settings.SaveToXmlFile();
        }

        #region - Method -
        #endregion

        public static ScrollViewer GetScrollViewer(DependencyObject o)
        {
            // Return the DependencyObject if it is a ScrollViewer
            if (o is ScrollViewer)
            {
                return o as ScrollViewer;
            }

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            {
                var child = VisualTreeHelper.GetChild(o, i);

                var result = GetScrollViewer(child);
                if (result == null)
                {
                    continue;
                }
                else
                {
                    return result;
                }
            }
            return null;
        }

        public void addSearchLogItem(List<SearchLogItem> searchLogItems0)
        {
            foreach (var item1 in searchLogItems0)
            {
                item1.listOrder = getListOrder(_searchLogItems.Count);
                _searchLogItems.Add(item1);
            }
        }

        public void deleteSearchLogItem_All()
        {
            deleteSearchLogItem(_searchLogItems, false);
        }

        public void showTagHeaderEditor()
        {
            border_ChangeHeader.Visibility = Visibility.Visible;
        }

        public void update_EpgData()
        {
            _isEpgUpdated = true;
        }

        public void update_ReserveInfo()
        {
            _counter_ReserveInfoUpdated++;
            if (IsVisible)
            {
                if (_bgw_UpdateReserveInfo.IsBusy)
                {
                    Trace.WriteLine("_bgw_UpdateReserveInfo.IsBusy");
                }
                else
                {
                    _bgw_UpdateReserveInfo.RunWorkerAsync();
                }
            }
        }

        /// <summary>
        /// 録画が終わった(録画結果が更新された)時に呼ぶ。表示していなければ、次に表示した時に判定し直す
        /// </summary>
        public void update_RecInfo()
        {
            _isRecInfoUpdated = true;
            if (IsVisible)
            {
                rejudgeAfterRecording(false);
            }
        }

        /// <summary>
        /// 録画が終わった番組の、別の放送(再放送など)に「録画完了」などの状態が付くよう、録画済みかを判定し直す。
        /// 予約は録画が終わると無くなるので、判定し直さないと、「(予)」の印が消えたまま、次の検索まで状態が付かない
        /// </summary>
        /// <param name="isNow0">最初の1回は、待たずに判定する</param>
        async void rejudgeAfterRecording(bool isNow0)
        {
            int count1 = ++_rejudgeCount;
            for (int i1 = 0; i1 < _rejudgeDelays.Length; i1++)
            {
                if (!isNow0 || 0 < i1)
                {
                    int previous1 = (i1 == 0) ? 0 : _rejudgeDelays[i1 - 1];
                    await Task.Delay(TimeSpan.FromSeconds(_rejudgeDelays[i1] - previous1));
                }
                if (count1 != _rejudgeCount) { return; }    // 次の知らせで始めた側に任せる
                if (!IsVisible) { return; }     // 次に表示した時に、判定し直す
                await rejudgeRecorded();
            }
            if (count1 == _rejudgeCount)
            {
                _isRecInfoUpdated = false;
            }
        }

        async Task rejudgeRecorded()
        {
            // 検索中は、検索結果が別のスレッドで入れ替えられている。検索の最後に判定するので、ここではしない
            if (_bgw_UpdateSearchResults.IsBusy) { return; }
            //
            // 登録せずに検索した結果は、_searchLogResultItemsにだけある
            List<SearchLogResultItem> items1 = _searchLogItems.SelectMany(x1 => x1.resultItems).Union(_searchLogResultItems)
                .Where(x1 => !x1.confirmed && x1.recodeStatus == RecLogItem.RecodeStatuses.NONE).ToList();
            // 予約済みの番組は、状態は変わらず、録画済みの印だけが付く
            List<SearchLogResultItem> items2 = _searchLogItems.SelectMany(x1 => x1.resultItems).Union(_searchLogResultItems)
                .Where(x1 => !x1.confirmed && x1.recodeStatus == RecLogItem.RecodeStatuses.予約済み).ToList();
            await Task.Run(() => db_SearchLog.searchTitleByRecLog(items1.Concat(items2).ToList(), true));
            //
            if (_bgw_UpdateSearchResults.IsBusy) { return; }
            if (items1.TrueForAll(x1 => x1.recodeStatus == RecLogItem.RecodeStatuses.NONE)) { return; }
            reflectRecordedExcluded();
            updateResultDB();
        }

        /// <summary>
        /// 検索結果の状態を、現在の予約に合わせる(メモリ上のみ。DBへの保存は、updateResultDB()で行う)。
        /// 予約一覧の読み込みに失敗している間は、何もしない(一覧が空なので、保存済みの「予約済み」が消えてしまう)。
        /// </summary>
        void reflectReserveStatusNow()
        {
            reflectReserveStatusNow(_searchLogItems.ToList());
        }

        void reflectReserveStatusNow(List<SearchLogItem> logItems0)
        {
            if (!CommonManager.Instance.DB.IsReserveInfoLoaded) { return; }
            SearchLogResultItem.reflectReserveStatus(logItems0, CommonManager.Instance.DB.ReserveList.Values);
        }

        void updateResultDB()
        {
            if (_bgw_UpdateResultDB.IsBusy)
            {
                // 保存中に頼まれた分(直後に終わった検索の結果など)を取りこぼさないよう、終わってから、もう一度保存する
                Trace.WriteLine("_bgw_UpdateResultDB.IsBusy");
                _isUpdateResultDBPending = true;
            }
            else
            {
                _bgw_UpdateResultDB.RunWorkerAsync();
            }
        }

        void init_bgw_UpdateSearchResults()
        {
            _bgw_UpdateSearchResults.WorkerReportsProgress = true;
            _bgw_UpdateSearchResults.DoWork += (object sender, DoWorkEventArgs e) =>
            {
                _searchErr = ErrCode.CMD_SUCCESS;
                e.Result = db_SearchLog.getSearchResults(_searchLogItems, searchWithErrorRecorded, _bgw_UpdateSearchResults);
                judgeRecorded(_searchLogItems.ToList());
            };
            _bgw_UpdateSearchResults.ProgressChanged += (object sender, ProgressChangedEventArgs e) =>
            {
                progressBar_Search.Value = e.ProgressPercentage;
            };
            _bgw_UpdateSearchResults.RunWorkerCompleted += (object sender, RunWorkerCompletedEventArgs e) =>
            {
                List<SearchLogItem> failedItems1 = (e.Error == null ? e.Result as List<SearchLogItem> : null) ?? _searchLogItems.ToList();
                // 検索に失敗した検索ログがある間は「検索済み」にせず、次に表示するときに、もう一度検索する
                _isEpgUpdated = (0 < failedItems1.Count);
                reflectReserveStatusNow();  // 状態は録画ログから作り直されるので、現在の予約を優先させる
                refreshSearchResults();
                reflectRecordedExcluded();  // 検索中に切り替えられていることがある
                updateResultDB();
                if (0 < failedItems1.Count)
                {
                    showSearchFailed(failedItems1);
                }
            };
        }

        /// <summary>
        /// 検索に失敗した検索ログを知らせる。
        /// 失敗した検索ログの検索結果は、前回のままで変わらない(表示が古い・0件になっていることがある)。
        /// </summary>
        void showSearchFailed(List<SearchLogItem> failedItems0)
        {
            const int maxNames1 = 10;
            string names1 = string.Join("、", failedItems0.Take(maxNames1).Select(x1 => "「" + x1.name + "」"));
            if (maxNames1 < failedItems0.Count)
            {
                names1 += " ほか" + (failedItems0.Count - maxNames1) + "件";
            }
            string cause1;
            if (_searchErr != ErrCode.CMD_SUCCESS)
            {
                cause1 = CommonManager.GetErrCodeText(_searchErr) ?? "EpgTimerSrvとの通信中にエラーが発生しました。";
            }
            else
            {
                cause1 = "検索中にエラーが発生しました。";
            }
            MessageBox.Show(cause1 + "\n\n検索できなかった検索ログ(検索結果は前回のままです):\n" + names1
                + "\n\n次にこのタブを表示するときに、もう一度検索します。",
                "検索ログの検索", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        /// <summary>
        /// 全て検索用。バックグラウンドのスレッドから呼ばれるので、メッセージは出さず、失敗の原因だけ控える。
        /// </summary>
        /// <returns>成功したらtrue</returns>
        bool searchWithErrorRecorded(SearchLogItem logItem0)
        {
            ErrCode err1 = search(logItem0);
            if (err1 != ErrCode.CMD_SUCCESS)
            {
                _searchErr = err1;
                return false;
            }
            return true;
        }

        void init_bgw_UpdateTabItem()
        {
            _bgw_UpdateTabItem.DoWork += delegate
            {
                foreach (var logItem1 in db_SearchLog.selectByTab(tabInfo.ID))
                {
                    if (!_searchLogItems.Contains(logItem1))
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            _searchLogItems.Add(logItem1);
                        }));
                    }
                }
            };
        }

        void init_bgw_UpdateReserveInfo()
        {
            _bgw_UpdateReserveInfo.RunWorkerCompleted += delegate
            {
                updateResultDB();
            };
            _bgw_UpdateReserveInfo.DoWork += delegate
            {
                while (0 < _counter_ReserveInfoUpdated)
                {
                    _counter_ReserveInfoUpdated = 0;
                    //
                    List<SearchLogItem> searchLogItems1;
                    if (logItem_Edit != null && !_searchLogItems.Contains(logItem_Edit))
                    {  // 登録せずに検索を実行した場合にも予約ステータスを表示させる
                        searchLogItems1 = new List<SearchLogItem>(_searchLogItems);
                        searchLogItems1.Add(logItem_Edit);
                    }
                    else
                    {
                        searchLogItems1 = _searchLogItems.ToList();
                    }
                    if (CommonManager.Instance.DB.IsReserveInfoLoaded)
                    {
                        SearchLogResultItem.reflectReserveStatus(searchLogItems1, CommonManager.Instance.DB.ReserveList.Values);
                        _isReserveInfoReflected = true;
                    }
                }
            };
        }

        void init_bgw_UpdateResultDB()
        {
            _bgw_UpdateResultDB.WorkerReportsProgress = true;
            _bgw_UpdateResultDB.DoWork += delegate
            {
                db_SearchLog.updateSearchResult(_searchLogItems, _bgw_UpdateResultDB);
            };
            _bgw_UpdateResultDB.ProgressChanged += (object sender, ProgressChangedEventArgs e) =>
            {
                progressBar_DB.Value = e.ProgressPercentage;
            };
            _bgw_UpdateResultDB.RunWorkerCompleted += delegate
            {
                panel_Progress_Search.Visibility = Visibility.Collapsed;
                panel_Progress_DB.Visibility = Visibility.Collapsed;
                changeVisibility_Resutltems();
                if (_isUpdateResultDBPending)
                {
                    _isUpdateResultDBPending = false;
                    updateResultDB();
                }
            };
        }

        void searchAll()
        {
            if (_bgw_UpdateSearchResults.IsBusy)
            {
                Trace.WriteLine("_bgw_UpdateSearchResults.IsBusy");
            }
            else
            {
                progressBar_Search.Value = 0;
                progressBar_Search.Maximum = _searchLogItems.Count;
                panel_Progress_Search.Visibility = Visibility.Visible;
                progressBar_DB.Value = 0;
                progressBar_DB.Maximum = _searchLogItems.Count;
                panel_Progress_DB.Visibility = Visibility.Visible; ;
                _bgw_UpdateSearchResults.RunWorkerAsync();
            }
        }

        public void setServiceListView()
        {
            // サービス
            _serviceList_Tere.Clear();
            _serviceList_BS.Clear();
            _serviceList_CS.Clear();
            _serviceList_1seg.Clear();
            _serviceList_Other.Clear();
            foreach (EpgServiceInfo serviceInfo1 in ChSet5.ChListSelected)
            {
                ServiceViewItem svcItem1 = new ServiceViewItem(serviceInfo1);
                // 地デジ
                if ((0x7880 <= serviceInfo1.ONID && serviceInfo1.ONID <= 0x7FE8) &&
                    (serviceInfo1.service_type == 0x01 || serviceInfo1.service_type == 0xA5))
                {
                    svcItem1.IsSelected = (checkBox_Editor_Tere.IsChecked == true);
                    _serviceList_Tere.Add(svcItem1);
                }
                // BS
                if (serviceInfo1.ONID == 0x04 &&
                    (serviceInfo1.service_type == 0x01 || serviceInfo1.service_type == 0xA5))
                {
                    svcItem1.IsSelected = (checkBox_Editor_BS.IsChecked == true);
                    _serviceList_BS.Add(svcItem1);
                }
                // CS
                if ((serviceInfo1.ONID == 0x06 || serviceInfo1.ONID == 0x07) &&
                    (serviceInfo1.service_type == 0x01 || serviceInfo1.service_type == 0xA5))
                {
                    svcItem1.IsSelected = (checkBox_Editor_CS.IsChecked == true);
                    _serviceList_CS.Add(svcItem1);
                }
                // 1seg
                if ((0x7880 <= serviceInfo1.ONID && serviceInfo1.ONID <= 0x7FE8)
                    //&& item.ServiceInfo.partialReceptionFlag == 1
                    )
                {
                    _serviceList_1seg.Add(svcItem1);
                }
                // other
                if (serviceInfo1.ONID != 0x04 &&
                    serviceInfo1.ONID != 0x06 &&
                    serviceInfo1.ONID != 0x07 &&
                    !(0x7880 <= serviceInfo1.ONID && serviceInfo1.ONID <= 0x7FE8))
                {
                    _serviceList_Other.Add(svcItem1);
                }
            }
        }

        void setLogItem2Editor(SearchLogItem logItem0, bool isShowEditor0 = true)
        {
            if (logItem0 == null) { return; }
            if (logItem0.epgSearchKeyInfoS == null) { return; } // 検索ログアイテムをダブルクリックするとNullReferenceExceptionが発生することがあった。原因不明
            //
            reloadCondition_BeforeEdit(logItem0);
            logItem_Edit = logItem0;
            _isAddingNew = false;
            clearEditor();

            var searchKey1 = logItem0.epgSearchKeyInfoS;
            textBox_Editor_AndKey.Text = searchKey1.andKey;
            textBox_Editor_NotKey.Text = searchKey1.notKey;
            checkBox_Editor_regExpFlag.IsChecked = (searchKey1.regExpFlag == 1);
            checkBox_Editor_aimaiFlag.IsChecked = (searchKey1.aimaiFlag == 1);
            checkBox_Editor_titleOnlyFlag.IsChecked = (searchKey1.titleOnlyFlag == 1);
            checkBox_Editor_caseFlag.IsChecked = (searchKey1.caseFlag == 1);

            foreach (EpgContentData item in searchKey1.contentList)
            {
                ContentKindInfo cki1;
                if (CommonManager.ContentKindDictionary.TryGetValue(item.Key, out cki1))
                {
                    _contentKindInfoList.Add(cki1);
                }
            }
            checkBox_Editor_notContent.IsChecked = (searchKey1.notContetFlag == 1);

            // 検索ワードとジャンルから作られる名前と比べるので、それらをセットした後で行う
            checkBox_Editor_SearchLogName.IsChecked = (logItem0.name == searchKey1.andKey || logItem0.name == getDefaultSearchLogName());
            textBox_Editor_SeachLogName.Text = logItem0.name;
            updateSearchLogName();
            if (RecommendSource.isPinned(logItem0))
            {
                // 検索ワードを変えると「おすすめ」でなくなるので、ほかの条件だけを変えられるようにする
                checkBox_Editor_SearchLogName.IsChecked = false;
                textBox_Editor_SeachLogName.Text = logItem0.name;
                setEditorWordEnabled(false);
            }

            foreach (var item in _serviceList_Tere.Concat(_serviceList_BS).Concat(_serviceList_CS).Concat(_serviceList_1seg).Concat(_serviceList_Other))
            {
                item.IsSelected = (searchKey1.serviceList.Contains((long)item.Key));
            }

            foreach (EpgSearchDateInfo info in searchKey1.dateList)
            {
                //String viewText = "";

                //viewText = CommonManager.DayOfWeekDictionary[info.startDayOfWeek].DisplayName + " " + info.startHour.ToString("00") + ":" + info.startMin.ToString("00") +
                //    " ～ " + CommonManager.Instance.DayOfWeekDictionary[info.endDayOfWeek].DisplayName + " " + info.endHour.ToString("00") + ":" + info.endMin.ToString("00");

                DateItem item = new DateItem(info);
                //item.ViewText = viewText;

                _dateItemList.Add(item);
            }
            listBox_Editor_Date.Items.Refresh();
            checkBox_Editor_notDate.IsChecked = (searchKey1.notDateFlag == 1);

            switch (searchKey1.freeCAFlag)
            {
                case 1:
                    radioButton_free_2.IsChecked = true;
                    break;
                case 2:
                    radioButton_free_3.IsChecked = true;
                    break;
                default:
                    radioButton_free_1.IsChecked = true;
                    break;
            }

            textBox_Editor_chkDurationMin.Text = searchKey1.chkDurationMin.ToString();
            textBox_Editor_chkDurationMax.Text = searchKey1.chkDurationMax.ToString();

            _notWordItems.Clear();
            foreach (var item in logItem0.notWordItems_Get())
            {
                _notWordItems.Add(item.clone());    // キャンセルできるよう、「検索」や「更新」を押すまで、元のNotワードは変えない
            }
            keepLogItem_BeforeEdit(logItem0);

            if (isShowEditor0)
            {
                showEditor(updateButtonText0: "更新");
            }

            _isSearchLogItemEdited = false;
        }

        /// <summary>
        /// 検索条件とNotワードは、他で変えられていることがあるので、編集を始める時に、DBから読み直す
        /// </summary>
        void reloadCondition_BeforeEdit(SearchLogItem logItem0)
        {
            DateTime keyLastUpdate1 = logItem0.epgSearchKeyInfoS.lastUpdate;
            List<SearchLogNotWordItem> notWordItems1 = logItem0.notWordItems_Get().ToList();
            _isConditionReloaded = false;
            if (0 <= logItem0.ID)
            {
                string error1;
                // 読めなかった時は、今の内容で編集を始める。保存する時に、DBの内容と比べるので、上書きはしない
                if (db_SearchLog.reloadCondition(logItem0, out error1) == DB_SearchLog.conditionResults.success)
                {
                    _isConditionReloaded = (logItem0.epgSearchKeyInfoS.lastUpdate != keyLastUpdate1
                        || !DB_SearchLog.isSameNotWords(notWordItems1, logItem0.notWordItems_Get().ToList()));
                }
            }
            _keyLastUpdate_BeforeEdit = logItem0.epgSearchKeyInfoS.lastUpdate;
            _notWordItems_BeforeEdit = logItem0.notWordItems_Get().Select(x1 => x1.clone()).ToList();
        }

        void showEditor_New()
        {
            logItem_Edit = null;
            _isAddingNew = true;
            _isConditionReloaded = false;
            clearEditor();
            showEditor(updateButtonText0: "追加");
        }

        void showEditor(bool isShow0 = true, string updateButtonText0 = null)
        {
            clear_searchLogResultItems();
            //
            if (isShow0)
            {
                panel_Editor.Visibility = Visibility.Visible;
                panel_SearchLog.Visibility = Visibility.Collapsed;
            }
            else
            {
                clearSelectedLogItem();
                panel_Editor.Visibility = Visibility.Collapsed;
                panel_SearchLog.Visibility = Visibility.Visible;
            }
            if (!string.IsNullOrEmpty(updateButtonText0))
            {
                button_Editor_UpdateSearchLogItem.Content = updateButtonText0;
            }
        }

        /// <summary>
        /// 検索ログ名と検索ワードを、変えられるようにする
        /// </summary>
        void setEditorWordEnabled(bool isEnabled0)
        {
            textBox_Editor_AndKey.IsEnabled = isEnabled0;
            checkBox_Editor_SearchLogName.IsEnabled = isEnabled0;
            textBox_Editor_SeachLogName.IsEnabled = isEnabled0 && checkBox_Editor_SearchLogName.IsChecked != true;
        }

        void clearEditor()
        {
            setEditorWordEnabled(true);
            textBox_Editor_SeachLogName.Clear();
            checkBox_Editor_SearchLogName.IsChecked = true;
            textBox_Editor_AndKey.Clear();
            textBox_Editor_NotKey.Clear();
            checkBox_Editor_aimaiFlag.IsChecked = false;
            checkBox_Editor_caseFlag.IsChecked = false;
            checkBox_Editor_regExpFlag.IsChecked = false;
            checkBox_Editor_titleOnlyFlag.IsChecked = false;

            checkBox_Editor_notDate.IsChecked = false;
            toggleButtot_Editor_Mon.IsChecked = false;
            toggleButtot_Editor_Tue.IsChecked = false;
            toggleButtot_Editor_Wed.IsChecked = false;
            toggleButtot_Editor_Thu.IsChecked = false;
            toggleButtot_Editor_Fri.IsChecked = false;
            toggleButtot_Editor_Sat.IsChecked = false;
            toggleButtot_Editor_Sun.IsChecked = false;
            textBox_Edit_Time_Start.Text = "00:00";
            textBox_Edit_Time_End.Text = "23:59";
            _dateItemList.Clear();
            listBox_Editor_Date.Items.Refresh();
            textBox_Editor_chkDurationMax.Text = "0";
            textBox_Editor_chkDurationMin.Text = "0";

            comboBox_Editor_Content.SelectedIndex = 0;
            checkBox_Editor_notContent.IsChecked = false;
            _contentKindInfoList.Clear();

            toggleButton_Editor_Service.IsChecked = true;
            tabControl_Edit_Service.SelectedIndex = 0;
            checkBox_Editor_Tere.IsChecked = true;
            checkBox_Editor_BS.IsChecked = true;
            checkBox_Editor_CS.IsChecked = true;
            foreach (var item in _serviceList_Tere)
            {
                item.IsSelected = true;
            }
            foreach (var item in _serviceList_BS)
            {
                item.IsSelected = true;
            }
            foreach (var item in _serviceList_CS)
            {
                item.IsSelected = true;
            }

            radioButton_free_1.IsChecked = true;

            restoreNotWordEditor();
            _notWordItem = null;
            _notWordItems.Clear();
            textBox_Edit_NotWord.Text = null;
            comboBox_Editor_Filter_Genre.SelectedItem = null;

            _isSearchLogItemEdited = false;
        }

        void keepLogItem_BeforeEdit(SearchLogItem logItem0)
        {
            _isSearchedInEditor = false;
            _logItem_BeforeEdit = new LogItemBackup()
            {
                epgSearchKeyInfoS = logItem0.epgSearchKeyInfoS,
                lastUpdate = logItem0.lastUpdate,
                notWordItems = logItem0.notWordItems_Get().ToList(),
                resultItems = logItem0.resultItems.ToList()
            };
        }

        /// <summary>
        /// 編集中に「検索」を押していても、検索ログを、編集を始めた時の条件と検索結果に戻す
        /// </summary>
        void restoreLogItem_BeforeEdit(SearchLogItem logItem0)
        {
            if (!_isSearchedInEditor || _logItem_BeforeEdit == null) { return; }
            //
            _isSearchedInEditor = false;
            logItem0.epgSearchKeyInfoS = _logItem_BeforeEdit.epgSearchKeyInfoS;
            logItem0.lastUpdate = _logItem_BeforeEdit.lastUpdate;
            logItem0.notWordItem_Replace(_logItem_BeforeEdit.notWordItems);
            logItem0.resultItems.Clear();
            foreach (var item in _logItem_BeforeEdit.resultItems)
            {
                item.epgSearchKeyInfo = logItem0.epgSearchKeyInfoS;
                logItem0.resultItems.Add(item);
            }
        }

        /// <summary>
        /// 検索ワードが無く、ジャンルだけが指定されているか
        /// </summary>
        bool isGenreOnly()
        {
            return string.IsNullOrWhiteSpace(textBox_Editor_AndKey.Text) && 0 < _contentKindInfoList.Count;
        }

        /// <summary>
        /// 検索ログ名の既定値。検索ワード、またはジャンルだけの時は「[ジャンル名]」
        /// </summary>
        string getDefaultSearchLogName()
        {
            if (!isGenreOnly())
            {
                string andKey1 = textBox_Editor_AndKey.Text;
                if (DB_SearchLog.NAME_MAXLENGTH < andKey1.Length)
                {
                    andKey1 = andKey1.Substring(0, DB_SearchLog.NAME_MAXLENGTH - 1) + "…";
                }
                return andKey1;
            }
            //
            EpgSearchKeyInfo searchKey1 = new EpgSearchKeyInfo()
            {
                contentList = _contentKindInfoList.Select(x1 => x1.Data).ToList(),
                notContetFlag = (byte)(checkBox_Editor_notContent.IsChecked == true ? 1 : 0)
            };
            string name1 = CommonManager.ConvertJyanruText(searchKey1);
            if (DB_SearchLog.NAME_MAXLENGTH < name1.Length)
            {
                // ジャンルが多いとDBの列に入りきらない
                name1 = name1.Substring(0, DB_SearchLog.NAME_MAXLENGTH - 2) + "…]";
            }
            return name1;
        }

        /// <summary>
        /// 「検索ワードを使用」（ジャンルだけの時は「ジャンルを使用」）がチェックされていれば、検索ログ名を既定値にする
        /// </summary>
        void updateSearchLogName()
        {
            checkBox_Editor_SearchLogName.Content = isGenreOnly() ? "ジャンルを使用" : "検索ワードを使用";
            if (checkBox_Editor_SearchLogName.IsChecked == true)
            {
                textBox_Editor_SeachLogName.Text = getDefaultSearchLogName();
            }
        }

        void deleteSelectedItem_Editor_Content()
        {
            List<ContentKindInfo> ckiList1 = new List<ContentKindInfo>();
            foreach (ContentKindInfo item1 in listBox_Editor_Content.SelectedItems)
            {
                ckiList1.Add(item1);
            }
            foreach (var item1 in ckiList1)
            {
                _contentKindInfoList.Remove(item1);
            }
        }

        void deleteSelectedItem_Editor_Date()
        {
            foreach (DateItem item1 in listBox_Editor_Date.SelectedItems)
            {
                _dateItemList.Remove(item1);
            }
            listBox_Editor_Date.Items.Refresh();
        }

        void enableButton(Button button0, Border border0, bool isEnabled0)
        {
            button0.IsEnabled = isEnabled0;
            if (isEnabled0)
            {
                border0.BorderBrush = _brush_Yellow;
            }
            else
            {
                border0.BorderBrush = _brush_Transparent;
            }
        }

        /// <summary>
        /// 検索して、検索結果を入れ替える。失敗したときは、検索結果を変えない。
        /// </summary>
        /// <returns>CMD_SUCCESS以外は、EpgTimerSrvとの通信の失敗</returns>
        ErrCode search(SearchLogItem logItem0)
        {
            var epgList1 = new List<EpgEventInfo>();
            Dictionary<EpgEventInfo, string> reasons1 = null;
            ErrCode err = RecommendSource.isRecommend(logItem0.epgSearchKeyInfoS)
                ? RecommendSource.search(logItem0, ref epgList1, out reasons1)
                : CommonManager.CreateSrvCtrl().SendSearchPg(new List<EpgSearchKeyInfo>() { logItem0.epgSearchKeyInfoS }, ref epgList1);
            if (err != ErrCode.CMD_SUCCESS) return err;
            //
            List<SearchLogResultItem> resultList1 = new List<SearchLogResultItem>();
            List<SearchLogResultItem> oldResults1 = logItem0.resultItems.ToList();
            DateTime lastUpdate1 = DateTime.Now;
            logItem0.lastUpdate = lastUpdate1;
            foreach (EpgEventInfo epg1 in epgList1)
            {
                if (epg1.isBroadcasted()) { continue; }
                if (logItem0.matchFilteringCondition(epg1)) { continue; }
                //
                SearchLogResultItem result1 = null;
                foreach (var item in oldResults1.Where(x1 => x1.epgEventInfoR.Equals(epg1)))
                {
                    result1 = item;
                    break;
                }
                if (result1 == null)
                {
                    result1 = new SearchLogResultItem(logItem0, epg1, lastUpdate1);
                }
                else
                {
                    oldResults1.Remove(result1);
                    result1.epgSearchKeyInfo = logItem0.epgSearchKeyInfoS;
                    result1.epgEventInfoR = new EpgEventInfoR(epg1, lastUpdate1);
                }
                string reason1;
                if (reasons1 != null && reasons1.TryGetValue(epg1, out reason1)) { result1.recommendReason = reason1; }
                result1.updateReserveInfo();
                resultList1.Add(result1);
            }
            resultList1.Sort((x1, x2) =>
            {
                return x1.epgEventInfoR.start_time.CompareTo(x2.epgEventInfoR.start_time);
            });
            // 裏で検索している間も、一覧の検索ログは選択できる。入れ替えている途中の検索結果を読まれないよう、画面のスレッドで入れ替える
            Dispatcher.Invoke(new Action(() =>
            {
                // Clear()では、件数を数えるためのイベントの登録が外れない
                while (0 < logItem0.resultItems.Count)
                {
                    logItem0.resultItems.RemoveAt(logItem0.resultItems.Count - 1);
                }
                foreach (var item in resultList1)
                {
                    logItem0.resultItems.Add(item);
                }
            }));
            return ErrCode.CMD_SUCCESS;
        }

        void openReserveDialog()
        {
            SearchLogResultItem resultItem1 = listView_Result.SelectedItem as SearchLogResultItem;
            if (resultItem1 == null) { return; }
            //
            resultItem1.epgEventInfoR.openReserveDialog(this);
        }

        void deleteSearchLogItem(ICollection<SearchLogItem> logItemList0, bool isConfirm0 = true)
        {
            if (!isConfirm0
                || MessageBox.Show("削除しますか？", "確認", MessageBoxButton.OKCancel) == MessageBoxResult.OK)
            {
                foreach (SearchLogItem item1 in logItemList0.ToArray())
                {
                    db_SearchLog.delete(item1);
                    _searchLogItems.Remove(item1);
                }
            }
        }

        /// <summary>
        /// 検索結果が録画済みかどうかを、番組名で録画ログと照合して、状態に反映する(メモリ上のみ)。検索の直後に呼ぶ。
        /// 予約済みの番組の再放送の印も付ける
        /// </summary>
        void judgeRecorded(IEnumerable<SearchLogItem> logItems0)
        {
            if (CommonManager.Instance.DB.IsReserveInfoLoaded)
            {
                SearchLogResultItem.markReservedRerun(logItems0, CommonManager.Instance.DB.ReserveList.Values);
            }
            db_SearchLog.searchTitleByRecLog(logItems0.SelectMany(x1 => x1.resultItems).ToList(), true);
            reflectRatings(logItems0, _db_ProgramRating.loadIndex());
            reflectRecommendComments(logItems0, _db_RecommendComment.load());
        }

        /// <summary>
        /// 検索結果の番組に、保存されている評価を付ける。評価は番組ごとなので、検索結果の行とは別に保存している
        /// </summary>
        /// <param name="index0">読めなかった時(null)は、何もしない</param>
        void reflectRatings(IEnumerable<SearchLogItem> logItems0, ProgramRatingIndex index0)
        {
            if (index0 == null) { return; }
            //
            foreach (var item1 in logItems0.SelectMany(x1 => x1.resultItems).ToList())
            {
                ProgramRatingItem rating1 = index0.find(item1.epgEventInfoR);
                item1.rating = (rating1 == null) ? null : rating1.ratingBefore;
            }
        }

        /// <summary>
        /// 「おすすめ番組」の検索結果に、保存されているコメントを付ける
        /// </summary>
        /// <param name="comments0">読めなかった時(null)は、何もしない</param>
        static void reflectRecommendComments(IEnumerable<SearchLogItem> logItems0, List<RecommendCommentItem> comments0)
        {
            if (comments0 == null) { return; }
            //
            foreach (var item1 in logItems0.Where(x1 => RecommendSource.isRecommend(x1.epgSearchKeyInfoS)).SelectMany(x1 => x1.resultItems).ToList())
            {
                if (item1.isRecommendCommentUnsaved) { continue; }
                RecommendCommentItem comment1 = comments0.Find(x1 => ProgramRatingItem.isSameBroadcast(x1.epgEventInfo, item1.epgEventInfoR));
                item1.recommendComment = (comment1 == null) ? null : comment1.comment;
            }
        }

        /// <summary>
        /// おすすめの理由と、コメントの欄を、選択中の番組に合わせる。別の番組に変わる時は、書いている途中のコメントを保存する
        /// </summary>
        /// <param name="item0">おすすめの理由が無い番組と、nullの時は隠す</param>
        void showRecommendComment(SearchLogResultItem item0)
        {
            if (item0 != null && item0.recommendReason == null) { item0 = null; }
            //
            bool isSame1 = (_commentItem != null && _commentItem.Equals(item0));
            if (!isSame1) { saveRecommendComment(); }
            _commentItem = item0;
            panel_RecommendComment.Visibility = (item0 == null) ? Visibility.Collapsed : Visibility.Visible;
            string reason1 = (item0 == null) ? string.Empty : "おすすめの理由: " + item0.recommendReason;
            if (textBox_RecommendReason.Text != reason1) { textBox_RecommendReason.Text = reason1; }    // 文字を選択していることがある
            // 裏での検索などの後に、同じ番組で呼ばれた時は、書いている途中のコメントを残す
            if (!isSame1 || !_isCommentEdited) { resetRecommendComment(); }
        }

        /// <summary>
        /// コメントの欄を、書き換える前に戻す
        /// </summary>
        void resetRecommendComment()
        {
            string text1 = (_commentItem == null) ? string.Empty : _commentItem.recommendComment ?? string.Empty;
            if (textBox_RecommendComment.Text != text1) { textBox_RecommendComment.Text = text1; }
            _isCommentEdited = (_commentItem != null && _commentItem.isRecommendCommentUnsaved);
            showRecommendCommentState();
        }

        void showRecommendCommentState()
        {
            bool isFailed1 = (_commentItem != null && _commentItem.isRecommendCommentUnsaved);
            textBlock_RecommendComment_State.Text = isFailed1 ? "保存失敗" : _isCommentEdited ? "Enterで保存" : null;
            textBlock_RecommendComment_State.Foreground = isFailed1 ? Brushes.Red : Brushes.Gray;
        }

        /// <summary>
        /// 書き換えたコメントを保存する。空にした時は、削除する
        /// </summary>
        void saveRecommendComment()
        {
            if (_commentItem == null || !_isCommentEdited) { return; }
            //
            string text1 = textBox_RecommendComment.Text.Trim();
            if (_commentItem.isRecommendCommentUnsaved || text1 != (_commentItem.recommendComment ?? string.Empty))
            {
                _commentItem.isRecommendCommentUnsaved = !_db_RecommendComment.save(_commentItem.epgEventInfoR, text1, _commentItem.recommendReason,
                    RecommendSource.findResult(_commentItem.epgEventInfoR, _commentItem.recommendReason));
                _commentItem.recommendComment = text1;
                _ratingChangedCount++;
            }
            _isCommentEdited = _commentItem.isRecommendCommentUnsaved;
            showRecommendCommentState();
        }

        /// <summary>
        /// 選択中の番組の、見る前の評価を変える。1と2は、見送る番組なので、チェック済みにする
        /// </summary>
        /// <param name="rating0">nullは取り消し</param>
        void changeRating(int? rating0)
        {
            RatingComboBox.closeDropDown();
            //
            // チェックして隠れた番組が、選択されたままになっていることがある
            List<SearchLogResultItem> items1 = listView_Result.SelectedItems.Cast<SearchLogResultItem>().Where(x1 => x1.isVisible).ToList();
            if (items1.Count == 0) { return; }
            //
            List<ProgramRatingItem> ratings1 = _db_ProgramRating.save(items1.Select(x1 => (EpgEventInfo)x1.epgEventInfoR).ToList(), false, rating0);
            if (ratings1 == null)
            {
                MessageBox.Show(DB_ProgramRating.saveErrorMessage, "評価", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _ratingChangedCount++;
            // 同じ番組は、他の検索ログの検索結果にも、同じ評価を表示する。
            // 検索中は、検索結果が別のスレッドで入れ替えられているので、選択中のものだけにする(検索が終わった時に、全て読み直す)
            List<SearchLogResultItem> items2 = new List<SearchLogResultItem>(items1);
            if (!_bgw_UpdateSearchResults.IsBusy)
            {
                items2.AddRange(_searchLogItems.SelectMany(x1 => x1.resultItems));
            }
            foreach (var item1 in items2)
            {
                ProgramRatingItem rating1 = ratings1.Find(x1 => ProgramRatingItem.isSameBroadcast(x1.epgEventInfo, item1.epgEventInfoR));
                if (rating1 != null) { item1.rating = rating1.ratingBefore; }
            }
            //
            if (rating0 == null || 2 < rating0) { return; }
            List<SearchLogResultItem> unchecked1 = items1.Where(x1 => !x1.confirmed).ToList();
            if (unchecked1.Count == 0) { return; }
            foreach (var item1 in unchecked1)
            {
                item1.confirmed = true;
            }
            updateResultItem_ConfirmedProperty(unchecked1);
            if (!isShowConfirmedResult)
            {
                selectNextVisibleResult(items1);
            }
        }

        /// <summary>
        /// 隠した番組の、次に表示されている番組を選択する(無ければ、前の番組)。続けてキーで操作できるよう、フォーカスも移す
        /// </summary>
        void selectNextVisibleResult(List<SearchLogResultItem> hiddenItems0)
        {
            List<SearchLogResultItem> items1 = listView_Result.Items.Cast<SearchLogResultItem>().ToList();  // 並べ替えた後の、表示の順
            int index1 = hiddenItems0.Max(x1 => items1.IndexOf(x1));
            SearchLogResultItem next1 = items1.Skip(index1 + 1).FirstOrDefault(x1 => x1.isVisible)
                ?? items1.Take(index1 + 1).LastOrDefault(x1 => x1.isVisible);
            listView_Result.SelectedItem = next1;
            if (next1 == null) { return; }
            //
            listView_Result.ScrollIntoView(next1);
            focusSelectedResult();
        }

        void focusSelectedResult()
        {
            if (listView_Result.SelectedItem == null) { return; }
            //
            listView_Result.UpdateLayout();
            ListViewItem listViewItem1 = listView_Result.ItemContainerGenerator.ContainerFromItem(listView_Result.SelectedItem) as ListViewItem;
            if (listViewItem1 != null)
            {
                listViewItem1.Focus();
            }
        }

        /// <summary>
        /// 「録画済みは除く」の設定(全てのタブで共通)を、このタブの表示に反映する
        /// </summary>
        void reflectRecordedExcluded()
        {
            checkBox_Result_ExcludeRecorded.IsChecked = Settings.Instance.RecLog_SearchLog_IsRecordedExcluded;
            // 検索中は、検索結果が別のスレッドで入れ替えられているので数えない(検索が終わった時に、もう一度呼ばれる)
            if (!_bgw_UpdateSearchResults.IsBusy)
            {
                foreach (var logItem1 in _searchLogItems)
                {
                    logItem1.setResult_NewProperty();
                }
            }
            changeVisibility_Resutltems();
        }

        void changeVisibility_Resutltems()
        {
            int recordedCount1 = 0;
            int reservedRerunCount1 = 0;
            foreach (var item1 in _searchLogResultItems)
            {
                if (item1.isHiddenAsRecorded)
                {
                    item1.isVisible = false;
                    if (isShowConfirmedResult || !item1.confirmed)
                    {
                        if (item1.isReservedRerun)
                        {
                            reservedRerunCount1++;
                        }
                        else
                        {
                            recordedCount1++;
                        }
                    }
                }
                else if (isShowConfirmedResult)
                {
                    item1.isVisible = true;
                }
                else
                {
                    item1.isVisible = !item1.confirmed;
                    if (item1.confirmed && item1 == listView_Result.SelectedItem)
                    {
                        panel_Epg.Visibility = Visibility.Collapsed;
                    }
                }
            }
            showRecommendReasonColumn(_searchLogResultItems.Any(x1 => x1.recommendReason != null));
            List<string> hidden1 = new List<string>();
            if (0 < recordedCount1) { hidden1.Add("録画済み " + recordedCount1 + "件"); }
            if (0 < reservedRerunCount1) { hidden1.Add("予約済みの再放送 " + reservedRerunCount1 + "件"); }
            textBlock_Result_RecordedHidden.Text = (hidden1.Count == 0) ? null : string.Join("、", hidden1) + "を非表示";
            deselectHiddenAsRecorded();
        }

        /// <summary>
        /// 「おすすめの理由」の列は、理由のある番組を表示している間だけ出す
        /// </summary>
        void showRecommendReasonColumn(bool isShow0)
        {
            int index1 = gridView_Result.Columns.IndexOf(gridViewColumn_RecommendReason);
            if (isShow0 && index1 < 0)
            {
                gridView_Result.Columns.Insert(Math.Min(_index_RecommendReasonColumn, gridView_Result.Columns.Count), gridViewColumn_RecommendReason);
            }
            else if (!isShow0 && 0 <= index1)
            {
                _index_RecommendReasonColumn = index1;      // 列の順番は、ドラッグで変えられる
                gridView_Result.Columns.RemoveAt(index1);
            }
        }

        /// <summary>
        /// 録画済みとして隠した番組を、選択から外す(見えないまま、予約などの操作の対象にしない)
        /// </summary>
        void deselectHiddenAsRecorded()
        {
            List<SearchLogResultItem> items1 = listView_Result.SelectedItems.Cast<SearchLogResultItem>().Where(x1 => x1.isHiddenAsRecorded).ToList();
            if (items1.Count == 0) { return; }
            //
            _isDeselecting = true;
            try
            {
                foreach (var item1 in items1)
                {
                    listView_Result.SelectedItems.Remove(item1);
                }
            }
            finally
            {
                _isDeselecting = false;
            }
            showSelectedEpg();
        }

        /// <summary>
        /// 選択中の番組の番組情報を表示する
        /// </summary>
        void showSelectedEpg()
        {
            SearchLogResultItem resultItem1 = listView_Result.SelectedItem as SearchLogResultItem;
            showRecommendComment(resultItem1);
            if (resultItem1 == null)
            {
                panel_Epg.Visibility = Visibility.Collapsed;
            }
            else
            {
                panel_Epg.Visibility = Visibility.Visible;
                richTextBox_Epg.Document = resultItem1.getFlowDocumentOfEpg();
            }
        }

        void showSearchResults()
        {
            checkBox_Result_Confirmed.IsChecked = false;
            clear_searchLogResultItems();
            foreach (SearchLogItem logItem1 in getSelectedLogItems())
            {
                foreach (var resultItem1 in logItem1.resultItems)
                {
                    _searchLogResultItems.Add(resultItem1);
                }
            }
            changeVisibility_Resutltems();
        }

        /// <summary>
        /// 検索ログの一覧を、DBから読み直したものに入れ替える。見ている途中で表示が消えないよう、選択を残す
        /// </summary>
        void replaceSearchLogItems(List<SearchLogItem> logItems0)
        {
            List<SearchLogItem> selected1 = getSelectedLogItems();
            bool isFocused1 = listBox_Recommend.IsKeyboardFocusWithin || listView_SearchLog.IsKeyboardFocusWithin;
            _isSelectionSyncing = true;
            try
            {
                _searchLogItems.Clear();
                foreach (var logItem1 in logItems0)
                {
                    _searchLogItems.Add(logItem1);
                }
                foreach (var logItem1 in logItems0.Where(x1 => selected1.Contains(x1)))
                {
                    if (RecommendSource.isPinned(logItem1))
                    {
                        listBox_Recommend.SelectedItem = logItem1;
                    }
                    else
                    {
                        listView_SearchLog.SelectedItems.Add(logItem1);
                    }
                }
            }
            finally
            {
                _isSelectionSyncing = false;
            }
            if (selected1.Count == 0) { return; }
            //
            refreshSearchResults();
            if (isFocused1)
            {
                focusSelectedRow(0 <= listBox_Recommend.SelectedIndex ? listBox_Recommend : listView_SearchLog);
            }
        }

        /// <summary>
        /// 検索結果の一覧を、選択中の検索ログの、今の検索結果に合わせる。裏での検索や、DBからの読み直しの後に使う。
        /// 見ている途中で表示が消えないよう、変わった番組だけを入れ替えて、選択、スクロールの位置、並べ替えを残す
        /// </summary>
        void refreshSearchResults()
        {
            // 編集中は、編集画面で検索した結果が表示されている。サービスの編集中は、検索結果を表示していない
            if (panel_Editor.Visibility == Visibility.Visible || toggleButton_ServieEditMode.IsChecked == true) { return; }
            //
            List<SearchLogResultItem> items1 = getSelectedLogItems().SelectMany(x1 => x1.resultItems).ToList();
            List<SearchLogResultItem> selected1 = listView_Result.SelectedItems.Cast<SearchLogResultItem>().ToList();
            bool isFocused1 = listView_Result.IsKeyboardFocusWithin;
            // 一番上に見えている番組。無くなる時は、その次の番組。先頭を見ている時は、先頭のままにする
            ScrollViewer scroll1 = findScrollViewer(listView_Result);
            SearchLogResultItem top1 = (scroll1 == null || scroll1.VerticalOffset < 1) ? null
                : listView_Result.Items.Cast<SearchLogResultItem>().Skip((int)scroll1.VerticalOffset).FirstOrDefault(x1 => items1.Contains(x1));
            //
            _isDeselecting = true;
            try
            {
                for (int i1 = _searchLogResultItems.Count - 1; 0 <= i1; i1--)
                {
                    if (!items1.Contains(_searchLogResultItems[i1])) { _searchLogResultItems.RemoveAt(i1); }
                }
                for (int i1 = 0; i1 < items1.Count; i1++)
                {
                    int index1 = i1;
                    while (index1 < _searchLogResultItems.Count && !_searchLogResultItems[index1].Equals(items1[i1])) { index1++; }
                    if (index1 == _searchLogResultItems.Count)
                    {
                        _searchLogResultItems.Insert(i1, items1[i1]);
                        continue;
                    }
                    if (index1 != i1) { _searchLogResultItems.Move(index1, i1); }
                    if (!ReferenceEquals(_searchLogResultItems[i1], items1[i1])) { _searchLogResultItems[i1] = items1[i1]; }
                }
                while (items1.Count < _searchLogResultItems.Count) { _searchLogResultItems.RemoveAt(_searchLogResultItems.Count - 1); }
                //
                List<SearchLogResultItem> selected2 = selected1.Select(x1 => items1.Find(x2 => x2.Equals(x1))).Where(x1 => x1 != null).ToList();
                if (!selected2.SequenceEqual(listView_Result.SelectedItems.Cast<SearchLogResultItem>()))
                {
                    listView_Result.SelectedItems.Clear();
                    foreach (var item1 in selected2) { listView_Result.SelectedItems.Add(item1); }
                }
            }
            finally
            {
                _isDeselecting = false;
            }
            changeVisibility_Resutltems();
            refreshSelectedEpg();
            //
            if (top1 != null)
            {
                listView_Result.UpdateLayout();
                scroll1.ScrollToVerticalOffset(listView_Result.Items.IndexOf(items1.Find(x1 => x1.Equals(top1))));
            }
            if (isFocused1) { focusSelectedRow(listView_Result); }
        }

        /// <summary>
        /// 番組情報の表示を、今の内容に合わせる。文字を選択していることがあるので、変わっていなければ、そのままにする
        /// </summary>
        void refreshSelectedEpg()
        {
            SearchLogResultItem resultItem1 = listView_Result.SelectedItem as SearchLogResultItem;
            if (resultItem1 == null)
            {
                showSelectedEpg();
                return;
            }
            showRecommendComment(resultItem1);
            FlowDocument doc1 = resultItem1.getFlowDocumentOfEpg(), doc2 = richTextBox_Epg.Document;
            if (new TextRange(doc1.ContentStart, doc1.ContentEnd).Text == new TextRange(doc2.ContentStart, doc2.ContentEnd).Text) { return; }
            //
            double offset1 = richTextBox_Epg.VerticalOffset;
            richTextBox_Epg.Document = doc1;
            richTextBox_Epg.ScrollToVerticalOffset(offset1);
        }

        static ScrollViewer findScrollViewer(DependencyObject parent0)
        {
            for (int i1 = 0; i1 < VisualTreeHelper.GetChildrenCount(parent0); i1++)
            {
                DependencyObject child1 = VisualTreeHelper.GetChild(parent0, i1);
                // 列見出しにも、横のスクロール用のものがある
                ScrollViewer scroll1 = child1 as ScrollViewer;
                if (scroll1 == null || !scroll1.CanContentScroll) { scroll1 = findScrollViewer(child1); }
                if (scroll1 != null) { return scroll1; }
            }
            return null;
        }

        /// <summary>
        /// 行が作り直されると、キーボードの入力先でなくなるので、選択中の行に戻す
        /// </summary>
        static void focusSelectedRow(ListBox list0)
        {
            if (list0.SelectedItem == null) { return; }
            //
            list0.UpdateLayout();
            ListBoxItem row1 = list0.ItemContainerGenerator.ContainerFromItem(list0.SelectedItem) as ListBoxItem;
            if (row1 != null && !row1.IsKeyboardFocusWithin) { row1.Focus(); }
        }

        void changeRecordStatus(RecLogItem.RecodeStatuses status0)
        {
            List<SearchLogResultItem> list1 = new List<SearchLogResultItem>();
            foreach (SearchLogResultItem item in listView_Result.SelectedItems)
            {
                item.recodeStatus = status0;
                list1.Add(item);
            }
            db_SearchLog.update_RecodeStatus(list1);
            changeVisibility_Resutltems();
        }

        /// <summary>
        /// Notワードを追加した検索ログを検索し直して、検索結果を表示する
        /// </summary>
        /// <param name="isSave0">検索結果をDBに保存する（Notワードは、addNotWord()で登録済み）。編集中の検索ログは、「追加」「更新」が押された時に保存するので、falseにする</param>
        void search_AddNotWord(List<SearchLogItem> searchLogItems0, bool isSave0)
        {
            if (searchLogItems0.Count == 0) { return; }     // 追加できたNotWordが無い
            //
            ObservableCollection<SearchLogResultItem> searchLogResultItems1 = new ObservableCollection<SearchLogResultItem>();
            ErrCode err1 = ErrCode.CMD_SUCCESS;
            if (isSave0)
            {
                // 他で変えられた検索条件があれば、それで検索する。削除されていれば、保存しない（登録し直してしまうため）
                searchLogItems0 = searchLogItems0.Where(reloadCondition_BeforeSearch).ToList();
            }
            foreach (var logItem1 in searchLogItems0)
            {
                ErrCode err2 = search(logItem1);
                if (err2 != ErrCode.CMD_SUCCESS)
                {
                    err1 = err2;
                }
                foreach (var resultItem1 in logItem1.resultItems)
                {
                    searchLogResultItems1.Add(resultItem1);
                }
            }
            judgeRecorded(searchLogItems0);
            CommonManager.CmdErrMsgTypical(err1, "検索");   // 失敗した検索ログがあれば、1回だけ知らせる
            if (isSave0)
            {
                saveSearchLogItems(searchLogItems0);
            }
            Dispatcher.BeginInvoke(new Action(() => {
                listView_Result.ItemsSource = _searchLogResultItems = searchLogResultItems1;
                changeVisibility_Resutltems();
            }));
        }

        bool reloadCondition_BeforeSearch(SearchLogItem logItem0)
        {
            string error1;
            DB_SearchLog.conditionResults res1 = db_SearchLog.reloadCondition(logItem0, out error1);
            if (res1 != DB_SearchLog.conditionResults.success)
            {
                showSaveFailed("「" + logItem0.name + "」\n" + (res1 == DB_SearchLog.conditionResults.notFound ? "この検索ログは、他で削除されています。" : error1));
            }
            return res1 == DB_SearchLog.conditionResults.success;
        }

        /// <summary>
        /// 検索ログにNotワードを追加する。画面の一覧も書き換えるので、画面のスレッドで呼ぶ。
        /// 編集中の検索ログに追加した時は、「追加」「更新」が押されるまで、DBに保存しない
        /// </summary>
        void addNotWord(ref List<SearchLogItem> searchLogItems0, SearchLogResultItem resultItem0, string notWord0, bool isTitleOnly0)
        {
            SearchLogNotWordItem notWordItem1;
            if (logItem_Edit != null)
            {
                if (logItem_Edit.addNotWord(out notWordItem1, notWord0, isTitleOnly0))
                {
                    _isSearchedInEditor = true;     // キャンセルされたら、編集を始めた時に戻す
                    addLog("編集中の「" + logItem_Edit.name + "」にNotWord「" + notWordItem1.word + "」を追加");
                    add2NotWordItems(notWordItem1.clone());
                    if (searchLogItems0.Count == 0)
                    {
                        searchLogItems0.Add(logItem_Edit);
                    }
                }
            }
            else
            {
                SearchLogItem logItem1 = _searchLogItems.Where(x1 => x1.ID == resultItem0.searchLogItemID).First();
                if (logItem1.addNotWord(out notWordItem1, notWord0, isTitleOnly0))
                {
                    addLog("「" + logItem1.name + "」にNotWord「" + notWordItem1.word + "」を追加");
                    if (!searchLogItems0.Contains(logItem1))
                    {
                        searchLogItems0.Add(logItem1);
                    }
                    if (0 < notWordItem1.searchLogID)
                    {
                        db_SearchLog.insertNotWordItem(notWordItem1);
                    }
                }
            }
        }

        /// <summary>
        /// 追加してNotWorrdでSort
        /// </summary>
        /// <param name="notWordItem0"></param>
        void add2NotWordItems(SearchLogNotWordItem notWordItem0)
        {
            List<SearchLogNotWordItem> notWordItemList1 = _notWordItems.ToList();
            notWordItemList1.Add(notWordItem0);
            _notWordItems.Clear();
            foreach (var item in notWordItemList1.OrderBy(x1 => x1.word))
            {
                _notWordItems.Add(item);
            }
            _isSearchLogItemEdited = true;
        }

        void deleteNotWordItem()
        {
            List<SearchLogNotWordItem> notWordItemList1 = new List<SearchLogNotWordItem>();
            foreach (SearchLogNotWordItem notWordItem1 in listView_Edit_NotWord.SelectedItems)
            {
                notWordItemList1.Add(notWordItem1);
            }
            foreach (var notWordItem1 in notWordItemList1)
            {
                _notWordItems.Remove(notWordItem1);
            }
            _isSearchLogItemEdited = true;
        }

        void editNotWordItem(SearchLogNotWordItem notWordItem0)
        {
            if (notWordItem0 == null) { return; }
            //
            cancelEditNotWordItem();
            _notWordItem = notWordItem0;
            if (_notWordItem.isFilteringByGanre)
            {
                comboBox_Editor_Filter_Genre.SelectedItem = _notWordItem.contentKindInfo;
            }
            else
            {
                textBox_Edit_NotWord.Text = _notWordItem.word;
            }
            _notWordItems.Remove(notWordItem0);
            _isSearchLogItemEdited = true;
        }

        /// <summary>
        /// 編集するために一覧から外したNotワードを、「追加」が押されないまま他の操作に移る時に、元のまま一覧に戻す
        /// </summary>
        void cancelEditNotWordItem()
        {
            if (_notWordItem == null) { return; }
            //
            add2NotWordItems(_notWordItem);
            _notWordItem = null;
            textBox_Edit_NotWord.Text = null;
            comboBox_Editor_Filter_Genre.SelectedItem = null;
        }

        EpgSearchKeyInfoS getEpgSearchKeyInfoFromEditor(long epgSearchKeyInfoID0)
        {
            EpgSearchKeyInfoS searchKey1 = new EpgSearchKeyInfoS()
            {
                lastUpdate = DateTime.Now,
                ID = epgSearchKeyInfoID0,
                andKey = textBox_Editor_AndKey.Text,
                notKey = textBox_Editor_NotKey.Text,
                regExpFlag = (byte)(checkBox_Editor_regExpFlag.IsChecked == true ? 1 : 0),
                aimaiFlag = (byte)(checkBox_Editor_aimaiFlag.IsChecked == true ? 1 : 0),
                titleOnlyFlag = (byte)(checkBox_Editor_titleOnlyFlag.IsChecked == true ? 1 : 0),
                caseFlag = (byte)(checkBox_Editor_caseFlag.IsChecked == true ? 1 : 0)
            };
            //
            searchKey1.contentList = _contentKindInfoList.Select(info1 => info1.Data).DeepClone();
            searchKey1.notContetFlag = (byte)(checkBox_Editor_notContent.IsChecked == true ? 1 : 0);
            // サービス
            foreach (ServiceViewItem item1 in listView_service_Tera.Items)
            {
                if (item1.IsSelected == true)
                {
                    searchKey1.serviceList.Add((Int64)item1.Key);
                }
            }
            foreach (ServiceViewItem item1 in listView_service_BS.Items)
            {
                if (item1.IsSelected == true)
                {
                    searchKey1.serviceList.Add((Int64)item1.Key);
                }
            }
            foreach (ServiceViewItem item1 in listView_service_CS.Items)
            {
                if (item1.IsSelected == true)
                {
                    searchKey1.serviceList.Add((Int64)item1.Key);
                }
            }
            // Date
            searchKey1.dateList.Clear();
            foreach (DateItem item1 in listBox_Editor_Date.Items)
            {
                searchKey1.dateList.Add(item1.DateInfo);
            }
            searchKey1.notDateFlag = (byte)(checkBox_Editor_notDate.IsChecked == true ? 1 : 0);
            //
            if (radioButton_free_2.IsChecked == true)
            {
                //無料
                searchKey1.freeCAFlag = 1;
            }
            else if (radioButton_free_3.IsChecked == true)
            {
                //有料
                searchKey1.freeCAFlag = 2;
            }
            else
            {
                searchKey1.freeCAFlag = 0;
            }
            //
            searchKey1.chkDurationMin = MenuUtil.MyToNumerical(textBox_Editor_chkDurationMin, Convert.ToUInt16, ushort.MinValue);
            searchKey1.chkDurationMax = MenuUtil.MyToNumerical(textBox_Editor_chkDurationMax, Convert.ToUInt16, ushort.MinValue);

            return searchKey1;
        }

        void hideSelectedService()
        {
            ListView listView1 = (ListView)tabControl_Edit_Service.SelectedContent;
            List<ServiceViewItem> hiddenList1 = new List<ServiceViewItem>();
            foreach (ServiceViewItem item1 in listView1.SelectedItems)
            {
                item1.IsSelected = false;
                hiddenList1.Add(item1);
            }
            if (0 < hiddenList1.Count)
            {
                foreach (ServiceViewItem item1 in hiddenList1)
                {
                    ObservableCollection<ServiceViewItem> ServiceViewItems1 = listView1.ItemsSource as ObservableCollection<ServiceViewItem>;
                    ServiceViewItems1.Remove(item1);
                }
            }
        }

        void restoreNotWordEditor()
        {
            border_Edit_SearchWord.Visibility = Visibility.Visible;
            panel_Content_Service.Visibility = Visibility.Visible;
            border_Edit_Date.Visibility = Visibility.Visible;
            border_Edit_Scramble.Visibility = Visibility.Visible;
            //
            var scrollViewer_ListView1 = GetScrollViewer(listView_Edit_NotWord);
            if (scrollViewer_ListView1 != null)
            {
                scrollViewer_ListView1.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            }
            gridViewColumn_Edit_NotWord_Word.Width = 100;
        }

        void clear_searchLogResultItems()
        {
            _searchLogResultItems.Clear();
            textBlock_Result_RecordedHidden.Text = null;
            listView_Result.clearSortDescriptions();
        }

        void addGenre2NotWord(ContentKindInfo info0)
        {
            if (info0 == null) { return; }
            //
            if (_notWordItem == null)
            {
                _notWordItem = new SearchLogNotWordItem();
            }
            _notWordItem.contentKindInfo = info0;
            if (_notWordItems.Where(x1 => x1.contentKindInfo == _notWordItem.contentKindInfo).Count() == 0)
            {
                add2NotWordItems(_notWordItem);
                listView_Edit_NotWord.SelectedItem = _notWordItem;
                listView_Edit_NotWord.ScrollIntoView(_notWordItem);
            }
            //
            comboBox_Editor_Filter_Genre.SelectedItem = null;
            _notWordItem = null;
            _isSearchLogItemEdited = true;
        }

        void reset_ServiceEditor()
        {
            toggleButton_serviceEditor_All.IsChecked = false;
            foreach (var item in new CheckBox[] { checkBox_serviceEditor_Tere, checkBox_serviceEditor_BS, checkBox_serviceEditor_CS })
            {
                item.IsChecked = false;
            }
        }

        /// <summary>
        /// 新しい検索ログの登録と、登録済みの検索ログの検索結果の保存。登録済みの検索条件は変えない（saveCondition）。保存できなかった時は、メッセージで知らせる。バックグラウンドのスレッドからも呼べる
        /// </summary>
        /// <returns>新規に登録した件数</returns>
        int saveSearchLogItems(List<SearchLogItem> searchLogItems0)
        {
            string error1;
            int count_NewItem1 = db_SearchLog.updateOrInsert(searchLogItems0, out error1);
            if (error1 != null)
            {
                showSaveFailed(error1);
            }
            return count_NewItem1;
        }

        /// <summary>
        /// 保存できなかったことを知らせる。バックグラウンドのスレッドからも呼べる
        /// </summary>
        void showSaveFailed(string error0)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                MessageBox.Show("データベースに保存できませんでした。\n\n" + error0, "検索ログの保存", MessageBoxButton.OK, MessageBoxImage.Warning);
            }));
        }

        /// <summary>
        /// 編集した、登録済みの検索ログの、名前、検索条件、Notワードを保存する。保存できた時だけ、検索ログ（メモリ上）も変える。
        /// 編集を始めた後に、他で変えられていれば、保存しない
        /// </summary>
        DB_SearchLog.conditionResults saveCondition(SearchLogItem logItem0, string name0, ICollection<SearchLogNotWordItem> notWordItems0, out string error0)
        {
            EpgSearchKeyInfoS key1 = getEpgSearchKeyInfoFromEditor(logItem0.epgSearchKeyInfoS.ID);
            key1.lastUpdate = DateTime.Parse(DateTime.Now.ToString(DB.timeStampStrFormat));     // DBと同じ値にする(誤差切り捨て)
            SearchLogItem edited1 = new SearchLogItem(logItem0.tabID) { ID = logItem0.ID, name = name0, epgSearchKeyInfoS = key1 };
            edited1.notWordItem_Replace(notWordItems0);
            DB_SearchLog.conditionResults res1 = db_SearchLog.updateCondition(edited1, _keyLastUpdate_BeforeEdit, _notWordItems_BeforeEdit, out error0);
            if (res1 == DB_SearchLog.conditionResults.success)
            {
                logItem0.name = name0;
                logItem0.lastUpdate = key1.lastUpdate;
                logItem0.epgSearchKeyInfoS = key1;
                logItem0.notWordItem_Replace(notWordItems0);
            }
            return res1;
        }

        void update_SearchLogItem_Service()
        {
            if (logItem_Edit == null) { return; }
            //
            SearchLogItem logItem1 = logItem_Edit;
            logItem_Edit = null;
            string error1;
            switch (saveCondition(logItem1, logItem1.name, _notWordItems_BeforeEdit, out error1))
            {
                case DB_SearchLog.conditionResults.conflict:
                    showSaveFailed("「" + logItem1.name + "」\n編集している間に、他で検索条件が変えられました。もう一度選ぶと、今の条件が表示されます。");
                    break;
                case DB_SearchLog.conditionResults.notFound:
                    showSaveFailed("「" + logItem1.name + "」\nこの検索ログは、他で削除されています。");
                    break;
                case DB_SearchLog.conditionResults.error:
                    showSaveFailed("「" + logItem1.name + "」\n" + error1);
                    break;
            }
        }

        void addLog(string log0)
        {
            return;
            //
            string log1 = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + log0;
            listBox_DebugLog.Dispatcher.BeginInvoke(new Action(() =>
            {
                listBox_DebugLog.Items.Insert(0, log1);
                while (2000 < listBox_DebugLog.Items.Count)
                {
                    listBox_DebugLog.Items.RemoveAt(listBox_DebugLog.Items.Count - 1);
                }
            }));
        }

        #region - Property -
        #endregion

        public DB_SearchLog db_SearchLog { get; set; }

        public SearchLogView searchLogView { get; set; }

        public SearchLogTabInfo tabInfo
        {
            get { return _tabInfo; }
            set
            {
                _tabInfo = value;
                if (value != null)
                {
                    textBox_TabHeader.Text = value.header;
                }
            }
        }
        SearchLogTabInfo _tabInfo = null;

        public List<TabItem> tabItems { get; set; }

        public DB_RecLog db_RecLog { get; set; }

        RecLogWindow recLogWindow
        {
            get
            {
                if (_recLogWindow == null)
                {
                    _recLogWindow = new RecLogWindow(Window.GetWindow(this));
                }
                return _recLogWindow;
            }
        }
        RecLogWindow _recLogWindow = null;

        bool isShowConfirmedResult
        {
            get { return (toggleButton_Result_ShowConfirmed.IsChecked == true); }
            set { toggleButton_Result_ShowConfirmed.IsChecked = value; }
        }

        bool isUpdateView_Doing
        {
            get { return _isUpdateView_Doing; }
            set
            {
                _isUpdateView_Doing = value;
                if (value)
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        messagePanel.Visibility = Visibility.Visible;
                    }));
                }
                else
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        messagePanel.Visibility = Visibility.Collapsed;
                    }));
                }
            }
        }
        bool _isUpdateView_Doing = false;
        bool _isSelectionSyncing = false;
        int _index_RecommendReasonColumn = 0;

        SearchLogItem logItem_Edit
        {
            get { return this._logItem_Edit; }
            set
            {
                this._logItem_Edit = value;
                string val1 = "null";
                if (value != null)
                {
                    val1 = value.name;
                }
                addLog("logItem_Editプロパティに「" + val1 + "」をセット");
            }
        }
        SearchLogItem _logItem_Edit = null;

        #region - Event Handler -
        #endregion

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            toggleButton_Editor_Service.IsChecked = true;
        }

        private void UserControl_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!IsVisible)
            {
                toggleButton_ServieEditMode.IsChecked = false;
                saveRecommendComment();
            }
            else
            {
                reflectReserveStatusNow();  // DBの読み直しを待たず、すぐに表示へ反映する
                reflectRecordedExcluded();  // 別のタブで切り替えられていることがある
                // 「おすすめ」がどこにも無ければ、最初のタブに用意する。放送局の一覧がまだ無ければ、次に表示した時に行う
                List<long> recommendServices1 = new List<long>();
                if (tabItems == null || tabItems.Count == 0 || tabItems[0].Content == this)
                {
                    HashSet<ulong> keys1 = RecommendSource.getServiceKeys();
                    recommendServices1.AddRange(_serviceList_Tere.Concat(_serviceList_BS).Concat(_serviceList_CS).Where(x1 => keys1.Contains(x1.Key)).Select(x1 => (long)x1.Key));
                }
                System.Threading.Tasks.Task.Factory.StartNew(() =>
                {
                    if (isUpdateView_Doing) { return; }
                    isUpdateView_Doing = true;
                    //
                    bool isUpdated1 = false;
                    List<SearchLogItem> searchLogItems1 = db_SearchLog.selectByTab(tabInfo.ID);
                    bool isRecommendInserted1 = false;
                    if (0 < recommendServices1.Count && !searchLogItems1.Any(x1 => RecommendSource.isPinned(x1) && x1.name == RecommendSource.LogName)
                        && db_SearchLog.pinRecommend(RecommendSource.createLogItem(tabInfo.ID, recommendServices1), out isRecommendInserted1))
                    {
                        searchLogItems1 = db_SearchLog.selectByTab(tabInfo.ID);
                        isUpdated1 = true;
                    }
                    if (searchLogItems1.Count != _searchLogItems.Count)
                    {
                        isUpdated1 = true;
                    }
                    else
                    {
                        foreach (var logItem1 in _searchLogItems)
                        {
                            if (!searchLogItems1.Exists(x1 => x1.ID == logItem1.ID && x1.lastUpdate == logItem1.lastUpdate))
                            {
                                isUpdated1 = true;
                                break;
                            }
                        }
                    }
                    if (isUpdated1 && !_isEpgUpdated)
                    {
                        // 「録画済みの可能性あり」の印は、DBに保存していない。このあと検索をしない時は、ここで付け直す
                        db_SearchLog.markSimilarRecorded(searchLogItems1.SelectMany(x1 => x1.resultItems).ToList());
                    }
                    int ratingChangedCount1 = _ratingChangedCount;
                    ProgramRatingIndex ratingIndex1 = _db_ProgramRating.loadIndex();
                    List<RecommendCommentItem> comments1 = _db_RecommendComment.load();
                    reflectRecommendComments(searchLogItems1, comments1);
                    //
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        // 検索中・保存中に一覧を入れ替えると、検索済みの検索ログが、DBから読み直した古い状態に戻り、
                        // 検索結果が消えてしまう(その状態が、そのまま保存される)ので、終わるまで入れ替えない
                        if (isUpdated1 && !_bgw_UpdateSearchResults.IsBusy && !_bgw_UpdateResultDB.IsBusy)
                        {
                            replaceSearchLogItems(searchLogItems1);
                        }
                        if (!_bgw_UpdateSearchResults.IsBusy)
                        {
                            // 評価とコメントは、別のタブや他のPCで変わっていることがあるので、毎回付け直す
                            if (ratingChangedCount1 != _ratingChangedCount)
                            {
                                ratingIndex1 = _db_ProgramRating.loadIndex();   // 読んでいる間に、変えられた
                                comments1 = _db_RecommendComment.load();
                            }
                            reflectRatings(_searchLogItems, ratingIndex1);
                            reflectRecommendComments(_searchLogItems, comments1);
                            showRecommendComment(listView_Result.SelectedItem as SearchLogResultItem);
                        }
                        //
                        if (_isEpgUpdated || isRecommendInserted1)
                        {
                            searchAll();
                        }
                        else if (0 < _counter_ReserveInfoUpdated
                            || CommonManager.Instance.DB.IsReserveInfoLoaded && (isUpdated1 || !_isReserveInfoReflected))
                        {
                            // 保存されている状態は、予約の変更を取りこぼしていることがあるので、表示するときに合わせ直す
                            update_ReserveInfo();
                        }
                        if (_isRecInfoUpdated)
                        {
                            rejudgeAfterRecording(true);
                        }
                        isUpdateView_Doing = false;
                    }));
                });
            }
        }

        private void menu_SearchLog_Del_Click(object sender, RoutedEventArgs e)
        {
            SearchLogItem logItem1 = listView_SearchLog.SelectedItem as SearchLogItem;
            deleteSearchLogItem(
                new List<SearchLogItem>() { logItem1 });
        }

        private void menu_SearchLog_Edit_Click(object sender, RoutedEventArgs e)
        {
            SearchLogItem logItem_Edit1 = getSelectedLogItems().FirstOrDefault();
            setLogItem2Editor(logItem_Edit1);
        }

        private void listBox_Editor_Content_KeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Delete:
                    deleteSelectedItem_Editor_Content();
                    break;
                case Key.Escape:
                    listBox_Editor_Content.SelectedItem = null;
                    break;
            }
        }

        private void checkBox_Editor_Tere_Checked(object sender, RoutedEventArgs e)
        {
            foreach (ServiceViewItem item1 in _serviceList_Tere)
            {
                item1.IsSelected = true;
            }
        }

        private void checkBox_Editor_Tere_Unchecked(object sender, RoutedEventArgs e)
        {
            foreach (ServiceViewItem item1 in _serviceList_Tere)
            {
                item1.IsSelected = false;
            }
        }

        private void checkBox_BS_Checked(object sender, RoutedEventArgs e)
        {
            foreach (ServiceViewItem item1 in _serviceList_BS)
            {
                item1.IsSelected = true;
            }
        }

        private void checkBox_BS_Unchecked(object sender, RoutedEventArgs e)
        {
            foreach (ServiceViewItem item1 in _serviceList_BS)
            {
                item1.IsSelected = false;
            }
        }

        private void checkBox_CS_Checked(object sender, RoutedEventArgs e)
        {
            foreach (ServiceViewItem item1 in _serviceList_CS)
            {
                item1.IsSelected = true;
            }
        }

        private void checkBox_CS_Unchecked(object sender, RoutedEventArgs e)
        {
            foreach (ServiceViewItem item1 in _serviceList_CS)
            {
                item1.IsSelected = false;
            }
        }

        private void menu_listBox_content_Click(object sender, RoutedEventArgs e)
        {
            deleteSelectedItem_Editor_Content();
        }

        private void button_Editor_UpdateSearchLogItem_Click(object sender, RoutedEventArgs e)
        {
            SearchLogItem logItem_Edit1 = logItem_Edit;
            if (logItem_Edit1 == null)
            {
                if (!_isAddingNew)
                {
                    throw new InvalidOperationException("button_Editor_UpdateSearchLogItem_Click(): logItem_Edit1 == null");
                }
                // 「検索」を押さずに「追加」が押された
                logItem_Edit1 = new SearchLogItem(tabInfo.ID);
            }
            cancelEditNotWordItem();
            bool isSaved1 = false;
            if (0 <= logItem_Edit1.ID)
            {
                string error1;
                switch (saveCondition(logItem_Edit1, textBox_Editor_SeachLogName.Text, _notWordItems.ToList(), out error1))
                {
                    case DB_SearchLog.conditionResults.success:
                        isSaved1 = true;
                        break;
                    case DB_SearchLog.conditionResults.conflict:
                        if (MessageBox.Show("編集している間に、他で検索条件かNotワードが変えられたため、保存していません。\n今の内容を読み直しますか？\n\n" +
                            "「OK」：読み直して、編集をやり直す（編集した内容は失われます）\n「キャンセル」：編集画面に戻る",
                            "検索ログの保存", MessageBoxButton.OKCancel, MessageBoxImage.Exclamation) == MessageBoxResult.OK)
                        {
                            restoreLogItem_BeforeEdit(logItem_Edit1);
                            setLogItem2Editor(logItem_Edit1);
                        }
                        return;
                    case DB_SearchLog.conditionResults.error:
                        showSaveFailed(error1);
                        return;
                    case DB_SearchLog.conditionResults.notFound:
                        break;      // 他で削除されている。編集した内容で、登録し直す
                }
            }
            logItem_Edit = null;
            if (!isSaved1)
            {
                logItem_Edit1.name = textBox_Editor_SeachLogName.Text;
                logItem_Edit1.epgSearchKeyInfoS = getEpgSearchKeyInfoFromEditor(logItem_Edit1.epgSearchKeyInfoS.ID);
                logItem_Edit1.notWordItem_Replace(_notWordItems);
            }
            //
            int index1 = _searchLogItems.IndexOf(logItem_Edit1);
            if (index1 < 0)
            {
                logItem_Edit1.listOrder = getListOrder(_searchLogItems.Count);
                _searchLogItems.Add(logItem_Edit1);
            }
            else if (!ReferenceEquals(_searchLogItems[index1], logItem_Edit1))
            {
                // 編集中に別のタブを見て戻ると、一覧はDBから読み直されている。古いまま残さないよう、編集したものに入れ替える
                logItem_Edit1.listOrder = _searchLogItems[index1].listOrder;
                _searchLogItems[index1] = logItem_Edit1;
            }

            if (_isSearchLogItemEdited || _isConditionReloaded)
            {
                CommonManager.CmdErrMsgTypical(search(logItem_Edit1), "検索");
                judgeRecorded(new List<SearchLogItem>() { logItem_Edit1 });
            }

            clearEditor();

            System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                int db_Count_NewItem1 = saveSearchLogItems(new List<SearchLogItem>() { logItem_Edit1 });
                if (0 < db_Count_NewItem1)
                {
                    addLog("SearchLogItem「" + logItem_Edit1.name + "」を新規作成");
                }
                else
                {
                    addLog("SearchLogItem「" + logItem_Edit1.name + "」を更新");
                }
            });

            showEditor(false);
        }

        private void textBox_Edit_Time_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            TextBox textBox1 = sender as TextBox;
            switch (e.Key)
            {
                case Key.Tab:
                case Key.Home:
                case Key.End:
                case Key.Left:
                case Key.Right:
                    return;
            }
            //
            e.Handled = true;
            int caretIndex1 = textBox1.CaretIndex;
            // 23:59
            // 01-2-34
            char[] chars1 = textBox1.Text.ToCharArray();
            bool isChangeValue1 = false;
            int i1 = -1;
            if ((int)Key.D0 <= (int)e.Key && (int)e.Key <= (int)Key.D9)
            {
                i1 = (int)e.Key - (int)Key.D0;
            }
            else if ((int)Key.NumPad0 <= (int)e.Key && (int)e.Key <= (int)Key.NumPad9)
            {
                i1 = (int)e.Key - (int)Key.NumPad0;
            }
            if (0 <= i1)
            {
                switch (caretIndex1)
                {
                    case 0:
                        if (0 <= i1 && i1 <= 2) { isChangeValue1 = true; }
                        break;
                    case 1:
                        if (chars1[0] == '2')
                        {
                            if (0 <= i1 && i1 <= 3) { isChangeValue1 = true; }
                        }
                        else
                        {
                            isChangeValue1 = true;
                        }
                        break;
                    case 3:
                        if (0 <= i1 && i1 <= 5) { isChangeValue1 = true; }
                        break;
                    case 4:
                        isChangeValue1 = true;
                        break;
                }
                if (isChangeValue1)
                {
                    chars1[caretIndex1] = i1.ToString()[0];
                    textBox1.Text = new String(chars1);
                    do
                    {
                        caretIndex1++;
                    } while (caretIndex1 == 2);
                }
            }
            textBox1.CaretIndex = caretIndex1;
            if (textBox1.Equals(textBox_Edit_Time_Start) && caretIndex1 == 5)
            {
                textBox_Edit_Time_End.Focus();
            }
        }

        private void button_SearchLog_AddNew_Click(object sender, RoutedEventArgs e)
        {
            showEditor_New();
        }

        private void menu_Service_Hide_Click(object sender, RoutedEventArgs e)
        {
            hideSelectedService();
        }

        private void button_Editor_AddDate_Click(object sender, RoutedEventArgs e)
        {
            string[] time_Start1 = textBox_Edit_Time_Start.Text.Split(':');
            string[] time_End1 = textBox_Edit_Time_End.Text.Split(':');
            ushort hour_Start1 = ushort.Parse(time_Start1[0]);
            ushort min_Start1 = ushort.Parse(time_Start1[1]);
            ushort hour_End1 = ushort.Parse(time_End1[0]);
            ushort min_End1 = ushort.Parse(time_End1[1]);
            Int32 start = hour_Start1 * 60 + min_Start1;
            Int32 end = hour_End1 * 60 + min_End1;

            var Add_week = new Action<ToggleButton, byte>((chbox, day) =>
            {
                if (chbox.IsChecked != true) return;
                //
                var info = new EpgSearchDateInfo();
                info.startDayOfWeek = day;
                info.startHour = hour_Start1;
                info.startMin = min_Start1;
                info.endDayOfWeek = info.startDayOfWeek;
                info.endHour = hour_End1;
                info.endMin = min_End1;
                if (end < start)
                {
                    //終了時間は翌日のものとみなす
                    info.endDayOfWeek = (byte)((info.endDayOfWeek + 1) % 7);
                }

                string viewText = "日月火水木金土"[info.startDayOfWeek] + " " + info.startHour.ToString("00") + ":" + info.startMin.ToString("00") +
                    " ～ " + "日月火水木金土"[info.endDayOfWeek] + " " + info.endHour.ToString("00") + ":" + info.endMin.ToString("00");

                var item = new DateItem(info);
                if (!_dateItemList.Contains(item))
                {
                    _dateItemList.Add(item);
                }
                _dateItemList.Sort(
                    (x1, x2) =>
                    {
                        EpgSearchDateInfo d1 = x1.DateInfo;
                        EpgSearchDateInfo d2 = x2.DateInfo;
                        int ret1 = d1.startDayOfWeek.CompareTo(d2.startDayOfWeek);
                        if (ret1 == 0)
                        {
                            ret1 = d1.startHour.CompareTo(d2.startHour);
                            if (ret1 == 0)
                            {
                                ret1 = d1.startMin.CompareTo(d2.startMin);
                            }
                        }
                        return ret1;
                    });
            });

            Add_week(toggleButtot_Editor_Mon, 1);
            Add_week(toggleButtot_Editor_Tue, 2);
            Add_week(toggleButtot_Editor_Wed, 3);
            Add_week(toggleButtot_Editor_Thu, 4);
            Add_week(toggleButtot_Editor_Fri, 5);
            Add_week(toggleButtot_Editor_Sat, 6);
            Add_week(toggleButtot_Editor_Sun, 0);

            listBox_Editor_Date.Items.Refresh();

            _isSearchLogItemEdited = true;
        }

        private void listBox_Editor_Date_KeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Delete:
                    deleteSelectedItem_Editor_Date();
                    break;
                case Key.Escape:
                    listBox_Editor_Date.SelectedItem = null;
                    break;
            }
        }

        private void menu_Editor_Date_Delete_Click(object sender, RoutedEventArgs e)
        {
            deleteSelectedItem_Editor_Date();
        }

        private void button_Editor_Cancel_Click(object sender, RoutedEventArgs e)
        {
            if (!_isSearchLogItemEdited
                || MessageBox.Show("変更は保存されません。よろしいですか？", "確認", MessageBoxButton.OKCancel, MessageBoxImage.Exclamation, MessageBoxResult.OK) == MessageBoxResult.OK)
            {
                if (logItem_Edit != null && !_isAddingNew)
                {
                    restoreLogItem_BeforeEdit(logItem_Edit);
                }
                logItem_Edit = null;
                showEditor(false);
                clearEditor();
            }
        }

        private void button_Editor_Search_Click(object sender, RoutedEventArgs e)
        {
            if (logItem_Edit == null)
            {
                logItem_Edit = new SearchLogItem(tabInfo.ID);
            }
            logItem_Edit.epgSearchKeyInfoS = getEpgSearchKeyInfoFromEditor(logItem_Edit.epgSearchKeyInfoS.ID);
            logItem_Edit.notWordItem_Replace(_notWordItems.Select(x1 => x1.clone()).ToList());
            _isSearchedInEditor = true;
            CommonManager.CmdErrMsgTypical(search(logItem_Edit), "検索");
            db_SearchLog.update_RecodeStatus(logItem_Edit, false);
            List<SearchLogItem> searchLogItems1 = new List<SearchLogItem>() { logItem_Edit };
            reflectReserveStatusNow(searchLogItems1);   // 状態は録画ログから作り直されるので、予約中の番組を録画済みと判定しないよう、先に合わせる
            judgeRecorded(searchLogItems1);
            clear_searchLogResultItems();
            foreach (var resultItem1 in logItem_Edit.resultItems)
            {
                _searchLogResultItems.Add(resultItem1);
            }
            changeVisibility_Resutltems();
        }

        private void tabControl_Edit_Service_KeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Delete:
                    hideSelectedService();
                    break;
            }
        }

        private void toggleButton_Editor_Service_Checked(object sender, RoutedEventArgs e)
        {
            checkBox_Editor_Tere.IsChecked = true;
            checkBox_Editor_BS.IsChecked = true;
            checkBox_Editor_CS.IsChecked = true;
            toggleButton_Editor_Service.Content = "全て解除";
        }

        private void toggleButton_Editor_Service_Unchecked(object sender, RoutedEventArgs e)
        {
            checkBox_Editor_Tere.IsChecked = false;
            checkBox_Editor_BS.IsChecked = false;
            checkBox_Editor_CS.IsChecked = false;
            toggleButton_Editor_Service.Content = "全て選択";
        }

        private void comboBox_Editor_Content_DropDownClosed(object sender, EventArgs e)
        {
            ContentKindInfo info1 = comboBox_Editor_Content.SelectedItem as ContentKindInfo;
            if (info1 == null) { return; }

            if (!_contentKindInfoList.Contains(info1))
            {
                add2ContentKindInfoList(info1);
            }

            _isSearchLogItemEdited = true;
        }

        void add2ContentKindInfoList(ContentKindInfo info0)
        {
            List<ContentKindInfo> infoList1 = _contentKindInfoList.ToList();
            infoList1.Add(info0);
            infoList1.Sort((x1, x2) => { return x1.Data.Key.CompareTo(x2.Data.Key); });
            _contentKindInfoList.Clear();
            foreach (var item in infoList1)
            {
                _contentKindInfoList.Add(item);
            }
        }

        private void toggleButton_Result_ShowConfirmed_Checked(object sender, RoutedEventArgs e)
        {
            menu_Result_ShowConfirmed.Header = "チェック済みアイテムを表示(_V)";
            changeVisibility_Resutltems();
        }

        private void toggleButton_Result_ShowConfirmed_Unchecked(object sender, RoutedEventArgs e)
        {
            menu_Result_ShowConfirmed.Header = "チェック済みアイテムを非表示(_V)";
            changeVisibility_Resutltems();
        }

        private void checkBox_Result_ExcludeRecorded_Click(object sender, RoutedEventArgs e)
        {
            Settings.Instance.RecLog_SearchLog_IsRecordedExcluded = (checkBox_Result_ExcludeRecorded.IsChecked == true);
            Settings.SaveToXmlFile();
            reflectRecordedExcluded();
        }

        private void button_Result_Clear_Click(object sender, RoutedEventArgs e)
        {
            clear_searchLogResultItems();
        }

        private void listView_SearchLog_KeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    {
                        SearchLogItem logItem_Edit1 = listView_SearchLog.SelectedItem as SearchLogItem;
                        setLogItem2Editor(logItem_Edit1);
                    }
                    break;
                case Key.Delete:
                    {
                        List<SearchLogItem> logItemList1 = new List<SearchLogItem>();
                        foreach (SearchLogItem item1 in listView_SearchLog.SelectedItems)
                        {
                            logItemList1.Add(item1);
                        }
                        deleteSearchLogItem(logItemList1);
                    }
                    break;
                case Key.Escape:
                    listView_SearchLog.SelectedItem = null;
                    break;
            }
        }

        private void listBox_Recommend_KeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    setLogItem2Editor(listBox_Recommend.SelectedItem as SearchLogItem);
                    break;
                case Key.Escape:
                    listBox_Recommend.SelectedItem = null;
                    break;
            }
        }

        private void listView_Result_KeyDown(object sender, KeyEventArgs e)
        {
            int? rating1;
            if (RatingComboBox.isRatingKey(e, out rating1))
            {
                changeRating(rating1);
                e.Handled = true;
                return;
            }
            //
            switch (e.Key)
            {
                case Key.S:
                    if (Keyboard.Modifiers == ModifierKeys.Control)
                    {
                        foreach (SearchLogResultItem item1 in listView_Result.SelectedItems)
                        {
                            item1.epgEventInfoR.reserveAdd_ChangeOnOff();
                        }
                    }
                    break;
                case Key.D:
                    if (Keyboard.Modifiers == ModifierKeys.Control)
                    {
                        foreach (SearchLogResultItem item1 in listView_Result.SelectedItems)
                        {
                            item1.epgEventInfoR.reserveDelete();
                        }
                    }
                    break;
                case Key.Enter:
                    openReserveDialog();
                    break;
                case Key.Escape:
                    listView_Result.SelectedItem = null;
                    break;
            }
        }

        private void menu_Result_OpenReserveDialog_Click(object sender, RoutedEventArgs e)
        {
            openReserveDialog();
        }

        private void menu_Result_Reserve_Click(object sender, RoutedEventArgs e)
        {
            foreach (SearchLogResultItem item1 in listView_Result.SelectedItems)
            {
                item1.epgEventInfoR.reserveAdd_ChangeOnOff();
            }
        }

        private void menu_Resutl_Delete_Click(object sender, RoutedEventArgs e)
        {
            foreach (SearchLogResultItem item1 in listView_Result.SelectedItems)
            {
                item1.epgEventInfoR.reserveDelete();
            }
        }

        private void menu_Result_RecLog_Click(object sender, RoutedEventArgs e)
        {
            SearchLogResultItem resultItem1 = (SearchLogResultItem)listView_Result.SelectedItem;
            recLogWindow.showResult(resultItem1.epgEventInfoR);
        }

        private void menu_Result_SearchByWeb_Click(object sender, RoutedEventArgs e)
        {
            MenuItem menu1 = (MenuItem)sender;
            SearchLogResultItem resultItem1 = menu1.DataContext as SearchLogResultItem;
            if (resultItem1 != null)
            {
                RecLogWindow.searchByWeb(resultItem1.tvProgramTitle);
            }
        }

        private void menu_Result_Jump2EpgView_Click(object sender, RoutedEventArgs e)
        {
            MenuItem menu1 = (MenuItem)sender;
            SearchLogResultItem resultItem1 = menu1.DataContext as SearchLogResultItem;
            if (resultItem1 != null)
            {
                SearchItem searchItem1 = new SearchItem(resultItem1.epgEventInfoR);
                BlackoutWindow.SelectedData = searchItem1;
                _mainWindow.moveTo_tabItem(CtxmCode.EpgView);
            }
        }

        private void menu_Result_HideConfirmed_Click(object sender, RoutedEventArgs e)
        {
            isShowConfirmedResult = !isShowConfirmedResult;
            changeVisibility_Resutltems();
        }

        private void menu_Result_Check_Click(object sender, RoutedEventArgs e)
        {
            List<SearchLogResultItem> resultItems1 = new List<SearchLogResultItem>();
            foreach (SearchLogResultItem item1 in listView_Result.SelectedItems)
            {
                resultItems1.Add(item1);
            }
            foreach (var item1 in resultItems1)
            {
                item1.confirmed = !item1.confirmed;
            }
            updateResultItem_ConfirmedProperty(resultItems1);
        }

        private void button_SearchLog_Update_Click(object sender, RoutedEventArgs e)
        {
            searchAll();
        }

        private void checkBox_Result_Confirmed_Click(object sender, RoutedEventArgs e)
        {
            // 録画済みとして隠している番組は、見えないままチェックしない
            List<SearchLogResultItem> resultItems1 = _searchLogResultItems.Where(x1 => !x1.isHiddenAsRecorded).ToList();
            foreach (var resultItem1 in resultItems1)
            {
                resultItem1.confirmed = (checkBox_Result_Confirmed.IsChecked == true);
            }
            updateResultItem_ConfirmedProperty(resultItems1);
        }

        void resultItem_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            ListViewItem listViewItem1 = (ListViewItem)sender;
            if (listViewItem1 == null) { return; }
            SearchLogResultItem resultItem1 = listViewItem1.DataContext as SearchLogResultItem;
            // 
            switch (e.ChangedButton)
            {
                case MouseButton.Left:
                    if (Keyboard.Modifiers == ModifierKeys.Alt)
                    {
                        // チェック済みフラグの操作
                        resultItem1.confirmed = !resultItem1.confirmed;
                        updateResultItem_ConfirmedProperty(resultItem1);
                    }
                    break;
                case MouseButton.Middle:
                    recLogWindow.showResult(resultItem1.epgEventInfoR);
                    break;
            }
        }

        void updateResultItem_ConfirmedProperty(SearchLogResultItem resultItem0)
        {
            updateResultItem_ConfirmedProperty(new List<SearchLogResultItem>() { resultItem0 });
        }

        void updateResultItem_ConfirmedProperty(ICollection<SearchLogResultItem> resultItems0)
        {
            List<SearchLogItem> searchLogItems1 = new List<SearchLogItem>();
            foreach (var resultItem1 in resultItems0)
            {
                foreach (SearchLogItem logItem1 in getSelectedLogItems())
                {
                    if (logItem1.ID == resultItem1.searchLogItemID)
                    {
                        if (!searchLogItems1.Contains(logItem1))
                        {
                            logItem1.lastUpdate = DateTime.Parse(DateTime.Now.ToString(DB.timeStampStrFormat));     // 誤差切り捨て
                            searchLogItems1.Add(logItem1);
                        }
                        break;
                    }
                }
            }
            db_SearchLog.update(searchLogItems1);
            db_SearchLog.updateSearchResult(resultItems0);
            changeVisibility_Resutltems();
        }

        void resultItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.None && !RatingComboBox.isSourceOf(e))
            {
                openReserveDialog();
            }
        }

        private void listViewItem_SearchLog_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                _logItem_Drag = ((ListViewItem)sender).Content as SearchLogItem;
            }
        }

        private void listViewItem_SearchLog_MouseEnter(object sender, MouseEventArgs e)
        {
            if (_logItem_Drag == null) { return; }

            SearchLogItem logItem1 = ((ListViewItem)sender).Content as SearchLogItem;
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                if (logItem1 != null && logItem1 != _logItem_Drag)
                {
                    moveSearchLogItem(_logItem_Drag, logItem1);
                }
            }
            else
            {
                _logItem_Drag = null;
            }
        }

        void listViewItem_SearchLog_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                SearchLogItem logItem_Edit1 = getSelectedLogItems().FirstOrDefault();
                setLogItem2Editor(logItem_Edit1);
            }
        }

        /// <summary>
        /// キーボードによる選択。「おすすめ」と一覧の両方で使う
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void listView_SearchLog_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isSelectionSyncing) { return; }
            if (0 < e.AddedItems.Count)
            {
                // 「おすすめ」と、一覧の検索ログは、どちらか片方だけを選択できる
                _isSelectionSyncing = true;
                if (sender == listBox_Recommend)
                {
                    listView_SearchLog.SelectedItem = null;
                }
                else
                {
                    listBox_Recommend.SelectedItem = null;
                }
                _isSelectionSyncing = false;
            }
            //
            List<SearchLogItem> selectedItems1 = getSelectedLogItems();
            foreach (SearchLogItem item1 in selectedItems1)
            {
                addLog("SearchLogItem「" + item1.name + "」を選択");
            }
            if (toggleButton_ServieEditMode.IsChecked == true)
            {
                if (_isSearchLogItemEdited)
                {
                    update_SearchLogItem_Service();
                }
                reset_ServiceEditor();
            }
            //
            if (selectedItems1.Count == 0)
            {
                clear_searchLogResultItems();
            }
            else if (toggleButton_ServieEditMode.IsChecked == true)
            {
                setLogItem2Editor(selectedItems1[0], false);
            }
            else
            {
                showSearchResults();
            }
        }

        private void button_ChangeTabHeader_Click(object sender, RoutedEventArgs e)
        {
            tabInfo.header = textBox_TabHeader.Text;
            tabHeaderChanged?.Invoke(this, EventArgs.Empty);
            border_ChangeHeader.Visibility = Visibility.Collapsed;
        }

        private void button_ChangeTabHeader_Close_Click(object sender, RoutedEventArgs e)
        {
            border_ChangeHeader.Visibility = Visibility.Collapsed;
        }

        private void listViewItem_SearchLog_ContextMenuOpening(object sender, RoutedEventArgs e)
        {
            ListViewItem listViewItem1 = (ListViewItem)sender;
            ContextMenu cm1 = listViewItem1.ContextMenu;
            if (!cm1.Items.Contains(_menuItem_Move2Tab))
            {
                cm1.Items.Add(_menuItem_Move2Tab);
            }
            _menuItem_Move2Tab.Items.Clear();
            if (tabItems.Count == 1)
            {
                _menuItem_Move2Tab.Items.Add(_menuItem_Move2Tab_None);
            }
            else
            {
                foreach (TabItem tab1 in tabItems)
                {
                    SearchLogTabItem searchLogTab1 = (SearchLogTabItem)tab1.Content;
                    if (this == searchLogTab1) { continue; }

                    MenuItem mi1 = new MenuItem();
                    mi1.Header = tab1.Header;
                    mi1.Click += delegate
                    {
                        List<SearchLogItem> selectedItems1 = new List<SearchLogItem>();
                        foreach (SearchLogItem searchLogItem1 in listView_SearchLog.SelectedItems)
                        {
                            selectedItems1.Add(searchLogItem1);
                            searchLogItem1.tabID = searchLogTab1.tabInfo.ID;
                        }
                        foreach (SearchLogItem searchLogItem1 in selectedItems1)
                        {
                            _searchLogItems.Remove(searchLogItem1);
                        }
                        searchLogTab1.addSearchLogItem(selectedItems1);
                        db_SearchLog.update(selectedItems1);
                    };
                    _menuItem_Move2Tab.Items.Add(mi1);
                }
            }
        }

        private void menu_SearchLog_AddNew_Click(object sender, RoutedEventArgs e)
        {
            showEditor_New();
        }

        private void menu_SearchLog_SearchAll_Click(object sender, RoutedEventArgs e)
        {
            searchAll();
        }

        void resultItem_ContextMenuOpening(object sender, RoutedEventArgs e)
        {
            ListViewItem lvItem1 = sender as ListViewItem;
            foreach (MenuItem menuItem1 in lvItem1.ContextMenu.Items)
            {
                if ((string)menuItem1.Tag == "single")
                {
                    menuItem1.IsEnabled = (listView_Result.SelectedItems.Count == 1);
                }
            }
        }

        private void listView_Result_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            bool isExistResult1 = (0 < _searchLogResultItems.Count);
            foreach (MenuItem item1 in ctxMenu_Result.Items)
            {
                item1.IsEnabled = isExistResult1;
            }
        }

        private void checkBox_Editor_SearchLogName_Checked(object sender, RoutedEventArgs e)
        {
            textBox_Editor_SeachLogName.IsEnabled = false;
            if (textBox_Editor_AndKey != null)
            {
                updateSearchLogName();
            }
        }

        private void checkBox_Editor_SearchLogName_Unchecked(object sender, RoutedEventArgs e)
        {
            textBox_Editor_SeachLogName.IsEnabled = true;
        }

        private void textBox_Editor_AndKey_TextChanged(object sender, TextChangedEventArgs e)
        {
            updateSearchLogName();
            _isSearchLogItemEdited = true;
        }

        private void checkBox_Editor_notContent_Click(object sender, RoutedEventArgs e)
        {
            updateSearchLogName();
            _isSearchLogItemEdited = true;
        }

        private void menu_RecLog_ChangeStatus_NONE_Click(object sender, RoutedEventArgs e)
        {
            changeRecordStatus(RecLogItem.RecodeStatuses.NONE);
        }

        private void menu_RecLog_ChangeStatus_Reserve_Click(object sender, RoutedEventArgs e)
        {
            changeRecordStatus(RecLogItem.RecodeStatuses.予約済み);
        }

        private void menu_RecLog_ChangeStatus_Recorded_Click(object sender, RoutedEventArgs e)
        {
            changeRecordStatus(RecLogItem.RecodeStatuses.録画完了);
        }

        private void menu_RecLog_ChangeStatus_Error_Click(object sender, RoutedEventArgs e)
        {
            changeRecordStatus(RecLogItem.RecodeStatuses.録画異常);
        }

        private void menu_RecLog_ChangeStatus_Viewed_Click(object sender, RoutedEventArgs e)
        {
            changeRecordStatus(RecLogItem.RecodeStatuses.視聴済み);
        }

        private void menu_RecLog_ChangeStatus_Disabled_Click(object sender, RoutedEventArgs e)
        {
            changeRecordStatus(RecLogItem.RecodeStatuses.無効登録);
        }

        private void menu_RecLog_ChangeStatus_Unknown_Click(object sender, RoutedEventArgs e)
        {
            changeRecordStatus(RecLogItem.RecodeStatuses.不明);
        }

        private void listView_Result_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isDeselecting) { return; }
            //
            showSelectedEpg();
            deselectHiddenAsRecorded();     // 「全て選択」や範囲選択では、隠した番組も選択される
        }

        private void textBox_RecommendComment_TextChanged(object sender, TextChangedEventArgs e)
        {
            _isCommentEdited = true;
            textBlock_RecommendComment_Placeholder.Visibility = (textBox_RecommendComment.Text.Length == 0) ? Visibility.Visible : Visibility.Hidden;
            showRecommendCommentState();
        }

        private void textBox_RecommendComment_KeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    saveRecommendComment();
                    e.Handled = true;
                    break;
                case Key.Escape:
                    resetRecommendComment();
                    e.Handled = true;
                    break;
            }
        }

        private void textBox_RecommendComment_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            saveRecommendComment();
        }

        private void button_Result_SearchTitleByRecLog_Click(object sender, RoutedEventArgs e)
        {
            new BlackoutWindow(Window.GetWindow(this)).showWindow("録画ログ検索");
            db_SearchLog.searchTitleByRecLog(_searchLogResultItems);
            changeVisibility_Resutltems();
        }

        private void button_Edit_NotWord_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(textBox_Edit_NotWord.Text)) { return; }
            //
            if (_notWordItem == null)
            {
                _notWordItem = new SearchLogNotWordItem();
            }
            _notWordItem.word = textBox_Edit_NotWord.Text;
            add2NotWordItems(_notWordItem);
            listView_Edit_NotWord.SelectedItem = _notWordItem;
            listView_Edit_NotWord.ScrollIntoView(_notWordItem);
            //
            textBox_Edit_NotWord.Text = null;
            _notWordItem = null;
            _isSearchLogItemEdited = true;
        }

        private void menu_Edit_NotWord_Delete_Click(object sender, RoutedEventArgs e)
        {
            deleteNotWordItem();
        }

        private void notWordItem_KeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Delete:
                    deleteNotWordItem();
                    break;
                case Key.Enter:
                    editNotWordItem(((ListViewItem)sender).DataContext as SearchLogNotWordItem);
                    break;
            }
        }

        void notWordItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            editNotWordItem(((ListViewItem)sender).DataContext as SearchLogNotWordItem);
        }

        private void checkBox_Edit_NotWord_IsTitleOnly_Checked(object sender, RoutedEventArgs e)
        {
            SearchLogNotWordItem notWordItem1 = ((CheckBox)sender).DataContext as SearchLogNotWordItem;
            notWordItem1.isTitleOnly = true;
        }

        private void checkBox_Edit_NotWord_IsTitleOnly_Unchecked(object sender, RoutedEventArgs e)
        {
            SearchLogNotWordItem notWordItem1 = ((CheckBox)sender).DataContext as SearchLogNotWordItem;
            notWordItem1.isTitleOnly = false;
        }

        private void checkBox_Edit_NotWord_IsRegex_Checked(object sender, RoutedEventArgs e)
        {
            SearchLogNotWordItem notWordItem1 = ((CheckBox)sender).DataContext as SearchLogNotWordItem;
            notWordItem1.isRegex = true;
        }

        private void checkBox_Edit_NotWord_IsRegex_Unchecked(object sender, RoutedEventArgs e)
        {
            SearchLogNotWordItem notWordItem1 = ((CheckBox)sender).DataContext as SearchLogNotWordItem;
            notWordItem1.isRegex = false;
        }

        private void menu_Result_NotWord_Click(object sender, RoutedEventArgs e)
        {
            List<SearchLogItem> searchLogItems1 = new List<SearchLogItem>();
            foreach (SearchLogResultItem item1 in listView_Result.SelectedItems.Cast<SearchLogResultItem>().ToList())
            {
                string title1 = RecLogWindow.trimKeyword(item1.tvProgramTitle);
                addNotWord(ref searchLogItems1, item1, title1, true);
            }
            if (logItem_Edit != null)
            {
                // 裏で検索すると、その間に「更新」や「キャンセル」を押せてしまうので、「検索」ボタンと同じく、終わるまで待つ
                search_AddNotWord(searchLogItems1, false);
            }
            else
            {
                Task.Run(() => search_AddNotWord(searchLogItems1, true));
            }
        }

        private void menu_Epg_NotWard_Click(object sender, RoutedEventArgs e)
        {
            string text1 = richTextBox_Epg.Selection.Text.Trim();
            if (string.IsNullOrWhiteSpace(text1)) { return; }

            SearchLogResultItem resultItem1 = (SearchLogResultItem)listView_Result.SelectedItem;
            List<SearchLogItem> searchLogItems1 = new List<SearchLogItem>();
            addNotWord(ref searchLogItems1, resultItem1, text1, false);
            search_AddNotWord(searchLogItems1, logItem_Edit == null);
        }

        private void menu_Edit_NotWord_Border_Maximize_Click(object sender, RoutedEventArgs e)
        {
            border_Edit_SearchWord.Visibility = Visibility.Collapsed;
            panel_Content_Service.Visibility = Visibility.Collapsed;
            border_Edit_Date.Visibility = Visibility.Collapsed;
            border_Edit_Scramble.Visibility = Visibility.Collapsed;
            //
            var scrollViewer_ListView1 = GetScrollViewer(listView_Edit_NotWord);
            if (scrollViewer_ListView1 != null)
            {
                scrollViewer_ListView1.VerticalScrollBarVisibility = ScrollBarVisibility.Visible;
            }
            gridViewColumn_Edit_NotWord_Word.Width = 262;
        }

        private void menu_Edit_NotWord_Border_Restore_Click(object sender, RoutedEventArgs e)
        {
            restoreNotWordEditor();
        }

        private void border_Edit_NotWord_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (panel_Content_Service.Visibility == Visibility.Visible)
            {
                menu_Edit_NotWord_Border_Restore.IsEnabled = false;
                menu_Edit_NotWord_Border_Maximize.IsEnabled = true;
            }
            else
            {
                menu_Edit_NotWord_Border_Restore.IsEnabled = true;
                menu_Edit_NotWord_Border_Maximize.IsEnabled = false;
            }
        }

        private void checkBox_Edit_NotWord_IsTitleOnly_Header_Click(object sender, RoutedEventArgs e)
        {
            bool isChecked1 = (((CheckBox)sender).IsChecked == true);
            foreach (var item in _notWordItems)
            {
                item.isTitleOnly = isChecked1;
            }

            _isSearchLogItemEdited = true;
        }

        private void checkBox_Edit_NotWord_IsRegex_Header_Click(object sender, RoutedEventArgs e)
        {
            bool isChecked1 = (((CheckBox)sender).IsChecked == true);
            foreach (var item in _notWordItems)
            {
                item.isRegex = isChecked1;
            }

            _isSearchLogItemEdited = true;
        }

        private void menu_Edit_NotWord_EditWord_Click(object sender, RoutedEventArgs e)
        {
            editNotWordItem(((MenuItem)sender).DataContext as SearchLogNotWordItem);
        }

        private void menu_Epg_Copy_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(richTextBox_Epg.Selection.Text);
        }

        private void menu_Epg_SearchByWeb_Click(object sender, RoutedEventArgs e)
        {
            RecLogWindow.searchByWeb(richTextBox_Epg.Selection.Text);
        }

        private void richTextBox_Epg_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            bool isEnabled1 = (string.IsNullOrWhiteSpace(richTextBox_Epg.Selection.Text) == false);
            foreach (MenuItem item1 in menu_Epg.Items)
            {
                item1.IsEnabled = isEnabled1;
            }
        }

        private void textBox_Editor_TextChanged(object sender, TextChangedEventArgs e)
        {
            _isSearchLogItemEdited = true;
        }

        private void checkBox_Editor_Click(object sender, RoutedEventArgs e)
        {
            _isSearchLogItemEdited = true;
        }

        private void button_Editor_Filter_Genre_Click(object sender, RoutedEventArgs e)
        {
            ContentKindInfo info1 = comboBox_Editor_Filter_Genre.SelectedItem as ContentKindInfo;
            addGenre2NotWord(info1);
        }

        private void checkBox_ResultItem_Confirmed_Click(object sender, RoutedEventArgs e)
        {
            SearchLogResultItem resultItem1 = ((CheckBox)sender).DataContext as SearchLogResultItem;
            updateResultItem_ConfirmedProperty(resultItem1);
            if (!isShowConfirmedResult && resultItem1.confirmed == true)
            {
                if (listView_Result.SelectedItem == resultItem1)
                {
                    listView_Result.SelectedItem = null;
                }
            }
        }

        private void menu_Result_AllConfirmed_Click(object sender, RoutedEventArgs e)
        {
            checkBox_Result_Confirmed.IsChecked = !checkBox_Result_Confirmed.IsChecked;
            checkBox_Result_Confirmed_Click(null, null);
        }

        private void menu_Resutl_AutoAdd_Click(object sender, RoutedEventArgs e)
        {
            MenuItem menu1 = (MenuItem)sender;
            SearchLogResultItem resultItem1 = menu1.DataContext as SearchLogResultItem;
            if (resultItem1 != null)
            {
                MenuUtil.SendAutoAdd(resultItem1.epgEventInfoR);
            }
        }

        private void ctxMenu_ReusltItem_ContextMenuOpened(object sender, RoutedEventArgs e)
        {
            ContextMenu ctxMenu1 = sender as ContextMenu;
            SearchLogResultItem sri1 = ctxMenu1.DataContext as SearchLogResultItem;
            SearchLogItem logItem_Edit1 = getSelectedLogItems().FirstOrDefault();
            if (logItem_Edit1 == null)
            {
                MessageBox.Show("SearchLogItem NOT Selected.", "失敗");
                return;
            }
            foreach (MenuItem item1 in ctxMenu1.Items)
            {
                switch (item1.Name)
                {
                    case "menu_Result_AddGenre":
                        {
                            MenuUtil.addGenre(item1, sri1.epgEventInfoR.ContentInfo.nibbleList, (contentKindInfo0) =>
                            {
                                if (logItem_Edit == null)
                                {
                                    setLogItem2Editor(logItem_Edit1);
                                }
                                foreach (ContentKindInfo cki1 in listBox_Editor_Content.Items)
                                {
                                    if (contentKindInfo0.Data.Key == cki1.Data.Key)
                                    {
                                        MessageBox.Show("すでに追加されています");
                                        return;
                                    }
                                }
                                add2ContentKindInfoList(contentKindInfo0);
                            });
                        }
                        break;
                    case "menu_Result_AddGenre_NotWord":
                        {
                            MenuUtil.addGenre(item1, sri1.epgEventInfoR.ContentInfo.nibbleList, (contentKindInfo0) =>
                            {
                                if (logItem_Edit == null)
                                {
                                    setLogItem2Editor(logItem_Edit1);
                                }
                                addGenre2NotWord(contentKindInfo0);
                            });
                        }
                        break;
                }
            }
        }

        private void toggleButton_ServieEditor_Click(object sender, RoutedEventArgs e)
        {
            clearSelectedLogItem();
        }

        private void toggleButton_serviceEditor_All_Click(object sender, RoutedEventArgs e)
        {
            CheckBox[] cboxes1 = new CheckBox[] { checkBox_serviceEditor_Tere, checkBox_serviceEditor_BS, checkBox_serviceEditor_CS };
            bool isChecked1 = ((ToggleButton)sender).IsChecked == true;
            foreach (var item in cboxes1)
            {
                item.IsChecked = isChecked1;
            }
            foreach (var item in _serviceList_Tere.Concat(_serviceList_BS).Concat(_serviceList_CS))
            {
                item.IsSelected = isChecked1;
            }
            _isSearchLogItemEdited = true;
        }

        private void checkBox_servicceEditor_Tere_Click(object sender, RoutedEventArgs e)
        {
            _isSearchLogItemEdited = true;
            bool isChecked1 = ((CheckBox)sender).IsChecked == true;
            foreach (var item in _serviceList_Tere)
            {
                item.IsSelected = isChecked1;
            }
        }

        private void checkBox_servicceEditor_BS_Click(object sender, RoutedEventArgs e)
        {
            _isSearchLogItemEdited = true;
            bool isChecked1 = ((CheckBox)sender).IsChecked == true;
            foreach (var item in _serviceList_BS)
            {
                item.IsSelected = isChecked1;
            }
        }

        private void checkBox_servicceEditor_CS_Click(object sender, RoutedEventArgs e)
        {
            _isSearchLogItemEdited = true;
            bool isChecked1 = ((CheckBox)sender).IsChecked == true;
            foreach (var item in _serviceList_CS)
            {
                item.IsSelected = isChecked1;
            }
        }

        private void toggleButton_serviceEditor_All_Checked(object sender, RoutedEventArgs e)
        {
            toggleButton_serviceEditor_All.Content = "全て解除";
        }

        private void toggleButton_serviceEditor_All_Unchecked(object sender, RoutedEventArgs e)
        {
            toggleButton_serviceEditor_All.Content = "全て選択";
        }

        private void toggleButton_ServieEditMode_Checked(object sender, RoutedEventArgs e)
        {
            panel_serviceEditor.Visibility = Visibility.Visible;
            listView_Result.Visibility = Visibility.Collapsed;
        }

        private void toggleButton_ServieEditMode_Unchecked(object sender, RoutedEventArgs e)
        {
            if (_isSearchLogItemEdited)
            {
                update_SearchLogItem_Service();
            }
            panel_serviceEditor.Visibility = Visibility.Collapsed;
            listView_Result.Visibility = Visibility.Visible;
        }

        private void button_Result_Help_Click(object sender, RoutedEventArgs e)
        {
            searchLogView.showHelp();
        }

        private void menu_Edit_NotWord_RemoveAndkey_Click(object sender, RoutedEventArgs e)
        {
            if (logItem_Edit == null) { return; }   // 新規追加で、まだ検索していない
            //
            List<SearchLogNotWordItem> notWordItemList1 = _notWordItems.ToList();
            logItem_Edit.removeAndkeyFromNotWords(notWordItemList1);
            //
            _notWordItems.Clear();
            foreach (var item in notWordItemList1)
            {
                _notWordItems.Add(item);
            }
            _isSearchLogItemEdited = true;
        }

        #region - Inner Class -
        #endregion

        class LogItemBackup
        {
            public EpgSearchKeyInfoS epgSearchKeyInfoS;
            public DateTime lastUpdate;
            public List<SearchLogNotWordItem> notWordItems;
            public List<SearchLogResultItem> resultItems;
        }

        class DateItem
        {
            public DateItem(EpgSearchDateInfo info) { DateInfo = info; }
            public EpgSearchDateInfo DateInfo { get; private set; }
            public override string ToString() { return CommonManager.ConvertTimeText(DateInfo); }
        }
    }
}
