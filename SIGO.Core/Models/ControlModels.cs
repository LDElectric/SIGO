using System;

namespace SIGO.Core.Models
{
    // ============================================
    // CONTROLE - Inputs de Consumo/Estoque
    // ============================================

    /// <summary>
    /// Reposição de LO (Óleo Lubrificante)
    /// </summary>
    public class OilReplenishment
    {
        public int Id { get; set; }
        public DateTime ReplenishmentDate { get; set; }
        public int? GeneratorId { get; set; }  // Nullable para reposições gerais
        public string GeneratorName { get; set; } = string.Empty;  // "DG 01", "DG 02", etc.
        public string OilType { get; set; } = string.Empty;  // "LO", "LUB OIL", etc.
        public decimal Quantity { get; set; }  // Litros
        public string BatchNumber { get; set; } = string.Empty;
        public string Supplier { get; set; } = string.Empty;
        public string Observations { get; set; } = string.Empty;
        
        // Auditoria
        public int UserId { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }

        // Navegação
        public virtual User User { get; set; } = null!;
    }

    /// <summary>
    /// ABASTECIMENTO DE DIESEL
    /// </summary>
    public class DieselSupply
    {
        public int Id { get; set; }
        public DateTime SupplyDate { get; set; }
        public decimal Quantity { get; set; }  // Litros
        public string Supplier { get; set; } = string.Empty;
        public string InvoiceNumber { get; set; } = string.Empty;
        public decimal? UnitPrice { get; set; }
        public decimal? TotalValue { get; set; }
        public string TankNumber { get; set; } = string.Empty;
        public decimal? InitialLevel { get; set; }
        public decimal? FinalLevel { get; set; }
        public string Observations { get; set; } = string.Empty;
        
        // Auditoria
        public int UserId { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }

        // Navegação
        public virtual User User { get; set; } = null!;
    }

    /// <summary>
    /// Controle de Borra
    /// </summary>
    public class SludgeControl
    {
        public int Id { get; set; }
        public DateTime ControlDate { get; set; }
        public string DocumentNumber { get; set; } = string.Empty;  // "BES-MA-2023-008-00"
        public decimal SludgeDensity { get; set; }  // 0.99
        public decimal Quantity { get; set; }  // m³ ou litros
        public string Unit { get; set; } = string.Empty;  // "m³", "L"
        public string DisposalMethod { get; set; } = string.Empty;
        public string ResponsiblePerson { get; set; } = string.Empty;
        public string Observations { get; set; } = string.Empty;
        
        // Auditoria
        public int UserId { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }

        // Navegação
        public virtual User User { get; set; } = null!;
    }

    /// <summary>
    /// REPOSIÇÃO DE LUB OIL QAM
    /// </summary>
    public class LubOilQAMReplenishment
    {
        public int Id { get; set; }
        public DateTime ReplenishmentDate { get; set; }
        public int GeneratorNumber { get; set; }  // 1-32 (conforme colunas do Excel)
        public decimal Quantity { get; set; }  // Litros
        public string OilGrade { get; set; } = string.Empty;  // Grau do óleo
        public string BatchNumber { get; set; } = string.Empty;
        public decimal? PreviousLevel { get; set; }
        public decimal? CurrentLevel { get; set; }
        public string Observations { get; set; } = string.Empty;
        
        // Auditoria
        public int UserId { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }

        // Navegação
        public virtual User User { get; set; } = null!;
    }
}
