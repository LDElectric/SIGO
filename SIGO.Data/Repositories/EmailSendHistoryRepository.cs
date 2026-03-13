using System;
using System.Data;
using System.Globalization;
using SIGO.Core.Models;
using SIGO.Core.Models.Enums;

namespace SIGO.Data.Repositories
{
    public class EmailSendHistoryRepository
    {
        private readonly DatabaseManager _db;

        public EmailSendHistoryRepository(DatabaseManager db)
        {
            _db = db;
        }

        public void RegisterAttempt(
            DateTime reportDate,
            ReportType reportType,
            string? senderEmail,
            string[] recipients,
            int? userId,
            string? userName,
            EmailSendStatus status,
            string message)
        {
            var recipientsRaw = recipients == null || recipients.Length == 0
                ? string.Empty
                : string.Join(";", recipients);

            var safeUserId = ResolveValidUserId(userId);

            try
            {
                InsertAttempt(reportDate, reportType, senderEmail, recipientsRaw, safeUserId, userName, status, message);
            }
            catch
            {
                InsertAttempt(reportDate, reportType, senderEmail, recipientsRaw, null, userName, status, message);
            }
        }

        private void InsertAttempt(
            DateTime reportDate,
            ReportType reportType,
            string? senderEmail,
            string recipientsRaw,
            int? userId,
            string? userName,
            EmailSendStatus status,
            string message)
        {
            _db.ExecuteCommand(@"
                INSERT INTO historico_envio_email
                (data_relatorio, tipo_relatorio, remetente, destinatarios, usuario_id, usuario_nome, status, mensagem)
                VALUES (@dataRelatorio, @tipoRelatorio, @remetente, @destinatarios, @usuarioId, @usuarioNome, @status, @mensagem)",
                ("@dataRelatorio", reportDate.Date.ToString("yyyy-MM-dd")),
                ("@tipoRelatorio", reportType.ToString()),
                ("@remetente", senderEmail ?? string.Empty),
                ("@destinatarios", recipientsRaw),
                ("@usuarioId", userId ?? (object)DBNull.Value),
                ("@usuarioNome", userName ?? string.Empty),
                ("@status", status.ToString()),
                ("@mensagem", message ?? string.Empty));
        }

        private int? ResolveValidUserId(int? userId)
        {
            if (!userId.HasValue)
                return null;

            var exists = _db.ExecuteScalar(
                "SELECT 1 FROM usuarios WHERE id = @id LIMIT 1",
                ("@id", userId.Value));

            return exists == null || exists == DBNull.Value ? null : userId.Value;
        }

        public EmailSendHistoryItem? GetLastAttemptByReport(DateTime reportDate, ReportType reportType)
        {
            var dt = _db.ExecuteQuery(@"
                SELECT id, timestamp_criacao, data_relatorio, tipo_relatorio, remetente, destinatarios, usuario_id, usuario_nome, status, mensagem
                  FROM historico_envio_email
                 WHERE data_relatorio = @dataRelatorio
                   AND tipo_relatorio = @tipoRelatorio
                 ORDER BY id DESC
                 LIMIT 1",
                ("@dataRelatorio", reportDate.Date.ToString("yyyy-MM-dd")),
                ("@tipoRelatorio", reportType.ToString()));

            if (dt.Rows.Count == 0)
                return null;

            return Map(dt.Rows[0]);
        }

        public EmailSendHistoryItem? GetLastSuccessfulByReport(DateTime reportDate, ReportType reportType)
        {
            var dt = _db.ExecuteQuery(@"
                SELECT id, timestamp_criacao, data_relatorio, tipo_relatorio, remetente, destinatarios, usuario_id, usuario_nome, status, mensagem
                  FROM historico_envio_email
                 WHERE data_relatorio = @dataRelatorio
                   AND tipo_relatorio = @tipoRelatorio
                   AND status = @status
                 ORDER BY id DESC
                 LIMIT 1",
                ("@dataRelatorio", reportDate.Date.ToString("yyyy-MM-dd")),
                ("@tipoRelatorio", reportType.ToString()),
                ("@status", EmailSendStatus.Success.ToString()));

            if (dt.Rows.Count == 0)
                return null;

            return Map(dt.Rows[0]);
        }

        private static EmailSendHistoryItem Map(DataRow row)
        {
            var statusText = row["status"]?.ToString();
            if (!Enum.TryParse(statusText, true, out EmailSendStatus status))
                status = EmailSendStatus.Failed;

            var reportTypeText = row["tipo_relatorio"]?.ToString();
            if (!Enum.TryParse(reportTypeText, true, out ReportType reportType))
                reportType = ReportType.StandardRDO;

            return new EmailSendHistoryItem
            {
                Id = Convert.ToInt64(row["id"]),
                CreatedAt = ParseTimestampToLocal(row["timestamp_criacao"]),
                ReportDate = ParseDate(row["data_relatorio"]).Date,
                ReportType = reportType,
                SenderEmail = row["remetente"]?.ToString(),
                Recipients = row["destinatarios"]?.ToString(),
                UserId = row["usuario_id"] == DBNull.Value ? null : Convert.ToInt32(row["usuario_id"]),
                UserName = row["usuario_nome"]?.ToString(),
                Status = status,
                Message = row["mensagem"]?.ToString() ?? string.Empty
            };
        }

        private static DateTime ParseDate(object value)
        {
            if (value is DateTime dt)
                return dt;

            var text = value?.ToString() ?? string.Empty;
            if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var parsed))
                return parsed;

            if (DateTime.TryParse(text, out parsed))
                return parsed;

            return DateTime.Now;
        }

        private static DateTime ParseTimestampToLocal(object value)
        {
            if (value is DateTime dt)
            {
                if (dt.Kind == DateTimeKind.Utc)
                    return dt.ToLocalTime();

                if (dt.Kind == DateTimeKind.Unspecified)
                    return DateTime.SpecifyKind(dt, DateTimeKind.Utc).ToLocalTime();

                return dt;
            }

            var text = value?.ToString() ?? string.Empty;

            if (DateTime.TryParseExact(
                text,
                "yyyy-MM-dd HH:mm:ss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var utcParsed))
            {
                return utcParsed.ToLocalTime();
            }

            if (DateTime.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out utcParsed))
            {
                return utcParsed.ToLocalTime();
            }

            return ParseDate(value ?? string.Empty);
        }
    }
}
