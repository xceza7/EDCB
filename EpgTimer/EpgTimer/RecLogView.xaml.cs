using EpgTimer.Common;
using EpgTimer.DefineClass;
using EpgTimer.UserCtrlView;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;
using System.IO;

namespace EpgTimer
{
    /// <summary>
    /// 
    /// </summary>
    public partial class RecLogView
    {

        public enum searchMethods { LIKE, Contrains, Freetext };
        public static readonly string notEnabledMessage = "RecLogが無効に設定されています。";

        MainWindow _mainWindow;
        BackgroundWorker _bgw_Update_ReserveInfo = new BackgroundWorker();
        BackgroundWorker _bgw_Update_RecInfo = new BackgroundWorker();
        BackgroundWorker _bgw_Update_EpgData = new BackgroundWorker();
        ObservableCollection<RecLogItem> _recLogItems = new ObservableCollection<RecLogItem>();
        DB_ProgramRating _db_ProgramRating = new DB_ProgramRating();
        /// <summary>この画面で評価を変えた回数</summary>
        int _ratingChangedCount = 0;
        readonly string _timestampFormat = "MM/dd HH:mm:ss";
        RecLogItem _recLogItem_Edit;
        bool _isReserveInfoChanged = false;
        MenuItem _menu_ReserveChangeOnOff = new MenuItem();
        MenuItem _menu_OpenChgReserveDialog = new MenuItem();

        #region - Constructor -
        #endregion

        public RecLogView()
        {
            InitializeComponent();
            //
            _menu_ReserveChangeOnOff.Header = "簡易予約/有効←→無効(_S)";
            _menu_ReserveChangeOnOff.Click += (object sender, RoutedEventArgs e) =>
            {
                MenuItem menuItem1 = (MenuItem)sender;
                RecLogItem recLogItem1 = (RecLogItem)menuItem1.DataContext;
                recLogItem1.epgEventInfoR.reserveAdd_ChangeOnOff();
            };
            //
            _menu_OpenChgReserveDialog.Header = "予約ダイアログを開く(_O)";
            _menu_OpenChgReserveDialog.Click += (object sender, RoutedEventArgs e) =>
            {
                MenuItem menuItem1 = (MenuItem)sender;
                RecLogItem recLogItem1 = (RecLogItem)menuItem1.DataContext;
                recLogItem1.epgEventInfoR.openReserveDialog(this);
            };
            //
            listView_RecLog.DataContext = _recLogItems;
            comboBox_Edit_Status.DataContext = new object[] {
                RecLogItem.RecodeStatuses.予約済み, RecLogItem.RecodeStatuses.録画完了, RecLogItem.RecodeStatuses.録画異常,  RecLogItem.RecodeStatuses.視聴済み,
                RecLogItem.RecodeStatuses.無効登録, RecLogItem.RecodeStatuses.放送中止, RecLogItem.RecodeStatuses.不明
            };
            //
            db_RecLog = new DB_RecLog(Settings.Instance.RecLog_DB_MachineName, Settings.Instance.RecLog_DB_InstanceName);
            checkBox_RecLogEnabled.IsChecked = Settings.Instance.RecLog_SearchLog_IsEnabled;
            if (!string.IsNullOrWhiteSpace(Settings.Instance.RecLog_DB_MachineName))
            {
                textBox_MachineName.Text = Settings.Instance.RecLog_DB_MachineName;
            }
            else
            {
                textBox_MachineName.Text = Environment.MachineName;
            }
            textBox_InstanceName.Text = Settings.Instance.RecLog_DB_InstanceName;
            searchMethod = Settings.Instance.RecLog_SearchMethod;
            searchColumn = (DB_RecLog.searchColumns)Settings.Instance.RecLog_SearchColumn;
            recodeStatus = (RecLogItem.RecodeStatuses)Settings.Instance.RecLog_RecodeStatus;
            searchResultLimit = Settings.Instance.RecLog_SearchResultLimit;
            textBox_ResultLimit_RecLogWindow.Text = Settings.Instance.RecLogWindow_SearchResultLimit.ToString();
            //
            _bgw_Update_ReserveInfo.DoWork += _bgw_Update_ReserveInfo_DoWork;
            _bgw_Update_ReserveInfo.RunWorkerCompleted += _bgw_Update_ReserveInfo_RunWorkerCompleted;
            _bgw_Update_RecInfo.DoWork += _bgw_RecInfo_DoWork;
            _bgw_Update_EpgData.DoWork += _bgw_EpgData_DoWork;
            //
            grid_Edit.Visibility = Visibility.Collapsed;
            border_Button_DB_ConnectTest.BorderThickness = new Thickness(0);
            if (Settings.Instance.RecLog_SearchLog_IsEnabled)
            {
                border_CheckBox_RecLogEnabled.BorderThickness = new Thickness(0);
                panel_Setting.Visibility = Visibility.Collapsed;
                toggleButton_Setting.IsChecked = false;
                border_ToggleButton_Setting.BorderThickness = new Thickness(0);
            }
            richTextBox_HowTo.Document =
                new FlowDocument(
                    new Paragraph(
                        new Run(this._howto)));
            clearEditor();
            isSearchOptionChanged = false;
            //
            IsVisibleChanged += delegate
            {
                // 表示していない間に、検索ログで評価が付けられていることがある
                if (IsVisible) { reflectRatings(_recLogItems.ToList()); }
            };
        }

        #region - Method -
        #endregion

        void clear_recLogItems()
        {
            this.listView_RecLog.clearSortDescriptions();
            _recLogItems.Clear();
        }

        void search()
        {
            if (!Settings.Instance.RecLog_SearchLog_IsEnabled)
            {
                MessageBox.Show(notEnabledMessage);
                return;
            }
            //
            clear_recLogItems();
            clearEditor();
            //
            if (searchColumn == DB_RecLog.searchColumns.NONE)
            {
                MessageBox.Show("エラー：検索対象を1つ以上選択してください。");
            }
            else
            {
                List<RecLogItem> recLogItemList1 = getRecLogList(textBox_Search.Text, searchResultLimit, recodeStatus, searchColumn,
                    isNotRatedAfterOnly0: checkBox_NotRatedAfterOnly.IsChecked == true);
                foreach (var item in recLogItemList1)
                {
                    _recLogItems.Add(item);
                }
                System.Threading.Tasks.Task.Factory.StartNew(() =>
                {
                    foreach (var item in recLogItemList1)
                    {
                        item.isRecFileExist = File.Exists(item.recFilePath);
                    }
                });
                reflectRatings(recLogItemList1);
            }
        }

