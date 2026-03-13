using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using SIGO.Core.Models;
using SIGO.Core.Helpers;

using SIGO.Core.Interfaces;

namespace SIGO.Data.Repositories
{
    public partial class MidnightReadingRepository : GenericOperationalRepository, IMidnightReadingRepository
    {
        private const string OperationalStartCompletedKey = "operational_start_completed";

        public MidnightReadingRepository(DatabaseManager dbManager) 
            : base(dbManager, "MidnightReadingSessions") { }

        public bool RequiresExplicitOperationalStart()
        {
            if (HasOperationalData())
            {
                return false;
            }

            string sql = "SELECT valor FROM app_settings WHERE chave = ?";
            var value = _dbManager.ExecuteScalar(sql, ("k", OperationalStartCompletedKey));
            var text = value?.ToString()?.Trim();
            return !string.Equals(text, "1", StringComparison.OrdinalIgnoreCase);
        }

        public void MarkOperationalStartCompleted(DateTime startedAt)
        {
            _dbManager.ExecuteCommand(@"
                INSERT INTO app_settings (chave, valor, tipo, descricao, updated_at)
                VALUES (?, ?, 'text', ?, ?)
                ON CONFLICT(chave) DO UPDATE SET
                    valor = excluded.valor,
                    descricao = excluded.descricao,
                    updated_at = excluded.updated_at",
                ("key", OperationalStartCompletedKey),
                ("value", "1"),
                ("desc", $"Início operacional explícito em {startedAt:yyyy-MM-dd}"),
                ("updated", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"))
            );
        }

        public bool HasOperationalData()
        {
            // Um backup recuperado sempre terá pelo menos um desses conjuntos de dados.
            return TableHasRows("MidnightReadingSessions")
                || TableHasRows("MidnightReadingValues")
                || TableHasRows("GeneratorReadings")
                || TableHasRows("LogbookEvents")
                || TableHasRows("diesel_controle_caldeira")
                || TableHasRows("controle_residuos_borra");
        }

        private bool TableHasRows(string tableName)
        {
            var exists = _dbManager.ExecuteScalar(
                "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name = ?",
                ("name", tableName));

            if (exists == null || Convert.ToInt32(exists) == 0)
            {
                return false;
            }

            var count = _dbManager.ExecuteScalar($"SELECT COUNT(*) FROM {tableName}");
            return count != null && Convert.ToInt32(count) > 0;
        }

        public (int sessionId, bool isCompleted) EnsureSession(DateTime date, int userId = 1)
        {
            string sqlCheck = "SELECT id, is_completed FROM MidnightReadingSessions WHERE DATE(reading_date) = DATE(?)";
            DataTable dt = _dbManager.ExecuteQuery(sqlCheck, ("d", date));
            
            if (dt.Rows.Count > 0)
            {
                int id = Convert.ToInt32(dt.Rows[0]["id"]);
                bool completed = dt.Rows[0]["is_completed"] != DBNull.Value && Convert.ToInt32(dt.Rows[0]["is_completed"]) == 1;
                System.Diagnostics.Debug.WriteLine($"[Import][EnsureSession] Existing session for {date:d}: id={id}, completed={completed}");
                return (id, completed);
            }

            int validUserId = ResolveValidUserId(userId);

            string sqlInsert = "INSERT INTO MidnightReadingSessions (reading_date, usuario_id, is_completed) VALUES (?, ?, 0)";
            _dbManager.ExecuteCommand(sqlInsert, ("d", date), ("u", validUserId));
            
            int newId = Convert.ToInt32(_dbManager.ExecuteScalar("SELECT last_insert_rowid()"));
            System.Diagnostics.Debug.WriteLine($"[Import][EnsureSession] Created session for {date:d}: id={newId}, userId={validUserId}");
            return (newId, false);
        }

        private int ResolveValidUserId(int preferredUserId)
        {
            if (preferredUserId > 0)
            {
                var exists = _dbManager.ExecuteScalar("SELECT id FROM usuarios WHERE id = ?", ("id", preferredUserId));
                if (exists != null && exists != DBNull.Value)
                {
                    return preferredUserId;
                }

                if (TrySyncLegacyUsuario(preferredUserId))
                {
                    return preferredUserId;
                }
            }

            var fallback = _dbManager.ExecuteScalar(@"
                SELECT id
                FROM usuarios
                WHERE is_active = 1
                ORDER BY CASE WHEN id = 1 THEN 0 ELSE 1 END, id
                LIMIT 1");

            if (fallback != null && fallback != DBNull.Value)
            {
                return Convert.ToInt32(fallback);
            }

            throw new InvalidOperationException(
                "Nenhum usuário ativo válido encontrado na tabela legada 'usuarios' para vincular a sessão de leitura. " +
                "Crie/ative um usuário em 'usuarios' ou sincronize com 'users' antes de importar.");
        }

        private bool TrySyncLegacyUsuario(int preferredUserId)
        {
            try
            {
                var dt = _dbManager.ExecuteQuery(@"
                    SELECT id, username, password_hash, email, full_name,
                           CASE
                               WHEN role = 'Admin' THEN 1
                               WHEN role = 'Operacional' THEN 2
                               ELSE 2
                           END AS legacy_role,
                           COALESCE(is_active, 1) AS is_active
                    FROM users
                    WHERE id = ?", ("id", preferredUserId));

                if (dt.Rows.Count == 0)
                {
                    return false;
                }

                var row = dt.Rows[0];

                var username = row["username"]?.ToString();
                if (string.IsNullOrWhiteSpace(username))
                {
                    return false;
                }

                var existingByUsername = _dbManager.ExecuteScalar("SELECT id FROM usuarios WHERE username = ?", ("u", username));
                if (existingByUsername != null && existingByUsername != DBNull.Value)
                {
                    int legacyId = Convert.ToInt32(existingByUsername);
                    if (legacyId != preferredUserId)
                    {
                        return false;
                    }
                }

                _dbManager.ExecuteCommand(@"
                    INSERT INTO usuarios (id, username, password_hash, email, full_name, role, is_active, created_at)
                    VALUES (?, ?, ?, ?, ?, ?, ?, CURRENT_TIMESTAMP)
                    ON CONFLICT(id) DO UPDATE SET
                        username = excluded.username,
                        password_hash = excluded.password_hash,
                        email = excluded.email,
                        full_name = excluded.full_name,
                        role = excluded.role,
                        is_active = excluded.is_active,
                        updated_at = CURRENT_TIMESTAMP",
                    ("id", preferredUserId),
                    ("username", username),
                    ("password_hash", row["password_hash"]?.ToString() ?? "import_sync"),
                    ("email", row["email"] == DBNull.Value ? (object)DBNull.Value : row["email"]),
                    ("full_name", row["full_name"] == DBNull.Value ? (object)DBNull.Value : row["full_name"]),
                    ("role", Convert.ToInt32(row["legacy_role"])),
                    ("is_active", Convert.ToInt32(row["is_active"]))
                );

                System.Diagnostics.Debug.WriteLine($"[Import][EnsureSession] Usuário sincronizado em 'usuarios': id={preferredUserId}, username={username}");
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Import][EnsureSession] Falha ao sincronizar usuário legado: {ex.Message}");
                return false;
            }
        }

        public void SaveReadings(int sessionId, IEnumerable<MidnightReadingValue> readings)
        {
            var readingList = readings.ToList();
            if (!readingList.Any()) return;

            string sql = @"
                INSERT INTO MidnightReadingValues (session_id, category, tag_name, tag_canonical, tag_friendly, reading_value, text_value, reading_unit, previous_reading_value, difference_value)
                VALUES (?, ?, ?, ?, ?, ?, ?, ?, NULL, NULL)
                ON CONFLICT(session_id, tag_name) DO UPDATE SET
                reading_value = excluded.reading_value,
                text_value = excluded.text_value,
                reading_unit = excluded.reading_unit,
                tag_canonical = excluded.tag_canonical,
                tag_friendly = excluded.tag_friendly";

            _dbManager.Connect();
            using (var transaction = _dbManager.BeginTransaction())
            {
                try
                {
                    foreach (var reading in readingList)
                    {
                        var canonical = SemanticLabelDictionary.ToCanonicalKey(reading.TagName);
                        var friendly = SemanticLabelDictionary.ToDisplayName(reading.TagName);

                        _dbManager.ExecuteCommandWithTransaction(sql, transaction,
                            ("sid", sessionId),
                            ("cat", reading.Group),
                            ("tag", reading.TagName),
                            ("canon", canonical),
                            ("friendly", friendly),
                            ("val", N(reading.CurrentDayValue)),
                            ("txt", (object?)reading.CurrentDayText ?? DBNull.Value),
                            ("unt", reading.ReadingUnit));
                    }

                    RecalculateComputedValuesForSession(sessionId, transaction);

                    transaction.Commit();
                    System.Diagnostics.Debug.WriteLine($"[Import][SaveReadings] Saved {readingList.Count} readings for sessionId={sessionId} in transaction.");
                }
                catch (Exception ex)
                {
                    transaction.Rollback();
                    System.Diagnostics.Debug.WriteLine($"[Import][SaveReadings] ROLLBACK due to error: {ex.Message}");
                    throw;
                }
            }
        }

        public void SaveReading(int sessionId, MidnightReadingValue reading)
        {
            string sql = @"
                INSERT INTO MidnightReadingValues (session_id, category, tag_name, tag_canonical, tag_friendly, reading_value, text_value, reading_unit, previous_reading_value, difference_value)
                VALUES (?, ?, ?, ?, ?, ?, ?, ?, NULL, NULL)
                ON CONFLICT(session_id, tag_name) DO UPDATE SET
                reading_value = excluded.reading_value,
                text_value = excluded.text_value,
                reading_unit = excluded.reading_unit,
                tag_canonical = excluded.tag_canonical,
                tag_friendly = excluded.tag_friendly";

            var canonical = SemanticLabelDictionary.ToCanonicalKey(reading.TagName);
            var friendly = SemanticLabelDictionary.ToDisplayName(reading.TagName);

            _dbManager.ExecuteCommand(sql,
                ("sid", sessionId),
                ("cat", reading.Group),
                ("tag", reading.TagName),
                ("canon", canonical),
                ("friendly", friendly),
                ("val", N(reading.CurrentDayValue)),
                ("txt", (object?)reading.CurrentDayText ?? DBNull.Value),
                ("unt", reading.ReadingUnit));

            RecalculateComputedValuesForSession(sessionId);
        }

        public void SaveReading(DateTime date, MidnightReadingValue reading)
        {
            var (sessionId, _) = EnsureSession(date);
            SaveReading(sessionId, reading);
        }

        public List<MidnightReadingValue> GetReadingsForSession(int sessionId)
        {
            string sql = @"
                SELECT
                    v.*,
                    COALESCE(
                        v.previous_reading_value,
                        (
                            SELECT CAST(NULLIF(TRIM(CAST(prev.reading_value AS TEXT)), '') AS REAL)
                            FROM MidnightReadingValues prev
                            JOIN MidnightReadingSessions s_prev ON s_prev.id = prev.session_id
                            JOIN MidnightReadingSessions s_cur ON s_cur.id = v.session_id
                                                        WHERE COALESCE(prev.tag_canonical, prev.tag_name) = COALESCE(v.tag_canonical, v.tag_name)
                              AND DATE(s_prev.reading_date) < DATE(s_cur.reading_date)
                            ORDER BY DATE(s_prev.reading_date) DESC
                            LIMIT 1
                        )
                    ) AS previous_reading_value_resolved,
                    COALESCE(
                        v.difference_value,
                        CASE
                            WHEN NULLIF(TRIM(CAST(v.reading_value AS TEXT)), '') IS NULL THEN NULL
                            ELSE CAST(NULLIF(TRIM(CAST(v.reading_value AS TEXT)), '') AS REAL) - (
                                SELECT CAST(NULLIF(TRIM(CAST(prev.reading_value AS TEXT)), '') AS REAL)
                                FROM MidnightReadingValues prev
                                JOIN MidnightReadingSessions s_prev ON s_prev.id = prev.session_id
                                JOIN MidnightReadingSessions s_cur ON s_cur.id = v.session_id
                                                                WHERE COALESCE(prev.tag_canonical, prev.tag_name) = COALESCE(v.tag_canonical, v.tag_name)
                                  AND DATE(s_prev.reading_date) < DATE(s_cur.reading_date)
                                ORDER BY DATE(s_prev.reading_date) DESC
                                LIMIT 1
                            )
                        END
                    ) AS difference_value_resolved
                FROM MidnightReadingValues v
                WHERE v.session_id = ?";
            DataTable dt = _dbManager.ExecuteQuery(sql, ("sid", sessionId));
            
            var results = new List<MidnightReadingValue>(dt.Rows.Count);
            foreach (DataRow r in dt.Rows)
            {
                var group = r["category"].ToString() ?? string.Empty;
                var tag = r["tag_name"].ToString() ?? string.Empty;

                var current = ParseNullableDouble(r["reading_value"]);
                var previous = r.Table.Columns.Contains("previous_reading_value_resolved")
                    ? ParseNullableDouble(r["previous_reading_value_resolved"])
                    : null;

                var storedDifference = r.Table.Columns.Contains("difference_value_resolved")
                    ? ParseNullableDouble(r["difference_value_resolved"])
                    : null;

                var computedDifference = MidnightRolloverHelper.CalculateDifference(current, previous, group, tag);

                results.Add(new MidnightReadingValue
                {
                    Group = group,
                    TagName = tag,
                    CurrentDayValue = current,
                    PreviousDayValue = previous,
                    Difference = computedDifference ?? storedDifference,
                    CurrentDayText = r["text_value"]?.ToString(),
                    ReadingUnit = r["reading_unit"]?.ToString() ?? string.Empty
                });
            }

            return results;
        }

        private void RecalculateComputedValuesForSession(int sessionId, System.Data.SQLite.SQLiteTransaction? transaction = null)
        {
            string updatePreviousSql = @"
                UPDATE MidnightReadingValues AS cur
                   SET previous_reading_value = (
                       SELECT CAST(NULLIF(TRIM(CAST(prev.reading_value AS TEXT)), '') AS REAL)
                         FROM MidnightReadingValues prev
                         JOIN MidnightReadingSessions s_prev ON s_prev.id = prev.session_id
                         JOIN MidnightReadingSessions s_cur ON s_cur.id = cur.session_id
                                                WHERE COALESCE(prev.tag_canonical, prev.tag_name) = COALESCE(cur.tag_canonical, cur.tag_name)
                          AND DATE(s_prev.reading_date) < DATE(s_cur.reading_date)
                        ORDER BY DATE(s_prev.reading_date) DESC
                        LIMIT 1
                   )
                 WHERE cur.session_id = ?";

            if (transaction != null)
            {
                _dbManager.ExecuteCommandWithTransaction(updatePreviousSql, transaction, ("sid", (object)sessionId));
                RecalculateDifferenceWithRollover(sessionId, transaction);
                return;
            }

            _dbManager.ExecuteCommand(updatePreviousSql, ("sid", sessionId));
            RecalculateDifferenceWithRollover(sessionId, null);
        }

        private void RecalculateDifferenceWithRollover(int sessionId, System.Data.SQLite.SQLiteTransaction? transaction)
        {
            const string selectSql = @"
                SELECT id, category, tag_name, reading_value, previous_reading_value
                FROM MidnightReadingValues
                WHERE session_id = ?";

            DataTable dt;
            if (transaction != null)
            {
                using var cmd = transaction.Connection!.CreateCommand();
                cmd.Transaction = transaction;
                cmd.CommandText = selectSql;
                cmd.Parameters.AddWithValue("@sid", sessionId);

                using var adapter = new System.Data.SQLite.SQLiteDataAdapter((System.Data.SQLite.SQLiteCommand)cmd);
                dt = new DataTable();
                adapter.Fill(dt);
            }
            else
            {
                dt = _dbManager.ExecuteQuery(selectSql, ("sid", sessionId));
            }

            const string updateSql = "UPDATE MidnightReadingValues SET difference_value = ? WHERE id = ?";

            foreach (DataRow row in dt.Rows)
            {
                var id = Convert.ToInt32(row["id"]);
                var group = row["category"]?.ToString();
                var tag = row["tag_name"]?.ToString();
                var current = ParseNullableDouble(row["reading_value"]);
                var previous = ParseNullableDouble(row["previous_reading_value"]);
                var difference = MidnightRolloverHelper.CalculateDifference(current, previous, group, tag);

                if (transaction != null)
                {
                    _dbManager.ExecuteCommandWithTransaction(updateSql, transaction,
                        ("diff", difference.HasValue ? (object)difference.Value : DBNull.Value),
                        ("id", id));
                }
                else
                {
                    _dbManager.ExecuteCommand(updateSql,
                        ("diff", difference.HasValue ? (object)difference.Value : DBNull.Value),
                        ("id", id));
                }
            }
        }

        private static double? ParseNullableDouble(object value)
        {
            if (value == null || value == DBNull.Value)
            {
                return null;
            }

            var text = value.ToString();
            return double.TryParse(text, out var parsed) ? parsed : null;
        }

        public List<MidnightReadingValue> GetReadingsForSession(DateTime date)
        {
            string sqlCheck = "SELECT id FROM MidnightReadingSessions WHERE DATE(reading_date) = DATE(?)";
            var existingId = _dbManager.ExecuteScalar(sqlCheck, ("d", date));
            
            if (existingId == null || existingId == DBNull.Value)
                return new List<MidnightReadingValue>();

            return GetReadingsForSession(Convert.ToInt32(existingId));
        }

        public Dictionary<string, (double? num, string txt)> GetReadingsByExactDate(DateTime date)
        {
            var readings = GetReadingsForSession(date);
            return readings.ToDictionary(r => r.TagName, r => (r.CurrentDayValue, r.CurrentDayText ?? string.Empty));
        }

        public (double? num, string txt) GetLastReadingValue(DateTime beforeDate, string tagName)
        {
            var tagCanonical = SemanticLabelDictionary.ToCanonicalKey(tagName);

            string sql = @"
                SELECT v.reading_value, v.text_value 
                FROM MidnightReadingValues v
                JOIN MidnightReadingSessions s ON v.session_id = s.id
                WHERE DATE(s.reading_date) < DATE(?)
                  AND (v.tag_name = ? OR v.tag_canonical = ?)
                ORDER BY s.reading_date DESC LIMIT 1";

            DataTable dt = _dbManager.ExecuteQuery(sql, ("d", beforeDate), ("t", tagName), ("c", tagCanonical));
            if (dt.Rows.Count == 0) return (null, string.Empty);

            var row = dt.Rows[0];
            return (
                row["reading_value"] != DBNull.Value && double.TryParse(row["reading_value"].ToString(), out double val) ? val : null,
                row["text_value"]?.ToString() ?? string.Empty
            );
        }

        public double? GetMonthStartReading(DateTime currentDate, string tagName)
        {
            // Pega a última leitura do mês anterior
            DateTime lastMonthEnd = new DateTime(currentDate.Year, currentDate.Month, 1).AddDays(-1);
            var tagCanonical = SemanticLabelDictionary.ToCanonicalKey(tagName);
            
            string sql = @"
                SELECT v.reading_value 
                FROM MidnightReadingValues v
                JOIN MidnightReadingSessions s ON v.session_id = s.id
                WHERE DATE(s.reading_date) <= DATE(?)
                  AND (v.tag_name = ? OR v.tag_canonical = ?)
                ORDER BY s.reading_date DESC LIMIT 1";

            var result = _dbManager.ExecuteScalar(sql, ("d", lastMonthEnd), ("t", tagName), ("c", tagCanonical));
            return result != null && result != DBNull.Value && double.TryParse(result.ToString(), out double val) ? val : null;
        }

        public Dictionary<string, double?> GetReadingsAtEndOfMonth(DateTime monthDate)
        {
            // Busca as leituras do final do mês anterior
            DateTime lastMonthEnd = new DateTime(monthDate.Year, monthDate.Month, 1).AddDays(-1);
            
            string sql = @"
                SELECT v.tag_name, v.reading_value
                FROM MidnightReadingValues v
                INNER JOIN (
                    SELECT v2.tag_name, MAX(s2.reading_date) as max_date
                    FROM MidnightReadingValues v2
                    JOIN MidnightReadingSessions s2 ON v2.session_id = s2.id
                    WHERE s2.reading_date <= DATE(?)
                    GROUP BY v2.tag_name
                ) latest ON v.tag_name = latest.tag_name
                INNER JOIN MidnightReadingSessions s ON v.session_id = s.id AND s.reading_date = latest.max_date";

            DataTable dt = _dbManager.ExecuteQuery(sql, ("d", lastMonthEnd));
            
            var result = new Dictionary<string, double?>();
            foreach (DataRow row in dt.Rows)
            {
                var tagName = row["tag_name"]?.ToString();
                if (string.IsNullOrWhiteSpace(tagName))
                {
                    continue;
                }

                result[tagName] = row["reading_value"] != DBNull.Value && double.TryParse(row["reading_value"].ToString(), out double val) ? val : null;
            }

            System.Diagnostics.Debug.WriteLine($"[GetReadingsAtEndOfMonth] Data: {monthDate:yyyy-MM-dd}, Referência: {lastMonthEnd:yyyy-MM-dd}, Tags encontradas: {result.Count}");
            
            return result;
        }

        public void SetSessionCompleted(DateTime date, bool completed)
        {
            int val = completed ? 1 : 0;
            string sql = "UPDATE MidnightReadingSessions SET is_completed = ? WHERE DATE(reading_date) = DATE(?)";
            _dbManager.ExecuteCommand(sql, ("v", val), ("d", date));
        }

        public DateTime? GetOldestUncompletedSessionDate()
        {
            string sql = "SELECT reading_date FROM MidnightReadingSessions WHERE is_completed = 0 ORDER BY reading_date ASC LIMIT 1";
            var result = _dbManager.ExecuteScalar(sql);
            if (result == null || result == DBNull.Value) return null;
            return Convert.ToDateTime(result);
        }

        public bool HasOpenSessionBefore(DateTime date)
        {
            string sql = "SELECT COUNT(*) FROM MidnightReadingSessions WHERE is_completed = 0 AND DATE(reading_date) < DATE(?)";
            var count = _dbManager.ExecuteScalar(sql, ("d", date));
            return count != null && Convert.ToInt32(count) > 0;
        }

        public void DeleteSession(DateTime date)
        {
            // O ON DELETE CASCADE no mapeamento de tabelas cuidará dos valores se configurado, 
            // mas por segurança deletamos ambos.
            string sqlValues = "DELETE FROM MidnightReadingValues WHERE session_id IN (SELECT id FROM MidnightReadingSessions WHERE DATE(reading_date) = DATE(?))";
            string sqlGenerator = "DELETE FROM GeneratorReadings WHERE session_id IN (SELECT id FROM MidnightReadingSessions WHERE DATE(reading_date) = DATE(?))";
            string sqlSession = "DELETE FROM MidnightReadingSessions WHERE DATE(reading_date) = DATE(?)";
            
            _dbManager.ExecuteCommand(sqlValues, ("d", date));
            _dbManager.ExecuteCommand(sqlGenerator, ("d", date));
            _dbManager.ExecuteCommand(sqlSession, ("d", date));
        }

        public void ConsolidateHistoricalSessions(DateTime cutOffDate)
        {
            string sql = "UPDATE MidnightReadingSessions SET is_completed = 1 WHERE DATE(reading_date) < DATE(?) AND is_completed = 0";
            _dbManager.ExecuteCommand(sql, ("d", cutOffDate));
        }

        public DateTime? GetLatestCompletedSessionDate()
        {
            // Busca a última data que foi marcada como finalizada E que possui dados de leitura associado
            string sql = @"
                SELECT s.reading_date 
                FROM MidnightReadingSessions s
                WHERE s.is_completed = 1 
                AND EXISTS (SELECT 1 FROM MidnightReadingValues v WHERE v.session_id = s.id)
                ORDER BY s.reading_date DESC LIMIT 1";

            var result = _dbManager.ExecuteScalar(sql);
            if (result == null || result == DBNull.Value) return null;
            return Convert.ToDateTime(result);
        }

        public DateTime? GetLatestSessionDateWithData()
        {
            // Busca a última data que possui leituras, independente do status de finalização.
            // Método não altera estado operacional e é seguro para fallback de visualização.
            string sql = @"
                SELECT s.reading_date
                FROM MidnightReadingSessions s
                WHERE EXISTS (SELECT 1 FROM MidnightReadingValues v WHERE v.session_id = s.id)
                ORDER BY s.reading_date DESC LIMIT 1";

            var result = _dbManager.ExecuteScalar(sql);
            if (result == null || result == DBNull.Value) return null;
            return Convert.ToDateTime(result);
        }

        public DateTime GetCurrentOperationalDate()
        {
            DateTime? oldestOpen = GetOldestUncompletedSessionDate()?.Date;
            DateTime? latestCompleted = GetLatestCompletedSessionDate()?.Date;

            if (latestCompleted.HasValue)
            {
                DateTime nextOperationalAfterCompleted = latestCompleted.Value.AddDays(1);

                if (oldestOpen.HasValue)
                {
                    // Ignora pendência "stale" anterior/igual à última data concluída
                    // e prioriza a próxima data operacional após o fechamento.
                    return oldestOpen.Value > latestCompleted.Value
                        ? oldestOpen.Value
                        : nextOperationalAfterCompleted;
                }

                return nextOperationalAfterCompleted;
            }

            return oldestOpen ?? DateTime.Today;
        }

        public (int? sessionId, bool isCompleted) GetSession(DateTime date)
        {
            string sql = "SELECT id, is_completed FROM MidnightReadingSessions WHERE DATE(reading_date) = DATE(?)";
            DataTable dt = _dbManager.ExecuteQuery(sql, ("d", date));

            if (dt.Rows.Count > 0)
            {
                int id = Convert.ToInt32(dt.Rows[0]["id"]);
                bool completed = dt.Rows[0]["is_completed"] != DBNull.Value && Convert.ToInt32(dt.Rows[0]["is_completed"]) == 1;
                return (id, completed);
            }

            return (null, false);
        }

        private static object N(double? v) => v.HasValue ? (object)v.Value : DBNull.Value;
    }
}
