using System;

namespace SIGO.Core.Models
{
    /// <summary>
    /// Registro operacional de perturbacao por UG.
    /// </summary>
    public class PerturbationEvent
    {
        public int Id { get; set; }
        public DateTime DataOperacional { get; set; }
        public DateTime TimestampSistema { get; set; } = DateTime.Now;
        public int? UsuarioId { get; set; }
        public string SupervisorNome { get; set; } = string.Empty;

        public int UgNumero { get; set; }
        public string Grupo { get; set; } = string.Empty;
        public string BaoCodigo { get; set; } = string.Empty;

        public DateTime DataHoraInicio { get; set; }
        public DateTime? DataHoraFim { get; set; }

        public string DescricaoPerturbacao { get; set; } = string.Empty;
        public string CausaProvavel { get; set; } = string.Empty;
        public string AcoesTomadas { get; set; } = string.Empty;
        public string Observacoes { get; set; } = string.Empty;

        public double DuracaoHoras
        {
            get
            {
                if (!DataHoraFim.HasValue || DataHoraFim.Value <= DataHoraInicio)
                {
                    return 0;
                }

                return (DataHoraFim.Value - DataHoraInicio).TotalHours;
            }
        }
    }
}