        /// <summary>
        /// 一覧の番組に、保存されている評価を表示する
        /// </summary>
        void reflectRatings(List<RecLogItem> items0)
        {
            if (items0.Count == 0) { return; }
            //
            int ratingChangedCount1 = _ratingChangedCount;
            System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                ProgramRatingIndex index1 = _db_ProgramRating.loadIndex();
                if (index1 == null) { return; }
                //
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (ratingChangedCount1 != _ratingChangedCount)
                    {
                        // 読んでいる間に評価が変えられた。変える前の評価に戻さないよう、読み直す
                        reflectRatings(items0);
                        return;
                    }
                    foreach (var item1 in items0)
                    {
                        item1.programRating = index1.find(item1.epgEventInfoR);
                    }
                }));
            });
        }

        /// <summary>
        /// 選択中の番組の評価を変える。
        /// 見た後の評価を付けた番組は、「録画完了」なら「視聴済み」にする
        /// </summary>
        /// <param name="rating0">nullは取り消し</param>
        void changeRating(int? rating0)
        {
            RatingComboBox.closeDropDown();
            //
            List<RecLogItem> items1 = listView_RecLog.SelectedItems.Cast<RecLogItem>().ToList();
            foreach (var group1 in items1.GroupBy(x1 => x1.isRatedAfterViewing).ToList())
            {
                List<RecLogItem> items2 = group1.ToList();
                List<ProgramRatingItem> ratings1 = _db_ProgramRating.save(items2.Select(x1 => (EpgEventInfo)x1.epgEventInfoR).ToList(), group1.Key, rating0);
                if (ratings1 == null)
                {
                    MessageBox.Show(DB_ProgramRating.saveErrorMessage, "評価", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                _ratingChangedCount++;
                for (int i1 = 0; i1 < items2.Count; i1++)
                {
                    items2[i1].programRating = ratings1[i1];
                }
                if (group1.Key && rating0 != null)
                {
                    changeStatus_Recorded2Viewed(items2.Where(x1 => x1.recodeStatus == RecLogItem.RecodeStatuses.録画完了).ToList());
                }
            }
        }

        void changeStatus_Recorded2Viewed(List<RecLogItem> items0)
        {
            if (db_RecLog.updateRecorded2Viewed(items0.Select(x1 => x1.ID).ToList()) < 0) { return; }
            //
            foreach (var item1 in items0)
            {
                item1.recodeStatus = RecLogItem.RecodeStatuses.視聴済み;
                if (item1 == _recLogItem_Edit && RecLogItem.RecodeStatuses.録画完了.Equals(comboBox_Edit_Status.SelectedItem))
                {
                    // 編集欄を古い状態のままにすると、「更新」を押した時に「録画完了」へ戻ってしまう。編集した印(枠)は付けない
                    Thickness border1 = border_RecStatus.BorderThickness;
                    comboBox_Edit_Status.SelectedItem = item1.recodeStatus;
                    border_RecStatus.BorderThickness = border1;
                }
            }
        }

        public List<RecLogItem> getRecLogList(string searchWord0, int resultLimit0, RecLogItem.RecodeStatuses recodeStatuse0 = RecLogItem.RecodeStatuses.ALL,
            DB_RecLog.searchColumns searchColumns0 = DB_RecLog.searchColumns.title, EpgContentInfo epgContentInfo0 = null, bool isNotRatedAfterOnly0 = false)
        {
            List<RecLogItem> recLogItemList1;
            switch (searchMethod)
            {
                case searchMethods.LIKE:
                    recLogItemList1 = db_RecLog.search_Like(searchWord0, recodeStatuse0, searchColumns0, resultLimit0, epgContentInfo0, isNotRatedAfterOnly0);
                    break;
                case searchMethods.Contrains:
                    recLogItemList1 = db_RecLog.search_Fulltext(searchWord0, recodeStatuse0, searchColumns0, resultLimit0, epgContentInfo0, false, isNotRatedAfterOnly0);
                    break;
                case searchMethods.Freetext:
                    recLogItemList1 = db_RecLog.search_Fulltext(searchWord0, recodeStatuse0, searchColumns0, resultLimit0, epgContentInfo0, true, isNotRatedAfterOnly0);
                    break;
                default:
                    throw new NotSupportedException();
            }

            return recLogItemList1;
        }

        public void Init(MainWindow mainWindow0)
        {
            _mainWindow = mainWindow0;
            //
            // 起動時に、録画ログの予約の記録を、予約一覧と照合する。
            // 予約情報の更新通知は、アプリを閉じている間の予約の変更では来ないので、その取りこぼしを直す。
            _isStartupSyncPending = true;
            trySyncAtStartup();
        }

        /// <summary>起動時の照合が、まだ行われていないか</summary>
        bool _isStartupSyncPending = false;

        /// <summary>
        /// 起動時の照合を、条件が揃っていれば1回だけ行う。
        /// 照合には、予約情報とEPGデータが読み込まれている必要がある。
        /// 起動の時点でEPGが読み込まれていないことがあるので、揃っていなければ、EPGの更新の後にもう一度試す。
        /// </summary>
        void trySyncAtStartup()
        {
            if (!_isStartupSyncPending) { return; }
            if (!Settings.Instance.RecLog_SearchLog_IsEnabled || CommonManager.Instance.NWMode == true)
            {
                _isStartupSyncPending = false;   // 録画ログが無効、またはNWモード(録画ログの更新は行わない)
                return;
            }
            DBManager db1 = CommonManager.Instance.DB;
            if (!db1.IsReserveInfoLoaded || !db1.IsEpgLoaded)
            {
                addDBLog("起動時の照合は待機中(予約情報:" + (db1.IsReserveInfoLoaded ? "読込済" : "未読込") + " EPG:" + (db1.IsEpgLoaded ? "読込済" : "未読込") + ")");
                return;
            }
            _isStartupSyncPending = false;
            addDBLog("起動時の照合を開始");
            update(UpdateNotifyItem.ReserveInfo);
        }

        public void update(UpdateNotifyItem notifyItem0)
        {
            if (!Settings.Instance.RecLog_SearchLog_IsEnabled) { return; }
            if (CommonManager.Instance.NWMode == true) { return; }
            //
            switch (notifyItem0)
            {
                case UpdateNotifyItem.EpgData:
                    if (_bgw_Update_EpgData.IsBusy)
                    {
                        ;
                    }
                    else
                    {
                        _bgw_Update_EpgData.RunWorkerAsync();
                    }
                    break;
                case UpdateNotifyItem.ReserveInfo:
                    if (_bgw_Update_ReserveInfo.IsBusy)
                    {
                        ;
                    }
                    else
                    {
                        _bgw_Update_ReserveInfo.RunWorkerAsync();
                    }
                    break;
                case UpdateNotifyItem.RecInfo:
                    if (_bgw_Update_RecInfo.IsBusy)
                    {
                        ;
                    }
                    else
                    {
                        _bgw_Update_RecInfo.RunWorkerAsync();
                    }
                    break;
            }
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="epgEventInfo0"></param>
        /// <param name="original_network_id0"></param>
        /// <param name="transport_stream_id0"></param>
        /// <param name="service_id0"></param>
        /// <param name="event_id0"></param>
        /// <returns>放送中止？</returns>
        bool getEpgEventInfo(out EpgEventInfo epgEventInfo0, ushort original_network_id0, ushort transport_stream_id0, ushort service_id0, ushort event_id0, DateTime startTime0)
        {
            epgEventInfo0 = null;
            if (event_id0 == ushort.MaxValue) { return false; } // プログラム予約
            bool isBroadCastCancelled1 = false;
            UInt64 key1 = CommonManager.Create64Key(original_network_id0, transport_stream_id0, service_id0);
            if (CommonManager.Instance.DB.ServiceEventList.ContainsKey(key1) == true)
            {
                List<EpgEventInfo> eventList1 = CommonManager.Instance.DB.ServiceEventList[key1].eventList;
                foreach (EpgEventInfo epgEventInfo1 in eventList1)
                {
                    if (epgEventInfo1.event_id == event_id0)
                    {
                        epgEventInfo0 = epgEventInfo1;
                        break;
                    }
                }
                //  1分毎のタイムテーブルを作成してEPGデータの欠落でないことを確認する
                if (epgEventInfo0 == null)
                {
                    Dictionary<DateTime, EpgEventInfo> timeTable1 = new Dictionary<DateTime, EpgEventInfo>();
                    foreach (EpgEventInfo eei1 in eventList1)
                    {
                        DateTime endTime1;
                        if (eei1.DurationFlag == 0)
                        {
                            endTime1 = eei1.start_time;
                        }
                        else
                        {
                            endTime1 = eei1.start_time.AddSeconds(eei1.durationSec);
                        }
                        DateTime date1 = eei1.start_time;
                        do
                        {
                            timeTable1[date1] = eei1;
                            date1 = date1.AddMinutes(1);
                        } while (date1 < endTime1);
                    }
                    if (timeTable1.ContainsKey(startTime0))
                    {
                        isBroadCastCancelled1 = true;
                    }
                }
            }

            return isBroadCastCancelled1;
        }

        void playSelectedItem()
        {
            RecLogItem recLogItem1 = listView_RecLog.SelectedItem as RecLogItem;
            if (recLogItem1 != null)
            {
                CommonManager.Instance.FilePlay(recLogItem1.recFilePath, 0);
            }
        }

        void deleteRecLogItems()
        {
            StringBuilder sb1 = new StringBuilder();
            sb1.AppendLine("録画ログを削除します");
            sb1.AppendLine("削除アイテム数：" + listView_RecLog.SelectedItems.Count);
            //foreach (RecLogItem item in listView_RecLog.SelectedItems)
            //{
            //    sb1.AppendLine("・" + item.tvProgramTitle);
            //}
            if (MessageBox.Show(sb1.ToString(), "録画ログの削除", MessageBoxButton.OKCancel, MessageBoxImage.Exclamation, MessageBoxResult.OK) == MessageBoxResult.OK)
            {
                List<RecLogItem> recLogItems1 = new List<RecLogItem>();
                foreach (RecLogItem item in listView_RecLog.SelectedItems)
                {
                    recLogItems1.Add(item);
                }
                foreach (var item in recLogItems1)
                {
                    _recLogItems.Remove(item);
                }
                db_RecLog.delete(recLogItems1);
            }
        }

        void clearEditor()
        {
            _recLogItem_Edit = null;
            //
            textBox_Edit_ProgramTitle.Clear();
            label_Editor_Date.Content = null;
            label_Editor_ServiceName.Content = null;
            comboBox_Edit_Status.SelectedItem = null;
            checkBox_AllowOverWrite.IsChecked = false;
            textBox_RecFilePath.Clear();
            richTextBox_Comment.Document.Blocks.Clear();
            richTextBox_ShortInfo_text_char.Document.Blocks.Clear();
            richTextBox_ExtInfo_text_char.Document.Blocks.Clear();
            //
            textBox_Edit_ProgramTitle.BorderThickness = new Thickness(0);
            textBox_RecFilePath.BorderThickness = new Thickness(0);
            border_RecStatus.BorderThickness = new Thickness(0);
            border_AllowOverWrite.BorderThickness = new Thickness(0);
            richTextBox_Comment.BorderThickness = new Thickness(0);
            richTextBox_ShortInfo_text_char.BorderThickness = new Thickness(0);
            richTextBox_ExtInfo_text_char.BorderThickness = new Thickness(0);
        }

        void setRecLogItem2editor()
        {
            RecLogItem recLogItem_Edit1 = listView_RecLog.SelectedItem as RecLogItem;
            if (recLogItem_Edit1 == null) { return; }
            //
            clearEditor();
            grid_Edit.Visibility = Visibility.Visible;
            //
            textBox_Edit_ProgramTitle.Text = recLogItem_Edit1.epgEventInfoR.ShortInfo.event_name;
            label_Editor_Date.Content = CommonManager.ConvertTimeText(
                recLogItem_Edit1.epgEventInfoR.start_time, recLogItem_Edit1.epgEventInfoR.durationSec, false, false, true);
            label_Editor_ServiceName.Content = recLogItem_Edit1.tvStationName +
                " (" + CommonManager.ConvertNetworkNameText(recLogItem_Edit1.epgEventInfoR.original_network_id) + ")";
            comboBox_Edit_Status.SelectedItem = recLogItem_Edit1.recodeStatus;
            checkBox_AllowOverWrite.IsChecked = recLogItem_Edit1.epgAllowOverWrite;
            textBox_RecFilePath.Text = recLogItem_Edit1.recFilePath;
            setText(richTextBox_Comment, recLogItem_Edit1.comment);
            setText(richTextBox_ShortInfo_text_char, recLogItem_Edit1.epgEventInfoR.ShortInfo.text_char);
            setText(richTextBox_ExtInfo_text_char, recLogItem_Edit1.epgEventInfoR.ExtInfo.text_char);
            //
            _recLogItem_Edit = recLogItem_Edit1;
        }

        string getText(RichTextBox richTextBox0)
        {
            string text1 = new TextRange(richTextBox0.Document.ContentStart, richTextBox0.Document.ContentEnd).Text;
            // 最後の段落の終わりにも改行が付くので、除かないと、保存のたびに改行が1つずつ増える
            if (text1.EndsWith(Environment.NewLine))
            {
                text1 = text1.Substring(0, text1.Length - Environment.NewLine.Length);
            }
            return text1;
        }

        void setText(RichTextBox richTextBox0, string text0)
        {
            richTextBox0.Document.Blocks.Add(
                new Paragraph(
                    new Run(text0)));
        }

        void addDBLog(string msg0)
        {
#if DEBUG
            System.Diagnostics.Trace.WriteLine(msg0);
#endif
            listBox_DBLog.Dispatcher.BeginInvoke(
                 new Action(
                     () =>
                     {
                         listBox_DBLog.Items.Insert(0, msg0);
                         if (30 < listBox_DBLog.Items.Count)
                         {
                             listBox_DBLog.Items.RemoveAt(listBox_DBLog.Items.Count - 1);
                         }
                     }));
        }

        bool dbConnectTest()
        {
            addDBLog("DB接続テスト");
            bool isSuccess1 = false;
#if DEBUG
            bool isTestOnly1 = false;
#else
            bool isTestOnly1 = CommonManager.Instance.NWMode;  // NWModeからはテストのみ
#endif
            DB.connectTestResults connectTestResult1 = db_RecLog.connectionTest(isTestOnly1);
            switch (connectTestResult1)
            {
                case DB.connectTestResults.success:
                    addDBLog("成功");
                    isSuccess1 = true;
                    break;
                case DB.connectTestResults.createDB:
                    if (isTestOnly1)
                    {
                        addDBLog("データベースEDCBが見つかりません");
                    }
                    else
                    {
                        addDBLog("データベースを新規作成");
                        System.Threading.Thread.Sleep(5000);    // データベース作成完了を待機
                        db_RecLog.createTable_RecLog_EpgEventInfo();
                    }
                    isSuccess1 = true;
                    break;
                case DB.connectTestResults.serverNotFound:
                    addDBLog("SQLServerが見つかりません");
                    isSuccess1 = false;
                    break;
                case DB.connectTestResults.unKnownError:
                    addDBLog("Unknown Error");
                    isSuccess1 = false;
                    break;
            }
            //
            if (isSuccess1)
            {
                _mainWindow.searchLogView.initSearchLog();
            }

            return isSuccess1;
        }

        void updateReserveInfo()
        {
            // 予約情報の読み込みに失敗していると、予約一覧が空になり、
            // 予約済みの記録が全て「予約が無くなった」として、削除・更新されてしまう
            if (!CommonManager.Instance.DB.IsReserveInfoLoaded)
            {
                addDBLog("予約更新は中止(予約情報が読み込まれていません)");
                return;
            }
            //
            DateTime lastUpdate1 = DateTime.Now;
            //
            int reservedCount_New1 = 0;
            int reservedCount_Update1 = 0;
            foreach (ReserveData rd1 in CommonManager.Instance.DB.ReserveList.Values)
            {
                if (rd1.EventID == ushort.MaxValue) { continue; }   // プログラム予約 => スキップ
                //
                EpgEventInfo epgEventInfo1;
                getEpgEventInfo(out epgEventInfo1, rd1.OriginalNetworkID, rd1.TransportStreamID, rd1.ServiceID, rd1.EventID, rd1.StartTime);
                RecLogItem recLogItem1 = db_RecLog.exists(rd1);
                if (recLogItem1 == null)
                {
                    // 新規登録
                    if (epgEventInfo1 == null)
                    {
                        System.Diagnostics.Trace.WriteLine("RecLogView.updateReserveInfo(): 新規登録: epgEventInfo1 == null" + " - Title: " + rd1.Title);
                    }
                    else
                    {
                        reservedCount_New1++;
                        RecLogItem recLogItem2 = new RecLogItem()
                        {
                            lastUpdate = lastUpdate1,
                            epgEventInfoR = new EpgEventInfoR(epgEventInfo1, lastUpdate1)
                        };
                        if (!rd1.IsEnabled)   // 無効の予約
                        {
                            recLogItem2.recodeStatus = RecLogItem.RecodeStatuses.無効登録;
                        }
                        else
                        {
                            recLogItem2.recodeStatus = RecLogItem.RecodeStatuses.予約済み;
                        }
                        db_RecLog.insert(recLogItem2);
                    }
                }
                else
                {
                    //更新
                    reservedCount_Update1++;
                    recLogItem1.lastUpdate = lastUpdate1;
                    if (epgEventInfo1 == null)
                    {
                        System.Diagnostics.Trace.WriteLine("RecLogView.updateReserveInfo(): 更新: epgEventInfo1 == null" + ": " + rd1.Title + " - " + rd1.StartTime);
                    }
                    else if (!rd1.IsEnabled)   // 無効の予約
                    {
                        if (recLogItem1.recodeStatus != RecLogItem.RecodeStatuses.無効登録)
                        {
                            recLogItem1.recodeStatus = RecLogItem.RecodeStatuses.無効登録;
                            reservedCount_New1++;
                        }
                    }
                    else
                    {
                        if (recLogItem1.recodeStatus != RecLogItem.RecodeStatuses.予約済み)
                        {
                            recLogItem1.recodeStatus = RecLogItem.RecodeStatuses.予約済み;
                            reservedCount_New1++;
                        }
                    }
                    db_RecLog.update(recLogItem1);
                }
            }
            //
            // 予約削除 - 更新されなかったものを対象とする
            //
            List<RecLogItem> list_NotUpdated1 = db_RecLog.select_Reserved_NotUpdated(lastUpdate1);
            List<RecLogItem> list_Deleted1 = new List<RecLogItem>();
            List<RecLogItem> list_RecstatusUpdateErr1 = new List<RecLogItem>();
            foreach (RecLogItem item1 in list_NotUpdated1)
            {
                if (item1.epgEventInfoR != null && lastUpdate1 < item1.epgEventInfoR.start_time)
                {   // 未来に放送
                    list_Deleted1.Add(item1);
                }
                else if (item1.recodeStatus == RecLogItem.RecodeStatuses.無効登録)
                {
                    // 無効登録を削除
                    list_Deleted1.Add(item1);
                }
                else
                {
                    // 録画完了？
                    list_RecstatusUpdateErr1.Add(item1);
                }
            }
            //
            if (0 < list_RecstatusUpdateErr1.Count)
            {
                addDBLog("ステータス更新失敗：" + list_RecstatusUpdateErr1.Count);
                foreach (RecLogItem logItem1 in list_RecstatusUpdateErr1)
                {
                    RecFileInfo rfi1 = null;
                    foreach (RecFileInfo rfi2 in recFileInfoes)
                    {
                        if (logItem1.equals(rfi2))
                        {
                            rfi1 = rfi2;
                            break;
                        }
                    }
                    if (rfi1 != null)
                    {
                        if ((RecEndStatus)rfi1.RecStatus == RecEndStatus.NORMAL)
                        {
                            logItem1.recodeStatus = RecLogItem.RecodeStatuses.録画完了;
                        }
                        else
                        {
                            logItem1.recodeStatus = RecLogItem.RecodeStatuses.録画異常;
                        }
                    }
                    else
                    {
                        logItem1.recodeStatus = RecLogItem.RecodeStatuses.不明;
                    }
                    logItem1.lastUpdate = lastUpdate1;
                    db_RecLog.update(logItem1);
                }
            }
            //
            int reservedCount_Removed1 = db_RecLog.delete(list_Deleted1.ToArray());
            // 番組情報が無くなって、どの予約か分からなくなった行も片付ける（上の処理では拾えない）
            reservedCount_Removed1 += db_RecLog.deleteReservedWithoutEpg();
            //
            addDBLog("予約更新(+" + reservedCount_New1 + ",-" + reservedCount_Removed1 + ") " + lastUpdate1.ToString(_timestampFormat));
            //
            if (0 < reservedCount_New1 || 0 < reservedCount_Removed1)
            {
                _isReserveInfoChanged = true;
            }
        }

        void hideEditor()
        {
            clearEditor();
            grid_Edit.Visibility = Visibility.Collapsed;
        }

        void changeRecordStatus(RecLogItem.RecodeStatuses status0)
        {
            List<RecLogItem> list1 = new List<RecLogItem>();
            foreach (RecLogItem item in listView_RecLog.SelectedItems)
            {
                item.recodeStatus = status0;
                list1.Add(item);
            }
            db_RecLog.update(list1);
        }

        #region - Property -
        #endregion

        public DB_RecLog db_RecLog { get; private set; }

        DB_RecLog.searchColumns searchColumn
        {
            get { return _searchColumn; }
            set
            {
                _searchColumn = value;
                checkBox_Search_Title.IsChecked = value.HasFlag(DB_RecLog.searchColumns.title);
                checkBox_Search_Content.IsChecked = value.HasFlag(DB_RecLog.searchColumns.content);
                checkBox_Search_Comment.IsChecked = value.HasFlag(DB_RecLog.searchColumns.comment);
                checkBox_Search_RecFileName.IsChecked = value.HasFlag(DB_RecLog.searchColumns.recFilePath);
            }
        }
        DB_RecLog.searchColumns _searchColumn = DB_RecLog.searchColumns.NONE;

        RecLogItem.RecodeStatuses recodeStatus
        {
            get { return _recodeStatus; }
            set
            {
                _recodeStatus = value;
                checkBox_RecStatus_Reserved.IsChecked = value.HasFlag(RecLogItem.RecodeStatuses.予約済み);
                checkBox_RecStatus_Recoded.IsChecked = value.HasFlag(RecLogItem.RecodeStatuses.録画完了);
                checkBox_RecStatus_Recoded_Abnormal.IsChecked = value.HasFlag(RecLogItem.RecodeStatuses.録画異常);
                checkBox_RecStatus_Viewed.IsChecked = value.HasFlag(RecLogItem.RecodeStatuses.視聴済み);
                checkBox_RecStatus_Reserved_Null.IsChecked = value.HasFlag(RecLogItem.RecodeStatuses.無効登録);
                checkBox_RecStatus_Cancelled.IsChecked = value.HasFlag(RecLogItem.RecodeStatuses.放送中止);
                checkBox_RecStatus_Unkown.IsChecked = value.HasFlag(RecLogItem.RecodeStatuses.不明);
            }
        }
        RecLogItem.RecodeStatuses _recodeStatus = RecLogItem.RecodeStatuses.NONE;

        bool isSearchOptionChanged
        {
            get { return _isSearchOptionChanged; }
            set
            {
                _isSearchOptionChanged = value;
                if (border_Button_SaveSearchOption != null)
                {
                    if (value)
                    {
                        border_Button_SaveSearchOption.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        border_Button_SaveSearchOption.Visibility = Visibility.Collapsed;
                    }
                }
            }
        }
        bool _isSearchOptionChanged = false;

        int searchResultLimit
        {
            get
            {
                int searchResultLimit1;
                if (int.TryParse(textBox_ResultLimit.Text, out searchResultLimit1))
                {
                    return searchResultLimit1;
                }
                else
                {
                    return Settings.Instance.RecLog_SearchResultLimit;
                }
            }
            set { textBox_ResultLimit.Text = value.ToString(); }
        }

        searchMethods searchMethod
        {
            get
            {
                if (radioButton_SearchMethod_Like.IsChecked == true)
                {
                    return searchMethods.LIKE;
                }
                else if (radioButton_SearchMethod_Contains.IsChecked == true)
                {
                    return searchMethods.Contrains;
                }
                else if (radioButton_SearchMethod_Freetext.IsChecked == true)
                {
                    return searchMethods.Freetext;
                }
                else
                {
                    throw new NotSupportedException();
                }
            }
            set
            {
                switch (value)
                {
                    case searchMethods.LIKE:
                        radioButton_SearchMethod_Like.IsChecked = true;
                        break;
                    case searchMethods.Contrains:
                        radioButton_SearchMethod_Contains.IsChecked = true;
                        break;
                    case searchMethods.Freetext:
                        radioButton_SearchMethod_Freetext.IsChecked = true;
                        break;
                    default:
                        throw new NotSupportedException();
                }
            }
        }

        IEnumerable<RecFileInfo> recFileInfoes
        {
            get
            {
                ErrCode err = CommonManager.Instance.DB.ReloadRecFileInfo();
                if (CommonManager.CmdErrMsgTypical(err, "録画情報の取得") == false)
                {
                    return new RecFileInfo[0];
                }

                return CommonManager.Instance.DB.RecFileInfo.Values;
            }
        }

        #region - Event Handler -
        #endregion

        /// <summary>
        /// EPGデータ更新
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        void _bgw_EpgData_DoWork(object sender, DoWorkEventArgs e)
        {
            DateTime lastUpdate1 = DateTime.Now;
            //
            int epgUpdatedCount1 = 0;
            int epgNotUpdatedCount1 = 0;
            foreach (RecLogItem rli1 in db_RecLog.select_Reserved())
            {
                if (rli1.epgEventInfoR != null && rli1.epgAllowOverWrite)
                {
                    EpgEventInfo epgEventInfo1;
                    bool isBroadCastCancelled1 = getEpgEventInfo(out epgEventInfo1, rli1.epgEventInfoR.original_network_id, rli1.epgEventInfoR.transport_stream_id, rli1.epgEventInfoR.service_id, rli1.epgEventInfoR.event_id, rli1.epgEventInfoR.start_time);
                    if (epgEventInfo1 == null)
                    {
                        if (isBroadCastCancelled1)
                        {
                            addDBLog("放送中止: " + rli1.epgEventInfoR.Title);
                            if (rli1.recodeStatus != RecLogItem.RecodeStatuses.無効登録)
                            {
                                rli1.recodeStatus = RecLogItem.RecodeStatuses.放送中止;
                                db_RecLog.update(rli1);
                            }
                        }
                        else
                        {
                            addDBLog("NOEPG: " + rli1.epgEventInfoR.Title);
                        }
                    }
                    else
                    {
                        EpgEventInfoR epgEventInfoR1 = new EpgEventInfoR(epgEventInfo1, lastUpdate1);
                        epgUpdatedCount1++;
                        epgEventInfoR1.ID = rli1.epgEventInfoID;
                        epgEventInfoR1.lastUpdate = lastUpdate1;
                        db_RecLog.updateEpg(epgEventInfoR1);
                    }
                }
                else
                {
                    epgNotUpdatedCount1++;
                }
            }
            addDBLog("EPG更新(+" + epgUpdatedCount1 + ",-" + epgNotUpdatedCount1 + ") " + lastUpdate1.ToString(_timestampFormat));
            //
            // 放送中止による予約削除
            //
            List<ReserveData> cancelledList1 = new List<ReserveData>();
            foreach (ReserveData rd1 in CommonManager.Instance.DB.ReserveList.Values)
            {
                EpgEventInfo epgEventInfo1;
                bool isBroadCastCancelled1 = getEpgEventInfo(out epgEventInfo1, rd1.OriginalNetworkID, rd1.TransportStreamID, rd1.ServiceID, rd1.EventID, rd1.StartTime);
                if (isBroadCastCancelled1)
                {
                    if (rd1.StartTime.AddMinutes(-5) < DateTime.Now) // EpgDataCap_Bon.exeの起動に要するマージンを考慮する必要がある?
                    {
                        // 既に始まっているものは除外
                        System.Diagnostics.Trace.WriteLine("予約削除中止：録画中");
                    }
                    else
                    {
                        addDBLog("予約削除: " + rd1.Title);
                        cancelledList1.Add(rd1);
                    }
                }
            }
            if (0 < cancelledList1.Count)
            {
                addDBLog("放送中止予約削除: " + cancelledList1.Count);
                MenuUtil.ReserveDelete(cancelledList1);
            }
            //
            // EPGが読み込まれたので、起動時の照合が待機中なら行う
            Dispatcher.BeginInvoke(new Action(trySyncAtStartup));
        }

        /// <summary>
        /// 録画済更新
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        void _bgw_RecInfo_DoWork(object sender, DoWorkEventArgs e)
        {
            DateTime lastUpdate1 = DateTime.Now;
            //
            int recordedCount_New1 = 0;
            foreach (RecFileInfo rfi1 in recFileInfoes)
            {
                RecLogItem recLogItem1 = db_RecLog.exists(RecLogItem.RecodeStatuses.予約済み, rfi1.OriginalNetworkID, rfi1.TransportStreamID, rfi1.ServiceID, rfi1.EventID, rfi1.StartTime);
                if (recLogItem1 != null)
                {
                    //  録画済みに変更
                    recordedCount_New1++;
                    if ((RecEndStatus)rfi1.RecStatus == RecEndStatus.NORMAL)
                    {
                        recLogItem1.recodeStatus = RecLogItem.RecodeStatuses.録画完了;
                    }
                    else
                    {
                        recLogItem1.recodeStatus = RecLogItem.RecodeStatuses.録画異常;
                    }
                    recLogItem1.recFilePath = rfi1.RecFilePath;
                    recLogItem1.lastUpdate = lastUpdate1;
                    db_RecLog.update(recLogItem1);
                }
                else
                {
                    //addMessage("*** RecLogItemが見つからない?");
                }
            }
            //
            addDBLog("録画完了(" + recordedCount_New1 + ") " + lastUpdate1.ToString(_timestampFormat));
        }

        private void _bgw_Update_ReserveInfo_DoWork(object sender, DoWorkEventArgs e)
        {
            System.Threading.Thread.Sleep(1000); // EPG更新を優先させる
            updateReserveInfo();
        }

        private void _bgw_Update_ReserveInfo_RunWorkerCompleted(object sender, RunWorkerCompletedEventArgs e)
        {
            if (_isReserveInfoChanged)
            {
                _isReserveInfoChanged = false;
                if (IsVisible)
                {
                    if (0 < _recLogItems.Count)
                    {
                        search();
                    }
                }
                else
                {
                    clear_recLogItems();
                }
            }
        }

        private void button_Search_Click(object sender, RoutedEventArgs e)
        {
            search();
        }

        private void menu_RecLog_Del_Click(object sender, RoutedEventArgs e)
        {
            deleteRecLogItems();
        }

        private void menu_RecLog_Play_Click(object sender, RoutedEventArgs e)
        {
            playSelectedItem();
        }

        void listViewItem_RecLog_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            if (RatingComboBox.isSourceOf(e)) { return; }
            //
            playSelectedItem();
        }

        private void listViewItem_RecLog_KeyDown(object sender, KeyEventArgs e)
        {
            int? rating1;
            if (RatingComboBox.isRatingKey(e, out rating1))
            {
                changeRating(rating1);
                e.Handled = true;
            }
            else if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                switch (e.Key)
                {
                    case Key.P:
                        playSelectedItem();
                        break;
                }
            }
            else if (Keyboard.Modifiers == ModifierKeys.None)
            {
                switch (e.Key)
                {
                    case Key.Enter:
                        setRecLogItem2editor();
                        break;
                    case Key.Delete:
                        deleteRecLogItems();
                        break;
                    case Key.Escape:
                        listView_RecLog.SelectedItem = null;
                        break;
                }
            }
        }

        private void textBox_Search_KeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    search();
                    break;
            }
        }

        private void button_DB_ConnectTest_Click(object sender, RoutedEventArgs e)
        {
            db_RecLog.setSqlServerMachineName(textBox_MachineName.Text);
            db_RecLog.setSqlServerInstanceName(textBox_InstanceName.Text);
            bool isSuccess1 = dbConnectTest();
            if (isSuccess1)
            {
                Settings.Instance.RecLog_DB_MachineName = textBox_MachineName.Text;
                Settings.Instance.RecLog_DB_InstanceName = textBox_InstanceName.Text;
            }
            border_Button_DB_ConnectTest.BorderThickness = new Thickness();
        }

        private void checkBox_RecLogEnabled_Click(object sender, RoutedEventArgs e)
        {
            if (checkBox_RecLogEnabled.IsChecked == true)
            {
                if (!Settings.Instance.RecLog_SearchLog_IsEnabled)
                {
                    new BlackoutWindow(Window.GetWindow(this)).showWindow("録画・検索ログを有効化します");
                }
                if (dbConnectTest())
                {
                    border_CheckBox_RecLogEnabled.BorderThickness = new Thickness();
                    //
#if !DEBUG
                    if (CommonManager.Instance.NWMode == false)
#endif
                    {
                        int recFileInfoCount1 = 0;
                        BackgroundWorker bgw1 = new BackgroundWorker();
                        bgw1.RunWorkerCompleted += delegate
                        {
                            addDBLog("準備完了");
                        };
                        bgw1.DoWork += delegate
                        {
                            DateTime lastUpdate1 = DateTime.Now;
                            recFileInfoCount1 = db_RecLog.insert(recFileInfoes, lastUpdate1);
                            StringBuilder sb1 = new StringBuilder();
                            sb1.AppendLine("録画完了リストを登録");
                            sb1.Append("　登録数：" + recFileInfoCount1);
                            addDBLog(sb1.ToString());
                            //
                            updateReserveInfo();
                        };
                        bgw1.RunWorkerAsync();
                    }
                }
                else
                {
                    checkBox_RecLogEnabled.IsChecked = false;
                }
                if (checkBox_RecLogEnabled.IsChecked != true)
                {
                    border_CheckBox_RecLogEnabled.BorderThickness = new Thickness(2);
                }
            }
            //
            Settings.Instance.RecLog_SearchLog_IsEnabled = (bool)checkBox_RecLogEnabled.IsChecked;
        }

        private void richTextBox_Comment_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_recLogItem_Edit == null) { return; }

            richTextBox_Comment.BorderThickness = new Thickness(1);
        }

        private void richTextBox_ShortInfo_text_char_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_recLogItem_Edit == null) { return; }

            richTextBox_ShortInfo_text_char.BorderThickness = new Thickness(1);
        }

        private void comboBox_Edit_Status_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_recLogItem_Edit == null) { return; }

            border_RecStatus.BorderThickness = new Thickness(1);
        }

        private void checkBox_AllowOverWrite_Click(object sender, RoutedEventArgs e)
        {
            if (_recLogItem_Edit == null) { return; }

            border_AllowOverWrite.BorderThickness = new Thickness(1);
        }

        private void richTextBox_ExtInfo_text_char_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_recLogItem_Edit == null) { return; }

            richTextBox_ExtInfo_text_char.BorderThickness = new Thickness(1);
        }

        private void button_Edit_Update_Click(object sender, RoutedEventArgs e)
        {
            if (_recLogItem_Edit == null) { return; }
            //
            _recLogItem_Edit.epgEventInfoR.ShortInfo.event_name = textBox_Edit_ProgramTitle.Text;
            if (comboBox_Edit_Status.SelectedItem != null)  // 選択肢に無い状態なら、変えない
            {
                _recLogItem_Edit.recodeStatus = (RecLogItem.RecodeStatuses)comboBox_Edit_Status.SelectedItem;
            }
            _recLogItem_Edit.epgAllowOverWrite = (checkBox_AllowOverWrite.IsChecked == true);
            _recLogItem_Edit.recFilePath = textBox_RecFilePath.Text;
            _recLogItem_Edit.comment = getText(richTextBox_Comment);
            _recLogItem_Edit.epgEventInfoR.ShortInfo.text_char = getText(richTextBox_ShortInfo_text_char);
            _recLogItem_Edit.epgEventInfoR.ExtInfo.text_char = getText(richTextBox_ExtInfo_text_char);
            //
            db_RecLog.edit(_recLogItem_Edit);
            //
            hideEditor();
        }

        private void button_Edit_Cancel_Click(object sender, RoutedEventArgs e)
        {
            hideEditor();
        }

        private void listView_RecLog_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (listView_RecLog.SelectedItems.Count == 0 || 1 < listView_RecLog.SelectedItems.Count)
            {
                hideEditor();
            }
            else
            {
                setRecLogItem2editor();
            }
        }

        private void toggleButton_Setting_Click(object sender, RoutedEventArgs e)
        {
            if (toggleButton_Setting.IsChecked == true)
            {
                panel_Setting.Visibility = Visibility.Visible;
                border_ToggleButton_Setting.BorderThickness = new Thickness(2);
                toggleButton_Setting.Content = "設定を閉じる";
            }
            else
            {
                panel_Setting.Visibility = Visibility.Collapsed;
                border_ToggleButton_Setting.BorderThickness = new Thickness(0);
                toggleButton_Setting.Content = "設定";
                //
                switch (searchMethod)
                {
                    case searchMethods.LIKE:
                        Settings.Instance.RecLog_SearchMethod = searchMethods.LIKE;
                        break;
                    case searchMethods.Contrains:
                        Settings.Instance.RecLog_SearchMethod = searchMethods.Contrains;
                        break;
                    case searchMethods.Freetext:
                        Settings.Instance.RecLog_SearchMethod = searchMethods.Freetext;
                        break;
                    default:
                        throw new NotSupportedException(); ;
                }
                int RecLogWindow_SearchResultLimit1;
                if (int.TryParse(textBox_ResultLimit_RecLogWindow.Text, out RecLogWindow_SearchResultLimit1))
                {
                    Settings.Instance.RecLogWindow_SearchResultLimit = RecLogWindow_SearchResultLimit1;
                }
                Settings.SaveToXmlFile();
                addDBLog("設定を保存しました");
            }
        }

        private void textBox_MachineName_KeyDown(object sender, KeyEventArgs e)
        {
            border_Button_DB_ConnectTest.BorderThickness = new Thickness(2);
        }

        private void textBox_InstanceName_KeyDown(object sender, KeyEventArgs e)
        {
            border_Button_DB_ConnectTest.BorderThickness = new Thickness(2);
        }

        private void textBox_ResultLimit_KeyDown(object sender, KeyEventArgs e)
        {
            isSearchOptionChanged = true;
        }

        private void button_SaveSearchOption_Click(object sender, RoutedEventArgs e)
        {
            Settings.Instance.RecLog_SearchColumn = (int)searchColumn;
            Settings.Instance.RecLog_RecodeStatus = (int)recodeStatus;
            Settings.Instance.RecLog_SearchResultLimit = searchResultLimit;
            //
            Settings.SaveToXmlFile();
            isSearchOptionChanged = false;
            addDBLog("検索オプションを保存しました");

            border_Button_SaveSearchOption.Visibility = Visibility.Collapsed;
        }

        private void button_Reset_Click(object sender, RoutedEventArgs e)
        {
            this.textBox_Search.Clear();
            clear_recLogItems();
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

        private void checkBox_RecStatus_All_Click(object sender, RoutedEventArgs e)
        {
            foreach (CheckBox item in panel_RecStatus_CheckBox.Children)
            {
                item.IsChecked = (((CheckBox)sender).IsChecked == true);
            }
            checkBox_RecStatus_Click(sender, e);
        }

        private void checkBox_Search_All_Click(object sender, RoutedEventArgs e)
        {
            foreach (CheckBox item in panel_Search_CheckBox.Children)
            {
                item.IsChecked = (((CheckBox)sender).IsChecked == true);
            }
            checkBox_Search_Click(sender, e);
        }

        private void listViewItem_RecLog_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            ListViewItem listViewItem1 = (ListViewItem)sender;
            RecLogItem item1 = (RecLogItem)listViewItem1.Content;
            ContextMenu menu1 = listViewItem1.ContextMenu;
            if (!menu1.Items.Contains(_menu_ReserveChangeOnOff))
            {
                menu1.Items.Add(_menu_ReserveChangeOnOff);
            }
            if (!menu1.Items.Contains(_menu_OpenChgReserveDialog))
            {
                menu1.Items.Add(_menu_OpenChgReserveDialog);
            }
            if (listView_RecLog.SelectedItems.Count == 1
                && (item1.recodeStatus == RecLogItem.RecodeStatuses.予約済み || item1.recodeStatus == RecLogItem.RecodeStatuses.無効登録))
            {
                _menu_ReserveChangeOnOff.IsEnabled = true;
                _menu_OpenChgReserveDialog.IsEnabled = true;
            }
            else
            {
                _menu_ReserveChangeOnOff.IsEnabled = false;
                _menu_OpenChgReserveDialog.IsEnabled = false;
            }
        }

        private void menu_RecLog_OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            RecLogItem recLogItem1 = listView_RecLog.SelectedItem as RecLogItem;
            if (recLogItem1 != null)
            {
                if (File.Exists(recLogItem1.recFilePath))
                {
                    FileInfo fi1 = new FileInfo(recLogItem1.recFilePath);
                    System.Diagnostics.Process.Start(fi1.DirectoryName);
                }
                else
                {
                    MessageBox.Show("ファイルが見つかりません。", "失敗", MessageBoxButton.OK, MessageBoxImage.Exclamation);
                }
            }
        }

        private void menu_RecLog_DeleteRecFile_Click(object sender, RoutedEventArgs e)
        {
            List<RecLogItem> recLogItems1 = new List<RecLogItem>();
            foreach (RecLogItem item1 in listView_RecLog.SelectedItems)
            {
                if (item1.isRecFileExist)
                {
                    recLogItems1.Add(item1);
                }
            }
            if (1 < listView_RecLog.SelectedItems.Count)
            {
                StringBuilder sb1 = new StringBuilder();
                sb1.AppendLine("以下の番組の録画ファイルを削除します。");
                sb1.AppendLine();
                foreach (RecLogItem item1 in listView_RecLog.SelectedItems)
                {
                    if (item1.isRecFileExist)
                    {
                        sb1.AppendLine("・" + item1.tvProgramTitle);
                    }
                }
                if (MessageBox.Show(sb1.ToString(), "複数ファイルの削除", MessageBoxButton.OKCancel, MessageBoxImage.Exclamation, MessageBoxResult.OK) == MessageBoxResult.Cancel)
                {
                    return;
                }
            }
            try
            {
                foreach (RecLogItem item1 in recLogItems1)
                {
                    FileSystem.DeleteFile(item1.recFilePath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                    item1.isRecFileExist = File.Exists(item1.recFilePath);
                }
            }
            catch (Exception ex0)
            {
                MessageBox.Show(ex0.Message);
            }
        }

        private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            CommonManager.Instance.FilePlay(e.Uri.OriginalString, 0);
        }

        private void checkBox_RecStatus_Click(object sender, RoutedEventArgs e)
        {
            _recodeStatus = RecLogItem.RecodeStatuses.NONE;
            if (checkBox_RecStatus_Reserved.IsChecked == true)
            {
                _recodeStatus |= RecLogItem.RecodeStatuses.予約済み;
            }
            if (checkBox_RecStatus_Recoded.IsChecked == true)
            {
                _recodeStatus |= RecLogItem.RecodeStatuses.録画完了;
            }
            if (checkBox_RecStatus_Recoded_Abnormal.IsChecked == true)
            {
                _recodeStatus |= RecLogItem.RecodeStatuses.録画異常;
            }
            if (checkBox_RecStatus_Viewed.IsChecked == true)
            {
                _recodeStatus |= RecLogItem.RecodeStatuses.視聴済み;
            }
            if (checkBox_RecStatus_Reserved_Null.IsChecked == true)
            {
                _recodeStatus |= RecLogItem.RecodeStatuses.無効登録;
            }
            if (checkBox_RecStatus_Cancelled.IsChecked == true)
            {
                _recodeStatus |= RecLogItem.RecodeStatuses.放送中止;
            }
            if (checkBox_RecStatus_Unkown.IsChecked == true)
            {
                _recodeStatus |= RecLogItem.RecodeStatuses.不明;
            }
            //
            isSearchOptionChanged = (_recodeStatus != (RecLogItem.RecodeStatuses)Settings.Instance.RecLog_RecodeStatus); ;
        }

        private void checkBox_Search_Click(object sender, RoutedEventArgs e)
        {
            _searchColumn = DB_RecLog.searchColumns.NONE;
            if (checkBox_Search_Title.IsChecked == true)
            {
                _searchColumn |= DB_RecLog.searchColumns.title;
            }
            if (checkBox_Search_Content.IsChecked == true)
            {
                _searchColumn |= DB_RecLog.searchColumns.content;
            }
            if (checkBox_Search_Comment.IsChecked == true)
            {
                _searchColumn |= DB_RecLog.searchColumns.comment;
            }
            if (checkBox_Search_RecFileName.IsChecked == true)
            {
                _searchColumn |= DB_RecLog.searchColumns.recFilePath;
            }
            //
            isSearchOptionChanged = (_searchColumn != (DB_RecLog.searchColumns)Settings.Instance.RecLog_SearchColumn);
        }

        string _howto = @"
