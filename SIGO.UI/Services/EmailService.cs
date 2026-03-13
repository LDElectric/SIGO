using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using SIGO.Core.Models;
using SIGO.Core.Models.Enums;
using SIGO.Data.Repositories;

namespace SIGO.UI.Services
{
    public interface IEmailProvider
    {
        Task SendAsync(string from, string[] to, string subject, string body, string? attachmentPath = null);
    }

    public class OutlookDesktopEmailProvider : IEmailProvider
    {
        public static bool IsAvailable()
        {
            try
            {
                return Type.GetTypeFromProgID("Outlook.Application") != null;
            }
            catch
            {
                return false;
            }
        }

        public Task SendAsync(string from, string[] to, string subject, string body, string? attachmentPath = null)
        {
            object? outlookApp = null;
            object? mailItem = null;

            try
            {
                var outlookType = Type.GetTypeFromProgID("Outlook.Application")
                    ?? throw new InvalidOperationException("Outlook não está instalado neste computador.");

                outlookApp = Activator.CreateInstance(outlookType)
                    ?? throw new InvalidOperationException("Não foi possível iniciar o Outlook.");

                dynamic app = outlookApp;
                mailItem = app.CreateItem(0);
                dynamic mail = mailItem;

                mail.To = string.Join(";", to.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()));
                mail.Subject = subject;
                mail.Body = body;

                if (!string.IsNullOrWhiteSpace(attachmentPath) && File.Exists(attachmentPath))
                {
                    mail.Attachments.Add(attachmentPath);
                }

                mail.Send();
                return Task.CompletedTask;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Falha ao enviar pelo Outlook local: {ex.Message}", ex);
            }
            finally
            {
                if (mailItem != null && Marshal.IsComObject(mailItem))
                    Marshal.FinalReleaseComObject(mailItem);
                if (outlookApp != null && Marshal.IsComObject(outlookApp))
                    Marshal.FinalReleaseComObject(outlookApp);
            }
        }
    }

    public class Office365WebEmailProvider : IEmailProvider
    {
        public Task SendAsync(string from, string[] to, string subject, string body, string? attachmentPath = null)
        {
            var toJoined = string.Join(";", to.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()));
            if (string.IsNullOrWhiteSpace(toJoined))
                throw new InvalidOperationException("Nenhum destinatário informado para envio no Office 365.");

            var fullBody = body;
            if (!string.IsNullOrWhiteSpace(attachmentPath) && File.Exists(attachmentPath))
            {
                fullBody += $"\n\nAnexo gerado automaticamente em:\n{attachmentPath}\n\nNo Outlook Web, anexe este arquivo antes de clicar em Enviar.";
            }

            var url =
                "https://outlook.office.com/mail/deeplink/compose" +
                $"?to={Uri.EscapeDataString(toJoined)}" +
                $"&subject={Uri.EscapeDataString(subject)}" +
                $"&body={Uri.EscapeDataString(fullBody)}";

            var psi = new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            };

            Process.Start(psi);
            return Task.CompletedTask;
        }
    }

    public class EmailService
    {
        private readonly EmailSettingsRepository _settingsRepository;
        private readonly EmailSendHistoryRepository? _sendHistoryRepository;

        public EmailService(EmailSettingsRepository settingsRepository, EmailSendHistoryRepository? sendHistoryRepository = null)
        {
            _settingsRepository = settingsRepository;
            _sendHistoryRepository = sendHistoryRepository;
        }

        public async Task<EmailSendResult> SendReportAsync(EmailSendRequest request)
        {
            string[] recipients = Array.Empty<string>();
            string sender = string.Empty;

            try
            {
                if (!request.ForceSendWithoutSignature && !HasMatchingUserSignature(request.LoggedUserName))
                {
                    var usuario = string.IsNullOrWhiteSpace(request.LoggedUserName) ? "usuário logado" : request.LoggedUserName;
                    return new EmailSendResult
                    {
                        Success = false,
                        Status = EmailSendStatus.Failed,
                        RequiresUserConfirmation = true,
                        Message =
                            $"Não foi detectada assinatura do Outlook compatível com '{usuario}'.\n\n" +
                            "Para manter a rastreabilidade, recomenda-se configurar assinatura no Outlook com nome e contato.\n\n" +
                            "Deseja enviar o e-mail mesmo assim?"
                    };
                }

                recipients = _settingsRepository.GetRecipientsByReportType(request.ReportType);
                if (recipients.Length == 0)
                {
                    return new EmailSendResult
                    {
                        Success = false,
                        Status = EmailSendStatus.Failed,
                        Message = "Nenhum destinatário configurado para este tipo de relatório."
                    };
                }

                var providerSettings = _settingsRepository.GetProviderSettings();
                var recipientsConfig = _settingsRepository.GetRecipientsConfiguration();
                sender = ResolveSender(providerSettings, request.LoggedUserEmail);

                if (!HasInternetConnection())
                {
                    const string offlineMessage = "Envio cancelado: sem conexão com a internet. Tente novamente quando a conexão for restabelecida.";

                    RegisterAttempt(request, sender, recipients, EmailSendStatus.CanceledNoInternet, offlineMessage);
                    return new EmailSendResult
                    {
                        Success = false,
                        Status = EmailSendStatus.CanceledNoInternet,
                        Message = offlineMessage
                    };
                }

                var lastSuccessful = providerSettings.ProviderType == EmailProviderType.OutlookAuto
                    ? _sendHistoryRepository?.GetLastSuccessfulByReport(request.ReportDate, request.ReportType)
                    : null;

                if (lastSuccessful != null)
                {
                    var duplicateMessage = BuildDuplicateMessage(lastSuccessful);
                    RegisterAttempt(request, sender, recipients, EmailSendStatus.BlockedDuplicate, duplicateMessage);

                    return new EmailSendResult
                    {
                        Success = false,
                        Status = EmailSendStatus.BlockedDuplicate,
                        Message = duplicateMessage,
                        LastSuccessfulSendAt = lastSuccessful.CreatedAt,
                        LastSuccessfulSendBy = lastSuccessful.UserName
                    };
                }

                var subjectTemplate = request.ReportType == ReportType.CorporateRDO
                    ? recipientsConfig.SubjectTemplateCorporate
                    : recipientsConfig.SubjectTemplateRdo;

                var subject = FormatSubject(subjectTemplate, request.ReportDate, request.ReportType);
                var body = string.IsNullOrWhiteSpace(recipientsConfig.BodyTemplate)
                    ? "Segue relatório em anexo."
                    : recipientsConfig.BodyTemplate;

                var result = await DispatchWithFallbackAsync(providerSettings, sender, recipients, subject, body, request.AttachmentPath);
                RegisterAttempt(request, sender, recipients, result.Status, result.Message);
                return result;
            }
            catch (Exception ex)
            {
                var errorMessage = $"Falha no envio de e-mail: {ex.Message}";
                RegisterAttempt(request, sender, recipients, EmailSendStatus.Failed, errorMessage);

                return new EmailSendResult
                {
                    Success = false,
                    Status = EmailSendStatus.Failed,
                    Message = errorMessage
                };
            }
        }

        public async Task<EmailSendResult> SendTestAsync(string recipientEmail)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(recipientEmail))
                {
                    return new EmailSendResult
                    {
                        Success = false,
                        Status = EmailSendStatus.Failed,
                        Message = "Informe um e-mail de destino para teste."
                    };
                }

                if (!HasInternetConnection())
                {
                    return new EmailSendResult
                    {
                        Success = false,
                        Status = EmailSendStatus.CanceledNoInternet,
                        Message = "Teste cancelado: sem conexão com a internet."
                    };
                }

                var providerSettings = _settingsRepository.GetProviderSettings();
                var sender = ResolveSender(providerSettings, recipientEmail);
                return await DispatchWithFallbackAsync(
                    providerSettings,
                    sender,
                    new[] { recipientEmail },
                    "Teste de configuração de e-mail",
                    "Este é um e-mail de teste do SIGO.",
                    null);
            }
            catch (Exception ex)
            {
                return new EmailSendResult
                {
                    Success = false,
                    Status = EmailSendStatus.Failed,
                    Message = $"Falha no envio de teste: {ex.Message}"
                };
            }
        }

        private static IEmailProvider BuildProvider(EmailProviderSettings providerSettings)
        {
            return providerSettings.ProviderType switch
            {
                EmailProviderType.OutlookAuto => new OutlookDesktopEmailProvider(),
                EmailProviderType.Office365Web => new Office365WebEmailProvider(),
                _ => new OutlookDesktopEmailProvider()
            };
        }

        private static async Task<EmailSendResult> DispatchWithFallbackAsync(
            EmailProviderSettings providerSettings,
            string sender,
            string[] recipients,
            string subject,
            string body,
            string? attachmentPath)
        {
            if (providerSettings.ProviderType == EmailProviderType.OutlookAuto)
            {
                try
                {
                    var outlookProvider = new OutlookDesktopEmailProvider();
                    await outlookProvider.SendAsync(sender, recipients, subject, body, attachmentPath);
                    return new EmailSendResult
                    {
                        Success = true,
                        Status = EmailSendStatus.Success,
                        Message = $"E-mail enviado pelo Outlook local para {recipients.Length} destinatário(s)."
                    };
                }
                catch
                {
                    try
                    {
                        var webProvider = new Office365WebEmailProvider();
                        await webProvider.SendAsync(sender, recipients, subject, body, attachmentPath);
                        return new EmailSendResult
                        {
                            Success = true,
                            Status = EmailSendStatus.PreparedInBrowser,
                            Message = "Outlook local indisponível. O Office 365 Web foi aberto com o e-mail preparado; revise, anexe o PDF indicado e clique em Enviar."
                        };
                    }
                    catch (Exception webEx)
                    {
                        return new EmailSendResult
                        {
                            Success = false,
                            Status = EmailSendStatus.Failed,
                            Message = "Não foi possível usar Outlook local nem Office 365 Web. " +
                                      "Verifique se o Outlook está instalado/logado ou faça login no Office 365 no navegador. " +
                                      $"Detalhe técnico: {webEx.Message}"
                        };
                    }
                }
            }

            var provider = BuildProvider(providerSettings);
            await provider.SendAsync(sender, recipients, subject, body, attachmentPath);

            return providerSettings.ProviderType == EmailProviderType.Office365Web
                ? new EmailSendResult
                {
                    Success = true,
                    Status = EmailSendStatus.PreparedInBrowser,
                    Message = "Office 365 Web aberto com e-mail preparado. Revise o conteúdo, anexe o PDF indicado e clique em Enviar."
                }
                : new EmailSendResult
                {
                    Success = true,
                    Status = EmailSendStatus.Success,
                    Message = $"E-mail enviado com sucesso para {recipients.Length} destinatário(s)."
                };
        }

        private void RegisterAttempt(EmailSendRequest request, string sender, string[] recipients, EmailSendStatus status, string message)
        {
            if (_sendHistoryRepository == null)
                return;

            try
            {
                _sendHistoryRepository.RegisterAttempt(
                    request.ReportDate,
                    request.ReportType,
                    sender,
                    recipients,
                    request.LoggedUserId,
                    request.LoggedUserName,
                    status,
                    message);
            }
            catch
            {
            }
        }

        private static string BuildDuplicateMessage(EmailSendHistoryItem lastSuccessful)
        {
            var userText = string.IsNullOrWhiteSpace(lastSuccessful.UserName)
                ? "usuário não identificado"
                : lastSuccessful.UserName;

            return
                "Envio automático bloqueado para evitar duplicidade.\n\n" +
                $"Último envio confirmado: {lastSuccessful.CreatedAt:dd/MM/yyyy HH:mm} por {userText}.\n" +
                "Se necessário, revise o histórico e só então realize novo envio manual.";
        }

        private static bool HasInternetConnection()
        {
            if (!NetworkInterface.GetIsNetworkAvailable())
                return false;

            try
            {
                _ = Dns.GetHostEntry("outlook.office.com");
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string ResolveSender(EmailProviderSettings providerSettings, string? loggedUserEmail)
        {
            if (!string.IsNullOrWhiteSpace(loggedUserEmail))
            {
                return loggedUserEmail.Trim();
            }

            throw new InvalidOperationException("Não foi possível determinar o remetente do e-mail. O usuário logado precisa ter e-mail cadastrado.");
        }

        private static bool HasMatchingUserSignature(string? loggedUserName)
        {
            if (string.IsNullOrWhiteSpace(loggedUserName))
                return false;

            var signaturesPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Microsoft",
                "Signatures");

            if (!Directory.Exists(signaturesPath))
                return false;

            var normalizedUser = NormalizeText(loggedUserName);
            if (string.IsNullOrWhiteSpace(normalizedUser))
                return false;

            var parts = normalizedUser.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var firstName = parts.Length > 0 ? parts[0] : string.Empty;
            var lastName = parts.Length > 1 ? parts[^1] : string.Empty;

            var signatureFiles = Directory
                .EnumerateFiles(signaturesPath, "*.*", SearchOption.TopDirectoryOnly)
                .Where(f =>
                {
                    var ext = Path.GetExtension(f).ToLowerInvariant();
                    return ext == ".htm" || ext == ".html" || ext == ".txt" || ext == ".rtf";
                });

            foreach (var file in signatureFiles)
            {
                var fileNameNormalized = NormalizeText(Path.GetFileNameWithoutExtension(file));
                if (IsNameMatch(normalizedUser, firstName, lastName, fileNameNormalized))
                    return true;

                try
                {
                    var content = File.ReadAllText(file);
                    var normalizedContent = NormalizeText(content);
                    if (IsNameMatch(normalizedUser, firstName, lastName, normalizedContent))
                        return true;
                }
                catch
                {
                }
            }

            return false;
        }

        private static bool IsNameMatch(string fullName, string firstName, string lastName, string source)
        {
            if (string.IsNullOrWhiteSpace(source))
                return false;

            if (source.Contains(fullName, StringComparison.OrdinalIgnoreCase))
                return true;

            if (!string.IsNullOrWhiteSpace(firstName) && !string.IsNullOrWhiteSpace(lastName))
            {
                if (source.Contains(firstName, StringComparison.OrdinalIgnoreCase) &&
                    source.Contains(lastName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private static string NormalizeText(string text)
        {
            var formD = text.Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder(formD.Length);

            foreach (var c in formD)
            {
                var category = CharUnicodeInfo.GetUnicodeCategory(c);
                if (category == UnicodeCategory.NonSpacingMark)
                    continue;

                if (char.IsLetterOrDigit(c) || char.IsWhiteSpace(c))
                    builder.Append(char.ToLowerInvariant(c));
            }

            return string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        private static string FormatSubject(string? template, DateTime reportDate, ReportType reportType)
        {
            var baseTemplate = string.IsNullOrWhiteSpace(template)
                ? "Relatório - {data}"
                : template;

            return baseTemplate
                .Replace("{data}", reportDate.ToString("dd/MM/yyyy"))
                .Replace("{tipo_relatorio}", reportType == ReportType.CorporateRDO ? "RDO Corporativo" : "RDO");
        }
    }
}