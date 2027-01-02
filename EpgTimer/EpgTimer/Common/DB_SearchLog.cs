using EpgTimer.DefineClass;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data.SqlClient;
using System.Linq;

namespace EpgTimer.Common
{
    /// <summary>
    /// 
    /// </summary>
    public class DB_SearchLog : DBBase<SearchLogItem>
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
            /// 
            /// </summary>
            ALL = 3
        };

        public const string TABLE_NAME = "searchLog";
        const string TABLE_NAME_ABBR = "sl";

        public const int NAME_MAXLENGTH = 100;
        public const string COLUMN_lastUpdate = "lastUpdate", COLUMN_name = "name",
            COLUMN_EpgSearchKeyInfoID = "EpgSearchKeyInfoID", COLUMN_tabID = "tabID",
            COLUMN_listOrder = "listOrder";
        DB_EpgSearchKeyInfo _db_EpgSearchKeyInfo = new DB_EpgSearchKeyInfo();
        DB_SearchLogResult _db_SearchLogResult;
        DB_RecLog _db_RecLog = new DB_RecLog();
        DB_EpgEventInfo _db_EpgEventInfo;
        DB_SearchLogNotWord _db_NotWord = new DB_SearchLogNotWord();
        DB_RecommendReason _db_RecommendReason = new DB_RecommendReason();

        #region - Constructor -
        #endregion

        public DB_SearchLog()
        {
            _db_EpgEventInfo = new DB_EpgEventInfo();
            _db_SearchLogResult = new DB_SearchLogResult(_db_RecLog);
        }

        #region - Method -
        #endregion

        public int update(ICollection<SearchLogItem> items0)
        {
            return base.update_(items0);
        }

        /// <summary>
        /// EpgSearchKeyInfoと, NotWordとをDBから取得して更新
        /// </summary>
        /// <param name="searchLogItems0"></param>
        /// <param name="search0">検索を実行する。成功したらtrue</param>
        /// <param name="bgw0"></param>
        /// <returns>検索に失敗した検索ログ。失敗したものの検索結果は、前回のまま変わらない</returns>
        public List<SearchLogItem> getSearchResults(IList<SearchLogItem> searchLogItems0, Func<SearchLogItem, bool> search0, BackgroundWorker bgw0)
        {
            // 検索中に一覧が差し替えられても、途中で別の検索ログに入れ替わらないよう、最初に控えを取る
            List<SearchLogItem> items1 = new List<SearchLogItem>(searchLogItems0);
            List<SearchLogItem> failedItems1 = new List<SearchLogItem>();
            int i1 = 0;
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        for (; i1 < items1.Count; i1++)
                        {
                            SearchLogItem item1 = items1[i1];
                            // 1つの検索ログで例外が起きても、残りの検索ログの検索は続ける
                            try
                            {
                                item1.epgSearchKeyInfoS = _db_EpgSearchKeyInfo.select(item1.epgSearchKeyInfoID, cmd1);
                                item1.notWordItem_Replace(_db_NotWord.getNotWordItems(item1, cmd1));
                                if (!search0(item1))
                                {
                                    failedItems1.Add(item1);
                                }
                                update_RecodeStatus(item1, false, cmd1);
                            }
                            catch (Exception ex0)
                            {
                                errLog(ex0);
                                if (!failedItems1.Contains(item1))
                                {
                                    failedItems1.Add(item1);
                                }
                            }
                            //
                            bgw0.ReportProgress(i1 + 1);
                        }
                    }
                }
            }
            catch (Exception ex0)
            {
                // 接続できなかったなどで、処理できなかった分は、失敗として扱う
                errLog(ex0);
                for (; i1 < items1.Count; i1++)
                {
                    if (!failedItems1.Contains(items1[i1]))
                    {
                        failedItems1.Add(items1[i1]);
                    }
                }
            }

            return failedItems1;
        }

        /// <summary>
        /// そのタブの、全ての検索ログで、放送が終わって30日が過ぎた検索結果の件数
        /// </summary>
        /// <returns>件数。数えられなかった時は-1</returns>
        public int countOldBroadcastedResults(long tabID0)
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        return _db_SearchLogResult.countOldBroadcastedInTab(tabID0, cmd1);
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
            }

            return -1;
        }

        /// <summary>
        /// そのタブの、全ての検索ログから、放送が終わって30日が過ぎた検索結果を削除する
        /// </summary>
        /// <returns>削除した件数。失敗した時は-1</returns>
        public int deleteOldBroadcastedResults(long tabID0)
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        return _db_SearchLogResult.deleteOldBroadcastedInTab(tabID0, cmd1);
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
            }

            return -1;
        }

        public void insertNotWordItem(SearchLogNotWordItem notWordItem0)
        {
            _db_NotWord.insert(notWordItem0);
        }

        /// <summary>
        /// 検索結果の番組と同じ番組が録画ログにあれば、その状態を検索結果の状態にする(メモリ上のみ)。
        /// 対象は、チェックしていない、状態が無い番組だけ。
        /// 番組名が書き換えられた再放送は、番組名が似ていて、番組の説明も同じ録画済みの番組があれば、同じ番組とする。
        /// 同じ番組が無くても、再放送で、番組名が似ている録画済みの番組があれば、「録画済みの可能性あり」の印を付ける(状態は変えない)
        /// </summary>
        /// <param name="isReserveIgnored0">同じ番組名の別の放送の「予約済み」「無効登録」を、根拠にしない。
        /// 検索のたびに自動で判定する時に使う（まだ録画できていないうえ、状態は予約に合わせて消されるため）</param>
        public void searchTitleByRecLog(ICollection<SearchLogResultItem> searchLogResults0, bool isReserveIgnored0 = false)
        {
            searchTitleByRecLog(searchLogResults0, isReserveIgnored0, false);
        }

        /// <summary>
        /// 「録画済みの可能性あり」の印と、予約済みの番組の録画済みの印だけを付け直す(メモリ上のみ。状態は変えない)。
        /// 印はDBに保存しないので、検索結果をDBから読み直した時に使う
        /// </summary>
        public void markSimilarRecorded(ICollection<SearchLogResultItem> searchLogResults0)
        {
            searchTitleByRecLog(searchLogResults0, true, true);
        }

        void searchTitleByRecLog(ICollection<SearchLogResultItem> searchLogResults0, bool isReserveIgnored0, bool isMarkOnly0)
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        // 表記ゆれ(全角半角・[新]などの記号・話数や副題の書き方)を吸収して、録画ログのタイトルと照合する。
                        // 録画ログのSQL検索(語を含むかどうか)は使わない。番組名の一部の語を含むだけの、
                        // 別の番組の録画を「録画済み」としてしまうため。
                        // 録画ログの全件を読むので、対象がある時だけ1回読む。
                        List<TitleIndexEntry> titleIndex1 = null;
                        foreach (var item1 in searchLogResults0)
                        {
                            if (item1.confirmed) { continue; }
                            // 予約済みのものは、状態は変えず、録画済みの印だけを付ける
                            bool isReserved1 = (item1.recodeStatus == RecLogItem.RecodeStatuses.予約済み
                                || item1.recodeStatus == RecLogItem.RecodeStatuses.無効登録);
                            if (item1.recodeStatus != RecLogItem.RecodeStatuses.NONE && !isReserved1) { continue; }
                            //
                            item1.similarRecorded = null;
                            item1.recordedOriginal = null;
                            TitleKey key1 = TitleMatcher.Parse(item1.tvProgramTitle);
                            if (!key1.IsComparable) { continue; }
                            if (isMarkOnly0 && !isReserved1 && !key1.IsRerun) { continue; }
                            if (titleIndex1 == null)
                            {
                                titleIndex1 = _db_RecLog.loadTitleIndex(cmd1);
                                if (isReserveIgnored0)
                                {
                                    titleIndex1.RemoveAll(x1 => x1.Status == RecLogItem.RecodeStatuses.予約済み
                                        || x1.Status == RecLogItem.RecodeStatuses.無効登録);
                                }
                            }
                            string description1 = item1.epgEventInfoR.ShortInfo == null ? null : item1.epgEventInfoR.ShortInfo.text_char;
                            if (isReserved1)
                            {
                                item1.recordedOriginal = TitleMatcher.FindRecorded(key1, description1, item1.epgEventInfoR.ContentInfo, titleIndex1);
                                continue;
                            }
                            TitleIndexEntry entry1 = TitleMatcher.FindJudged(key1, description1, item1.epgEventInfoR.ContentInfo, titleIndex1);
                            if (entry1 == null)
                            {
                                item1.similarRecorded = TitleMatcher.FindSimilarRerun(key1, item1.epgEventInfoR.ContentInfo, titleIndex1);
                            }
                            else if (!isMarkOnly0
                                && !(item1.isReservedRerun && entry1.Status == RecLogItem.RecodeStatuses.予約済み))    // 予約済みの再放送として扱っている
                            {
                                item1.recodeStatus = entry1.Status;
                                // このあと予約された時に、録画済みと分かるようにしておく
                                item1.recordedOriginal = TitleMatcher.FindRecorded(key1, description1, item1.epgEventInfoR.ContentInfo, titleIndex1);
                            }
                        }
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
            }
        }

        /// <summary>
        /// 検索結果の録画ステータスを変更、または録画ログを新たに追加する。
        /// </summary>
        /// <param name="searchLogResultItems"></param>
        public void update_RecodeStatus(IEnumerable<SearchLogResultItem> searchLogResultItems)
        {
            DateTime lastUpdate1 = DateTime.Now;
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        List<RecLogItem> recLogItems_Insert1 = new List<RecLogItem>();
                        List<RecLogItem> recLogItems_Update1 = new List<RecLogItem>();
                        List<RecLogItem> recLogItems_Delete1 = new List<RecLogItem>();
                        foreach (var item in searchLogResultItems)
                        {
                            RecLogItem recLogItem1 = _db_RecLog.exists(item.epgEventInfoR, cmd1);
                            if (recLogItem1 == null)
                            {
                                if (item.recodeStatus != RecLogItem.RecodeStatuses.NONE)
                                {
                                    recLogItem1 = new RecLogItem()
                                    {
                                        lastUpdate = lastUpdate1,
                                        recodeStatus = item.recodeStatus,
                                        epgEventInfoR = item.epgEventInfoR
                                    };
                                    recLogItems_Insert1.Add(recLogItem1);
                                }
                            }
                            else if (item.recodeStatus == RecLogItem.RecodeStatuses.NONE)
                            {
                                recLogItems_Delete1.Add(recLogItem1);
                            }
                            else
                            {
                                recLogItem1.lastUpdate = lastUpdate1;
                                recLogItem1.recodeStatus = item.recodeStatus;
                                recLogItems_Update1.Add(recLogItem1);
                            }
                        }
                        _db_RecLog.insert(recLogItems_Insert1, cmd1);
                        _db_RecLog.update(recLogItems_Update1, cmd1);
                        _db_RecLog.delete(recLogItems_Delete1, cmd1);
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
            }
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="searchLogResultItems"></param>
        /// <param name="isUpdateDB0"></param>
        /// <param name="isInsertRecLog0">登録されていなければ追加する</param>
        public void update_RecodeStatus(SearchLogItem logItem0, bool isUpdateDB0)
        {
            DateTime lastUpdate1 = DateTime.Now;
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        update_RecodeStatus(logItem0, isUpdateDB0, cmd1);
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
            }
        }

        void update_RecodeStatus(SearchLogItem logItem0, bool isUpdateDB0, SqlCommand cmd0)
        {
            List<EpgEventInfo> epgList1 = new List<EpgEventInfo>();
            foreach (var item in logItem0.resultItems)
            {
                epgList1.Add(item.epgEventInfoR);
            }
            List<RecLogItem> recLogItems1 = _db_RecLog.exists(epgList1, cmd0);
            List<SearchLogResultItem> results_Updated1 = new List<SearchLogResultItem>();
            foreach (var item in logItem0.resultItems)
            {
                RecLogItem.RecodeStatuses recodeStatus1 = RecLogItem.RecodeStatuses.NONE;
                RecLogItem recLogItem1 = recLogItems1.Find(x => x.epgEventInfoR.Equals(item.epgEventInfoR));
                // 放送中止の記録は、検索結果に表示できる状態ではない。記録が無いのと同じに扱う
                if (recLogItem1 != null && (recLogItem1.recodeStatus & RecLogItem.SearchLogTargets) != RecLogItem.RecodeStatuses.NONE)
                {
                    recodeStatus1 = recLogItem1.recodeStatus;
                }
                if (item.recodeStatus != recodeStatus1)
                {
                    item.recodeStatus = recodeStatus1;
                    results_Updated1.Add(item);
                }
            }
            if (isUpdateDB0)
            {
                _db_SearchLogResult.update(results_Updated1, cmd0);
            }
        }

        public int delete(SearchLogItem logItem0)
        {
            int res1 = 0;
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        _db_EpgSearchKeyInfo.delete(logItem0.epgSearchKeyInfoS, cmd1);
                        _db_SearchLogResult.delete(logItem0, cmd1);
                        _db_NotWord.delete(logItem0, cmd1);
                        _db_RecommendReason.delete(logItem0, cmd1);
                        res1 = base.delete_(logItem0, cmd1);
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
            }

            return res1;
        }

        public void updateSearchResult(IList<SearchLogItem> logItems0, BackgroundWorker bgw0)
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        for (int i1 = 0; i1 < logItems0.Count; i1++)
                        {
                            // 1つの検索ログで例外が起きても、残りの検索ログの保存は続ける
                            try
                            {
                                _db_SearchLogResult.update4LogItem(logItems0[i1], cmd1);
                            }
                            catch (Exception ex0)
                            {
                                errLog(ex0);
                            }
                            bgw0.ReportProgress(i1 + 1);
                        }
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
            }
        }

        public void updateSearchResult(ICollection<SearchLogResultItem> resultItems0)
        {
            _db_SearchLogResult.update(resultItems0);
        }

        /// <summary>
        /// 登録されていなければ、新しく登録する。登録済みなら、検索結果だけを保存する。
        /// 登録済みの検索条件は、他のPCやMCPで変えられていることがあるので、ここでは書き換えない（updateCondition）
        /// </summary>
        /// <param name="logItem0"></param>
        /// <param name="error0">保存できなかった検索ログがあれば、その名前と原因。全て保存できたらnull</param>
        /// <returns>new items count</returns>
        public int updateOrInsert(List<SearchLogItem> logItems0, out string error0)
        {
            int count_NewItem1 = 0;
            List<string> errors1 = new List<string>();
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        foreach (var logItem1 in logItems0)
                        {
                            // 1つの検索ログで例外が起きても、残りの検索ログの保存は続ける
                            try
                            {
                                if (base.exists(logItem1.ID, cmd1))
                                {
                                    _db_SearchLogResult.update4LogItem(logItem1, cmd1);
                                }
                                else
                                {
                                    insert(logItem1, cmd1);
                                    count_NewItem1++;
                                }
                            }
                            catch (Exception ex0)
                            {
                                errLog(ex0);
                                errors1.Add("「" + logItem1.name + "」\n" + ex0.Message);
                            }
                        }
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
                errors1.Add(ex0.Message);
            }
            error0 = null;
            if (0 < errors1.Count)
            {
                const int maxErrors1 = 5;
                error0 = string.Join("\n\n", errors1.Take(maxErrors1));
                if (maxErrors1 < errors1.Count)
                {
                    error0 += "\n\nほか" + (errors1.Count - maxErrors1) + "件";
                }
            }
            return count_NewItem1;
        }

        public enum conditionResults
        {
            success,
            /// <summary>読んだ後に、他（他のPCのEpgTimer、MCP）で変えられていた</summary>
            conflict,
            /// <summary>検索ログが無い（他で削除された）</summary>
            notFound,
            error,
        };

        /// <summary>
        /// DBにある、今の検索条件とNotワードを、検索ログに入れる（検索結果は変えない）。
        /// まだDBに無いNotワード（登録に失敗したもの）があれば、先に登録する。
        /// </summary>
        /// <returns>success, notFound, error。success以外の時は、検索ログを変えない</returns>
        public conditionResults reloadCondition(SearchLogItem logItem0, out string error0)
        {
            error0 = null;
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        EpgSearchKeyInfoS key1 = base.exists(logItem0.ID, cmd1) ? _db_EpgSearchKeyInfo.select(logItem0.epgSearchKeyInfoS.ID, cmd1) : null;
                        if (key1 == null) { return conditionResults.notFound; }
                        //
                        foreach (SearchLogNotWordItem item1 in logItem0.notWordItems_Get().Where(x1 => x1.ID < 0).ToList())
                        {
                            item1.searchLogID = logItem0.ID;
                            _db_NotWord.insert(item1, cmd1);
                        }
                        List<SearchLogNotWordItem> notWordItems1 = _db_NotWord.getNotWordItems(logItem0, cmd1);
                        logItem0.epgSearchKeyInfoS = key1;
                        logItem0.notWordItem_Replace(notWordItems1);
                        return conditionResults.success;
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
                error0 = ex0.Message;
                return conditionResults.error;
            }
        }

        /// <summary>
        /// 登録済みの検索ログの、名前、検索条件、Notワードを書き換える。
        /// 編集を始めた時の内容と、今のDBの内容が違えば、他で変えられているので、書き換えない。
        /// </summary>
        /// <param name="logItem0">書き込む内容（検索結果は保存しない）</param>
        /// <param name="keyLastUpdate0">編集を始めた時の、検索条件の更新日時</param>
        /// <param name="notWordItems0">編集を始めた時の、Notワード</param>
        public conditionResults updateCondition(SearchLogItem logItem0, DateTime keyLastUpdate0, ICollection<SearchLogNotWordItem> notWordItems0, out string error0)
        {
            error0 = null;
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlTransaction tran1 = sqlConn1.BeginTransaction())
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        cmd1.Transaction = tran1;
                        // 比べてから書き込むまでの間に、他から変えられないようにする
                        cmd1.CommandText = "SELECT COUNT(*) FROM " + DB_EpgSearchKeyInfo.TABLE_NAME + " WITH (UPDLOCK, HOLDLOCK) WHERE " + COLUMN_ID + "=" + logItem0.epgSearchKeyInfoS.ID;
                        cmd1.ExecuteScalar();
                        cmd1.CommandText = "SELECT COUNT(*) FROM " + DB_SearchLogNotWord.TABLE_NAME + " WITH (UPDLOCK, HOLDLOCK) WHERE " + DB_SearchLogNotWord.COLUMN_searchLogID + "=" + logItem0.ID;
                        cmd1.ExecuteScalar();
                        //
                        EpgSearchKeyInfoS key1 = base.exists(logItem0.ID, cmd1) ? _db_EpgSearchKeyInfo.select(logItem0.epgSearchKeyInfoS.ID, cmd1) : null;
                        if (key1 == null) { return conditionResults.notFound; }
                        if (key1.lastUpdate != keyLastUpdate0 || !isSameNotWords(_db_NotWord.getNotWordItems(logItem0, cmd1), notWordItems0))
                        {
                            return conditionResults.conflict;
                        }
                        //
                        _db_EpgSearchKeyInfo.update(logItem0.epgSearchKeyInfoS, cmd1);
                        _db_NotWord.update(logItem0, cmd1);
                        cmd1.CommandText = "UPDATE " + tableName + " SET " + COLUMN_name + "=" + createTextValue(logItem0.name, NAME_MAXLENGTH) +
                            "," + COLUMN_lastUpdate + "=" + q(logItem0.epgSearchKeyInfoS.lastUpdate.ToString(timeStampStrFormat)) +
                            " WHERE " + COLUMN_ID + "=" + logItem0.ID;
                        cmd1.ExecuteNonQuery();
                        tran1.Commit();
                        return conditionResults.success;
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
                error0 = ex0.Message;
                return conditionResults.error;
            }
        }

        /// <summary>
        /// Notワードは、検索条件とは別の表にあり、検索条件の更新日時では、変わったことが分からないので、中身を比べる
        /// </summary>
        public static bool isSameNotWords(ICollection<SearchLogNotWordItem> items0, ICollection<SearchLogNotWordItem> items1)
        {
            if (items0.Count != items1.Count) { return false; }
            Dictionary<long, SearchLogNotWordItem> dict1 = items1.Where(x1 => 0 <= x1.ID).ToDictionary(x1 => x1.ID);
            return items0.All(x1 =>
            {
                SearchLogNotWordItem x2;
                return dict1.TryGetValue(x1.ID, out x2)
                    && x1.word == x2.word && x1.isTitleOnly == x2.isTitleOnly && x1.isRegex == x2.isRegex
                    && x1.isFilteringByGanre == x2.isFilteringByGanre
                    && (!x1.isFilteringByGanre || x1.contentKindInfo.Data.Key == x2.contentKindInfo.Data.Key);
            });
        }

        public long insert(SearchLogItem logItem0, SqlCommand cmd0)
        {
            cmd0.CommandText = _db_EpgSearchKeyInfo.getQuery_Insert(logItem0.epgSearchKeyInfoS);
            logItem0.epgSearchKeyInfoS.ID = (long)cmd0.ExecuteScalar();
            logItem0.epgSearchKeyInfoID = logItem0.epgSearchKeyInfoS.ID;    // 「全て検索」で、条件をDBから読み直すのに使う

            cmd0.CommandText = getQuery_Insert(logItem0);
            logItem0.ID = (long)cmd0.ExecuteScalar();

            foreach (SearchLogNotWordItem notWordItem1 in logItem0.notWordItems_Get())
            {
                notWordItem1.searchLogID = logItem0.ID;
                _db_NotWord.insert(notWordItem1, cmd0);
            }
            for (int i1 = 0; i1 < logItem0.resultItems.Count; i1++)
            {
                SearchLogResultItem resultItem1 = logItem0.resultItems[i1];
                resultItem1.searchLogItemID = logItem0.ID;
                _db_SearchLogResult.insert(resultItem1, cmd0);
            }
            _db_RecommendReason.save(logItem0, cmd0);

            return logItem0.ID;
        }

        /// <summary>
        /// 「おすすめ番組」を、一覧の上に固定する（並び順を0にする）。固定したものが、どのタブにも無い時だけ変える。
        /// 検索ワードが「[おすすめ]」の検索ログがあれば、それを使う。無ければ、新しく登録する。名前が違っていれば、合わせる
        /// </summary>
        /// <param name="isInserted0">新しく登録した。検索結果はまだ無い</param>
        /// <returns>変えたらtrue</returns>
        public bool pinRecommend(SearchLogItem newItem0, out bool isInserted0)
        {
            isInserted0 = false;
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlTransaction tran1 = sqlConn1.BeginTransaction())
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        cmd1.Transaction = tran1;
                        // 他のPCでも同時に登録して、2つにならないようにする
                        cmd1.CommandText = "SELECT " + TABLE_NAME_ABBR + "." + COLUMN_ID + "," + TABLE_NAME_ABBR + "." + COLUMN_tabID + "," +
                            TABLE_NAME_ABBR + "." + COLUMN_listOrder + "," + DB_EpgSearchKeyInfo.TABLE_NAME_ABBR + ".andKey," +
                            TABLE_NAME_ABBR + "." + COLUMN_name +
                            " FROM " + TABLE_NAME + " " + TABLE_NAME_ABBR + " WITH (TABLOCKX, HOLDLOCK)" +
                            " INNER JOIN " + DB_EpgSearchKeyInfo.TABLE_NAME + " " + DB_EpgSearchKeyInfo.TABLE_NAME_ABBR +
                            " ON (" + TABLE_NAME_ABBR + "." + COLUMN_EpgSearchKeyInfoID + "=" + DB_EpgSearchKeyInfo.TABLE_NAME_ABBR + "." + DB_EpgSearchKeyInfo.COLUMN_ID + ")" +
                            " WHERE " + DB_EpgSearchKeyInfo.TABLE_NAME_ABBR + ".andKey LIKE N'%" + RecommendSource.Keyword.Trim('[', ']') + "%'" +
                            " ORDER BY " + TABLE_NAME_ABBR + "." + COLUMN_listOrder + "," + TABLE_NAME_ABBR + "." + COLUMN_ID;
                        long id1 = -1, tabID1 = -1;
                        int listOrder1 = -1;
                        string name1 = null;
                        using (SqlDataReader reader1 = cmd1.ExecuteReader())
                        {
                            while (reader1.Read())
                            {
                                if (!RecommendSource.isRecommend(new EpgSearchKeyInfo() { andKey = reader1.GetString(3) })) { continue; }
                                if (0 <= id1) { continue; }     // 並び順が0のものがあれば、先頭に来る
                                id1 = reader1.GetInt64(0);
                                tabID1 = reader1.GetInt64(1);
                                listOrder1 = reader1.GetInt32(2);
                                name1 = reader1.GetString(4).Trim();
                            }
                        }
                        bool isPinned1 = (listOrder1 == RecommendSource.PinnedListOrder);
                        if (isPinned1 && name1 == RecommendSource.LogName) { return false; }
                        if (id1 < 0)
                        {
                            insert(newItem0, cmd1);
                            isInserted0 = true;
                        }
                        else
                        {
                            // 抜けた分は、後ろの検索ログの並び順を詰める
                            cmd1.CommandText = (isPinned1 ? null : "UPDATE " + TABLE_NAME + " SET " + COLUMN_listOrder + "=" + COLUMN_listOrder + "-1" +
                                " WHERE " + COLUMN_tabID + "=" + tabID1 + " AND " + listOrder1 + "<" + COLUMN_listOrder + " AND 1<" + COLUMN_listOrder + ";") +
                                "UPDATE " + TABLE_NAME + " SET " + COLUMN_listOrder + "=" + RecommendSource.PinnedListOrder + "," +
                                COLUMN_name + "=" + createTextValue(RecommendSource.LogName, NAME_MAXLENGTH) + " WHERE " + COLUMN_ID + "=" + id1;
                            cmd1.ExecuteNonQuery();
                        }
                        tran1.Commit();
                        return true;
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
                isInserted0 = false;
                return false;
            }
        }

        public List<SearchLogItem> selectByTab(long tabID0)
        {
            List<SearchLogItem> searchLogItems = new List<SearchLogItem>();
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        cmd1.CommandText = "SELECT * FROM " + tableName + " " + TABLE_NAME_ABBR +
                          " INNER JOIN " + DB_EpgSearchKeyInfo.TABLE_NAME + " " + DB_EpgSearchKeyInfo.TABLE_NAME_ABBR +
                          " ON (" + TABLE_NAME_ABBR + "." + COLUMN_EpgSearchKeyInfoID + "=" + DB_EpgSearchKeyInfo.TABLE_NAME_ABBR + "." + DB_EpgSearchKeyInfo.COLUMN_ID + ")" +
                          " WHERE " + TABLE_NAME_ABBR + "." + COLUMN_tabID + "=" + tabID0 +
                          " ORDER BY " + COLUMN_listOrder;
                        using (SqlDataReader reader1 = cmd1.ExecuteReader())
                        {
                            while (reader1.Read())
                            {
                                int i1 = 0;
                                SearchLogItem searchLogItem1 = getItem(reader1, ref i1);
                                searchLogItem1.epgSearchKeyInfoS = _db_EpgSearchKeyInfo.getItem(reader1, ref i1);
                                searchLogItems.Add(searchLogItem1);
                            }
                        }
                        //
                        foreach (SearchLogItem item1 in searchLogItems)
                        {
                            foreach (var item in _db_SearchLogResult.select(item1, cmd1))
                            {
                                item1.resultItems.Add(item);
                            }
                            _db_RecommendReason.load(item1, cmd1);
                            item1.notWordItem_Replace(_db_NotWord.getNotWordItems(item1, cmd1));
                        }
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
            }

            return searchLogItems;
        }

        public override SearchLogItem getItem(SqlDataReader reader0, ref int i0)
        {
            SearchLogItem item1 = new SearchLogItem()
            {
                ID = (long)reader0[i0++],
                lastUpdate = (DateTime)reader0[i0++],
                name = ((string)reader0[i0++]).Trim(),
                epgSearchKeyInfoID = (long)reader0[i0++],
                tabID = (long)reader0[i0++],
                listOrder = (int)reader0[i0++]
            };

            return item1;
        }

        protected override Dictionary<string, string> getFieldNameValues(SearchLogItem item0)
        {
            Dictionary<string, string> dict1 = new Dictionary<string, string>();
            dict1.Add(COLUMN_lastUpdate, q(item0.lastUpdate.ToString(timeStampStrFormat)));
            dict1.Add(COLUMN_name, createTextValue(item0.name, NAME_MAXLENGTH));
            dict1.Add(COLUMN_EpgSearchKeyInfoID, item0.epgSearchKeyInfoS.ID.ToString());
            dict1.Add(COLUMN_tabID, item0.tabID.ToString());
            dict1.Add(COLUMN_listOrder, item0.listOrder.ToString());

            return dict1;
        }

        /// <summary>
        /// DB変更
        /// </summary>
        public bool createNotWordTableIfNotExists()
        {
            if (_db_NotWord.createTableIfNotExixts())
            {
                _db_EpgSearchKeyInfo.alterTable_andKey_notKey();
                return true;
            }
            else
            {
                return false;
            }
        }

        /// <summary>
        /// 条件を正しく保存できないことがあった列を直す（幅を広げる、足りない列を追加する）
        /// </summary>
        public void alterTable_SearchKey()
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        _db_EpgSearchKeyInfo.alterTable_COLUMN_isPaidOnly(cmd1);
                        _db_NotWord.alterTable_widenColumns(cmd1);
                        _db_EpgSearchKeyInfo.alterTable_widenColumns(cmd1);
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
            }
        }

        public bool alterTable_NotWord()
        {
            return _db_NotWord.alterTable_COLUMN_contentKindInfo();
        }

        /// <summary>
        /// searchLog, epgSearchKeyInfo, searchLogResult, searchLogNotWord Table
        /// </summary>
        public void createTables()
        {
            try
            {
                using (SqlConnection sqlConn1 = new SqlConnection(sqlConnStr))
                {
                    sqlConn1.Open();
                    using (SqlCommand cmd1 = sqlConn1.CreateCommand())
                    {
                        createTable(cmd1);
                        _db_EpgSearchKeyInfo.createTable(cmd1);
                        _db_SearchLogResult.createTable(cmd1);
                        _db_NotWord.createTable(cmd1);
                    }
                }
            }
            catch (Exception ex0)
            {
                errLog(ex0);
            }
        }

        void createTable(SqlCommand cmd0)
        {
            cmd0.CommandText = "CREATE TABLE [dbo].[" + TABLE_NAME + "](" +
                "[" + COLUMN_ID + "] [bigint] IDENTITY(1,1) NOT NULL," +
                "[" + COLUMN_lastUpdate + "] [datetime] NOT NULL," +
                "[" + COLUMN_name + "] [nvarchar](" + NAME_MAXLENGTH + ") NOT NULL," +
                "[" + COLUMN_EpgSearchKeyInfoID + "] [bigint] NOT NULL," +
                "[" + COLUMN_tabID + "] [bigint] NOT NULL," +
                "[" + COLUMN_listOrder + "] [int] NOT NULL," +
                "CONSTRAINT [PK_searchLog] PRIMARY KEY CLUSTERED ([" + COLUMN_ID + "] ASC))";
            cmd0.ExecuteNonQuery();
        }

        #region - Property -
        #endregion

        /// <summary>
        /// 
        /// </summary>
        public override string tableName
        {
            get { return TABLE_NAME; }
        }

        #region - Event Handler -
        #endregion

    }

}
