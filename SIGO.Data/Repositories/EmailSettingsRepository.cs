using System;
using System.Data;
using System.Text.Json;
using SIGO.Core.Models;
using SIGO.Core.Models.Enums;

namespace SIGO.Data.Repositories
{
    public class EmailSettingsRepository
    {
        private readonly DatabaseManager _db;
        private const string ConfigKeyProviderType = "email_provider_type";

        public EmailSettingsRepository(DatabaseManager db)
        {
            _db = db;
        }

        public EmailRecipientsConfiguration GetRecipientsConfiguration()
        {
            EnsureGlobalEmailRow();

            var dt = _db.ExecuteQuery(
                "SELECT dados_emails_json, corpo_padrao, assunto_padrao FROM configuracao_email WHERE numero_turno = @turno",
                ("@turno", 0));

            if (dt.Rows.Count == 0)
            {
                return new EmailRecipientsConfiguration();
            }

            var row = dt.Rows[0];
            var json = row["dados_emails_json"]?.ToString() ?? "{}";
            EmailRecipientsConfiguration config;
            try
            {
                config = JsonSerializer.Deserialize<EmailRecipientsConfiguration>(json,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                    ?? new EmailRecipientsConfiguration();
            }
            catch
            {
                config = new EmailRecipientsConfiguration();
            }

            var corpoPadrao = row["corpo_padrao"]?.ToString();
            if (!string.IsNullOrWhiteSpace(corpoPadrao))
            {
                config.BodyTemplate = corpoPadrao;
            }

            var assuntoPadrao = row["assunto_padrao"]?.ToString();
            if (!string.IsNullOrWhiteSpace(assuntoPadrao) && string.IsNullOrWhiteSpace(config.SubjectTemplateRdo))
            {
                config.SubjectTemplateRdo = assuntoPadrao;
            }

            return config;
        }

        public void SaveRecipientsConfiguration(EmailRecipientsConfiguration config, int? updatedByUserId)
        {
            EnsureGlobalEmailRow();

            NormalizeEmailList(config.RdoRecipients);
            NormalizeEmailList(config.CorporateRecipients);

            var json = JsonSerializer.Serialize(config);
            _db.ExecuteCommand(@"
                UPDATE configuracao_email
                   SET dados_emails_json = @json,
                       corpo_padrao = @corpo,
                       assunto_padrao = @assunto,
                       timestamp_atualizacao = @updatedAt,
                       usuario_id_atualizacao = @userId
                 WHERE numero_turno = @turno",
                ("@json", json),
                ("@corpo", config.BodyTemplate ?? string.Empty),
                ("@assunto", config.SubjectTemplateRdo ?? "RDO - {data}"),
                ("@updatedAt", DateTime.Now),
                ("@userId", updatedByUserId ?? (object)DBNull.Value),
                ("@turno", 0));
        }

        public EmailProviderSettings GetProviderSettings()
        {
            var settings = new EmailProviderSettings
            {
                ProviderType = ParseEnum(GetAppSetting(ConfigKeyProviderType), EmailProviderType.OutlookAuto)
            };

            return settings;
        }

        public void SaveProviderSettings(EmailProviderSettings settings)
        {
            UpsertAppSetting(ConfigKeyProviderType, settings.ProviderType.ToString(), "Tipo de provedor de e-mail");
        }

        public string[] GetRecipientsByReportType(ReportType reportType)
        {
            var cfg = GetRecipientsConfiguration();
            var list = reportType == ReportType.CorporateRDO
                ? cfg.CorporateRecipients
                : cfg.RdoRecipients;
            NormalizeEmailList(list);
            return list.ToArray();
        }

        private void EnsureGlobalEmailRow()
        {
            _db.ExecuteCommand(@"
                INSERT OR IGNORE INTO configuracao_email
                (numero_turno, dados_emails_json, assunto_padrao, corpo_padrao, is_ativo, envia_automaticamente)
                VALUES (@turno, @json, @assunto, @corpo, 1, 0)",
                ("@turno", 0),
                ("@json", "{}"),
                ("@assunto", "RDO - {data}"),
                ("@corpo", "Prezados,\n\nSegue relatório diário em anexo.\n\nAtenciosamente."));
        }

        private string? GetAppSetting(string key)
        {
            var value = _db.ExecuteScalar("SELECT valor FROM app_settings WHERE chave = @chave", ("@chave", key));
            return value?.ToString();
        }

        private void UpsertAppSetting(string key, string? value, string description)
        {
            _db.ExecuteCommand(@"
                INSERT INTO app_settings (chave, valor, tipo, descricao, updated_at)
                VALUES (@chave, @valor, 'text', @descricao, @updated)
                ON CONFLICT(chave) DO UPDATE SET
                    valor = excluded.valor,
                    descricao = excluded.descricao,
                    updated_at = excluded.updated_at",
                ("@chave", key),
                ("@valor", value ?? string.Empty),
                ("@descricao", description),
                ("@updated", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")));
        }

        private static void NormalizeEmailList(System.Collections.Generic.List<string> list)
        {
            for (var i = list.Count - 1; i >= 0; i--)
            {
                var email = (list[i] ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(email))
                {
                    list.RemoveAt(i);
                    continue;
                }

                list[i] = email;
            }

            var distinct = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = list.Count - 1; i >= 0; i--)
            {
                if (!distinct.Add(list[i]))
                {
                    list.RemoveAt(i);
                }
            }
        }

        private static TEnum ParseEnum<TEnum>(string? value, TEnum fallback) where TEnum : struct, Enum
        {
            if (!string.IsNullOrWhiteSpace(value) && Enum.TryParse<TEnum>(value, true, out var parsed))
                return parsed;
            return fallback;
        }
    }
}