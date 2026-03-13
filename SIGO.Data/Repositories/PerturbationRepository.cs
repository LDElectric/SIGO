using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using SIGO.Core.Models;

namespace SIGO.Data.Repositories
{
    public class PerturbationRepository
    {
        private readonly DatabaseManager _db;

        public PerturbationRepository(DatabaseManager db)
        {
            _db = db;
        }

        public int Create(PerturbationEvent item)
        {
            const string sql = @"
                INSERT INTO perturbation_events (
                    data_operacional,
                    timestamp_sistema,
                    usuario_id,
                    supervisor_nome,
                    ug_numero,
                    grupo,
                    bao_codigo,
                    data_hora_inicio,
                    data_hora_fim,
                    descricao_perturbacao,
                    causa_provavel,
                    acoes_tomadas,
                    observacoes
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _db.ExecuteCommand(
                sql,
                ("data_operacional", item.DataOperacional.Date),
                ("timestamp_sistema", item.TimestampSistema),
                ("usuario_id", item.UsuarioId ?? (object)DBNull.Value),
                ("supervisor_nome", NormalizeText(item.SupervisorNome)),
                ("ug_numero", item.UgNumero),
                ("grupo", NormalizeText(item.Grupo)),
                ("bao_codigo", NormalizeText(item.BaoCodigo)),
                ("data_hora_inicio", item.DataHoraInicio),
                ("data_hora_fim", item.DataHoraFim ?? (object)DBNull.Value),
                ("descricao_perturbacao", NormalizeText(item.DescricaoPerturbacao)),
                ("causa_provavel", NormalizeText(item.CausaProvavel)),
                ("acoes_tomadas", NormalizeText(item.AcoesTomadas)),
                ("observacoes", NormalizeText(item.Observacoes)));

            var lastId = _db.ExecuteScalar("SELECT last_insert_rowid()");
            return Convert.ToInt32(lastId, CultureInfo.InvariantCulture);
        }

        public void Update(PerturbationEvent item)
        {
            const string sql = @"
                UPDATE perturbation_events
                SET data_operacional = ?,
                    usuario_id = ?,
                    supervisor_nome = ?,
                    ug_numero = ?,
                    grupo = ?,
                    bao_codigo = ?,
                    data_hora_inicio = ?,
                    data_hora_fim = ?,
                    descricao_perturbacao = ?,
                    causa_provavel = ?,
                    acoes_tomadas = ?,
                    observacoes = ?
                WHERE id = ?";

            _db.ExecuteCommand(
                sql,
                ("data_operacional", item.DataOperacional.Date),
                ("usuario_id", item.UsuarioId ?? (object)DBNull.Value),
                ("supervisor_nome", NormalizeText(item.SupervisorNome)),
                ("ug_numero", item.UgNumero),
                ("grupo", NormalizeText(item.Grupo)),
                ("bao_codigo", NormalizeText(item.BaoCodigo)),
                ("data_hora_inicio", item.DataHoraInicio),
                ("data_hora_fim", item.DataHoraFim ?? (object)DBNull.Value),
                ("descricao_perturbacao", NormalizeText(item.DescricaoPerturbacao)),
                ("causa_provavel", NormalizeText(item.CausaProvavel)),
                ("acoes_tomadas", NormalizeText(item.AcoesTomadas)),
                ("observacoes", NormalizeText(item.Observacoes)),
                ("id", item.Id));
        }

        public void Delete(int id)
        {
            _db.ExecuteCommand("DELETE FROM perturbation_events WHERE id = ?", ("id", id));
        }

        public PerturbationEvent? GetById(int id)
        {
            var dt = _db.ExecuteQuery("SELECT * FROM perturbation_events WHERE id = ?", ("id", id));
            if (dt.Rows.Count == 0)
            {
                return null;
            }

            return Map(dt.Rows[0]);
        }

        public List<PerturbationEvent> GetByPeriod(DateTime startDate, DateTime endDate)
        {
            const string sql = @"
                SELECT *
                FROM perturbation_events
                                WHERE DATE(data_hora_inicio) >= DATE(?)
                                    AND DATE(data_hora_inicio) <= DATE(?)
                                ORDER BY data_hora_inicio DESC, id DESC";

            var dt = _db.ExecuteQuery(sql, ("startDate", startDate.Date), ("endDate", endDate.Date));
            return dt.Rows.Cast<DataRow>().Select(Map).ToList();
        }

        public List<PerturbationEvent> GetByFilter(DateTime? startDate, DateTime? endDate, string? grupo, int? ug)
        {
            const string sql = @"
                SELECT *
                FROM perturbation_events
                                WHERE (? IS NULL OR COALESCE(data_hora_fim, CURRENT_TIMESTAMP) >= ?)
                                    AND (? IS NULL OR data_hora_inicio < ?)
                                    AND (? IS NULL OR grupo = ?)
                                    AND (? IS NULL OR ug_numero = ?)
                                ORDER BY data_hora_inicio DESC, id DESC";

            DateTime? endExclusive = endDate?.Date.AddDays(1);

            var dt = _db.ExecuteQuery(
                sql,
                ("start1", startDate),
                ("start2", startDate?.Date),
                ("end1", endExclusive),
                ("end2", endExclusive),
                ("grupo1", string.IsNullOrWhiteSpace(grupo) ? null : grupo),
                ("grupo2", string.IsNullOrWhiteSpace(grupo) ? null : grupo),
                ("ug1", ug),
                ("ug2", ug));

            return dt.Rows.Cast<DataRow>().Select(Map).ToList();
        }

        public List<PerturbationEvent> GetRecent(int take = 50)
        {
            var dt = _db.ExecuteQuery(
                "SELECT * FROM perturbation_events ORDER BY data_hora_inicio DESC, id DESC LIMIT ?",
                ("take", take));

            return dt.Rows.Cast<DataRow>().Select(Map).ToList();
        }

        public List<PerturbationEvent> GetAll()
        {
            var dt = _db.ExecuteQuery("SELECT * FROM perturbation_events ORDER BY data_hora_inicio DESC, id DESC");
            return dt.Rows.Cast<DataRow>().Select(Map).ToList();
        }

        private static PerturbationEvent Map(DataRow row)
        {
            return new PerturbationEvent
            {
                Id = Convert.ToInt32(row["id"], CultureInfo.InvariantCulture),
                DataOperacional = Convert.ToDateTime(row["data_operacional"], CultureInfo.InvariantCulture),
                TimestampSistema = Convert.ToDateTime(row["timestamp_sistema"], CultureInfo.InvariantCulture),
                UsuarioId = row["usuario_id"] == DBNull.Value ? null : Convert.ToInt32(row["usuario_id"], CultureInfo.InvariantCulture),
                SupervisorNome = NormalizeText(row["supervisor_nome"]?.ToString()),
                UgNumero = Convert.ToInt32(row["ug_numero"], CultureInfo.InvariantCulture),
                Grupo = NormalizeText(row["grupo"]?.ToString()),
                BaoCodigo = NormalizeText(row["bao_codigo"]?.ToString()),
                DataHoraInicio = Convert.ToDateTime(row["data_hora_inicio"], CultureInfo.InvariantCulture),
                DataHoraFim = row["data_hora_fim"] == DBNull.Value ? null : Convert.ToDateTime(row["data_hora_fim"], CultureInfo.InvariantCulture),
                DescricaoPerturbacao = NormalizeText(row["descricao_perturbacao"]?.ToString()),
                CausaProvavel = NormalizeText(row["causa_provavel"]?.ToString()),
                AcoesTomadas = NormalizeText(row["acoes_tomadas"]?.ToString()),
                Observacoes = NormalizeText(row["observacoes"]?.ToString())
            };
        }

        private static string NormalizeText(string? value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            return value.Normalize(NormalizationForm.FormC);
        }
    }
}
