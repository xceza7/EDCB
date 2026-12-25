using Microsoft.Data.SqlClient;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EdcbLogMcp
{
    /// <summary>
    /// 録画ログの状態。値は EpgTimer の RecLogItem.RecodeStatuses と同じ(DBにそのまま保存されている)。
    /// </summary>
    [Flags]
    public enum RecStatus
    {
        NONE = 0,
        予約済み = 1,
        録画完了 = 2,
        視聴済み = 4,
        録画異常 = 8,
        無効登録 = 16,
        不明 = 32,
        放送中止 = 64,
        ALL = 127,
    }

    public static class Status
    {
        /// <summary>
        /// 検索ログの検索結果・録画済み判定の対象にする状態。放送中止は、録画していないので対象にしない
        /// (EpgTimer の RecLogItem.SearchLogTargets と同じ)。
        /// </summary>
        public const RecStatus SearchLogTargets = RecStatus.ALL & ~RecStatus.放送中止;

        public static string Name(int value)
        {
            if (value == 0) { return "NONE"; }
            return Enum.IsDefined(typeof(RecStatus), value) ? ((RecStatus)value).ToString() : value.ToString();
        }

        /// <summary>
        /// 「録画完了,視聴済み」のような指定(名前、または数値。区切りは , 、 空白)を、状態の組み合わせにする。
        /// 指定が無ければ null。解釈できない語があれば error に理由を入れる。
        /// </summary>
        public static int? ParseList(string text, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(text)) { return null; }
            int mask = 0;
            foreach (string word in text.Split(new[] { ',', '、', ' ', '　', '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (int.TryParse(word, out int number) && 0 <= number && number <= (int)RecStatus.ALL)
                {
                    mask |= number;
                }
                else if (Enum.TryParse(word, out RecStatus status) && Enum.IsDefined(typeof(RecStatus), status))
                {
                    mask |= (int)status;
                }
                else
                {
                    error = "状態「" + word + "」は解釈できません。使える状態: " +
                            string.Join("、", Enum.GetNames(typeof(RecStatus)).Where(n => n != "ALL"));
                    return null;
                }
            }
            return mask;
        }

        /// <summary>状態の組み合わせを、SQLの IN (...) の中身にする(整数だけを連結するので、値の埋め込みにはならない)</summary>
        public static string ToSqlInList(int mask)
        {
            var values = new List<int>();
            foreach (int bit in new[] { 1, 2, 4, 8, 16, 32, 64 })
            {
                if ((mask & bit) != 0) { values.Add(bit); }
            }
            return values.Count == 0 ? "-1" : string.Join(",", values);
        }
    }

    public static class Genre
    {
        // ARIB STD-B10 のジャンル(大分類)
        static readonly Dictionary<int, string> Names = new Dictionary<int, string>
        {
            { 0x0, "ニュース・報道" }, { 0x1, "スポーツ" }, { 0x2, "情報・ワイドショー" }, { 0x3, "ドラマ" },
            { 0x4, "音楽" }, { 0x5, "バラエティ" }, { 0x6, "映画" }, { 0x7, "アニメ・特撮" },
            { 0x8, "ドキュメンタリー・教養" }, { 0x9, "劇場・公演" }, { 0xA, "趣味・教育" }, { 0xB, "福祉" },
            { 0xF, "その他" },
            // CS用のジャンル(0x0E 0x01 のあとの、ユーザー分類1ごと)
            { CsBase, "スポーツ(CS)" }, { CsBase + 1, "洋画(CS)" }, { CsBase + 2, "邦画(CS)" }, { CsBase + 3, "その他(CS)" },
        };
        const int CsBase = 0x0E0100;

        /// <summary>
        /// DBの ContentInfo 列(4バイトずつ: 大分類, 中分類, ユーザー分類1, 2)から、大分類の一覧を取り出す。
        /// EpgTimerと同じく、4バイトの0だけなら「ジャンル無し」とし、「中断情報」などの付属情報(0x0E 0x00)は無視する。
        /// CS用のジャンルは、「スポーツ(CS)」「洋画(CS)」などを大分類とする。
        /// </summary>
        public static int[] ParseLevel1(object dbValue)
        {
            byte[] bytes = dbValue as byte[];
            if (bytes == null || bytes.Length < 4 || (bytes.Length == 4 && bytes.All(b => b == 0))) { return Array.Empty<int>(); }
            var list = new List<int>();
            for (int i = 0; i + 3 < bytes.Length; i += 4)
            {
                int genre = bytes[i];
                if (genre == 0x0E)
                {
                    if (bytes[i + 1] == 0) { continue; }
                    genre = genre << 16 | bytes[i + 1] << 8 | bytes[i + 2];
                }
                if (!list.Contains(genre)) { list.Add(genre); }
            }
            return list.ToArray();
        }

        public static string[] ToNames(int[] level1)
        {
            return level1.Select(n => Names.TryGetValue(n, out string name) ? name : "不明(" + n + ")").ToArray();
        }

        /// <summary>
        /// 検索する番組のジャンルと、録画ログ側のジャンルが一致するか。
        /// EpgTimer の DB_RecLog.isGenreMatch と同じ規則: 録画ログ側にジャンルが無ければ一致とみなし、
        /// 有れば大分類が1つでも一致すること。
        /// </summary>
        public static bool IsMatch(int[] query, int[] target)
        {
            foreach (int q in query)
            {
                if (target.Length == 0) { return true; }
                if (target.Contains(q)) { return true; }
            }
            return false;
        }
    }

    public static class Out
    {
        static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            // 日本語を \uXXXX にせず、そのまま出す(読みやすく、トークンも少ない)
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            WriteIndented = false,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

        public static string Json(object value)
        {
            return JsonSerializer.Serialize(value, Options);
        }

        public static string Error(string message)
        {
            return Json(new { error = message });
        }

        public static string Time(DateTime value)
        {
            return value.ToString("yyyy-MM-dd HH:mm");
        }

        public static string Cut(string text, int max)
        {
            if (text == null) { return null; }
            return text.Length <= max ? text : text.Substring(0, max) + "…";
        }

        public static int Clamp(int value, int min, int max)
        {
            return value < min ? min : (max < value ? max : value);
        }

        /// <summary>LIKE の検索語にする。% _ [ \ を普通の文字として扱う(ESCAPE '\')</summary>
        public static string LikePattern(string word)
        {
            var sb = new System.Text.StringBuilder("%");
            foreach (char c in word)
            {
                if (c == '%' || c == '_' || c == '[' || c == '\\') { sb.Append('\\'); }
                sb.Append(c);
            }
            sb.Append('%');
            return sb.ToString();
        }

        public static object Key(EpgTimer.Common.TitleKey key)
        {
            return new
            {
                series = key.Series,
                episode = key.Episode == EpgTimer.Common.TitleMatcher.FinalEpisode ? "最終" : (key.Episode.HasValue ? key.Episode.Value.ToString() : null),
                part = key.Part,
                subtitle = key.Subtitle.Length == 0 ? null : key.Subtitle,
                hasHeadline = key.HasHeadline ? true : (bool?)null,
                hasDecoration = key.HasDecoration ? true : (bool?)null,
                comparable = key.IsComparable,
            };
        }
    }

    /// <summary>番組を特定する値(放送局ID・イベントID)</summary>
    public sealed class EventIds
    {
        public int OriginalNetworkId { get; set; }
        public int TransportStreamId { get; set; }
        public int ServiceId { get; set; }
        public int EventId { get; set; }

        public static EventIds Read(SqlDataReader r, int ordinal)
        {
            return new EventIds
            {
                OriginalNetworkId = Convert.ToInt32(r.GetValue(ordinal)),
                TransportStreamId = Convert.ToInt32(r.GetValue(ordinal + 1)),
                ServiceId = Convert.ToInt32(r.GetValue(ordinal + 2)),
                EventId = Convert.ToInt32(r.GetValue(ordinal + 3)),
            };
        }
    }
}
