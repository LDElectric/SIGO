using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SIGO.Core.Helpers
{
    public static class MidnightRolloverHelper
    {
        private static readonly string[] ProtectedGroupStarts =
        {
            "ENERGIA ENERGIA ATIVA",
            "ENERGIA MEDIDORES DE SAIDA",
            "ENERGIA MEDIDORES DE CONSUMO",
            "ENERGIA AEE ACTIVE ENERGY",
            "ENERGIA Alimentador Concessionaria",
            "UNIDADES GERADORAS HORIMETROS",
            "UNIDADES GERADORAS NUMERO DE PARTIDAS",
            "UNIDADES GERADORAS CONSUMO DE COMBUSTIVEL LEITURA LOCAL",
            "SERVICOS AUXILIARES BOMBA DE INCENDIO",
            "SERVICOS AUXILIARES BLACK START",
            "HORIMETROS SEPARADORAS DE OLEO LUBRIFICANTE",
            "HORIMETROS SEPARADORAS DE OLEO PESADO - HFO",
            "HORIMETROS DOS COMPRESORES COMPRESSORES DE PARTIDA",
            "HORIMETROS DOS COMPRESORES COMPRESSORES DE INSTRUMENTACAO",
            "CONSUMO DE COMBUSTIVEL GERAL"
        };

        private static readonly string[] ProtectedTagPrefixes =
        {
            "AEE_",
            "BAA_",
            "BAO_",
            "BAE_",
            "HMR_",
            "ENGINE_",
            "FLUXOMETRO_ENGINE_",
            "SEPARADOR_",
            "SEPARADOR_LUB_",
            "TSA_",
            "TCA_"
        };

        private static readonly HashSet<string> ProtectedExactTags = new(StringComparer.OrdinalIgnoreCase)
        {
            Normalize(TagHelper.GetTagName("FEEDER HFO CUMUL., KG")),
            Normalize(TagHelper.GetTagName("Feeder LFO cumul., kg")),
            Normalize(TagHelper.GetTagName("CONSUMO OLEO NOVO, M3")),
            Normalize(TagHelper.GetTagName("TRATAMENTO DE AGUA OSMOSE M3")),
            Normalize(TagHelper.GetTagName("Water treatament container Flowmeter water")),
            Normalize(TagHelper.GetTagName("Hours Bomba de Incendio, h")),
            Normalize(TagHelper.GetTagName("Hours Black Start"))
        };

        public static double? CalculateDifference(double? current, double? previous, string? group, string? tagName)
        {
            if (!current.HasValue || !previous.HasValue)
            {
                return null;
            }

            var cur = current.Value;
            var prev = previous.Value;

            if (cur >= prev)
            {
                return cur - prev;
            }

            if (!ShouldApplyRollover(group, tagName) || prev < 0 || cur < 0)
            {
                return cur - prev;
            }

            var rolloverBase = ResolveRolloverBase(prev);
            if (rolloverBase <= 0)
            {
                return 0;
            }

            // Rollover so deve ser aceito quando o contador anterior estava perto do limite.
            var nearLimitThreshold = rolloverBase * 0.8;
            if (prev < nearLimitThreshold)
            {
                return 0;
            }

            return (rolloverBase - prev) + cur;
        }

        public static bool ShouldApplyRollover(string? group, string? tagName)
        {
            var normalizedGroup = Normalize(group);
            foreach (var protectedGroup in ProtectedGroupStarts)
            {
                if (normalizedGroup.StartsWith(Normalize(protectedGroup), StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            var normalizedTag = Normalize(tagName);
            foreach (var prefix in ProtectedTagPrefixes)
            {
                if (normalizedTag.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return ProtectedExactTags.Contains(normalizedTag);
        }

        private static string Normalize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);

            foreach (var c in decomposed)
            {
                var category = CharUnicodeInfo.GetUnicodeCategory(c);
                if (category == UnicodeCategory.NonSpacingMark)
                {
                    continue;
                }

                if (char.IsLetterOrDigit(c))
                {
                    sb.Append(char.ToUpperInvariant(c));
                }
                else
                {
                    sb.Append(' ');
                }
            }

            return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        private static double ResolveRolloverBase(double previous)
        {
            var absPrev = Math.Abs(previous);
            if (absPrev < 1)
            {
                return 10;
            }

            var digits = (int)Math.Floor(Math.Log10(absPrev)) + 1;
            return Math.Pow(10, Math.Max(1, digits));
        }
    }
}