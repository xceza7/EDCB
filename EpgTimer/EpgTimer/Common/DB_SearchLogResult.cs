using EpgTimer.DefineClass;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Text;

namespace EpgTimer.Common
{
    /// <summary>
    /// 
    /// </summary>
    class DB_SearchLogResult : DBBase<SearchLogResultItem>, IDB_EpgEventInfo
    {

        public const string TABLE_NAME = "searchLogResult";
        public const string TABLE_NAME_ABBR = "slr";
        public const string COLUMN_searchLogID = "searchLogID", COLUMN_epgEventInfoID = "epgEventInfoID", COLUMN_recodeStatus = "recodeStatus",
            COLUMN_confirmed = "confirmed";

        DB_EpgEventInfo _db_EpgEventInfo;
        DB_RecLog _db_RecLog;
        DB_RecommendReason _db_RecommendReason = new DB_RecommendReason();

        #region - Constructor -
        #endregion

        public DB_SearchLogResult(DB_RecLog db_RecLog0)
        {
            _db_RecLog = db_RecLog0;
            _db_EpgEventInfo = new DB_EpgEventInfo(this);
        }

        #region - Method -
        #endregion

        public int update(ICollection<SearchLogResultItem> items0)
        {
            return base.update_(items0);
        }

        public int update(List<SearchLogResultItem> items0, SqlCommand cmd0)
        {
            return base.update_(items0, cmd0);
        }

        public int delete(SearchLogItem logItem0, SqlCommand cmd0)
        {
            List<long> ids1 = new List<long>();
            List<long> epgIDs1 = new List<long>();
            cmd0.CommandText = "SELECT " + COLUMN_ID + ", " + COLUMN_epgEventInfoID + " FROM " + TABLE_NAME + " WHERE " + COLUMN_searchLogID + "=" + logItem0.ID;
            using (SqlDataReader reader1 = cmd0.ExecuteReader())
            {
                while (reader1.Read())
                {
                    ids1.Add((long)reader1[0]);
                    epgIDs1.Add((long)reader1[1]);
                }
            }
            int res1 = base.delete_(ids1, cmd0);
            _db_EpgEventInfo.delete(epgIDs1, cmd0);

            return res1;
        }

        public int delete(List<SearchLogResultItem> items0, SqlCommand cmd0)
        {
            int res1 = base.delete_(items0, cmd0);
            _db_EpgEventInfo.delete(
                items0.Select(x => x.epgEventInfoID), cmd0);

            return res1;
        }

        /// <param name="isBroadcastedIncluded0">放送が終わった番組も含める</param>
        public List<SearchLogResultItem> select(SearchLogItem logItem0, SqlCommand cmd0, bool isBroadcastedIncluded0 = false)
        {
            cmd0.CommandText = "SELECT * FROM " + tableName + " " + TABLE_NAME_ABBR +
                " INNER JOIN " + DB_EpgEventInfo.TABLE_NAME + " " + DB_EpgEventInfo.TABLE_NAME_ABBR +
                " ON (" + TABLE_NAME_ABBR + "." + COLUMN_epgEventInfoID + "=" + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ID + ")" +
                " WHERE " + TABLE_NAME_ABBR + "." + COLUMN_searchLogID + "=" + logItem0.ID +
                " ORDER BY " + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_start_time;
            List<SearchLogResultItem> itemList1 = new List<SearchLogResultItem>();
            using (SqlDataReader reader1 = cmd0.ExecuteReader())
            {
                while (reader1.Read())
                {
                    int i1 = 0;
                    SearchLogResultItem resutItem1 = getItem(reader1, ref i1);
                    resutItem1.epgSearchKeyInfo = logItem0.epgSearchKeyInfoS;
                    resutItem1.epgEventInfoR = _db_EpgEventInfo.getItem(reader1, ref i1);
                    if (isBroadcastedIncluded0 || !resutItem1.epgEventInfoR.isBroadcasted())    // 放送終了?
                    {
                        itemList1.Add(resutItem1);
                    }
                }
            }

            return itemList1;
        }

