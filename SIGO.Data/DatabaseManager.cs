using System;
using System.IO;
using System.Data;
using System.Diagnostics;
using System.Data.SQLite;
using System.Threading.Tasks;
using System.Text;
using Microsoft.Win32;
using SIGO.Core.Interfaces;
using SIGO.Core.Helpers;
using SIGO.Core.Models;
using SIGO.Core.Utilities;

namespace SIGO.Data
{
    /// <summary>
    /// Gerenciador de banco de dados SQLite
    /// Responsável por todas as operações de CRUD e transações
    /// </summary>
    public class DatabaseManager : IDisposable, IDatabaseManager
    {
        private const string DbFolderName = "SIGO_db";
        private const string DbFileName = "SIGO.db";
        private const string BootstrapAdminPasswordEnvVar = "SIGO_BOOTSTRAP_ADMIN_PASSWORD";
        private readonly string _connectionString;
        private readonly string _databasePath;
        private SQLiteConnection? _connection;
        private static readonly bool VerboseDbLogs = IsVerboseDbLoggingEnabled();

        private static bool IsVerboseDbLoggingEnabled()
        {
            var raw = Environment.GetEnvironmentVariable("RDO_DB_VERBOSE_LOGS");
            return string.Equals(raw, "1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(raw, "yes", StringComparison.OrdinalIgnoreCase);
        }

        private static void LogSql(string message)
        {
            if (VerboseDbLogs)
            {
                Debug.WriteLine(message);
            }
        }

        private static void LogSqlParameters((string, object?)[] parameters)
        {
            if (!VerboseDbLogs || parameters == null || parameters.Length == 0)
            {
                return;
            }

            foreach (var (pname, pval) in parameters)
            {
                Debug.WriteLine($"[DB][Param] {pname} = {(pval == null ? "<null>" : pval)}");
            }
        }

        public DatabaseManager(string dbPath = "")
        {
            if (string.IsNullOrWhiteSpace(dbPath))
            {
                dbPath = ResolveDefaultDbPath();
            }

            _databasePath = dbPath;
            _connectionString = $"Data Source={dbPath};Version=3;Foreign Keys=ON;BusyTimeout=30000;";
        }

        public string DatabasePath => _databasePath;

        private static string ResolveDefaultDbPath()
        {
            var baseDir = AppContext.BaseDirectory;
            var dir = new DirectoryInfo(baseDir);

            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "SIGO.sln")))
            {
                dir = dir.Parent;
            }

            // Em desenvolvimento, manter comportamento atual (pasta Database da solução).
            if (dir != null)
            {
                var dbDirDev = Path.Combine(dir.FullName, "Database");
                Directory.CreateDirectory(dbDirDev);
                return Path.Combine(dbDirDev, DbFileName);
            }

            // Em instalação/publicação, permite diretório configurado no instalador.
            // O valor esperado é uma pasta (não o arquivo .db).
            var configuredDirectory = TryReadConfiguredDatabaseDirectoryFromRegistry();
            if (!string.IsNullOrWhiteSpace(configuredDirectory))
            {
                try
                {
                    var configuredDbDir = BuildDbDirectoryFromBase(configuredDirectory);
                    Directory.CreateDirectory(configuredDbDir);
                    if (CanWriteToDirectory(configuredDbDir))
                    {
                        return Path.Combine(configuredDbDir, DbFileName);
                    }
                }
                catch
                {
                    // Se o caminho configurado estiver inválido/inacessível,
                    // continua para fallback seguro em AppData.
                }
            }

