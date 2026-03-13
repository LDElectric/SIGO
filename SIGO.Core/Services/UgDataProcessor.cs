using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SIGO.Core.Models;

namespace SIGO.Core.Services
{
    public static class UgDataProcessor
    {
        private static readonly Dictionary<UgFieldType, string[]> Patterns = new Dictionary<UgFieldType, string[]>
        {
            // Partidas 1, Starts 1, Engine 1 STARTS, Engine 1 Partidas, Engine 1, Nº de partidas UG 01
            { UgFieldType.Partidas, new[] { @"PARTIDAS?\s*(?:_|\s|#|\.)*\s*(\d+)", @"STARTS?\s*(?:_|\s|#|\.)*\s*(\d+)", @"Engine\s*(\d+)\s*(?:STARTS?|PARTIDAS?)", @"^Engine\s*(\d+)\s*$", @"N[º°O]?\s*DE\s*PARTIDAS\s*(?:UG)?\s*(?:_|\s|#|\.)*(\d+)" } },
            // KWH 1, KWH_1, Geração dos Motores UG#1, Gen.1 kWh(C), Gen.1 Gen.1 kWh(C)
            { UgFieldType.Geracao, new[] { @"KWH\s*(?:_|\s|#|\.)*\s*(\d+)", @"GERA[ÇC][AÃ]O\s*(?:DOS\s*)?MOTORES?\s*(?:UG)?\s*(?:_|#|\s|\.)*(\d+)", @"GEN\.?\s*(\d+)\s*(?:GEN\.?\s*\d+\s*)?KWH\s*\(C\)" } },
            // S01 1, S01_1, Consumo Combustivel Vol 1, Gen.1 kg(C), Gen.1 Gen.1 kg(C)
            { UgFieldType.ConsumoCombustivelVol, new[] { @"S01\s*(?:_|\s|#|\.)*\s*(\d+)", @"CONSUMO\s*(?:DE\s*)?COMBUST[IÍ]VEL\s*(?:VOL|VOLUME)?\s*(?:UG)?\s*(?:_|#|\s|\.)*(\d+)", @"GEN\.?\s*(\d+)\s*(?:GEN\.?\s*\d+\s*)?KG\s*\(C\)" } },
            // Fluxômetro Engine 1, Fluxometro 1, Flux 1, Consumo Combustivel KG UG#1
            { UgFieldType.ConsumoCombustivelPeso, new[] { 
                @"Flux[oôó]metro(?:_|\s|#|\.)*(?:Engine)?(?:_|\s|#|\.)*(\d+)", 
                @"CONSUMO(?:_|\s|#|\.)*(?:DE(?:_|\s|#|\.)*)?COMBUST[IÍ]VEL(?:_|\s|#|\.)*(?:KG|PESO)(?:_|\s|#|\.)*(?:UG)?(?:_|\s|#|\.)*(\d+)",
                @"FLUX(?:_|\s|#|\.)*(\d+)" 
            } },
            // Nivel Carter DG 1, Nivel Carter 1, Carter 1, Nivel Oleo Carter UG 01
            { UgFieldType.NivelCarter, new[] { 
                @"N[IÍ]VEL(?:_|\s|#|\.)*(?:(?:DE|ÓLEO|OLEO)(?:_|\s|#|\.)*)?CARTER(?:_|\s|#|\.)*(?:DG|UG)?(?:_|\s|#|\.)*(\d+)", 
                @"CARTER(?:_|\s|#|\.)*(\d+)" 
            } },
            // Lavagem Turbina 1, Motor 1 (lavagem), Lavagem de Turbinas UG#1, Lavagem 1, horas para lavagem de TC UG01
            { UgFieldType.LavagemTurbina, new[] { 
                @"LAVAGEM(?:_|\s|#|\.)*(?:DE(?:_|\s|#|\.)*)?(?:TURBINAS?|MOTOR)?(?:_|\s|#|\.)*(?:UG)?(?:_|\s|#|\.)*(\d+)",
                @"HORAS\s*(?:PARA\s*)?LAVAGEM\s*(?:DE\s*)?TC\s*(?:UG)?(?:_|\s|#|\.)*(\d+)",
                @"LAV(?:_|\s|#|\.)*(\d+)"
            } },
            // UG 1 01, Abastecimento Lubrificante UG#1, Completado Oleo UG 01
            { UgFieldType.AbastecimentoLubrificante, new[] { 
                @"UG(?:_|\s|#|\.)*(\d+)(?:_|\s|#|\.)*01", 
                @"ABASTECIMENTO(?:_|\s|#|\.)*(?:DE(?:_|\s|#|\.)*)?[OÓ]LEO(?:_|\s|#|\.)*LUBRIFICANTE(?:_|\s|#|\.)*(?:UG)?(?:_|\s|#|\.)*(\d+)",
                @"COMPLETADO(?:_|\s|#|\.)*(?:DE(?:_|\s|#|\.)*)?[OÓ]LEO(?:_|\s|#|\.)*(?:UG)?(?:_|\s|#|\.)*(\d+)"
            } },
            // Separador 1, Separadora 1, Sep 1, Separador Lub 1
            { UgFieldType.SeparadorLub, new[] { 
                @"SEPARADOR(?:A|ES?)?\s*(?:LUB(?:RIFICANTE)?)?\s*(?:_|\s|#|\.)*\s*(\d+)",
                @"SEP\s*(?:_|\s|#|\.)*\s*(\d+)"
            } },
            // Status UG 1, Status UG#1, Status 1
            { UgFieldType.Status, new[] { @"STATUS\s*(?:UG)?\s*(?:_|#|\s|\.)*(\d+)" } },
            // Descrição da Indisponibilidade UG 1
            { UgFieldType.DescricaoIndisponibilidade, new[] { @"DESCRI[ÇC][AÃ]O\s*(?:DA\s*)?INDISPONIBILIDADE\s*(?:UG)?\s*(?:_|#|\s|\.)*(\d+)" } },
            // Previsão de Retorno UG 1
            { UgFieldType.PrevisaoRetorno, new[] { @"PREVIS[AÃ]O\s*(?:DE\s*)?RETORNO\s*(?:UG)?\s*(?:_|#|\s|\.)*(\d+)" } },
            // HMR 1, HMR_1, HMR #1, Horimetro 1, Horimetro UG 01
            { UgFieldType.Horimetro, new[] { @"HMR\s*(?:_|\s|#|\.)*\s*(\d+)", @"HOR[IÍ]METRO\s*(?:UG)?\s*(?:_|\s|#|\.)*\s*(\d+)" } }
        };


