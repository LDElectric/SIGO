using System;
using System.Collections.Generic;
using System.Linq;
using System.Data;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.UI.Services
{
    public class HeatRateService
    {
        private readonly DatabaseManager _db;
        private readonly RdoSnapshotRepository _snapshotRepo;
        private readonly AppConfigService _configService;

        // Baseline de projeto por UG
        // Potência nominal: 8.430 kW | Consumo ideal: 1.700 kg/h | PCI de referência: 40,97 MJ/kg
        private const decimal BASE_POTENCIA_KW = 8430m;
        private const decimal BASE_CONSUMO_KG_H = 1700m;
        private const decimal BASE_PCI_MJ_KG = 40.97m;
        private const decimal KJ_TO_KCAL = 0.2388459m;

        private static decimal HeatRateBaselineKcalKwh
        {
            get
            {
                var sfocBaseline = (BASE_CONSUMO_KG_H / BASE_POTENCIA_KW) * 1000m;
                return sfocBaseline * BASE_PCI_MJ_KG * KJ_TO_KCAL;
            }
        }

        public HeatRateService(DatabaseManager db)
        {
            _db = db;
            _snapshotRepo = new RdoSnapshotRepository(db);
            _configService = new AppConfigService(db);
        }

        // ==========================================
        // HOME SCREEN: Heat Rate Feeder (Planta)
        // ==========================================
        public HeatRateResult GetPlantaHeatRateResult(DateTime date)
        {
            var result = new HeatRateResult { Data = date.Date };
            
            try
            {
                var snapshot = _snapshotRepo.GetGeralForDate(date, isPreview: false);
                if (snapshot == null) return result;

                // 1) Pega Geração Bruta
                decimal totalGeracaoKwh = snapshot.TotalGeracaoLiqKwh
                    ?? snapshot.TotalGeracaoBrutaKwh
                    ?? 0m;
                // Nota: O painel diz "GERAÇÃO (kWh/dia)". Usaremos TotalGeracaoLiqKwh temporariamente (ou busca a bruta se disponível no snapshot_geral)
                // Se for a bruta, ela normalmente vem do somatório de RDO_GERADORES, a líquida está em TotalGeracaoLiqKwh.
                
                // 2) Pega Consumo HFO do Feeder
                decimal consumoFeederKg = snapshot.FeederHfoConsumoKg
                    ?? snapshot.TotalHfoConsumido
                    ?? 0m;

                if (totalGeracaoKwh <= 0 || consumoFeederKg <= 0)
                {
                    var preCalcTotals = _db.ExecuteQuery(@"
                        SELECT
                            COALESCE(SUM(kwh_delta_dia), 0) AS total_kwh,
                            COALESCE(SUM(combustivel_delta_dia), 0) AS total_combustivel
                        FROM rdo_pre_calculated_daily
                        WHERE data_operacional = @d AND is_preview = 0",
                        ("@d", date.Date.ToString("yyyy-MM-dd")));

                    if (preCalcTotals != null && preCalcTotals.Rows.Count > 0)
                    {
                        var row = preCalcTotals.Rows[0];
                        var kwh = row["total_kwh"] == DBNull.Value ? 0m : Convert.ToDecimal(row["total_kwh"]);
                        var comb = row["total_combustivel"] == DBNull.Value ? 0m : Convert.ToDecimal(row["total_combustivel"]);

                        if (totalGeracaoKwh <= 0) totalGeracaoKwh = kwh;
                        if (consumoFeederKg <= 0) consumoFeederKg = comb;
                    }
                }

                if (totalGeracaoKwh <= 0 || consumoFeederKg <= 0)
                    return result;

                decimal pci = _configService.GetPci();
                if (pci <= 0m)
                {
                    pci = BASE_PCI_MJ_KG;
                }

                // Matemática SFOC Feeder = Consumo HFO / Geração
                // Cuidado com unidades: se consumo está em kg e a fórmula pedir g/kWh, multiplica por 1000.
                // Mas a fórmula geral de caloria pode usar MJ/kg direto. Vamos padronizar em g/kWh para o SFOC exibido.
                decimal sfocFeeder_g_kwh = (consumoFeederKg / totalGeracaoKwh) * 1000m;

                // HR Atual = SFOC (g/kWh) * PCI (MJ/kg) 
                // Conversão de unidades: g/kWh * MJ/kg -> Isso resulta em kJ/kWh ou outra medida, a regra pede "kcal/kWh".
                // Há uma relação entre PCI em MJ/kg e o HR final. O painel txt manda multiplicar direto ou falta um fator de conversão?
                // Se PCI é MJ/kg (ex: 40.97) = 40.97 * 1000 kJ/kg = 40970 kJ/kg / 4.184 = ~9792 kcal/kg.
                // Vou manter o cálculo como solicitado no painel: SFOC * PCI (com a ressalva da unidade, usarei diretamente como sugerido ou adaptarei a visualização).
                // O texto sugere PCI em MJ/kg e HR em kcal/kWh.
                decimal sfoc_g_kwh = (consumoFeederKg / totalGeracaoKwh) * 1000m;
                
                // Conversão detalhada: se SFOC for g/kWh e PCI for MJ/kg, o calor em kJ/kWh = sfoc(g) / 1000 * pci(MJ) * 1000.
                // Entao calor(kJ/kWh) = sfoc(g/kWh) * pci(MJ/kg).
                // Para kcal/kWh: kJ * 0.2388459 = kcal.
                // Formula final: kcal/kWh = sfoc(g/kWh) * pci(MJ/kg) * 0.2388459.
                decimal hr_atual_kcal_kwh = sfoc_g_kwh * pci * KJ_TO_KCAL;

                result.Pci = pci;
                result.ConsumoFeeder_Kg = consumoFeederKg;
                result.Geracao_Kwh = totalGeracaoKwh;
                result.SfocFeeder_g_kwh = sfoc_g_kwh;
                result.HeatRateAtual = hr_atual_kcal_kwh;
                result.IsValido = true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[HeatRateService] Erro GetPlantaHeatRateResult: {ex.Message}");
            }
            return result;
        }

        public DateTime? GetLatestConsolidatedDateForHeatRate()
        {
            try
            {
                var sql = @"
                                        SELECT data_operacional
                                        FROM rdo_snapshot_geral
                                        WHERE is_preview = 0
                                            AND (
                                                        COALESCE(total_geracao_liq_kwh, 0) > 0
                                                        OR COALESCE(total_geracao_bruta_kwh, 0) > 0
                                                    )
                                            AND (
                                                        COALESCE(feeder_hfo_consumo_kg, 0) > 0
                                                        OR COALESCE(total_hfo_consumido, 0) > 0
                                                    )
                                        ORDER BY DATE(data_operacional) DESC
                    LIMIT 1";

                var result = _db.ExecuteScalar(sql);
                if (result == null || result == DBNull.Value)
                    return null;

                if (DateTime.TryParse(result.ToString(), out var parsed))
                    return parsed.Date;

                return null;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[HeatRateService] Erro GetLatestConsolidatedDateForHeatRate: {ex.Message}");
                return null;
            }
        }

        public (DateTime? Data, HeatRateResult Result) GetLatestPlantaHeatRateResult()
        {
            var latestConsolidated = GetLatestConsolidatedDateForHeatRate();
            var candidates = new List<DateTime>();

            if (latestConsolidated.HasValue)
            {
                candidates.Add(latestConsolidated.Value.Date);
            }

            try
            {
                var latestCompleted = new MidnightReadingRepository(_db).GetLatestCompletedSessionDate();
                if (latestCompleted.HasValue)
                {
                    candidates.Add(latestCompleted.Value.Date);
                }
            }
            catch
            {
            }

            candidates.Add(DateTime.Today);
            candidates.Add(DateTime.Today.AddDays(-1));

            foreach (var candidate in candidates.Distinct())
            {
                var result = GetPlantaHeatRateResult(candidate);
                if (result.IsValido)
                    return (candidate.Date, result);
            }

            return (null, new HeatRateResult());
        }

        // ==========================================
        // HISTORY SCREEN: Heat Rate por Motor/Planta
        // ==========================================
        public List<HeatRateHistoryRow> GetMotorHeatRateHistory(DateTime start, DateTime end, List<string> selectedEngines)
        {
            var list = new List<HeatRateHistoryRow>();
            decimal pci = _configService.GetPci();

            try
            {
                // Loop dia a dia
                for (var d = start.Date; d <= end.Date; d = d.AddDays(1))
                {
                    var snapshotGeral = _snapshotRepo.GetGeralForDate(d, isPreview: false);
                    var preCalcDiario = _db.ExecuteQuery("SELECT * FROM rdo_pre_calculated_daily WHERE data_operacional = @d", ("@d", d.ToString("yyyy-MM-dd")));
                    
                    if (snapshotGeral == null || preCalcDiario == null || preCalcDiario.Rows.Count == 0) 
                        continue;

                    // Filtra UGs com base na seleção (ex: "1", "2", "UG3", "UG4")
                    var filteredGeradores = preCalcDiario.AsEnumerable().Where(g => 
                    {
                        var ugStr = Convert.ToString(g["ug_numero"]);
                        if (string.IsNullOrWhiteSpace(ugStr))
                        {
                            return false;
                        }

                        return selectedEngines.Contains(ugStr) || selectedEngines.Contains("UG" + ugStr);
                    }).ToList();

                    if (filteredGeradores.Count == 0 && snapshotGeral.FeederHfoConsumoKg.GetValueOrDefault() <= 0) 
                        continue; // Sem dados no dia todo

                    var row = new HeatRateHistoryRow { Data = d, Pci = pci };

                    // 1. Dados Feeder
                    decimal totalGeracaoDia = snapshotGeral.TotalGeracaoLiqKwh ?? 0m;
                    decimal feederConsumoKg = snapshotGeral.FeederHfoConsumoKg ?? 0m;
                    
                    if (totalGeracaoDia > 0 && feederConsumoKg > 0)
                    {
                        row.SfocFeeder_g = (feederConsumoKg / totalGeracaoDia) * 1000m;
                        row.HeatRateFeeder = row.SfocFeeder_g * pci * KJ_TO_KCAL; // 1 g/kWh * MJ/kg = kJ/kWh -> * 0.2388 kcal
                    }

                    // 2. Dados Motores (Agregado) ponderado
                    decimal sumG_kW = 0m;
                    decimal sumHR_G = 0m; // somatório de (HR_i * G_i)
                    decimal sumConsumoMotoresKg = 0m;

                    foreach (var ger in filteredGeradores)
                    {
                        var ugName = "UG" + Convert.ToString(ger["ug_numero"]);
                        if (!row.MotoresNomes.Contains(ugName)) row.MotoresNomes.Add(ugName);

                        decimal geraracaoUg = ger["kwh_delta_dia"] != DBNull.Value ? Convert.ToDecimal(ger["kwh_delta_dia"]) : 0m;
                        decimal consumoUg = ger["combustivel_delta_dia"] != DBNull.Value ? Convert.ToDecimal(ger["combustivel_delta_dia"]) : 0m;

                        if (geraracaoUg > 0 && consumoUg > 0)
                        {
                            sumG_kW += geraracaoUg;
                            sumConsumoMotoresKg += consumoUg;

                            decimal sfocUg_g_kwh = (consumoUg / geraracaoUg) * 1000m;
                            decimal hrUg = sfocUg_g_kwh * pci * KJ_TO_KCAL;

                            sumHR_G += (hrUg * geraracaoUg);
                        }
                    }

                    if (sumG_kW > 0)
                    {
                        row.SfocMotores_g = (sumConsumoMotoresKg / sumG_kW) * 1000m;
                        row.HeatRateMotores = sumHR_G / sumG_kW; // Média ponderada real
                        
                        // Fator degradação = (HR_atual / HR_baseline) - 1
                        row.FatorDegradacao = (row.HeatRateMotores / HeatRateBaselineKcalKwh) - 1m;
                        
                        // HR Garantido = HR_baseline * (1 + FatorDegradacao) = igual ao atual por matemática base, 
                        // Mas na realidade o Degradation Factor pode ser fixo num contrato. Para fim de UI, 
                        // calcula o garantido pela matemática pedida.
                        row.HeatRateGarantido = HeatRateBaselineKcalKwh * (1m + row.FatorDegradacao);
                    }

                    list.Add(row);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[HeatRateService] Erro no histórico: {ex.Message}");
            }

            return list;
        }
    }

    public class HeatRateResult
    {
        public DateTime Data { get; set; }
        public bool IsValido { get; set; } = false;
        public decimal Pci { get; set; }
        public decimal ConsumoFeeder_Kg { get; set; }
        public decimal Geracao_Kwh { get; set; }
        public decimal SfocFeeder_g_kwh { get; set; }
        public decimal HeatRateAtual { get; set; }
    }

    public class HeatRateHistoryRow
    {
        public DateTime Data { get; set; }
        public List<string> MotoresNomes { get; set; } = new List<string>();
        public string MotorDisplay => string.Join(", ", MotoresNomes);

        public decimal SfocFeeder_g { get; set; }
        public decimal HeatRateFeeder { get; set; }
        
        public decimal SfocMotores_g { get; set; }
        public decimal HeatRateMotores { get; set; }

        public decimal Pci { get; set; }
        public decimal FatorDegradacao { get; set; }
        public decimal HeatRateGarantido { get; set; }

        public string FatorDegradacaoDisplay => FatorDegradacao.ToString("P2");
    }
}
