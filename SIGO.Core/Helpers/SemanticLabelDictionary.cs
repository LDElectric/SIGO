using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SIGO.Core.Helpers
{
    public sealed class SemanticLabelEntry
    {
        public string CanonicalKey { get; init; } = string.Empty;
        public string DisplayName { get; init; } = string.Empty;
        public IReadOnlyList<string> Aliases { get; init; } = Array.Empty<string>();
    }

    public static class SemanticLabelDictionary
    {
        private static readonly Dictionary<string, SemanticLabelEntry> _entries = Build();

        private static Dictionary<string, SemanticLabelEntry> Build()
        {
            var list = new List<SemanticLabelEntry>
            {
                new()
                {
                    CanonicalKey = "BAA_901_ACTIVE_ENERGY_EXPORTED_MWH",
                    DisplayName = "BAA 901 • Energia ativa exportada (MWh)",
                    Aliases = new[] { "BAA 901 Active energy, exported MWh", "BAA901 act.energy kWh", "BAA 901" }
                },
                new()
                {
                    CanonicalKey = "BAO_904_ENERGY",
                    DisplayName = "BAO 904 • Energia",
                    Aliases = new[] { "BAO 904", "BAO904", "BAO904 act.energy MWh" }
                },
                new()
                {
                    CanonicalKey = "HFO_STORAGE_TANK_1_LEVEL_RULE_M3",
                    DisplayName = "HFO Storage Tank 1 • Nível pela régua (m³)",
                    Aliases = new[] { "HFO storage tank 1 level, (Rule) m³", "HFO_Tank1_Level_Rule", "hfo storage 1" }
                },
                new()
                {
                    CanonicalKey = "HFO_STORAGE_TANK_1_LEVEL_WOIS_M3",
                    DisplayName = "HFO Storage Tank 1 • Nível supervisório/WOIS (m³)",
                    Aliases = new[] { "hfo_tank1_level", "HFO storage tank 1 level", "wois hfo tank 1" }
                },
                new()
                {
                    CanonicalKey = "FEEDER_HFO_CUMUL_KG",
                    DisplayName = "Feeder HFO • Consumo acumulado (kg)",
                    Aliases = new[] { "feeder_hfo", "Feeder HFO cumul., kg", "feeder hfo" }
                },
                new()
                {
                    CanonicalKey = "FEEDER_LFO_CUMUL_KG",
                    DisplayName = "Feeder LFO • Consumo acumulado (kg)",
                    Aliases = new[] { "feeder_lfo", "Feeder LFO cumul., kg", "feeder lfo" }
                },
                new()
                {
                    CanonicalKey = "TSA_901_D01_COMP_START_AIR_HRM",
                    DisplayName = "TSA 901 • Horímetro Start Air D01 (h)",
                    Aliases = new[] { "TSA 901 D01 Comp. Start Air HRM, h", "tsa_901_d01_hrm", "TSA 901" }
                },
                new()
                {
                    CanonicalKey = "WATER_TREATMENT_FLOWMETER",
                    DisplayName = "ETA/Osmose • Vazão de água (fluxômetro)",
                    Aliases = new[] { "Water treatament container Flowmeter water", "water_treatment_flowmeter", "osmose", "eta" }
                },
                new()
                {
                    CanonicalKey = "UG_GENERIC",
                    DisplayName = "Unidade Geradora",
                    Aliases = new[] { "UG", "Generator", "genset" }
                },
                new()
                {
                    CanonicalKey = "SEPARADORA_LO",
                    DisplayName = "Separadora LO",
                    Aliases = new[] { "separador_lub", "separadora lo", "pbb" }
                },
                new()
                {
                    CanonicalKey = "BLACK_START",
                    DisplayName = "Sistema Black Start",
                    Aliases = new[] { "black_start_hours", "diesel_black_start", "black start" }
                }
            };

            var map = new Dictionary<string, SemanticLabelEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in list)
            {
                map[Normalize(entry.CanonicalKey)] = entry;
                map[Normalize(entry.DisplayName)] = entry;
                foreach (var alias in entry.Aliases)
                {
                    map[Normalize(alias)] = entry;
                }
            }

            return map;
        }

        public static string ToDisplayName(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            if (TryResolve(raw, out var entry))
            {
                return entry!.DisplayName;
            }

            if (Regex.IsMatch(raw, @"^UG\d{1,2}$", RegexOptions.IgnoreCase))
            {
                return raw.ToUpperInvariant().Replace("UG", "UG ");
            }

            return raw;
        }

        public static string ToCanonicalKey(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            if (TryResolve(raw, out var entry))
            {
                return entry!.CanonicalKey;
            }

            var upper = raw.Trim().ToUpperInvariant();
            upper = Regex.Replace(upper, "[^A-Z0-9]+", "_");
            upper = Regex.Replace(upper, "_+", "_").Trim('_');
            return upper;
        }

        public static bool TryResolve(string? raw, out SemanticLabelEntry? entry)
        {
            entry = null;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            var normalized = Normalize(raw);
            if (_entries.TryGetValue(normalized, out var found))
            {
                entry = found;
                return true;
            }

            return false;
        }

        public static bool Matches(string? source, string? query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return true;
            }

            var normQuery = Normalize(query);
            if (string.IsNullOrWhiteSpace(source))
            {
                return false;
            }

            var normSource = Normalize(source);
            if (normSource.Contains(normQuery, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (_entries.TryGetValue(normSource, out var sourceEntry))
            {
                if (Normalize(sourceEntry.DisplayName).Contains(normQuery, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                return sourceEntry.Aliases.Any(a => Normalize(a).Contains(normQuery, StringComparison.OrdinalIgnoreCase));
            }

            return false;
        }

        private static string Normalize(string text)
        {
            var upper = text.Trim().ToUpperInvariant();
            upper = Regex.Replace(upper, "[^A-Z0-9]+", " ");
            upper = Regex.Replace(upper, "\\s+", " ").Trim();
            return upper;
        }
    }
}
