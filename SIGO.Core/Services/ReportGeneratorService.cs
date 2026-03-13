using System;
using System.Collections.Generic;
using System.Linq;
using SIGO.Core.Models;
using SIGO.Core.Interfaces;

namespace SIGO.Core.Services
{
    public class ReportGeneratorService
    {
        private readonly IMidnightReadingRepository _readingRepository;

        public ReportGeneratorService(IMidnightReadingRepository readingRepository)
        {
            _readingRepository = readingRepository;
        }

        private double CalculateDelta(double today, double yesterday, double rollover = 99999999)
        {
            // Se hoje é zero e ontem não, provavelmente é dado faltante ou reset, não rollover (a menos que ontem esteja muito perto do topo)
            if (today == 0 && yesterday > 0 && yesterday < (rollover * 0.9)) return 0;
            
            if (today >= yesterday) return today - yesterday;
            
            // Só considera rollover se estivermos perto do limite do medidor
            if (yesterday > (rollover * 0.5)) 
                return (rollover - yesterday) + today;
                
            return 0; // Se não for rollover provável, assume 0 para evitar números gigantes
        }

        public UgReportData GetUgSectionData(DateTime selectedDate)
        {
            var data = new UgReportData { ReportDate = selectedDate };

            // 1. Buscar as 3 fotos no tempo
            var todayReadings = _readingRepository.GetReadingsByExactDate(selectedDate);
            var yesterdayReadings = _readingRepository.GetReadingsByExactDate(selectedDate.AddDays(-1));

            var monthStartReadings = _readingRepository.GetReadingsAtEndOfMonth(selectedDate);

            // 2. Processar cada uma das 20 UGs
            for (int i = 1; i <= 20; i++)
            {
                var row = new UgReportRow { UgNumber = i };
                string kwhTag = $"KWH_{i}";
                string hmrTag = $"HMR_{i}";
                string engineTag = $"ENGINE_{i}";
                string motorTag = $"MOTOR_{i}"; // Lavagem TC
                
                // Tags de Status e Indisponibilidade
                string statusTag = $"STATUS_UG_#_{i:D2}";
                string descTag = $"DESCRIÇÃO_DA_INDISPONIBILIDADE_UG_#_{i:D2}";
                string prevTag = $"PREVISÃO_DE_RETORNO_UG_#_{i:D2}";

                // --- GERAÇÃO (KWH) ---
                double todayKwh = todayReadings.ContainsKey(kwhTag) ? (todayReadings[kwhTag].num ?? 0) : 0;
                double yesterdayKwh = yesterdayReadings.ContainsKey(kwhTag) ? (yesterdayReadings[kwhTag].num ?? 0) : 0;
                double monthStartKwh = monthStartReadings.ContainsKey(kwhTag) ? (monthStartReadings[kwhTag] ?? todayKwh) : todayKwh;

                row.GeracaoDia = CalculateDelta(todayKwh, yesterdayKwh, 99999999);
                row.PotenciaMedia = row.GeracaoDia / 24.0;
                row.AcumuladoMesKwh = CalculateDelta(todayKwh, monthStartKwh, 99999999);

                // --- PARTIDAS ---
                double todayPart = todayReadings.ContainsKey(engineTag) ? (todayReadings[engineTag].num ?? 0) : 0;
                double yesterdayPart = yesterdayReadings.ContainsKey(engineTag) ? (yesterdayReadings[engineTag].num ?? 0) : 0;
                row.PartidasDia = (int)CalculateDelta(todayPart, yesterdayPart, 99999999);

                // --- HORAS DE OPERAÇÃO (HMR) ---
                double todayHmr = todayReadings.ContainsKey(hmrTag) ? (todayReadings[hmrTag].num ?? 0) : 0;
                double yesterdayHmr = yesterdayReadings.ContainsKey(hmrTag) ? (yesterdayReadings[hmrTag].num ?? 0) : 0;
                double monthStartHmr = monthStartReadings.ContainsKey(hmrTag) ? (monthStartReadings[hmrTag] ?? todayHmr) : todayHmr;

                row.TempOpDia = CalculateDelta(todayHmr, yesterdayHmr, 99999999);
                row.AcumuladoMesHoras = CalculateDelta(todayHmr, monthStartHmr, 99999999);
                row.HorimetroTotal = todayHmr;

                // --- LAVAGEM TC ---
                row.LavagemTC = todayReadings.ContainsKey(motorTag) ? (todayReadings[motorTag].num ?? 0) : 0;

                // --- STATUS E INDISPONIBILIDADE ---
                row.Status = todayReadings.ContainsKey(statusTag) ? todayReadings[statusTag].txt : "";
                row.MotivoIndisponibilidade = todayReadings.ContainsKey(descTag) ? todayReadings[descTag].txt : "";
                row.PrevisaoRetorno = todayReadings.ContainsKey(prevTag) ? todayReadings[prevTag].txt : "";

                data.Rows.Add(row);
            }

            // Totais e Médias (Energia Bruta)
            data.TotalGeracaoDia = data.Rows.Sum(r => r.GeracaoDia);
            data.TotalAcumuladoMes = data.Rows.Sum(r => r.AcumuladoMesKwh);
            data.MediaTempOp = data.Rows.Any(r => r.TempOpDia > 0) ? data.Rows.Where(r => r.TempOpDia > 0).Average(r => r.TempOpDia) : 0;
            data.MediaPartidas = data.Rows.Average(r => r.PartidasDia);

            // 3. Processar ENERGIA CONSUMIDA (BAA 901 a 904)
            data.ConsumptionRows.Clear();
            string[] baaTags = { 
                "BAA_901_ACTIVE_ENERGY,_EXPORTED_MWH", 
                "BAA_902_ACTIVE_ENERGY,_EXPORTED_MWH", 
                "BAA_903_ACTIVE_ENERGY,_EXPORTED_MWH", 
                "BAA_904_ACTIVE_ENERGY,_EXPORTED_MWH" 
            };
            string[] baaLabels = { 
                "BAA 901 Energia Ativa - Consumida", 
                "BAA 902 Energia Ativa - Consumida", 
                "BAA 903 Energia Ativa - Consumida", 
                "BAA 904 Energia Ativa - Consumida" 
            };

            for (int i = 0; i < baaTags.Length; i++)
            {
                var tag = baaTags[i];
                double todayVal = todayReadings.ContainsKey(tag) ? (todayReadings[tag].num ?? 0) : 0;
                double yesterdayVal = yesterdayReadings.ContainsKey(tag) ? (yesterdayReadings[tag].num ?? 0) : 0;
                
                // Se não houver leitura do início do mês, usamos a de ontem como fallback para não dar um valor gigante (total do medidor)
                // Ou melhor, se for 0, o delta será 0.
                double monthStartVal = monthStartReadings.ContainsKey(tag) ? (monthStartReadings[tag] ?? todayVal) : todayVal;

                var cRow = new ConsumptionReportRow
                {
                    TagName = tag.Substring(0, 7).Replace("_", " "),
                    Description = baaLabels[i],
                    ConsumoDiaMwh = CalculateDelta(todayVal, yesterdayVal, 99999999), 
                    PotenciaMediaMw = CalculateDelta(todayVal, yesterdayVal, 99999999) / 24.0,
                    AcumuladoMesKwh = CalculateDelta(todayVal, monthStartVal, 99999999) * 1000.0, // MWh -> kWh
                    AcumuladoMedidor = todayVal
                };
                data.ConsumptionRows.Add(cRow);
            }

            data.TotalConsumoMwh = data.ConsumptionRows.Sum(r => r.ConsumoDiaMwh);
            data.TotalPotenciaConsumoMw = data.ConsumptionRows.Sum(r => r.PotenciaMediaMw);
            data.TotalAcumuladoConsumoKwh = data.ConsumptionRows.Sum(r => r.AcumuladoMesKwh);

            // 3.5 Medidores de Saída (BAO 901 a 904)
            data.BaoRows.Clear();
            string[] baoTags = { 
                "BAO_901_ACTIVE_ENERGY,_01G1-A_EXPORTED_MWH", 
                "BAO_902_ACTIVE_ENERGY,_01G1-B_EXPORTED_MWH", 
                "BAO_903_ACTIVE_ENERGY,_01G2-A_EXPORTED_MWH", 
                "BAO_904_ACTIVE_ENERGY,_01G2-B_EXPORTED_MWH" 
            };
            string[] baoLabels = { 
                "BAO 901 Energia Ativa - Saída", 
                "BAO 902 Energia Ativa - Saída", 
                "BAO 903 Energia Ativa - Saída", 
                "BAO 904 Energia Ativa - Saída" 
            };

            for (int i = 0; i < baoTags.Length; i++)
            {
                var tag = baoTags[i];
                double todayVal = todayReadings.ContainsKey(tag) ? (todayReadings[tag].num ?? 0) : 0;
                double yesterdayVal = yesterdayReadings.ContainsKey(tag) ? (yesterdayReadings[tag].num ?? 0) : 0;
                double monthStartVal = monthStartReadings.ContainsKey(tag) ? (monthStartReadings[tag] ?? todayVal) : todayVal;

                data.BaoRows.Add(new ConsumptionReportRow
                {
                    TagName = tag.Substring(0, 7).Replace("_", " "),
                    Description = baoLabels[i],
                    ConsumoDiaMwh = CalculateDelta(todayVal, yesterdayVal, 99999999),
                    PotenciaMediaMw = CalculateDelta(todayVal, yesterdayVal, 99999999) / 24.0,
                    AcumuladoMesKwh = CalculateDelta(todayVal, monthStartVal, 99999999) * 1000.0,
                    AcumuladoMedidor = todayVal
                });
            }

            // 4. Calcular ENERGIA LÍQUIDA
            // Geração Bruta (kWh) - Consumo (kWh)
            double totalBrutaKwh = data.TotalGeracaoDia; // Já está em kWh
            double totalConsumoKwh = data.TotalConsumoMwh * 1000.0;
            
            data.GeracaoLiquidaDia = totalBrutaKwh - totalConsumoKwh;
            data.PotenciaLiquidaMedia = data.GeracaoLiquidaDia / 24.0;
            
            // Total Acumulado Mês (E. Líquida) = Total Bruta Acumulada - Total Consumo Acumulado
            data.AcumuladoMesLiquida = data.TotalAcumuladoMes - data.TotalAcumuladoConsumoKwh;

            // 5. Em Standby (Alimentador Concessionaria) - BAE 901
            string baeTag = "BAE_901_ACTIVE_ENERGY_(Alimentador Concessionaria),_MWH";
            double baeToday = todayReadings.ContainsKey(baeTag) ? (todayReadings[baeTag].num ?? 0) : 0;
            double baeYesterday = yesterdayReadings.ContainsKey(baeTag) ? (yesterdayReadings[baeTag].num ?? 0) : 0;
            double baeMonthStart = monthStartReadings.ContainsKey(baeTag) ? (monthStartReadings[baeTag] ?? baeToday) : baeToday;

            data.AlimentadorConcessionariaStandby = new StandbyData
            {
                LeituraFinal = baeToday,
                LeituraInicial = baeYesterday,
                ConsumoMwh = CalculateDelta(baeToday, baeYesterday, 99999999),
                PotenciaMediaMw = CalculateDelta(baeToday, baeYesterday, 99999999) / 24.0,
                AcumuladoMwhMes = CalculateDelta(baeToday, baeMonthStart, 99999999)
            };

            // 6. Seção 2.1: FLUXÔMETRO DOS MOTORES
            data.FuelRows.Clear();
            for (int i = 1; i <= 20; i++)
            {
                string fluxTag = $"FLUXÔMETRO_ENGINE_{i}";
                double todayFlux = todayReadings.ContainsKey(fluxTag) ? (todayReadings[fluxTag].num ?? 0) : 0;
                double yesterdayFlux = yesterdayReadings.ContainsKey(fluxTag) ? (yesterdayReadings[fluxTag].num ?? 0) : 0;
                double monthStartFlux = monthStartReadings.ContainsKey(fluxTag) ? (monthStartReadings[fluxTag] ?? 0) : 0;
                
                var ugRow = data.Rows.FirstOrDefault(r => r.UgNumber == i);
                double geracaoKwh = ugRow?.GeracaoDia ?? 0;
                double geracaoAcumMesKwh = ugRow?.AcumuladoMesKwh ?? 0;

                double consumoDia = CalculateDelta(todayFlux, yesterdayFlux, 99999999);
                double consumoAcumMes = CalculateDelta(todayFlux, monthStartFlux, 99999999);

                // SFOC Logic from Excel: if > 300 then "n/a" (handled here as 0 or handled in UI)
                double sfoc = (geracaoKwh > 0) ? (consumoDia / (geracaoKwh / 1000.0)) : 0;
                if (sfoc > 300) sfoc = 0;

                double sfocAcum = (geracaoAcumMesKwh > 0) ? (consumoAcumMes / (geracaoAcumMesKwh / 1000.0)) : 0;
                if (sfocAcum > 300) sfocAcum = 0;

                var fRow = new FuelReportRow
                {
                    UgNumber = i,
                    ConsumoDia = consumoDia,
                    AcumuladoFluxometro = todayFlux,
                    GeracaoAcumulada = geracaoAcumMesKwh,
                    Sfoc = sfoc,
                    SfocAcumulado = sfocAcum
                };
                data.FuelRows.Add(fRow);
            }
            data.TotalCombustivelMotores = data.FuelRows.Sum(r => r.ConsumoDia);

            // 7. Seção 2.2: FLUXÔMETRO GERAL
            string feederTag = "FEEDER_HFO_CUMUL.,_KG";
            double feederToday = todayReadings.ContainsKey(feederTag) ? (todayReadings[feederTag].num ?? 0) : 0;
            double feederYesterday = yesterdayReadings.ContainsKey(feederTag) ? (yesterdayReadings[feederTag].num ?? 0) : 0;
            double feederMonthStart = monthStartReadings.ContainsKey(feederTag) ? (monthStartReadings[feederTag] ?? 0) : 0;

            string fluxLfoTag = "TOTAL_COMB._LFO_(PELO_FLUXÔMETRO),_KG"; 
            double lfoFluxToday = todayReadings.ContainsKey(fluxLfoTag) ? (todayReadings[fluxLfoTag].num ?? 0) : 0;
            double lfoFluxYesterday = yesterdayReadings.ContainsKey(fluxLfoTag) ? (yesterdayReadings[fluxLfoTag].num ?? 0) : 0;

            // Boiler / Caldeira Tags
            string lfoTransfCaldeiraTag = "LFO_TRANSFERIDO_PARA_CALDEIRA,_KG*";
            string lfoTransfIncendioTag = "LFO_TRANSFERIDO_PARA_COMBATE_A_INCÊNDIO,_KG*";
            string lfoConsumidoCaldeiraTag = "LFO_CONSUMIDO_PELA_CALDEIRA,_KG*";

            double consumoHfo = CalculateDelta(feederToday, feederYesterday, 99999999);
            double acumuladoHfoMes = CalculateDelta(feederToday, feederMonthStart, 99999999);

            data.GeneralFuel = new GeneralFuelData
            {
                FeederHfoFinal = feederToday,
                FeederHfoInicial = feederYesterday,
                ConsumoHfo = consumoHfo,
                AcumuladoHfoMes = acumuladoHfoMes,
                SfocHfo = data.GeracaoLiquidaDia > 0 ? (consumoHfo / (data.GeracaoLiquidaDia / 1000.0)) : 0,
                
                LfoDiferencaFinal = todayReadings.ContainsKey("LFO_STORANGE_TANK_LEVEL,_M³") ? (todayReadings["LFO_STORANGE_TANK_LEVEL,_M³"].num ?? 0) : 0,
                LfoDiferencaInicial = yesterdayReadings.ContainsKey("LFO_STORANGE_TANK_LEVEL,_M³") ? (yesterdayReadings["LFO_STORANGE_TANK_LEVEL,_M³"].num ?? 0) : 0,
                
                LfoFluxometroFinal = lfoFluxToday,
                LfoFluxometroInicial = lfoFluxYesterday,
                ConsumoLfoFluxometro = CalculateDelta(lfoFluxToday, lfoFluxYesterday, 99999999),

                LfoTransferidoCaldeira = todayReadings.ContainsKey(lfoTransfCaldeiraTag) ? (todayReadings[lfoTransfCaldeiraTag].num ?? 0) : 0,
                LfoTransferidoCaldeiraAcumulado = todayReadings.ContainsKey(lfoTransfCaldeiraTag + "_ACUMULADO") ? (todayReadings[lfoTransfCaldeiraTag + "_ACUMULADO"].num ?? 0) : 0,
                LfoTransferidoIncendio = todayReadings.ContainsKey(lfoTransfIncendioTag) ? (todayReadings[lfoTransfIncendioTag].num ?? 0) : 0,
                LfoConsumidoCaldeira = todayReadings.ContainsKey(lfoConsumidoCaldeiraTag) ? (todayReadings[lfoConsumidoCaldeiraTag].num ?? 0) : 0,

                // SFOC Max/Min
                MaxSfoc = data.FuelRows.Where(r => r.Sfoc > 0).DefaultIfEmpty().Max(r => r?.Sfoc ?? 0),
                MinSfoc = data.FuelRows.Where(r => r.Sfoc > 0).DefaultIfEmpty().Min(r => r?.Sfoc ?? 0),
                MaxSfocAcumulado = data.FuelRows.Where(r => r.SfocAcumulado > 0).DefaultIfEmpty().Max(r => r?.SfocAcumulado ?? 0),
                MinSfocAcumulado = data.FuelRows.Where(r => r.SfocAcumulado > 0).DefaultIfEmpty().Min(r => r?.SfocAcumulado ?? 0)
            };
            
            // Consumo LFO por diferença (Regra do Excel: se D71=0 (estoque), 0, senão Diff)
            data.GeneralFuel.ConsumoLfoDiferenca = Math.Max(0, data.GeneralFuel.LfoDiferencaInicial - data.GeneralFuel.LfoDiferencaFinal) * 850.0; // m3 -> kg (0.85)

            // 8. Seção 2.3: ESTOQUE DE COMBUSTÍVEL
            string[] stockTags = { 
                "HFO_STORAGE_TANK_1_LEVEL,_M³", 
                "HFO_STORAGE_TANK_2_LEVEL,_M³", 
                "HFO_BUFFER__TANK_LEVEL,_M³", 
                "HFO_DAY__TANK_LEVEL,_M³",
                "LFO_STORANGE_TANK_LEVEL,_M³" // Adicionado LFO
            };
            string[] stockLabels = { 
                "HFO Tanque 1", 
                "HFO Tanque 2", 
                "HFO Tanque inter.", 
                "HFO Tanque diario.",
                "LFO Tanque de armazenamento M³" 
            };
            double[] lastros = { 250.0, 250.0, 40.0, 60.0, 0.0 };

            data.StockRows.Clear();
            for (int i = 0; i < stockTags.Length; i++)
            {
                var tag = stockTags[i];
                double finalVol = todayReadings.ContainsKey(tag) ? (todayReadings[tag].num ?? 0) : 0;
                double inicialVol = yesterdayReadings.ContainsKey(tag) ? (yesterdayReadings[tag].num ?? 0) : 0;

                data.StockRows.Add(new StockReportRow
                {
                    Description = stockLabels[i],
                    Lastro = lastros[i],
                    Final = finalVol,
                    Inicial = inicialVol,
                    VolumeSemLastro = Math.Max(0, finalVol - lastros[i]),
                    ReguaFinal = finalVol,
                    ReguaInicial = inicialVol,
                    Wois = 0
                });
            }

            // Cálculo de Autonomia Total HFO (Horas)
            // Lógica Excel: =(E99 / H81) / 42  (onde E99 é Vol m³ sem lastro, H81 é qtd motores=20, 42 é constante de consumo m³/dia por UG)
            // Resultado em dias. Para o RDO (h), multiplicamos por 24.
            double totalHfoM3SemLastro = data.StockRows.Where(r => r.Description.Contains("HFO")).Sum(r => r.VolumeSemLastro);
            
            if (totalHfoM3SemLastro > 0)
            {
                // (Vol / 20 motores) / 42 m3-dia-motor = dias de autonomia
                data.AutonomiaTotalHfo = ((totalHfoM3SemLastro / 20.0) / 42.0) * 24.0;
            }
            else
            {
                data.AutonomiaTotalHfo = 0;
            }

            // 9. Seção 2.4: RECEBIMENTO DE COMBUSTÍVEL
            string[] paaHfoTags = {
                "PAA_901_HFO_RECEBIMENTO,_KG",
                "PAA_902_HFO_RECEBIMENTO,_KG",
                "PAA_903_HFO_RECEBIMENTO,_KG",
                "PAA_904_HFO_RECEBIMENTO,_KG"
            };
            string[] paaLabels = {
                "PAA 901 HFO Recebimento, kg",
                "PAA 902 HFO Recebimento, kg",
                "PAA 903 HFO Recebimento, kg",
                "PAA 904 HFO Recebimento, kg"
            };

            data.FuelReceivingRows.Clear();
            for (int i = 0; i < paaHfoTags.Length; i++)
            {
                string tag = paaHfoTags[i];
                double todayVal = todayReadings.ContainsKey(tag) ? (todayReadings[tag].num ?? 0) : 0;
                double yesterdayVal = yesterdayReadings.ContainsKey(tag) ? (yesterdayReadings[tag].num ?? 0) : 0;
                double monthStartVal = monthStartReadings.ContainsKey(tag) ? (monthStartReadings[tag] ?? 0) : 0;

                data.FuelReceivingRows.Add(new FuelReceivingRow
                {
                    TagName = tag.Substring(0, 7).Replace("_", " "),
                    Description = paaLabels[i],
                    LeituraFinal = todayVal,
                    LeituraInicial = yesterdayVal,
                    Recebido = CalculateDelta(todayVal, yesterdayVal, 99999999),
                    AcumuladoMes = CalculateDelta(todayVal, monthStartVal, 99999999)
                });
            }

            // LFO Recebimento
            string paaLfoTag = "PAA_904_LFO_RECEBIMENTO,_M3";
            double lfoToday = todayReadings.ContainsKey(paaLfoTag) ? (todayReadings[paaLfoTag].num ?? 0) : 0;
            double lfoYesterday = yesterdayReadings.ContainsKey(paaLfoTag) ? (yesterdayReadings[paaLfoTag].num ?? 0) : 0;
            double lfoMonthStart = monthStartReadings.ContainsKey(paaLfoTag) ? (monthStartReadings[paaLfoTag] ?? 0) : 0;

            data.FuelReceivingRows.Add(new FuelReceivingRow
            {
                TagName = "PAA 904",
                Description = "PAA 904 LFO Recebimento, M3",
                LeituraFinal = lfoToday,
                LeituraInicial = lfoYesterday,
                Recebido = CalculateDelta(lfoToday, lfoYesterday, 99999999),
                AcumuladoMes = CalculateDelta(lfoToday, lfoMonthStart, 99999999)
            });

            data.TotalRecebidoHfo = data.FuelReceivingRows.Where(r => r.Description.Contains("HFO")).Sum(r => r.Recebido);
            data.TotalRecebidoLfo = data.FuelReceivingRows.Where(r => r.Description.Contains("LFO")).Sum(r => r.Recebido);

            // 10. Seção 3.1: ESTOQUE DE ÓLEO LUBRIFICANTE
            string[] oilStockTags = {
                "NIVEL_TANQUE_OLEO_NOVO,_M3",
                "TANQUE_MANUTENCAO_OLEO_1,_M3",
                "TANQUE_MANUTENCAO_OLEO_2,_M3"
            };
            string[] oilStockLabels = {
                "Nível do tanque de óleo lubrificante novo, m³",
                "Tanque de manutenção oleo Lub. 1 m³",
                "Tanque de manutenção oleo Lub. 2 m³"
            };

            data.LubOilStockRows.Clear();
            for (int i = 0; i < oilStockTags.Length; i++)
            {
                string tag = oilStockTags[i];
                double finalVal = todayReadings.ContainsKey(tag) ? (todayReadings[tag].num ?? 0) : 0;
                double inicialVal = yesterdayReadings.ContainsKey(tag) ? (yesterdayReadings[tag].num ?? 0) : 0;

                data.LubOilStockRows.Add(new LubricatingOilStockRow
                {
                    Description = oilStockLabels[i],
                    EstoqueFinalM3 = finalVal,
                    EstoqueInicialM3 = inicialVal
                });
            }

            // 11. Seção 3.2: CONSUMO DE ÓLEO LUBRIFICANTE
            string consumoOleoTag = "CONSUMO_OLEO_NOVO,_M3";
            double consumoOleoToday = todayReadings.ContainsKey(consumoOleoTag) ? (todayReadings[consumoOleoTag].num ?? 0) : 0;
            double consumoOleoYesterday = yesterdayReadings.ContainsKey(consumoOleoTag) ? (yesterdayReadings[consumoOleoTag].num ?? 0) : 0;

            data.ConsumoOleoNovoM3 = Math.Max(0, consumoOleoToday - consumoOleoYesterday);
            data.ConsumoTotalOleoLt = data.ConsumoOleoNovoM3 * 1000.0; // m³ para litros
            
            data.LubOilConsumption = new LubOilConsumptionData
            {
                ConsumoTotalM3 = data.ConsumoOleoNovoM3,
                LeituraFinal = consumoOleoToday,
                LeituraInicial = consumoOleoYesterday
            };

            // 12. Seção 3.3: CONSUMO DE ÓLEO PELAS RÉGUAS DOS CÁRTERS
            data.LubOilCarterRows.Clear();
            double totalLoConsumo = 0;
            double totalSlocWeighted = 0;
            int countWithGeneration = 0;

            for (int i = 1; i <= 20; i++)
            {
                string nivelTag = $"NIVEL_OLEO_CARTER_UG_{i:D2},_CM";
                string completadoTag = $"COMPLETADO_OLEO_UG_{i:D2},_LITROS";

                double nivelToday = todayReadings.ContainsKey(nivelTag) ? (todayReadings[nivelTag].num ?? 0) : 0;
                double nivelYesterday = yesterdayReadings.ContainsKey(nivelTag) ? (yesterdayReadings[nivelTag].num ?? 0) : 0;
                double completadoMes = todayReadings.ContainsKey(completadoTag) ? (todayReadings[completadoTag].num ?? 0) : 0;

                double variacaoCm = nivelYesterday - nivelToday; // Variação = inicial - final
                
                // Excel Logic: Row 177 formula: IF(Var>0, 0, Var*66) 
                // This seems to track additions (negative variation). 
                // However, the user labeled it "Consumo (L)". 
                // Let's implement standard "Consumo = (Initial - Final) * 66" but if Final > Initial, mark as 0 (addition handled elsewhere)
                double consumoLitros = Math.Max(0, variacaoCm) * 66.0; 
                double consumoKg = consumoLitros * 0.9; // Densidade aproximada 0.9 kg/L

                var ugRow = data.Rows.FirstOrDefault(r => r.UgNumber == i);
                double geracaoKwh = ugRow?.GeracaoDia ?? 0;
                double relacaoLitrosKw = geracaoKwh > 0 ? consumoLitros / geracaoKwh : 0;

                // SLOC Acumulado = (Consumo Acumulado kg) / (Geração Acumulada MWh)
                double geracaoAcumuladaMwh = (ugRow?.AcumuladoMesKwh ?? 0) / 1000.0;
                double slocAcumulado = geracaoAcumuladaMwh > 0 ? (completadoMes * 0.9) / geracaoAcumuladaMwh : 0;
                if (slocAcumulado > 30) slocAcumulado = 0; // Filter absurd values

                data.LubOilCarterRows.Add(new LubricatingOilCarterRow
                {
                    UgNumber = i,
                    VariacaoCarterCm = variacaoCm,
                    ConsumoLitros = consumoLitros,
                    RelacaoLitrosKw = relacaoLitrosKw,
                    NivelReguaCm = nivelToday,
                    CompletadoLitrosMes = completadoMes,
                    SlocAcumulado = slocAcumulado
                });

                totalLoConsumo += consumoKg;
                if (geracaoAcumuladaMwh > 0)
                {
                    totalSlocWeighted += slocAcumulado * geracaoAcumuladaMwh;
                    countWithGeneration++;
                }
            }

            data.TotalLoConsumidoKg = totalLoConsumo;
            double totalGeracaoAcumuladaMwh = data.Rows.Sum(r => r.AcumuladoMesKwh) / 1000.0;
            data.MediaSloc = totalGeracaoAcumuladaMwh > 0 ? totalSlocWeighted / totalGeracaoAcumuladaMwh : 0;

            // 13. Seção 3.4: HORÍMETROS DAS SEPARADORAS DE LO
            data.LubSeparatorRows.Clear();
            
            // Separadoras de Óleo Lubrificante (1 a 20)
            for (int i = 1; i <= 20; i++)
            {
                string tag = $"SEPARADOR_LUB_{i}";
                double todayHmr = todayReadings.ContainsKey(tag) ? (todayReadings[tag].num ?? 0) : 0;
                double yesterdayHmr = yesterdayReadings.ContainsKey(tag) ? (yesterdayReadings[tag].num ?? 0) : 0;
                double monthStartHmr = monthStartReadings.ContainsKey(tag) ? (monthStartReadings[tag] ?? 0) : 0;

                // User requested to display the precise tag directly on RDO for LUB: BJN011, BJN021...
                string tagBjn = $"BJN{i:D2}1";

                data.LubSeparatorRows.Add(new SeparatorRow
                {
                    Name = tagBjn,
                    HorasDia = CalculateDelta(todayHmr, yesterdayHmr, 99999999),
                    HorasMes = CalculateDelta(todayHmr, monthStartHmr, 99999999),
                    HorimetroTotal = todayHmr
                });
            }

            // Separadoras de HFO (1 a 6)
            var hfoSeparatorNames = new Dictionary<int, string>
            {
                {1, "Separador PBB901/1 (BJJ901)"},
                {2, "Separador PBB901/2 (BJJ902)"},
                {3, "Separador PBB901/3 (BJJ903)"},
                {4, "Separador PBB902/1 (BJJ904)"},
                {5, "Separador PBB902/2 (BJJ905)"},
                {6, "Separador PBB902/3 (BJJ906)"}
            };

            for (int i = 1; i <= 6; i++)
            {
                string tag = $"SEPARADOR_{i}"; // Tag: SEPARADOR 1, SEPARADOR 2...
                double todayHmr = todayReadings.ContainsKey(tag) ? (todayReadings[tag].num ?? 0) : 0;
                double yesterdayHmr = yesterdayReadings.ContainsKey(tag) ? (yesterdayReadings[tag].num ?? 0) : 0;
                double monthStartHmr = monthStartReadings.ContainsKey(tag) ? (monthStartReadings[tag] ?? 0) : 0;

                string hfoName = hfoSeparatorNames.ContainsKey(i) ? hfoSeparatorNames[i] : $"Separador HFO {i}";

                data.LubSeparatorRows.Add(new SeparatorRow
                {
                    Name = hfoName,
                    HorasDia = Math.Max(0, todayHmr - yesterdayHmr),
                    HorasMes = Math.Max(0, todayHmr - monthStartHmr),
                    HorimetroTotal = todayHmr
                });
            }

            // 14. Dados Manuais (Excel)
            // Seção 2.4 - Recebimento
            data.ManualReceipt = new ManualReceiptData
            {
                CaminhoesHfo = (int)(todayReadings.ContainsKey("HFO,_QUANTIDADE_DE_CAMINHÕES_RECEBIDOS") ? (todayReadings["HFO,_QUANTIDADE_DE_CAMINHÕES_RECEBIDOS"].num ?? 0) : 0),
                KgMassaHfo = todayReadings.ContainsKey("HFO,_VOLUME_MÁSSICO_RECEBIDO_(KG)") ? (todayReadings["HFO,_VOLUME_MÁSSICO_RECEBIDO_(KG)"].num ?? 0) : 0,
                
                CaminhoesLfo = (int)(todayReadings.ContainsKey("QUANTIDE_DE_CAMINHÕES_DE_LFO_(DIESEL)") ? (todayReadings["QUANTIDE_DE_CAMINHÕES_DE_LFO_(DIESEL)"].num ?? 0) : 0),
                KgMassaLfo = todayReadings.ContainsKey("LFO,_VOLUME_MÁSSICO_RECEBIDO") ? (todayReadings["LFO,_VOLUME_MÁSSICO_RECEBIDO"].num ?? 0) : 0,

                CaminhoesLo = (int)(todayReadings.ContainsKey("LO,_QUANTIDADES_DE_CAMINHÕES_RECEB") ? (todayReadings["LO,_QUANTIDADES_DE_CAMINHÕES_RECEB"].num ?? 0) : 0),
                KgMassaLo = todayReadings.ContainsKey("LO,_VOLUME_MÁSSICO_RECEBIDO") ? (todayReadings["LO,_VOLUME_MÁSSICO_RECEBIDO"].num ?? 0) : 0,

                CaminhoesBorra = (int)(todayReadings.ContainsKey("BORRA,_QUANTIDADES_DE_CAMINHÕES_DESC.") ? (todayReadings["BORRA,_QUANTIDADES_DE_CAMINHÕES_DESC."].num ?? 0) : 0),
                KgMassaBorra = todayReadings.ContainsKey("BORRA,_VOLUME_DESCARREGADO_(KG)") ? (todayReadings["BORRA,_VOLUME_DESCARREGADO_(KG)"].num ?? 0) : 0,

                CaminhoesUsedOil = (int)(todayReadings.ContainsKey("LUBE_OIL_USED,_QUANTIDADES_DE_CAMINHÕES_DESC.") ? (todayReadings["LUBE_OIL_USED,_QUANTIDADES_DE_CAMINHÕES_DESC."].num ?? 0) : 0),
                KgMassaUsedOil = todayReadings.ContainsKey("LUBE_OIL_USED,_VOLUME_DESCARREGADO_(KG)") ? (todayReadings["LUBE_OIL_USED,_VOLUME_DESCARREGADO_(KG)"].num ?? 0) : 0,

                CaminhoesDax = (int)(todayReadings.ContainsKey("QUANTIDADE_DE_CAMINHÕES_DAX_OIL") ? (todayReadings["QUANTIDADE_DE_CAMINHÕES_DAX_OIL"].num ?? 0) : 0),
                CaminhoesBr = (int)(todayReadings.ContainsKey("QUANTIDADE_DE_CAMINHÕES_BR") ? (todayReadings["QUANTIDADE_DE_CAMINHÕES_BR"].num ?? 0) : 0),
                KgNotaDax = todayReadings.ContainsKey("KG_DE_ACORDO_COM_NOTA_FISCAL(DAX_OIL)") ? (todayReadings["KG_DE_ACORDO_COM_NOTA_FISCAL(DAX_OIL)"].num ?? 0) : 0,
                KgNotaBr = todayReadings.ContainsKey("KG_DE_ACORDO_COM_NOTA_FISCAL(BR)") ? (todayReadings["KG_DE_ACORDO_COM_NOTA_FISCAL(BR)"].num ?? 0) : 0,
                KgNotaLfo = todayReadings.ContainsKey("KG_DE_ACORDO_COM_NOTA_FISCAL(LFO)") ? (todayReadings["KG_DE_ACORDO_COM_NOTA_FISCAL(LFO)"].num ?? 0) : 0
            };

            // Seção 4 - Outras Informações
            // Osmose
            string osmoseTag = "TRATAMENTO_DE_AGUA_OSMOSE_M3";
            double osmoseToday = todayReadings.ContainsKey(osmoseTag) ? (todayReadings[osmoseTag].num ?? 0) : 0;
            double osmoseYesterday = yesterdayReadings.ContainsKey(osmoseTag) ? (yesterdayReadings[osmoseTag].num ?? 0) : 0;
            double osmoseMonthStart = monthStartReadings.ContainsKey(osmoseTag) ? (monthStartReadings[osmoseTag] ?? 0) : 0;

            // Tanques Borra/Oleo Usado
            string borraTag = "TANQUE_DE_BORRA_M3";
            double borraToday = todayReadings.ContainsKey(borraTag) ? (todayReadings[borraTag].num ?? 0) : 0;
            double borraYesterday = yesterdayReadings.ContainsKey(borraTag) ? (yesterdayReadings[borraTag].num ?? 0) : 0;

            string oleoUsadoTag = "TANQUE_DE_OLEO_USADO_M3";
            double oleoUsadoToday = todayReadings.ContainsKey(oleoUsadoTag) ? (todayReadings[oleoUsadoTag].num ?? 0) : 0;
            double oleoUsadoYesterday = yesterdayReadings.ContainsKey(oleoUsadoTag) ? (yesterdayReadings[oleoUsadoTag].num ?? 0) : 0;

            data.OtherInfo = new OtherInfoData
            {
                OsmoseFinal = osmoseToday,
                OsmoseInicial = osmoseYesterday,
                OsmoseConsumo = CalculateDelta(osmoseToday, osmoseYesterday),
                OsmoseAcumulado = CalculateDelta(osmoseToday, osmoseMonthStart),

                TanqueBorraFinal = borraToday,
                TanqueBorraInicial = borraYesterday,
                // Geração de Borra: Final - Inicial
                TanqueBorraVolume = Math.Max(0, borraToday - borraYesterday), 

                TanqueOleoUsadoFinal = oleoUsadoToday,
                TanqueOleoUsadoInicial = oleoUsadoYesterday,
                TanqueOleoUsadoVolume = Math.Max(0, oleoUsadoToday - oleoUsadoYesterday),

                AcidentesSemAfastamento = (int)(todayReadings.ContainsKey("ACIDENTES_SEM_AFASTAMENTO") ? (todayReadings["ACIDENTES_SEM_AFASTAMENTO"].num ?? 0) : 0),
                AcidentesComAfastamento = (int)(todayReadings.ContainsKey("ACIDENTES_COM_AFASTAMENTO") ? (todayReadings["ACIDENTES_COM_AFASTAMENTO"].num ?? 0) : 0),
                DiasSemAcidentesAmbientais = (int)(todayReadings.ContainsKey("DIAS_SEM_ACIDENTES_AMBIENTAIS") ? (todayReadings["DIAS_SEM_ACIDENTES_AMBIENTAIS"].num ?? 0) : 0),
                DiasSemAcidentesAfastamento = (int)(todayReadings.ContainsKey("DIAS_SEM_ACIDENTES_COM_AFASTAMENTO") ? (todayReadings["DIAS_SEM_ACIDENTES_COM_AFASTAMENTO"].num ?? 0) : 0)
            };

            return data;
        }
    }
}