        public long insert(SearchLogResultItem item0, SqlCommand cmd0)
        {
            item0.epgEventInfoID = _db_EpgEventInfo.insert(item0.epgEventInfoR, cmd0);

            return base.insert_(item0, cmd0);
        }

        public void insert(List<SearchLogResultItem> items0, SqlCommand cmd0)
        {
            foreach (var item1 in items0)
            {
                insert(item1, cmd0);
            }
        }

        /// <summary>
        /// 登録済みの検索結果の、番組情報と状態を、新しい内容にする。変わっていなければ何もしない
        /// </summary>
        /// <param name="item0">新しい内容</param>
        /// <param name="item_DB0">今のDBの内容</param>
        void updateItem(SearchLogResultItem item0, SearchLogResultItem item_DB0, SqlCommand cmd0)
        {
            // 検索し直した番組情報はIDを持たない。また、他のPCのEpgTimerが先に登録した検索結果のこともあるので、DBの行に対応付ける
            if (item0.ID != item_DB0.ID)
            {
                item0.ID = item_DB0.ID;
                item0.searchLogItemID = item_DB0.searchLogItemID;
                if (item_DB0.confirmed)
                {
                    item0.confirmed = true;
                }
            }
            EpgEventInfoR epg1 = item0.epgEventInfoR;
            epg1.ID = item_DB0.epgEventInfoID;
            item0.epgEventInfoID = _db_EpgEventInfo.updateToLatest(item_DB0.epgEventInfoR, epg1, tableName, cmd0);
            //
            RecLogItem.RecodeStatuses status1 = item0.recodeStatus;
            if (item0.epgEventInfoID != item_DB0.epgEventInfoID || status1 != item_DB0.recodeStatus)
            {
                cmd0.CommandText = "UPDATE " + tableName + " SET " + COLUMN_recodeStatus + "=" + (int)status1 +
                    ", " + COLUMN_epgEventInfoID + "=" + item0.epgEventInfoID + " WHERE " + COLUMN_ID + "=" + item0.ID;
                cmd0.ExecuteNonQuery();
            }
            if (item0.epgEventInfoID != item_DB0.epgEventInfoID)
            {
                _db_EpgEventInfo.delete(new long[] { item_DB0.epgEventInfoID }, cmd0);
            }
        }

        /// <summary>
        /// DBの検索結果から、同じ番組を探す。
        /// 放送時刻が変わっていても同じ番組とみなすが、放送が終わった番組は、放送時刻も同じものに限る
        /// （イベントIDは、放送が終わると、別の番組に使い回される）
        /// </summary>
        /// <returns>見つからなければ-1</returns>
        static int findIndex(List<SearchLogResultItem> results_DB0, EpgEventInfoR epg0)
        {
            int index1 = results_DB0.FindIndex(x1 => x1.epgEventInfoR.Equals(epg0)
                && Math.Abs((x1.epgEventInfoR.start_time - epg0.start_time).TotalMinutes) < 1);     // DBには分までしか保存されない
            if (index1 < 0)
            {
                index1 = results_DB0.FindIndex(x1 => x1.epgEventInfoR.Equals(epg0) && !x1.epgEventInfoR.isBroadcasted());
            }
            return index1;
        }