            // Em produção/publicação, persistir no perfil do usuário para evitar
            // problemas de permissão ao escrever na pasta de instalação.
            var appDataRoot = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrWhiteSpace(appDataRoot))
            {
                appDataRoot = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            }

            var rootDir = string.IsNullOrWhiteSpace(appDataRoot) ? baseDir : appDataRoot;
            var dbDir = Path.Combine(rootDir, "SIGO", DbFolderName);
            Directory.CreateDirectory(dbDir);
            return Path.Combine(dbDir, DbFileName);
        }

        private static string BuildDbDirectoryFromBase(string configuredPath)
        {
            var trimmed = configuredPath.Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                return Path.Combine(AppContext.BaseDirectory, DbFolderName);
            }

            var leaf = Path.GetFileName(trimmed);
            if (string.Equals(leaf, DbFolderName, StringComparison.OrdinalIgnoreCase))
            {
                return trimmed;
            }

            return Path.Combine(trimmed, DbFolderName);
        }

        private static bool CanWriteToDirectory(string directory)
        {
            try
            {
                var testFile = Path.Combine(directory, "__sigo_write_test.tmp");
                File.WriteAllText(testFile, "ok", new UTF8Encoding(true));
                File.Delete(testFile);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string? TryReadConfiguredDatabaseDirectoryFromRegistry()
        {
            if (!OperatingSystem.IsWindows())
            {
                return null;
            }

            const string keyPath = @"SOFTWARE\SIGO";
            const string valueName = "DatabaseDirectory";

            try
            {
                using var hklm = Registry.LocalMachine.OpenSubKey(keyPath);
                var machineValue = hklm?.GetValue(valueName) as string;
                if (!string.IsNullOrWhiteSpace(machineValue))
                {
                    return machineValue.Trim();
                }
            }
            catch
            {
                // Ignora leitura de HKLM e segue para HKCU.
            }

            try
            {
                using var hkcu = Registry.CurrentUser.OpenSubKey(keyPath);
                var userValue = hkcu?.GetValue(valueName) as string;
                if (!string.IsNullOrWhiteSpace(userValue))
                {
                    return userValue.Trim();
                }
            }
            catch
            {
                // Sem configuração, retorna fallback.
            }

            return null;
        }

        /// <summary>
        /// Conecta ao banco de dados
        /// </summary>
        public void Connect()
        {
            if (_connection == null)
            {
                _connection = new SQLiteConnection(_connectionString);
                _connection.Open();
            }
        }

        /// <summary>
        /// Desconecta do banco de dados
        /// </summary>
        public void Disconnect()
        {
            if (_connection?.State == ConnectionState.Open)
            {
                _connection.Close();
            }
            _connection?.Dispose();
            _connection = null;
        }

        /// <summary>
        /// Inicia uma transação no banco de dados
        /// </summary>
        public SQLiteTransaction BeginTransaction()
        {
            Connect();
            return _connection!.BeginTransaction();
        }

        /// <summary>
        /// Executa um comando SQL que não retorna dados
        /// </summary>
        public int ExecuteCommand(string sql, params (string, object?)[] parameters)
        {
            Connect();
            using (var cmd = _connection!.CreateCommand())
            {
                cmd.CommandText = sql;
                foreach (var (paramName, paramValue) in parameters)
                {
                    cmd.Parameters.AddWithValue(paramName, NormalizeParameterValue(paramValue));
                }

                try
                {
                    LogSql($"[DB][ExecuteCommand] SQL: {sql}");
                    LogSqlParameters(parameters);
                }
                catch { }

                return cmd.ExecuteNonQuery();
            }
        }

        /// <summary>
        /// Executa um comando SQL dentro de uma transação existente
        /// </summary>
        public int ExecuteCommandWithTransaction(string sql, SQLiteTransaction transaction, params (string, object?)[] parameters)
        {
            using (var cmd = transaction.Connection.CreateCommand())
            {
                cmd.CommandText = sql;
                cmd.Transaction = transaction;
                foreach (var (paramName, paramValue) in parameters)
                {
                    cmd.Parameters.AddWithValue(paramName, NormalizeParameterValue(paramValue));
                }

                try
                {
                    LogSql($"[DB][ExecuteCommandTrans] SQL: {sql}");
                }
                catch { }

                return cmd.ExecuteNonQuery();
            }
        }

        /// <summary>
        /// Executa um query que retorna dados
        /// </summary>
        public DataTable ExecuteQuery(string sql, params (string, object?)[] parameters)
        {
            Connect();
            using (var cmd = _connection!.CreateCommand())
            {
                cmd.CommandText = sql;
                foreach (var (paramName, paramValue) in parameters)
                {
                    cmd.Parameters.AddWithValue(paramName, NormalizeParameterValue(paramValue));
                }

                try
                {
                    LogSql($"[DB][ExecuteQuery] SQL: {sql}");
                    LogSqlParameters(parameters);
                }
                catch { }

                var adapter = new SQLiteDataAdapter(cmd);
                var dt = new DataTable();
                adapter.Fill(dt);
                LogSql($"[DB][ExecuteQuery] RowsReturned: {dt.Rows.Count}");
                return dt;
            }
        }

        /// <summary>
        /// Executa uma query e retorna um valor escalar
        /// </summary>
        public object? ExecuteScalar(string sql, params (string, object?)[] parameters)
        {
            Connect();
            using (var cmd = _connection!.CreateCommand())
            {
                cmd.CommandText = sql;
                foreach (var (paramName, paramValue) in parameters)
                {
                    cmd.Parameters.AddWithValue(paramName, NormalizeParameterValue(paramValue));
                }
                try
                {
                    LogSql($"[DB][ExecuteScalar] SQL: {sql}");
                    LogSqlParameters(parameters);
                }
                catch { }

                var result = cmd.ExecuteScalar();
                LogSql($"[DB][ExecuteScalar] Result: {(result == null ? "<null>" : result)}");
                return result;
            }
        }

        private static object NormalizeParameterValue(object? paramValue)
        {
            if (paramValue == null) return DBNull.Value;

            if (paramValue is decimal dec)
            {
                return Convert.ToDouble(dec);
            }

            return paramValue;
        }

        /// <summary>
        /// Inicializa o banco de dados criando as tabelas necessárias
        /// </summary>
        public void InitializeDatabase()
        {
            CreateSystemTables();
            CreateOperationalTables();
                        CreatePreCalculatedTables();
            CreateRdoConsolidatedArtifactsTables();
            CreateGeneratorHistoryTables(); // Criar tabelas individuais para os 20 motores
            CreateUtilityHistoryTable(); // Criar tabela de histórico para BAA, BAO, BAE, AEB, PCA
            MigrateMissingColumns(); // Adicionar colunas faltantes em tabelas existentes
            EnsureUserManagementTables(); // Garantir que tabelas do novo sistema de usuários existam
            CreateSafetyTables(); // Tabelas para o Painel de Segurança (SSMA)
            EnsureDefaultOperationalSettingsData(); // Garantir configurações operacionais padrão
        }

        private void CreateRdoConsolidatedArtifactsTables()
        {
            // Espelho consolidado do HTML final por data/tipo de relatório
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS rdo_consolidated_mirror (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    report_type INTEGER NOT NULL,
                    template_name TEXT NOT NULL,
                    html_content TEXT NOT NULL,
                    source_hash TEXT,
                    timestamp_criacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                    timestamp_atualizacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                    UNIQUE(data_operacional, report_type)
                )
            ");
            CreateIndex("idx_rdo_mirror_date_type", "rdo_consolidated_mirror", "data_operacional, report_type");

            // Facts por ID do relatório (espelho tabular para histórico e consultas por métrica)
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS rdo_metric_facts (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    report_type INTEGER NOT NULL,
                    element_id TEXT NOT NULL,
                    element_canonical TEXT,
                    element_friendly TEXT,
                    value_text TEXT,
                    value_numeric DECIMAL,
                    ug_numero INTEGER,
                    metric_group TEXT,
                    unidade TEXT,
                    origem TEXT DEFAULT 'RDO_MIRROR',
                    timestamp_criacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                    UNIQUE(data_operacional, report_type, element_id)
                )
            ");
            CreateIndex("idx_metric_facts_date_id", "rdo_metric_facts", "data_operacional, element_id");
            CreateIndex("idx_metric_facts_date_canonical", "rdo_metric_facts", "data_operacional, element_canonical");
            CreateIndex("idx_metric_facts_ug_date", "rdo_metric_facts", "ug_numero, data_operacional");
        }

                private void CreatePreCalculatedTables()
                {
                        ExecuteCommand(@"
                                CREATE TABLE IF NOT EXISTS rdo_pre_calculated_daily (
                                        id INTEGER PRIMARY KEY,
                                        data_operacional DATE NOT NULL,
                                        ug_numero INTEGER NOT NULL,
                                        kwh_leitura DECIMAL,
                                        kwh_anterior DECIMAL,
                                        kwh_mes_inicio DECIMAL,
                                        kwh_delta_dia DECIMAL,
                                        kwh_acum_mes DECIMAL,
                                        hmr_leitura DECIMAL,
                                        hmr_anterior DECIMAL,
                                        hmr_mes_inicio DECIMAL,
                                        hmr_delta_dia DECIMAL,
                                        hmr_acum_mes DECIMAL,
                                        engine_starts_leitura INTEGER,
                                        engine_starts_anterior INTEGER,
                                        engine_starts_delta INTEGER,
                                        combustivel_delta_dia DECIMAL,
                                        combustivel_acum_mes DECIMAL,
                                        fluxometro_leitura DECIMAL,
                                        oleo_delta_dia DECIMAL,
                                        oleo_acum_mes DECIMAL,
                                        lavagem_turbina INTEGER,
                                        is_preview BOOLEAN DEFAULT 0,
                                        is_from_import BOOLEAN DEFAULT 0,
                                        timestamp_criacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                                        timestamp_atualizacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                                        UNIQUE(data_operacional, ug_numero, is_preview)
                                )
                        ");

                        CreateIndex("idx_pre_calc_data_ug", "rdo_pre_calculated_daily", "data_operacional, ug_numero");
                        CreateIndex("idx_pre_calc_ug_data", "rdo_pre_calculated_daily", "ug_numero, data_operacional");

                        ExecuteCommand("DROP TRIGGER IF EXISTS trg_precalc_from_generator_insert");
                        ExecuteCommand(@"
                                CREATE TRIGGER trg_precalc_from_generator_insert
                                AFTER INSERT ON GeneratorReadings
                                BEGIN
                                        DELETE FROM rdo_pre_calculated_daily
                                        WHERE data_operacional = (SELECT DATE(reading_date) FROM MidnightReadingSessions WHERE id = NEW.session_id)
                                          AND ug_numero = NEW.generator_number
                                          AND is_preview = (SELECT CASE WHEN COALESCE(is_completed, 0) = 1 THEN 0 ELSE 1 END FROM MidnightReadingSessions WHERE id = NEW.session_id);

                                        INSERT INTO rdo_pre_calculated_daily
                                        (
                                                data_operacional, ug_numero,
                                                kwh_leitura, kwh_anterior, kwh_mes_inicio, kwh_delta_dia, kwh_acum_mes,
                                                hmr_leitura, hmr_anterior, hmr_mes_inicio, hmr_delta_dia, hmr_acum_mes,
                                                engine_starts_leitura, engine_starts_anterior, engine_starts_delta,
                                                combustivel_delta_dia, combustivel_acum_mes, fluxometro_leitura,
                                                oleo_delta_dia, oleo_acum_mes, lavagem_turbina,
                                                is_preview, is_from_import, timestamp_atualizacao
                                        )
                                        SELECT
                                                DATE(s.reading_date),
                                                NEW.generator_number,
                                                NEW.gen_kwh,
                                                (
                                                        SELECT g_prev.gen_kwh
                                                        FROM GeneratorReadings g_prev
                                                        JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                        WHERE g_prev.generator_number = NEW.generator_number
                                                            AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                        ORDER BY DATE(s_prev.reading_date) DESC
                                                        LIMIT 1
                                                ),
                                                (
                                                        SELECT g_m.gen_kwh
                                                        FROM GeneratorReadings g_m
                                                        JOIN MidnightReadingSessions s_m ON s_m.id = g_m.session_id
                                                        WHERE g_m.generator_number = NEW.generator_number
                                                            AND DATE(s_m.reading_date) >= DATE(s.reading_date, 'start of month')
                                                            AND DATE(s_m.reading_date) <= DATE(s.reading_date)
                                                        ORDER BY DATE(s_m.reading_date) ASC
                                                        LIMIT 1
                                                ),
                                                MAX(0, COALESCE(NEW.gen_kwh, 0) - COALESCE((
                                                        SELECT g_prev.gen_kwh
                                                        FROM GeneratorReadings g_prev
                                                        JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                        WHERE g_prev.generator_number = NEW.generator_number
                                                            AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                        ORDER BY DATE(s_prev.reading_date) DESC
                                                        LIMIT 1
                                                ), 0)),
                                                MAX(0, COALESCE(NEW.gen_kwh, 0) - COALESCE((
                                                        SELECT g_m.gen_kwh
                                                        FROM GeneratorReadings g_m
                                                        JOIN MidnightReadingSessions s_m ON s_m.id = g_m.session_id
                                                        WHERE g_m.generator_number = NEW.generator_number
                                                            AND DATE(s_m.reading_date) >= DATE(s.reading_date, 'start of month')
                                                            AND DATE(s_m.reading_date) <= DATE(s.reading_date)
                                                        ORDER BY DATE(s_m.reading_date) ASC
                                                        LIMIT 1
                                                ), 0)),
                                                NEW.hmr_1,
                                                (
                                                        SELECT g_prev.hmr_1
                                                        FROM GeneratorReadings g_prev
                                                        JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                        WHERE g_prev.generator_number = NEW.generator_number
                                                            AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                        ORDER BY DATE(s_prev.reading_date) DESC
                                                        LIMIT 1
                                                ),
                                                (
                                                        SELECT g_m.hmr_1
                                                        FROM GeneratorReadings g_m
                                                        JOIN MidnightReadingSessions s_m ON s_m.id = g_m.session_id
                                                        WHERE g_m.generator_number = NEW.generator_number
                                                            AND DATE(s_m.reading_date) >= DATE(s.reading_date, 'start of month')
                                                            AND DATE(s_m.reading_date) <= DATE(s.reading_date)
                                                        ORDER BY DATE(s_m.reading_date) ASC
                                                        LIMIT 1
                                                ),
                                                MAX(0, COALESCE(NEW.hmr_1, 0) - COALESCE((
                                                        SELECT g_prev.hmr_1
                                                        FROM GeneratorReadings g_prev
                                                        JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                        WHERE g_prev.generator_number = NEW.generator_number
                                                            AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                        ORDER BY DATE(s_prev.reading_date) DESC
                                                        LIMIT 1
                                                ), 0)),
                                                MAX(0, COALESCE(NEW.hmr_1, 0) - COALESCE((
                                                        SELECT g_m.hmr_1
                                                        FROM GeneratorReadings g_m
                                                        JOIN MidnightReadingSessions s_m ON s_m.id = g_m.session_id
                                                        WHERE g_m.generator_number = NEW.generator_number
                                                            AND DATE(s_m.reading_date) >= DATE(s.reading_date, 'start of month')
                                                            AND DATE(s_m.reading_date) <= DATE(s.reading_date)
                                                        ORDER BY DATE(s_m.reading_date) ASC
                                                        LIMIT 1
                                                ), 0)),
                                                NEW.numero_partidas,
                                                (
                                                        SELECT g_prev.numero_partidas
                                                        FROM GeneratorReadings g_prev
                                                        JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                        WHERE g_prev.generator_number = NEW.generator_number
                                                            AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                        ORDER BY DATE(s_prev.reading_date) DESC
                                                        LIMIT 1
                                                ),
                                                MAX(0, COALESCE(NEW.numero_partidas, 0) - COALESCE((
                                                        SELECT g_prev.numero_partidas
                                                        FROM GeneratorReadings g_prev
                                                        JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                        WHERE g_prev.generator_number = NEW.generator_number
                                                            AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                        ORDER BY DATE(s_prev.reading_date) DESC
                                                        LIMIT 1
                                                ), 0)),
                                                MAX(0, COALESCE(NEW.consumo_combustivel_s01, 0) - COALESCE((
                                                    SELECT g_prev.consumo_combustivel_s01
                                                    FROM GeneratorReadings g_prev
                                                    JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                    WHERE g_prev.generator_number = NEW.generator_number
                                                        AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                    ORDER BY DATE(s_prev.reading_date) DESC
                                                    LIMIT 1
                                                ), 0)),
                                                MAX(0, COALESCE(NEW.consumo_combustivel_s01, 0) - COALESCE((
                                                    SELECT g_prev_month.consumo_combustivel_s01
                                                    FROM GeneratorReadings g_prev_month
                                                    JOIN MidnightReadingSessions s_prev_month ON s_prev_month.id = g_prev_month.session_id
                                                    WHERE g_prev_month.generator_number = NEW.generator_number
                                                      AND DATE(s_prev_month.reading_date) = DATE(s.reading_date, 'start of month', '-1 day')
                                                    LIMIT 1
                                                ), 0)),
                                                COALESCE(NEW.fluxometro_kg, 0),
                                                COALESCE(NEW.abastecimento_lub_oil_litros, 0),
                                                COALESCE(NEW.abastecimento_lub_oil_litros, 0),
                                                COALESCE(NEW.lavagem_turbina, 0),
                                                CASE WHEN COALESCE(s.is_completed, 0) = 1 THEN 0 ELSE 1 END,
                                                0,
                                                CURRENT_TIMESTAMP
                                        FROM MidnightReadingSessions s
                                        WHERE s.id = NEW.session_id;
                                END
                        ");

                        ExecuteCommand("DROP TRIGGER IF EXISTS trg_precalc_from_generator_update");
                        ExecuteCommand(@"
                                CREATE TRIGGER trg_precalc_from_generator_update
                                AFTER UPDATE ON GeneratorReadings
                                BEGIN
                                        DELETE FROM rdo_pre_calculated_daily
                                        WHERE data_operacional = (SELECT DATE(reading_date) FROM MidnightReadingSessions WHERE id = NEW.session_id)
                                          AND ug_numero = NEW.generator_number
                                          AND is_preview = (SELECT CASE WHEN COALESCE(is_completed, 0) = 1 THEN 0 ELSE 1 END FROM MidnightReadingSessions WHERE id = NEW.session_id);

                                        INSERT INTO rdo_pre_calculated_daily
                                        (
                                                data_operacional, ug_numero,
                                                kwh_leitura, kwh_anterior, kwh_mes_inicio, kwh_delta_dia, kwh_acum_mes,
                                                hmr_leitura, hmr_anterior, hmr_mes_inicio, hmr_delta_dia, hmr_acum_mes,
                                                engine_starts_leitura, engine_starts_anterior, engine_starts_delta,
                                                combustivel_delta_dia, combustivel_acum_mes, fluxometro_leitura,
                                                oleo_delta_dia, oleo_acum_mes, lavagem_turbina,
                                                is_preview, is_from_import, timestamp_atualizacao
                                        )
                                        SELECT
                                                DATE(s.reading_date),
                                                NEW.generator_number,
                                                NEW.gen_kwh,
                                                (
                                                        SELECT g_prev.gen_kwh
                                                        FROM GeneratorReadings g_prev
                                                        JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                        WHERE g_prev.generator_number = NEW.generator_number
                                                            AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                        ORDER BY DATE(s_prev.reading_date) DESC
                                                        LIMIT 1
                                                ),
                                                (
                                                        SELECT g_m.gen_kwh
                                                        FROM GeneratorReadings g_m
                                                        JOIN MidnightReadingSessions s_m ON s_m.id = g_m.session_id
                                                        WHERE g_m.generator_number = NEW.generator_number
                                                            AND DATE(s_m.reading_date) >= DATE(s.reading_date, 'start of month')
                                                            AND DATE(s_m.reading_date) <= DATE(s.reading_date)
                                                        ORDER BY DATE(s_m.reading_date) ASC
                                                        LIMIT 1
                                                ),
                                                MAX(0, COALESCE(NEW.gen_kwh, 0) - COALESCE((
                                                        SELECT g_prev.gen_kwh
                                                        FROM GeneratorReadings g_prev
                                                        JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                        WHERE g_prev.generator_number = NEW.generator_number
                                                            AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                        ORDER BY DATE(s_prev.reading_date) DESC
                                                        LIMIT 1
                                                ), 0)),
                                                MAX(0, COALESCE(NEW.gen_kwh, 0) - COALESCE((
                                                        SELECT g_m.gen_kwh
                                                        FROM GeneratorReadings g_m
                                                        JOIN MidnightReadingSessions s_m ON s_m.id = g_m.session_id
                                                        WHERE g_m.generator_number = NEW.generator_number
                                                            AND DATE(s_m.reading_date) >= DATE(s.reading_date, 'start of month')
                                                            AND DATE(s_m.reading_date) <= DATE(s.reading_date)
                                                        ORDER BY DATE(s_m.reading_date) ASC
                                                        LIMIT 1
                                                ), 0)),
                                                NEW.hmr_1,
                                                (
                                                        SELECT g_prev.hmr_1
                                                        FROM GeneratorReadings g_prev
                                                        JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                        WHERE g_prev.generator_number = NEW.generator_number
                                                            AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                        ORDER BY DATE(s_prev.reading_date) DESC
                                                        LIMIT 1
                                                ),
                                                (
                                                        SELECT g_m.hmr_1
                                                        FROM GeneratorReadings g_m
                                                        JOIN MidnightReadingSessions s_m ON s_m.id = g_m.session_id
                                                        WHERE g_m.generator_number = NEW.generator_number
                                                            AND DATE(s_m.reading_date) >= DATE(s.reading_date, 'start of month')
                                                            AND DATE(s_m.reading_date) <= DATE(s.reading_date)
                                                        ORDER BY DATE(s_m.reading_date) ASC
                                                        LIMIT 1
                                                ),
                                                MAX(0, COALESCE(NEW.hmr_1, 0) - COALESCE((
                                                        SELECT g_prev.hmr_1
                                                        FROM GeneratorReadings g_prev
                                                        JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                        WHERE g_prev.generator_number = NEW.generator_number
                                                            AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                        ORDER BY DATE(s_prev.reading_date) DESC
                                                        LIMIT 1
                                                ), 0)),
                                                MAX(0, COALESCE(NEW.hmr_1, 0) - COALESCE((
                                                        SELECT g_m.hmr_1
                                                        FROM GeneratorReadings g_m
                                                        JOIN MidnightReadingSessions s_m ON s_m.id = g_m.session_id
                                                        WHERE g_m.generator_number = NEW.generator_number
                                                            AND DATE(s_m.reading_date) >= DATE(s.reading_date, 'start of month')
                                                            AND DATE(s_m.reading_date) <= DATE(s.reading_date)
                                                        ORDER BY DATE(s_m.reading_date) ASC
                                                        LIMIT 1
                                                ), 0)),
                                                NEW.numero_partidas,
                                                (
                                                        SELECT g_prev.numero_partidas
                                                        FROM GeneratorReadings g_prev
                                                        JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                        WHERE g_prev.generator_number = NEW.generator_number
                                                            AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                        ORDER BY DATE(s_prev.reading_date) DESC
                                                        LIMIT 1
                                                ),
                                                MAX(0, COALESCE(NEW.numero_partidas, 0) - COALESCE((
                                                        SELECT g_prev.numero_partidas
                                                        FROM GeneratorReadings g_prev
                                                        JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                        WHERE g_prev.generator_number = NEW.generator_number
                                                            AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                        ORDER BY DATE(s_prev.reading_date) DESC
                                                        LIMIT 1
                                                ), 0)),
                                                MAX(0, COALESCE(NEW.consumo_combustivel_s01, 0) - COALESCE((
                                                    SELECT g_prev.consumo_combustivel_s01
                                                    FROM GeneratorReadings g_prev
                                                    JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                    WHERE g_prev.generator_number = NEW.generator_number
                                                        AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                    ORDER BY DATE(s_prev.reading_date) DESC
                                                    LIMIT 1
                                                ), 0)),
                                                MAX(0, COALESCE(NEW.consumo_combustivel_s01, 0) - COALESCE((
                                                    SELECT g_prev_month.consumo_combustivel_s01
                                                    FROM GeneratorReadings g_prev_month
                                                    JOIN MidnightReadingSessions s_prev_month ON s_prev_month.id = g_prev_month.session_id
                                                    WHERE g_prev_month.generator_number = NEW.generator_number
                                                      AND DATE(s_prev_month.reading_date) = DATE(s.reading_date, 'start of month', '-1 day')
                                                    LIMIT 1
                                                ), 0)),
                                                COALESCE(NEW.fluxometro_kg, 0),
                                                COALESCE(NEW.abastecimento_lub_oil_litros, 0),
                                                COALESCE(NEW.abastecimento_lub_oil_litros, 0),
                                                COALESCE(NEW.lavagem_turbina, 0),
                                                CASE WHEN COALESCE(s.is_completed, 0) = 1 THEN 0 ELSE 1 END,
                                                0,
                                                CURRENT_TIMESTAMP
                                        FROM MidnightReadingSessions s
                                        WHERE s.id = NEW.session_id;
                                END
                        ");

                        // ============================================
                        // FASE 2: Tabelas de Combustível e Óleo por UG
                        // ============================================

                        // Tabela: rdo_fuel_flux_per_generator
                        ExecuteCommand(@"
                                CREATE TABLE IF NOT EXISTS rdo_fuel_flux_per_generator (
                                        id INTEGER PRIMARY KEY,
                                        data_operacional DATE NOT NULL,
                                        ug_numero INTEGER NOT NULL,
                                        wois_sum_dia DECIMAL,
                                        sfoc_dia DECIMAL,
                                        fluxometro_leitura_kg DECIMAL,
                                        sfoc_acum_mes DECIMAL,
                                        combustivel_acum_mes_kg DECIMAL,
                                        is_preview BOOLEAN DEFAULT 0,
                                        is_from_import BOOLEAN DEFAULT 0,
                                        timestamp_criacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                                        timestamp_atualizacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                                        UNIQUE(data_operacional, ug_numero, is_preview)
                                )
                        ");
                        CreateIndex("idx_fuel_flux_data_ug", "rdo_fuel_flux_per_generator", "data_operacional, ug_numero");

                        // Trigger: rdo_fuel_flux_per_generator from GeneratorReadings (INSERT)
                        ExecuteCommand("DROP TRIGGER IF EXISTS trg_fuel_flux_from_generator_insert");
                        ExecuteCommand(@"
                                CREATE TRIGGER trg_fuel_flux_from_generator_insert
                                AFTER INSERT ON GeneratorReadings
                                BEGIN
                                        DELETE FROM rdo_fuel_flux_per_generator
                                        WHERE data_operacional = (SELECT DATE(reading_date) FROM MidnightReadingSessions WHERE id = NEW.session_id)
                                          AND ug_numero = NEW.generator_number
                                          AND is_preview = (SELECT CASE WHEN COALESCE(is_completed, 0) = 1 THEN 0 ELSE 1 END FROM MidnightReadingSessions WHERE id = NEW.session_id);

                                        INSERT INTO rdo_fuel_flux_per_generator
                                        (data_operacional, ug_numero, wois_sum_dia, sfoc_dia, fluxometro_leitura_kg, 
                                         sfoc_acum_mes, combustivel_acum_mes_kg, is_preview, timestamp_atualizacao)
                                        SELECT
                                                DATE(s.reading_date),
                                                NEW.generator_number,
                                                MAX(0, COALESCE(NEW.consumo_combustivel_s01, 0) - COALESCE((
                                                        SELECT g_prev.consumo_combustivel_s01
                                                        FROM GeneratorReadings g_prev
                                                        JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                        WHERE g_prev.generator_number = NEW.generator_number
                                                            AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                        ORDER BY DATE(s_prev.reading_date) DESC
                                                        LIMIT 1
                                                ), 0)),
                                                CASE WHEN MAX(0, COALESCE(NEW.gen_kwh, 0) - COALESCE((
                                                        SELECT g_prev.gen_kwh
                                                        FROM GeneratorReadings g_prev
                                                        JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                        WHERE g_prev.generator_number = NEW.generator_number
                                                            AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                        ORDER BY DATE(s_prev.reading_date) DESC
                                                        LIMIT 1
                                                ), 0)) > 0
                                                     THEN MAX(0, COALESCE(NEW.consumo_combustivel_s01, 0) - COALESCE((
                                                            SELECT g_prev.consumo_combustivel_s01
                                                            FROM GeneratorReadings g_prev
                                                            JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                            WHERE g_prev.generator_number = NEW.generator_number
                                                                AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                            ORDER BY DATE(s_prev.reading_date) DESC
                                                            LIMIT 1
                                                     ), 0)) / (MAX(0, COALESCE(NEW.gen_kwh, 0) - COALESCE((
                                                            SELECT g_prev.gen_kwh
                                                            FROM GeneratorReadings g_prev
                                                            JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                            WHERE g_prev.generator_number = NEW.generator_number
                                                                AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                            ORDER BY DATE(s_prev.reading_date) DESC
                                                            LIMIT 1
                                                     ), 0)) / 1000.0)
                                                     ELSE 0 END,
                                                COALESCE(NEW.fluxometro_kg, 0),
                                                CASE WHEN MAX(0, COALESCE(NEW.gen_kwh, 0) - COALESCE((
                                                        SELECT g_prev_month.gen_kwh
                                                        FROM GeneratorReadings g_prev_month
                                                        JOIN MidnightReadingSessions s_prev_month ON s_prev_month.id = g_prev_month.session_id
                                                        WHERE g_prev_month.generator_number = NEW.generator_number
                                                          AND DATE(s_prev_month.reading_date) = DATE(s.reading_date, 'start of month', '-1 day')
                                                        LIMIT 1
                                                ), 0)) > 0 THEN
                                                    MAX(0, COALESCE(NEW.consumo_combustivel_s01, 0) - COALESCE((
                                                        SELECT g_prev_month.consumo_combustivel_s01
                                                        FROM GeneratorReadings g_prev_month
                                                        JOIN MidnightReadingSessions s_prev_month ON s_prev_month.id = g_prev_month.session_id
                                                        WHERE g_prev_month.generator_number = NEW.generator_number
                                                          AND DATE(s_prev_month.reading_date) = DATE(s.reading_date, 'start of month', '-1 day')
                                                        LIMIT 1
                                                    ), 0)) / (MAX(0, COALESCE(NEW.gen_kwh, 0) - COALESCE((
                                                        SELECT g_prev_month.gen_kwh
                                                        FROM GeneratorReadings g_prev_month
                                                        JOIN MidnightReadingSessions s_prev_month ON s_prev_month.id = g_prev_month.session_id
                                                        WHERE g_prev_month.generator_number = NEW.generator_number
                                                          AND DATE(s_prev_month.reading_date) = DATE(s.reading_date, 'start of month', '-1 day')
                                                        LIMIT 1
                                                    ), 0)) / 1000.0)
                                                ELSE 0 END,
                                                MAX(0, COALESCE(NEW.consumo_combustivel_s01, 0) - COALESCE((
                                                        SELECT g_prev_month.consumo_combustivel_s01
                                                        FROM GeneratorReadings g_prev_month
                                                        JOIN MidnightReadingSessions s_prev_month ON s_prev_month.id = g_prev_month.session_id
                                                        WHERE g_prev_month.generator_number = NEW.generator_number
                                                          AND DATE(s_prev_month.reading_date) = DATE(s.reading_date, 'start of month', '-1 day')
                                                        LIMIT 1
                                                ), 0)),
                                                CASE WHEN COALESCE(s.is_completed, 0) = 1 THEN 0 ELSE 1 END,
                                                CURRENT_TIMESTAMP
                                        FROM MidnightReadingSessions s
                                        WHERE s.id = NEW.session_id;
                                END
                        ");

                        // Trigger: rdo_fuel_flux_per_generator from GeneratorReadings (UPDATE)
                        ExecuteCommand("DROP TRIGGER IF EXISTS trg_fuel_flux_from_generator_update");
                        ExecuteCommand(@"
                                CREATE TRIGGER trg_fuel_flux_from_generator_update
                                AFTER UPDATE ON GeneratorReadings
                                BEGIN
                                        DELETE FROM rdo_fuel_flux_per_generator
                                        WHERE data_operacional = (SELECT DATE(reading_date) FROM MidnightReadingSessions WHERE id = NEW.session_id)
                                          AND ug_numero = NEW.generator_number
                                          AND is_preview = (SELECT CASE WHEN COALESCE(is_completed, 0) = 1 THEN 0 ELSE 1 END FROM MidnightReadingSessions WHERE id = NEW.session_id);

                                        INSERT INTO rdo_fuel_flux_per_generator
                                        (data_operacional, ug_numero, wois_sum_dia, sfoc_dia, fluxometro_leitura_kg, 
                                         sfoc_acum_mes, combustivel_acum_mes_kg, is_preview, timestamp_atualizacao)
                                        SELECT
                                                DATE(s.reading_date),
                                                NEW.generator_number,
                                                MAX(0, COALESCE(NEW.consumo_combustivel_s01, 0) - COALESCE((
                                                        SELECT g_prev.consumo_combustivel_s01
                                                        FROM GeneratorReadings g_prev
                                                        JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                        WHERE g_prev.generator_number = NEW.generator_number
                                                            AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                        ORDER BY DATE(s_prev.reading_date) DESC
                                                        LIMIT 1
                                                ), 0)),
                                                CASE WHEN MAX(0, COALESCE(NEW.gen_kwh, 0) - COALESCE((
                                                        SELECT g_prev.gen_kwh
                                                        FROM GeneratorReadings g_prev
                                                        JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                        WHERE g_prev.generator_number = NEW.generator_number
                                                            AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                        ORDER BY DATE(s_prev.reading_date) DESC
                                                        LIMIT 1
                                                ), 0)) > 0
                                                     THEN MAX(0, COALESCE(NEW.consumo_combustivel_s01, 0) - COALESCE((
                                                            SELECT g_prev.consumo_combustivel_s01
                                                            FROM GeneratorReadings g_prev
                                                            JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                            WHERE g_prev.generator_number = NEW.generator_number
                                                                AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                            ORDER BY DATE(s_prev.reading_date) DESC
                                                            LIMIT 1
                                                     ), 0)) / (MAX(0, COALESCE(NEW.gen_kwh, 0) - COALESCE((
                                                            SELECT g_prev.gen_kwh
                                                            FROM GeneratorReadings g_prev
                                                            JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                            WHERE g_prev.generator_number = NEW.generator_number
                                                                AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                            ORDER BY DATE(s_prev.reading_date) DESC
                                                            LIMIT 1
                                                     ), 0)) / 1000.0)
                                                     ELSE 0 END,
                                                COALESCE(NEW.fluxometro_kg, 0),
                                                CASE WHEN MAX(0, COALESCE(NEW.gen_kwh, 0) - COALESCE((
                                                        SELECT g_prev_month.gen_kwh
                                                        FROM GeneratorReadings g_prev_month
                                                        JOIN MidnightReadingSessions s_prev_month ON s_prev_month.id = g_prev_month.session_id
                                                        WHERE g_prev_month.generator_number = NEW.generator_number
                                                          AND DATE(s_prev_month.reading_date) = DATE(s.reading_date, 'start of month', '-1 day')
                                                        LIMIT 1
                                                ), 0)) > 0 THEN
                                                    MAX(0, COALESCE(NEW.consumo_combustivel_s01, 0) - COALESCE((
                                                        SELECT g_prev_month.consumo_combustivel_s01
                                                        FROM GeneratorReadings g_prev_month
                                                        JOIN MidnightReadingSessions s_prev_month ON s_prev_month.id = g_prev_month.session_id
                                                        WHERE g_prev_month.generator_number = NEW.generator_number
                                                          AND DATE(s_prev_month.reading_date) = DATE(s.reading_date, 'start of month', '-1 day')
                                                        LIMIT 1
                                                    ), 0)) / (MAX(0, COALESCE(NEW.gen_kwh, 0) - COALESCE((
                                                        SELECT g_prev_month.gen_kwh
                                                        FROM GeneratorReadings g_prev_month
                                                        JOIN MidnightReadingSessions s_prev_month ON s_prev_month.id = g_prev_month.session_id
                                                        WHERE g_prev_month.generator_number = NEW.generator_number
                                                          AND DATE(s_prev_month.reading_date) = DATE(s.reading_date, 'start of month', '-1 day')
                                                        LIMIT 1
                                                    ), 0)) / 1000.0)
                                                ELSE 0 END,
                                                MAX(0, COALESCE(NEW.consumo_combustivel_s01, 0) - COALESCE((
                                                        SELECT g_prev_month.consumo_combustivel_s01
                                                        FROM GeneratorReadings g_prev_month
                                                        JOIN MidnightReadingSessions s_prev_month ON s_prev_month.id = g_prev_month.session_id
                                                        WHERE g_prev_month.generator_number = NEW.generator_number
                                                          AND DATE(s_prev_month.reading_date) = DATE(s.reading_date, 'start of month', '-1 day')
                                                        LIMIT 1
                                                ), 0)),
                                                CASE WHEN COALESCE(s.is_completed, 0) = 1 THEN 0 ELSE 1 END,
                                                CURRENT_TIMESTAMP
                                        FROM MidnightReadingSessions s
                                        WHERE s.id = NEW.session_id;
                                END
                        ");

                        // Tabela: rdo_oil_consumption_per_generator
                        ExecuteCommand(@"
                                CREATE TABLE IF NOT EXISTS rdo_oil_consumption_per_generator (
                                        id INTEGER PRIMARY KEY,
                                        data_operacional DATE NOT NULL,
                                        ug_numero INTEGER NOT NULL,
                                        nivel_carter_cm DECIMAL,
                                        var_carter_cm DECIMAL,
                                        consumo_litros_dia DECIMAL,
                                        relacao_l_kw DECIMAL,
                                        completado_litros DECIMAL,
                                        completado_litros_mes DECIMAL,
                                        sloc_dia DECIMAL,
                                        is_preview BOOLEAN DEFAULT 0,
                                        is_from_import BOOLEAN DEFAULT 0,
                                        timestamp_criacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                                        timestamp_atualizacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                                        UNIQUE(data_operacional, ug_numero, is_preview)
                                )
                        ");
                        CreateIndex("idx_oil_cons_data_ug", "rdo_oil_consumption_per_generator", "data_operacional, ug_numero");

                        // Trigger: rdo_oil_consumption_per_generator from GeneratorReadings (INSERT)
                        ExecuteCommand("DROP TRIGGER IF EXISTS trg_oil_cons_from_generator_insert");
                        ExecuteCommand(@"
                                CREATE TRIGGER trg_oil_cons_from_generator_insert
                                AFTER INSERT ON GeneratorReadings
                                BEGIN
                                        DELETE FROM rdo_oil_consumption_per_generator
                                        WHERE data_operacional = (SELECT DATE(reading_date) FROM MidnightReadingSessions WHERE id = NEW.session_id)
                                          AND ug_numero = NEW.generator_number
                                          AND is_preview = (SELECT CASE WHEN COALESCE(is_completed, 0) = 1 THEN 0 ELSE 1 END FROM MidnightReadingSessions WHERE id = NEW.session_id);

                                        INSERT INTO rdo_oil_consumption_per_generator
                                        (data_operacional, ug_numero, nivel_carter_cm, var_carter_cm, consumo_litros_dia, relacao_l_kw, 
                                         completado_litros, completado_litros_mes, sloc_dia, is_preview, timestamp_atualizacao)
                                        SELECT
                                                DATE(s.reading_date),
                                                NEW.generator_number,
                                                COALESCE(NEW.nivel_carter_cm, 0),
                                                COALESCE(NEW.nivel_carter_cm, 0) - (COALESCE((
                                                        SELECT g_prev.nivel_carter_cm
                                                        FROM GeneratorReadings g_prev
                                                        JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                        WHERE g_prev.generator_number = NEW.generator_number
                                                            AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                        ORDER BY DATE(s_prev.reading_date) DESC
                                                        LIMIT 1
                                                ), COALESCE(NEW.nivel_carter_cm, 0)) + (COALESCE(NEW.abastecimento_lub_oil_litros, 0) / 66.0)),
                                                COALESCE(NEW.abastecimento_lub_oil_litros, 0),
                                                CASE WHEN COALESCE(NEW.gen_kwh, 0) > 0 
                                                     THEN COALESCE(NEW.abastecimento_lub_oil_litros, 0) / (COALESCE(NEW.gen_kwh, 0) / 1000.0)
                                                     ELSE 0 END,
                                                COALESCE(NEW.abastecimento_lub_oil_litros, 0),
                                                COALESCE((
                                                        SELECT SUM(g_sum.abastecimento_lub_oil_litros)
                                                        FROM GeneratorReadings g_sum
                                                        JOIN MidnightReadingSessions s_sum ON s_sum.id = g_sum.session_id
                                                        WHERE g_sum.generator_number = NEW.generator_number
                                                            AND strftime('%Y-%m', s_sum.reading_date) = strftime('%Y-%m', s.reading_date)
                                                            AND DATE(s_sum.reading_date) <= DATE(s.reading_date)
                                                ), 0),
                                                CASE WHEN COALESCE(NEW.gen_kwh, 0) > 0 
                                                     THEN COALESCE(NEW.abastecimento_lub_oil_litros, 0) / (COALESCE(NEW.gen_kwh, 0) / 1000.0) * 1000
                                                     ELSE 0 END,
                                                CASE WHEN COALESCE(s.is_completed, 0) = 1 THEN 0 ELSE 1 END,
                                                CURRENT_TIMESTAMP
                                        FROM MidnightReadingSessions s
                                        WHERE s.id = NEW.session_id;
                                END
                        ");

                        // Trigger: rdo_oil_consumption_per_generator from GeneratorReadings (UPDATE)
                        ExecuteCommand("DROP TRIGGER IF EXISTS trg_oil_cons_from_generator_update");
                        ExecuteCommand(@"
                                CREATE TRIGGER trg_oil_cons_from_generator_update
                                AFTER UPDATE ON GeneratorReadings
                                BEGIN
                                        DELETE FROM rdo_oil_consumption_per_generator
                                        WHERE data_operacional = (SELECT DATE(reading_date) FROM MidnightReadingSessions WHERE id = NEW.session_id)
                                          AND ug_numero = NEW.generator_number
                                          AND is_preview = (SELECT CASE WHEN COALESCE(is_completed, 0) = 1 THEN 0 ELSE 1 END FROM MidnightReadingSessions WHERE id = NEW.session_id);

                                        INSERT INTO rdo_oil_consumption_per_generator
                                        (data_operacional, ug_numero, nivel_carter_cm, var_carter_cm, consumo_litros_dia, relacao_l_kw, 
                                         completado_litros, completado_litros_mes, sloc_dia, is_preview, timestamp_atualizacao)
                                        SELECT
                                                DATE(s.reading_date),
                                                NEW.generator_number,
                                                COALESCE(NEW.nivel_carter_cm, 0),
                                                COALESCE(NEW.nivel_carter_cm, 0) - (COALESCE((
                                                        SELECT g_prev.nivel_carter_cm
                                                        FROM GeneratorReadings g_prev
                                                        JOIN MidnightReadingSessions s_prev ON s_prev.id = g_prev.session_id
                                                        WHERE g_prev.generator_number = NEW.generator_number
                                                            AND DATE(s_prev.reading_date) < DATE(s.reading_date)
                                                        ORDER BY DATE(s_prev.reading_date) DESC
                                                        LIMIT 1
                                                ), COALESCE(NEW.nivel_carter_cm, 0)) + (COALESCE(NEW.abastecimento_lub_oil_litros, 0) / 66.0)),
                                                COALESCE(NEW.abastecimento_lub_oil_litros, 0),
                                                CASE WHEN COALESCE(NEW.gen_kwh, 0) > 0 
                                                     THEN COALESCE(NEW.abastecimento_lub_oil_litros, 0) / (COALESCE(NEW.gen_kwh, 0) / 1000.0)
                                                     ELSE 0 END,
                                                COALESCE(NEW.abastecimento_lub_oil_litros, 0),
                                                COALESCE((
                                                        SELECT SUM(g_sum.abastecimento_lub_oil_litros)
                                                        FROM GeneratorReadings g_sum
                                                        JOIN MidnightReadingSessions s_sum ON s_sum.id = g_sum.session_id
                                                        WHERE g_sum.generator_number = NEW.generator_number
                                                            AND strftime('%Y-%m', s_sum.reading_date) = strftime('%Y-%m', s.reading_date)
                                                            AND DATE(s_sum.reading_date) <= DATE(s.reading_date)
                                                ), 0),
                                                CASE WHEN COALESCE(NEW.gen_kwh, 0) > 0 
                                                     THEN COALESCE(NEW.abastecimento_lub_oil_litros, 0) / (COALESCE(NEW.gen_kwh, 0) / 1000.0) * 1000
                                                     ELSE 0 END,
                                                CASE WHEN COALESCE(s.is_completed, 0) = 1 THEN 0 ELSE 1 END,
                                                CURRENT_TIMESTAMP
                                        FROM MidnightReadingSessions s
                                        WHERE s.id = NEW.session_id;
                                END
                        ");

                            // Tabela: rdo_energy_meter_daily (métricas diárias de medidores para histórico SADO)
                            ExecuteCommand(@"
                                CREATE TABLE IF NOT EXISTS rdo_energy_meter_daily (
                                    id INTEGER PRIMARY KEY,
                                    data_operacional DATE NOT NULL,
                                    meter_id TEXT NOT NULL,
                                    energia_dia_kwh DECIMAL,
                                    energia_dia_mwh DECIMAL,
                                    is_preview BOOLEAN DEFAULT 0,
                                    timestamp_atualizacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                                    UNIQUE(data_operacional, meter_id, is_preview)
                                )
                            ");
                            CreateIndex("idx_energy_meter_daily_date_meter", "rdo_energy_meter_daily", "data_operacional, meter_id");

                        // FASE 3+4: Tabela de Snapshot Geral do RDO por Data
                        // Cobre: Feeder HFO, Tanques, BAA/BAE, PAA Recebimentos,
                        //        Separadoras, Osmose, Borra, Segurança, Óleo estoque
                        // ============================================================
                        ExecuteCommand(@"
                                CREATE TABLE IF NOT EXISTS rdo_snapshot_geral (
                                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                                        data_operacional DATE NOT NULL,
                                        is_preview BOOLEAN DEFAULT 1,
                                        is_from_import BOOLEAN DEFAULT 0,

                                        -- SEÇÃO 1.1 - Energia Bruta
                                        total_geracao_bruta_kwh DECIMAL,
                                        total_acum_mes_bruta_kwh DECIMAL,

                                        -- SEÇÃO 1.2 - Energia Líquida
                                        total_geracao_liq_kwh DECIMAL,
                                        total_pot_liq_media DECIMAL,
                                        total_acum_mes_liq_kwh DECIMAL,
                                        
                                        -- SEÇÃO 1.3 - Consumo AEB/BAA
                                        baa901_consumo_kwh DECIMAL,
                                        baa901_pot_media DECIMAL,
                                        baa901_acum_mes_kwh DECIMAL,
                                        baa901_medidor DECIMAL,
                                        baa902_consumo_kwh DECIMAL,
                                        baa902_pot_media DECIMAL,
                                        baa902_acum_mes_kwh DECIMAL,
                                        baa902_medidor DECIMAL,
                                        baa903_consumo_kwh DECIMAL,
                                        baa903_pot_media DECIMAL,
                                        baa903_acum_mes_kwh DECIMAL,
                                        baa903_medidor DECIMAL,
                                        baa904_consumo_kwh DECIMAL,
                                        baa904_pot_media DECIMAL,
                                        baa904_acum_mes_kwh DECIMAL,
                                        baa904_medidor DECIMAL,
                                        total_consumo_mwh DECIMAL,
                                        total_consumo_pot_media DECIMAL,
                                        total_consumo_acum_mes DECIMAL,
                                        bae901_consumo_kwh DECIMAL,
                                        bae901_pot_media DECIMAL,
                                        bae901_acum_mes DECIMAL,
                                        bae901_medidor_final DECIMAL,
                                        bae901_medidor_inicial DECIMAL,

                                        -- SEÇÃO 2.2 - Feeder HFO (Fluxômetro Geral)
                                        feeder_hfo_final_kg DECIMAL,
                                        feeder_hfo_inicial_kg DECIMAL,
                                        feeder_hfo_consumo_kg DECIMAL,
                                        feeder_hfo_acum_mes_kg DECIMAL,
                                        total_hfo_sfoc DECIMAL,
                                        total_hfo_sfoc_kg_mwh DECIMAL,
                                        feeder_lfo_final_kg DECIMAL,
                                        feeder_lfo_inicial_kg DECIMAL,
                                        total_lfo_diferenca_final_kg DECIMAL,
                                        total_lfo_diferenca_inicial_kg DECIMAL,
                                        total_hfo_consumido DECIMAL,
                                        total_lfo_diferenca DECIMAL,
                                        total_lfo_fluxometro DECIMAL,
                                        lfo_transferido_caldeira_kg DECIMAL,
                                        lfo_transferido_caldeira_acum_mes_kg DECIMAL,
                                        lfo_transferido_incendio_kg DECIMAL,
                                        lfo_consumido_caldeira_kg DECIMAL,

                                        -- SEÇÃO 2.3 - Estoque HFO
                                        hfo_tq1_wois_final DECIMAL,
                                        hfo_tq1_wois_inicial DECIMAL,
                                        hfo_tq1_vol DECIMAL,
                                        hfo_tq1_lastro DECIMAL,
                                        hfo_tq1_regua_final DECIMAL,
                                        hfo_tq1_regua_inicial DECIMAL,
                                        hfo_tq1_autonomia DECIMAL,
                                        hfo_tq2_wois_final DECIMAL,
                                        hfo_tq2_wois_inicial DECIMAL,
                                        hfo_tq2_vol DECIMAL,
                                        hfo_tq2_lastro DECIMAL,
                                        hfo_tq2_regua_final DECIMAL,
                                        hfo_tq2_regua_inicial DECIMAL,
                                        hfo_tq2_autonomia DECIMAL,
                                        hfo_tq_int_wois_final DECIMAL,
                                        hfo_tq_int_wois_inicial DECIMAL,
                                        hfo_tq_int_vol DECIMAL,
                                        hfo_tq_int_lastro DECIMAL,
                                        hfo_tq_int_regua_final DECIMAL,
                                        hfo_tq_int_regua_inicial DECIMAL,
                                        hfo_tq_dia_wois_final DECIMAL,
                                        hfo_tq_dia_wois_inicial DECIMAL,
                                        hfo_tq_dia_vol DECIMAL,
                                        hfo_tq_dia_lastro DECIMAL,
                                        hfo_tq_dia_regua_final DECIMAL,
                                        hfo_tq_dia_regua_inicial DECIMAL,
                                        total_hfo_wois_final DECIMAL,
                                        total_hfo_wois_inicial DECIMAL,
                                        total_hfo_vol DECIMAL,
                                        total_hfo_lastro DECIMAL,
                                        total_hfo_regua DECIMAL,
                                        total_hfo_regua_inicial DECIMAL,
                                        total_hfo_autonomia DECIMAL,

                                        -- SEÇÃO 2.3 - Estoque LFO
                                        lfo_tq_wois_final DECIMAL,
                                        lfo_tq_wois_inicial DECIMAL,
                                        lfo_tq_vol DECIMAL,
                                        lfo_tq_lastro DECIMAL,
                                        lfo_tq_regua_final DECIMAL,
                                        lfo_tq_regua_inicial DECIMAL,
                                        total_lfo_wois_final DECIMAL,
                                        total_lfo_wois_inicial DECIMAL,
                                        total_lfo_vol DECIMAL,
                                        total_lfo_lastro DECIMAL,
                                        total_lfo_regua DECIMAL,
                                        total_lfo_regua_inicial DECIMAL,

                                        -- SEÇÃO 2.4 - Recebimento (PAA)
                                        paa_901_final DECIMAL,
                                        paa_901_inicial DECIMAL,
                                        paa_901_rec DECIMAL,
                                        paa_901_acum DECIMAL,
                                        paa_902_final DECIMAL,
                                        paa_902_inicial DECIMAL,
                                        paa_902_rec DECIMAL,
                                        paa_902_acum DECIMAL,
                                        paa_903_final DECIMAL,
                                        paa_903_inicial DECIMAL,
                                        paa_903_rec DECIMAL,
                                        paa_903_acum DECIMAL,
                                        paa_904_final DECIMAL,
                                        paa_904_inicial DECIMAL,
                                        paa_904_rec DECIMAL,
                                        paa_904_acum DECIMAL,
                                        paa_904_lfo_final DECIMAL,
                                        paa_904_lfo_inicial DECIMAL,
                                        paa_904_lfo_rec DECIMAL,
                                        paa_904_lfo_acum DECIMAL,
                                        hfo_caminhoes_qtd DECIMAL,
                                        hfo_volume_massico DECIMAL,
                                        lfo_caminhoes_qtd DECIMAL,
                                        lfo_volume_massico DECIMAL,

                                        -- SEÇÃO 3 - Óleo Lubrificante (Estoque)
                                        lub_novo_final DECIMAL,
                                        lub_novo_inicial DECIMAL,
                                        lub_novo_consumo DECIMAL,
                                        lub_manut1_final DECIMAL,
                                        lub_manut1_inicial DECIMAL,
                                        lub_manut2_final DECIMAL,
                                        lub_manut2_inicial DECIMAL,
                                        total_lub_consumido_kg DECIMAL,
                                        total_lub_sloc DECIMAL,
                                        corp_lub_consumo_dia DECIMAL,
                                        corp_lub_reposicao_novo DECIMAL,
                                        corp_lub_sloc DECIMAL,
                                        corp_lub_consumo_acum DECIMAL,
                                        corp_lub_reposicao_acum DECIMAL,

                                        -- SEÇÃO 4 - Outras Informações
                                        osmose_final DECIMAL,
                                        osmose_inicial DECIMAL,
                                        osmose_consumo DECIMAL,
                                        osmose_acum_mes DECIMAL,
                                        borra_final DECIMAL,
                                        borra_inicial DECIMAL,
                                        borra_consumo DECIMAL,
                                        borra_acum_mes DECIMAL,
                                        oleo_usado_final DECIMAL,
                                        oleo_usado_inicial DECIMAL,
                                        oleo_usado_consumo DECIMAL,
                                        oleo_usado_acum_mes DECIMAL,

                                        -- SEGURANÇA
                                        seg_dias_amb INTEGER,
                                        seg_acid_sem INTEGER,
                                        seg_dias_com INTEGER,
                                        seg_acid_com INTEGER,

                                        -- Controle
                                        timestamp_criacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                                        timestamp_atualizacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                                        UNIQUE(data_operacional, is_preview)
                                )
                        ");
                        CreateIndex("idx_snapshot_geral_data", "rdo_snapshot_geral", "data_operacional, is_preview");

                        // Tabela de status por UG (status_texto, motivo, previsao)
                        ExecuteCommand(@"
                                CREATE TABLE IF NOT EXISTS rdo_snapshot_status_ug (
                                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                                        data_operacional DATE NOT NULL,
                                        ug_numero INTEGER NOT NULL,
                                        is_preview BOOLEAN DEFAULT 1,
                                        status_cor TEXT DEFAULT 'Gray',
                                        status_texto TEXT,
                                        motivo TEXT,
                                        previsao_retorno TEXT,
                                        timestamp_atualizacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                                        UNIQUE(data_operacional, ug_numero, is_preview)
                                )
                        ");
                        CreateIndex("idx_snapshot_status_data_ug", "rdo_snapshot_status_ug", "data_operacional, ug_numero");
                        
                        // Tabela de status individual de separadores (SEP-01 a SEP-20)
                        ExecuteCommand(@"
                                CREATE TABLE IF NOT EXISTS rdo_snapshot_separadores (
                                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                                        data_operacional DATE NOT NULL,
                                        sep_numero INTEGER NOT NULL,
                                        is_preview BOOLEAN DEFAULT 1,
                                        horimetro DECIMAL,
                                        horas_dia DECIMAL,
                                        horas_mes DECIMAL,
                                        timestamp_atualizacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                                        UNIQUE(data_operacional, sep_numero, is_preview)
                                )
                        ");
                        CreateIndex("idx_snapshot_sep_data", "rdo_snapshot_separadores", "data_operacional, sep_numero");
                }



        /// <summary>
        /// Garante que as tabelas do novo sistema de gerenciamento de usuários existam
        /// </summary>
        private void EnsureUserManagementTables()
        {
            try
            {
                // Criar tabela turmas
                ExecuteCommand(@"
                    CREATE TABLE IF NOT EXISTS turmas (
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        codigo TEXT NOT NULL UNIQUE,
                        descricao TEXT,
                        is_active BOOLEAN DEFAULT 1,
                        created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                        updated_at DATETIME
                    )
                ");

                // Criar tabela users (novo sistema)
                ExecuteCommand(@"
                    CREATE TABLE IF NOT EXISTS users (
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        username TEXT NOT NULL UNIQUE,
                        password_hash TEXT NOT NULL,
                        email TEXT,
                        full_name TEXT,
                        role TEXT DEFAULT 'Operacional',
                        funcao TEXT DEFAULT 'Supervisor',
                        tem_privilegio_admin BOOLEAN DEFAULT 0,
                        turma_id INTEGER,
                        is_active BOOLEAN DEFAULT 1,
                        created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                        updated_at DATETIME,
                        last_login DATETIME,
                        FOREIGN KEY (turma_id) REFERENCES turmas(id)
                    )
                ");

                // Inserir turmas padrão
                ExecuteCommand("INSERT OR IGNORE INTO turmas (codigo, descricao) VALUES ('A', 'Turma A')");
                ExecuteCommand("INSERT OR IGNORE INTO turmas (codigo, descricao) VALUES ('B', 'Turma B')");
                ExecuteCommand("INSERT OR IGNORE INTO turmas (codigo, descricao) VALUES ('C', 'Turma C')");
                ExecuteCommand("INSERT OR IGNORE INTO turmas (codigo, descricao) VALUES ('D', 'Turma D')");
                ExecuteCommand("INSERT OR IGNORE INTO turmas (codigo, descricao) VALUES ('E', 'Turma E')");

                // Criar usuário admin nativo com senha de bootstrap fornecida por ambiente.
                var bootstrapPassword = ResolveBootstrapAdminPassword();
                var bootstrapPasswordHash = PasswordHelper.HashPassword(bootstrapPassword);
                ExecuteCommand(@"
                    INSERT OR IGNORE INTO users (
                        id, username, password_hash, email, full_name, 
                        role, funcao, tem_privilegio_admin, is_active, created_at
                    ) VALUES (
                        1, 'admin', @password_hash, NULL, 
                        'Administrador do Sistema', 'Admin', 'Admin', 1, 1, datetime('now')
                    )
                ", ("@password_hash", bootstrapPasswordHash));

                // Criar índices
                ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_users_funcao ON users(funcao)");
                ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_users_turma_id ON users(turma_id)");
                ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_users_active ON users(is_active)");
                ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_turmas_codigo ON turmas(codigo)");

                Debug.WriteLine("[DB] Tabelas de gerenciamento de usuários inicializadas");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[DB] Aviso ao criar tabelas de usuários: {ex.Message}");
            }
        }

        /// <summary>
        /// Migra colunas faltantes em tabelas existentes
        /// Útil para bancos de dados criados com versões antigas do schema
        /// </summary>
        private void MigrateMissingColumns()
        {
            try
            {
                // Verificar e adicionar colunas faltantes na tabela log_operacional
                AddColumnIfNotExists("log_operacional", "is_critico", "BOOLEAN DEFAULT 0");

                AddColumnIfNotExists("arquivo_rdt", "versao_rdo", "INTEGER DEFAULT 1");
                AddColumnIfNotExists("arquivo_rdt", "numero_rdo", "TEXT");
                AddColumnIfNotExists("arquivo_rdt", "tipo_arquivo", "TEXT DEFAULT 'PDF'");
                AddColumnIfNotExists("arquivo_rdt", "hash_arquivo", "TEXT");
                AddColumnIfNotExists("arquivo_rdt", "data_exportacao", "DATETIME");
                AddColumnIfNotExists("arquivo_rdt", "usuario_exportacao", "TEXT");
                AddColumnIfNotExists("arquivo_rdt", "status_arquivo", "TEXT DEFAULT 'Ativo'");
                AddColumnIfNotExists("arquivo_rdt", "observacoes", "TEXT");
                AddColumnIfNotExists("arquivo_rdt", "data_arquivo", "DATETIME");
                AddColumnIfNotExists("arquivo_rdt", "usuario_arquivo", "TEXT");

                AddColumnIfNotExists("logbook_eventos", "turno_codigo", "TEXT");
                AddColumnIfNotExists("logbook_eventos", "turma_codigo", "TEXT");
                AddColumnIfNotExists("logbook_eventos", "tipo_evento", "TEXT");
                AddColumnIfNotExists("logbook_eventos", "hora_evento", "TEXT");
                AddColumnIfNotExists("logbook_eventos", "numero_ordem_servico", "TEXT");
                AddColumnIfNotExists("logbook_eventos", "supervisor", "TEXT");
                AddColumnIfNotExists("logbook_eventos", "executantes", "TEXT");
                AddColumnIfNotExists("logbook_eventos", "descricao", "TEXT");
                AddColumnIfNotExists("logbook_eventos", "created_by_user_id", "INTEGER");
                AddColumnIfNotExists("logbook_eventos", "created_by_username", "TEXT");
                AddColumnIfNotExists("logbook_eventos", "updated_by_user_id", "INTEGER");
                AddColumnIfNotExists("logbook_eventos", "created_at", "DATETIME DEFAULT CURRENT_TIMESTAMP");
                AddColumnIfNotExists("logbook_eventos", "updated_at", "DATETIME DEFAULT CURRENT_TIMESTAMP");
                
                // Verificar e adicionar colunas faltantes nas tabelas operacionais
                AddColumnIfNotExists("rdo_report", "status_fechamento", "TEXT DEFAULT 'Aberto'");
                AddColumnIfNotExists("new_rdo_report", "status_fechamento", "TEXT DEFAULT 'Aberto'");
                AddColumnIfNotExists("GeneratorReadings", "consumo_combustivel_s01", "DECIMAL");
                AddColumnIfNotExists("reposicao_oleo_lubrificante", "fornecedor", "TEXT");
                AddColumnIfNotExists("reposicao_oleo_lubrificante", "lote_tank_id", "TEXT");
                AddColumnIfNotExists("reposicao_oleo_lubrificante", "validado", "BOOLEAN DEFAULT 0");
                AddColumnIfNotExists("reposicao_oleo_lubrificante", "densidade_kg_l", "DECIMAL");
                AddColumnIfNotExists("reposicao_oleo_lubrificante", "status_ug", "TEXT");
                AddColumnIfNotExists("reposicao_oleo_lubrificante", "sondagem_turnos", "TEXT");
                AddColumnIfNotExists("reposicao_oleo_lubrificante", "nivel_max_cm", "DECIMAL");
                AddColumnIfNotExists("reposicao_oleo_lubrificante", "nivel_atual_cm", "DECIMAL");
                AddColumnIfNotExists("reposicao_oleo_lubrificante", "fluxometro_inicial_m3", "DECIMAL");
                AddColumnIfNotExists("reposicao_oleo_lubrificante", "fluxometro_final_m3", "DECIMAL");
                AddColumnIfNotExists("reposicao_oleo_lubrificante", "justificativas", "TEXT");
                AddColumnIfNotExists("reposicao_oleo_lubrificante", "problemas", "TEXT");
                AddColumnIfNotExists("reposicao_oleo_lubrificante_historico", "densidade_kg_l", "DECIMAL");
                AddColumnIfNotExists("reposicao_oil_qam", "motor_numero", "INTEGER");
                AddColumnIfNotExists("reposicao_oil_qam", "dia", "INTEGER");
                AddColumnIfNotExists("reposicao_oil_qam", "regua_inicial_cm", "DECIMAL");
                AddColumnIfNotExists("reposicao_oil_qam", "regua_final_cm", "DECIMAL");
                AddColumnIfNotExists("reposicao_oil_qam", "status", "TEXT");
                AddColumnIfNotExists("reposicao_oil_qam_historico", "motor_numero", "INTEGER");
                AddColumnIfNotExists("reposicao_oil_qam_historico", "dia", "INTEGER");

                // Daily Facts - Óleo Lubrificante
                AddColumnIfNotExists("reposicao_oleo_lub_dia", "origem_oleo", "TEXT DEFAULT 'NEW_LUBE_OIL'");

                // rdo_oil_consumption_per_generator - garantir que todas as colunas existam
                // (tabelas criadas em versões antigas podem não ter estas colunas,
                //  o que causa erro no trigger trg_oil_cons_from_generator_insert)
                AddColumnIfNotExists("rdo_oil_consumption_per_generator", "nivel_carter_cm", "DECIMAL");
                AddColumnIfNotExists("rdo_oil_consumption_per_generator", "var_carter_cm", "DECIMAL");
                AddColumnIfNotExists("rdo_oil_consumption_per_generator", "consumo_litros_dia", "DECIMAL");
                AddColumnIfNotExists("rdo_oil_consumption_per_generator", "relacao_l_kw", "DECIMAL");
                AddColumnIfNotExists("rdo_oil_consumption_per_generator", "completado_litros", "DECIMAL");
                AddColumnIfNotExists("rdo_oil_consumption_per_generator", "completado_litros_mes", "DECIMAL");
                AddColumnIfNotExists("rdo_oil_consumption_per_generator", "sloc_dia", "DECIMAL");
                AddColumnIfNotExists("rdo_oil_consumption_per_generator", "is_preview", "BOOLEAN DEFAULT 0");
                AddColumnIfNotExists("rdo_oil_consumption_per_generator", "is_from_import", "BOOLEAN DEFAULT 0");
                AddColumnIfNotExists("rdo_oil_consumption_per_generator", "timestamp_atualizacao", "DATETIME DEFAULT CURRENT_TIMESTAMP");

                // Daily Facts - QAM (sem origem_oleo, aplicar se necessário após análise)
                
                // Tanques HFO/LFO - Leituras de Régua (Campo)
                AddColumnIfNotExists("MidnightReadingSessions", "HFO_Tank1_Level_Rule", "DECIMAL");
                AddColumnIfNotExists("MidnightReadingSessions", "HFO_Tank2_Level_Rule", "DECIMAL");
                AddColumnIfNotExists("MidnightReadingSessions", "HFO_BufferTank_Level_Rule", "DECIMAL");
                AddColumnIfNotExists("MidnightReadingSessions", "HFO_DayTank_Level_Rule", "DECIMAL");
                AddColumnIfNotExists("MidnightReadingSessions", "LFO_StorageTankLevel_Rule", "DECIMAL");

                // Medidores de Energia
                AddColumnIfNotExists("MidnightReadingSessions", "AEE_911", "DECIMAL");
                AddColumnIfNotExists("MidnightReadingSessions", "AEE_913", "DECIMAL");

                // Leituras verticalizadas - valores calculados persistidos
                AddColumnIfNotExists("MidnightReadingValues", "previous_reading_value", "DECIMAL");
                AddColumnIfNotExists("MidnightReadingValues", "difference_value", "DECIMAL");
                AddColumnIfNotExists("MidnightReadingValues", "tag_canonical", "TEXT");
                AddColumnIfNotExists("MidnightReadingValues", "tag_friendly", "TEXT");

                // Fatos consolidados - semântica canônica e amigável
                AddColumnIfNotExists("rdo_metric_facts", "element_canonical", "TEXT");
                AddColumnIfNotExists("rdo_metric_facts", "element_friendly", "TEXT");

                ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_mrv_tag_canonical ON MidnightReadingValues(tag_canonical)");
                ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_mrv_session_tag_canonical ON MidnightReadingValues(session_id, tag_canonical)");
                ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_metric_facts_element_canonical ON rdo_metric_facts(element_canonical)");

                BackfillSemanticColumns();

                // Snapshot Geral - Potências Médias
                AddColumnIfNotExists("rdo_snapshot_geral", "total_pot_liq_media", "DECIMAL");
                AddColumnIfNotExists("rdo_snapshot_geral", "baa901_pot_media", "DECIMAL");
                AddColumnIfNotExists("rdo_snapshot_geral", "baa902_pot_media", "DECIMAL");
                AddColumnIfNotExists("rdo_snapshot_geral", "baa903_pot_media", "DECIMAL");
                AddColumnIfNotExists("rdo_snapshot_geral", "baa904_pot_media", "DECIMAL");
                AddColumnIfNotExists("rdo_snapshot_geral", "bae901_pot_media", "DECIMAL");
                AddColumnIfNotExists("rdo_snapshot_geral", "total_consumo_pot_media", "DECIMAL");
                AddColumnIfNotExists("rdo_snapshot_geral", "feeder_lfo_final_kg", "DECIMAL");
                AddColumnIfNotExists("rdo_snapshot_geral", "feeder_lfo_inicial_kg", "DECIMAL");
                AddColumnIfNotExists("rdo_snapshot_geral", "total_lfo_diferenca_final_kg", "DECIMAL");
                AddColumnIfNotExists("rdo_snapshot_geral", "total_lfo_diferenca_inicial_kg", "DECIMAL");
                AddColumnIfNotExists("rdo_snapshot_geral", "lfo_transferido_caldeira_kg", "DECIMAL");
                AddColumnIfNotExists("rdo_snapshot_geral", "lfo_transferido_caldeira_acum_mes_kg", "DECIMAL");
                AddColumnIfNotExists("rdo_snapshot_geral", "lfo_transferido_incendio_kg", "DECIMAL");
                AddColumnIfNotExists("rdo_snapshot_geral", "lfo_consumido_caldeira_kg", "DECIMAL");

                // Separadores HFO Genéricos
                // Removido: Separadores 1-6 eram duplicados dos PBB.
                // Os campos corretos (separador_pbb...) já existem na tabela original ou devem ser adicionados se faltarem.
                // Caso o banco seja antigo e não tenha PB, deveríamos adicionar. 
                // Mas como o usuário pediu para deixar apenas os PBB, vamos assumir que queremos limpar os genéricos.
                
                Console.WriteLine("✓ Migrações de colunas faltantes aplicadas");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"⚠ Aviso durante migração de colunas: {ex.Message}");
            }
        }

        private static string ResolveBootstrapAdminPassword()
        {
            var password = Environment.GetEnvironmentVariable(BootstrapAdminPasswordEnvVar);
            if (string.IsNullOrWhiteSpace(password))
            {
                throw new InvalidOperationException(
                    $"Variável de ambiente '{BootstrapAdminPasswordEnvVar}' não configurada. " +
                    "Defina uma senha forte para bootstrap do usuário admin antes de iniciar o sistema."
                );
            }

            ValidateBootstrapPassword(password);
            return password;
        }

        private static void ValidateBootstrapPassword(string password)
        {
            if (password.Length < 12)
            {
                throw new InvalidOperationException("A senha de bootstrap do admin deve ter no mínimo 12 caracteres.");
            }

            var hasUpper = false;
            var hasLower = false;
            var hasDigit = false;
            var hasSymbol = false;

            foreach (var c in password)
            {
                if (char.IsUpper(c)) hasUpper = true;
                else if (char.IsLower(c)) hasLower = true;
                else if (char.IsDigit(c)) hasDigit = true;
                else hasSymbol = true;
            }

            if (!hasUpper || !hasLower || !hasDigit || !hasSymbol)
            {
                throw new InvalidOperationException(
                    "A senha de bootstrap do admin deve conter maiúscula, minúscula, número e símbolo."
                );
            }
        }

        private void BackfillSemanticColumns()
        {
            try
            {
                var tags = ExecuteQuery(@"
                    SELECT DISTINCT tag_name
                    FROM MidnightReadingValues
                    WHERE tag_name IS NOT NULL AND TRIM(tag_name) <> ''");

                foreach (DataRow row in tags.Rows)
                {
                    var tag = row["tag_name"]?.ToString();
                    if (string.IsNullOrWhiteSpace(tag))
                    {
                        continue;
                    }

                    var canonical = SemanticLabelDictionary.ToCanonicalKey(tag);
                    var friendly = SemanticLabelDictionary.ToDisplayName(tag);

                    ExecuteCommand(@"
                        UPDATE MidnightReadingValues
                        SET tag_canonical = @canonical,
                            tag_friendly = @friendly
                        WHERE tag_name = @tag
                          AND (
                                tag_canonical IS NULL OR TRIM(tag_canonical) = ''
                                OR tag_friendly IS NULL OR TRIM(tag_friendly) = ''
                              )",
                        ("@canonical", canonical),
                        ("@friendly", friendly),
                        ("@tag", tag));
                }

                var elements = ExecuteQuery(@"
                    SELECT DISTINCT element_id
                    FROM rdo_metric_facts
                    WHERE element_id IS NOT NULL AND TRIM(element_id) <> ''");

                foreach (DataRow row in elements.Rows)
                {
                    var elementId = row["element_id"]?.ToString();
                    if (string.IsNullOrWhiteSpace(elementId))
                    {
                        continue;
                    }

                    var canonical = SemanticLabelDictionary.ToCanonicalKey(elementId);
                    var friendly = SemanticLabelDictionary.ToDisplayName(elementId);

                    ExecuteCommand(@"
                        UPDATE rdo_metric_facts
                        SET element_canonical = @canonical,
                            element_friendly = @friendly
                        WHERE element_id = @elementId
                          AND (
                                element_canonical IS NULL OR TRIM(element_canonical) = ''
                                OR element_friendly IS NULL OR TRIM(element_friendly) = ''
                              )",
                        ("@canonical", canonical),
                        ("@friendly", friendly),
                        ("@elementId", elementId));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"⚠ Aviso no backfill semântico: {ex.Message}");
            }
        }

        /// <summary>
        /// Adiciona uma coluna à tabela se ela não existir
        /// </summary>
        private void AddColumnIfNotExists(string tableName, string columnName, string columnDefinition)
        {
            try
            {
                // Verificar se a coluna existe
                string checkSql = $"PRAGMA table_info({tableName})";
                var table = ExecuteQuery(checkSql);
                
                bool columnExists = false;
                foreach (DataRow row in table.Rows)
                {
                    if (row["name"].ToString() == columnName)
                    {
                        columnExists = true;
                        break;
                    }
                }
                
                // Se coluna não existe, criar
                if (!columnExists)
                {
                    string alterSql = $"ALTER TABLE {tableName} ADD COLUMN {columnName} {columnDefinition}";
                    ExecuteCommand(alterSql);
                    Console.WriteLine($"✓ Coluna {columnName} adicionada à tabela {tableName}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"⚠ Erro ao verificar/adicionar coluna {columnName} em {tableName}: {ex.Message}");
            }
        }

        /// <summary>
        /// Cria tabelas do sistema
        /// </summary>
        private void CreateSystemTables()
        {
            // Tabela de Usuários
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS usuarios (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    username TEXT UNIQUE NOT NULL,
                    password_hash TEXT NOT NULL,
                    email TEXT,
                    full_name TEXT,
                    role INTEGER DEFAULT 2,
                    is_active BOOLEAN DEFAULT 1,
                    created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                    updated_at DATETIME,
                    last_login DATETIME
                )
            ");

            // Tabela de Turnos
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS turnos (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    codigo TEXT UNIQUE NOT NULL,
                    descricao TEXT,
                    hora_inicio TIME NOT NULL,
                    hora_fim TIME NOT NULL,
                    is_active BOOLEAN DEFAULT 1,
                    created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                    updated_at DATETIME
                )
            ");

            // Tabela de Relacionamento Usuario-Turno
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS usuario_turno (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    usuario_id INTEGER NOT NULL,
                    turno_id INTEGER NOT NULL,
                    is_active BOOLEAN DEFAULT 1,
                    created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id),
                    FOREIGN KEY (turno_id) REFERENCES turnos(id),
                    UNIQUE(usuario_id, turno_id)
                )
            ");

            // Tabela de Auditoria
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS auditoria (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    usuario_id INTEGER,
                    acao TEXT NOT NULL,
                    tabela TEXT NOT NULL,
                    registro_id INTEGER,
                    dados_antigos TEXT,
                    dados_novos TEXT,
                    timestamp DATETIME DEFAULT CURRENT_TIMESTAMP,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            // Tabela de Configurações
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS app_settings (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    chave TEXT UNIQUE NOT NULL,
                    valor TEXT,
                    tipo TEXT DEFAULT 'string',
                    descricao TEXT,
                    updated_at DATETIME
                )
            ");

            // Tabela de Logo da Empresa (armazenada no BD)
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS company_logos (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    logo_data BLOB NOT NULL,
                    filename TEXT NOT NULL,
                    mime_type TEXT NOT NULL,
                    file_size INTEGER,
                    is_active BOOLEAN DEFAULT 1,
                    created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                    updated_at DATETIME DEFAULT CURRENT_TIMESTAMP
                )
            ");

            // Índices
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_usuarios_username ON usuarios(username)");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_turnos_codigo ON turnos(codigo)");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_auditoria_usuario ON auditoria(usuario_id)");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_auditoria_tabela ON auditoria(tabela)");
        }

        /// <summary>
        /// Cria tabelas operacionais
        /// </summary>
        private void CreateOperationalTables()
        {
            try
            {
                CreateRdoTables();
                CreateEnergyTables();
                CreateReadingTables();
                CreateMaintenanceTables();
                CreateAuditTables();
                CreatePerturbationTables();
                Console.WriteLine("✓ Todas as tabelas operacionais criadas com sucesso");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Erro ao criar tabelas: {ex.Message}");
                throw;
            }
        }

        private void CreatePerturbationTables()
        {
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS perturbation_events (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    timestamp_sistema DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                    usuario_id INTEGER NULL,
                    supervisor_nome TEXT NULL,
                    ug_numero INTEGER NOT NULL,
                    grupo TEXT NOT NULL,
                    bao_codigo TEXT NOT NULL,
                    data_hora_inicio DATETIME NOT NULL,
                    data_hora_fim DATETIME NULL,
                    descricao_perturbacao TEXT NOT NULL,
                    causa_provavel TEXT NULL,
                    acoes_tomadas TEXT NULL,
                    observacoes TEXT NULL,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_perturbation_events_data_operacional ON perturbation_events(data_operacional)");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_perturbation_events_ug_numero ON perturbation_events(ug_numero)");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_perturbation_events_grupo ON perturbation_events(grupo)");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_perturbation_events_data_inicio ON perturbation_events(data_hora_inicio)");
        }

        private void CreateRdoTables()
        {
            // RDO - Relatório Diário de Operação
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS rdo_report (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL UNIQUE,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    numero_rdo TEXT,
                    usina_codigo TEXT DEFAULT 'Standard Power Unit',
                    energia_gerada_total_mwh DECIMAL,
                    energia_liquida_mwh DECIMAL,
                    energia_exportada_mwh DECIMAL,
                    horas_operacao_total DECIMAL,
                    disponibilidade_percentual DECIMAL,
                    confiabilidade_percentual DECIMAL,
                    consumo_combustivel_total_litros DECIMAL,
                    consumo_oleo_lubrificante_litros DECIMAL,
                    sfoc_medio_gkwh DECIMAL,
                    consumo_especifico_oleo DECIMAL,
                    temperatura_media DECIMAL,
                    pressao_media DECIMAL,
                    lavagens_realizadas INTEGER,
                    manutencoes_realizadas INTEGER,
                    status_fechamento TEXT DEFAULT 'Aberto',
                    data_fechamento DATETIME,
                    usuario_fechamento_id INTEGER,
                    observacoes_gerais TEXT,
                    assinatura_operador TEXT,
                    assinatura_supervisor TEXT,
                    email_responsavel TEXT,
                    dados_detalhados_json TEXT DEFAULT '{}',
                    versao_impressao INTEGER DEFAULT 1,
                    is_locked BOOLEAN DEFAULT 0,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id),
                    FOREIGN KEY (usuario_fechamento_id) REFERENCES usuarios(id)
                )
            ");

            // NEW RDO
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS new_rdo_report (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL UNIQUE,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    numero_rdo TEXT,
                    usina_codigo TEXT DEFAULT 'Standard Power Unit',
                    usina_nome_completo TEXT DEFAULT 'USINA TERMOELÉTRICA Industrial Plant Alpha ENERGÉTICA',
                    dia INTEGER,
                    mes TEXT,
                    ano INTEGER,
                    geracao_bruta_mwh DECIMAL,
                    geracao_liquida_mwh DECIMAL,
                    exportacao_mwh DECIMAL,
                    consumo_proprio_mwh DECIMAL,
                    consumo_combustivel_total_litros DECIMAL,
                    sfoc_g_kwh DECIMAL,
                    consumo_oleo_lubrificante_litros DECIMAL,
                    horas_operacao DECIMAL,
                    disponibilidade_percentual DECIMAL,
                    confiabilidade_percentual DECIMAL,
                    manutencoes_previstas INTEGER,
                    manutencoes_realizadas INTEGER,
                    lavagens_turbina INTEGER,
                    eventos_operacionais TEXT,
                    observacoes TEXT,
                    operador_turno TEXT,
                    supervisor TEXT,
                    email_responsavel TEXT,
                    assinatura_operador TEXT,
                    assinatura_supervisor TEXT,
                    status_fechamento TEXT DEFAULT 'Aberto',
                    data_fechamento DATETIME,
                    usuario_fechamento_id INTEGER,
                    versao_impressao INTEGER DEFAULT 1,
                    dados_adicionais_json TEXT DEFAULT '{}',
                    is_locked BOOLEAN DEFAULT 0,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id),
                    FOREIGN KEY (usuario_fechamento_id) REFERENCES usuarios(id)
                )
            ");

            // TABELA DE HISTÓRICO DE SLOC (CONSUMO ESPECÍFICO DE ÓLEO LUBRIFICANTE)
            // Rastreia diariamente o SLOC por UG para análise de desempenho e tendências
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS rdo_sloc_historico (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    ug_numero INTEGER NOT NULL,
                    ug_nome TEXT DEFAULT '',
                    consumo_oleo_dia_litros DECIMAL,
                    geracao_dia_kwh DECIMAL,
                    rel_l_mwh_dia DECIMAL,
                    consumo_oleo_acum_mes_litros DECIMAL,
                    geracao_acum_mes_kwh DECIMAL,
                    sloc_l_mwh_acumulado_mes DECIMAL,
                    timestamp_registro DATETIME DEFAULT CURRENT_TIMESTAMP,
                    nota_observacao TEXT,
                    CONSTRAINT uk_sloc_data_ug UNIQUE (data_operacional, ug_numero),
                    FOREIGN KEY (data_operacional) REFERENCES new_rdo_report(data_operacional)
                )
            ");

            ExecuteCommand(@"
                CREATE INDEX IF NOT EXISTS idx_sloc_ug ON rdo_sloc_historico(ug_numero, data_operacional DESC)
            ");

            ExecuteCommand(@"
                CREATE INDEX IF NOT EXISTS idx_sloc_data ON rdo_sloc_historico(data_operacional DESC, ug_numero)
            ");

            ExecuteCommand(@"
                CREATE INDEX IF NOT EXISTS idx_sloc_mes ON rdo_sloc_historico(strftime('%Y-%m', data_operacional), ug_numero)
            ");

            CreateIndex("idx_rdo_data", "rdo_report", "data_operacional");
            CreateIndex("idx_new_rdo_data", "new_rdo_report", "data_operacional");
        }

        private void CreateEnergyTables()
        {
            // Resumo de Energia
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS resumo_energia (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL UNIQUE,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    energia_bruta_total_mwh DECIMAL,
                    energia_bruta_g1 DECIMAL,
                    energia_bruta_g2 DECIMAL,
                    consumo_combustivel_total DECIMAL,
                    consumo_combustivel_g1 DECIMAL,
                    consumo_combustivel_g2 DECIMAL,
                    consumo_oleo_total DECIMAL,
                    consumo_oleo_g1 DECIMAL,
                    consumo_oleo_g2 DECIMAL,
                    sfoc_medio DECIMAL,
                    horas_operacao_total DECIMAL,
                    disponibilidade_percentual DECIMAL,
                    dados_motores_json TEXT DEFAULT '{}',
                    observacoes TEXT,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            // Controle Horário
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS controle_horario (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    turno TEXT,
                    hora INTEGER,
                    dados_turnos_json TEXT DEFAULT '{}',
                    energia_horaria_mwh DECIMAL,
                    combustivel_horario DECIMAL,
                    temperatura_media DECIMAL,
                    pressao_media DECIMAL,
                    rotacao_media DECIMAL,
                    status_operacao TEXT DEFAULT 'Operando',
                    observacoes TEXT,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            // Produção de Energia
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS producao_energia (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    mes TEXT,
                    dia INTEGER,
                    leitura_inicial_mwh DECIMAL,
                    leitura_final_mwh DECIMAL,
                    producao_diaria_mwh DECIMAL,
                    horas_operacao DECIMAL,
                    fator_capacidade DECIMAL,
                    observacoes TEXT,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            // Energia 01, 02, 03 - Estrutura similar
            foreach (var tableName in new[] { "energia_01", "energia_02", "energia_03_liquida" })
            {
                ExecuteCommand($@"
                    CREATE TABLE IF NOT EXISTS {tableName} (
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        data_operacional DATE NOT NULL,
                        usuario_id INTEGER,
                        timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                        is_locked BOOLEAN DEFAULT 0,
                        mes TEXT,
                        dia INTEGER,
                        dados_ugs_json TEXT DEFAULT '{{}}',
                        energia_total_mwh DECIMAL,
                        combustivel_total DECIMAL,
                        observacoes TEXT,
                        FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                    )
                ");
            }

            // Energia SFOC
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS energia_sfoc (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    mes TEXT,
                    dia INTEGER,
                    motor_numero INTEGER,
                    energia_gerada_mwh DECIMAL,
                    combustivel_consumido_litros DECIMAL,
                    sfoc_valor DECIMAL,
                    sfoc_esperado DECIMAL,
                    variacao_sfoc DECIMAL,
                    status_sfoc TEXT DEFAULT 'Normal',
                    observacoes TEXT,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            CreateIndex("idx_energia_data", "resumo_energia", "data_operacional");
            CreateIndex("idx_controle_hora", "controle_horario", "data_operacional");
        }

        private void CreateReadingTables()
        {
            // Sessão de Leituras de Meia Noite (Horizontal)
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS MidnightReadingSessions (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    reading_date DATE NOT NULL UNIQUE,
                    usuario_id INTEGER NOT NULL,
                    is_completed BOOLEAN DEFAULT 0,
                    completed_at DATETIME,
                    supervisor TEXT,
                    operador TEXT,
                    BAO_901 DECIMAL, BAO_902 DECIMAL, BAO_903 DECIMAL, BAO_904 DECIMAL,
                    BAA_901 DECIMAL, BAA_902 DECIMAL, BAA_903 DECIMAL, BAA_904 DECIMAL,
                    BAE_901 DECIMAL, AEB_901 DECIMAL,
                    BAO_901_reativa DECIMAL, BAA_901_reativa DECIMAL, BAE_901_reativa DECIMAL, AEB_901_reativa DECIMAL,
                    ref_BAO_901 DECIMAL, ref_BAO_902 DECIMAL, ref_BAO_903 DECIMAL, ref_BAO_904 DECIMAL,
                    ref_BAA_901 DECIMAL, ref_BAA_902 DECIMAL, ref_BAA_903 DECIMAL, ref_BAA_904 DECIMAL,
                    ref_BAE_901 DECIMAL, ref_AEB_901 DECIMAL,
                    fire_water_raw_water_tank_level DECIMAL,
                    treated_water_storage_tank_level DECIMAL,
                    raw_water_tank_level_percent DECIMAL,
                    fire_water_tank_level_percent DECIMAL,
                    hfo_tank1_level_percent DECIMAL,
                    hfo_tank2_level_percent DECIMAL,
                    lfo_storage_tank_level_percent DECIMAL,
                    hfo_tank1_level DECIMAL, hfo_tank1_temp DECIMAL,
                    hfo_tank2_level DECIMAL, hfo_tank2_temp DECIMAL,
                    hfo_buffer_tank_level DECIMAL, hfo_buffer_tank_temp DECIMAL,
                    hfo_day_tank_level DECIMAL, hfo_day_tank_temp DECIMAL,
                    lfo_storage_tank_level DECIMAL, lfo_storage_tank_temp DECIMAL,
                    new_lube_oil_tank_level DECIMAL, used_lube_oil_tank_level DECIMAL,
                    transfer_lube_oil_tank1_level DECIMAL, transfer_lube_oil_tank2_level DECIMAL,
                    sludge_tank_level DECIMAL,
                    paa_901_hfo DECIMAL, paa_902_hfo DECIMAL, paa_903_hfo DECIMAL, paa_904_hfo DECIMAL, paa_904_lfo DECIMAL,
                    feeder_hfo DECIMAL, feeder_lfo DECIMAL, flushing_counter_feeder INTEGER,
                    water_treatment_flowmeter DECIMAL, oily_treat_flowmeter DECIMAL,
                    tsa_901_d01_hrm DECIMAL, tsa_901_d02_hrm DECIMAL,
                    tsa_902_d01_hrm DECIMAL, tsa_902_d02_hrm DECIMAL,
                    tca_901_hrm DECIMAL, tca_902_hrm DECIMAL, tca_903_hrm DECIMAL,
                    rce_901_hours DECIMAL, lfo_abastecido_rce_901 DECIMAL,
                    bomba_incendio_hours DECIMAL, black_start_hours DECIMAL,
                    separador_pbb901_1 DECIMAL, separador_pbb901_2 DECIMAL, separador_pbb901_3 DECIMAL,
                    separador_pbb902_1 DECIMAL, separador_pbb902_2 DECIMAL, separador_pbb902_3 DECIMAL,
                    pca901_meas_kg DECIMAL,
                    caminhoes_lfo INTEGER, caminhoes_dax_oil INTEGER, caminhoes_br INTEGER,
                    kg_nota_fiscal_dax_oil DECIMAL, kg_nota_fiscal_br DECIMAL, kg_nota_fiscal_lfo DECIMAL,
                    created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            // Leituras da Meia Noite - Versão Vertical (NOVO)
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS MidnightReadingValues (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    session_id INTEGER NOT NULL,
                    category TEXT NOT NULL,
                    tag_name TEXT NOT NULL,
                    tag_canonical TEXT,
                    tag_friendly TEXT,
                    reading_value DECIMAL,
                    previous_reading_value DECIMAL,
                    difference_value DECIMAL,
                    text_value TEXT,
                    reading_unit TEXT,
                    FOREIGN KEY (session_id) REFERENCES MidnightReadingSessions(id) ON DELETE CASCADE,
                    UNIQUE(session_id, tag_name)
                )
            ");

            // Leituras por Gerador (Horizontal)
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS GeneratorReadings (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    session_id INTEGER NOT NULL,
                    generator_number INTEGER NOT NULL,
                    aee_911_mwh DECIMAL, aee_912_mwh DECIMAL, aee_913_mwh DECIMAL,
                    gen_kwh DECIMAL, gen_kvarh DECIMAL,
                    hmr_1 DECIMAL, hmr_2 DECIMAL, hmr_3 DECIMAL, hmr_4 DECIMAL, hmr_5 DECIMAL,
                    numero_partidas INTEGER,
                    fluxometro_kg DECIMAL,
                    consumo_combustivel_s01 DECIMAL,
                    separador_lub DECIMAL,
                    nivel_carter_cm DECIMAL,
                    lavagem_turbina DECIMAL,
                    status TEXT,
                    descricao_indisponibilidade TEXT,
                    previsao_retorno TEXT,
                    abastecimento_lub_oil_litros DECIMAL,
                    created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                    updated_at DATETIME,
                    FOREIGN KEY (session_id) REFERENCES MidnightReadingSessions(id) ON DELETE CASCADE,
                    UNIQUE(session_id, generator_number)
                )
            ");

            // Leituras da Meia Noite (Versão Vertical)
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS leituras_meia_noite (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    numero_leitura INTEGER,
                    valor_leitura DECIMAL,
                    unidade_medida TEXT,
                    instrumento TEXT,
                    observacoes TEXT,
                    validado BOOLEAN DEFAULT 0,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            // Controle de Leituras
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS controle_leituras (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    numero_sequencial INTEGER,
                    tipo_leitura TEXT,
                    valor_esperado DECIMAL,
                    valor_obtido DECIMAL,
                    variacao DECIMAL,
                    status_validacao TEXT DEFAULT 'Pendente',
                    observacoes TEXT,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            // Disponibilidade Operacional
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS disponibilidade_diaria (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL UNIQUE,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    disponibilidade_percentual DECIMAL,
                    confiabilidade_percentual DECIMAL,
                    horas_disponiveis DECIMAL,
                    horas_total DECIMAL DEFAULT 24,
                    motivos_indisponibilidade TEXT,
                    observacoes TEXT,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            // Preenchimento de Leituras (2.061 colunas - JSON)
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS preenchimento_leituras (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL UNIQUE,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    turno TEXT,
                    dados_leituras_json TEXT DEFAULT '{}',
                    status_preenchimento TEXT DEFAULT 'Pendente',
                    observacoes TEXT,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");
        }

        private void CreateMaintenanceTables()
        {
            // Reposição de Óleo Lubrificante
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS reposicao_oleo_lubrificante (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    mes TEXT,
                    dia INTEGER,
                    motor_numero INTEGER,
                    tipo_oleo TEXT,
                    quantidade_litros DECIMAL,
                    densidade_kg_l DECIMAL,
                    fornecedor TEXT,
                    lote_tank_id TEXT,
                    validado BOOLEAN DEFAULT 0,
                    status_ug TEXT,
                    sondagem_turnos TEXT,
                    nivel_max_cm DECIMAL,
                    nivel_atual_cm DECIMAL,
                    fluxometro_inicial_m3 DECIMAL,
                    fluxometro_final_m3 DECIMAL,
                    justificativas TEXT,
                    problemas TEXT,
                    observacoes TEXT,
                    assinatura_autorizado TEXT,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            // Abastecimento de Diesel
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS abastecimento_diesel (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    mes TEXT,
                    dia INTEGER,
                    motor_numero INTEGER,
                    leitura_anterior DECIMAL,
                    leitura_atual DECIMAL,
                    quantidade_abastecida DECIMAL,
                    unidade TEXT DEFAULT 'L',
                    preco_unitario DECIMAL,
                    custo_total DECIMAL,
                    numero_nfe TEXT,
                    fornecedor TEXT,
                    tanque_destino TEXT,
                    motorista TEXT,
                    placa_caminhao TEXT,
                    observacoes TEXT,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            // Controle de Combustível
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS controle_combustivel (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    tipo_movimento TEXT,
                    quantidade DECIMAL,
                    unidade TEXT DEFAULT 'L',
                    saldo DECIMAL,
                    observacoes TEXT,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS reposicao_oil_qam (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    numero_sequencial INTEGER,
                    motor_numero INTEGER,
                    dia INTEGER,
                    equipamento_qam TEXT,
                    quantidade_litros DECIMAL,
                    viscosidade TEXT,
                    data_reposicao DATE,
                    status TEXT,
                    observacoes TEXT,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            // Lavagem de Turbina
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS lavagem_turbina (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    numero_turbina INTEGER,
                    data_lavagem DATE,
                    tipo_lavagem TEXT,
                    resultado TEXT,
                    tempo_duracao_minutos INTEGER,
                    observacoes TEXT,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            // Controle de Borra
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS controle_borra (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    numero_documento TEXT,
                    quantidade DECIMAL,
                    unidade TEXT DEFAULT 'kg',
                    data_retirada DATE,
                    observacoes TEXT,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS controle_residuo_borra (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    hora TEXT NOT NULL DEFAULT '00:00',
                    regua_inicial DECIMAL,
                    regua_final DECIMAL,
                    volume_descarregado DECIMAL DEFAULT 0,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    is_archived BOOLEAN DEFAULT 0,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS controle_residuo_oleo_usado (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    hora TEXT NOT NULL DEFAULT '00:00',
                    regua_inicial DECIMAL,
                    regua_final DECIMAL,
                    volume_descarregado DECIMAL DEFAULT 0,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    is_archived BOOLEAN DEFAULT 0,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_controle_residuo_borra_data ON controle_residuo_borra(data_operacional)");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_controle_residuo_oleo_usado_data ON controle_residuo_oleo_usado(data_operacional)");

            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS reposicao_oleo_lubrificante_historico (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    origem_id INTEGER NOT NULL,
                    data_operacional DATE NOT NULL,
                    timestamp_sistema DATETIME,
                    usuario_id INTEGER,
                    mes TEXT,
                    dia INTEGER,
                    motor_numero INTEGER,
                    tipo_oleo TEXT,
                    quantidade_litros DECIMAL,
                    densidade_kg_l DECIMAL,
                    fornecedor TEXT,
                    lote_tank_id TEXT,
                    validado BOOLEAN,
                    observacoes TEXT,
                    assinatura_autorizado TEXT,
                    arquivado_em DATETIME DEFAULT CURRENT_TIMESTAMP,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS abastecimento_diesel_historico (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    origem_id INTEGER NOT NULL,
                    data_operacional DATE NOT NULL,
                    timestamp_sistema DATETIME,
                    usuario_id INTEGER,
                    mes TEXT,
                    dia INTEGER,
                    motor_numero INTEGER,
                    leitura_anterior DECIMAL,
                    leitura_atual DECIMAL,
                    quantidade_abastecida DECIMAL,
                    unidade TEXT,
                    preco_unitario DECIMAL,
                    custo_total DECIMAL,
                    numero_nfe TEXT,
                    fornecedor TEXT,
                    tanque_destino TEXT,
                    motorista TEXT,
                    placa_caminhao TEXT,
                    observacoes TEXT,
                    arquivado_em DATETIME DEFAULT CURRENT_TIMESTAMP,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS reposicao_oil_qam_historico (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    origem_id INTEGER NOT NULL,
                    data_operacional DATE NOT NULL,
                    timestamp_sistema DATETIME,
                    usuario_id INTEGER,
                    numero_sequencial INTEGER,
                    motor_numero INTEGER,
                    dia INTEGER,
                    equipamento_qam TEXT,
                    quantidade_litros DECIMAL,
                    viscosidade TEXT,
                    data_reposicao DATE,
                    status TEXT,
                    observacoes TEXT,
                    arquivado_em DATETIME DEFAULT CURRENT_TIMESTAMP,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            // Daily Facts - Óleo Lubrificante (Tabela de Fatos Diários)
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS reposicao_oleo_lub_dia (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    ug_numero INTEGER NOT NULL,
                    quantidade_litros DECIMAL DEFAULT 0,
                    origem_oleo TEXT DEFAULT 'NEW_LUBE_OIL',
                    timestamp_criacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                    UNIQUE(data_operacional, ug_numero)
                )
            ");

            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_reposicao_oleo_lub_dia_data ON reposicao_oleo_lub_dia(data_operacional)");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_reposicao_oleo_lub_dia_ug ON reposicao_oleo_lub_dia(ug_numero)");

            // Histórico Consolidado - Óleo Lubrificante (Cópia de Daily Facts)
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS historico_reposicao_oleo_lub (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    ug_numero INTEGER NOT NULL,
                    quantidade_litros DECIMAL DEFAULT 0,
                    origem_oleo TEXT DEFAULT 'NEW_LUBE_OIL',
                    timestamp_arquivado DATETIME DEFAULT CURRENT_TIMESTAMP,
                    UNIQUE(data_operacional, ug_numero)
                )
            ");

            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_historico_reposicao_oleo_lub_data ON historico_reposicao_oleo_lub(data_operacional)");

            // Daily Facts - QAM (Tabela de Fatos Diários)
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS reposicao_oil_qam_dia (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    equipamento_qam TEXT NOT NULL,
                    quantidade_litros DECIMAL DEFAULT 0,
                    timestamp_criacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                    UNIQUE(data_operacional, equipamento_qam)
                )
            ");

            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_reposicao_oil_qam_dia_data ON reposicao_oil_qam_dia(data_operacional)");

            // Histórico Consolidado - QAM (Cópia de Daily Facts)
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS historico_reposicao_oil_qam_dia (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    equipamento_qam TEXT NOT NULL,
                    quantidade_litros DECIMAL DEFAULT 0,
                    timestamp_arquivado DATETIME DEFAULT CURRENT_TIMESTAMP,
                    UNIQUE(data_operacional, equipamento_qam)
                )
            ");

            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_historico_reposicao_oil_qam_dia_data ON historico_reposicao_oil_qam_dia(data_operacional)");

            // Controle de Diesel - Caldeira Auxiliar
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS diesel_caldeira (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    hora TEXT NOT NULL,
                    fluxometro_inicial DECIMAL,
                    fluxometro_final DECIMAL,
                    regua_inicial DECIMAL,
                    regua_final DECIMAL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    is_archived BOOLEAN DEFAULT 0,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_diesel_caldeira_data ON diesel_caldeira(data_operacional)");

            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS diesel_caldeira_historico (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    origem_id INTEGER NOT NULL,
                    data_operacional DATE NOT NULL,
                    hora TEXT NOT NULL,
                    fluxometro_inicial DECIMAL,
                    fluxometro_final DECIMAL,
                    regua_inicial DECIMAL,
                    regua_final DECIMAL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME,
                    is_locked BOOLEAN,
                    is_archived BOOLEAN,
                    arquivado_em DATETIME DEFAULT CURRENT_TIMESTAMP
                )
            ");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_diesel_caldeira_hist_data ON diesel_caldeira_historico(data_operacional)");

            // Controle de Diesel - Black Start
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS diesel_black_start (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    hora TEXT NOT NULL,
                    fluxometro_inicial DECIMAL,
                    fluxometro_final DECIMAL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    is_archived BOOLEAN DEFAULT 0,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_diesel_black_start_data ON diesel_black_start(data_operacional)");

            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS diesel_black_start_historico (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    origem_id INTEGER NOT NULL,
                    data_operacional DATE NOT NULL,
                    hora TEXT NOT NULL,
                    fluxometro_inicial DECIMAL,
                    fluxometro_final DECIMAL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME,
                    is_locked BOOLEAN,
                    is_archived BOOLEAN,
                    arquivado_em DATETIME DEFAULT CURRENT_TIMESTAMP
                )
            ");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_diesel_black_start_hist_data ON diesel_black_start_historico(data_operacional)");

            // Controle de Diesel - Bomba de Incêndio
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS diesel_incendio (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    hora TEXT NOT NULL,
                    consumido DECIMAL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    is_archived BOOLEAN DEFAULT 0,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_diesel_incendio_data ON diesel_incendio(data_operacional)");

            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS diesel_incendio_historico (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    origem_id INTEGER NOT NULL,
                    data_operacional DATE NOT NULL,
                    hora TEXT NOT NULL,
                    consumido DECIMAL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME,
                    is_locked BOOLEAN,
                    is_archived BOOLEAN,
                    arquivado_em DATETIME DEFAULT CURRENT_TIMESTAMP
                )
            ");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_diesel_incendio_hist_data ON diesel_incendio_historico(data_operacional)");

            // Controle de Diesel - Limpeza
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS diesel_limpeza (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    hora TEXT NOT NULL,
                    consumido DECIMAL,
                    observacoes TEXT,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    is_archived BOOLEAN DEFAULT 0,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_diesel_limpeza_data ON diesel_limpeza(data_operacional)");

            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS diesel_limpeza_historico (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    origem_id INTEGER NOT NULL,
                    data_operacional DATE NOT NULL,
                    hora TEXT NOT NULL,
                    consumido DECIMAL,
                    observacoes TEXT,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME,
                    is_locked BOOLEAN,
                    is_archived BOOLEAN,
                    arquivado_em DATETIME DEFAULT CURRENT_TIMESTAMP
                )
            ");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_diesel_limpeza_hist_data ON diesel_limpeza_historico(data_operacional)");

            // HMR Componentes
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS hmr_componentes (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    is_locked BOOLEAN DEFAULT 0,
                    numero_componente TEXT,
                    nome_componente TEXT,
                    hmr_total INTEGER,
                    hmr_utilizado INTEGER,
                    hmr_restante INTEGER,
                    status_manutencao TEXT DEFAULT 'OK',
                    ultima_manutencao DATE,
                    proxima_manutencao DATE,
                    observacoes TEXT,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");
        }

        private void CreateGeneratorHistoryTables()
        {
            for (int i = 1; i <= 20; i++)
            {
                string tableName = $"UG{i:D2}_HourlyLog";
                ExecuteCommand($@"
                    CREATE TABLE IF NOT EXISTS {tableName} (
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        operational_date DATE NOT NULL,
                        hour INTEGER NOT NULL,
                        gen_kwh DECIMAL,
                        gen_kvarh DECIMAL,
                        consumo_s01 DECIMAL,
                        hmr_1 DECIMAL, hmr_2 DECIMAL, hmr_3 DECIMAL, hmr_4 DECIMAL, hmr_5 DECIMAL,
                        numero_partidas INTEGER,
                        fluxometro_kg DECIMAL,
                        nivel_carter_cm DECIMAL,
                        lavagem_turbina DECIMAL,
                        status TEXT,
                        descricao_indisponibilidade TEXT,
                        previsao_retorno TEXT,
                        abastecimento_lub_oil DECIMAL,
                        created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                        UNIQUE(operational_date, hour)
                    )
                ");
                ExecuteCommand($"CREATE INDEX IF NOT EXISTS idx_{tableName}_date ON {tableName}(operational_date)");
            }
        }

        private void CreateUtilityHistoryTable()
        {
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS Utility_HourlyLog (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    operational_date DATE NOT NULL,
                    hour INTEGER NOT NULL,
                    tag_name TEXT NOT NULL,
                    active_value DECIMAL,
                    active_accumulated DECIMAL,
                    reactive_value DECIMAL,
                    reactive_accumulated DECIMAL,
                    created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                    UNIQUE(operational_date, hour, tag_name)
                )
            ");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_utility_history_date ON Utility_HourlyLog(operational_date, tag_name)");
        }

        private void CreateAuditTables()
        {
            // Log Operacional
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS log_operacional (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    usuario_id INTEGER,
                    data_operacional DATE NOT NULL,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    tipo_acao TEXT NOT NULL,
                    tabela_afetada TEXT NOT NULL,
                    registro_id INTEGER,
                    descricao_acao TEXT,
                    dados_antigos_json TEXT DEFAULT '{}',
                    dados_novos_json TEXT DEFAULT '{}',
                    endereco_ip TEXT,
                    nome_maquina TEXT,
                    status_operacao TEXT DEFAULT 'Sucesso',
                    mensagem_erro TEXT,
                    is_critico BOOLEAN DEFAULT 0,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            // Arquivo RDT
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS arquivo_rdt (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    nome_arquivo TEXT,
                    caminho_arquivo TEXT,
                    tamanho_bytes INTEGER,
                    tipo_relatorio TEXT,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS logbook_eventos (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    turno_codigo TEXT NOT NULL,
                    turma_codigo TEXT,
                    tipo_evento TEXT NOT NULL,
                    hora_evento TEXT NOT NULL,
                    numero_ordem_servico TEXT,
                    supervisor TEXT,
                    executantes TEXT,
                    descricao TEXT,
                    created_by_user_id INTEGER,
                    created_by_username TEXT,
                    updated_by_user_id INTEGER,
                    created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                    updated_at DATETIME DEFAULT CURRENT_TIMESTAMP,
                    FOREIGN KEY (created_by_user_id) REFERENCES users(id)
                )
            ");

            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_logbook_eventos_data ON logbook_eventos(data_operacional)");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_logbook_eventos_data_hora ON logbook_eventos(data_operacional, hora_evento)");
            ExecuteCommand("CREATE INDEX IF NOT EXISTS idx_logbook_eventos_turno ON logbook_eventos(turno_codigo)");
        }

        private void CreateSafetyTables()
        {
            // Tabela para as Configurações Operacionais (Geral)
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS operational_settings (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    chave TEXT UNIQUE NOT NULL,
                    valor_texto TEXT,
                    valor_decimal DECIMAL,
                    descricao TEXT,
                    updated_at DATETIME DEFAULT CURRENT_TIMESTAMP
                )
            ");

            // Tabela para os Contadores Mestres de Segurança (Estado Atual)
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS safety_master_counters (
                    counter_key TEXT PRIMARY KEY,
                    current_value INTEGER DEFAULT 0,
                    last_reset_date DATE,
                    description TEXT
                )
            ");

            // Tabela para o Histórico Diário de Segurança (Snapshot por Dia)
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS seguranca_operacional (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE UNIQUE NOT NULL,
                    seg_dias_amb INTEGER,
                    seg_dias_com INTEGER,
                    seg_acid_sem INTEGER,
                    seg_acid_com INTEGER,
                    updated_at DATETIME DEFAULT CURRENT_TIMESTAMP
                )
            ");

            // Configuração Operacional (Geral)
            ExecuteCommand("INSERT OR IGNORE INTO operational_settings (chave, valor_decimal, descricao) VALUES ('PCI_PADRAO', 40.97, 'Poder Calorífico Inferior Padrao (MJ/kg)')");

            // Inicializar contadores se não existirem
            ExecuteCommand("INSERT OR IGNORE INTO safety_master_counters (counter_key, description) VALUES ('seg_dias_amb', 'Dias sem Acidentes Ambientais')");
            ExecuteCommand("INSERT OR IGNORE INTO safety_master_counters (counter_key, description) VALUES ('seg_dias_com', 'Dias sem Acidentes com Afastamento')");
            ExecuteCommand("INSERT OR IGNORE INTO safety_master_counters (counter_key, description) VALUES ('seg_acid_sem', 'Dias sem Acidentes sem Afastamento')");
            ExecuteCommand("INSERT OR IGNORE INTO safety_master_counters (counter_key, description) VALUES ('seg_acid_com', 'Dias sem Acidentes de Outro Tipo')");

            // Configuração de Menu
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS menu_configuracao (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    codigo_menu TEXT UNIQUE,
                    nome_menu TEXT NOT NULL,
                    tipo_menu TEXT,
                    descricao TEXT,
                    pagina_vinculada TEXT,
                    icone TEXT,
                    ordem_exibicao INTEGER DEFAULT 0,
                    is_ativo BOOLEAN DEFAULT 1,
                    requer_autorizacao BOOLEAN DEFAULT 1,
                    nivel_minimo TEXT DEFAULT 'Operacional',
                    meses_compativel TEXT,
                    modulo TEXT,
                    timestamp_criacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                    observacoes TEXT
                )
            ");

            // Configuração de E-mail
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS configuracao_email (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    numero_turno INTEGER UNIQUE,
                    timestamp_criacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                    timestamp_atualizacao DATETIME,
                    usuario_id_atualizacao INTEGER,
                    dados_emails_json TEXT DEFAULT '{}',
                    destinatarios TEXT,
                    cco TEXT,
                    assunto_padrao TEXT DEFAULT 'RDO Diário',
                    corpo_padrao TEXT,
                    is_ativo BOOLEAN DEFAULT 1,
                    envia_automaticamente BOOLEAN DEFAULT 0,
                    hora_envio INTEGER,
                    observacoes TEXT,
                    FOREIGN KEY (usuario_id_atualizacao) REFERENCES usuarios(id)
                )
            ");

            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS historico_envio_email (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    timestamp_criacao DATETIME DEFAULT CURRENT_TIMESTAMP,
                    data_relatorio DATE NOT NULL,
                    tipo_relatorio TEXT NOT NULL,
                    remetente TEXT,
                    destinatarios TEXT,
                    usuario_id INTEGER,
                    usuario_nome TEXT,
                    status TEXT NOT NULL,
                    mensagem TEXT,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            CreateIndex("idx_hist_email_relatorio", "historico_envio_email", "data_relatorio, tipo_relatorio");
            CreateIndex("idx_hist_email_status", "historico_envio_email", "status");

            // Configuração de Impressão
            ExecuteCommand(@"
                CREATE TABLE IF NOT EXISTS configuracao_impressao (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    data_operacional DATE NOT NULL,
                    usuario_id INTEGER,
                    timestamp_sistema DATETIME DEFAULT CURRENT_TIMESTAMP,
                    tipo_documento TEXT,
                    numero_copias INTEGER DEFAULT 1,
                    impressora TEXT,
                    opcoes_impressao_json TEXT DEFAULT '{}',
                    data_impressao DATETIME,
                    status_impressao TEXT DEFAULT 'Pendente',
                    numero_paginas INTEGER,
                    orientacao TEXT DEFAULT 'Retrato',
                    tamanho_papel TEXT DEFAULT 'A4',
                    observacoes TEXT,
                    FOREIGN KEY (usuario_id) REFERENCES usuarios(id)
                )
            ");

            CreateIndex("idx_log_timestamp", "log_operacional", "timestamp_sistema");
            CreateIndex("idx_log_usuario", "log_operacional", "usuario_id");
            CreateIndex("idx_log_critico", "log_operacional", "is_critico");
        }

        private void EnsureDefaultOperationalSettingsData()
        {
            ExecuteCommand(
                "INSERT OR IGNORE INTO operational_settings (chave, valor_decimal, descricao) VALUES (@chave, @valor, @descricao)",
                ("@chave", "PCI_PADRAO"),
                ("@valor", 40.97),
                ("@descricao", "Poder Calorífico Inferior Padrao (MJ/kg)")
            );

            var defaults = new (string Chave, double Valor, string Descricao)[]
            {
                ("nivel_max_carter_cm", 18.0, "Nível máximo operacional do carter"),
                ("nivel_min_carter_cm", 15.0, "Nível mínimo operacional do carter"),
                ("fator_cm_para_litros_lo", 66.0, "Fator de conversão cm → litros para óleo lubrificante"),
                ("densidade_lfo_kg_dm3", 0.85, "Densidade do LFO/Diesel em kg/dm³"),
                ("densidade_hfo_kg_dm3", 0.96, "Densidade do HFO em kg/dm3"),
                ("densidade_lubrificante_kg_dm3", 0.90, "Densidade do oleo lubrificante em kg/dm3"),
                ("densidade_borra_kg_dm3", 0.98, "Densidade da borra em kg/dm3"),
                ("lastro_hfo_tanque_1_m3", 250.0, "Lastro do HFO Tanque 1"),
                ("lastro_hfo_tanque_2_m3", 250.0, "Lastro do HFO Tanque 2"),
                ("lastro_hfo_tanque_inter_m3", 40.0, "Lastro do HFO Tanque Intermediário"),
                ("lastro_hfo_tanque_diario_m3", 60.0, "Lastro do HFO Tanque Diário"),
                ("lastro_tanque_lfo_m3", 25.0, "Lastro do tanque de LFO/Diesel"),
                ("sfoc_limit_padrao_kg_mwh", 300.0, "Limite padrão SFOC para todas as UGs (kg/MWh)")
            };

            foreach (var item in defaults)
            {
                ExecuteCommand(@"
                    INSERT OR IGNORE INTO app_settings (chave, valor, tipo, descricao, updated_at)
                    VALUES (@chave, @valor, 'decimal', @descricao, CURRENT_TIMESTAMP)",
                    ("@chave", item.Chave),
                    ("@valor", item.Valor.ToString("F2")),
                    ("@descricao", item.Descricao)
                );
            }

            for (int engineId = 1; engineId <= 20; engineId++)
            {
                ExecuteCommand(@"
                    INSERT OR IGNORE INTO app_settings (chave, valor, tipo, descricao, updated_at)
                    VALUES (@chave, @valor, 'decimal', @descricao, CURRENT_TIMESTAMP)",
                    ("@chave", $"sfoc_limit_engine_{engineId}_kg_mwh"),
                    ("@valor", "300.00"),
                    ("@descricao", $"Limite SFOC para UG {engineId} (kg/MWh)")
                );
            }

        }

        private void CreateIndex(string indexName, string tableName, string columnName)
        {
            string sql = $"CREATE INDEX IF NOT EXISTS {indexName} ON {tableName}({columnName})";
            ExecuteCommand(sql);
        }

        /// <summary>
        /// Versões assíncronas dos métodos para operações non-blocking
        /// </summary>

        /// <summary>
        /// Executa um comando SQL assincronamente (não retorna dados)
        /// </summary>
        public async Task<int> ExecuteCommandAsync(string sql, params (string, object)[] parameters)
        {
            return await Task.Run(() => ExecuteCommand(sql, parameters));
        }

        /// <summary>
        /// Executa um query assincronamente que retorna dados
        /// </summary>
        public async Task<DataTable> ExecuteQueryAsync(string sql, params (string, object)[] parameters)
        {
            return await Task.Run(() => ExecuteQuery(sql, parameters));
        }

        /// <summary>
        /// Executa uma query assincronamente e retorna um valor escalar
        /// </summary>
        public async Task<object?> ExecuteScalarAsync(string sql, params (string, object)[] parameters)
        {
            return await Task.Run(() => ExecuteScalar(sql, parameters));
        }

        public void Dispose()
        {
            Disconnect();
        }
    }
}
