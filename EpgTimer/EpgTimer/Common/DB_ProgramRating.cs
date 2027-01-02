using EpgTimer.DefineClass;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;

namespace EpgTimer.Common
{
    /// <summary>
    /// 番組の評価。
    /// 検索結果や録画ログの行は、削除されることがある(Notワードの追加、放送後の検索結果の削除など)。
    /// 評価は、後で好みを調べるために残しておきたいので、それらの表とは結び付けず、番組情報の写しと一緒に保存する。
    /// 既存の表に列を足さないのは、列を順番で読む古いEpgTimerが、同じDBを使っていることがあるため
    /// </summary>
    public class DB_ProgramRating : DBBase<ProgramRatingItem>
    {

        public const string TABLE_NAME = "programRating";
        const string TABLE_NAME_ABBR = "pr";

        const string COLUMN_serviceName = "serviceName",
            COLUMN_ratingBefore = "ratingBefore", COLUMN_ratedBefore = "ratedBefore",
            COLUMN_ratingAfter = "ratingAfter", COLUMN_ratedAfter = "ratedAfter";
        const string INDEX_NAME = "IX_programRating_Epg";

        public const string saveErrorMessage = "評価を保存できませんでした。\nデータベースに接続できるか確認してください。";

        const int SERVICE_NAME_MAXLENGTH = 100, EVENT_NAME_MAXLENGTH = 200, SHORT_TEXT_MAXLENGTH = 1000,
            CONTENTINFO_MAXBYTES = 20;  // 1件4バイト

        /// <summary>getItem()で読む列。番組情報の写しは大きいので、読まない</summary>
        const string COLUMNS_ITEM = COLUMN_ID + ", " +
            DB_EpgEventInfo.COLUMN_original_network_id + ", " + DB_EpgEventInfo.COLUMN_transport_stream_id + ", " +
            DB_EpgEventInfo.COLUMN_service_id + ", " + DB_EpgEventInfo.COLUMN_event_id + ", " + DB_EpgEventInfo.COLUMN_start_time + ", " +
            COLUMN_ratingBefore + ", " + COLUMN_ratedBefore + ", " + COLUMN_ratingAfter + ", " + COLUMN_ratedAfter;

        /// <summary>CREATE TABLEの、番組情報の写しの列。createProgramValues()と合わせる</summary>
        internal static readonly string COLUMN_DEFINITIONS_PROGRAM =
            "[" + DB_EpgEventInfo.COLUMN_original_network_id + "] [int] NOT NULL," +
            "[" + DB_EpgEventInfo.COLUMN_transport_stream_id + "] [int] NOT NULL," +
            "[" + DB_EpgEventInfo.COLUMN_service_id + "] [int] NOT NULL," +
            "[" + DB_EpgEventInfo.COLUMN_event_id + "] [int] NOT NULL," +
            "[" + DB_EpgEventInfo.COLUMN_start_time + "] [smalldatetime] NOT NULL," +
            "[" + DB_EpgEventInfo.COLUMN_durationSec + "] [bigint] NOT NULL," +
            "[" + COLUMN_serviceName + "] [nvarchar](" + SERVICE_NAME_MAXLENGTH + ") NOT NULL," +
            "[" + DB_EpgEventInfo.COLUMN_ShortInfo_event_name + "] [nvarchar](" + EVENT_NAME_MAXLENGTH + ") NOT NULL," +
            "[" + DB_EpgEventInfo.COLUMN_ShortInfo_text_char + "] [nvarchar](" + SHORT_TEXT_MAXLENGTH + ") NOT NULL," +
            "[" + DB_EpgEventInfo.COLUMN_ExtInfo_text_char + "] [nvarchar](max) NOT NULL," +
            "[" + DB_EpgEventInfo.COLUMN_ContentInfo + "] [varbinary](" + CONTENTINFO_MAXBYTES + ") NOT NULL,";

        #region - Constructor -
        #endregion

        #region - Method -
        #endregion

