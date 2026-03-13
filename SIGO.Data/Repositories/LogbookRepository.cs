using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using SIGO.Core.Models;

namespace SIGO.Data.Repositories
{
    public class LogbookRepository
    {
        private readonly DatabaseManager _db;

        public LogbookRepository(DatabaseManager db)
        {
            _db = db;
        }

        public List<LogbookEvent> GetByOperationalDate(DateTime operationalDate)
        {
            const string sql = @"
                SELECT *
                FROM logbook_eventos
                WHERE DATE(data_operacional) = DATE(?)
                ORDER BY hora_evento ASC, id ASC";

            var dt = _db.ExecuteQuery(sql, ("data_operacional", operationalDate.Date));
            return dt.Rows.Cast<DataRow>().Select(Map).ToList();
        }

        public List<LogbookEvent> GetByPeriod(DateTime startDate, DateTime endDate)
        {
            const string sql = @"
                SELECT *
                FROM logbook_eventos
                WHERE DATE(data_operacional) >= DATE(?)
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional ASC, hora_evento ASC, id ASC";

            var dt = _db.ExecuteQuery(sql,
                ("data_inicio", startDate.Date),
                ("data_fim", endDate.Date));

            return dt.Rows.Cast<DataRow>().Select(Map).ToList();
        }

        public int Upsert(LogbookEvent item)
        {
            if (item.Id <= 0)
            {
                const string insertSql = @"
                    INSERT INTO logbook_eventos (
                        data_operacional, turno_codigo, turma_codigo, tipo_evento,
                        hora_evento, numero_ordem_servico, supervisor, executantes,
                        descricao, created_by_user_id, created_by_username,
                        updated_by_user_id, created_at, updated_at
                    ) VALUES (
                        ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, CURRENT_TIMESTAMP, CURRENT_TIMESTAMP
                    )";

                _db.ExecuteCommand(insertSql,
                    ("data_operacional", item.DataOperacional.Date),
                    ("turno_codigo", item.TurnoCodigo),
                    ("turma_codigo", item.TurmaCodigo),
                    ("tipo_evento", NormalizeEventType(item.TipoEvento)),
                    ("hora_evento", NormalizeHour(item.HoraEvento)),
                    ("numero_ordem_servico", item.NumeroOrdemServico ?? string.Empty),
                    ("supervisor", item.Supervisor ?? string.Empty),
                    ("executantes", item.Executantes ?? string.Empty),
                    ("descricao", item.Descricao ?? string.Empty),
                    ("created_by_user_id", item.CreatedByUserId.HasValue ? (object)item.CreatedByUserId.Value : DBNull.Value),
                    ("created_by_username", item.CreatedByUsername ?? string.Empty),
                    ("updated_by_user_id", item.UpdatedByUserId.HasValue ? (object)item.UpdatedByUserId.Value : DBNull.Value));

                return Convert.ToInt32(_db.ExecuteScalar("SELECT last_insert_rowid()"), CultureInfo.InvariantCulture);
            }

            const string updateSql = @"
                UPDATE logbook_eventos
                SET turno_codigo = ?,
                    turma_codigo = ?,
                    tipo_evento = ?,
                    hora_evento = ?,
                    numero_ordem_servico = ?,
                    supervisor = ?,
                    executantes = ?,
                    descricao = ?,
                    updated_by_user_id = ?,
                    updated_at = CURRENT_TIMESTAMP
                WHERE id = ?";

            _db.ExecuteCommand(updateSql,
                ("turno_codigo", item.TurnoCodigo),
                ("turma_codigo", item.TurmaCodigo),
                ("tipo_evento", NormalizeEventType(item.TipoEvento)),
                ("hora_evento", NormalizeHour(item.HoraEvento)),
                ("numero_ordem_servico", item.NumeroOrdemServico ?? string.Empty),
                ("supervisor", item.Supervisor ?? string.Empty),
                ("executantes", item.Executantes ?? string.Empty),
                ("descricao", item.Descricao ?? string.Empty),
                ("updated_by_user_id", item.UpdatedByUserId.HasValue ? (object)item.UpdatedByUserId.Value : DBNull.Value),
                ("id", item.Id));

            return item.Id;
        }

        public void Delete(int id)
        {
            _db.ExecuteCommand("DELETE FROM logbook_eventos WHERE id = ?", ("id", id));
        }

