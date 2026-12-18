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
    /// EDCBの録画ログ・検索ログ(SQL Server)への、読み取り専用の接続。
    ///
    /// 守っていること
    ///  ・発行するのは SELECT だけ。SELECT で始まらない文や、複数の文は、実行しない。
    ///  ・値は、全て SQL のパラメータで渡す(文字列の連結で値を埋め込まない)。
    ///  ・録画ログの「コメント」列(comment)と「録画ファイルのパス」列(recFilePath)は、どのSQLでも読まない。
    ///  ・ロックで EpgTimer の書き込みを待たせないよう、READ UNCOMMITTED で読む。
    /// </summary>
    public sealed class EdcbDb
    {
        readonly string _connectionString;
        readonly string _configError;

        /// <summary>接続先の説明(パスワードは使わない。Windows認証)</summary>
        public string Description { get; }

        public EdcbDb()
        {
            string dataSource = Environment.GetEnvironmentVariable("EDCB_SQL_DATASOURCE");
            string database = Environment.GetEnvironmentVariable("EDCB_SQL_DATABASE");
            if (string.IsNullOrWhiteSpace(database)) { database = "EDCB"; }

            if (string.IsNullOrWhiteSpace(dataSource))
            {
                // EpgTimer.exe.xml の設定(録画ログの「SQLServerコンピュータ名/インスタンス名」)から決める
                string xmlPath = Environment.GetEnvironmentVariable("EDCB_EPGTIMER_XML");
                if (string.IsNullOrWhiteSpace(xmlPath))
                {
                    _configError = "接続先が未設定です。環境変数 EDCB_SQL_DATASOURCE(例: MYPC または MYPC\\SQLEXPRESS)、" +
                                   "または EDCB_EPGTIMER_XML(EpgTimer.exe.xml のパス)を設定してください。";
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
                InitialCatalog = database,
                IntegratedSecurity = true,
                TrustServerCertificate = true,
                Encrypt = SqlConnectionEncryptOption.Optional,
                ApplicationIntent = ApplicationIntent.ReadOnly,
                ApplicationName = "EdcbLogMcp",
                ConnectTimeout = 10,
            };
            _connectionString = csb.ConnectionString;
            Description = dataSource + " / " + database;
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

        /// <summary>1つの値(件数など)を返すSELECT文を実行する</summary>
        public async Task<long> ScalarAsync(string sql, CancellationToken ct, params SqlParameter[] parameters)
        {
            List<long> rows = await QueryAsync(sql, r => Convert.ToInt64(r.GetValue(0)), ct, parameters).ConfigureAwait(false);
            return rows.Count == 0 ? 0 : rows[0];
        }
    }
}