        /// <summary>
        /// 全ての評価を読む
        /// </summary>
        /// <returns>読めなかったらnull</returns>
        public ProgramRatingIndex loadIndex()
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        ProgramRatingIndex index1 = new ProgramRatingIndex();
                        foreach (var item1 in select(null, cmd1))
                        {
                            index1.add(item1);
                        }
                        return index1;
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
            }

            return null;
        }

        /// <summary>
        /// 全ての評価を、番組名・説明・ジャンルと一緒に読む
        /// </summary>
        /// <returns>読めなかったらnull</returns>
        public List<ProgramRatingItem> loadWithProgramInfo()
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        List<ProgramRatingItem> items1 = new List<ProgramRatingItem>();
                        cmd1.CommandText = "SELECT " + COLUMNS_ITEM + ", " + DB_EpgEventInfo.COLUMN_ShortInfo_event_name + ", " +
                            DB_EpgEventInfo.COLUMN_ShortInfo_text_char + ", " + DB_EpgEventInfo.COLUMN_ContentInfo + " FROM " + tableName;
                        using (SqlDataReader reader1 = cmd1.ExecuteReader())
                        {
                            while (reader1.Read())
                            {
                                int i1 = 0;
                                ProgramRatingItem item1 = getItem(reader1, ref i1);
                                item1.epgEventInfo.ShortInfo = new EpgShortEventInfo()
                                {
                                    event_name = (string)reader1[i1++],
                                    text_char = (string)reader1[i1++],
                                };
                                item1.epgEventInfo.ContentInfo = new EpgContentInfo() { nibbleList = DB_EpgEventInfo.getEpgContentData(reader1, ref i1) };
                                items1.Add(item1);
                            }
                        }
                        return items1;
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
            }

            return null;
        }

        /// <summary>
        /// 番組の評価を保存する
        /// </summary>
        /// <param name="isAfter0">true:見た後の評価、false:見る前の評価</param>
        /// <param name="rating0">nullは取り消し</param>
        /// <returns>保存した後の評価(epgs0と同じ順)。保存できなかったらnull(1件も保存しない)</returns>
        public List<ProgramRatingItem> save(ICollection<EpgEventInfo> epgs0, bool isAfter0, int? rating0)
        {
            if (rating0 != null && (rating0 < ProgramRatingItem.MIN || ProgramRatingItem.MAX < rating0))
            {
                throw new ArgumentOutOfRangeException("rating0");
            }
            //
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlTransaction tran1 = sqlConn1.BeginTransaction())
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        cmd1.Transaction = tran1;
                        List<ProgramRatingItem> items1 = new List<ProgramRatingItem>();
                        foreach (var epg1 in epgs0)
                        {
                            items1.Add(save(epg1, isAfter0, rating0, cmd1));
                        }
                        tran1.Commit();
                        return items1;
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
            }

            return null;
        }

        ProgramRatingItem save(EpgEventInfo epg0, bool isAfter0, int? rating0, SqlCommand cmd0)
        {
            ProgramRatingItem item1 = select(epg0, cmd0).Find(x1 => ProgramRatingItem.isSameBroadcast(x1.epgEventInfo, epg0))
                ?? new ProgramRatingItem();
            item1.epgEventInfo = epg0;
            if (!item1.setRating(isAfter0, rating0, DateTime.Now)) { return item1; }
            //
            if (item1.isEmpty)
            {
                delete_(item1, cmd0);
            }
            else if (item1.ID < 0)
            {
                insert_(item1, cmd0);
            }
            else
            {
                update_(item1, cmd0);
            }
            return item1;
        }

        /// <param name="epg0">放送局とイベントIDが同じものに絞る。nullなら全て</param>
        List<ProgramRatingItem> select(EpgEventInfo epg0, SqlCommand cmd0)
        {
            List<ProgramRatingItem> items1 = new List<ProgramRatingItem>();
            cmd0.CommandText = "SELECT " + COLUMNS_ITEM + " FROM " + tableName;
            if (epg0 != null)
            {
                cmd0.CommandText += getQuery_WhereSameEvent(epg0);
            }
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

        /// <summary>
        /// 放送局とイベントIDが同じものに絞る、SQLの条件。同じ放送かどうかは、読んだ後に ProgramRatingItem.isSameBroadcast() で確かめる
        /// </summary>
        internal static string getQuery_WhereSameEvent(EpgEventInfo epg0)
        {
            return " WHERE " + DB_EpgEventInfo.COLUMN_original_network_id + "=" + epg0.original_network_id +
                " AND " + DB_EpgEventInfo.COLUMN_transport_stream_id + "=" + epg0.transport_stream_id +
                " AND " + DB_EpgEventInfo.COLUMN_service_id + "=" + epg0.service_id +
                " AND " + DB_EpgEventInfo.COLUMN_event_id + "=" + epg0.event_id;
        }

        /// <summary>
        /// 見た後の評価が無い番組に絞る、SQLの条件。同じ放送かどうかは、ProgramRatingItem.isSameBroadcast()と同じ規則
        /// </summary>
        /// <param name="epgTableAbbr0">EpgEventInfoテーブルの略記</param>
        public static string getQuery_NotRatedAfter(string epgTableAbbr0)
        {
            string query1 = "NOT EXISTS (SELECT 1 FROM " + TABLE_NAME + " " + TABLE_NAME_ABBR + " WHERE ";
            foreach (string column1 in new string[] {
                DB_EpgEventInfo.COLUMN_original_network_id, DB_EpgEventInfo.COLUMN_transport_stream_id,
                DB_EpgEventInfo.COLUMN_service_id, DB_EpgEventInfo.COLUMN_event_id })
            {
                query1 += TABLE_NAME_ABBR + "." + column1 + "=" + epgTableAbbr0 + "." + column1 + " AND ";
            }
            return query1 + TABLE_NAME_ABBR + "." + COLUMN_ratingAfter + " IS NOT NULL" +
                " AND ABS(DATEDIFF(minute, " + TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_start_time + ", " + epgTableAbbr0 + "." + DB_EpgEventInfo.COLUMN_start_time + "))" +
                " < CASE WHEN " + epgTableAbbr0 + "." + DB_EpgEventInfo.COLUMN_event_id + "=" + ushort.MaxValue + " THEN 1 ELSE 24 * 60 END)";
        }

        public override ProgramRatingItem getItem(SqlDataReader reader0, ref int i0)
        {
            return new ProgramRatingItem()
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
                ratingBefore = reader0[i0++] as byte?,
                ratedBefore = reader0[i0++] as DateTime?,
                ratingAfter = reader0[i0++] as byte?,
                ratedAfter = reader0[i0++] as DateTime?,
            };
        }

        protected override Dictionary<string, string> getFieldNameValues(ProgramRatingItem item0)
        {
            Dictionary<string, string> dict1 = createProgramValues(item0.epgEventInfo, item0.ID < 0);
            dict1.Add(COLUMN_ratingBefore, getValue(item0.ratingBefore));
            dict1.Add(COLUMN_ratedBefore, getValue(item0.ratedBefore));
            dict1.Add(COLUMN_ratingAfter, getValue(item0.ratingAfter));
            dict1.Add(COLUMN_ratedAfter, getValue(item0.ratedAfter));

            return dict1;
        }

        /// <summary>
        /// 番組情報の写しの、列の名前と値。表の行が消えても残すもの（評価、おすすめへのコメント）で使う
        /// </summary>
        /// <param name="isNew0">新しく登録する</param>
        internal static Dictionary<string, string> createProgramValues(EpgEventInfo epg1, bool isNew0)
        {
            DateTime startTime1 = (epg1.start_time < minValue_DateTime) ? minValue_DateTime : epg1.start_time;
            Dictionary<string, string> dict1 = new Dictionary<string, string>();
            dict1.Add(DB_EpgEventInfo.COLUMN_original_network_id, epg1.original_network_id.ToString());
            dict1.Add(DB_EpgEventInfo.COLUMN_transport_stream_id, epg1.transport_stream_id.ToString());
            dict1.Add(DB_EpgEventInfo.COLUMN_service_id, epg1.service_id.ToString());
            dict1.Add(DB_EpgEventInfo.COLUMN_event_id, epg1.event_id.ToString());
            dict1.Add(DB_EpgEventInfo.COLUMN_start_time, q(startTime1.ToString(startTimeStrFormat)));
            dict1.Add(DB_EpgEventInfo.COLUMN_durationSec, epg1.durationSec.ToString());
            //
            EpgServiceInfo service1;
            string serviceName1 = ChSet5.ChList.TryGetValue(epg1.Create64Key(), out service1) ? service1.service_name : null;
            addProgramText(dict1, isNew0, COLUMN_serviceName, serviceName1, SERVICE_NAME_MAXLENGTH);
            addProgramText(dict1, isNew0, DB_EpgEventInfo.COLUMN_ShortInfo_event_name, epg1.ShortInfo == null ? null : epg1.ShortInfo.event_name, EVENT_NAME_MAXLENGTH);
            addProgramText(dict1, isNew0, DB_EpgEventInfo.COLUMN_ShortInfo_text_char, epg1.ShortInfo == null ? null : epg1.ShortInfo.text_char, SHORT_TEXT_MAXLENGTH);
            addProgramText(dict1, isNew0, DB_EpgEventInfo.COLUMN_ExtInfo_text_char, epg1.ExtInfo == null ? null : epg1.ExtInfo.text_char, int.MaxValue);
            List<EpgContentData> genre1 = (epg1.ContentInfo == null) ? new List<EpgContentData>()
                : epg1.ContentInfo.nibbleList.Take(CONTENTINFO_MAXBYTES / 4).ToList();
            if (isNew0 || 0 < genre1.Count)
            {
                DB_EpgEventInfo.addEpgContentData(ref dict1, DB_EpgEventInfo.COLUMN_ContentInfo, genre1);
            }

            return dict1;
        }

        /// <summary>
        /// 番組情報の写し。録画ログには、番組名しか無い番組もあるので、更新する時は、保存済みの内容を空で上書きしない
        /// </summary>
        static void addProgramText(Dictionary<string, string> dict0, bool isNew0, string column0, string text0, int maxLength0)
        {
            string text1 = (text0 ?? string.Empty).TrimEnd();   // 古い録画ログの番組名は、後ろに空白が並んでいる
            if (!isNew0 && text1.Length == 0) { return; }
            //
            dict0.Add(column0, createTextValue(text1, maxLength0));
        }

        static string getValue(int? value0)
        {
            return (value0 == null) ? "NULL" : value0.ToString();
        }

        static string getValue(DateTime? value0)
        {
            return (value0 == null) ? "NULL" : q(value0.Value.ToString(timeStampStrFormat));
        }

        /// <returns>表が使える状態ならtrue</returns>
        public bool createTableIfNotExists()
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
                            COLUMN_DEFINITIONS_PROGRAM +
                            "[" + COLUMN_ratingBefore + "] [tinyint] NULL," +
                            "[" + COLUMN_ratedBefore + "] [datetime] NULL," +
                            "[" + COLUMN_ratingAfter + "] [tinyint] NULL," +
                            "[" + COLUMN_ratedAfter + "] [datetime] NULL," +
                            "CONSTRAINT [PK_programRating] PRIMARY KEY CLUSTERED ([" + COLUMN_ID + "] ASC))";
                        cmd1.ExecuteNonQuery();
                        //
                        createIndex(INDEX_NAME, new string[] {
                            DB_EpgEventInfo.COLUMN_event_id,
                            DB_EpgEventInfo.COLUMN_service_id,
                            DB_EpgEventInfo.COLUMN_transport_stream_id,
                            DB_EpgEventInfo.COLUMN_original_network_id }, cmd1);
                    }
                }
                return true;
            }
            catch (Exception ex0)
            {
                errLog(ex0);
            }

            return false;
        }

        #region - Property -
        #endregion

        public override string tableName
        {
            get { return TABLE_NAME; }
        }

        #region - Event Handler -
        #endregion

    }

}
