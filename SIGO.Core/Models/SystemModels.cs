using System;

namespace SIGO.Core.Models
{
    /// <summary>
    /// Modelo para auditoria de operações
    /// </summary>
    public class AuditLog
    {
        public int Id { get; set; }
        public int? UsuarioId { get; set; }
        public string Acao { get; set; } = string.Empty;
        public string Tabela { get; set; } = string.Empty;
        public int? RegistroId { get; set; }
        public string DadosAntigos { get; set; } = string.Empty;
        public string DadosNovos { get; set; } = string.Empty;
        public DateTime Timestamp { get; set; }

        public AuditLog() { }

        public AuditLog(int? usuarioId, string acao, string tabela, int? registroId, string dadosAntigos, string dadosNovos)
        {
            UsuarioId = usuarioId;
            Acao = acao;
            Tabela = tabela;
            RegistroId = registroId;
            DadosAntigos = dadosAntigos;
            DadosNovos = dadosNovos;
            Timestamp = DateTime.Now;
        }
    }

    /// <summary>
    /// Modelo de Fechamento Diário
    /// </summary>
    public class FechamentoDiario
    {
        public int Id { get; set; }
        public DateTime DataOperacional { get; set; }
        public int UsuarioId { get; set; }
        public DateTime TimestampFechamento { get; set; }
        public int VersaoRdo { get; set; }
        public string? PdfPath { get; set; }
        public bool EmailEnviado { get; set; } = false;
        public string? Observacoes { get; set; }
    }

    /// <summary>
    /// Modelo de Versão de RDO
    /// </summary>
    public class VersaoRdo
    {
        public int Id { get; set; }
        public DateTime DataOperacional { get; set; }
        public int Versao { get; set; }
        public int UsuarioId { get; set; }
        public DateTime TimestampCriacao { get; set; }
        public string DadosSnapshot { get; set; } = string.Empty; // JSON
        public string Status { get; set; } = "ativa"; // 'ativa' ou 'supersedida'
    }

    /// <summary>
    /// Modelo de Configuração Global
    /// </summary>
    public class AppSettings
    {
        public int Id { get; set; }
        public string Chave { get; set; } = string.Empty;
        public string Valor { get; set; } = string.Empty;
        public string Tipo { get; set; } = "string"; // string, int, bool, json
        public string? Descricao { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }
}
