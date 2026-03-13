using System;
using System.Collections.Generic;

namespace SIGO.Core.Models
{
    public static class LogbookEventTypes
    {
        public const string Manutencao = "Manutenção";
        public const string Rotina = "Rotina";
        public const string ContatoOns = "Contato com o ONS";
        public const string Acidente = "Acidente";
        public const string SinistroLegacy = "Sinistro";

        public static readonly IReadOnlyList<string> All = new[]
        {
            Manutencao,
            Rotina,
            ContatoOns,
            Acidente
        };
    }

    public class LogbookEvent
    {
        public int Id { get; set; }
        public DateTime DataOperacional { get; set; }
        public string TurnoCodigo { get; set; } = string.Empty;
        public string TurmaCodigo { get; set; } = string.Empty;
        public string TipoEvento { get; set; } = LogbookEventTypes.Rotina;
        public string HoraEvento { get; set; } = "00:00";
        public string NumeroOrdemServico { get; set; } = string.Empty;
        public string Supervisor { get; set; } = string.Empty;
        public string Executantes { get; set; } = string.Empty;
        public string Descricao { get; set; } = string.Empty;
        public int? CreatedByUserId { get; set; }
        public string CreatedByUsername { get; set; } = string.Empty;
        public int? UpdatedByUserId { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }
}
