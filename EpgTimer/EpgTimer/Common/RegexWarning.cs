using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace EpgTimer
{
    /// <summary>検索キーワードの正規表現の問題を、入力が止まった時に表示する</summary>
    public class RegexWarning
    {
        // 「(」を入力した途端に表示されるのを避ける
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };

        /// <param name="view">表示する場所。問題が無い間は隠す</param>
        /// <param name="check">問題を文で返す。無ければ null</param>
        public RegexWarning(TextBlock view, Func<string> check)
        {
            view.Visibility = Visibility.Collapsed;
            timer.Tick += (sender, e) =>
            {
                timer.Stop();
                view.Text = check();
                view.Visibility = string.IsNullOrEmpty(view.Text) ? Visibility.Collapsed : Visibility.Visible;
            };
        }

        /// <summary>検索条件が変わった時に呼ぶ</summary>
        public void Update()
        {
            timer.Stop();
            timer.Start();
        }
    }
}
