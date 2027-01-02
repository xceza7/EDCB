using Microsoft.Data.SqlClient;
using ModelContextProtocol.Server;
using System;
using System.ComponentModel;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace EdcbLogMcp
{
    /// <summary>
    /// 検索ログの「おすすめ番組」へのコメント。表は、EpgTimer の DB_RecommendComment が作る。
    /// </summary>
    [McpServerToolType]
    public sealed class RecommendTools
    {
        readonly EdcbDb _db;

        public RecommendTools(EdcbDb db)
        {
            _db = db;
        }

        [McpServerTool(Name = "recommend_comment_list", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("EpgTimer の検索ログの「おすすめ番組」に、利用者が付けたコメント(理由が的外れ、こういう番組をもっと、など)を、新しい順に返す。何も書き込まない。" +
                     "おすすめの選び方(EpgTimer/EpgTimer/Common/Recommender.cs。AIは使わない)を改善する時の資料。" +
                     "コメントした時の、おすすめの理由(reason)、種類(kind)、種類ごとの順位(rank)、点数(score)、点数の内訳と手がかりにした番組(scoring)、番組の説明を、一緒に返す。" +
                     "version は選び方の版で、Recommender.Version と比べて、今の選び方へのコメントか、直す前のものかを見分ける(byVersion が版ごとの件数)。" +
                     "version、kind、rank、score、scoring が無いものは、EpgTimer を起動し直した後などで、分からなかったもの。" +
                     "改善に使う時は、全てのコメントを読み、1件に合わせて番組名を名指しで除くのではなく、共通する原因を探す。")]
        public async Task<string> RecommendCommentList(
            [Description("選び方の版で絞る。省略すると全て")] int? version = null,
            [Description("番組の詳細情報(番組内容、出演者など)も返す(既定 false)。選び方には使っていない")] bool includeDetail = false,
            [Description(Out.LimitDescription)] int limit = Out.DefaultLimit,
            [Description(Out.OffsetDescription)] int offset = 0,
            CancellationToken ct = default)
        {
            try
            {
                limit = Out.Clamp(limit, 1, Out.MaxLimit);
                offset = Math.Max(0, offset);

                if (await _db.ScalarAsync("SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'recommendComment'", ct).ConfigureAwait(false) == 0)
                {
                    return Out.Error("コメントの表が、まだありません。コメントの欄のある EpgTimer で、「検索ログ」タブを開くと作られます。");
                }
                var byVersion = await _db.QueryAsync("SELECT version, COUNT(*) FROM recommendComment GROUP BY version ORDER BY version DESC",
                    r => new { version = Number(r, 0), count = r.GetInt32(1) }, ct).ConfigureAwait(false);
                int total = byVersion.Where(v => version == null || v.version == version).Sum(v => v.count);

                var comments = await _db.QueryAsync(
                    "SELECT ID, comment, commented, updated, version, kind, rank, score, reason, scoring, " +
                    "start_time, durationSec, serviceName, ShortInfo_event_name, ContentInfo, ShortInfo_text_char, ExtInfo_text_char " +
                    "FROM recommendComment WHERE @version IS NULL OR version = @version " +
                    "ORDER BY updated DESC, ID DESC OFFSET @offset ROWS FETCH NEXT @limit ROWS ONLY",
                    r => new
                    {
                        id = r.GetInt64(0),
                        comment = r.GetString(1),
                        commented = Out.Time(r.GetDateTime(2)),
                        updated = r.GetDateTime(3) == r.GetDateTime(2) ? null : Out.Time(r.GetDateTime(3)),
                        version = Number(r, 4),
                        kind = r.IsDBNull(5) ? null : r.GetString(5),
                        rank = Number(r, 6),
                        score = r.IsDBNull(7) ? (double?)null : Math.Round(r.GetDouble(7), 3),
                        reason = r.GetString(8),
                        scoring = r.IsDBNull(9) ? null : r.GetString(9).Split('\n'),
                        start = Out.Time(r.GetDateTime(10)),
                        durationMinutes = r.GetInt64(11) / 60,
                        station = r.GetString(12),
                        title = r.GetString(13),
                        genre = Genre.ToNames(Genre.ParseLevel1(r.GetValue(14))),
                        description = r.GetString(15),
                        detail = includeDetail ? Out.Detail(r.GetString(16)) : null,
                    }, ct,
                    new SqlParameter("@version", SqlDbType.Int) { Value = (object)version ?? DBNull.Value },
                    new SqlParameter("@offset", SqlDbType.Int) { Value = offset },
                    new SqlParameter("@limit", SqlDbType.Int) { Value = limit }).ConfigureAwait(false);

                return Out.Json(new
                {
                    total,
                    offset,
                    count = comments.Count,
                    nextOffset = Out.NextOffset(total, offset, comments.Count),
                    byVersion,
                    comments,
                });
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                return Out.Error(ex.Message);
            }
        }

        static int? Number(SqlDataReader r, int ordinal)
        {
            return r.IsDBNull(ordinal) ? (int?)null : r.GetInt32(ordinal);
        }
    }
}
