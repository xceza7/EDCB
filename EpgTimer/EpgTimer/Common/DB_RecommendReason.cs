using EpgTimer.DefineClass;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Text;

namespace EpgTimer.Common
{
    /// <summary>
    /// 検索ログの「おすすめ番組」の、おすすめの理由。選ぶのに時間がかかるので、次に開いた時にもすぐに表示できるように保存する。
    /// 検索結果の表(searchLogResult)に列を足さないのは、列を順番で読む古いEpgTimerが、同じDBを使っていることがあるため
    /// </summary>
    class DB_RecommendReason : DBBase<SearchLogResultItem>
    {

        const string TABLE_NAME = "recommendReason", COLUMN_searchLogID = "searchLogID", COLUMN_reason = "reason",
            COLUMNS_PROGRAM = DB_EpgEventInfo.COLUMN_original_network_id + ", " + DB_EpgEventInfo.COLUMN_transport_stream_id + ", " +
            DB_EpgEventInfo.COLUMN_service_id + ", " + DB_EpgEventInfo.COLUMN_event_id,
            EXISTS_TABLE = "IF OBJECT_ID(N'dbo." + TABLE_NAME + "') IS NOT NULL ";
        const int REASON_MAXLENGTH = 500;

        public void createTableIfNotExists()
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        cmd1.CommandText = "IF OBJECT_ID(N'dbo." + TABLE_NAME + "') IS NULL CREATE TABLE [dbo].[" + TABLE_NAME + "](" +
                            "[" + COLUMN_searchLogID + "] [bigint] NOT NULL," +
                            "[" + DB_EpgEventInfo.COLUMN_original_network_id + "] [int] NOT NULL," +
                            "[" + DB_EpgEventInfo.COLUMN_transport_stream_id + "] [int] NOT NULL," +
                            "[" + DB_EpgEventInfo.COLUMN_service_id + "] [int] NOT NULL," +
                            "[" + DB_EpgEventInfo.COLUMN_event_id + "] [int] NOT NULL," +
                            "[" + COLUMN_reason + "] [nvarchar](" + REASON_MAXLENGTH + ") NOT NULL," +
                            "CONSTRAINT [PK_" + TABLE_NAME + "] PRIMARY KEY CLUSTERED (" + COLUMN_searchLogID + ", " + COLUMNS_PROGRAM + "))";
                        cmd1.ExecuteNonQuery();
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
            }
        }

        /// <summary>
        /// 保存してある理由を、検索結果に付ける
        /// </summary>
        public void load(SearchLogItem logItem0, SqlCommand cmd0)
        {
            if (!RecommendSource.isRecommend(logItem0.epgSearchKeyInfoS)) { return; }
            //
            Dictionary<ulong, string> reasons1 = new Dictionary<ulong, string>();
            cmd0.CommandText = EXISTS_TABLE + "SELECT " + COLUMNS_PROGRAM + ", " + COLUMN_reason + " FROM " + TABLE_NAME +
                " WHERE " + COLUMN_searchLogID + "=" + logItem0.ID;
            using (SqlDataReader reader1 = cmd0.ExecuteReader())
            {
                while (reader1.Read())
                {
                    int i1 = 0;
                    SearchLogResultItem item1 = getItem(reader1, ref i1);
                    reasons1[item1.epgEventInfoR.Create64PgKey()] = item1.recommendReason;
                }
            }
            foreach (SearchLogResultItem item1 in logItem0.resultItems)
            {
                string reason1;
                if (reasons1.TryGetValue(item1.epgEventInfoR.Create64PgKey(), out reason1)) { item1.recommendReason = reason1; }
            }
        }

        public void save(SearchLogItem logItem0, SqlCommand cmd0)
        {
            if (!RecommendSource.isRecommend(logItem0.epgSearchKeyInfoS)) { return; }
            //
            List<SearchLogResultItem> items1 = logItem0.resultItems.Where(x1 => x1.recommendReason != null)
                .GroupBy(x1 => x1.epgEventInfoR.Create64PgKey()).Select(x1 => x1.First()).ToList();
            if (items1.Count == 0) { return; }
            //
            StringBuilder query1 = new StringBuilder(EXISTS_TABLE + "BEGIN " + getQuery_Delete(logItem0));
            foreach (SearchLogResultItem item1 in items1)
            {
                Dictionary<string, string> dict1 = getFieldNameValues(item1);
                query1.Append("INSERT INTO " + TABLE_NAME + "(" + COLUMN_searchLogID + ", " + string.Join(", ", dict1.Keys) + ")" +
                    " VALUES(" + logItem0.ID + ", " + string.Join(", ", dict1.Values) + ");");
            }
            cmd0.CommandText = query1.Append(" END").ToString();
            cmd0.ExecuteNonQuery();
        }

        public void delete(SearchLogItem logItem0, SqlCommand cmd0)
        {
            cmd0.CommandText = EXISTS_TABLE + getQuery_Delete(logItem0);
            cmd0.ExecuteNonQuery();
        }

        string getQuery_Delete(SearchLogItem logItem0)
        {
            return "DELETE FROM " + TABLE_NAME + " WHERE " + COLUMN_searchLogID + "=" + logItem0.ID + ";";
        }

        /// <summary>
        /// 番組を見分けるIDと理由だけを読む
        /// </summary>
        public override SearchLogResultItem getItem(SqlDataReader reader0, ref int i0)
        {
            return new SearchLogResultItem()
            {
                epgEventInfoR = new EpgEventInfoR()
                {
                    original_network_id = (ushort)reader0.GetInt32(i0++),
                    transport_stream_id = (ushort)reader0.GetInt32(i0++),
                    service_id = (ushort)reader0.GetInt32(i0++),
                    event_id = (ushort)reader0.GetInt32(i0++),
                },
                recommendReason = reader0.GetString(i0++),
            };
        }

        protected override Dictionary<string, string> getFieldNameValues(SearchLogResultItem item0)
        {
            Dictionary<string, string> dict1 = new Dictionary<string, string>();
            dict1.Add(DB_EpgEventInfo.COLUMN_original_network_id, item0.epgEventInfoR.original_network_id.ToString());
            dict1.Add(DB_EpgEventInfo.COLUMN_transport_stream_id, item0.epgEventInfoR.transport_stream_id.ToString());
            dict1.Add(DB_EpgEventInfo.COLUMN_service_id, item0.epgEventInfoR.service_id.ToString());
            dict1.Add(DB_EpgEventInfo.COLUMN_event_id, item0.epgEventInfoR.event_id.ToString());
            dict1.Add(COLUMN_reason, createTextValue(item0.recommendReason, REASON_MAXLENGTH));

            return dict1;
        }

        public override string tableName
        {
            get { return TABLE_NAME; }
        }

    }
}