[HOWTO]

１．できること

　・予約済みまたは録画済み番組情報の検索および編集。
　・「録画ログ」タブでキーワード検索、検索結果を編集
　・「予約一覧」、「番組表」、「検索ウインドウ」などの右クリック・メニューからタイトルをキーワードにした録画ログ検索
　・「検索ログ」の検索結果に、録画済みかどうかを表示（「検索ログ」の「ヘルプ」を参照）
　・番組に1～5の評価を付ける（８－４．）


２．準備

　この機能を使用するにはSQLServerが必要です。
　フルテキスト検索が使えるものをインストールして下さい。

　　・インストール中の「機能」選択で、「インスタンス機能」-「データベースエンジンサービス」-「検索のためのフルテキスト抽出とセマンティック抽出」にチェックをします。（バージョンにより、画面の表記が異なることがあります）
　　・動作確認：SQL Server 2022 Developer Edition
　　・SQL Server 2014 Expressは、2024年7月にサポートが終了しています。新しく入れる場合は、サポート中のバージョンを使って下さい。

　ダウンロード：
　　https://www.microsoft.com/ja-jp/sql-server/sql-server-downloads


３．最初の設定

　「録画ログ」タブの左下の「設定」を押すと、設定欄が開きます。

　　１．「SQLServerコンピュータ名」と「SQLServerインスタンス名」を入力します。（初期値：このPCの名前、SQLEXPRESS）
　　２．「DB接続テスト」を押して、ログ欄に「成功」と表示されることを確認します。
　　３．「録画・検索ログを有効にする」をチェックします。データベース「EDCB」が無ければ、新規に作成されます。ログ欄に「準備完了」と表示されるまで待ちます。

