using System;
using System.Collections.Generic;
using SIGO.Core.Models.Enums;

namespace SIGO.Core.Models
{
    public enum EmailSendStatus
    {
        Success = 0,
        Failed = 1,
        PreparedInBrowser = 2,
        CanceledNoInternet = 3,
        BlockedDuplicate = 4
    }

    public enum EmailProviderType
    {
        OutlookAuto = 0,
        Office365Web = 1
    }

    public class EmailSendHistoryItem
    {
        public long Id { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime ReportDate { get; set; }
        public ReportType ReportType { get; set; }
        public string? SenderEmail { get; set; }
        public string? Recipients { get; set; }
        public int? UserId { get; set; }
        public string? UserName { get; set; }
        public EmailSendStatus Status { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    public class EmailRecipientsConfiguration
    {
        public List<string> RdoRecipients { get; set; } = new();
        public List<string> CorporateRecipients { get; set; } = new();
        public string BodyTemplate { get; set; } = "Prezados,\n\nSegue relatório diário em anexo.\n\nAtenciosamente.";
        public string SubjectTemplateRdo { get; set; } = "RDO - {data}";
        public string SubjectTemplateCorporate { get; set; } = "RDO Corporativo - {data}";
    }

    public class EmailProviderSettings
    {
        public EmailProviderType ProviderType { get; set; } = EmailProviderType.OutlookAuto;
    }

    public class EmailSendRequest
    {
        public DateTime ReportDate { get; set; }
        public ReportType ReportType { get; set; }
        public int? LoggedUserId { get; set; }
        public string? LoggedUserEmail { get; set; }
        public string? LoggedUserName { get; set; }
        public string AttachmentPath { get; set; } = string.Empty;
        public bool ForceSendWithoutSignature { get; set; }
    }

    public class EmailSendResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public bool RequiresUserConfirmation { get; set; }
        public EmailSendStatus Status { get; set; } = EmailSendStatus.Failed;
        public DateTime? LastSuccessfulSendAt { get; set; }
        public string? LastSuccessfulSendBy { get; set; }
    }
}