        /// <summary>
        /// update SearchResults of the SearchLogItem.
        /// Update or Insert, and Delete.
        /// </summary>
        /// <param name="logItem0"></param>
        /// <param name="cmd0"></param>
        public void update4LogItem(SearchLogItem logItem0, SqlCommand cmd0)
        {
            List<KeyValuePair<SearchLogResultItem, SearchLogResultItem>> results_Update1 = new List<KeyValuePair<SearchLogResultItem, SearchLogResultItem>>();
            List<SearchLogResultItem> results_Insert1 = new List<SearchLogResultItem>();
            //
            // 表示している間に放送が終わった番組は、次に検索するまでresultItemsに残っている。
            // DBに有る放送済みの結果とも比べないと、保存のたびに、同じ番組の行が増えていく
            List<SearchLogResultItem> results_DB1 = select(logItem0, cmd0, true);
            for (int i = 0; i < logItem0.resultItems.Count; i++)
            {
                SearchLogResultItem result1 = logItem0.resultItems[i];
                int index1 = findIndex(results_DB1, result1.epgEventInfoR);
                if (0 <= index1)
                {
                    results_Update1.Add(new KeyValuePair<SearchLogResultItem, SearchLogResultItem>(result1, results_DB1[index1]));
                    results_DB1.RemoveAt(index1);
                }
                else
                {
                    results_Insert1.Add(result1);
                }
            }
            results_DB1.RemoveAll(x1 => x1.epgEventInfoR.isBroadcasted());  // 放送済みの結果は、ここでは削除しない
            foreach (var kvp1 in results_Update1)
            {
                updateItem(kvp1.Key, kvp1.Value, cmd0);
            }

            insert(results_Insert1, cmd0);
            delete(results_DB1, cmd0);
            _db_EpgEventInfo.delete(
                results_DB1.Select(x => x.epgEventInfoID), cmd0);
            _db_RecommendReason.save(logItem0, cmd0);
            //
            // 放送済みの結果は、記録として残したい場合もあるので、タブごとに、設定で有効にした時だけ、自動で削除する
            if (0 <= logItem0.ID && Settings.Instance.RecLog_SearchLog_IsAutoDeleteBroadcasted(logItem0.tabID))
            {
                deleteOldBroadcasted_(getScope_SearchLog(logItem0.ID), cmd0);
            }
        }

        /// <summary>
        /// 放送が終わってから、この日数が過ぎた検索結果を、削除の対象にする。
        /// 検索ログは、これから放送される番組を調べるためのもので、放送済みの結果は表示されない。
        /// update4LogItem()でも消さないので、放置すると増え続ける。
        /// </summary>
        public const int RETENTION_DAYS_BROADCASTED = 30;

        /// <summary>削除の対象を、1つの検索ログに絞る条件</summary>
        string getScope_SearchLog(long searchLogID0)
        {
            return TABLE_NAME_ABBR + "." + COLUMN_searchLogID + "=" + searchLogID0;
        }

        /// <summary>削除の対象を、1つのタブの、全ての検索ログに絞る条件</summary>
        string getScope_Tab(long tabID0)
        {
            return TABLE_NAME_ABBR + "." + COLUMN_searchLogID + " IN (SELECT " + COLUMN_ID + " FROM " + DB_SearchLog.TABLE_NAME +
                " WHERE " + DB_SearchLog.COLUMN_tabID + "=" + tabID0 + ")";
        }

        /// <summary>
        /// 削除の対象(範囲の中の、放送が終わってから RETENTION_DAYS_BROADCASTED 日が過ぎた検索結果)の条件。
        /// 範囲は、必ず指定する(getScope_SearchLog / getScope_Tab)。範囲なしで、全ての検索ログを対象にすることはしない。
        /// </summary>
        string getCondition_OldBroadcasted(string scope0)
        {
            return "(" + scope0 + ") AND " + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_start_time + "<" +
                q(DateTime.Now.AddDays(-RETENTION_DAYS_BROADCASTED).ToString(DB_EpgEventInfo.startTimeStrFormat));
        }

        /// <summary>
        /// そのタブの、全ての検索ログで、削除の対象になる検索結果の件数
        /// </summary>
        public int countOldBroadcastedInTab(long tabID0, SqlCommand cmd0)
        {
            cmd0.CommandText = "SELECT COUNT(*) FROM " + tableName + " " + TABLE_NAME_ABBR +
                " INNER JOIN " + DB_EpgEventInfo.TABLE_NAME + " " + DB_EpgEventInfo.TABLE_NAME_ABBR +
                " ON (" + TABLE_NAME_ABBR + "." + COLUMN_epgEventInfoID + "=" + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ID + ")" +
                " WHERE " + getCondition_OldBroadcasted(getScope_Tab(tabID0));

            return (int)cmd0.ExecuteScalar();
        }

        /// <summary>
        /// そのタブの、全ての検索ログから、放送が終わって RETENTION_DAYS_BROADCASTED 日が過ぎた検索結果を、削除する。
        /// 番組情報は、録画ログなど、他のテーブルから参照されていなければ、一緒に削除する。
        /// </summary>
        /// <returns>削除した検索結果の件数</returns>
        public int deleteOldBroadcastedInTab(long tabID0, SqlCommand cmd0)
        {
            return deleteOldBroadcasted_(getScope_Tab(tabID0), cmd0);
        }

