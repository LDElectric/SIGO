using System;
using System.Collections.Generic;
using System.Data;
using SIGO.Core.Models;

namespace SIGO.Data.Repositories
{
    /// <summary>
    /// Repositório para operações com auditoria
    /// </summary>
    public class AuditRepository
    {
        private readonly DatabaseManager _db;

        public AuditRepository(DatabaseManager db)
        {
            _db = db;
        }

        public void LogAction(int? usuarioId, string acao, string tabela, int? registroId, string? dadosAntigos, string? dadosNovos)
        {
            _db.ExecuteCommand(
                @"INSERT INTO auditoria (usuario_id, acao, tabela, registro_id, dados_antigos, dados_novos, timestamp)
                  VALUES (@usuario_id, @acao, @tabela, @registro_id, @dados_antigos, @dados_novos, @timestamp)",
                ("@usuario_id", usuarioId ?? (object)DBNull.Value),
                ("@acao", acao),
                ("@tabela", tabela),
                ("@registro_id", registroId ?? (object)DBNull.Value),
                ("@dados_antigos", dadosAntigos ?? string.Empty),
                ("@dados_novos", dadosNovos ?? string.Empty),
                ("@timestamp", DateTime.Now)
            );
        }

        public List<AuditLog> GetByUsuario(int usuarioId, int limit = 100)
        {
            var dt = _db.ExecuteQuery(
                @"SELECT * FROM auditoria WHERE usuario_id = @usuario_id
                  ORDER BY timestamp DESC LIMIT @limit",
                ("@usuario_id", usuarioId),
                ("@limit", limit)
            );
            return MapToList(dt);
        }

        public List<AuditLog> GetByTabela(string tabela, int limit = 100)
        {
            var dt = _db.ExecuteQuery(
                @"SELECT * FROM auditoria WHERE tabela = @tabela
                  ORDER BY timestamp DESC LIMIT @limit",
                ("@tabela", tabela),
                ("@limit", limit)
            );
            return MapToList(dt);
        }

        public List<AuditLog> GetByDateRange(DateTime startDate, DateTime endDate)
        {
            var dt = _db.ExecuteQuery(
                @"SELECT * FROM auditoria WHERE timestamp BETWEEN @start AND @end
                  ORDER BY timestamp DESC",
                ("@start", startDate),
                ("@end", endDate)
            );
            return MapToList(dt);
        }

        private List<AuditLog> MapToList(DataTable dt)
        {
            var logs = new List<AuditLog>();
            foreach (DataRow row in dt.Rows)
            {
                logs.Add(new AuditLog
                {
                    Id = Convert.ToInt32(row["id"]),
                    UsuarioId = row["usuario_id"] != DBNull.Value ? Convert.ToInt32(row["usuario_id"]) : null,
                    Acao = row["acao"].ToString() ?? string.Empty,
                    Tabela = row["tabela"].ToString() ?? string.Empty,
                    RegistroId = row["registro_id"] != DBNull.Value ? Convert.ToInt32(row["registro_id"]) : null,
                    DadosAntigos = row["dados_antigos"].ToString() ?? string.Empty,
                    DadosNovos = row["dados_novos"].ToString() ?? string.Empty,
                    Timestamp = (DateTime)row["timestamp"]
                });
            }
            return logs;
        }
    }
}