        public static UgFieldInfo IdentifyField(string itemName, string groupName = null)
        {
            if (string.IsNullOrWhiteSpace(itemName)) return null;

            // SPECIAL CASE: Lavagem Turbina often appears as "MOTOR X" under group "LAVAGEM DE TURBINAS"
            if (!string.IsNullOrEmpty(groupName) && 
                (groupName.Contains("LAVAGEM", StringComparison.OrdinalIgnoreCase) || 
                 groupName.Contains("WASH", StringComparison.OrdinalIgnoreCase)))
            {
                var match = Regex.Match(itemName, @"(?:MOTOR|ENGINE)\s*(?:_|\s|#|\.)*(\d+)", RegexOptions.IgnoreCase);
                if (match.Success && int.TryParse(match.Groups[1].Value, out int ugId))
                {
                    return new UgFieldInfo
                    {
                        UgId = ugId,
                        FieldType = UgFieldType.LavagemTurbina,
                        OriginalName = itemName
                    };
                }
            }

            foreach (var patternKV in Patterns)
            {
                foreach (var pattern in patternKV.Value)
                {
                    var match = Regex.Match(itemName, pattern, RegexOptions.IgnoreCase);
                    if (match.Success && match.Groups.Count > 1)
                    {
                        if (int.TryParse(match.Groups[1].Value, out int id))
                        {
                            return new UgFieldInfo
                            {
                                UgId = id,
                                FieldType = patternKV.Key,
                                OriginalName = itemName
                            };
                        }
                    }
                }
            }

            return null;
        }

        public static List<GeneratorReading> MapToGeneratorReadings(IEnumerable<MidnightReadingValue> values, int sessionId)
        {
            var readingsMap = new Dictionary<int, GeneratorReading>();

            foreach (var val in values)
            {
                var info = IdentifyField(val.Item, val.Group);
                if (info == null) continue;

                if (!readingsMap.ContainsKey(info.UgId))
                {
                    readingsMap[info.UgId] = new GeneratorReading
                    {
                        SessionId = sessionId,
                        GeneratorNumber = info.UgId,
                        CreatedAt = DateTime.Now
                    };
                }

                var gr = readingsMap[info.UgId];
                ApplyValue(gr, info.FieldType, val);
            }

            return readingsMap.Values.OrderBy(gr => gr.GeneratorNumber).ToList();
        }

        private static void ApplyValue(GeneratorReading gr, UgFieldType type, MidnightReadingValue val)
        {
            switch (type)
            {
                case UgFieldType.Horimetro:
                    gr.HMR_1 = (decimal?)val.CurrentDayValue;
                    break;
                case UgFieldType.Partidas:
                    gr.NumeroPartidas = (int?)val.CurrentDayValue;
                    break;
                case UgFieldType.Geracao:
                    gr.Gen_kWh = (decimal?)val.CurrentDayValue;
                    break;
                case UgFieldType.ConsumoCombustivelVol:
                    gr.ConsumoCombustivel_S01 = (decimal?)val.CurrentDayValue;
                    break;
                case UgFieldType.ConsumoCombustivelPeso:
                    gr.Fluxometro_KG = (decimal?)val.CurrentDayValue;
                    break;
                case UgFieldType.NivelCarter:
                    gr.NivelCarter_CM = (decimal?)val.CurrentDayValue;
                    break;
                case UgFieldType.LavagemTurbina:
                    gr.LavagemTurbina = (decimal?)val.CurrentDayValue;
                    break;
                case UgFieldType.Status:
                    gr.Status = val.CurrentDayText ?? (val.CurrentDayValue?.ToString());
                    break;
                case UgFieldType.DescricaoIndisponibilidade:
                    gr.DescricaoIndisponibilidade = val.CurrentDayText ?? (val.CurrentDayValue?.ToString());
                    break;
                case UgFieldType.PrevisaoRetorno:
                    gr.PrevisaoRetorno = val.CurrentDayText ?? (val.CurrentDayValue?.ToString());
                    break;
                case UgFieldType.AbastecimentoLubrificante:
                    gr.AbastecimentoLubOil_Litros = (decimal?)val.CurrentDayValue;
                    break;
                case UgFieldType.SeparadorLub:
                    gr.SeparadorLub = (decimal?)val.CurrentDayValue;
                    break;
            }
        }
    }
}
