using EpgTimer;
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
        /// <summary>引数の説明に書く、大分類の番号</summary>
        public const string Numbers = "0=ニュース・報道 1=スポーツ 2=情報・ワイドショー 3=ドラマ 4=音楽 5=バラエティ 6=映画 7=アニメ・特撮 8=ドキュメンタリー・教養 9=劇場・公演 10=趣味・教育 11=福祉 15=その他";

        /// <summary>引数で指定できる、大分類の番号か(12〜14 は使われていない)</summary>
        public static bool IsNumber(int genre) { return 0 <= genre && genre <= 11 || genre == 15; }

        /// <summary>引数のジャンルを確かめる。指定が無ければ空、番号が正しくなければ例外</summary>
        public static int[] Check(int[] genre)
        {
            genre = genre ?? Array.Empty<int>();
            return genre.All(IsNumber) ? genre : throw new InvalidOperationException("genre は、0〜11 か 15 で指定してください。");
        }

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

        // 中分類(CS用のジャンルでは、ユーザー分類2)の名前。番号の順。15 は、どれも「その他」。EpgTimer の CommonManager.ContentKindList と同じ
        static readonly Dictionary<int, string[]> SubNames = new Dictionary<int, string>
        {
            { 0x0, "定時・総合,天気,特集・ドキュメント,政治・国会,経済・市況,海外・国際,解説,討論・会談,報道特番,ローカル・地域,交通" },
            { 0x1, "スポーツニュース,野球,サッカー,ゴルフ,その他の球技,相撲・格闘技,オリンピック・国際大会,マラソン・陸上・水泳,モータースポーツ,マリン・ウィンタースポーツ,競馬・公営競技" },
            { 0x2, "芸能・ワイドショー,ファッション,暮らし・住まい,健康・医療,ショッピング・通販,グルメ・料理,イベント,番組紹介・お知らせ" },
            { 0x3, "国内ドラマ,海外ドラマ,時代劇" },
            { 0x4, "国内ロック・ポップス,海外ロック・ポップス,クラシック・オペラ,ジャズ・フュージョン,歌謡曲・演歌,ライブ・コンサート,ランキング・リクエスト,カラオケ・のど自慢,民謡・邦楽,童謡・キッズ,民族音楽・ワールドミュージック" },
            { 0x5, "クイズ,ゲーム,トークバラエティ,お笑い・コメディ,音楽バラエティ,旅バラエティ,料理バラエティ" },
            { 0x6, "洋画,邦画,アニメ" },
            { 0x7, "国内アニメ,海外アニメ,特撮" },
            { 0x8, "社会・時事,歴史・紀行,自然・動物・環境,宇宙・科学・医学,カルチャー・伝統文化,文学・文芸,スポーツ,ドキュメンタリー全般,インタビュー・討論" },
            { 0x9, "現代劇・新劇,ミュージカル,ダンス・バレエ,落語・演芸,歌舞伎・古典" },
            { 0xA, "旅・釣り・アウトドア,園芸・ペット・手芸,音楽・美術・工芸,囲碁・将棋,麻雀・パチンコ,車・オートバイ,コンピュータ・ＴＶゲーム,会話・語学,幼児・小学生,中学生・高校生,大学生・受験,生涯教育・資格,教育問題" },
            { 0xB, "高齢者,障害者,社会福祉,ボランティア,手話,文字(字幕),音声解説" },
            { CsBase, "テニス,バスケットボール,ラグビー,アメリカンフットボール,ボクシング,プロレス" },
            { CsBase + 1, "アクション,SF／ファンタジー,コメディー,サスペンス／ミステリー,恋愛／ロマンス,ホラー／スリラー,ウエスタン,ドラマ／社会派ドラマ,アニメーション,ドキュメンタリー,アドベンチャー／冒険,ミュージカル／音楽映画,ホームドラマ" },
            { CsBase + 2, "アクション,SF／ファンタジー,お笑い／コメディー,サスペンス／ミステリー,恋愛／ロマンス,ホラー／スリラー,青春／学園／アイドル,任侠／時代劇,アニメーション,ドキュメンタリー,アドベンチャー／冒険,ミュージカル／音楽映画,ホームドラマ" },
            { CsBase + 3, "アダルト,海外放送" },
        }.ToDictionary(p => p.Key, p => p.Value.Split(','));

        /// <summary>検索条件のジャンルの名前。大分類の全体なら「ドラマ」、中分類まで指定していれば「ドラマ - 時代劇」</summary>
        public static string FullName(EpgContentData data)
        {
            if (data.content_nibble_level_1 == 0xFF) { return "ジャンル情報なし"; }
            if (data.IsAttributeInfo) { return "付属情報(0x" + data.Key.ToString("X8") + ")"; }
            int level1 = data.IsUserNibble ? data.content_nibble_level_1 << 16 | data.content_nibble_level_2 << 8 | data.user_nibble_1 : data.content_nibble_level_1;
            string name = ToNames(new[] { level1 })[0];
            if (data.IsCategory) { return name; }
            string sub = data.Nibble2 == 0x0F ? "その他" :
                SubNames.TryGetValue(level1, out string[] names) && data.Nibble2 < names.Length ? names[data.Nibble2] : "不明(" + data.Nibble2 + ")";
            return name + " - " + sub;
        }

        /// <summary>
        /// DBの ContentInfo 列(4バイトずつ: 大分類, 中分類, ユーザー分類1, 2)から、大分類の一覧を取り出す。
        /// EpgTimerと同じく、4バイトの0だけなら「ジャンル無し」とし、「中断情報」などの付属情報(0x0E 0x00)は無視する。
        /// CS用のジャンルは、「スポーツ(CS)」「洋画(CS)」などを大分類とする。
        /// </summary>
        public static int[] ParseLevel1(object dbValue)
        {
            byte[] bytes = dbValue as byte[];
            if (bytes == null || bytes.Length < 4 || (bytes.Length == 4 && bytes.All(b => b == 0))) { return Array.Empty<int>(); }
            return Level1(bytes);
        }

        /// <summary>サーバーの番組情報のジャンルから、大分類の一覧を取り出す(ジャンル無しなら空)</summary>
        public static int[] Level1(IEnumerable<EpgContentData> list)
        {
            return list == null ? Array.Empty<int>() :
                Level1(list.SelectMany(d => new[] { d.content_nibble_level_1, d.content_nibble_level_2, d.user_nibble_1, d.user_nibble_2 }).ToArray());
        }

        static int[] Level1(byte[] bytes)
        {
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
        // 一覧を返すツールに共通の、件数の決まり
        public const int DefaultLimit = 10;
        public const int MaxLimit = 200;
        public const string LimitDescription = "件数(1〜200、既定10)。利用者に見せる時は、総数(total)と、概要を10件ずつ。数える時や、条件に合うものを探す・点検する時は、増やして最後まで調べる";
        public const string OffsetDescription = "読み飛ばす件数(既定0)。続きは、前の結果の nextOffset を指定する";

        /// <summary>続きを取る時の offset。最後まで返していれば null(JSON に出ない)</summary>
        public static long? NextOffset(long total, int offset, int count)
        {
            return 0 < count && offset + count < total ? offset + count : (long?)null;
        }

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

        /// <summary>番組の詳細情報(番組内容、出演者など)。無ければ null。改行は LF にそろえる。上限は EpgTimer が DB に保存する長さと同じで、ふつうは全文が収まる</summary>
        public static string Detail(string text)
        {
            text = text?.Replace("\r\n", "\n").Trim();
            return string.IsNullOrEmpty(text) ? null : Cut(text, 3000);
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

    /// <summary>
    /// サーバーの番組表の、番組のID。文字では「4-16625-101-1234」(ネットワーク-TS-サービス-イベント)と書く。
    /// 1つの数値(64ビット)にまとめると、JSON を読む側で、下の桁が丸められることがあるため。
    /// </summary>
    public readonly record struct ProgramId(ushort Onid, ushort Tsid, ushort Sid, ushort Eid)
    {
        public ulong Key { get { return (ulong)Onid << 48 | (ulong)Tsid << 32 | (ulong)Sid << 16 | Eid; } }

        public override string ToString() { return Onid + "-" + Tsid + "-" + Sid + "-" + Eid; }

        public static bool TryParse(string text, out ProgramId id)
        {
            id = default;
            string[] parts = (text ?? string.Empty).Trim().Split('-');
            if (parts.Length != 4) { return false; }
            var values = new ushort[4];
            for (int i = 0; i < 4; i++)
            {
                if (!ushort.TryParse(parts[i], out values[i])) { return false; }
            }
            id = new ProgramId(values[0], values[1], values[2], values[3]);
            return true;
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