        int deleteOldBroadcasted_(string scope0, SqlCommand cmd0)
        {
            List<long> ids1 = new List<long>();
            List<long> epgIDs1 = new List<long>();
            cmd0.CommandText = "SELECT " + TABLE_NAME_ABBR + "." + COLUMN_ID + ", " + TABLE_NAME_ABBR + "." + COLUMN_epgEventInfoID +
                " FROM " + tableName + " " + TABLE_NAME_ABBR +
                " INNER JOIN " + DB_EpgEventInfo.TABLE_NAME + " " + DB_EpgEventInfo.TABLE_NAME_ABBR +
                " ON (" + TABLE_NAME_ABBR + "." + COLUMN_epgEventInfoID + "=" + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ID + ")" +
                " WHERE " + getCondition_OldBroadcasted(scope0);
            using (SqlDataReader reader1 = cmd0.ExecuteReader())
            {
                while (reader1.Read())
                {
                    ids1.Add((long)reader1[0]);
                    epgIDs1.Add((long)reader1[1]);
                }
            }
            // 件数が多くても、SQLが長くなりすぎないよう、分けて削除する
            const int chunkSize1 = 500;
            for (int i1 = 0; i1 < ids1.Count; i1 += chunkSize1)
            {
                base.delete_(ids1.Skip(i1).Take(chunkSize1).ToList(), cmd0);
                _db_EpgEventInfo.delete(epgIDs1.Skip(i1).Take(chunkSize1).ToList(), cmd0);
            }

            return ids1.Count;
        }

        public override SearchLogResultItem getItem(SqlDataReader reader0, ref int i0)
        {
            SearchLogResultItem item1 = new SearchLogResultItem()
            {
                ID = (long)reader0[i0++],
                searchLogItemID = (long)reader0[i0++],
                epgEventInfoID = (long)reader0[i0++],
                recodeStatus = (RecLogItem.RecodeStatuses)reader0[i0++],
                confirmed = (bool)reader0[i0++],
            };

            return item1;
        }

        protected override Dictionary<string, string> getFieldNameValues(SearchLogResultItem item0)
        {
            Dictionary<string, string> dict1 = new Dictionary<string, string>()
            {
                { COLUMN_searchLogID, item0.searchLogItemID.ToString() },
                { COLUMN_epgEventInfoID, item0.epgEventInfoID.ToString() },
                { COLUMN_recodeStatus, ((int)item0.recodeStatus).ToString() },
                { COLUMN_confirmed, convert2BitString(item0.confirmed) },
            };

            return dict1;
        }

        public void createTable(SqlCommand cmd0)
        {
            cmd0.CommandText = "CREATE TABLE [dbo].[" + TABLE_NAME + "](" +
                "[" + COLUMN_ID + "][bigint] IDENTITY(1,1) NOT NULL," +
                "[" + COLUMN_searchLogID + "] [bigint] NOT NULL," +
                "[" + COLUMN_epgEventInfoID + "] [bigint] NOT NULL," +
                "[" + COLUMN_recodeStatus + "] [int] NOT NULL," +
                "[" + COLUMN_confirmed + "] [bit] NOT NULL," +
                "CONSTRAINT [PK_searchLogResult] PRIMARY KEY CLUSTERED ([" + COLUMN_ID + "] ASC))";
            cmd0.ExecuteNonQuery();
            //
            base.createIndex("IX_searchLogResult_searchLogID ", new string[] { COLUMN_searchLogID }, cmd0);
            base.createIndex("IX_searchLogResult_EpgEventInfoID ", new string[] { COLUMN_epgEventInfoID }, cmd0);
        }

        #region - Property -
        #endregion

        public override string tableName
        {
            get { return TABLE_NAME; }
        }

        public string columnName_epgEventInfoID
        {
            get { return COLUMN_epgEventInfoID; }
        }

        #region - Event Handler -
        #endregion

    }
}
