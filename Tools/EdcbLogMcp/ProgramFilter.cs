using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace EdcbLogMcp
{
    /// <summary>
    /// 番組の一覧(予約一覧、検索ログの検索結果)に共通の、絞り込みの条件。指定した条件の全てに合う番組だけを残す。
    /// </summary>
    public sealed class ProgramFilter
    {
        public const string TitleDescription = "番組名の語で絞る。空白で区切ると、全てを含む番組。「|」で区切ると、どれかを含む番組。全角・半角と、大文字・小文字は区別しない";
        public const string StationDescription = "放送局名の一部(例: NHK総合)。「,」で区切ると、どれかの局";
        public const string NetworkDescription = "放送の種類。地デジ、BS、CS、その他。「,」で区切ると、どれか";
        public const string GenreDescription = "ジャンル(大分類の番号の配列。" + Genre.Numbers + ")。どれかに当たる番組";

        WordFilter _title;
        string[] _networks;
        HashSet<long> _services;
        int[] _genre;
        TimeFilter _time;

        /// <summary>ジャンルで絞るか(予約一覧では、番組情報を読む必要がある)</summary>
        public bool UsesGenre { get { return _genre.Length > 0; } }

        /// <summary>条件が正しくなければ、理由を書いた例外。loadChannels は、放送局名を指定された時だけ使う</summary>
        public static ProgramFilter Create(string title, string station, string network, int[] genre, string from, string to, string days, string time,
            Func<List<SrvConnection.Channel>> loadChannels)
        {
            var filter = new ProgramFilter
            {
                _title = new WordFilter(title, "title"),
                _networks = Stations.ParseNetworks(network),
                _genre = Genre.Check(genre),
                _time = new TimeFilter(from, to, days, time),
            };
            if (!string.IsNullOrWhiteSpace(station))
            {
                filter._services = Stations.Select(loadChannels(), station, network, all: true).Select(c => c.ServiceKey).ToHashSet();
            }
            return filter;
        }

        /// <summary>条件に合うか。start は、開始時刻が未定なら null</summary>
        public bool IsMatch(string title, DateTime? start, long serviceKey, Func<int[]> genre)
        {
            return _title.IsMatch(title) &&
                (_networks.Length == 0 || _networks.Contains(SrvConnection.NetworkName(serviceKey))) &&
                (_services == null || _services.Contains(serviceKey)) &&
                _time.IsMatch(start) &&
                (_genre.Length == 0 || genre().Any(_genre.Contains));
        }
    }

    /// <summary>検索語。空白で区切ると全て、「|」で区切るとどれかを含むもの(サーバーの番組検索と同じ書き方)。空なら、全てに合う</summary>
    public sealed class WordFilter
    {
        readonly List<string[]> _groups;

        public WordFilter(string text, string name)
        {
            _groups = Fold(text).Split('|').Select(g => g.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)).Where(g => g.Length > 0).ToList();
            if (_groups.Count == 0 && !string.IsNullOrWhiteSpace(text)) { throw new InvalidOperationException(name + " に、検索語がありません: " + text); }
        }

        public bool IsMatch(params string[] targets)
        {
            if (_groups.Count == 0) { return true; }
            string text = string.Join("\n", targets.Select(Fold));
            return _groups.Any(g => g.All(text.Contains));
        }

        static string Fold(string text) { return (text ?? string.Empty).Normalize(NormalizationForm.FormKC).ToUpperInvariant(); }
    }

    /// <summary>番組が始まる日時の条件。どれも空なら、全てに合う</summary>
    public sealed class TimeFilter
    {
        public const string FromDescription = "この日時以後に始まる番組(例: 2026-12-27、2026-12-27 19:00)";
        public const string ToDescription = "この日時より前に始まる番組。日付だけなら、その日は含まない";
        public const string DaysDescription = "始まる日の曜日(例: 土日、月水金、平日)。time が日付をまたぐ時は、time の始まりの日の曜日(土と 22:00-02:00 なら、日曜の1時も含む)";
        public const string TimeDescription = "始まる時刻の範囲(例: 19:00-23:00)。終わりの時刻は含まない。22:00-02:00 や 24:00-27:00 のように、日付をまたいでもよい";

        const string DayNames = "日月火水木金土";
        const int DayMinutes = 24 * 60;

        readonly DateTime? _from;
        readonly DateTime? _to;
        readonly bool[] _days;
        // 時刻の範囲(分)。日付をまたぐ時は、終わりが 24時間を超える。指定が無ければ、1日の全体
        readonly int _start;
        readonly int _end = DayMinutes;
        readonly bool _isEmpty;

        public TimeFilter(string from, string to, string days, string time)
        {
            _from = ParseTime(from, "from は日時で指定してください(例: 2026-12-27、2026-12-27 19:00)。");
            _to = ParseTime(to, "to は日時で指定してください(例: 2026-12-28)。");
            if (_to <= _from) { throw new InvalidOperationException("to は、from より後にしてください(to の日時は含みません。1日だけなら、to は次の日)。"); }
            _days = ParseDays(days);
            if (!string.IsNullOrWhiteSpace(time)) { (_start, _end) = ParseRange(time); }
            _isEmpty = new[] { from, to, days, time }.All(string.IsNullOrWhiteSpace);
        }

        /// <summary>start は、開始時刻が未定なら null(日時の条件があれば、合わない)</summary>
        public bool IsMatch(DateTime? start)
        {
            if (_isEmpty) { return true; }
            if (start == null || start < _from || _to <= start) { return false; }
            // 日付をまたぐ範囲では、前の日から続く範囲にも入り得る
            int minute = (int)start.Value.TimeOfDay.TotalMinutes;
            return Enumerable.Range(0, 2).Any(back =>
                _start <= minute + back * DayMinutes && minute + back * DayMinutes < _end &&
                (_days == null || _days[((int)start.Value.DayOfWeek + 7 - back) % 7]));
        }

        static DateTime? ParseTime(string text, string error)
        {
            if (string.IsNullOrWhiteSpace(text)) { return null; }
            return DateTime.TryParse(text, out DateTime time) ? time : throw new InvalidOperationException(error);
        }

        static bool[] ParseDays(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) { return null; }
            string names = Regex.Replace(text.Replace("平日", "月火水木金").Replace("週末", "土日"), @"曜日(?!曜)|曜|[\s,、・]", string.Empty);
            if (names.Length == 0 || !names.All(DayNames.Contains)) { throw new InvalidOperationException("days は曜日で指定してください(例: 土日、月水金、平日): " + text); }
            return DayNames.Select(d => names.Contains(d)).ToArray();
        }

        static (int, int) ParseRange(string text)
        {
            Match m = Regex.Match(text.Normalize(NormalizationForm.FormKC), @"^\s*(\d{1,2})(?::(\d\d)|時)?\s*[-~\u301C\u2212]\s*(\d{1,2})(?::(\d\d)|時)?\s*$");
            int Value(int i) { return m.Groups[i].Success ? int.Parse(m.Groups[i].Value) : 0; }
            int start = Value(1) * 60 + Value(2);
            int end = Value(3) * 60 + Value(4);
            if (end <= start) { end += DayMinutes; }
            // 深夜は「24:00-30:00」のようにも書く
            if (!m.Success || 30 < Value(1) || 30 < Value(3) || 59 < Value(2) || 59 < Value(4) || DayMinutes < end - start)
            {
                throw new InvalidOperationException("time は時刻の範囲で指定してください(例: 19:00-23:00、22:00-02:00): " + text);
            }
            return (start, end);
        }
    }

    /// <summary>放送局の選び方</summary>
    static class Stations
    {
        static readonly char[] Separators = { ',', '、' };
        static readonly string[] Networks = { "地デジ", "BS", "CS", "その他" };

        /// <summary>
        /// 放送局を選ぶ。EpgTimer の番組検索で最初から選ばれている局(ChSet5.txt の検索対象)から選び、
        /// 局名を指定されて、その中に無ければ、全ての局から選ぶ。all が true なら、はじめから全ての局から選ぶ。
        /// </summary>
        public static List<SrvConnection.Channel> Select(List<SrvConnection.Channel> channels, string station, string network, bool all = false)
        {
            string[] networks = ParseNetworks(network);
            if (networks.Length > 0) { channels = channels.Where(c => networks.Contains(c.Network)).ToList(); }

            List<SrvConnection.Channel> targets = channels.Where(c => c.IsSearchTarget).ToList();
            string[] names = Split(station).Select(NormalizeName).Where(n => n.Length > 0).ToArray();
            if (names.Length > 0)
            {
                var found = new List<SrvConnection.Channel>();
                foreach (string n in names)
                {
                    List<SrvConnection.Channel> match = (all ? channels : targets).Where(c => NormalizeName(c.Name).Contains(n)).ToList();
                    if (match.Count == 0) { match = channels.Where(c => NormalizeName(c.Name).Contains(n)).ToList(); }
                    if (match.Count == 0)
                    {
                        throw new InvalidOperationException("放送局「" + n + "」は見つかりません。放送局: " + string.Join("、", targets.Select(c => c.Name).Distinct()));
                    }
                    found.AddRange(match);
                }
                return found;
            }
            // サーバーは、放送局の指定が空だと何も探さない
            if (targets.Count == 0) { throw new InvalidOperationException("検索する放送局がありません。EpgTimerSrv のチャンネル設定(ChSet5.txt)を確かめてください。"); }
            return targets;
        }

        /// <summary>放送の種類の指定を解釈する。指定が無ければ空</summary>
        public static string[] ParseNetworks(string network)
        {
            string[] networks = Split(network).Select(NormalizeName).ToArray();
            string unknown = networks.FirstOrDefault(n => !Networks.Contains(n));
            if (unknown != null) { throw new InvalidOperationException("network「" + unknown + "」は解釈できません。使える値: " + string.Join("、", Networks)); }
            return networks;
        }

        static IEnumerable<string> Split(string text)
        {
            return (text ?? string.Empty).Split(Separators, StringSplitOptions.RemoveEmptyEntries).Where(s => !string.IsNullOrWhiteSpace(s));
        }

        /// <summary>全角・半角、大文字・小文字、空白の違いを無くす(放送局名の「ＮＨＫ総合１」と「NHK総合1」など)</summary>
        internal static string NormalizeName(string name)
        {
            return Regex.Replace((name ?? string.Empty).Normalize(NormalizationForm.FormKC), @"\s", string.Empty).ToUpperInvariant();
        }
    }

    /// <summary>
    /// 一覧の内訳。件数が多い時に、どの条件で絞れるかが、中身を見る前に分かるようにする。引数で絞れるものだけを数える。
    /// 1種類しか無いものは、絞っても減らないので、付けない。
    /// </summary>
    public static class Breakdown
    {
        // 日付ごとに数えるのは2週間まで。それより多ければ月ごと、月も多ければ年ごと
        const int MaxDates = 14;
        const int MaxMonths = 24;

        /// <summary>内訳を付けるか。既定の10件に収まらず、続きがある時の、最初の結果にだけ付ける</summary>
        public static bool IsNeeded(long total, int offset, int count)
        {
            return offset == 0 && Out.DefaultLimit < total && count < total;
        }

        /// <summary>番組の内訳。Start は、開始時刻が未定なら null。Genre は、大分類の一覧(分からなければ null)</summary>
        public static object Of(IReadOnlyCollection<(DateTime? Start, long ServiceKey, int[] Genre)> programs, IEnumerable<int> statuses = null)
        {
            return Create(
                Dates(programs.Where(p => p.Start != null).Select(p => (p.Start.Value, 1))),
                Count(programs.Select(p => (SrvConnection.NetworkName(p.ServiceKey), 1))),
                // ジャンルが複数の番組は、それぞれに数える
                Count(programs.SelectMany(p => p.Genre ?? Array.Empty<int>()).Where(Genre.IsNumber).Select(g => (Genre.ToNames(new[] { g })[0], 1))),
                Statuses((statuses ?? Array.Empty<int>()).Select(s => (s, 1))));
        }

        public static object Create(Dictionary<string, int> dates, Dictionary<string, int> networks, Dictionary<string, int> genres, Dictionary<string, int> statuses)
        {
            return new[] { dates, networks, genres, statuses }.All(d => d == null) ? null : new { dates, networks, genres, statuses };
        }

        public static Dictionary<string, int> Statuses(IEnumerable<(int Status, int Count)> items)
        {
            return Count(items.Select(i => (Status.Name(i.Status), i.Count)));
        }

        public static Dictionary<string, int> Dates(IEnumerable<(DateTime Date, int Count)> items)
        {
            var list = items.OrderBy(i => i.Date).ToList();
            string format = list.Select(i => i.Date.Date).Distinct().Count() <= MaxDates ? null :
                list.Select(i => i.Date.ToString("yyyy-MM")).Distinct().Count() <= MaxMonths ? "yyyy-MM" : "yyyy";
            return Sum(list.Select(i => (format == null ? i.Date.ToString("yyyy-MM-dd") + "(" + "日月火水木金土"[(int)i.Date.DayOfWeek] + ")" : i.Date.ToString(format), i.Count)), false);
        }

        static Dictionary<string, int> Count(IEnumerable<(string Name, int Count)> items) { return Sum(items, true); }

        static Dictionary<string, int> Sum(IEnumerable<(string Name, int Count)> items, bool largeFirst)
        {
            var groups = items.GroupBy(i => i.Name).Select(g => (g.Key, Count: g.Sum(i => i.Count))).ToList();
            if (groups.Count < 2) { return null; }
            return (largeFirst ? groups.OrderByDescending(g => g.Count).ToList() : groups).ToDictionary(g => g.Key, g => g.Count);
        }
    }
}
