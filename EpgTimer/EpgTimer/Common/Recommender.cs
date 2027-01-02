using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace EpgTimer.Common
{
    /// <summary>おすすめの種類。1つの番組は、どれか1つだけに入る</summary>
    public enum RecommendKinds
    {
        /// <summary>録画したことが無いシリーズで、録画した番組や評価の高い番組に近いもの</summary>
        新しい発見,
        /// <summary>この2年に録画しているシリーズの、まだ予約も録画もしていない回</summary>
        いつものシリーズ,
        /// <summary>昔よく録画していて、この2年は録画していないシリーズ</summary>
        懐かしい,
    }

    /// <summary>
    /// 好みの手がかりにする番組。録画ログの番組と、評価だけを付けた番組
    /// </summary>
    public sealed class RecommendHistory
    {
        /// <summary>番組名（加工していないもの）</summary>
        public string Title;
        /// <summary>番組の説明（加工していないもの）。無ければ空文字</summary>
        public string Description = string.Empty;
        /// <summary>Titleを分解したもの。nullなら、Recommenderが分解する</summary>
        public TitleKey Key;
        public DateTime StartTime;
        /// <summary>放送局を見分ける値。分からなければ0</summary>
        public ulong ServiceKey;
        /// <summary>ジャンルの大分類(0〜15)</summary>
        public int[] Genres = new int[0];
        /// <summary>予約か録画をした番組か（評価だけの番組はfalse）</summary>
        public bool IsChosen;
        /// <summary>録画できているか（録画完了・視聴済み）</summary>
        public bool IsRecorded;
        /// <summary>評価(1〜5)。見た後の評価があれば、そちらを使う。nullは未評価で、録画した番組なら「興味あり」とみなす</summary>
        public int? Rating;
    }

    /// <summary>
    /// おすすめの候補。これから放送される番組
    /// </summary>
    public sealed class RecommendCandidate
    {
        public string Title;
        public string Description = string.Empty;
        public DateTime StartTime;
        public uint DurationSec;
        public ulong ServiceKey;
        public int[] Genres = new int[0];
        /// <summary>有料放送か。同じ番組が無料でも放送される時に、無料の方を選ぶためだけに使う</summary>
        public bool IsPay;
        /// <summary>予約済みか。予約済みの番組は薦めないが、言葉の珍しさを数えるために渡す</summary>
        public bool IsReserved;
        /// <summary>薦めない番組か（検索条件に合わないもの、定時のニュースなど）。言葉の珍しさを数えるために渡す</summary>
        public bool IsExcluded;
        /// <summary>見る前の評価。1と2は薦めない</summary>
        public int? Rating;
        /// <summary>呼び出した側が、結果から元の番組を見つけるためのもの</summary>
        public object Tag;
    }

    /// <summary>
    /// おすすめの1件
    /// </summary>
    public sealed class RecommendResult
    {
        public RecommendCandidate Candidate;
        public RecommendKinds Kind;
        /// <summary>種類ごとの順位(1〜)</summary>
        public int Rank;
        /// <summary>点数。種類が違うものどうしは比べられない</summary>
        public double Score;
        /// <summary>おすすめの理由（画面に出す文）</summary>
        public string Reason;
        /// <summary>点数の内訳と、手がかりにした番組（1行に1つ）。画面には出さず、コメントと一緒に保存して、選び方を直す時に原因を調べる</summary>
        public string Scoring;
    }

    /// <summary>
    /// 録画ログと評価から好みを調べて、これから放送される番組の中から、おすすめを選ぶ。
    /// AIを使わない決定的な処理で、同じ入力には必ず同じ結果を返す。EpgTimerの型には依存しない。
    ///
    /// 番組名と説明に出てくる言葉が、録画した番組と似ているほど、点数を高くする。珍しい言葉ほど重く数える。
    /// 好みは変わっていくので、新しい録画ほど重くみる。評価の低い番組に似ているものは、点数を下げる
    /// </summary>
    public static class Recommender
    {
        /// <summary>選び方の版。選び方や点数の付け方を変えたら、1つ増やす。おすすめへのコメントが、直す前と後のどちらの選び方に対するものかを見分けるために使う</summary>
        public const int Version = 1;

        /// <summary>これ以下の評価は、見たくない番組とみなす。検索ログで、見送る番組としてチェックするのと同じ</summary>
        public const int MaxLowRating = 2;

        /// <summary>種類ごとの最大の件数</summary>
        public static int getMaxCount(RecommendKinds kind0)
        {
            switch (kind0)
            {
                case RecommendKinds.新しい発見: return 15;
                case RecommendKinds.いつものシリーズ: return 10;
                default: return 5;
            }
        }

        /// <summary>シリーズの好みが半分になる年数</summary>
        const double HalfLife_Series = 1;
        /// <summary>内容の近さの重みが半分になる年数。シリーズより長くするのは、飽きたシリーズでも、題材への興味は続きやすいため</summary>
        const double HalfLife_Neighbor = 2;
        /// <summary>ジャンルの好みが半分になる年数</summary>
        const double HalfLife_Genre = 0.5;
        /// <summary>内容を比べる録画の年数。これより古いものは、シリーズの回数だけを使う</summary>
        const int NeighborYears = 6;
        /// <summary>この年数のうちに録画していれば、いつものシリーズとみなす</summary>
        const int RecentYears = 2;
        /// <summary>懐かしいシリーズとみなす、最小の録画の回数</summary>
        const int MinOldCount = 3;
        /// <summary>これより短い番組は薦めない</summary>
        const int MinDurationSec = 15 * 60;
        /// <summary>ニュースのうち、番組表の中でこの日数以上放送するものは、毎日のニュースとみなして薦めない</summary>
        const int DailyNewsDays = 4;
        const int Genre_News = 0;
        /// <summary>同じシリーズを理由に薦める、最大の件数。1つの題材で一覧が埋まらないようにする</summary>
        const int MaxSameReason = 3;
        /// <summary>他のこの数以上のシリーズにも出てくる言葉は、ありふれた番組名とみなす</summary>
        const int GenericNameCount = 5;
        /// <summary>番組名の先頭がこの文字数以上同じなら、同じシリーズとみなす</summary>
        const int MinPrefixLength = 6;
        /// <summary>この回数以上録画しているシリーズは、題材を選ばずに、続けて録画しているとみなす</summary>
        const int HabitCount = 20;
        /// <summary>続けて録画しているシリーズを、ふだんのジャンルと違う番組を薦める手がかりにする時の重み</summary>
        const double OtherGenreWeight = 0.25;
        const double MinTopicWeight = 0.2;
        /// <summary>題材への興味を調べる言葉の、珍しさの下限（約200シリーズに1つ）</summary>
        const double TopicMinIdf = 5.3;
        /// <summary>調べる言葉が少ないシリーズの重みが、極端な値にならないようにするための値</summary>
        const double TopicOffset = 20;

        const double MinIdf = 3, TitleWeight = 1.5, PartWeight = 0.5;
        /// <summary>説明が短い番組の近さが、大きくなりすぎないようにするための値</summary>
        const double NormOffset = 8;
        const int MaxNeighborItems = 60, MaxPositive = 5, MaxNegative = 3;
        /// <summary>内容がこれ以上近ければ、番組名が違っても、同じ内容の番組とみなす</summary>
        const double SameContentSimilarity = 0.75;
        const int SameContentMinWords = 8;

        // 🈑 のような囲み文字。NFKCで普通の文字に変わってしまうので、先に除く(TitleMatcherと同じ)
        static readonly Regex rgxEnclosedMark = new Regex("\uD83C[\uDE00-\uDEFF]", RegexOptions.Compiled);
        // [新] 【字】 ＜字幕スーパー＞ など、放送の付加情報
        static readonly Regex rgxMark = new Regex(@"[\[［][^\]］]{1,4}[\]］]|【[^】]{1,3}】|[<＜][^>＞]{1,15}[>＞]|[\(（](?:日本語)?(?:字幕|吹き?替え?)版?[\)）]", RegexOptions.Compiled);
        static readonly Regex rgxWord = new Regex(@"[一-龥々]{2,}|[ァ-ヶー]{2,}|[A-Za-z][A-Za-z0-9]+", RegexOptions.Compiled);
        static readonly Regex rgxLeadingYear = new Regex(@"^(?:19|20)[0-9]{2}年?", RegexOptions.Compiled);
        // 「番組名：題名」の、題名の部分（時刻の「:」を除く）
        static readonly Regex rgxColonTitle = new Regex(@"(?<=\S{4}.*)(?<![0-9０-９])[:：](?![0-9０-９]).*$", RegexOptions.Compiled);
        // 「BS番組名」と「番組名」、「番組名選」と「番組名」を、同じシリーズとみなすために除く
        static readonly Regex rgxSeriesAffix = new Regex(@"^bs(?=.{6})|(?<=.{4})(?:選|pr)$", RegexOptions.Compiled);
        // 回やシーズンの番号。内容を表す言葉ではない
        static readonly Regex rgxNumberWord = new Regex(@"^(?:SEASON|SERIES|PART|VOL|EPISODE|EP|ACT|STAGE|ROUND|DAY|S)[0-9]*$", RegexOptions.Compiled);
        static readonly Regex rgxSpaces = new Regex(@"\s+", RegexOptions.Compiled);
        // 同じ回の、長さや編集だけが違う版を表す言葉
        static readonly Regex rgxEdition = new Regex(
            @"[\(（<＜〈]?(?:再編集版|編集版|短縮版|拡大版|完全版|ロングバージョン|ディレクターズ・?カット(?:版)?)[\)）>＞〉]?", RegexOptions.Compiled);

        /// <summary>
        /// おすすめを選ぶ。時間がかかるので、画面のスレッドでは呼ばないこと
        /// </summary>
        /// <param name="candidates0">番組表の番組。予約済みのものや、時間の短いものも含めて、全て渡す（言葉の珍しさを、番組表で数えるため）</param>
        /// <returns>種類ごとに、薦める順</returns>
        public static List<RecommendResult> Recommend(IEnumerable<RecommendHistory> histories0, IEnumerable<RecommendCandidate> candidates0, DateTime now0)
        {
            List<Node> histories1 = histories0.AsParallel().AsOrdered().WithDegreeOfParallelism(Parallelism)
                .Select(x1 => new Node(x1, now0)).Where(x1 => x1.Key.IsComparable).ToList();
            List<Node> programs1 = candidates0.AsParallel().AsOrdered().WithDegreeOfParallelism(Parallelism)
                .Select(x1 => new Node(x1)).Where(x1 => x1.Key.IsComparable).ToList();
            if (histories1.Count == 0 || programs1.Count == 0) { return new List<RecommendResult>(); }
            //
            setSeries(histories1, programs1);
            setWeights(histories1);
            List<Node> neighbors1 = histories1.Where(x1 => x1.Tokens != null).ToList();
            double[] idfs1;
            string[] words1 = setFeatures(neighbors1, programs1, out idfs1);
            Dictionary<string, SeriesHistory> seriesMap1 = histories1.GroupBy(x1 => x1.Series).ToDictionary(x1 => x1.Key, x1 => new SeriesHistory(x1, now0));
            Dictionary<int, double> lifts1 = getGenreLifts(seriesMap1.Values, programs1);
            //
            HashSet<string> dailyNews1 = new HashSet<string>(programs1.Where(x1 => x1.Candidate.Genres.Contains(Genre_News))
                .GroupBy(x1 => x1.Key.SeriesTokens[0]).Where(x1 => DailyNewsDays <= x1.Select(x2 => x2.StartTime.Date).Distinct().Count()).Select(x1 => x1.Key));
            List<Node> targets1 = programs1.Where(x1 => !x1.Candidate.IsReserved && now0 < x1.StartTime && MinDurationSec <= x1.Candidate.DurationSec
                && !(x1.Candidate.Rating <= MaxLowRating) && !x1.Candidate.IsExcluded && !dailyNews1.Contains(x1.Key.SeriesTokens[0])).ToList();
            List<Posting>[] postings1 = getPostings(neighbors1, words1.Length);
            setTopicWeights(neighbors1, programs1, postings1, words1, idfs1);
            setNeighborScores(targets1, neighbors1, postings1);
            foreach (Node node1 in targets1) { setKindAndScore(node1, seriesMap1, lifts1); }
            //
            return pick(targets1, histories1, programs1, seriesMap1, words1, now0);
        }

        // 画面の操作や録画の邪魔をしないように、半分だけ使う
        static readonly int Parallelism = Math.Max(1, Environment.ProcessorCount / 2);

        #region 番組名と言葉

        struct Token
        {
            public string Word;
            /// <summary>何番目の言葉か。長い熟語から作った2文字ずつの部分は、元の熟語と同じ番号にする</summary>
            public int Run;
            public bool IsInTitle;
            /// <summary>熟語の一部ではない、元のままの言葉か</summary>
            public bool IsWhole;
        }

        struct Feature
        {
            public int Word;
            public float Value;
            public short Run;
            public bool IsInTitle, IsWhole;
        }

        sealed class Neighbor
        {
            public Node Node;
            /// <summary>近さ。評価の低い番組なら負</summary>
            public double Score;
        }

        sealed class Node
        {
            public readonly RecommendHistory History;
            public readonly RecommendCandidate Candidate;
            public readonly TitleKey Key;
            /// <summary>「編集版」などを除いて分解したもの。無ければKeyと同じ</summary>
            public readonly TitleKey PlainKey;
            public string Title { get { return History != null ? History.Title : Candidate.Title; } }
            public string Description { get { return History != null ? History.Description : Candidate.Description; } }
            public DateTime StartTime { get { return History != null ? History.StartTime : Candidate.StartTime; } }

            /// <summary>シリーズを見分ける名前</summary>
            public string Series;
            /// <summary>内容を比べない、古い録画ではnull</summary>
            public List<Token> Tokens;
            /// <summary>Wordの順</summary>
            public Feature[] Features;
            public double Length;
            public double Norm { get { return Length + NormOffset; } }

            // 好みの手がかりとして使う時
            public double Weight = 1;
            public double Decay_Series, Decay_Neighbor, Decay_Genre;
            /// <summary>題材への興味の手がかりとしての重み。続けて録画しているシリーズでは、1より小さい</summary>
            public double TopicWeight = 1;
            /// <summary>続けて録画しているシリーズの、ふだんのジャンル。それ以外ではnull</summary>
            public int? HabitGenre;

            // 候補として使う時
            public List<Neighbor> Neighbors;
            /// <summary>内容の近い、評価の低い番組。点数を下げる</summary>
            public List<Neighbor> Negatives;
            public double NeighborScore;
            /// <summary>内容の近さに掛ける、ジャンルの好みの補正</summary>
            public double GenreFactor;
            /// <summary>内容がほぼ同じ、録画済みの番組</summary>
            public Node SameContent;
            public RecommendKinds? Kind;
            public double Score;

            public Node(RecommendHistory history0, DateTime now0) : this(history0.Title, history0.Key)
            {
                History = history0;
                double years1 = Math.Max(0, (now0 - history0.StartTime).TotalDays) / 365;
                Decay_Series = Math.Pow(0.5, years1 / HalfLife_Series);
                Decay_Neighbor = Math.Pow(0.5, years1 / HalfLife_Neighbor);
                Decay_Genre = Math.Pow(0.5, years1 / HalfLife_Genre);
                if (years1 <= NeighborYears) { Tokens = tokenize(history0.Title, history0.Description); }
            }

            public Node(RecommendCandidate candidate0) : this(candidate0.Title, null)
            {
                Candidate = candidate0;
                Tokens = tokenize(candidate0.Title, candidate0.Description);
            }

            Node(string title0, TitleKey key0)
            {
                Key = key0 ?? TitleMatcher.Parse(title0);
                string plain1 = rgxEdition.Replace(title0 ?? string.Empty, " ");
                PlainKey = (plain1 == (title0 ?? string.Empty)) ? Key : TitleMatcher.Parse(plain1);
                if (!PlainKey.IsComparable) { PlainKey = Key; }
            }
        }

        static List<Token> tokenize(string title0, string description0)
        {
            List<Token> tokens1 = new List<Token>();
            Dictionary<string, int> indexes1 = new Dictionary<string, int>();
            int run1 = 0;
            addTokens(tokens1, indexes1, title0, true, ref run1);
            addTokens(tokens1, indexes1, description0, false, ref run1);
            return tokens1;
        }

        static void addTokens(List<Token> tokens0, Dictionary<string, int> indexes0, string text0, bool isTitle0, ref int run0)
        {
            string text1 = rgxEnclosedMark.Replace(text0 ?? string.Empty, " ");
            try
            {
                text1 = text1.Normalize(NormalizationForm.FormKC);
            }
            catch (ArgumentException)
            {
                // 不正なUnicodeの時は、そのまま続ける
            }
            foreach (Match match1 in rgxWord.Matches(rgxMark.Replace(text1, " ")))
            {
                string word1 = match1.Value.ToUpperInvariant();
                if (rgxNumberWord.IsMatch(word1)) { continue; }
                addToken(tokens0, indexes0, new Token() { Word = word1, Run = run0, IsInTitle = isTitle0, IsWhole = true });
                if (4 <= word1.Length && '一' <= word1[0])
                {
                    // 「深海生物」と「深海探査」のように、熟語の一部だけが同じものも比べられるようにする
                    for (int i1 = 0; i1 + 2 <= word1.Length; i1++)
                    {
                        addToken(tokens0, indexes0, new Token() { Word = word1.Substring(i1, 2), Run = run0, IsInTitle = isTitle0, IsWhole = false });
                    }
                }
                run0++;
            }
        }

        static void addToken(List<Token> tokens0, Dictionary<string, int> indexes0, Token token0)
        {
            int index1;
            if (!indexes0.TryGetValue(token0.Word, out index1))
            {
                indexes0.Add(token0.Word, tokens0.Count);
                tokens0.Add(token0);
                return;
            }
            Token token1 = tokens0[index1];
            token1.IsInTitle |= token0.IsInTitle;
            token1.IsWhole |= token0.IsWhole;
            tokens0[index1] = token1;
        }

        /// <summary>
        /// シリーズを見分ける名前を決める。番組名の最初の語を使い、短い時はシリーズ名の全体を使う。
        /// ありふれた言葉だけの番組名（「世界の旅」など）は、別の局の無関係な番組にも付くので、放送局も同じ時だけ同じシリーズとみなす
        /// </summary>
        static void setSeries(List<Node> histories0, List<Node> programs0)
        {
            foreach (Node node1 in histories0.Concat(programs0))
            {
                TitleKey key1 = node1.Key;
                if (rgxColonTitle.IsMatch(node1.Title))
                {
                    TitleKey key2 = TitleMatcher.Parse(rgxColonTitle.Replace(node1.Title, string.Empty));
                    if (key2.IsComparable) { key1 = key2; }
                }
                string name1 = key1.SeriesTokens.Select(x1 => rgxLeadingYear.Replace(x1, string.Empty)).FirstOrDefault(x1 => 0 < x1.Length) ?? string.Empty;
                node1.Series = rgxSeriesAffix.Replace((4 <= name1.Length) ? name1 : key1.Series, string.Empty);
            }
            // 「番組名」をよく録画していれば、「番組名○○特集」のように続けて書かれたものも、同じシリーズとみなす
            HashSet<string> known1 = new HashSet<string>(histories0.GroupBy(x1 => x1.Series)
                .Where(x1 => MinPrefixLength <= x1.Key.Length && MinOldCount <= x1.Count()).Select(x1 => x1.Key));
            foreach (Node node1 in histories0.Concat(programs0))
            {
                for (int i1 = MinPrefixLength; i1 < node1.Series.Length; i1++)
                {
                    if (!known1.Contains(node1.Series.Substring(0, i1))) { continue; }
                    node1.Series = node1.Series.Substring(0, i1);
                    break;
                }
            }
            //
            Dictionary<string, int> counts1 = new Dictionary<string, int>();
            foreach (var group1 in programs0.GroupBy(x1 => x1.Series))
            {
                foreach (string word1 in group1.SelectMany(x1 => x1.Tokens).Where(x1 => x1.IsWhole).Select(x1 => TitleMatcher.compact(x1.Word)).Distinct())
                {
                    if (word1 == group1.Key) { continue; }  // 数えるのは、他のシリーズに出てくる回数
                    //
                    int count1;
                    counts1.TryGetValue(word1, out count1);
                    counts1[word1] = count1 + 1;
                }
            }
            foreach (Node node1 in histories0.Concat(programs0))
            {
                int count1;
                if (counts1.TryGetValue(node1.Series, out count1) && GenericNameCount <= count1)
                {
                    node1.Series += "@" + (node1.History != null ? node1.History.ServiceKey : node1.Candidate.ServiceKey).ToString("X");
                }
            }
        }

        /// <summary>
        /// 言葉の珍しさを番組表で数えて、番組ごとの言葉の重みを決める
        /// </summary>
        /// <returns>言葉の一覧。Feature.Wordは、この中の位置</returns>
        static string[] setFeatures(List<Node> neighbors0, List<Node> programs0, out double[] idfs0)
        {
            Dictionary<string, int> ids1 = new Dictionary<string, int>();
            List<Node> nodes1 = neighbors0.Concat(programs0).ToList();
            foreach (Token token1 in nodes1.SelectMany(x1 => x1.Tokens))
            {
                if (!ids1.ContainsKey(token1.Word)) { ids1.Add(token1.Word, ids1.Count); }
            }
            // 同じシリーズは、何回放送しても1回と数える
            int[] counts1 = new int[ids1.Count];
            List<IGrouping<string, Node>> series1 = programs0.GroupBy(x1 => x1.Series).ToList();
            foreach (var group1 in series1)
            {
                foreach (string word1 in group1.SelectMany(x1 => x1.Tokens).Select(x1 => x1.Word).Distinct()) { counts1[ids1[word1]]++; }
            }
            double[] idfs1 = counts1.Select(x1 => Math.Log((series1.Count + 1.0) / (x1 + 1))).ToArray();
            foreach (Node node1 in nodes1)
            {
                List<Feature> features1 = new List<Feature>();
                foreach (Token token1 in node1.Tokens)
                {
                    int id1 = ids1[token1.Word];
                    if (idfs1[id1] <= MinIdf) { continue; }     // 「番組」「放送」のような、ありふれた言葉
                    //
                    features1.Add(new Feature()
                    {
                        Word = id1,
                        Value = (float)(idfs1[id1] * (token1.IsInTitle ? TitleWeight : 1) * (token1.IsWhole ? 1 : PartWeight)),
                        Run = (short)Math.Min(token1.Run, short.MaxValue),
                        IsInTitle = token1.IsInTitle,
                        IsWhole = token1.IsWhole,
                    });
                }
                features1.Sort((a1, b1) => a1.Word.CompareTo(b1.Word));
                node1.Features = features1.ToArray();
                node1.Length = Math.Sqrt(features1.Sum(x1 => (double)x1.Value * x1.Value));
                node1.Tokens = null;    // もう使わない。件数が多いので、メモリを空ける
            }
            idfs0 = idfs1;
            string[] words1 = new string[ids1.Count];
            foreach (var pair1 in ids1) { words1[pair1.Value] = pair1.Key; }
            return words1;
        }

        #endregion

        #region 好み

        static double getRatingWeight(int rating0)
        {
            switch (rating0)
            {
                case 5: return 1.6;
                case 4: return 1;
                case 3: return 0.2;
                case 2: return -0.6;
                default: return -1;
            }
        }

        /// <summary>
        /// 評価を、番組の重みに反映する。未評価の録画は、「興味あり」（見る前の評価の4と同じ）とみなす。
        /// 同じシリーズに評価した番組があれば、未評価の回にも、その評価を反映する
        /// </summary>
        static void setWeights(List<Node> histories0)
        {
            foreach (var group1 in histories0.GroupBy(x1 => x1.Series))
            {
                List<Node> rated1 = group1.Where(x1 => x1.History.Rating != null).ToList();
                if (rated1.Count == 0) { continue; }
                //
                foreach (Node node1 in rated1) { node1.Weight = getRatingWeight(node1.History.Rating.Value); }
                // 続けて録画しているシリーズほど、1回の評価では変わりにくくする
                double base1 = Math.Min(5, Math.Max(1, group1.Count() - rated1.Count));
                double weight1 = (base1 + rated1.Sum(x1 => x1.Weight)) / (base1 + rated1.Count);
                foreach (Node node1 in group1.Where(x1 => x1.History.Rating == null)) { node1.Weight = weight1; }
            }
        }

        sealed class SeriesHistory
        {
            /// <summary>予約か録画をした回。古い順</summary>
            public readonly List<Node> Chosen;
            public readonly List<int> Ratings;
            public readonly bool IsRecent;
            /// <summary>-1〜1。よく録画しているほど大きい</summary>
            public readonly double Affinity;
            public readonly double TotalWeight;
            public readonly double GenreWeight;
            public readonly int? Genre;

            public SeriesHistory(IEnumerable<Node> nodes0, DateTime now0)
            {
                List<Node> nodes1 = nodes0.OrderBy(x1 => x1.StartTime).ToList();
                Chosen = nodes1.Where(x1 => x1.History.IsChosen).ToList();
                Ratings = nodes1.Where(x1 => x1.History.Rating != null).Select(x1 => x1.History.Rating.Value).ToList();
                IsRecent = Chosen.Any(x1 => now0.AddYears(-RecentYears) <= x1.StartTime);
                double sum1 = nodes1.Sum(x1 => x1.Weight * x1.Decay_Series);
                Affinity = Math.Sign(sum1) * Math.Min(1, Math.Log(1 + Math.Abs(sum1)) / Math.Log(11));
                TotalWeight = nodes1.Sum(x1 => x1.Weight);
                // 毎日録画しているシリーズだけで、ジャンルの好みが決まらないように、上限を付ける
                GenreWeight = Math.Min(5, Math.Max(0, nodes1.Sum(x1 => x1.Weight * x1.Decay_Genre)));
                Node genre1 = nodes1.LastOrDefault(x1 => 0 < x1.History.Genres.Length);
                Genre = (genre1 == null) ? (int?)null : genre1.History.Genres[0];
            }
        }

        /// <summary>
        /// ジャンルごとに、録画した割合が、番組表での割合の何倍か。番組の多いジャンルが、有利にならないようにする
        /// </summary>
        static Dictionary<int, double> getGenreLifts(IEnumerable<SeriesHistory> series0, List<Node> programs0)
        {
            Dictionary<int, double> chosen1 = series0.Where(x1 => x1.Genre != null).GroupBy(x1 => x1.Genre.Value).ToDictionary(x1 => x1.Key, x1 => x1.Sum(x2 => x2.GenreWeight));
            Dictionary<int, double> epg1 = programs0.GroupBy(x1 => x1.Series).Select(x1 => x1.First().Candidate.Genres).Where(x1 => 0 < x1.Length)
                .GroupBy(x1 => x1[0]).ToDictionary(x1 => x1.Key, x1 => (double)x1.Count());
            double chosenSum1 = Math.Max(1, chosen1.Values.Sum()), epgSum1 = Math.Max(1, epg1.Values.Sum());
            return Enumerable.Range(0, 16).ToDictionary(x1 => x1, x1 =>
            {
                double c1, e1;
                chosen1.TryGetValue(x1, out c1);
                epg1.TryGetValue(x1, out e1);
                return (c1 / chosenSum1 + 0.01) / (e1 / epgSum1 + 0.01);
            });
        }

        #endregion

        #region 点数

        struct Posting
        {
            public int Index;
            public float Value;
        }

        /// <summary>
        /// 言葉ごとの、その言葉が出てくる録画の一覧
        /// </summary>
        static List<Posting>[] getPostings(List<Node> neighbors0, int wordCount0)
        {
            List<Posting>[] postings1 = new List<Posting>[wordCount0];
            for (int i1 = 0; i1 < neighbors0.Count; i1++)
            {
                foreach (Feature feature1 in neighbors0[i1].Features)
                {
                    if (postings1[feature1.Word] == null) { postings1[feature1.Word] = new List<Posting>(); }
                    postings1[feature1.Word].Add(new Posting() { Index = i1, Value = feature1.Value });
                }
            }
            return postings1;
        }

        /// <summary>
        /// 続けて録画しているシリーズの、題材の重みを決める。
        /// シリーズが好きで毎回録画している時は、その回の出演者や題材に興味があるとは限らない。
        /// そこで、番組名の珍しい言葉が、別のシリーズの録画にどれだけ出てくるかを、番組表に出てくる数と比べて、
        /// 少ないシリーズほど、重みを下げる。評価した回は、興味がはっきりしているので、下げない
        /// </summary>
        static void setTopicWeights(List<Node> neighbors0, List<Node> programs0, List<Posting>[] postings0, string[] words0, double[] idfs0)
        {
            Dictionary<int, HashSet<string>> programSeries1 = new Dictionary<int, HashSet<string>>();
            foreach (Node node1 in programs0)
            {
                foreach (Feature feature1 in node1.Features.Where(x1 => TopicMinIdf <= idfs0[x1.Word]))
                {
                    HashSet<string> series1;
                    if (!programSeries1.TryGetValue(feature1.Word, out series1)) { programSeries1.Add(feature1.Word, series1 = new HashSet<string>()); }
                    series1.Add(node1.Series);
                }
            }
            //
            var habits1 = neighbors0.GroupBy(x1 => x1.Series).Where(x1 => HabitCount <= x1.Count()).AsParallel().AsOrdered().WithDegreeOfParallelism(Parallelism).Select(x1 =>
            {
                double recorded1 = 0, broadcast1 = 0;
                foreach (Node node1 in x1)
                {
                    foreach (Feature feature1 in node1.Features)
                    {
                        HashSet<string> series1;
                        if (!feature1.IsInTitle || !feature1.IsWhole || !programSeries1.TryGetValue(feature1.Word, out series1)) { continue; }
                        if (x1.Key.Contains(TitleMatcher.compact(words0[feature1.Word]))) { continue; }     // シリーズ名の一部
                        //
                        broadcast1 += series1.Count - (series1.Contains(x1.Key) ? 1 : 0);
                        recorded1 += postings0[feature1.Word].Select(x2 => neighbors0[x2.Index])
                            .Where(x2 => x2.Series != x1.Key && Math.Abs((x2.StartTime - node1.StartTime).TotalDays) < 365).Select(x2 => x2.Series).Distinct().Count();
                    }
                }
                return new { Nodes = x1.ToList(), Recorded = recorded1, Broadcast = broadcast1 };
            }).ToList();
            if (habits1.Count == 0) { return; }
            //
            List<double> ratios1 = habits1.Where(x1 => TopicOffset <= x1.Broadcast).Select(x1 => x1.Recorded / x1.Broadcast).OrderBy(x1 => x1).ToList();
            // 題材が他の録画につながっている、上位のシリーズを基準にする
            double base1 = (ratios1.Count == 0) ? 0 : ratios1[ratios1.Count * 3 / 4];
            foreach (var habit1 in habits1)
            {
                double weight1 = (base1 <= 0) ? 1 : (habit1.Recorded + TopicOffset * base1) / (habit1.Broadcast + TopicOffset) / base1;
                int? genre1 = habit1.Nodes.Where(x1 => 0 < x1.History.Genres.Length).GroupBy(x1 => x1.History.Genres[0])
                    .OrderByDescending(x1 => x1.Count()).ThenBy(x1 => x1.Key).Select(x1 => (int?)x1.Key).FirstOrDefault();
                foreach (Node node1 in habit1.Nodes.Where(x1 => x1.History.Rating == null))
                {
                    node1.TopicWeight = Math.Min(1, Math.Max(MinTopicWeight, weight1 * weight1));
                    node1.HabitGenre = genre1;
                }
            }
        }

        static double getTopicWeight(Node node0, Node other0)
        {
            if (node0.Series == other0.Series) { return 1; }
            bool isOtherGenre1 = other0.HabitGenre != null && Array.IndexOf(node0.Candidate.Genres, other0.HabitGenre.Value) < 0;
            return other0.TopicWeight * (isOtherGenre1 ? OtherGenreWeight : 1);
        }

        /// <summary>
        /// 内容の近い番組を探して、近さの合計を点数にする。1つのシリーズからは、最も近い1件だけを数える
        /// </summary>
        static void setNeighborScores(List<Node> targets0, List<Node> neighbors0, List<Posting>[] postings0)
        {
            // 再放送などで、番組名も説明も同じものは、1回だけ計算する
            var groups1 = targets0.GroupBy(x1 => x1.Title + "\n" + x1.Description + "\n" + string.Join(",", x1.Candidate.Genres)).Select(x1 => x1.ToList()).ToList();
            Parallel.ForEach(groups1, new ParallelOptions() { MaxDegreeOfParallelism = Parallelism }, () => new double[neighbors0.Count], (group1, state1, dots1) =>
            {
                setNeighborScore(group1[0], neighbors0, postings0, dots1);
                foreach (Node node1 in group1.Skip(1))
                {
                    node1.Neighbors = group1[0].Neighbors;
                    node1.Negatives = group1[0].Negatives;
                    node1.NeighborScore = group1[0].NeighborScore;
                    node1.SameContent = group1[0].SameContent;
                }
                return dots1;
            }, dots1 => { });
        }

        static void setNeighborScore(Node node0, List<Node> neighbors0, List<Posting>[] postings0, double[] dots0)
        {
            // まず、言葉の重なりだけで、近そうなものに絞る
            List<int> touched1 = new List<int>();
            foreach (Feature feature1 in node0.Features)
            {
                if (postings0[feature1.Word] == null) { continue; }
                foreach (Posting posting1 in postings0[feature1.Word])
                {
                    if (dots0[posting1.Index] == 0) { touched1.Add(posting1.Index); }
                    dots0[posting1.Index] += feature1.Value * posting1.Value;
                }
            }
            List<KeyValuePair<double, Node>> top1 = new List<KeyValuePair<double, Node>>(MaxNeighborItems);
            int min1 = -1;
            foreach (int index1 in touched1)
            {
                Node other1 = neighbors0[index1];
                double score1 = dots0[index1] / other1.Norm * other1.Decay_Neighbor * getTopicWeight(node0, other1);
                dots0[index1] = 0;
                if (top1.Count < MaxNeighborItems)
                {
                    top1.Add(new KeyValuePair<double, Node>(score1, other1));
                    if (top1.Count < MaxNeighborItems) { continue; }
                }
                else if (top1[min1].Key < score1)
                {
                    top1[min1] = new KeyValuePair<double, Node>(score1, other1);
                }
                else
                {
                    continue;
                }
                min1 = 0;
                for (int i1 = 1; i1 < top1.Count; i1++)
                {
                    if (top1[i1].Key < top1[min1].Key) { min1 = i1; }
                }
            }
            //
            List<Neighbor> items1 = new List<Neighbor>();
            double sameContent1 = SameContentSimilarity;
            foreach (Node other1 in top1.Select(x1 => x1.Value))
            {
                double raw1;
                double dot1 = getSimilarity(node0, other1, null, null, out raw1);
                items1.Add(new Neighbor() { Node = other1, Score = dot1 / node0.Norm / other1.Norm * other1.Decay_Neighbor * other1.Weight * getTopicWeight(node0, other1) });
                double content1 = raw1 / Math.Max(1, node0.Length * other1.Length);
                if (other1.History.IsRecorded && sameContent1 <= content1 && SameContentMinWords <= Math.Min(node0.Features.Length, other1.Features.Length))
                {
                    sameContent1 = content1;
                    node0.SameContent = other1;
                }
            }
            // 同点の時も、毎回同じ結果になるように、並べ方を決めておく
            List<Neighbor> best1 = items1.Where(x1 => x1.Score != 0).GroupBy(x1 => x1.Node.Series)
                .Select(x1 => x1.OrderByDescending(x2 => Math.Abs(x2.Score)).ThenByDescending(x2 => x2.Node.StartTime).First())
                .OrderByDescending(x1 => x1.Score).ThenByDescending(x1 => x1.Node.StartTime).ThenBy(x1 => x1.Node.Series, StringComparer.Ordinal).ToList();
            node0.Neighbors = best1.Where(x1 => 0 < x1.Score).Take(MaxPositive).ToList();
            node0.Negatives = Enumerable.Reverse(best1).Where(x1 => x1.Score < 0).Take(MaxNegative).ToList();
            node0.NeighborScore = node0.Neighbors.Sum(x1 => x1.Score) + node0.Negatives.Sum(x1 => x1.Score);
        }

        /// <summary>
        /// 2つの番組の言葉の重なり。説明にたまたま同じ言葉（地名など）が1つあるだけでは、近いとみなさない。
        /// 2つ以上の言葉が同じ時に、近いとみなす。番組名どうしに同じ言葉が1つある時は、半分だけ数える
        /// </summary>
        /// <param name="words0">common0に言葉を入れる時だけ必要</param>
        /// <param name="common0">同じ言葉を、重い順に入れる。不要ならnull</param>
        /// <param name="raw0">そのままの重なり</param>
        static double getSimilarity(Node a0, Node b0, string[] words0, List<string> common0, out double raw0)
        {
            Dictionary<int, double> runs1 = new Dictionary<int, double>();
            HashSet<int> titleRuns1 = null;
            List<KeyValuePair<double, string>> words1 = new List<KeyValuePair<double, string>>();
            raw0 = 0;
            for (int i1 = 0, i2 = 0; i1 < a0.Features.Length && i2 < b0.Features.Length;)
            {
                Feature a1 = a0.Features[i1], b1 = b0.Features[i2];
                if (a1.Word < b1.Word) { i1++; continue; }
                if (b1.Word < a1.Word) { i2++; continue; }
                i1++;
                i2++;
                double value1 = (double)a1.Value * b1.Value;
                raw0 += value1;
                double sum1;
                runs1.TryGetValue(a1.Run, out sum1);
                runs1[a1.Run] = sum1 + value1;
                if (a1.IsInTitle && b1.IsInTitle && a1.IsWhole && b1.IsWhole) { (titleRuns1 = titleRuns1 ?? new HashSet<int>()).Add(a1.Run); }
                if (common0 != null && (a1.IsWhole || b1.IsWhole)) { words1.Add(new KeyValuePair<double, string>(value1, words0[a1.Word])); }
            }
            if (common0 != null) { common0.AddRange(words1.OrderByDescending(x1 => x1.Key).Select(x1 => x1.Value)); }
            if (runs1.Count == 0) { return 0; }
            var max1 = runs1.Aggregate((x1, x2) => x1.Value < x2.Value ? x2 : x1);
            double rest1 = raw0 - max1.Value;
            bool isTitle1 = titleRuns1 != null && titleRuns1.Contains(max1.Key);
            return rest1 + Math.Min(max1.Value, rest1 + (isTitle1 ? max1.Value / 2 : 0));
        }

        static void setKindAndScore(Node node0, Dictionary<string, SeriesHistory> seriesMap0, Dictionary<int, double> lifts0)
        {
            SeriesHistory series1;
            seriesMap0.TryGetValue(node0.Series, out series1);
            int[] genres1 = node0.Candidate.Genres;
            double lift1 = (genres1.Length == 0) ? 0.5 : genres1.Max(x1 => lifts0.ContainsKey(x1) ? lifts0[x1] : 0.5);
            node0.GenreFactor = Math.Min(1.6, Math.Max(0.3, Math.Sqrt(lift1)));
            double content1 = node0.NeighborScore * node0.GenreFactor;
            if (series1 != null && series1.IsRecent)
            {
                node0.Kind = RecommendKinds.いつものシリーズ;
                node0.Score = content1 + 0.5 * series1.Affinity;
            }
            else if (series1 != null && MinOldCount <= series1.Chosen.Count)
            {
                // 英字だけの名前（「MUSIC」など）は、関係の無い番組にも付きやすいので、除く
                if (node0.Series.Any(x1 => 0x3000 < x1) && 0 < series1.TotalWeight)
                {
                    node0.Kind = RecommendKinds.懐かしい;
                    node0.Score = Math.Log(series1.TotalWeight + 1) + 3 * node0.NeighborScore;
                }
            }
            else
            {
                node0.Kind = RecommendKinds.新しい発見;
                node0.Score = content1;
            }
        }

        #endregion

        #region 選ぶ

        static List<RecommendResult> pick(List<Node> targets0, List<Node> histories0, List<Node> programs0, Dictionary<string, SeriesHistory> seriesMap0, string[] words0, DateTime now0)
        {
            List<Node> recorded1 = histories0.Where(x1 => x1.History.IsRecorded).ToList();
            List<Node> missed1 = histories0.Where(x1 => x1.History.IsChosen && !x1.History.IsRecorded && x1.StartTime <= now0).ToList();
            // 予約済みの番組の再放送と、見たくない番組の別の放送は、薦めない
            List<Node> excluded1 = programs0.Where(x1 => x1.Candidate.IsReserved || x1.Candidate.Rating <= MaxLowRating)
                .Concat(histories0.Where(x1 => x1.History.Rating <= MaxLowRating || x1.History.IsChosen && now0 < x1.StartTime)).ToList();
            List<RecommendResult> results1 = new List<RecommendResult>();
            foreach (RecommendKinds kind1 in Enum.GetValues(typeof(RecommendKinds)))
            {
                List<Node> picked1 = new List<Node>();
                HashSet<string> series1 = new HashSet<string>();
                Dictionary<string, int> reasons1 = new Dictionary<string, int>();
                bool isNew1 = (kind1 == RecommendKinds.新しい発見);
                foreach (Node node1 in targets0.Where(x1 => x1.Kind == kind1 && 0 < x1.Score).OrderByDescending(x1 => x1.Score)
                    .ThenBy(x1 => x1.Candidate.IsPay).ThenBy(x1 => x1.StartTime).ThenBy(x1 => x1.Candidate.ServiceKey))
                {
                    if (getMaxCount(kind1) <= picked1.Count) { break; }
                    if (series1.Contains(node1.Series)) { continue; }
                    if (isNew1)
                    {
                        if (node1.Neighbors.Count == 0 || node1.SameContent != null) { continue; }
                        int count1;
                        if (reasons1.TryGetValue(node1.Neighbors[0].Node.Series, out count1) && MaxSameReason <= count1) { continue; }
                    }
                    if (excluded1.Exists(x1 => TitleMatcher.IsSame(node1.Key, x1.Key)) || picked1.Exists(x1 => TitleMatcher.IsSame(node1.Key, x1.Key))) { continue; }
                    Node same1 = findSameEpisode(node1, recorded1);
                    // 昔の番組は、録画した回でも、もう一度見たいことがある
                    if (same1 != null && kind1 != RecommendKinds.懐かしい) { continue; }
                    //
                    picked1.Add(node1);
                    series1.Add(node1.Series);
                    if (isNew1)
                    {
                        int count1;
                        reasons1.TryGetValue(node1.Neighbors[0].Node.Series, out count1);
                        reasons1[node1.Neighbors[0].Node.Series] = count1 + 1;
                    }
                    SeriesHistory history1;
                    seriesMap0.TryGetValue(node1.Series, out history1);
                    results1.Add(new RecommendResult()
                    {
                        Candidate = node1.Candidate,
                        Kind = kind1,
                        Rank = picked1.Count,
                        Score = node1.Score,
                        Reason = getReason(node1, history1, same1, kind1 == RecommendKinds.いつものシリーズ ? findSameEpisode(node1, missed1) : null, words0, now0),
                        Scoring = getScoring(node1, history1, words0),
                    });
                }
            }
            return results1;
        }

        static Node findSameEpisode(Node node0, List<Node> histories0)
        {
            return histories0.AsParallel().AsOrdered().WithDegreeOfParallelism(Parallelism).FirstOrDefault(x1 =>
                isSameEpisode(node0.Key, node0.Description, x1.Key, x1.Description)
                || (node0.PlainKey != node0.Key || x1.PlainKey != x1.Key) && isSameEpisode(node0.PlainKey, node0.Description, x1.PlainKey, x1.Description));
        }

        static bool isSameEpisode(TitleKey query0, string queryDescription0, TitleKey recorded0, string recordedDescription0)
        {
            return TitleMatcher.IsSameEpisode(query0, queryDescription0, recorded0, recordedDescription0)
                || TitleMatcher.IsSameRerun(query0, queryDescription0, recorded0, recordedDescription0);
        }

        static string getReason(Node node0, SeriesHistory series0, Node recorded0, Node missed0, string[] words0, DateTime now0)
        {
            switch (node0.Kind)
            {
                case RecommendKinds.いつものシリーズ:
                    if (missed0 != null) { return missed0.StartTime.ToString("yyyy/M/d") + "の放送を予約しましたが、録画済みになっていません"; }
                    return "このシリーズを" + series0.Chosen.Count + "回録画・予約（最近は" + series0.Chosen.Last().StartTime.ToString("yyyy/M/d") + "）"
                        + (series0.Ratings.Count == 0 ? "" : "、評価の平均" + series0.Ratings.Average().ToString("0.#"));
                case RecommendKinds.懐かしい:
                    int first1 = series0.Chosen.First().StartTime.Year, last1 = series0.Chosen.Last().StartTime.Year;
                    return (first1 == last1 ? "" : first1 + "～") + last1 + "年に" + series0.Chosen.Count + "回録画。" + (int)((now0 - series0.Chosen.Last().StartTime).TotalDays / 365) + "年ぶり"
                        + (recorded0 == null ? "" : "（この回は" + recorded0.StartTime.Year + "年に録画済み）");
                default:
                    return getReason_Neighbors(node0, words0);
            }
        }

        static string getReason_Neighbors(Node node0, string[] words0)
        {
            // 2つ目は、1つ目と同じくらい近い時だけ
            List<Node> nodes1 = node0.Neighbors.Where(x1 => node0.Neighbors[0].Score * 0.5 <= x1.Score).Take(2).Select(x1 => x1.Node).ToList();
            List<string> common1 = new List<string>();
            foreach (Node node1 in nodes1)
            {
                double raw1;
                getSimilarity(node0, node1, words0, common1, out raw1);
            }
            List<string> words1 = new List<string>();
            foreach (string word1 in common1)
            {
                if (3 <= words1.Count) { break; }
                if (!words1.Exists(x1 => x1.Contains(word1) || word1.Contains(x1))) { words1.Add(word1); }
            }
            return string.Concat(nodes1.Select(x1 => "「" + shorten(x1.Title) + "」" + (x1.History.Rating == null ? "" : "(評価" + x1.History.Rating + ")")))
                + (nodes1.All(x1 => x1.History.IsRecorded) ? "を録画しているため" : nodes1.All(x1 => x1.History.IsChosen) ? "を録画・予約しているため" : "に近いため")
                + (words1.Count == 0 ? "" : "（共通の言葉: " + string.Join("、", words1) + "）");
        }

        /// <summary>
        /// 点数の内訳。式は setKindAndScore() と同じにすること
        /// </summary>
        static string getScoring(Node node0, SeriesHistory series0, string[] words0)
        {
            string neighbor1 = "内容の近さ" + toText(node0.NeighborScore), genre1 = " × ジャンルの補正" + toText(node0.GenreFactor);
            List<string> lines1 = new List<string>();
            switch (node0.Kind)
            {
                case RecommendKinds.いつものシリーズ:
                    lines1.Add("点数" + toText(node0.Score) + " = " + neighbor1 + genre1 + " + シリーズの好み" + toText(series0.Affinity) + " × 0.5");
                    break;
                case RecommendKinds.懐かしい:
                    lines1.Add("点数" + toText(node0.Score) + " = log(シリーズの重み" + toText(series0.TotalWeight) + " + 1) + " + neighbor1 + " × 3");
                    break;
                default:
                    lines1.Add("点数" + toText(node0.Score) + " = " + neighbor1 + genre1);
                    break;
            }
            lines1.Add("シリーズ名「" + node0.Series + "」" + (series0 == null ? "" : " 録画・予約" + series0.Chosen.Count + "回"
                + (series0.Ratings.Count == 0 ? "" : " 評価" + string.Join(",", series0.Ratings))));
            foreach (Neighbor neighbor in node0.Neighbors.Concat(node0.Negatives))
            {
                Node node1 = neighbor.Node;
                List<string> common1 = new List<string>();
                double raw1;
                getSimilarity(node0, node1, words0, common1, out raw1);
                lines1.Add((0 < neighbor.Score ? "+" : "") + toText(neighbor.Score) + " " + node1.StartTime.ToString("yyyy/M/d") + "「" + node1.Title + "」"
                    + (node1.History.IsRecorded ? "録画" : node1.History.IsChosen ? "予約のみ" : "評価のみ") + (node1.History.Rating == null ? "" : " 評価" + node1.History.Rating)
                    + " 好みの重み" + toText(node1.Weight) + " 題材の重み" + toText(getTopicWeight(node0, node1)) + " 共通の言葉: " + string.Join("、", common1.Take(10)));
            }
            return string.Join("\n", lines1);
        }

        static string toText(double value0)
        {
            return value0.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        }

        static string shorten(string title0)
        {
            string title1 = rgxSpaces.Replace(rgxMark.Replace(rgxEnclosedMark.Replace(title0, " "), " "), " ").Trim();
            return title1.Length <= 30 ? title1 : title1.Substring(0, 29) + "…";
        }

        #endregion
    }
}
