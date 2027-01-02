using EpgTimer.DefineClass;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Globalization;

namespace EpgTimer.Common
{
    /// <summary>
    /// 「おすすめ番組」へのコメント。おすすめの選び方を直す時に、原因を調べるために使う。
    /// おすすめの理由は、検索のたびに書き換わり、放送が終わると消えるので、その時の理由、点数、番組情報も一緒に保存する。
    /// MCP(Tools/EdcbLogMcp)のrecommend_comment_listも、この表を読む
    /// </summary>
    public class DB_RecommendComment : DBBase<RecommendCommentItem>
    {

        const string TABLE_NAME = "recommendComment", INDEX_NAME = "IX_recommendComment_Epg",
            COLUMN_comment = "comment", COLUMN_commented = "commented", COLUMN_updated = "updated", COLUMN_reason = "reason",
            // コメントした時の、選び方の結果。分からない時はNULL
            COLUMN_version = "version", COLUMN_kind = "kind", COLUMN_rank = "rank", COLUMN_score = "score", COLUMN_scoring = "scoring";
        const int REASON_MAXLENGTH = 500;

        /// <returns>読めなかったらnull</returns>
        public List<RecommendCommentItem> load()
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        return select(null, cmd1);
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
            }

            return null;
        }

        /// <param name="comment0">空なら、コメントを削除する</param>
        /// <param name="reason0">画面に出ている、おすすめの理由</param>
        /// <param name="result0">その理由で選んだ時の、点数など。分からなければnull</param>
        /// <returns>保存できたか</returns>
        public bool save(EpgEventInfo epg0, string comment0, string reason0, RecommendResult result0)
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlTransaction tran1 = sqlConn1.BeginTransaction())
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        cmd1.Transaction = tran1;
                        RecommendCommentItem item1 = select(epg0, cmd1).Find(x1 => ProgramRatingItem.isSameBroadcast(x1.epgEventInfo, epg0))
                            ?? new RecommendCommentItem();
                        item1.isResultKept = (0 <= item1.ID && result0 == null && item1.reason == reason0);
                        item1.epgEventInfo = epg0;
                        item1.comment = comment0;
                        item1.reason = reason0;
                        item1.result = result0;
                        if (string.IsNullOrWhiteSpace(comment0))
                        {
                            if (0 <= item1.ID) { delete_(item1, cmd1); }
                        }
                        else if (item1.ID < 0)
                        {
                            insert_(item1, cmd1);
                        }
                        else
                        {
                            update_(item1, cmd1);
                        }
                        tran1.Commit();
                        return true;
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
            }

            return false;
        }

        /// <param name="epg0">放送局とイベントIDが同じものに絞る。nullなら全て</param>
        List<RecommendCommentItem> select(EpgEventInfo epg0, SqlCommand cmd0)
        {
            List<RecommendCommentItem> items1 = new List<RecommendCommentItem>();
            cmd0.CommandText = "SELECT " + COLUMN_ID + ", " +
                DB_EpgEventInfo.COLUMN_original_network_id + ", " + DB_EpgEventInfo.COLUMN_transport_stream_id + ", " +
                DB_EpgEventInfo.COLUMN_service_id + ", " + DB_EpgEventInfo.COLUMN_event_id + ", " + DB_EpgEventInfo.COLUMN_start_time + ", " +
                COLUMN_comment + ", " + COLUMN_reason + " FROM " + TABLE_NAME + (epg0 == null ? null : DB_ProgramRating.getQuery_WhereSameEvent(epg0));
            using (SqlDataReader reader1 = cmd0.ExecuteReader())
            {
                while (reader1.Read())
                {
                    int i1 = 0;
                    items1.Add(getItem(reader1, ref i1));
                }
            }
            return items1;
        }

        public override RecommendCommentItem getItem(SqlDataReader reader0, ref int i0)
        {
            return new RecommendCommentItem()
            {
                ID = (long)reader0[i0++],
                epgEventInfo = new EpgEventInfo()
                {
                    original_network_id = (ushort)(int)reader0[i0++],
                    transport_stream_id = (ushort)(int)reader0[i0++],
                    service_id = (ushort)(int)reader0[i0++],
                    event_id = (ushort)(int)reader0[i0++],
                    start_time = (DateTime)reader0[i0++],
                },
                comment = (string)reader0[i0++],
                reason = (string)reader0[i0++],
            };
        }

        protected override Dictionary<string, string> getFieldNameValues(RecommendCommentItem item0)
        {
            string now1 = q(DateTime.Now.ToString(timeStampStrFormat));
            Dictionary<string, string> dict1 = DB_ProgramRating.createProgramValues(item0.epgEventInfo, item0.ID < 0);
            dict1.Add(COLUMN_comment, createTextValue(item0.comment, RecommendCommentItem.COMMENT_MAXLENGTH));
            if (item0.ID < 0) { dict1.Add(COLUMN_commented, now1); }
            dict1.Add(COLUMN_updated, now1);
            dict1.Add(COLUMN_reason, createTextValue(item0.reason, REASON_MAXLENGTH));
            if (!item0.isResultKept)
            {
                RecommendResult result1 = item0.result;
                dict1.Add(COLUMN_version, result1 == null ? "NULL" : Recommender.Version.ToString());
                dict1.Add(COLUMN_kind, result1 == null ? "NULL" : createTextValue(result1.Kind.ToString()));
                dict1.Add(COLUMN_rank, result1 == null ? "NULL" : result1.Rank.ToString());
                dict1.Add(COLUMN_score, result1 == null ? "NULL" : result1.Score.ToString("R", CultureInfo.InvariantCulture));
                dict1.Add(COLUMN_scoring, result1 == null ? "NULL" : createTextValue(result1.Scoring));
            }

            return dict1;
        }

        public void createTableIfNotExists()
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        cmd1.CommandText = "IF OBJECT_ID(N'dbo." + TABLE_NAME + "', N'U') IS NULL" +
                            " CREATE TABLE [dbo].[" + TABLE_NAME + "](" +
                            "[" + COLUMN_ID + "] [bigint] IDENTITY(1,1) NOT NULL," +
                            DB_ProgramRating.COLUMN_DEFINITIONS_PROGRAM +
                            "[" + COLUMN_comment + "] [nvarchar](" + RecommendCommentItem.COMMENT_MAXLENGTH + ") NOT NULL," +
                            "[" + COLUMN_commented + "] [datetime] NOT NULL," +
                            "[" + COLUMN_updated + "] [datetime] NOT NULL," +
                            "[" + COLUMN_reason + "] [nvarchar](" + REASON_MAXLENGTH + ") NOT NULL," +
                            "[" + COLUMN_version + "] [int] NULL," +
                            "[" + COLUMN_kind + "] [nvarchar](20) NULL," +
                            "[" + COLUMN_rank + "] [int] NULL," +
                            "[" + COLUMN_score + "] [float] NULL," +
                            "[" + COLUMN_scoring + "] [nvarchar](max) NULL," +
                            "CONSTRAINT [PK_" + TABLE_NAME + "] PRIMARY KEY CLUSTERED ([" + COLUMN_ID + "] ASC))";
                        cmd1.ExecuteNonQuery();
                        //
                        createIndex(INDEX_NAME, new string[] {
                            DB_EpgEventInfo.COLUMN_event_id,
                            DB_EpgEventInfo.COLUMN_service_id,
                            DB_EpgEventInfo.COLUMN_transport_stream_id,
                            DB_EpgEventInfo.COLUMN_original_network_id }, cmd1);
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
            }
        }

        public override string tableName
        {
            get { return TABLE_NAME; }
        }

    }
}