　・接続はWindows認証です。別のPCのSQLServerに接続する場合は、そのPCに接続できるWindowsアカウントでEpgTimerを実行して下さい。
　・データベースの作成と「準備完了」の表示は、ネットワークモードではないEpgTimerだけが行います。最初の有効化は、ネットワークモードではないEpgTimerで行って下さい。（ネットワークモードでは「データベースEDCBが見つかりません」と表示されます。）


４．ネットワークモードのEpgTimerで使う

　SQLServerをリモート接続できるように設定（ファイアウォールなど）すれば、ネットワークモードのEpgTimerでも、録画ログの検索と編集、「検索ログ」の利用ができます。

　ただし、録画ログの更新（６．の自動更新）は、ネットワークモードではないEpgTimerだけが行います。ネットワークモードのEpgTimerだけを使っていると、録画ログは更新されません。録画ログを更新するEpgTimerを、サーバーと同じPCなどで常に起動しておいて下さい。

　SQL Serverのリモート接続設定メモ
　　・SQL Server構成マネージャ「ネットワーク構成」「TCP/IP」を「有効」
　　　構成マネージャの起動コマンド：SQL Server 2014は「SQLServerManager12.msc」、2022は「SQLServerManager16.msc」
　　・SQL Server Browserサービスを起動
　　・ファイアウォールで許可
　　　TCP 1433 (SQLServer)
　　　UDP 1434 (Server Browser)


