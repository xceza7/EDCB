using EpgTimer.DefineClass;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace EpgTimer.Common
{
    public class DB_RecLog : DBBase<RecLogItem>, IDB_EpgEventInfo
    {

        public enum searchColumns
        {
            NONE = 0,
            /// <summary>
            /// 番組名
            /// </summary>
            title = 1,
            /// <summary>
            /// 番組情報
            /// </summary>
            content = 2,
            /// <summary>
            /// コメント
            /// </summary>
            comment = 4,
            /// <summary>
            /// 録画ファイル名
            /// </summary>
            recFilePath = 8,
            /// <summary>
            /// 
            /// </summary>
            ALL = 15
        };

        const string TABLE_NAME = "recLog";
        const string TABLE_NAME_ABBR = "rl";

        public const string COLUMN_recodeStatus = "recodeStatus",
                COLUMN_comment = "comment", COLUMN_RecFilePath = "recFilePath",
                COLUMN_epgEventInfoID = "epgEventInfoID", COLUMN_epgAllowOverWrite = "epgAllowOverWrite",
                COLUMN_lastUpdate = "lastUpdate";
        const string INDEX_NAME = "IX_Epg";

        #region - Constructor -
        #endregion

        public DB_RecLog()
        {
            db_EpgEventInfo = new DB_EpgEventInfo(this);
        }

        public DB_RecLog(string machineName0, string instanceName0)
            : this()
        {
            setSqlServerMachineName(machineName0);
            setSqlServerInstanceName(instanceName0);
        }

        #region - Method -
        #endregion

        public int delete(List<RecLogItem> items0, SqlCommand cmd0)
        {
            return base.delete_(items0, cmd0);
        }

        public int update(RecLogItem item0)
        {
            return base.update_(item0);
        }

        public int update(ICollection<RecLogItem> items0)
        {
            return base.update_(items0);
        }

        public int update(List<RecLogItem> items0, SqlCommand cmd0)
        {
            return base.update_(items0, cmd0);
        }

        public void setSqlServerMachineName(string machineName0)
        {
            machineName = machineName0;
        }

        public void setSqlServerInstanceName(string instanceName0)
        {
            instanceName = instanceName0;
        }

        public static List<string> getSearchWordList(string searchWord0)
        {
            char[] ng1 = new char[] { '「', '」', '（', '）', '(', ')' };
            foreach (var item in ng1)
            {
                searchWord0 = searchWord0.Replace(item, ' ');
            }

            List<string> searchWordList1 = new List<string>();
            foreach (var item in Regex.Split(searchWord0, "\\s+"))
            {
                if (!string.IsNullOrEmpty(item) && 1 < item.Length)
                {
                    searchWordList1.Add(item);
                }
            }

            return searchWordList1;
        }

        /// <param name="isNotRatedAfterOnly0">見た後の評価を付けていない番組だけに絞る（seach()を参照）</param>
        public List<RecLogItem> search_Like(string searchWord0, RecLogItem.RecodeStatuses recodeStatuse0, searchColumns searchColumn0 = searchColumns.title,
          int count0 = 50, EpgContentInfo epgContentInfo0 = null, bool isNotRatedAfterOnly0 = false)
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        return search_Like(cmd1, searchWord0, recodeStatuse0, searchColumn0, count0, epgContentInfo0, isNotRatedAfterOnly0);
                    }
                }
            }
            catch (Exception ex0)
            {
                System.Diagnostics.Trace.WriteLine(ex0);
            }

            return new List<RecLogItem>();
        }

        public List<RecLogItem> search_Like(SqlCommand cmd0, string searchWord0, RecLogItem.RecodeStatuses recodeStatuse0, searchColumns searchColumn0 = searchColumns.title,
            int count0 = 50, EpgContentInfo epgContentInfo0 = null, bool isNotRatedAfterOnly0 = false)
        {
            string searchWordQuery_Like1 = getSearchWordQuery_Like(searchColumn0, getSearchWordList(searchWord0));
            return seach(searchWordQuery_Like1, recodeStatuse0, count0, cmd0, epgContentInfo0, isNotRatedAfterOnly0);
        }

        public static string getSearchWordQuery_Like(searchColumns searchColumn0, List<string> searchWordList0)
        {
            StringBuilder sb1 = new StringBuilder();
            foreach (var item1 in searchWordList0)
            {
                string likeWord1 = " LIKE " + createTextValue("%" + item1 + "%");
                List<string> searchWords1 = new List<string>();
                if (searchColumn0.HasFlag(searchColumns.title))
                {
                    searchWords1.Add(DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ShortInfo_event_name + likeWord1);
                }
                if (searchColumn0.HasFlag(searchColumns.content))
                {
                    searchWords1.Add(DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ShortInfo_text_char + likeWord1);
                    searchWords1.Add(DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ExtInfo_text_char + likeWord1);
                }
                if (searchColumn0.HasFlag(searchColumns.comment))
                {
                    searchWords1.Add(TABLE_NAME_ABBR + "." + COLUMN_comment + likeWord1);
                }
                if (searchColumn0.HasFlag(searchColumns.recFilePath))
                {
                    searchWords1.Add(TABLE_NAME_ABBR + "." + COLUMN_RecFilePath + likeWord1);
                }
                StringBuilder sb2 = new StringBuilder();
                foreach (var item2 in searchWords1)
                {
                    if (0 < sb2.Length)
                    {
                        sb2.Append(" OR ");
                    }
                    sb2.Append(item2);
                }
                if (sb2.Length == 0) { continue; }  // 検索する列が選ばれていない
                //
                if (0 < sb1.Length)
                {
                    sb1.Append(" AND ");
                }
                sb1.Append("(" + sb2.ToString() + ")");
            }
            return sb1.ToString();
        }

        /// <summary>
        /// フルテキストのFREETEXTで得た結果をRegexで絞り込む
        /// </summary>
        /// <param name="searchWord0"></param>
        /// <param name="recodeStatuse0"></param>
        /// <param name="searchColumn0"></param>
        /// <param name="count0"></param>
        /// <returns></returns>
        public List<RecLogItem> search_Fulltext_Freetext_Regex(string searchWord0, RecLogItem.RecodeStatuses recodeStatuse0,
            searchColumns searchColumn0 = searchColumns.title, int count0 = 50, EpgContentInfo epgContentInfo0 = null)
        {
            List<RecLogItem> recLogItemList1 = new List<RecLogItem>();

            List<string> searchWordList1 = new List<string>() { searchWord0 };
            string searchWordQuery_Fulltext1 = getSearchWordQuery_Fulltext(searchColumn0, searchWordList1, true);

            List<RecLogItem> recLogItemList2 = new List<RecLogItem>();
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        recLogItemList2 = seach(searchWordQuery_Fulltext1, recodeStatuse0, count0, cmd1, epgContentInfo0);
                    }
                }
            }
            catch (Exception ex0)
            {
                System.Diagnostics.Trace.WriteLine(ex0);
            }

            List<string> searchWordList2 = getSearchWordList(searchWord0);
            List<Regex> searchRegexList2 = new List<Regex>();
            foreach (var item in searchWordList2)
            {
                searchRegexList2.Add(new Regex(item));
            }
            foreach (var recLogItem1 in recLogItemList2)
            {
                List<string> textList1 = new List<string>();
                if (searchColumn0.HasFlag(searchColumns.title))
                {
                    textList1.Add(recLogItem1.tvProgramTitle);
                }
                if (searchColumn0.HasFlag(searchColumns.content))
                {
                    textList1.Add(recLogItem1.tvProgramSummary);
                }
                if (searchColumn0.HasFlag(searchColumns.comment))
                {
                    textList1.Add(recLogItem1.comment);
                }
                if (searchColumn0.HasFlag(searchColumns.recFilePath))
                {
                    textList1.Add(recLogItem1.recFilePath);
                }
                foreach (var text1 in textList1)
                {
                    int matchCnt1 = 0;
                    foreach (var rgx1 in searchRegexList2)
                    {
                        if (rgx1.IsMatch(text1))
                        {
                            matchCnt1++;
                        }
                    }
                    if (matchCnt1 == searchRegexList2.Count)
                    {
                        recLogItemList1.Add(recLogItem1);
                        break;
                    }
                }
            }

            return recLogItemList1;
        }

        public List<RecLogItem> search_Fulltext(SqlCommand cmd0, string searchWord0, RecLogItem.RecodeStatuses recodeStatuse0,
         searchColumns searchColumn0 = searchColumns.title, int count0 = 50, EpgContentInfo epgContentInfo0 = null, bool isFreetext0 = false,
         bool isNotRatedAfterOnly0 = false)
        {
            List<string> searchWordList1;
            if (isFreetext0)
            {
                searchWordList1 = new List<string>() { searchWord0 };
            }
            else
            {
                searchWordList1 = getSearchWordList(searchWord0);
            }
            string searchWordQuery_Fulltext1 = getSearchWordQuery_Fulltext(searchColumn0, searchWordList1, isFreetext0);
            return seach(searchWordQuery_Fulltext1, recodeStatuse0, count0, cmd0, epgContentInfo0, isNotRatedAfterOnly0);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="searchWord0"></param>
        /// <param name="searchColumn0">複数選択可</param>
        /// <param name="count0"></param>
        /// <param name="isNotRatedAfterOnly0">見た後の評価を付けていない番組だけに絞る（seach()を参照）</param>
        /// <returns>新しいもの順</returns>
        public List<RecLogItem> search_Fulltext(string searchWord0, RecLogItem.RecodeStatuses recodeStatuse0,
            searchColumns searchColumn0 = searchColumns.title, int count0 = 50, EpgContentInfo epgContentInfo0 = null, bool isFreetext0 = false,
            bool isNotRatedAfterOnly0 = false)
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        return search_Fulltext(cmd1, searchWord0, recodeStatuse0, searchColumn0, count0, epgContentInfo0, isFreetext0, isNotRatedAfterOnly0);
                    }
                }
            }
            catch (Exception ex0)
            {
                System.Diagnostics.Trace.WriteLine(ex0);
            }

            return new List<RecLogItem>();
        }

        public static string getSearchWordQuery_Fulltext(searchColumns searchColumn0, List<string> searchWordList0, bool isFreetext0)
        {
            if (searchWordList0.Count == 0) { return null; }
            //
            string freetextOrContains1 = "CONTAINS";
            if (isFreetext0)
            {
                freetextOrContains1 = "FREETEXT";
            }
            // フルテキスト・サーチでエラーになる文字を削除（空白文字に置換え）
            char[] removeChars1 = new char[] { '!', '(', ')', ',' };
            StringBuilder sb1 = new StringBuilder();
            foreach (var item in searchWordList0)
            {
                string word1 = item;
                foreach (var c1 in removeChars1)
                {
                    word1 = word1.Replace(c1, ' ');
                }
                if (0 < sb1.Length)
                {
                    sb1.Append(" AND ");
                }
                sb1.Append('"' + word1 + '"');
            }
            string searchWord2 = createTextValue(sb1.ToString());
            StringBuilder query1 = new StringBuilder();
            {
                List<string> columList1 = new List<string>();
                if (searchColumn0.HasFlag(searchColumns.title))
                {
                    columList1.Add(DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ShortInfo_event_name);
                }
                if (searchColumn0.HasFlag(searchColumns.content))
                {
                    columList1.Add(DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ShortInfo_text_char);
                    columList1.Add(DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ExtInfo_text_char);
                }
                if (0 < columList1.Count)
                {
                    StringBuilder sb_Colum1 = new StringBuilder();
                    foreach (var item in columList1)
                    {
                        if (0 < sb_Colum1.Length)
                        {
                            sb_Colum1.Append(", ");
                        }
                        sb_Colum1.Append(item);
                    }
                    query1.Append(freetextOrContains1 + "((" + sb_Colum1.ToString() + "), " + searchWord2 + ")");
                }
            }
            {
                List<string> columList_RecLog1 = new List<string>();
                if (searchColumn0.HasFlag(searchColumns.comment))
                {
                    columList_RecLog1.Add(TABLE_NAME_ABBR + "." + COLUMN_comment);
                }
                if (searchColumn0.HasFlag(searchColumns.recFilePath))
                {
                    columList_RecLog1.Add(TABLE_NAME_ABBR + "." + COLUMN_RecFilePath);
                }
                if (0 < columList_RecLog1.Count)
                {
                    StringBuilder sb_Colum_RecLog1 = new StringBuilder();
                    foreach (var item in columList_RecLog1)
                    {
                        if (0 < sb_Colum_RecLog1.Length)
                        {
                            sb_Colum_RecLog1.Append(", ");
                        }
                        sb_Colum_RecLog1.Append(item);
                    }
                    if (0 < query1.Length)
                    {
                        query1.Append(" OR ");
                    }
                    query1.Append(freetextOrContains1 + "((" + sb_Colum_RecLog1.ToString() + "), " + searchWord2 + ")");
                }
            }

            return query1.ToString();
        }

        /// <param name="isNotRatedAfterOnly0">
        /// 見た後の評価を付けていない番組だけに絞る。見ることができる番組（録画完了・録画異常・視聴済み）だけを対象にする
        /// </param>
        List<RecLogItem> seach(string searchWordQuery0, RecLogItem.RecodeStatuses recodeStatuse0, int count0, SqlCommand cmd0, EpgContentInfo epgContentInfo0,
            bool isNotRatedAfterOnly0 = false)
        {
            List<RecLogItem> itemList1 = new List<RecLogItem>();
            if (isNotRatedAfterOnly0)
            {
                recodeStatuse0 &= RecLogItem.RecodeStatuses.録画完了 | RecLogItem.RecodeStatuses.録画異常 | RecLogItem.RecodeStatuses.視聴済み;
            }
            if (recodeStatuse0 == RecLogItem.RecodeStatuses.NONE) { return itemList1; }
            //
            StringBuilder query1 = new StringBuilder();
            query1.Append("SELECT");
            // ジャンルの絞り込みはSQLの後で行うため、絞り込みがある場合はTOPで先に件数を切らない。
            // （先に切ると、最新の1件がジャンル違いの時に、ジャンルが一致する古い録画を見逃す）
            if (0 < count0 && epgContentInfo0 == null)
            {
                query1.Append(" TOP " + count0);
            }
            query1.Append(" * FROM " + tableName + " " + TABLE_NAME_ABBR + " INNER JOIN " + DB_EpgEventInfo.TABLE_NAME + " " + DB_EpgEventInfo.TABLE_NAME_ABBR +
                " ON (" + TABLE_NAME_ABBR + "." + COLUMN_epgEventInfoID + "=" + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ID + ")");
            StringBuilder where1 = new StringBuilder();
            where1.Append(getRecodeStatusQuery(recodeStatuse0));
            if (!string.IsNullOrEmpty(searchWordQuery0))
            {
                if (0 < where1.Length)
                {
                    where1.Append(" AND ");
                }
                where1.Append("(" + searchWordQuery0 + ")");
            }
            if (isNotRatedAfterOnly0)
            {
                // TOPで件数を切る前に絞る。状態の条件は、必ず有る（上で絞っているので、ALLにはならない）
                where1.Append(" AND " + DB_ProgramRating.getQuery_NotRatedAfter(DB_EpgEventInfo.TABLE_NAME_ABBR));
            }
            if (0 < where1.Length)
            {
                query1.Append(" WHERE " + where1.ToString());
            }
            query1.Append(" ORDER BY " + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_start_time + " DESC");
            cmd0.CommandText = query1.ToString();
            using (SqlDataReader reader1 = cmd0.ExecuteReader())
            {
                while (reader1.Read())
                {
                    int i1 = 0;
                    RecLogItem recLogItem1 = getItem(reader1, ref i1);
                    recLogItem1.epgEventInfoR = db_EpgEventInfo.getItem(reader1, ref i1);
                    if (epgContentInfo0 != null && !isGenreMatch(epgContentInfo0, recLogItem1.epgEventInfoR.ContentInfo))
                    {
                        recLogItem1 = null;
                    }
                    if (recLogItem1 != null)
                    {
                        itemList1.Add(recLogItem1);
                        if (0 < count0 && count0 <= itemList1.Count)
                        {
                            break;  // 指定件数に達したので、残りは読まない
                        }
                    }
                }
            }

            //if (itemList1.Count == 0) {
            //    Console.WriteLine(query1);
            //}

            return itemList1;
        }

        /// <summary>
        /// 検索に合う録画ログを全て、IDと放送日時だけで、新しい順に返す。
        /// 番組情報の大きい列は読まないので、件数が多くても速い。表示する分だけを、getItems()で読む
        /// </summary>
        /// <param name="searchWordQuery0">getSearchWordQuery_Like()などで作った条件。空なら全件</param>
        /// <param name="epgContentInfo0">指定すると、ジャンルが一致するものに絞る</param>
        public List<KeyValuePair<long, DateTime>> searchIDs(string searchWordQuery0, EpgContentInfo epgContentInfo0)
        {
            List<KeyValuePair<long, DateTime>> ids1 = new List<KeyValuePair<long, DateTime>>();
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        cmd1.CommandText = "SELECT " + TABLE_NAME_ABBR + "." + COLUMN_ID + ", " +
                            DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_start_time + ", " +
                            DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ContentInfo +
                            " FROM " + tableName + " " + TABLE_NAME_ABBR + " INNER JOIN " + DB_EpgEventInfo.TABLE_NAME + " " + DB_EpgEventInfo.TABLE_NAME_ABBR +
                            " ON (" + TABLE_NAME_ABBR + "." + COLUMN_epgEventInfoID + "=" + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ID + ")" +
                            (string.IsNullOrEmpty(searchWordQuery0) ? null : " WHERE " + searchWordQuery0) +
                            " ORDER BY " + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_start_time + " DESC";
                        using (SqlDataReader reader1 = cmd1.ExecuteReader())
                        {
                            while (reader1.Read())
                            {
                                int i1 = 0;
                                long id1 = (long)reader1[i1++];
                                DateTime startTime1 = (DateTime)reader1[i1++];
                                EpgContentInfo genre1 = new EpgContentInfo() { nibbleList = DB_EpgEventInfo.getEpgContentData(reader1, ref i1) };
                                if (epgContentInfo0 != null && !isGenreMatch(epgContentInfo0, genre1)) { continue; }
                                ids1.Add(new KeyValuePair<long, DateTime>(id1, startTime1));
                            }
                        }
                    }
                }
            }
            catch (Exception ex0)
            {
                System.Diagnostics.Trace.WriteLine(ex0);
            }

            return ids1;
        }

        /// <summary>
        /// ジャンル(大分類)が1つでも一致するか。録画ログ側にジャンル情報が無い時は一致とみなす。
        /// CS用のジャンルは、「スポーツ(CS)」「洋画(CS)」などを大分類とする。「中断情報」などの付属情報は、ジャンルではないので比べない。
        /// Tools/EdcbLogMcp の Genre.IsMatch も、同じ規則にすること
        /// </summary>
        /// <param name="query0">検索する番組のジャンル</param>
        /// <param name="target0">録画ログ側のジャンル</param>
        public static bool isGenreMatch(EpgContentInfo query0, EpgContentInfo target0)
        {
            foreach (EpgContentData ecd1 in query0.nibbleList)
            {
                if (ecd1.IsAttributeInfo) { continue; }
                //
                uint category1 = ecd1.CategoryKey;
                bool isTargetEmpty1 = true;     // ジャンル情報が無い
                foreach (EpgContentData ecd2 in target0.nibbleList)
                {
                    if (ecd2.IsAttributeInfo) { continue; }
                    //
                    isTargetEmpty1 = false;
                    if (ecd2.CategoryKey == category1) { return true; }
                }
                if (isTargetEmpty1) { return true; }
            }
            return false;
        }

        /// <summary>
        /// 録画ログの全件を、タイトル比較用の情報にして新しい順に返す
        /// </summary>
        /// <returns>読めなかったらnull</returns>
        public List<TitleIndexEntry> loadTitleIndex()
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        return loadTitleIndex(cmd1);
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
        /// 録画ログの全件を、タイトル比較用の情報にして新しい順に返す。
        /// 番組情報の詳細（ExtInfo）など大きい列は読まないので、件数が多くても速く、メモリも少なくて済む。
        /// </summary>
        public List<TitleIndexEntry> loadTitleIndex(SqlCommand cmd0)
        {
            List<TitleIndexEntry> index1 = new List<TitleIndexEntry>();
            cmd0.CommandText = "SELECT " + TABLE_NAME_ABBR + "." + COLUMN_ID + ", " + TABLE_NAME_ABBR + "." + COLUMN_recodeStatus + ", " +
                DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ShortInfo_event_name + ", " +
                DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ShortInfo_text_char + ", " +
                DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_start_time + ", " +
                DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ContentInfo + ", " +
                DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_original_network_id + ", " +
                DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_transport_stream_id + ", " +
                DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_service_id + ", " +
                DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_event_id +
                " FROM " + tableName + " " + TABLE_NAME_ABBR + " INNER JOIN " + DB_EpgEventInfo.TABLE_NAME + " " + DB_EpgEventInfo.TABLE_NAME_ABBR +
                " ON (" + TABLE_NAME_ABBR + "." + COLUMN_epgEventInfoID + "=" + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ID + ")" +
                " ORDER BY " + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_start_time + " DESC";
            using (SqlDataReader reader1 = cmd0.ExecuteReader())
            {
                while (reader1.Read())
                {
                    int i1 = 0;
                    TitleIndexEntry entry1 = new TitleIndexEntry();
                    entry1.ID = (long)reader1[i1++];
                    entry1.Status = (RecLogItem.RecodeStatuses)reader1[i1++];
                    entry1.Title = (string)reader1[i1++];
                    entry1.Key = TitleMatcher.Parse(entry1.Title);
                    entry1.Description = (string)reader1[i1++];
                    entry1.StartTime = (DateTime)reader1[i1++];
                    entry1.Genre = new EpgContentInfo() { nibbleList = DB_EpgEventInfo.getEpgContentData(reader1, ref i1) };
                    entry1.ProgramKey = CommonManager.Create64PgKey((ushort)(int)reader1[i1++], (ushort)(int)reader1[i1++], (ushort)(int)reader1[i1++], (ushort)(int)reader1[i1++]);
                    index1.Add(entry1);
                }
            }
            return index1;
        }

        /// <summary>
        /// タイトルの表記ゆれを吸収して、同じ番組とみなせる録画ログを全て探す（新しい順）。
        /// </summary>
        /// <param name="title0">番組のタイトル（加工していないもの）</param>
        /// <param name="description0">番組の説明。番組名が書き換えられた再放送を見つけるために使う。無ければnull</param>
        /// <param name="epgContentInfo0">指定すると、ジャンルが一致するものに絞る</param>
        /// <param name="possibleItems0">同じ番組とはみなせないが、番組名が似ている録画（似ている順）。別の回のこともある</param>
        public List<TitleIndexEntry> searchSimilarTitle(string title0, string description0, EpgContentInfo epgContentInfo0, out List<RecLogItem> possibleItems0)
        {
            possibleItems0 = new List<RecLogItem>();
            try
            {
                TitleKey key1 = TitleMatcher.Parse(title0);
                if (!key1.IsComparable) { return new List<TitleIndexEntry>(); }
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        List<TitleIndexEntry> same1, possible1;
                        TitleMatcher.FindForList(key1, description0, epgContentInfo0, loadTitleIndex(cmd1), 0, out same1, out possible1);
                        possibleItems0 = getItems(possible1.Select(x1 => x1.ID).ToList(), cmd1);
                        return same1;
                    }
                }
            }
            catch (Exception ex0)
            {
                System.Diagnostics.Trace.WriteLine(ex0);
            }

            return new List<TitleIndexEntry>();
        }

        /// <summary>
        /// 録画ログのIDから、番組情報付きの録画ログを、指定した順に取得する
        /// </summary>
        /// <returns>読めなかった時は空</returns>
        public List<RecLogItem> getItems(List<long> ids0)
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        return getItems(ids0, cmd1);
                    }
                }
            }
            catch (Exception ex0)
            {
                System.Diagnostics.Trace.WriteLine(ex0);
            }

            return new List<RecLogItem>();
        }

        List<RecLogItem> getItems(List<long> ids0, SqlCommand cmd0)
        {
            const int count1 = 1000;    // INに並べるIDが多すぎると、SQLServerのエラーになる
            Dictionary<long, RecLogItem> items1 = new Dictionary<long, RecLogItem>();
            for (int i1 = 0; i1 < ids0.Count; i1 += count1)
            {
                foreach (RecLogItem item1 in getItemsByID(ids0.Skip(i1).Take(count1), cmd0)) { items1[item1.ID] = item1; }
            }
            return ids0.Where(x1 => items1.ContainsKey(x1)).Select(x1 => items1[x1]).ToList();
        }

        List<RecLogItem> getItemsByID(IEnumerable<long> ids0, SqlCommand cmd0)
        {
            List<RecLogItem> itemList1 = new List<RecLogItem>();
            cmd0.CommandText = "SELECT * FROM " + tableName + " " + TABLE_NAME_ABBR + " INNER JOIN " + DB_EpgEventInfo.TABLE_NAME + " " + DB_EpgEventInfo.TABLE_NAME_ABBR +
                " ON (" + TABLE_NAME_ABBR + "." + COLUMN_epgEventInfoID + "=" + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ID + ")" +
                " WHERE " + TABLE_NAME_ABBR + "." + COLUMN_ID + " IN (" + string.Join(",", ids0) + ")";
            using (SqlDataReader reader1 = cmd0.ExecuteReader())
            {
                while (reader1.Read())
                {
                    int i1 = 0;
                    RecLogItem recLogItem1 = getItem(reader1, ref i1);
                    recLogItem1.epgEventInfoR = db_EpgEventInfo.getItem(reader1, ref i1);
                    itemList1.Add(recLogItem1);
                }
            }
            return itemList1;
        }

        string getRecodeStatusQuery(RecLogItem.RecodeStatuses recodeStatuse0, string tableNameAbbr0 = TABLE_NAME_ABBR)
        {
            if (recodeStatuse0 == RecLogItem.RecodeStatuses.ALL) { return null; }

            StringBuilder sb1 = new StringBuilder();
            string tableNameAbbr1 = null;
            if (!string.IsNullOrEmpty(tableNameAbbr0))
            {
                tableNameAbbr1 = tableNameAbbr0 + ".";
            }
            if (127 < (int)RecLogItem.RecodeStatuses.ALL)
            {
                throw new NotImplementedException("RecLogItem.RecodeStatuses Item");
            }
            foreach (var item1 in new RecLogItem.RecodeStatuses[] {
                RecLogItem.RecodeStatuses.予約済み,
                RecLogItem.RecodeStatuses.視聴済み,
                RecLogItem.RecodeStatuses.録画完了,
                RecLogItem.RecodeStatuses.録画異常,
                RecLogItem.RecodeStatuses.無効登録,
                RecLogItem.RecodeStatuses.放送中止,
                RecLogItem.RecodeStatuses.不明 })
            {
                if (recodeStatuse0.HasFlag(item1))
                {
                    if (0 < sb1.Length)
                    {
                        sb1.Append(" OR ");
                    }

                    sb1.Append(tableNameAbbr1 + COLUMN_recodeStatus + "=" + (int)item1);
                }
            }

            return "(" + sb1.ToString() + ")";
        }

        public override RecLogItem getItem(SqlDataReader reader0, ref int i0)
        {
            RecLogItem recLogItem1 = new RecLogItem();
            recLogItem1.ID = (long)reader0[i0++];
            recLogItem1.recodeStatus = (RecLogItem.RecodeStatuses)reader0[i0++];
            recLogItem1.recFilePath = (string)reader0[i0++];
            recLogItem1.comment = (string)reader0[i0++];
            recLogItem1.epgEventInfoID = (long)reader0[i0++];
            recLogItem1.epgAllowOverWrite = (bool)reader0[i0++];
            recLogItem1.lastUpdate = (DateTime)reader0[i0++];

            return recLogItem1;
        }

        public RecLogItem exists(EpgEventInfo epg0)
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        return exists(epg0, cmd1);
                    }
                }
            }
            catch (Exception ex0)
            {
                System.Diagnostics.Trace.WriteLine(ex0);
            }

            return null;
        }

        public RecLogItem exists(EpgEventInfo epg0, SqlCommand cmd0)
        {
            List<RecLogItem> recLogItems1 = exists(new List<EpgEventInfo>() { epg0 }, cmd0);
            if (0 < recLogItems1.Count)
            {
                return recLogItems1[0];
            }
            else
            {
                return null;
            }
        }

        public List<RecLogItem> exists(List<EpgEventInfo> epgList0, SqlCommand cmd0)
        {
            List<RecLogItem> recLogItems1 = new List<RecLogItem>();
            if (epgList0.Count == 0) { return recLogItems1; }

            StringBuilder sb1 = new StringBuilder();
            foreach (var epg1 in epgList0)
            {
                if (0 < sb1.Length)
                {
                    sb1.Append(" OR ");
                }
                sb1.Append(getQuery_EpgKey(epg1));
            }
            cmd0.CommandText = "SELECT  * FROM " + tableName + " " + TABLE_NAME_ABBR +
                " INNER JOIN " + DB_EpgEventInfo.TABLE_NAME + " " + DB_EpgEventInfo.TABLE_NAME_ABBR +
                " ON (" + TABLE_NAME_ABBR + "." + COLUMN_epgEventInfoID + "=" + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ID + ")" +
                " WHERE " + sb1.ToString();
            using (SqlDataReader reader1 = cmd0.ExecuteReader())
            {
                while (reader1.Read())
                {
                    int i1 = 0;
                    RecLogItem recLogItem1 = getItem(reader1, ref i1);
                    recLogItem1.epgEventInfoR = db_EpgEventInfo.getItem(reader1, ref i1);
                    recLogItems1.Add(recLogItem1);
                }
            }

            return recLogItems1;
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="reserveData0"></param>
        /// <returns></returns>
        public RecLogItem exists(ReserveData reserveData0)
        {
            return exists(null, reserveData0.OriginalNetworkID, reserveData0.TransportStreamID, reserveData0.ServiceID, reserveData0.EventID, reserveData0.StartTime);
        }

        public RecLogItem exists(RecFileInfo recFileInfo0)
        {
            return exists(null, recFileInfo0.OriginalNetworkID, recFileInfo0.TransportStreamID, recFileInfo0.ServiceID, recFileInfo0.EventID, recFileInfo0.StartTime);
        }

        RecLogItem exists(RecFileInfo recFileInfo0, SqlCommand cmd0)
        {
            return exists(null, recFileInfo0.OriginalNetworkID, recFileInfo0.TransportStreamID, recFileInfo0.ServiceID, recFileInfo0.EventID, recFileInfo0.StartTime, cmd0);
        }

        static string getQuery_EpgKey(EpgEventInfo epg0)
        {
            return "(" + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_original_network_id + "=" + epg0.original_network_id +
                " AND " + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_transport_stream_id + "=" + epg0.transport_stream_id +
                " AND " + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_service_id + "=" + epg0.service_id +
                " AND " + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_event_id + "=" + epg0.event_id +
                " AND " + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_start_time + "=" + q(epg0.start_time.ToString(DB_EpgEventInfo.startTimeStrFormat))
                + ")";
        }

        public RecLogItem exists(RecLogItem.RecodeStatuses recodeStatuse0, ushort original_network_id0, ushort transport_stream_id0, ushort service_id0, ushort event_id0, DateTime startTime0)
        {
            return exists(getRecodeStatusQuery(recodeStatuse0), original_network_id0, transport_stream_id0, service_id0, event_id0, startTime0);
        }

        RecLogItem exists(string recodeStatusQuery0, ushort original_network_id0, ushort transport_stream_id0, ushort service_id0, ushort event_id0, DateTime startTime0)
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        return exists(recodeStatusQuery0, original_network_id0, transport_stream_id0, service_id0, event_id0, startTime0, cmd1);
                    }
                }
            }
            catch (Exception ex0)
            {
                System.Diagnostics.Trace.WriteLine(ex0);
            }

            return null;
        }

        RecLogItem exists(string recodeStatusQuery0, ushort original_network_id0, ushort transport_stream_id0, ushort service_id0, ushort event_id0, DateTime startTime0, SqlCommand cmd0)
        {
            RecLogItem recLogItem1 = null;
            StringBuilder query1 = new StringBuilder();
            query1.Append("SELECT TOP 1 * FROM " + tableName + " " + TABLE_NAME_ABBR +
                " INNER JOIN " + DB_EpgEventInfo.TABLE_NAME + " " + DB_EpgEventInfo.TABLE_NAME_ABBR +
                " ON (" + TABLE_NAME_ABBR + "." + COLUMN_epgEventInfoID + "=" + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ID + ")" +
                " WHERE ");
            if (!string.IsNullOrEmpty(recodeStatusQuery0))
            {
                query1.Append(recodeStatusQuery0 + " AND ");
            }
            query1.Append(DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_original_network_id + "=" + original_network_id0 + " AND " + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_transport_stream_id + "=" + transport_stream_id0 +
                " AND " + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_service_id + "=" + service_id0 +
                " AND " + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_event_id + "=" + event_id0 +
                " AND " + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_start_time + "=" + q(startTime0.ToString(DB_EpgEventInfo.startTimeStrFormat)));
            cmd0.CommandText = query1.ToString();
            using (SqlDataReader reader1 = cmd0.ExecuteReader())
            {
                while (reader1.Read())
                {
                    int i1 = 0;
                    recLogItem1 = getItem(reader1, ref i1);
                    recLogItem1.epgEventInfoR = db_EpgEventInfo.getItem(reader1, ref i1);
                }
            }

            return recLogItem1;
        }

        List<RecLogItem> select(string where0)
        {
            List<RecLogItem> recLogItems1 = new List<RecLogItem>();
            StringBuilder query1 = new StringBuilder();
            query1.Append("SELECT  * FROM " + TABLE_NAME + " " + TABLE_NAME_ABBR +
                " INNER JOIN " + DB_EpgEventInfo.TABLE_NAME + " " + DB_EpgEventInfo.TABLE_NAME_ABBR +
                " ON (" + TABLE_NAME_ABBR + "." + COLUMN_epgEventInfoID + "=" + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ID + ")" +
                " WHERE " + where0);
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = new SqlCommand(query1.ToString(), sqlConn1))
                    using (SqlDataReader reader1 = cmd1.ExecuteReader())
                    {
                        while (reader1.Read())
                        {
                            int i1 = 0;
                            RecLogItem recLogItem1 = getItem(reader1, ref i1);
                            recLogItem1.epgEventInfoR = db_EpgEventInfo.getItem(reader1, ref i1);
                            recLogItems1.Add(recLogItem1);
                        }
                    }
                }
            }
            catch (Exception ex0)
            {
                System.Diagnostics.Trace.WriteLine(ex0);
            }

            return recLogItems1;
        }

        public List<RecLogItem> select_Reserved()
        {
            string where1 = TABLE_NAME_ABBR + "." + COLUMN_recodeStatus + "=" + (int)RecLogItem.RecodeStatuses.予約済み;
            List<RecLogItem> recLogItemList1 = select(where1);

            return recLogItemList1;
        }

        /// <summary>
        /// 更新されなかった予約アイテムを取得
        /// </summary>
        /// <param name="lastUpdate0">予約リスト更新時刻</param>
        /// <returns></returns>
        public List<RecLogItem> select_Reserved_NotUpdated(DateTime lastUpdate0)
        {
            RecLogItem.RecodeStatuses recodeStatus1 = RecLogItem.RecodeStatuses.予約済み | RecLogItem.RecodeStatuses.無効登録;
            string where1 = getRecodeStatusQuery(recodeStatus1) +
                " AND " + TABLE_NAME_ABBR + "." + COLUMN_lastUpdate + "<" + q(lastUpdate0.ToString(DB_EpgEventInfo.timeStampStrFormat));
            List<RecLogItem> recLogItemList1 = select(where1);

            return recLogItemList1;
        }

        /// <summary>
        /// 番組情報(EpgEventInfo)が無くなった「予約済み」「無効登録」の行を削除する。
        /// このような行は、どの番組の予約か分からず、予約リストとも照合できない
        /// （照合は番組情報のキーで行う）ので、select_Reserved_NotUpdatedでも拾えず、残り続ける。
        /// 「録画完了」などの、録画の記録は削除しない。
        /// </summary>
        /// <returns>削除した件数</returns>
        public int deleteReservedWithoutEpg()
        {
            int res1 = 0;
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        cmd1.CommandText = "DELETE FROM " + TABLE_NAME +
                            " WHERE " + getRecodeStatusQuery(RecLogItem.RecodeStatuses.予約済み | RecLogItem.RecodeStatuses.無効登録, null) +
                            " AND NOT EXISTS (SELECT 1 FROM " + DB_EpgEventInfo.TABLE_NAME + " " + DB_EpgEventInfo.TABLE_NAME_ABBR +
                            " WHERE " + DB_EpgEventInfo.TABLE_NAME_ABBR + "." + DB_EpgEventInfo.COLUMN_ID + "=" + TABLE_NAME + "." + COLUMN_epgEventInfoID + ")";
                        res1 = cmd1.ExecuteNonQuery();
                    }
                }
            }
            catch (Exception ex0)
            {
                System.Diagnostics.Trace.WriteLine(ex0);
            }

            return res1;
        }

        public int insert(IEnumerable<RecFileInfo> recFileInfoes0, DateTime lastUpdate0)
        {
            int count1 = 0;
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        foreach (RecFileInfo rfi1 in recFileInfoes0)
                        {
                            if (exists(rfi1, cmd1) == null)
                            {
                                insert(rfi1, lastUpdate0, cmd1);
                                count1++;
                            }
                        }
                    }
                }
            }
            catch (Exception ex0)
            {
                System.Diagnostics.Trace.WriteLine(ex0);
            }

            return count1;
        }

        public RecLogItem insert(RecFileInfo recFileInfo0, DateTime lastUpdate0)
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        return insert(recFileInfo0, lastUpdate0, cmd1);
                    }
                }
            }
            catch (Exception ex0)
            {
                System.Diagnostics.Trace.WriteLine(ex0);
            }

            return null;
        }

        RecLogItem insert(RecFileInfo recFileInfo0, DateTime lastUpdate0, SqlCommand cmd0)
        {
            EpgEventInfoR epgEventInfoR1 = new EpgEventInfoR(recFileInfo0, lastUpdate0);
            RecLogItem recLogItem1 = new RecLogItem()
            {
                lastUpdate = lastUpdate0,
                recFilePath = recFileInfo0.RecFilePath,
                epgEventInfoR = epgEventInfoR1
            };
            if ((RecEndStatus)recFileInfo0.RecStatus == RecEndStatus.NORMAL)
            {
                recLogItem1.recodeStatus = RecLogItem.RecodeStatuses.録画完了;
            }
            else
            {
                recLogItem1.recodeStatus = RecLogItem.RecodeStatuses.録画異常;
            }
            insert(recLogItem1, cmd0);

            return recLogItem1;
        }

        public void insert(List<RecLogItem> items0, SqlCommand cmd0)
        {
            foreach (var item in items0)
            {
                insert(item, cmd0);
            }
        }

        public long insert(RecLogItem item0, SqlCommand cmd0)
        {
            item0.epgEventInfoID = db_EpgEventInfo.insert(item0.epgEventInfoR, cmd0);

            return base.insert_(item0, cmd0);
        }

        public long insert(RecLogItem item0)
        {
            item0.epgEventInfoID = db_EpgEventInfo.insert(item0.epgEventInfoR);

            return base.insert_(item0);
        }

        /// <summary>
        /// 「録画完了」の録画ログを「視聴済み」にする。
        /// 一覧を表示した後に他のPCで変わった内容（コメントなど）を戻さないよう、状態の列だけを変える
        /// </summary>
        /// <returns>変えた件数。失敗したら-1</returns>
        public int updateRecorded2Viewed(ICollection<long> ids0)
        {
            if (ids0.Count == 0) { return 0; }
            //
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        cmd1.CommandText = "UPDATE " + tableName + " SET " + COLUMN_recodeStatus + "=" + (int)RecLogItem.RecodeStatuses.視聴済み +
                            " WHERE " + COLUMN_recodeStatus + "=" + (int)RecLogItem.RecodeStatuses.録画完了 +
                            " AND " + COLUMN_ID + " IN (" + string.Join(",", ids0) + ")";
                        return cmd1.ExecuteNonQuery();
                    }
                }
            }
            catch (Exception ex0)
            {
                System.Diagnostics.Trace.WriteLine(ex0);
            }

            return -1;
        }

        public void updateEpg(EpgEventInfoR item0)
        {
            db_EpgEventInfo.update(item0);
        }

        public int edit(RecLogItem item0)
        {
            db_EpgEventInfo.update(item0.epgEventInfoR);

            return base.update_(item0);
        }

        /// <summary>
        /// epgEventInfoも削除する
        /// </summary>
        /// <param name="items0"></param>
        /// <returns></returns>
        public int delete(IEnumerable<RecLogItem> items0)
        {
            int res1 = 0;
            if (items0.Count() == 0) { return 0; }
            //
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        res1 = base.delete_(
                                        items0.Select(x => x.ID), cmd1);
                        db_EpgEventInfo.delete(
                                        items0.Select(x => x.epgEventInfoID), cmd1);
                    }
                }
            }
            catch (Exception ex0)
            {
                System.Diagnostics.Trace.WriteLine(ex0);
            }

            return res1;
        }

        protected override Dictionary<string, string> getFieldNameValues(RecLogItem item0)
        {
            Dictionary<string, string> dict1 = new Dictionary<string, string>();
            dict1.Add(COLUMN_lastUpdate, q(item0.lastUpdate.ToString(DB_EpgEventInfo.timeStampStrFormat)));
            dict1.Add(COLUMN_recodeStatus, ((int)item0.recodeStatus).ToString());
            dict1.Add(COLUMN_comment, createTextValue(item0.comment));
            dict1.Add(COLUMN_RecFilePath, createTextValue(item0.recFilePath));
            dict1.Add(COLUMN_epgEventInfoID, item0.epgEventInfoID.ToString());
            dict1.Add(COLUMN_epgAllowOverWrite, (item0.epgAllowOverWrite ? 1 : 0).ToString());

            return dict1;
        }

        /// <summary>
        /// create RecLog Table and EpgEventInfo Table.
        /// </summary>
        public void createTable_RecLog_EpgEventInfo()
        {
            createTable();
            db_EpgEventInfo.createTable();
            createIndex();
        }

        void createTable()
        {

            string query1 = "CREATE TABLE [dbo].[" + TABLE_NAME + "](" +
                "[" + COLUMN_ID + "] [bigint] IDENTITY(1,1) NOT NULL," +
                "[" + COLUMN_recodeStatus + "] [int] NOT NULL," +
                "[" + COLUMN_RecFilePath + "] [nvarchar](260) NOT NULL," +
                "[" + COLUMN_comment + "] [nvarchar](max) NOT NULL," +
                "[" + COLUMN_epgEventInfoID + "] [bigint] NOT NULL," +
                "[" + COLUMN_epgAllowOverWrite + "] [bit] NOT NULL," +
                "[" + COLUMN_lastUpdate + "] [datetime] NOT NULL," +
                "CONSTRAINT [PK_RecLog] PRIMARY KEY CLUSTERED " +
                "([" + COLUMN_ID + "] ASC))";

            string query2 = "CREATE FULLTEXT INDEX ON " + TABLE_NAME + "(" +
                COLUMN_RecFilePath + " Language 1041," +
                COLUMN_comment + " Language 1041" +
                ") KEY INDEX PK_RecLog ON " + FULLTEXTCATALOG + ";";

            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = new SqlCommand(query1, sqlConn1))
                    {
                        cmd1.ExecuteNonQuery();
                    }
                    using (SqlCommand cmd1 = new SqlCommand(query2, sqlConn1))
                    {
                        cmd1.ExecuteNonQuery();
                    }
                }
            }
            catch (Exception ex0)
            {
                System.Diagnostics.Trace.WriteLine(ex0);
            }
        }

        public void createIndex()
        {
            string query1 = "IF NOT EXISTS (SELECT name FROM sys.indexes WHERE name = N'" + INDEX_NAME + "')" +
                " CREATE INDEX " + INDEX_NAME + " ON [dbo].[" + TABLE_NAME + "](" + COLUMN_epgEventInfoID + ")";
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = new SqlCommand(query1, sqlConn1))
                    {
                        cmd1.ExecuteNonQuery();
                    }
                }
            }
            catch (Exception ex0)
            {
                System.Diagnostics.Trace.WriteLine(ex0);
            }
        }

        #region - Property -
        #endregion

        public override string tableName
        {
            get { return TABLE_NAME; }
        }

        public DB_EpgEventInfo db_EpgEventInfo { get; private set; }

        public string columnName_epgEventInfoID
        {
            get { return COLUMN_epgEventInfoID; }
        }

        #region - Event Handler -
        #endregion

    }

}