        public void ReplaceForDate(DateTime operationalDate, IEnumerable<LogbookEvent> events)
        {
            var eventList = events?.ToList() ?? new List<LogbookEvent>();

            _db.Connect();
            using var tx = _db.BeginTransaction();
            try
            {
                _db.ExecuteCommandWithTransaction(
                    "DELETE FROM logbook_eventos WHERE DATE(data_operacional) = DATE(?)",
                    tx,
                    ("data_operacional", operationalDate.Date));

                const string insertSql = @"
                    INSERT INTO logbook_eventos (
                        data_operacional, turno_codigo, turma_codigo, tipo_evento,
                        hora_evento, numero_ordem_servico, supervisor, executantes,
                        descricao, created_by_user_id, created_by_username,
                        updated_by_user_id, created_at, updated_at
                    ) VALUES (
                        ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, CURRENT_TIMESTAMP, CURRENT_TIMESTAMP
                    )";

                foreach (var item in eventList.OrderBy(e => NormalizeHour(e.HoraEvento)).ThenBy(e => e.Id))
                {
                    _db.ExecuteCommandWithTransaction(insertSql,
                        tx,
                        ("data_operacional", operationalDate.Date),
                        ("turno_codigo", item.TurnoCodigo),
                        ("turma_codigo", item.TurmaCodigo),
                        ("tipo_evento", NormalizeEventType(item.TipoEvento)),
                        ("hora_evento", NormalizeHour(item.HoraEvento)),
                        ("numero_ordem_servico", item.NumeroOrdemServico ?? string.Empty),
                        ("supervisor", item.Supervisor ?? string.Empty),
                        ("executantes", item.Executantes ?? string.Empty),
                        ("descricao", item.Descricao ?? string.Empty),
                        ("created_by_user_id", item.CreatedByUserId.HasValue ? (object)item.CreatedByUserId.Value : DBNull.Value),
                        ("created_by_username", item.CreatedByUsername ?? string.Empty),
                        ("updated_by_user_id", item.UpdatedByUserId.HasValue ? (object)item.UpdatedByUserId.Value : DBNull.Value));
                }

                tx.Commit();
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        private static string NormalizeEventType(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return LogbookEventTypes.Rotina;

            var trimmed = value.Trim();
            if (string.Equals(trimmed, LogbookEventTypes.SinistroLegacy, StringComparison.OrdinalIgnoreCase))
                return LogbookEventTypes.Acidente;

            return LogbookEventTypes.All.Contains(trimmed)
                ? trimmed
                : LogbookEventTypes.Rotina;
        }

        private static string NormalizeHour(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);

            if (TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out var ts))
                return $"{(int)ts.TotalHours:D2}:{ts.Minutes:D2}";

            if (DateTime.TryParse(value, CultureInfo.GetCultureInfo("pt-BR"), DateTimeStyles.None, out var dt))
                return dt.ToString("HH:mm", CultureInfo.InvariantCulture);

            return DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        private static LogbookEvent Map(DataRow row)
        {
            return new LogbookEvent
            {
                Id = Convert.ToInt32(row["id"], CultureInfo.InvariantCulture),
                DataOperacional = Convert.ToDateTime(row["data_operacional"], CultureInfo.InvariantCulture),
                TurnoCodigo = row["turno_codigo"]?.ToString() ?? string.Empty,
                TurmaCodigo = row["turma_codigo"]?.ToString() ?? string.Empty,
                TipoEvento = NormalizeEventType(row["tipo_evento"]?.ToString()),
                HoraEvento = NormalizeHour(row["hora_evento"]?.ToString()),
                NumeroOrdemServico = row["numero_ordem_servico"]?.ToString() ?? string.Empty,
                Supervisor = row["supervisor"]?.ToString() ?? string.Empty,
                Executantes = row["executantes"]?.ToString() ?? string.Empty,
                Descricao = row["descricao"]?.ToString() ?? string.Empty,
                CreatedByUserId = row["created_by_user_id"] == DBNull.Value ? null : Convert.ToInt32(row["created_by_user_id"], CultureInfo.InvariantCulture),
                CreatedByUsername = row["created_by_username"]?.ToString() ?? string.Empty,
                UpdatedByUserId = row["updated_by_user_id"] == DBNull.Value ? null : Convert.ToInt32(row["updated_by_user_id"], CultureInfo.InvariantCulture),
                CreatedAt = row["created_at"] == DBNull.Value
                    ? DateTime.Now
                    : Convert.ToDateTime(row["created_at"], CultureInfo.InvariantCulture),
                UpdatedAt = row["updated_at"] == DBNull.Value
                    ? DateTime.Now
                    : Convert.ToDateTime(row["updated_at"], CultureInfo.InvariantCulture)
            };
        }
    }
}