５．録画ステータス

　予約済み：EDCBに予約されている（有効な予約）
　無効登録：EDCBに予約があるが、無効にしている
　録画完了：録画が正常に終了した
　録画異常：録画が正常に終了しなかった
　視聴済み：手動で付けるステータス（見終わった番組）。「録画完了」の番組に見た後の評価を付けた時は、自動で付く（８－４．）
　不明　　：予約が無くなり、録画結果も見つからない
　放送中止：予約していた番組が、EPGから無くなった（放送中止と判断した）

　ステータスは手動で変更できます。
　　・「録画ログ」タブ：検索結果を右クリック - 「ステータス変更」
　　・「録画ログ・ウインドウ」、「検索ログ」：検索結果を右クリック - 「録画ステータス変更」
　　　（検索ログで「（無し）」にすると、その番組の録画ログを削除します）


６．録画ログの自動更新

　ネットワークモードではないEpgTimerが、次のときに更新します。結果は、設定欄の左下のログ欄（新しい順に30行）に表示されます。

　・予約が変わったとき（予約更新）
　　　予約を「予約済み」または「無効登録」として記録します。
　　　予約が無くなった記録は、次のように整理します。
　　　　放送前に取り消されたもの、無効の予約が無くなったもの：記録を削除
　　　　放送が終わったもの：録画結果と照合して「録画完了」「録画異常」「不明」に変更
　　　番組情報が失われて、どの予約か分からなくなった「予約済み」「無効登録」の記録も削除します。
　・EPGが更新されたとき（EPG更新）
　　　「予約済み」の記録の番組情報を、最新のEPGに更新します。
　・録画結果が更新されたとき（録画完了）
　　　「予約済み」の記録を、「録画完了」または「録画異常」に変更します。
　・EpgTimerの起動時
　　　録画ログを予約一覧と照合します（予約更新と同じ処理です。EPGの読み込みを待って行います）。EpgTimerを使っていない間に変わった予約が反映されます。

