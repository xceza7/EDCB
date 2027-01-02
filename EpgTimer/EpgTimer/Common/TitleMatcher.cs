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
        /// <summary>シリーズ名を空白で区切った語（1文字以上のもの。Seriesと同じ正規化）</summary>
        public List<string> SeriesTokens = new List<string>();
        /// <summary>話数。「最終話」「最終回」はTitleMatcher.FinalEpisode。タイトルに無ければnull</summary>
        public int? Episode;
        /// <summary>前編・後編などの区別（前・上=1、中=2、後・下=3）。タイトルに無ければnull</summary>
        public int? Part;
        /// <summary>「(1993)」のように書かれた製作年。タイトルに無ければnull</summary>
        public int? Year;
        /// <summary>シリーズ名に、空白で区切られた単独の「選」が書かれていた（Seriesからは除いてある）</summary>
        public bool HasDecoration;
        /// <summary>番組名のあとに書かれた、その回の見出し「【…】」があった（Subtitleに含めてある）</summary>
        public bool HasHeadline;
        /// <summary>話数が「第○回」と書かれていた（「第105回○○大会」のように、1つの大会の全ての放送に付くことがある）</summary>
        public bool IsEpisodeTimes;
        /// <summary>副題が「～」で区切られていた（「番組名～○○を巡る旅～」のように、毎回同じ飾り文句のことがある）</summary>
        public bool IsSubtitleWave;
        /// <summary>再放送の印（[再]など）が付いていた</summary>
        public bool IsRerun;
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
    /// 番組タイトルの表記ゆれを吸収して、同じ番組かどうかを判定する。
    /// AIを使わない決定的な処理で、同じ入力には必ず同じ結果を返す。
    /// </summary>
    public static partial class TitleMatcher
    {
        // 🈑 のような囲み文字(U+1F200〜1F2FF)。NFKCで「字」などの普通の文字に変わってしまうので、先に除く
        static readonly Regex rgxEnclosedMark = new Regex("\uD83C[\uDE00-\uDEFF]", RegexOptions.Compiled);
        // 再放送の印。囲み文字の「再」(U+1F21E)と、[再] 【再】 (再) (再放送)（NFKC正規化後の形）
        const string EnclosedRerunMark = "\uD83C\uDE1E";
        static readonly Regex rgxRerunMark = new Regex(@"[\[【\(]再(?:放送)?[\]】\)]", RegexOptions.Compiled);
        // [新] [再] 【字】 など、放送の付加情報を表す括弧書き（NFKC正規化後の形）
        static readonly Regex rgxMarkerBracket = new Regex(@"\[[^\]]*\]|【[^】]*】", RegexOptions.Compiled);
        // 【…】。4文字以上のものは、付加情報ではなく、その回の見出し（「番組名【今週のテーマ】」）のことが多い
        static readonly Regex rgxBracketText = new Regex(@"【([^】]*)】", RegexOptions.Compiled);
        // 4文字以上でも、見出しではない定型の表示（NFKC正規化後の形）。
        // 年齢制限（PG12・R-15）、一挙放送、枠の名前（○○劇場・○○傑作選）、原作の表示（○○原作）。
        // 回ごとに変わらず、別の番組にも付くので、回の区別には使えない
        static readonly Regex rgxNotHeadline = new Regex(
            @"^(?:PG-?[0-9]+|R-?[0-9]+\+?|一挙放送|.{1,16}(?:劇場|傑作選|原作)(?:・再)?)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        // 見出しとみなす【…】の中身の最小の長さ（[新]【字】【新番組】などの付加情報を見出しにしない）
        const int MinHeadlineLength = 4;
        // (字幕版) (吹替版) のような、同じ作品の版の違いを表す括弧書き
        static readonly Regex rgxVersionParen = new Regex(@"\((?:日本語)?(?:字幕|吹き?替え?)版?\)", RegexOptions.Compiled);
        // 「◆特集：クリスマス映画◆」のように、番組名のあとに付く特集の名前。副題ではないので除く
        static readonly Regex rgxFeature = new Regex(@"◆[^◆]*(?:特集|大集合)[^◆]*◆", RegexOptions.Compiled);
        // 「(1990)」のような製作年。同じ題名の別の作品（リメイクなど）を見分ける
        static readonly Regex rgxYear = new Regex(@"\(\s*((?:19|20)[0-9]{2})年?版?\s*\)", RegexOptions.Compiled);
        // (新) (再) など、1語だけの付加情報。(3)のような数字は話数なので除かない
        static readonly Regex rgxMarkerParen = new Regex(@"\((?:新|終|再|字|デ|解|二|多|初|生|無|手|双|映|吹)\)", RegexOptions.Compiled);

        /// <summary>
        /// 「最終話」「最終回」の話数。何話目かは分からないが、「第N話」とは別の回、「最終」同士は同じ回として扱う
        /// </summary>
        public const int FinalEpisode = int.MaxValue;

        // 前編・後編の書き方（NFKC正規化後の形）。
        // 「前編」「後編」「上編」など、[前] [後] (上) (下)、「題名・上」のような末尾の「・上」。
        // 「前後編」は2つに分かれていないので対象にしない。[前]などは付加情報として除かれる前に探す
        static readonly Regex rgxPart = new Regex(
            @"(?<![前中後上下])([前中後上下])\s*[編篇](?![集成])|[\[\(]\s*([前中後上下])\s*[\]\)]|・\s*([上中下])(?:\s|\[[^\]]*\]|【[^】]*】)*$",
            RegexOptions.Compiled);

        // 話数の書き方。上から順に探して、最初に見つかったものを話数とする
        static readonly Regex[] rgxEpisodes = new Regex[]
        {
            new Regex(@"第\s*([0-9]+|[〇一二三四五六七八九十百]+)\s*[話回夜章幕節]", RegexOptions.Compiled),
            new Regex(@"(最終)\s*[話回夜章幕節]", RegexOptions.Compiled),
            new Regex(@"[#♯]\s*([0-9]+)", RegexOptions.Compiled),
            new Regex(@"(?<![A-Za-z])(?:episode|ep)\.?\s*([0-9]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase),
            new Regex(@"その\s*([0-9]+)", RegexOptions.Compiled),
            new Regex(@"\(\s*([0-9]{1,3})\s*\)\s*$", RegexOptions.Compiled),
        };

        // 副題の前に置かれる区切り
        const string SubtitleDelimiters = "「『〜~▽▼◆◇";

        // 番組名と空白で区切って付く飾りの語（「番組名 選 題名」の「選」）。作品名ではないので、シリーズ名に含めない
        const string DecorationToken = "選";

        // 副題だけを根拠に同じ番組とみなす時の、副題の最小の長さ（短いとたまたま一致する）
        const int MinSubtitleLength = 4;
        // 副題を根拠にシリーズ名の違いを許す時の、シリーズ名の最小の長さ
        const int MinSeriesLength = 4;
        // 再放送らしいかを比べる時の、最初の語を除いた残りの最小の長さ
        const int MinRerunRestLength = 6;
        // 番組の説明が同じことを根拠にする時の、説明の最小の長さ（短いものは、別の放送でも同じ文になりやすい）
        const int MinDescriptionLength = 40;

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
            key1.IsRerun = (title0 ?? string.Empty).Contains(EnclosedRerunMark) || rgxRerunMark.IsMatch(s1);

            // 前編・後編。[前] [後] は次の行で付加情報として除かれてしまうので、先に探す
            Match partMatch1 = rgxPart.Match(s1);
            if (partMatch1.Success)
            {
                for (int g1 = 1; g1 < partMatch1.Groups.Count; g1++)
                {
                    if (partMatch1.Groups[g1].Success)
                    {
                        key1.Part = partNumber(partMatch1.Groups[g1].Value[0]);
                        break;
                    }
                }
                // 前編・後編の語は、タイトルから消さない。消すと副題が短くなりすぎて、
                // 別の回の副題に含まれてしまう（「題名 前編」が「題名 ○○」と一致する）
            }

            // 番組名のあとの、4文字以上の【見出し】は副題として残す（付加情報として消すと、番組名だけが残り、
            // 過去の別の回と同じ番組とみなされてしまう）。「▽」で始まる副題の形にそろえる。
            // 番組名より前の【…】（「【ドラマ特別企画】番組名」）と、定型の表示は、これまでどおり付加情報として除く
            string beforeHeadline1 = s1;
            s1 = rgxBracketText.Replace(s1, m1 =>
            {
                string text1 = m1.Groups[1].Value.Trim();
                if (compact(text1).Length < MinHeadlineLength || rgxNotHeadline.IsMatch(text1)) { return m1.Value; }
                if (compact(rgxMarkerBracket.Replace(beforeHeadline1.Substring(0, m1.Index), " ")).Length == 0) { return m1.Value; }
                key1.HasHeadline = true;
                return "▽" + text1;
            });

            s1 = rgxMarkerBracket.Replace(s1, " ");
            s1 = rgxMarkerParen.Replace(s1, " ");
            s1 = rgxVersionParen.Replace(s1, " ");
            s1 = rgxFeature.Replace(s1, " ");

            Match yearMatch1 = rgxYear.Match(s1);
            if (yearMatch1.Success)
            {
                key1.Year = int.Parse(yearMatch1.Groups[1].Value, CultureInfo.InvariantCulture);
                s1 = rgxYear.Replace(s1, " ");
            }

            // 話数。最初に見つかったものを話数とし、同じ話数を別の書き方でも書いている場合
            // （「＃４ 「第四話」」など）は、どちらもシリーズ名に残さない
            foreach (Regex rgx1 in rgxEpisodes)
            {
                Match m1 = rgx1.Match(s1);
                if (!m1.Success) { continue; }
                int? episode1 = parseNumber(m1.Groups[1].Value);
                if (episode1 == null) { continue; }
                if (key1.Episode == null)
                {
                    key1.Episode = episode1;
                    key1.IsEpisodeTimes = m1.Value.EndsWith("回", StringComparison.Ordinal);
                }
                else if (key1.Episode == episode1)
                {
                    key1.IsEpisodeTimes = false;    // 「#3」などでも書いてあるので、番組の話数
                }
                if (key1.Episode == episode1)
                {
                    s1 = s1.Remove(m1.Index, m1.Length).Insert(m1.Index, " ");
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
                key1.IsSubtitleWave = (s1[delimiterIndex1] == '〜' || s1[delimiterIndex1] == '~');
            }

            // シリーズ名を空白で区切った語。単独の「選」（「番組名 選 題名」）は作品名ではなく飾りなので、
            // 付いていない書き方と同じシリーズ名になるよう、除く
            StringBuilder series2 = new StringBuilder();
            foreach (string token1 in rgxSpaces.Split(series1))
            {
                string token2 = compact(token1);
                if (token2 == DecorationToken)
                {
                    key1.HasDecoration = true;
                }
                else if (1 <= token2.Length)
                {
                    key1.SeriesTokens.Add(token2);
                    series2.Append(token2);
                }
            }
            key1.Series = series2.ToString();
            key1.Subtitle = compact(subtitle1);
            key1.Full = key1.Series + key1.Subtitle;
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

            // 前編と後編のように、どちらにも書かれていて違えば別の回（片方にしか無ければ判断しない）
            if (query0.Part != null && recorded0.Part != null && query0.Part != recorded0.Part) { return false; }

            // 製作年が両方に書かれていて違えば、同じ題名の別の作品（片方にしか無ければ判断しない）
            if (query0.Year != null && recorded0.Year != null && query0.Year != recorded0.Year) { return false; }

            // 連続ものは、年がシーズンの区別（「ドクター○（2021） #1」）。検索側の年が録画済みの側に無い時は、
            // 別のシーズンの同じ話数かもしれないので、同じ回としない
            if (query0.Year != null && recorded0.Year == null && query0.Episode != null) { return false; }

            // 片方は副題が「」で囲まれ、もう片方は区切り無しで続けて書かれている場合
            // （例: 「番組名「題名」」と「番組名選 題名」）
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
        /// 番組(rerun0)が、それより前の放送で予約してある番組(reserved0)の再放送か。
        /// まだ録画できていないので、IsSameより厳しく、どちらから見ても同じ番組の時だけtrue
        /// （再放送の側に話数や副題が無く、どの回か分からないものを除く）。
        /// 再放送の印（[再]）を付けない放送局もあるので、印が無くても、回まで同じと分かるものは再放送とみなす
        /// </summary>
        public static bool IsRerunOf(TitleKey rerun0, TitleKey reserved0)
        {
            return IsSame(rerun0, reserved0) && IsSame(reserved0, rerun0)
                && (rerun0.IsRerun || isSameEpisodeWithoutMark(rerun0, reserved0));
        }

        /// <summary>
        /// 再放送の印が無くても、同じ回の放送と分かるか（どちらから見てもIsSameのものどうしで使う）。
        /// シリーズ名が完全に同じで、副題か話数も同じ時だけtrue（特集の名前だけが同じ、別の映画を除く）。
        /// 別の内容の放送にも同じものが付く、「～」で区切った副題と、「第○回」の話数は、根拠にしない
        /// </summary>
        static bool isSameEpisodeWithoutMark(TitleKey a0, TitleKey b0)
        {
            if (a0.Series != b0.Series) { return false; }
            if (0 < a0.Subtitle.Length && a0.Subtitle == b0.Subtitle && !a0.IsSubtitleWave && !b0.IsSubtitleWave) { return true; }
            return a0.Episode != null && a0.Episode == b0.Episode && !a0.IsEpisodeTimes && !b0.IsEpisodeTimes;
        }

        /// <summary>
        /// 「録画済みの可能性あり」とみなす、GetRerunSimilarityの最小の値。
        /// 番組名の後半だけを書き換えた再放送（「○○ 最重要会議に密着」と「○○の舞台裏」）が入り、
        /// 同じシリーズの別の回がほとんど入らない値にしてある
        /// </summary>
        public const double MinRerunSimilarity = 0.65;

        /// <summary>
        /// 再放送の印が付いた番組(query0)が、録画済みの番組(recorded0)の再放送で、番組名が書き換えられたものらしいか。
        /// IsSameと違い、似ているだけなので、録画済みとは断定できない。
        /// 最初の語（「ＮＨＫスペシャル」など）が同じものどうしの、残りの部分の類似度(0〜1)を返す。
        /// 再放送の印が無い時や、話数・番号などから別の回と分かる時は0
        /// </summary>
        public static double GetRerunSimilarity(TitleKey query0, TitleKey recorded0)
        {
            if (!query0.IsRerun || !query0.IsComparable || !recorded0.IsComparable) { return 0; }
            if (query0.SeriesTokens[0] != recorded0.SeriesTokens[0]) { return 0; }
            return getRestSimilarity(query0, recorded0);
        }

        /// <summary>
        /// 番組名が書き換えられた再放送(query0)が、録画済みの番組(recorded0)と同じ番組か。
        /// 番組名が似ていて(GetRerunSimilarityと同じ基準)、番組の説明も同じなら、同じ番組とみなす。
        /// 説明だけでは判断しない（毎回同じ説明の番組や、全ての回で説明が同じシリーズがあるため）。
        /// 再放送の印が無くても、「番組名選」「番組名 選 題名」のように「選」が付いたものは、再放送として扱う
        /// </summary>
        public static bool IsSameRerun(TitleKey query0, string queryDescription0, TitleKey recorded0, string recordedDescription0)
        {
            if (!IsRerunOrSelection(query0) || !query0.IsComparable || !recorded0.IsComparable) { return false; }
            if (trimDecoration(query0.SeriesTokens[0]) != trimDecoration(recorded0.SeriesTokens[0])) { return false; }
            if (getRestSimilarity(query0, recorded0) < MinRerunSimilarity) { return false; }
            return IsSameDescription(queryDescription0, recordedDescription0);
        }

        /// <summary>
        /// 番組の説明が同じか（短すぎる説明では、同じとみなさない）
        /// </summary>
        public static bool IsSameDescription(string a0, string b0)
        {
            string a1 = normalizeDescription(a0);
            return MinDescriptionLength <= a1.Length && a1 == normalizeDescription(b0);
        }

        /// <summary>
        /// 検索したい番組(query0)が、録画済みの番組(recorded0)と、回まで同じと分かるか。
        /// IsSameのうち、番組名だけの一致（連続番組の、どの回か分からないもの）を除く。
        /// 別の内容の放送にも同じものが付く、「～」で区切った副題と、「第○回」の話数は、根拠にしない
        /// </summary>
        public static bool IsSameEpisode(TitleKey query0, string queryDescription0, TitleKey recorded0, string recordedDescription0)
        {
            if (!IsSame(query0, recorded0)) { return false; }
            if (query0.Part != null && query0.Part == recorded0.Part) { return true; }
            if (query0.Episode != null && query0.Episode == recorded0.Episode && !query0.IsEpisodeTimes && !recorded0.IsEpisodeTimes) { return true; }
            // 【…】は特集の名前のことがあるので、シリーズ名も同じ時だけ根拠にする
            if (0 < query0.Subtitle.Length && !query0.IsSubtitleWave && !recorded0.IsSubtitleWave
                && (!query0.HasHeadline || query0.Series == recorded0.Series)) { return true; }
            if (!recorded0.IsSubtitleWave && !recorded0.HasHeadline && isSubtitleWrittenWithoutDelimiter(query0, recorded0)) { return true; }
            return IsSameDescription(queryDescription0, recordedDescription0);
        }

        /// <summary>
        /// どちらかが再放送（「選」が付いたものを含む）の時の、番組名の類似度(0〜1)。基準はGetRerunSimilarityと同じで、
        /// どちらの側から比べても同じ値になる。録画ログの検索で、似ている録画を候補として見せるために使う
        /// </summary>
        public static double GetMutualRerunSimilarity(TitleKey a0, TitleKey b0)
        {
            if (!a0.IsComparable || !b0.IsComparable) { return 0; }
            if (!IsRerunOrSelection(a0) && !IsRerunOrSelection(b0)) { return 0; }
            if (trimDecoration(a0.SeriesTokens[0]) != trimDecoration(b0.SeriesTokens[0])) { return 0; }
            return getRestSimilarity(a0, b0);
        }

        /// <summary>
        /// 再放送の印か、番組名に続く「選」（「番組名選」「番組名 選 題名」）が付いているか
        /// </summary>
        public static bool IsRerunOrSelection(TitleKey key0)
        {
            return key0.IsRerun || key0.HasDecoration
                || (0 < key0.SeriesTokens.Count && trimDecoration(key0.SeriesTokens[0]) != key0.SeriesTokens[0]);
        }

        /// <summary>
        /// 最初の語の末尾に付いた「選」（「番組名選」）を除く
        /// </summary>
        static string trimDecoration(string token0)
        {
            return (MinSeriesLength < token0.Length && token0.EndsWith(DecorationToken, StringComparison.Ordinal))
                ? token0.Substring(0, token0.Length - DecorationToken.Length) : token0;
        }

        /// <summary>
        /// 番組の説明を、空白・記号・全角半角の違いを無視して比べられる形にする
        /// </summary>
        static string normalizeDescription(string description0)
        {
            string s1 = description0 ?? string.Empty;
            try
            {
                s1 = s1.Normalize(NormalizationForm.FormKC);
            }
            catch (ArgumentException)
            {
                // 不正なUnicodeの時は、そのまま続ける
            }
            return compact(s1);
        }

        /// <summary>
        /// 最初の語を除いた、残りの部分の類似度(0〜1)。話数・番号などから別の回と分かる時は0
        /// </summary>
        static double getRestSimilarity(TitleKey query0, TitleKey recorded0)
        {
            if (query0.Part != null && recorded0.Part != null && query0.Part != recorded0.Part) { return 0; }
            if (query0.Year != null && recorded0.Year != null && query0.Year != recorded0.Year) { return 0; }
            if (query0.Episode != null && recorded0.Episode != null && query0.Episode != recorded0.Episode) { return 0; }

            string queryRest1 = query0.Full.Substring(query0.SeriesTokens[0].Length);
            string recordedRest1 = recorded0.Full.Substring(recorded0.SeriesTokens[0].Length);
            // 短いものは、別の回でもたまたま似る（「雪の夜」と「月の夜」）
            if (Math.Min(queryRest1.Length, recordedRest1.Length) < MinRerunRestLength) { return 0; }
            if (isDifferentSubtitleNumbers(queryRest1, recordedRest1)) { return 0; }
            return diceCoefficient(queryRest1, recordedRest1);
        }

        /// <summary>
        /// シリーズ名が完全には一致しない場合に、同じシリーズとみなせるか
        /// </summary>
        static bool isSeriesCompatible(TitleKey query0, TitleKey recorded0)
        {
            // 検索側のシリーズ名の語が、全て録画済み側のシリーズ名に含まれている。
            // 「ドラマ枠 甲」のように作品名が1文字の時も、その1文字を含めて確かめる
            // （枠の名前の「ドラマ枠」だけで、別のドラマと一致させない）。
            // 1文字の語しか無い時は、たまたま含まれることがあるので、この方法では判断しない
            // 録画済み側が「番組名 選 題名」と、「選」を単独で書いている時は、飾りの「選」を無視して比べる
            // （検索側の「番組名選 題名」と同じシリーズ名として扱う）
            if (query0.SeriesTokens.Exists(x => 2 <= x.Length))
            {
                string recordedSeries1 = recorded0.Series;
                if (recorded0.HasDecoration) { recordedSeries1 = recordedSeries1.Replace(DecorationToken, string.Empty); }
                bool isAllContained1 = true;
                foreach (string token1 in query0.SeriesTokens)
                {
                    string token2 = recorded0.HasDecoration ? token1.Replace(DecorationToken, string.Empty) : token1;
                    // 「E.T.」(et) のような短い英数字の語は、別の語の一部（secret）に偶然含まれるので、語ごと一致を求める
                    if (recordedSeries1.IndexOf(token2, StringComparison.Ordinal) < 0
                        || (isShortLatin(token2) && !recorded0.SeriesTokens.Contains(token2)))
                    {
                        isAllContained1 = false;
                        break;
                    }
                }
                if (isAllContained1) { return true; }
            }

            // 副題がはっきり一致していれば、シリーズ名の後ろに「選」などが付いただけの違いは許す
            // （例: 「番組名」と「番組名選」）
            if (MinSubtitleLength <= query0.Subtitle.Length && MinSubtitleLength <= recorded0.Subtitle.Length
                && isSameSubtitle(query0.Subtitle, recorded0.Subtitle))
            {
                string shorter1 = (query0.Series.Length <= recorded0.Series.Length) ? query0.Series : recorded0.Series;
                string longer1 = (query0.Series.Length <= recorded0.Series.Length) ? recorded0.Series : query0.Series;
                if (MinSeriesLength <= shorter1.Length && 0 <= longer1.IndexOf(shorter1, StringComparison.Ordinal)) { return true; }
            }
            return false;
        }

        static bool isShortLatin(string token0)
        {
            if (MinSeriesLength <= token0.Length) { return false; }
            foreach (char c1 in token0)
            {
                if ('\u007F' < c1) { return false; }
            }
            return true;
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
            // 区切り無しの側が「番組名 選 題名」と「選」を単独で書いている時は、その分を除いて比べる
            string series1 = withDelimiter0.Series;
            if (withoutDelimiter0.HasDecoration) { series1 = series1.Replace(DecorationToken, string.Empty); }
            if (!withoutDelimiter0.Full.StartsWith(series1, StringComparison.Ordinal)) { return false; }
            return 0 <= withoutDelimiter0.Full.IndexOf(withDelimiter0.Subtitle, series1.Length, StringComparison.Ordinal);
        }

        // 副題の中の番号。数字の連なりと、「第一」のような漢数字
        // （1950年代と1960年代、第一部と第二部のように、番号だけが違う別の回を見分ける）
        static readonly Regex rgxSubtitleNumber = new Regex(@"[0-9]+|第[〇一二三四五六七八九十百]+", RegexOptions.Compiled);
        // 番号だけの文字列（包含の余りが番号だけなら、別の回の番号）
        static readonly Regex rgxSubtitleNumberOnly = new Regex(@"^(?:[0-9]+|第[〇一二三四五六七八九十百]+)$", RegexOptions.Compiled);
        // 型番・英数字の名前（英字を含む英数字の連なり。「gt3」「gt3rs」「m5」「part1」「parti」など）。
        // 英字を含む連なりは、この規則で比べる（part1とpart2、partiとpartiiも、ここで別の回になる）
        static readonly Regex rgxSubtitleIdentifier = new Regex(@"[0-9a-z]*[a-z][0-9a-z]*", RegexOptions.Compiled);
        // 包含の余りが、回の区別にならない語だけの場合（前編・後編・助詞・字幕・再）
        static readonly Regex rgxNegligibleRest = new Regex(
            @"^(?:前編|後編|前篇|後篇|前半|後半|字幕|字|再|の|を|が|は|に|と|で|も|や)+$", RegexOptions.Compiled);

        /// <summary>
        /// 副題が同じ回のものか（Seriesと同じ正規化をした副題どうしを比べる）。
        /// 次のどれかで同じとみなす。完全一致。片方がもう片方に含まれ、余りが前編・後編・助詞・字幕だけ。
        /// 全体がほぼ同じ（助詞の有無など、数文字の違い）。
        /// 型番（gt3とgt3rs）や番号（part1とpart2、1950年代と1960年代）が違うものは、別の回とする。
        /// 「コーナー名」と「コーナー名 具体的な題」のように、片方に内容が足されただけのものも別の回とする
        /// （過去の1件で、今後の全ての回が「録画済み」になってしまうため）。
        /// </summary>
        static bool isSameSubtitle(string a0, string b0)
        {
            if (a0 == b0) { return true; }
            // 型番や番号だけが違う別の回。全体が似ていても、包含していても別の回とする
            if (!isSameSubtitleIdentifiers(a0, b0) || isDifferentSubtitleNumbers(a0, b0)) { return false; }
            string shorter1 = (a0.Length <= b0.Length) ? a0 : b0;
            string longer1 = (a0.Length <= b0.Length) ? b0 : a0;
            // 「〜前編」のように、片方が長いだけの場合
            int index1 = (3 <= shorter1.Length) ? longer1.IndexOf(shorter1, StringComparison.Ordinal) : -1;
            if (0 <= index1)
            {
                string rest1 = longer1.Remove(index1, shorter1.Length);
                if (rgxSubtitleNumberOnly.IsMatch(rest1)) { return false; }
                if (rgxNegligibleRest.IsMatch(rest1)) { return true; }
            }
            return 6 <= shorter1.Length && 0.85 <= diceCoefficient(a0, b0);
        }

        /// <summary>
        /// 副題の中の型番（英字を含む英数字の連なり）が、順番も含めて同じか。どちらにも無ければ同じ
        /// </summary>
        static bool isSameSubtitleIdentifiers(string a0, string b0)
        {
            MatchCollection a1 = rgxSubtitleIdentifier.Matches(a0);
            MatchCollection b1 = rgxSubtitleIdentifier.Matches(b0);
            if (a1.Count != b1.Count) { return false; }
            for (int i1 = 0; i1 < a1.Count; i1++)
            {
                if (a1[i1].Value != b1[i1].Value) { return false; }
            }
            return true;
        }

        /// <summary>
        /// 副題の中の番号が、両方にあって違うか。片方にしか番号が無ければ、判断しない
        /// （「題名」と「題名 1」のように、番号が付いたり付かなかったりする書き方があるため）
        /// </summary>
        static bool isDifferentSubtitleNumbers(string a0, string b0)
        {
            List<string> a1 = subtitleNumbers(a0);
            List<string> b1 = subtitleNumbers(b0);
            if (a1.Count == 0 || b1.Count == 0) { return false; }
            if (a1.Count != b1.Count) { return true; }
            for (int i1 = 0; i1 < a1.Count; i1++)
            {
                if (a1[i1] != b1[i1]) { return true; }
            }
            return false;
        }

        static List<string> subtitleNumbers(string s0)
        {
            List<string> numbers1 = new List<string>();
            foreach (Match m1 in rgxSubtitleNumber.Matches(s0))
            {
                string v1 = m1.Value;
                if (v1[0] == '第')
                {
                    // 「第一」と「第1」を同じ番号として扱う
                    int? n1 = parseNumber(v1.Substring(1));
                    numbers1.Add(n1 == null ? v1 : n1.Value.ToString(CultureInfo.InvariantCulture));
                }
                else
                {
                    // 桁数が多くても比べられるよう、数にはせず、先頭の0を除いた文字列で比べる
                    string trimmed1 = v1.TrimStart('0');
                    numbers1.Add(trimmed1.Length == 0 ? "0" : trimmed1);
                }
            }
            return numbers1;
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
        internal static string compact(string s0)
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
        /// 前編・後編などの文字を、前・上=1、中=2、後・下=3にする
        /// </summary>
        static int partNumber(char c0)
        {
            switch (c0)
            {
                case '前':
                case '上':
                    return 1;
                case '中':
                    return 2;
                default:
                    return 3;
            }
        }

        /// <summary>
        /// "12" や "三十五" を数値にする。数値にできなければnull
        /// </summary>
        static int? parseNumber(string s0)
        {
            if (s0 == "最終") { return FinalEpisode; }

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
