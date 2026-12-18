using EpgTimer.DefineClass;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace EpgTimer.Common
{
    /// <summary>
    /// 番組タイトルを「シリーズ名・話数・副題」に分解した結果。比較専用で、表示には使わない。
    /// </summary>
    public sealed class TitleKey
    {
        /// <summary>シリーズ名（空白・記号を除き、大文字小文字とカナの違いをなくしたもの）</summary>
        public string Series = string.Empty;
        /// <summary>シリーズ名を空白で区切った語（2文字以上のもの。Seriesと同じ正規化）</summary>
        public List<string> SeriesTokens = new List<string>();
        /// <summary>話数。タイトルに無ければnull</summary>
        public int? Episode;
        /// <summary>副題（Seriesと同じ正規化）。無ければ空文字</summary>
        public string Subtitle = string.Empty;
        /// <summary>シリーズ名と副題をつなげたもの。区切りが無く副題がシリーズ名に続けて書かれた場合の照合に使う</summary>
        public string Full = string.Empty;

        /// <summary>比較に使えるか。シリーズ名が残らないタイトル（"[新]"だけ等）は使えない</summary>
        public bool IsComparable
        {
            get { return 0 < Series.Length; }
        }
    }

    /// <summary>
    /// 録画ログの1件分の、タイトル比較用の情報
    /// </summary>
    public sealed class TitleIndexEntry
    {
        /// <summary>録画ログのID</summary>
        public long ID;
        public RecLogItem.RecodeStatuses Status;
        public TitleKey Key;
        public EpgContentInfo Genre;
    }

    /// <summary>
    /// 番組タイトルの表記ゆれを吸収して、同じ番組かどうかを判定する。
    /// AIを使わない決定的な処理で、同じ入力には必ず同じ結果を返す。
    /// </summary>
    public static class TitleMatcher
    {
        // 🈑 のような囲み文字(U+1F200〜1F2FF)。NFKCで「字」などの普通の文字に変わってしまうので、先に除く
        static readonly Regex rgxEnclosedMark = new Regex("\uD83C[\uDE00-\uDEFF]", RegexOptions.Compiled);
        // [新] [再] 【字】 など、放送の付加情報を表す括弧書き（NFKC正規化後の形）
        static readonly Regex rgxMarkerBracket = new Regex(@"\[[^\]]*\]|【[^】]*】", RegexOptions.Compiled);
        // (新) (再) など、1語だけの付加情報。(3)のような数字は話数なので除かない
        static readonly Regex rgxMarkerParen = new Regex(@"\((?:新|終|再|字|デ|解|二|多|初|生|無|手|双|映|吹)\)", RegexOptions.Compiled);

        // 話数の書き方。上から順に探して、最初に見つかったものを話数とする
        static readonly Regex[] rgxEpisodes = new Regex[]
        {
            new Regex(@"第\s*([0-9]+|[〇一二三四五六七八九十百]+)\s*[話回夜章幕節]", RegexOptions.Compiled),
            new Regex(@"[#♯]\s*([0-9]+)", RegexOptions.Compiled),
            new Regex(@"(?<![A-Za-z])(?:episode|ep)\.?\s*([0-9]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase),
            new Regex(@"その\s*([0-9]+)", RegexOptions.Compiled),
            new Regex(@"\(\s*([0-9]{1,3})\s*\)\s*$", RegexOptions.Compiled),
        };

        // 副題の前に置かれる区切り
        const string SubtitleDelimiters = "「『〜~▽▼◆◇";

        // 副題だけを根拠に同じ番組とみなす時の、副題の最小の長さ（短いとたまたま一致する）
        const int MinSubtitleLength = 4;
        // 副題を根拠にシリーズ名の違いを許す時の、シリーズ名の最小の長さ
        const int MinSeriesLength = 4;

        static readonly Regex rgxSpaces = new Regex(@"\s+", RegexOptions.Compiled);

        /// <summary>
        /// タイトルを分解する
        /// </summary>
        public static TitleKey Parse(string title0)
        {
            TitleKey key1 = new TitleKey();
            string s1 = rgxEnclosedMark.Replace(title0 ?? string.Empty, " ");
            try
            {
                // 全角英数・半角カナ・全角記号(＃や［］)などを統一する
                s1 = s1.Normalize(NormalizationForm.FormKC);
            }
            catch (ArgumentException)
            {
                // 不正なUnicodeの時は、そのまま続ける
            }

            s1 = rgxMarkerBracket.Replace(s1, " ");
            s1 = rgxMarkerParen.Replace(s1, " ");

            // 話数
            foreach (Regex rgx1 in rgxEpisodes)
            {
                Match m1 = rgx1.Match(s1);
                if (m1.Success)
                {
                    int? episode1 = parseNumber(m1.Groups[1].Value);
                    if (episode1 != null)
                    {
                        key1.Episode = episode1;
                        s1 = s1.Remove(m1.Index, m1.Length).Insert(m1.Index, " ");
                        break;
                    }
                }
            }

            // 副題。区切りより前にシリーズ名が無いものは、副題ではなくシリーズ名の一部とみなす
            string series1 = s1;
            string subtitle1 = string.Empty;
            int delimiterIndex1 = -1;
            foreach (char c1 in SubtitleDelimiters)
            {
                int i1 = s1.IndexOf(c1);
                if (0 < i1 && s1.Substring(0, i1).Trim().Length != 0 && (delimiterIndex1 < 0 || i1 < delimiterIndex1))
                {
                    delimiterIndex1 = i1;
                }
            }
            if (0 <= delimiterIndex1)
            {
                series1 = s1.Substring(0, delimiterIndex1);
                subtitle1 = s1.Substring(delimiterIndex1 + 1);
            }

            key1.Series = compact(series1);
            key1.Subtitle = compact(subtitle1);
            key1.Full = key1.Series + key1.Subtitle;
            foreach (string token1 in rgxSpaces.Split(series1))
            {
                string token2 = compact(token1);
                if (2 <= token2.Length)
                {
                    key1.SeriesTokens.Add(token2);
                }
            }
            return key1;
        }

        /// <summary>
        /// 検索したい番組(query0)が、録画済みの番組(recorded0)と同じ番組か。
        /// 録画済みの側に、検索側の情報が全て含まれているかで判定する
        /// （検索側が「相棒」だけなら、録画済みの「相棒 第3話」も同じ番組とみなす）。
        /// </summary>
        public static bool IsSame(TitleKey query0, TitleKey recorded0)
        {
            if (!query0.IsComparable || !recorded0.IsComparable) { return false; }

            // 片方は副題が「」で囲まれ、もう片方は区切り無しで続けて書かれている場合
            // （例: 「BS世界のドキュメンタリー「モダン・タイムス」」と「BS世界のドキュメンタリー選 モダン・タイムス」）
            if (isSubtitleWrittenWithoutDelimiter(query0, recorded0) || isSubtitleWrittenWithoutDelimiter(recorded0, query0))
            {
                // 副題まで一致しているので、話数が両方にあって違う時だけ別の回とする
                return query0.Episode == null || recorded0.Episode == null || query0.Episode == recorded0.Episode;
            }

            // シリーズ名
            if (query0.Series != recorded0.Series && !isSeriesCompatible(query0, recorded0)) { return false; }

            bool hasSubtitles1 = (0 < query0.Subtitle.Length && 0 < recorded0.Subtitle.Length);
            if (query0.Episode != null)
            {
                if (recorded0.Episode != null)
                {
                    if (query0.Episode != recorded0.Episode) { return false; }
                    // 話数が同じでも、副題が違えば別のシーズンの同じ話数とみなす
                    return !hasSubtitles1 || isSameSubtitle(query0.Subtitle, recorded0.Subtitle);
                }
                // 録画済みの側に話数が無い時は、副題が一致する場合だけ同じ番組とする
                return hasSubtitles1 && isSameSubtitle(query0.Subtitle, recorded0.Subtitle);
            }

            if (0 < query0.Subtitle.Length)
            {
                return hasSubtitles1 && isSameSubtitle(query0.Subtitle, recorded0.Subtitle);
            }
            return true;
        }

        /// <summary>
        /// 録画ログの一覧(新しい順)から、同じ番組のうち最も新しいものを探す。見つからなければnull
        /// </summary>
        public static TitleIndexEntry FindSame(TitleKey query0, EpgContentInfo queryGenre0, List<TitleIndexEntry> index0)
        {
            if (!query0.IsComparable) { return null; }
            foreach (TitleIndexEntry entry1 in index0)
            {
                if (queryGenre0 != null && !DB_RecLog.isGenreMatch(queryGenre0, entry1.Genre)) { continue; }
                if (IsSame(query0, entry1.Key)) { return entry1; }
            }
            return null;
        }

        /// <summary>
        /// シリーズ名が完全には一致しない場合に、同じシリーズとみなせるか
        /// </summary>
        static bool isSeriesCompatible(TitleKey query0, TitleKey recorded0)
        {
            // 検索側のシリーズ名の語が、全て録画済み側のシリーズ名に含まれている
            if (0 < query0.SeriesTokens.Count)
            {
                bool isAllContained1 = true;
                foreach (string token1 in query0.SeriesTokens)
                {
                    if (recorded0.Series.IndexOf(token1, StringComparison.Ordinal) < 0)
                    {
                        isAllContained1 = false;
                        break;
                    }
                }
                if (isAllContained1) { return true; }
            }

            // 副題がはっきり一致していれば、シリーズ名の後ろに「選」などが付いただけの違いは許す
            // （例: 「BS世界のドキュメンタリー」と「BS世界のドキュメンタリー選」）
            if (MinSubtitleLength <= query0.Subtitle.Length && MinSubtitleLength <= recorded0.Subtitle.Length
                && isSameSubtitle(query0.Subtitle, recorded0.Subtitle))
            {
                string shorter1 = (query0.Series.Length <= recorded0.Series.Length) ? query0.Series : recorded0.Series;
                string longer1 = (query0.Series.Length <= recorded0.Series.Length) ? recorded0.Series : query0.Series;
                if (MinSeriesLength <= shorter1.Length && 0 <= longer1.IndexOf(shorter1, StringComparison.Ordinal)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// withoutDelimiter0は副題の区切りが無いタイトル、withDelimiter0は副題を区切って書いたタイトル。
        /// 前者が後者のシリーズ名で始まり、その後ろに後者の副題がそのまま含まれていれば、同じ番組とみなす。
        /// シリーズ名の後ろに「選」「スペシャル」などが付いていても構わない。
        /// </summary>
        static bool isSubtitleWrittenWithoutDelimiter(TitleKey withoutDelimiter0, TitleKey withDelimiter0)
        {
            // 短い副題は、たまたま含まれることがあるので対象にしない
            if (withoutDelimiter0.Subtitle.Length != 0 || withDelimiter0.Subtitle.Length < MinSubtitleLength) { return false; }
            if (!withoutDelimiter0.Full.StartsWith(withDelimiter0.Series, StringComparison.Ordinal)) { return false; }
            return 0 <= withoutDelimiter0.Full.IndexOf(withDelimiter0.Subtitle, withDelimiter0.Series.Length, StringComparison.Ordinal);
        }

        static bool isSameSubtitle(string a0, string b0)
        {
            if (a0 == b0) { return true; }
            string shorter1 = (a0.Length <= b0.Length) ? a0 : b0;
            string longer1 = (a0.Length <= b0.Length) ? b0 : a0;
            // 「〜前編」のように、片方が長いだけの場合
            if (3 <= shorter1.Length && 0 <= longer1.IndexOf(shorter1, StringComparison.Ordinal)) { return true; }
            return 6 <= shorter1.Length && 0.85 <= diceCoefficient(a0, b0);
        }

        /// <summary>
        /// 2文字ずつに区切った時の類似度(0〜1)
        /// </summary>
        static double diceCoefficient(string a0, string b0)
        {
            if (a0.Length < 2 || b0.Length < 2) { return a0 == b0 ? 1.0 : 0.0; }
            Dictionary<string, int> bigrams1 = new Dictionary<string, int>();
            for (int i1 = 0; i1 < a0.Length - 1; i1++)
            {
                string g1 = a0.Substring(i1, 2);
                int n1;
                bigrams1.TryGetValue(g1, out n1);
                bigrams1[g1] = n1 + 1;
            }
            int common1 = 0;
            for (int i1 = 0; i1 < b0.Length - 1; i1++)
            {
                string g1 = b0.Substring(i1, 2);
                int n1;
                if (bigrams1.TryGetValue(g1, out n1) && 0 < n1)
                {
                    bigrams1[g1] = n1 - 1;
                    common1++;
                }
            }
            return 2.0 * common1 / ((a0.Length - 1) + (b0.Length - 1));
        }

        /// <summary>
        /// 空白・記号を除き、英字は小文字、カタカナはひらがなにそろえる
        /// </summary>
        static string compact(string s0)
        {
            StringBuilder sb1 = new StringBuilder(s0.Length);
            foreach (char c1 in s0)
            {
                if (char.IsWhiteSpace(c1) || char.IsPunctuation(c1) || char.IsSymbol(c1) || char.IsControl(c1)) { continue; }
                char c2 = (c1 >= '\u30A1' && c1 <= '\u30F6') ? (char)(c1 - 0x60) : c1;
                sb1.Append(char.ToLowerInvariant(c2));
            }
            return sb1.ToString();
        }

        /// <summary>
        /// "12" や "三十五" を数値にする。数値にできなければnull
        /// </summary>
        static int? parseNumber(string s0)
        {
            int n1;
            if (int.TryParse(s0, NumberStyles.None, CultureInfo.InvariantCulture, out n1)) { return n1; }

            const string digits1 = "〇一二三四五六七八九";
            if (s0.IndexOf('十') < 0 && s0.IndexOf('百') < 0)
            {
                // 「二〇」のように桁をそのまま並べた書き方
                StringBuilder sb1 = new StringBuilder();
                foreach (char c1 in s0)
                {
                    int d1 = digits1.IndexOf(c1);
                    if (d1 < 0) { return null; }
                    sb1.Append(d1);
                }
                return int.TryParse(sb1.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out n1) ? (int?)n1 : null;
            }

            int total1 = 0;
            int current1 = 0;
            foreach (char c1 in s0)
            {
                int d1 = digits1.IndexOf(c1);
                if (0 <= d1)
                {
                    current1 = d1;
                }
                else if (c1 == '十' || c1 == '百')
                {
                    total1 += (current1 == 0 ? 1 : current1) * (c1 == '十' ? 10 : 100);
                    current1 = 0;
                }
                else
                {
                    return null;
                }
            }
            return total1 + current1;
        }
    }
}