　ログ欄の読み方
　　予約更新(+N,-M)
　　　　N：新たに記録した予約、または「予約済み」「無効登録」が変わった予約の数
　　　　M：削除した記録の数
　　EPG更新(+n,-m)
　　　　n：番組情報を更新した記録の数
　　　　m：更新しなかった記録の数（番組情報が無いもの、「EPGデータの自動更新を許可」をオフにしたもの）
　　録画完了(N)：録画結果から「録画完了」「録画異常」に変えた記録の数
　　ステータス更新失敗：N：予約が無くなった記録（N件）を、録画結果で更新します。エラーではありません
　　放送中止: ○○：予約していた番組がEPGから無くなり、「放送中止」にした
　　NOEPG: ○○：EPGが見つからないが、放送中止とは判断できなかった（EPGの欠落など）
　　予約削除: ○○、放送中止予約削除: N：放送中止と判断した予約を、EDCBから削除した（８－２．）
　　起動時の照合は待機中(…)、起動時の照合を開始：起動時の照合の進み具合
　　予約更新は中止(予約情報が読み込まれていません)：予約情報を読めなかったので、記録を変更しなかった


７．録画済みかどうかの判定

　「検索ログ」では、検索の直後、録画が終わった時、「番組名を録画ログ検索」ボタンを押した時に、検索結果の番組が、録画ログにある番組（再放送など）と同じ番組かを調べて、状態列に表示します。
　番組名の表記ゆれを吸収して比べる、決まった規則で判定します（AIや外部サービスは使いません）。

