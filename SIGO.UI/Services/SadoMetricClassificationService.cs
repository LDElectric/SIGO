using System;
using SIGO.UI.Models;

namespace SIGO.UI.Services
{
    public sealed class SadoMetricClassificationService
    {
        public SadoMetricClass Classify(string columnName, string caption, string normalizedUnit)
        {
            var source = $"{columnName} {caption}".ToLowerInvariant();
            var unit = (normalizedUnit ?? string.Empty).Trim().ToLowerInvariant();

            if (ContainsAny(source, "partida", "engine_starts", "start") || unit == "qtd")
            {
                return SadoMetricClass.EventoDiscreto;
            }

            if (ContainsAny(source, "tempo_op") && !ContainsAny(source, "acum", "acumul"))
            {
                return SadoMetricClass.DeltaDiario;
            }

            if (ContainsAny(source, "delta", "diario", "dia") && ContainsAny(source, "consumo", "tempo", "oper"))
            {
                return SadoMetricClass.DeltaDiario;
            }

            if (ContainsAny(source, "leitura", "acum", "totalizador", "fluxometro", "total"))
            {
                return SadoMetricClass.Totalizador;
            }

            if (ContainsAny(source, "nivel", "tank level", "storage tank") && ContainsAny(source, "tank", "tanque", "carter", "nivel"))
            {
                return SadoMetricClass.Nivel;
            }

            return SadoMetricClass.IndicadorContinuo;
        }

        private static bool ContainsAny(string source, params string[] needles)
        {
            foreach (var needle in needles)
            {
                if (source.Contains(needle, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
