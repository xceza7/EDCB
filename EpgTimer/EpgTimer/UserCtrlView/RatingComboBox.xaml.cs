using EpgTimer.DefineClass;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace EpgTimer.UserCtrlView
{
    /// <summary>
    /// 一覧(ListView)の行の中で、番組の評価を選ぶComboBox。
    /// 行の評価をSelectedItemに結び付けず、選ばれたことだけをRatingSelectedで知らせる。
    /// 表示中の評価と同じものを選び直せるようにするため(見る前の評価を、見た後の評価として確定する)と、
    /// 行の使い回し(仮想化)や、ホイール・矢印キーで、評価が変わらないようにするため
    /// </summary>
    public partial class RatingComboBox : ComboBox
    {

        #region - Constructor -
        #endregion

        public RatingComboBox()
        {
            InitializeComponent();
        }

        #region - Method -
        #endregion

        /// <summary>
        /// 評価を付けるキー(1〜5、0は取り消し)か。テンキーも使える
        /// </summary>
        /// <param name="rating0">nullは取り消し</param>
        public static bool isRatingKey(KeyEventArgs e, out int? rating0)
        {
            rating0 = null;
            if (Keyboard.Modifiers != ModifierKeys.None) { return false; }
            //
            int number1;
            if (Key.D0 <= e.Key && e.Key <= Key.D9)
            {
                number1 = e.Key - Key.D0;
            }
            else if (Key.NumPad0 <= e.Key && e.Key <= Key.NumPad9)
            {
                number1 = e.Key - Key.NumPad0;
            }
            else
            {
                return false;
            }
            if (ProgramRatingItem.MAX < number1) { return false; }
            //
            rating0 = (number1 == 0) ? (int?)null : number1;
            return true;
        }

        /// <summary>
        /// 評価のComboBoxの上での操作か。行のダブルクリックは、続けて2回クリックしただけでも起きるので、区別する
        /// </summary>
        public static bool isSourceOf(RoutedEventArgs e)
        {
            return findAncestor<RatingComboBox>(e.OriginalSource as DependencyObject) != null;
        }

        /// <summary>
        /// 開いている選択肢を閉じる。評価を付ける時は、付け方や、評価が変わるかどうかに関係なく、必ず呼ぶこと。
        /// 数字キーは、ComboBoxではなく行に届くこともあり、その時はComboBoxの処理では閉じない
        /// </summary>
        public static void closeDropDown()
        {
            if (_opened == null) { return; }
            //
            RatingComboBox comboBox1 = _opened;
            comboBox1.IsDropDownOpen = false;
            Popup popup1 = comboBox1.GetTemplateChild("PART_Popup") as Popup;
            if (popup1 != null) { popup1.SetCurrentValue(Popup.IsOpenProperty, false); }
        }

        static T findAncestor<T>(DependencyObject obj0) where T : DependencyObject
        {
            while (obj0 != null && !(obj0 is T))
            {
                obj0 = (obj0 is Visual ? VisualTreeHelper.GetParent(obj0) : null) ?? LogicalTreeHelper.GetParent(obj0);
            }
            return (T)obj0;
        }

        /// <summary>
        /// 行をクリックした時と同じように、行を選択する(Ctrl・Shiftによる複数選択も)
        /// </summary>
        static void clickRow(ListViewItem row0, MouseButtonEventArgs e)
        {
            row0.RaiseEvent(new MouseButtonEventArgs(e.MouseDevice, e.Timestamp, e.ChangedButton)
            {
                RoutedEvent = UIElement.MouseLeftButtonDownEvent,
                Source = row0
            });
        }

        #region - Property -
        #endregion

        /// <summary>選択肢を表示中のもの(同時に開くのは1つだけ)</summary>
        static RatingComboBox _opened = null;

        /// <summary>
        /// 表示する評価。"(4)"のように、選択肢に無いものも表示する
        /// </summary>
        public string RatingText
        {
            get { return (string)GetValue(RatingTextProperty); }
            set { SetValue(RatingTextProperty, value); }
        }
        public static readonly DependencyProperty RatingTextProperty =
            DependencyProperty.Register("RatingText", typeof(string), typeof(RatingComboBox));

        #region - Event Handler -
        #endregion

        /// <param name="rating0">nullは取り消し</param>
        public delegate void RatingSelectedHandler(int? rating0);

        /// <summary>
        /// 評価が選ばれた。対象は、一覧で選択中の行(このComboBoxの行を含む)
        /// </summary>
        public event RatingSelectedHandler RatingSelected;

        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonDown(e);
            if (IsDropDownOpen) { return; }
            //
            ListViewItem row1 = findAncestor<ListViewItem>(this);
            if (row1 == null) { return; }
            if (Keyboard.Modifiers != ModifierKeys.None)
            {
                // 複数選択などの操作なので、選択肢は開かない
                clickRow(row1, e);
                e.Handled = true;
            }
            else if (!row1.IsSelected)
            {
                clickRow(row1, e);
                Mouse.Capture(null);    // 一覧が、ドラッグによる選択のために捕まえている
            }
        }

        protected override void OnDropDownOpened(EventArgs e)
        {
            base.OnDropDownOpened(e);
            _opened = this;
            // キー操作を、行ではなく選択肢への操作にする
            if (!IsKeyboardFocusWithin) { Focus(); }
        }

        protected override void OnDropDownClosed(EventArgs e)
        {
            base.OnDropDownClosed(e);
            if (IsDropDownOpen) { return; }     // 閉じてすぐに、また開かれた
            //
            if (_opened == this) { _opened = null; }
            if (IsKeyboardFocusWithin) { focusRow(); }
        }

        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnGotKeyboardFocus(e);
            if (!IsDropDownOpen) { focusRow(); }
        }

        /// <summary>
        /// 閉じている時は、フォーカスを行に置く。一覧をキーで続けて操作できるようにするためと、
        /// 標準のComboBoxは、フォーカスがあると、閉じていてもホイールで選択を変えるため
        /// </summary>
        void focusRow()
        {
            ListViewItem row1 = findAncestor<ListViewItem>(this);
            if (row1 == null) { return; }
            //
            // キー操作の直後は、フォーカスを受けた行だけを、ListViewが選択し直す。複数選択を残すため、ListViewへは伝えない
            KeyboardFocusChangedEventHandler handler1 = (sender, e) => { e.Handled = true; };
            row1.GotKeyboardFocus += handler1;
            row1.Focus();
            row1.GotKeyboardFocus -= handler1;
        }

        protected override void OnSelectionChanged(SelectionChangedEventArgs e)
        {
            // このイベントは親へも伝わる。ListViewが、行の選択が変わったものとして処理しないようにする
            e.Handled = true;
            base.OnSelectionChanged(e);
            if (SelectedIndex < 0) { return; }
            //
            int number1 = ProgramRatingItem.MAX - SelectedIndex;    // 選択肢は、5〜1、取り消しの順(ProgramRatingItem.getLabels())
            // 選択肢が閉じてから知らせる。評価によっては、この行が隠れる
            Dispatcher.BeginInvoke(new Action(() =>
            {
                SelectedIndex = -1;
                if (RatingSelected != null)
                {
                    RatingSelected(number1 == 0 ? (int?)null : number1);
                }
            }));
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            // 閉じている時は、一覧のキー操作にする
            if (!IsDropDownOpen) { return; }
            //
            int? rating1;
            if (isRatingKey(e, out rating1))
            {
                IsDropDownOpen = false;
                SelectedIndex = ProgramRatingItem.MAX - (rating1 ?? 0);
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        void dropDown_ToolTipOpening(object sender, ToolTipEventArgs e)
        {
            e.Handled = true;
        }

    }

}