　・同じとみなす違い
　　　全角と半角、大文字と小文字、ひらがなとカタカナ、[新][再][字]などの記号、話数の書き方（第3話、#3）、番組名と副題の区切りの有無
　　　（字幕版）（吹替版）の有無、番組名のあとの「◆○○特集◆」「◆○○大集合！◆」
　・別の回とみなす違い
　　　話数、最終話と第N話、前編と後編
　　　番組名のあとの【見出し】（4文字以上）
　　　製作年（「(1993)」と「(2001)」）。話数のある番組は、検索結果の側だけに年がある場合も別の回
　　　番号（「Part1」と「Part2」）、型番（「X5」と「X5 S」）
　　　「コーナー名」と「コーナー名 具体的な題」
　　　ジャンル（録画ログにジャンルがあり、大分類が1つも一致しない）
　・検索結果の番組に話数も副題も書かれていない場合は、同じ番組名の録画があれば、録画済みとみなします。
　・省略された題名は、別の回とみなされることがあります。違うときは、検索結果を右クリックして「録画ステータス変更」で、手動で直せます。
　・番組名が書き換えられた再放送（[再]、または番組名に「選」が付いたもの）は、番組名が似ていて、番組概要も同じ録画（録画完了・視聴済み）があれば、録画済みとみなします。
　　　番組概要が短いもの（40文字未満）は、別の回でも同じ文になりやすいので、対象にしません。
　・再放送（[再]）で、番組概要は違っていても、番組名が似ている録画（録画完了・視聴済み）があれば、状態列に「録?」（録画済みの可能性あり）と表示します。
　　　最初の語（「ＮＨＫスペシャル」など）が同じで、残りの部分が似ているものが対象です。話数や番号が違うものは除きます。
　　　似ているだけなので、録画済みとはみなさず、「録画済みは除く」でも非表示にしません。
　・同じ番組がそれより前の放送で予約してあれば、状態列に「(予)」と表示し、録画済みに準じて扱います（「録画済みは除く」で非表示にします）。
　　　対象は、再放送（[再]）と、[再]が付いていなくても、番組名と、話数または副題が同じ放送です。
　　　[再]が付いていない放送では、「第○回」の話数と、「～」で区切った副題は、別の内容の放送にも同じものが付くことがあるので、根拠にしません。
　　　無効の予約、チューナー不足の予約、視聴だけの予約は、根拠にしません。再放送の側に話数や副題が無く、どの回か分からないものも除きます。
　　　今の予約に合わせて付け直すので、予約を取り消すと、表示に戻ります。
　・「チェック」した検索結果は、録画済みかどうかの判定の対象になりません。
　・「放送中止」の記録は、録画していないので、この判定の根拠にしません。
　・録画ログの検索方法（８－３．）とトリムワード（８－１．）は、この判定には使いません。


