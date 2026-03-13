using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Globalization;

namespace SIGO.Data.Repositories
{
    public class DatabaseMaintenanceRepository
    {
        private readonly DatabaseManager _dbManager;
        private const string BackupDirectoryKey = "db_backup_directory";
        private const string LastBackupAtKey = "last_backup_at";

        public DatabaseMaintenanceRepository(DatabaseManager dbManager)
        {
            _dbManager = dbManager;
        }

        public string GetBackupDirectory()
        {
            const string sql = "SELECT valor FROM app_settings WHERE chave = @chave";
            var result = _dbManager.ExecuteScalar(sql, ("@chave", BackupDirectoryKey));

            if (result != null && !string.IsNullOrWhiteSpace(result.ToString()))
            {
                return result.ToString()!;
            }

            string defaultDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "SIGO_Backups"
            );

            SetBackupDirectory(defaultDir);
            return defaultDir;
        }

        public void SetBackupDirectory(string directoryPath)
        {
            const string sql = @"
                INSERT OR REPLACE INTO app_settings (chave, valor, tipo, descricao, updated_at)
                VALUES (@chave, @valor, 'text', @descricao, @updated_at)";

            _dbManager.ExecuteCommand(sql,
                ("@chave", BackupDirectoryKey),
                ("@valor", directoryPath),
                ("@descricao", "Diretório para backup automático do banco"),
                ("@updated_at", DateTime.Now));
        }

        public DateTime? GetLastBackupAt()
        {
            const string sql = "SELECT valor FROM app_settings WHERE chave = @chave";
            var result = _dbManager.ExecuteScalar(sql, ("@chave", LastBackupAtKey));
            if (result == null)
                return null;

            var text = result.ToString();
            if (string.IsNullOrWhiteSpace(text))
                return null;

            if (DateTime.TryParseExact(text, "o", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
                return parsed;

            if (DateTime.TryParse(text, out parsed))
                return parsed;

            return null;
        }

        public void SetLastBackupAt(DateTime dateTime)
        {
            const string sql = @"
                INSERT OR REPLACE INTO app_settings (chave, valor, tipo, descricao, updated_at)
                VALUES (@chave, @valor, 'text', @descricao, @updated_at)";

            _dbManager.ExecuteCommand(sql,
                ("@chave", LastBackupAtKey),
                ("@valor", dateTime.ToString("o", CultureInfo.InvariantCulture)),
                ("@descricao", "Data/hora do último backup de banco"),
                ("@updated_at", DateTime.Now));
        }

        public string CreateOperationalDayBackup(DateTime operationalDate)
        {
            string backupDirectory = GetBackupDirectory();
            Directory.CreateDirectory(backupDirectory);

            foreach (var existing in Directory.GetFiles(backupDirectory, "SIGO_backup_*.db"))
            {
                try { File.Delete(existing); } catch { }
            }

            string backupFileName = $"SIGO_backup_{operationalDate:ddMMyyyy}.db";
            string backupPath = Path.Combine(backupDirectory, backupFileName);

            if (File.Exists(backupPath))
            {
                File.Delete(backupPath);
            }

            string escapedBackupPath = backupPath.Replace("'", "''");
            _dbManager.ExecuteCommand($"VACUUM INTO '{escapedBackupPath}'");

            return backupPath;
        }

        public int ClearAllOperationalData()
        {
            var protectedTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "users",
                "usuarios",
                "turmas",
                "turnos",
                "usuario_turno",
                "app_settings",
                "configuracao_email",
                "configuracao_impressao",
                "menu_configuracao"
            };

            DataTable dtTables = _dbManager.ExecuteQuery(@"
                SELECT name
                FROM sqlite_master
                WHERE type = 'table'
                  AND name NOT LIKE 'sqlite_%'
                ORDER BY name");

            int affectedRows = 0;

            _dbManager.ExecuteCommand("PRAGMA foreign_keys = OFF");
            try
            {
                using var tx = _dbManager.BeginTransaction();

                foreach (DataRow row in dtTables.Rows)
                {
                    string tableName = row["name"]?.ToString() ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(tableName) || protectedTables.Contains(tableName))
                    {
                        continue;
                    }

                    string escapedTable = tableName.Replace("'", "''");
                    affectedRows += _dbManager.ExecuteCommandWithTransaction($"DELETE FROM [{escapedTable}]", tx);
                }

                tx.Commit();
            }
            finally
            {
                _dbManager.ExecuteCommand("PRAGMA foreign_keys = ON");
            }

            return affectedRows;
        }
    }
}