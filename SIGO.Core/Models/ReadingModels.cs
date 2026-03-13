using System;
using System.Collections.Generic;

namespace SIGO.Core.Models
{
    // ============================================
    // LEITURA - Inputs de Medições
    // ============================================

    /// <summary>
    /// Sessão de leitura - agrupa todas as leituras de um dia
    /// </summary>
    public class ReadingSession
    {
        public int Id { get; set; }
        public DateTime SessionDate { get; set; }
        public int UserId { get; set; }
        public bool IsCompleted { get; set; }
        public DateTime? CompletedAt { get; set; }
        public DateTime CreatedAt { get; set; }

        // Navegação
        public virtual User? User { get; set; }
        public virtual ICollection<MidnightReading> Readings { get; set; } = new List<MidnightReading>();
    }

    /// <summary>
    /// Leitura individual de um medidor (PREENCHIMENTO DE LEITURAS → Leituras da Meia Noite)
    /// </summary>
    public class MidnightReading
    {
        public int Id { get; set; }
        public DateTime ReadingDate { get; set; }
        public int ReadingSessionId { get; set; }

        // Identificação do medidor
        public string MeterCode { get; set; } = string.Empty;  // "AEE 911", "AEE 913", "BAO 901", etc.
        public string MeterDescription { get; set; } = string.Empty;  // "active energy (04T2)", etc.
        public int? GeneratorNumber { get; set; }  // 1-5 (nullable para medidores gerais)

        // Valor lido
        public decimal ReadingValue { get; set; }
        public string Unit { get; set; } = string.Empty;  // "MWh", "kWh", etc.

        // Auditoria
        public int UserId { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }

        // Navegação
        public virtual User? User { get; set; }
        public virtual ReadingSession? Session { get; set; }
    }

    /// <summary>
    /// Template de medidor para facilitar o preenchimento
    /// </summary>
    public class MeterTemplate
    {
        public int Id { get; set; }
        public string MeterCode { get; set; } = string.Empty;
        public string MeterDescription { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;  // "Medidores de Saída", "Leituras WOIS", etc.
        public int DisplayOrder { get; set; }
        public bool RequiresGeneratorNumber { get; set; }
        public string DefaultUnit { get; set; } = string.Empty;
        public bool IsActive { get; set; }
    }
}