８．その他

　８－１．「録画ログ・ウインドウ」
　　・トリム・ワード（検索の際に取り除かれる文字）の編集
            「テキストボックス」-「右クリックメニュー」-「トリムワードの編集」
        ・検索結果の録画ステータス変更
　　　「検索結果」-「右クリックメニュー」-「録画ステータス変更」
　　・番組名が似ている録画の表示
　　　再放送（[再]、または番組名に「選」が付いたもの）で番組名が書き換えられていても、番組名が似ている録画（録画完了・視聴済み）を、「番組名が似ている録画」として検索結果の下に表示します。元の放送から再放送を探す時も同じです。
　　　番組概要も同じものは、同じ番組として、検索結果に表示します。

　８－２．「放送中止番組の予約削除を自動化」
　　・予約時のEPGイベントIDが削除され、かつ、同じ放送局の別の番組のEPGが予約の開始時刻をカバーしている場合に、その番組が放送中止になったと判断してEpgTimerから予約削除を実行する
　　・ネットワークモードではないEpgTimerだけが行う。録画ログを有効にしていると常に動き、オン・オフの設定は無い
　　・次の場合は削除しない
　　　　開始まで5分を切っている予約（録画中を含む）
　　　　同じ放送局の別の番組のEPGが、予約の開始時刻をカバーしていないもの（EPGの欠落かもしれない）
　　・放送局がそのEPGイベントIDを削除してもEDCBが古いEPGデータを保持し続けていることがあり、その場合は実際と異なり放送中止と判断されない。

　８－３．検索方法（設定欄）
　　・LIKE：精度が高い。少し遅い
　　・Contains：まれに検索漏れがある。早い
　　・Freetext：あいまい検索。早い

　８－４．評価
　　番組に1～5の評価を付けられます。一覧の「評価」列に表示します。
　　検索ログで付けた「見る前の評価」（期待）は録画ログに引き継がれ、録画ログで「見た後の評価」に直せます。直しても見る前の評価は消えず、両方がデータベースに残ります。
　　　目安（左が見る前、右が見た後）。空欄は未評価です。
　　　　5：ぜひ見たい／特に良い
　　　　4：見たい／好き
　　　　3：どちらでもよい／普通
　　　　2：あまり見たくない／いまいち
　　　　1：興味がない／合わない
　　・評価は番組情報の写しと一緒に保存するので、検索結果や録画ログを削除しても残ります。
　　・引き継ぐのは、評価した放送そのものを録画した場合だけです。別の日の再放送には引き継ぎません。

　　検索ログ（検索結果の一覧）
　　・「評価」列をクリックして選ぶか、番組を選んで、キーの1～5で評価、0で取り消し。複数の番組を選択している時は、そのどれかの「評価」列で選ぶと、まとめて付けられます（キーも同じ）。
　　・1と2を付けると、同時にチェック済みになります。チェック済みを非表示にしている時は、次の番組が選択されます。3～5ではチェックは変わりません。取り消しても、チェックは外れません。
　　・評価は番組ごとに1つなので、同じ番組が複数の検索ログにあれば、どれにも同じ評価が表示されます。
　　・「もう見た」「時間が合わない」などで見送る番組は、評価せずにチェックだけ付けると、「興味がない」と区別できます。

　　録画ログ（「録画ログ」タブの検索結果の一覧）
　　・評価の付け方は、検索ログと同じです。
　　・表示の「4」は見た後の評価、「(4)」は見る前の評価（見た後の評価はまだ）です。カーソルを合わせると、両方の評価と日付を表示します。
　　・見た後も同じ評価なら、もう一度同じ評価を付けると、見た後の評価として確定します。
　　・取り消しは、見た後の評価を取り消し、見る前の評価の表示に戻します。
　　・見た後の評価を付けると、ステータスが「録画完了」の番組は「視聴済み」に変わります（取り消しても「視聴済み」のままです）。
　　・ステータスが「予約済み」「無効登録」「放送中止」の番組に付けた評価は、見る前の評価になります。
　　・左側の「見た後の評価がまだ」をチェックして検索すると、「録画完了」「録画異常」「視聴済み」のうち、見た後の評価を付けていない番組だけを表示します。
";

    }
}