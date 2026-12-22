using Microsoft.Data.SqlClient;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace EdcbLogMcp
{
    /// <summary>
    /// EDCBの録画ログ・検索ログ(SQL Server)への接続。読み取りが基本で、書き込みは「チェック済みにする」だけ。
    ///
    /// 守っていること
    ///  ・QueryAsync で発行するのは SELECT だけ。SELECT で始まらない文や、複数の文は、実行しない。
    ///  ・書き込みは MarkCheckedAsync の固定の文だけ(searchLogResult の confirmed を 1 にする)。
    ///  ・値は、全て SQL のパラメータで渡す(文字列の連結で値を埋め込まない)。
    ///  ・録画ログの「コメント」列(comment)と「録画ファイルのパス」列(recFilePath)は、どのSQLでも読まない。
    ///  ・ロックで EpgTimer の書き込みを待たせないよう、READ UNCOMMITTED で読む。
    /// </summary>
    public sealed class EdcbDb
    {
        /// <summary>データベース名。EpgTimer も、この名前に固定している(設定項目は無い)</summary>
        const string DatabaseName = "EDCB";

        readonly string _connectionString;
        readonly string _configError;

        /// <summary>接続先の説明(パスワードは使わない。Windows認証)</summary>
        public string Description { get; }

        public EdcbDb()
        {
            // 接続先は、EpgTimer の「録画ログ」の設定(SQLServerコンピュータ名・インスタンス名)と同じにする。
            // その設定は EpgTimer.exe.xml に保存されているので、通常は、そのパス(EDCB_EPGTIMER_XML)だけを渡す。
            // EDCB_SQL_DATASOURCE は、EpgTimer.exe.xml を読めない場合だけに使う、例外用の直接指定。
            string dataSource = Environment.GetEnvironmentVariable("EDCB_SQL_DATASOURCE");

            if (string.IsNullOrWhiteSpace(dataSource))
            {
                string xmlPath = Environment.GetEnvironmentVariable("EDCB_EPGTIMER_XML");
                if (string.IsNullOrWhiteSpace(xmlPath))
                {
                    _configError = "接続先が未設定です。環境変数 EDCB_EPGTIMER_XML に、EpgTimer.exe.xml のパスを設定してください" +
                                   "(接続先は、EpgTimer の「録画ログ」の設定と同じになります)。" +
                                   "読めない場合だけ、EDCB_SQL_DATASOURCE(例: MYPC または MYPC\\SQLEXPRESS)で直接指定できます。";
                    Description = "(未設定)";
                    return;
                }
                try
                {
                    dataSource = ReadDataSourceFromEpgTimerXml(xmlPath);
                }
                catch (Exception ex)
                {
                    _configError = "EpgTimer.exe.xml を読めませんでした: " + ex.Message;
                    Description = "(未設定)";
                    return;
                }
            }

            var csb = new SqlConnectionStringBuilder
            {
                DataSource = dataSource,
                InitialCatalog = DatabaseName,
                IntegratedSecurity = true,
                TrustServerCertificate = true,
                Encrypt = SqlConnectionEncryptOption.Optional,
                ApplicationIntent = ApplicationIntent.ReadOnly,
                ApplicationName = "EdcbLogMcp",
                ConnectTimeout = 10,
            };
            _connectionString = csb.ConnectionString;
            Description = dataSource + " / " + DatabaseName;
        }

        /// <summary>
        /// EpgTimer.exe.xml の RecLog_DB_MachineName / RecLog_DB_InstanceName から、接続先を決める。
        /// EpgTimerと同じく、インスタンス名が空なら既定のインスタンス、コンピュータ名が空ならこのPC。
        /// </summary>
        static string ReadDataSourceFromEpgTimerXml(string xmlPath)
        {
            XDocument doc = XDocument.Load(xmlPath);
            string machine = doc.Descendants("RecLog_DB_MachineName").Select(e => e.Value).FirstOrDefault();
            XElement instanceElement = doc.Descendants("RecLog_DB_InstanceName").FirstOrDefault();
            string instance = instanceElement != null ? instanceElement.Value : "SQLEXPRESS";
            if (string.IsNullOrWhiteSpace(machine)) { machine = Environment.MachineName; }
            return string.IsNullOrWhiteSpace(instance) ? machine : machine + "\\" + instance;
        }

        /// <summary>
        /// SELECT文を実行して、1行ずつ変換した結果を返す。
        /// </summary>
        public async Task<List<T>> QueryAsync<T>(string sql, Func<SqlDataReader, T> map, CancellationToken ct, params SqlParameter[] parameters)
        {
            if (_configError != null) { throw new InvalidOperationException(_configError); }
            string trimmed = sql.TrimStart();
            // SELECT で始まり、複数の文ではなく、SELECT ... INTO(テーブルを作る文)でもないこと
            if (!trimmed.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) || sql.Contains(';') ||
                System.Text.RegularExpressions.Regex.IsMatch(sql, @"\bINTO\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                throw new InvalidOperationException("読み取り専用です。SELECT文だけを実行できます。");
            }

            var list = new List<T>();
            using (var conn = new SqlConnection(_connectionString))
            {
                await conn.OpenAsync(ct).ConfigureAwait(false);
                using (var iso = conn.CreateCommand())
                {
                    iso.CommandText = "SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED";
                    await iso.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                }
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = sql;
                    cmd.CommandTimeout = 60;
                    foreach (SqlParameter p in parameters) { cmd.Parameters.Add(p); }
                    using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
                    {
                        while (await reader.ReadAsync(ct).ConfigureAwait(false))
                        {
                            list.Add(map(reader));
                        }
                    }
                }
            }
            return list;
        }

        /// <summary>
        /// 検索ログの検索結果を「チェック済み」にする。このプログラムで、データベースに書き込むのは、これだけ。
        /// </summary>
        /// <returns>今回チェック済みにした検索結果のID(元からチェック済みのもの、存在しないものは含まない)</returns>
        public async Task<List<long>> MarkCheckedAsync(IReadOnlyList<long> ids, CancellationToken ct)
        {
            if (_configError != null) { throw new InvalidOperationException(_configError); }

            var changed = new List<long>();
            var csb = new SqlConnectionStringBuilder(_connectionString) { ApplicationIntent = ApplicationIntent.ReadWrite };
            using (var conn = new SqlConnection(csb.ConnectionString))
            {
                await conn.OpenAsync(ct).ConfigureAwait(false);
                using (var tx = conn.BeginTransaction())
                {
                    // 件数が多くても、パラメータの上限を超えないように、分けて実行する
                    foreach (long[] chunk in ids.Chunk(500))
                    {
                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.Transaction = tx;
                            cmd.CommandTimeout = 60;
                            var names = chunk.Select((id, i) =>
                            {
                                cmd.Parameters.Add(new SqlParameter("@id" + i, System.Data.SqlDbType.BigInt) { Value = id });
                                return "@id" + i;
                            }).ToList();
                            cmd.CommandText = "UPDATE searchLogResult SET confirmed = 1 OUTPUT inserted.ID " +
                                              "WHERE confirmed = 0 AND ID IN (" + string.Join(",", names) + ")";
                            using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
                            {
                                while (await reader.ReadAsync(ct).ConfigureAwait(false))
                                {
                                    changed.Add(Convert.ToInt64(reader.GetValue(0)));
                                }
                            }
                        }
                    }
                    tx.Commit();
                }
            }
            return changed;
        }

        /// <summary>1つの値(件数など)を返すSELECT文を実行する</summary>
        public async Task<long> ScalarAsync(string sql, CancellationToken ct, params SqlParameter[] parameters)
        {
            List<long> rows = await QueryAsync(sql, r => Convert.ToInt64(r.GetValue(0)), ct, parameters).ConfigureAwait(false);
            return rows.Count == 0 ? 0 : rows[0];
        }
    }
}
