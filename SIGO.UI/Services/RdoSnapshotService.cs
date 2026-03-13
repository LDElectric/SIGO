// ================================================================
// RdoSnapshotService.cs
// ================================================================
// Serviço que orquestra a hidratação completa do Tabelão RDO.
// Executa cálculos "Hoje - Ontem", acumulados, SFOC, SLOC, etc.
// e persiste os resultados nas tabelas de snapshot.
//
// DESIGN:
//   - Chamado automaticamente ao salvar rascunho (preview=true)
//   - Chamado ao fechar o dia (preview=false)
//   - A renderização do RDO apenas LÊ as tabelas — zero cálculo no render
//
// COBERTURA:
//   Fases 1+2: já hidratadas por TryHydratePreviewPreCalculated
//     → rdo_pre_calculated_daily, rdo_fuel_flux_per_generator, rdo_oil_consumption_per_generator
//   Fases 3+4: este serviço + RdoSnapshotRepository
//     → rdo_snapshot_geral, rdo_snapshot_status_ug

using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.UI.Services
{
    /// <summary>
    /// Orquestra a hidratação completa do Tabelão RDO para uma data.
    /// </summary>
    public class RdoSnapshotService
    {
        private readonly DatabaseManager _db;
        private readonly RdoSnapshotRepository _snapshotRepo;
        private readonly OperationalSettingsRepository _operationalSettingsRepo;
        private readonly SafetyService _safetyService;
        private bool _isFirstRdo = false;

        public RdoSnapshotService(DatabaseManager db)
        {
            _db = db;
            _snapshotRepo = new RdoSnapshotRepository(db);
            _operationalSettingsRepo = new OperationalSettingsRepository(db);
            _safetyService = new SafetyService(db);
            DetectIfFirstRdo();
        }

        /// <summary>
        /// Detecta se este é o primeiro RDO da série (sem dados anteriores).
        /// Neste caso, deltas e acumulados do mês anterior são ZERO.
        /// </summary>
        private void DetectIfFirstRdo()
        {
            try
            {
                string sql = "SELECT MIN(DATE(reading_date)) as first_date FROM MidnightReadingSessions;";
                var result = _db.ExecuteScalar(sql);
                
                if (result != null && result != DBNull.Value && DateTime.TryParse(result.ToString(), out var firstDate))
                {
                    DateTime today = DateTime.Now.Date;
                    
                    // Se há apenas um registro e é hoje, ou é muito recente, marcar como first RDO
                    _isFirstRdo = (today - firstDate).TotalDays <= 1;
                    
                    System.Diagnostics.Debug.WriteLine(
                        $"[RdoSnapshotService] Primeiro RDO detectado: {_isFirstRdo} (data: {firstDate:dd/MM/yyyy})");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoSnapshotService] Erro ao detectar primeiro RDO: {ex.Message}");
                _isFirstRdo = false;
            }
        }

        /// <summary>
        /// Indica se este é o primeiro RDO (sem dados anteriores)
        /// </summary>
        public bool IsFirstRdo => _isFirstRdo;

        /// <summary>
        /// Verifica e gera snapshots faltantes para datas abertas.
        /// Chamado no BOOT para garantir que todos os RDOs tenham snapshots.
        /// </summary>
        public void EnsureSnapshotsForOpenDates()
        {
            try
            {
                System.Diagnostics.Debug.WriteLine("[RdoSnapshotService] Verificando snapshots para datas abertas...");
                
                // Obtém todas as datas abertas
                string sqlOpenDates = 
                    "SELECT DISTINCT DATE(reading_date) as data FROM MidnightReadingSessions WHERE is_completed = 0 ORDER BY reading_date;";
                var dtOpenDates = _db.ExecuteQuery(sqlOpenDates);

                foreach (DataRow row in dtOpenDates.Rows)
                {
                    if (!DateTime.TryParse(row["data"]?.ToString(), out var date))
                    {
                        continue;
                    }

                    bool hasSnapshot = HasSnapshotForDate(date);
                    
                    if (!hasSnapshot)
                    {
                        System.Diagnostics.Debug.WriteLine(
                            $"[RdoSnapshotService] Snapshot faltando para {date:dd/MM/yyyy}. Gerando...");
                        
                        // Força a hidratação síncrona para esse dia
                        HydrateFuelGeneral(date, isPreview: false);
                        HydrateEnergyLiquid(date, isPreview: false);
                        HydratePaaReceitas(date, isPreview: false);
                        HydrateOilStock(date, isPreview: false);
                        HydrateSeparators(date, isPreview: false);
                        HydrateOthers(date, isPreview: false);
                        HydrateStatusUgs(date, isPreview: false);
                        
                        System.Diagnostics.Debug.WriteLine(
                            $"[RdoSnapshotService] Snapshot gerado com sucesso para {date:dd/MM/yyyy}");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[RdoSnapshotService] Erro ao garantir snapshots: {ex.Message}");
            }
        }

        /// <summary>
        /// Verifica se existe snapshot para uma data
        /// </summary>
        private bool HasSnapshotForDate(DateTime date)
        {
            try
            {
                string sql = "SELECT COUNT(*) FROM rdo_snapshot_geral WHERE data_operacional = @d AND is_preview = 0;";
                var result = _db.ExecuteScalar(sql, ("d", date.Date));
                return result != null && (long)result > 0;
            }
            catch
            {
                return false;
            }
        }

        // ─────────────────────────────────────────────────────────────
        // PONTO DE ENTRADA PRINCIPAL
        // ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Hidrata todas as tabelas de snapshot para a data especificada.
        /// Executa em background sem bloquear a UI.
        /// </summary>
        public async Task HydrateAllAsync(DateTime date, bool isPreview,
            Action<double, string>? onProgress = null)
        {
            await Task.Run(() =>
            {
                try
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"[RdoSnapshotService] Iniciando hidratação {date:dd/MM/yyyy} preview={isPreview}");

                    if (!isPreview)
                    {
                        EnsureConsolidatedBaseData(date);
                    }

                    onProgress?.Invoke(0.1, "Hidratando snapshot — Feeder HFO...");
                    HydrateFuelGeneral(date, isPreview);

                    onProgress?.Invoke(0.4, "Hidratando snapshot — BAA/BAE...");
                    HydrateEnergyLiquid(date, isPreview);

                    onProgress?.Invoke(0.6, "Hidratando snapshot — PAA/Recebimentos...");
                    HydratePaaReceitas(date, isPreview);

                    onProgress?.Invoke(0.75, "Hidratando snapshot — Óleo estoque...");
                    HydrateOilStock(date, isPreview);

                    onProgress?.Invoke(0.8, "Hidratando snapshot — Separadoras...");
                    HydrateSeparators(date, isPreview);

                    onProgress?.Invoke(0.85, "Hidratando snapshot — Outros...");
                    HydrateOthers(date, isPreview);

                    onProgress?.Invoke(0.95, "Hidratando snapshot — Status UGs...");
                    HydrateStatusUgs(date, isPreview);

                    onProgress?.Invoke(1.0, "Snapshot completo.");
                    System.Diagnostics.Debug.WriteLine(
                        $"[RdoSnapshotService] Hidratação concluída {date:dd/MM/yyyy}");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"[RdoSnapshotService] Erro na hidratação: {ex.Message}");
                }
            });
        }

        /// <summary>
        /// Garante a base consolidada (is_preview=0) antes da hidratação.
        /// Quando faltar base consolidada para a data, promove os registros da preview (mesma data) para consolidado.
        /// </summary>
        private void EnsureConsolidatedBaseData(DateTime date)
        {
            try
            {
                string dateText = date.Date.ToString("yyyy-MM-dd");

                var preCalcCons = CountRowsByDateAndPreview("rdo_pre_calculated_daily", dateText, false);
                var preCalcPrev = CountRowsByDateAndPreview("rdo_pre_calculated_daily", dateText, true);
                if (preCalcCons <= 0 && preCalcPrev > 0)
                {
                    PromotePreviewToConsolidated_PreCalculated(dateText);
                }

                var fuelCons = CountRowsByDateAndPreview("rdo_fuel_flux_per_generator", dateText, false);
                var fuelPrev = CountRowsByDateAndPreview("rdo_fuel_flux_per_generator", dateText, true);
                if (fuelCons <= 0 && fuelPrev > 0)
                {
                    PromotePreviewToConsolidated_FuelFlux(dateText);
                }

                var oilCons = CountRowsByDateAndPreview("rdo_oil_consumption_per_generator", dateText, false);
                var oilPrev = CountRowsByDateAndPreview("rdo_oil_consumption_per_generator", dateText, true);
                if (oilCons <= 0 && oilPrev > 0)
                {
                    PromotePreviewToConsolidated_OilConsumption(dateText);
                }

                System.Diagnostics.Debug.WriteLine(
                    $"[RdoSnapshotService] Base consolidada validada {date:dd/MM/yyyy} | " +
                    $"precalc={CountRowsByDateAndPreview("rdo_pre_calculated_daily", dateText, false)} " +
                    $"fuel={CountRowsByDateAndPreview("rdo_fuel_flux_per_generator", dateText, false)} " +
                    $"oil={CountRowsByDateAndPreview("rdo_oil_consumption_per_generator", dateText, false)}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoSnapshotService] EnsureConsolidatedBaseData erro: {ex.Message}");
            }
        }

        private int CountRowsByDateAndPreview(string tableName, string dateText, bool isPreview)
        {
            try
            {
                var result = _db.ExecuteScalar(
                    $"SELECT COUNT(*) FROM {tableName} WHERE data_operacional = @date AND is_preview = @preview",
                    ("@date", dateText),
                    ("@preview", isPreview ? 1 : 0));

                return result == null || result == DBNull.Value ? 0 : Convert.ToInt32(result);
            }
            catch
            {
                return 0;
            }
        }

        private void PromotePreviewToConsolidated_PreCalculated(string dateText)
        {
            const string sql = @"
                INSERT OR REPLACE INTO rdo_pre_calculated_daily
                (
                    data_operacional, ug_numero, is_preview,
                    kwh_leitura, kwh_anterior, kwh_mes_inicio,
                    kwh_delta_dia, kwh_acum_mes,
                    hmr_leitura, hmr_anterior, hmr_mes_inicio,
                    hmr_delta_dia, hmr_acum_mes,
                    engine_starts_leitura, engine_starts_anterior, engine_starts_delta,
                    combustivel_delta_dia, combustivel_acum_mes,
                    fluxometro_leitura,
                    oleo_delta_dia, oleo_acum_mes,
                    lavagem_turbina, is_from_import,
                    timestamp_criacao, timestamp_atualizacao
                )
                SELECT
                    data_operacional, ug_numero, 0,
                    kwh_leitura, kwh_anterior, kwh_mes_inicio,
                    kwh_delta_dia, kwh_acum_mes,
                    hmr_leitura, hmr_anterior, hmr_mes_inicio,
                    hmr_delta_dia, hmr_acum_mes,
                    engine_starts_leitura, engine_starts_anterior, engine_starts_delta,
                    combustivel_delta_dia, combustivel_acum_mes,
                    fluxometro_leitura,
                    oleo_delta_dia, oleo_acum_mes,
                    lavagem_turbina, is_from_import,
                    timestamp_criacao, CURRENT_TIMESTAMP
                FROM rdo_pre_calculated_daily
                WHERE data_operacional = @date
                  AND is_preview = 1;";

            _db.ExecuteCommand(sql, ("@date", dateText));
            System.Diagnostics.Debug.WriteLine($"[RdoSnapshotService] Promovidos dados pre_calculated preview->consolidado para {dateText}.");
        }

        private void PromotePreviewToConsolidated_FuelFlux(string dateText)
        {
            const string sql = @"
                INSERT OR REPLACE INTO rdo_fuel_flux_per_generator
                (
                    data_operacional, ug_numero,
                    wois_sum_dia, sfoc_dia, fluxometro_leitura_kg,
                    sfoc_acum_mes, combustivel_acum_mes_kg,
                    is_preview, is_from_import, timestamp_atualizacao
                )
                SELECT
                    data_operacional, ug_numero,
                    wois_sum_dia, sfoc_dia, fluxometro_leitura_kg,
                    sfoc_acum_mes, combustivel_acum_mes_kg,
                    0, is_from_import, CURRENT_TIMESTAMP
                FROM rdo_fuel_flux_per_generator
                WHERE data_operacional = @date
                  AND is_preview = 1;";

            _db.ExecuteCommand(sql, ("@date", dateText));
            System.Diagnostics.Debug.WriteLine($"[RdoSnapshotService] Promovidos dados fuel_flux preview->consolidado para {dateText}.");
        }

        private void PromotePreviewToConsolidated_OilConsumption(string dateText)
        {
            const string sql = @"
                INSERT OR REPLACE INTO rdo_oil_consumption_per_generator
                (
                    data_operacional, ug_numero,
                    nivel_carter_cm, var_carter_cm,
                    consumo_litros_dia, relacao_l_kw,
                    completado_litros, completado_litros_mes,
                    sloc_dia,
                    is_preview, is_from_import, timestamp_atualizacao
                )
                SELECT
                    data_operacional, ug_numero,
                    nivel_carter_cm, var_carter_cm,
                    consumo_litros_dia, relacao_l_kw,
                    completado_litros, completado_litros_mes,
                    sloc_dia,
                    0, is_from_import, CURRENT_TIMESTAMP
                FROM rdo_oil_consumption_per_generator
                WHERE data_operacional = @date
                  AND is_preview = 1;";

            _db.ExecuteCommand(sql, ("@date", dateText));
            System.Diagnostics.Debug.WriteLine($"[RdoSnapshotService] Promovidos dados oil_consumption preview->consolidado para {dateText}.");
        }

        // ─────────────────────────────────────────────────────────────
        // FEEDER HFO — Seção 2.2
        // ─────────────────────────────────────────────────────────────

        private void HydrateFuelGeneral(DateTime date, bool isPreview)
        {
            try
            {
                // HFO Feeder: leitura instantânea acumulada em kg (valor total)
                // Acumulado mês = leitura hoje - (leitura último dia mês anterior ?? 0)
                decimal? feederHoje    = GetTagValue(date, "FEEDER_HFO_CUMUL.,_KG");
                decimal? feederOntem   = GetTagValue(date.AddDays(-1), "FEEDER_HFO_CUMUL.,_KG");
                decimal? feederMesAntFim = GetLastTagValueOfPreviousMonth(date, "FEEDER_HFO_CUMUL.,_KG");

                decimal feederHojeKg   = feederHoje ?? 0m;
                decimal feederOntemKg  = feederOntem ?? 0m;
                decimal feederMesAntFimKg = feederMesAntFim ?? 0m;

                // Delta do dia = hoje - yesterday (baseline zero se ontem não houver)
                decimal consumoDia   = Math.Max(0m, feederHojeKg - feederOntemKg);
                // Acumulado mês = hoje - (último dia mês anterior ?? 0)
                decimal acumMes      = Math.Max(0m, feederHojeKg - feederMesAntFimKg);

                // SFOC usando Total WOIS cumul dos motores (não Feeder HFO)
                // Fórmula: SFOC = (Total WOIS cumul kg) / (Geração Total kWh / 1000)
                decimal geracaoTotalKwh = GetTotalGeracaoKwh(date, isPreview);
                decimal totalWoisCumul = GetTotalWoisCumulForDay(date, isPreview);
                decimal sfoc = geracaoTotalKwh > 0
                    ? totalWoisCumul / (geracaoTotalKwh / 1000m)
                    : 0m;

                if (sfoc > 10000m)
                {
                    var sfocMedio = GetAverageSfocDia(date, isPreview);
                    sfoc = sfocMedio > 0m ? sfocMedio : 0m;
                }

                // LFO (dados pré-calculados/salvos no banco via leitura de meia-noite)
                decimal? feederLfoHoje = GetTagValue(date, "FEEDER_LFO_CUMUL.,_KG");
                decimal? feederLfoOntem = GetTagValue(date.AddDays(-1), "FEEDER_LFO_CUMUL.,_KG");

                decimal feederLfoFinalKg = feederLfoHoje ?? 0m;
                decimal feederLfoInicialKg = feederLfoOntem ?? 0m;
                // Delta do dia LFO
                decimal totalLfoDiferencaKg = Math.Max(0m, (feederLfoHoje ?? 0m) - (feederLfoOntem ?? 0m));

                // Fluxômetro LFO para validação cruzada (pode não existir)
                decimal? lfoFluxFinal =
                    GetTagValue(date, "TOTAL_COMB._LFO_(PELO_FLUXÔMETRO),_KG") ??
                    GetTagValue(date, "DAX_FLOWMETER_LFO_QUANTIDE") ??
                    GetTagValue(date, "LFO_FLUXOMETRO");
                decimal? lfoFluxInicial =
                    GetTagValue(date.AddDays(-1), "TOTAL_COMB._LFO_(PELO_FLUXÔMETRO),_KG") ??
                    GetTagValue(date.AddDays(-1), "DAX_FLOWMETER_LFO_QUANTIDE") ??
                    GetTagValue(date.AddDays(-1), "LFO_FLUXOMETRO");

                decimal totalLfoFluxometroKg = lfoFluxFinal.HasValue && lfoFluxInicial.HasValue
                    ? Math.Max(0m, lfoFluxFinal.Value - lfoFluxInicial.Value)
                    : Math.Max(0m, (lfoFluxFinal ?? 0m) - (lfoFluxInicial ?? 0m));

                // HFO Tanques (leitura direta WOIS)
                var tq1f = GetTagValueAny(date, "HFO_STORAGE_TANK_1_LEVEL,_M³", "HFO_STORAGE_TANK_1_LEVEL,_KG", "HFO_TQ1_WOIS"); 
                var tq1i = GetTagValueAny(date.AddDays(-1), "HFO_STORAGE_TANK_1_LEVEL,_M³", "HFO_STORAGE_TANK_1_LEVEL,_KG", "HFO_TQ1_WOIS");
                var tq2f = GetTagValueAny(date, "HFO_STORAGE_TANK_2_LEVEL,_M³", "HFO_STORAGE_TANK_2_LEVEL,_KG", "HFO_TQ2_WOIS");
                var tq2i = GetTagValueAny(date.AddDays(-1), "HFO_STORAGE_TANK_2_LEVEL,_M³", "HFO_STORAGE_TANK_2_LEVEL,_KG", "HFO_TQ2_WOIS");
                var tqif = GetTagValueAny(date, "HFO_BUFFER__TANK_LEVEL,_M³", "HFO_INTERMEDIATE_TANK_LEVEL,_M³", "HFO_INTERMEDIATE_TANK_LEVEL,_KG", "HFO_TQ_INT_WOIS");
                var tqii = GetTagValueAny(date.AddDays(-1), "HFO_BUFFER__TANK_LEVEL,_M³", "HFO_INTERMEDIATE_TANK_LEVEL,_M³", "HFO_INTERMEDIATE_TANK_LEVEL,_KG", "HFO_TQ_INT_WOIS");
                var tqdf = GetTagValueAny(date, "HFO_DAY__TANK_LEVEL,_M³", "HFO_DAILY_TANK_LEVEL,_M³", "HFO_DAILY_TANK_LEVEL,_KG", "HFO_TQ_DIA_WOIS");
                var tqdi = GetTagValueAny(date.AddDays(-1), "HFO_DAY__TANK_LEVEL,_M³", "HFO_DAILY_TANK_LEVEL,_M³", "HFO_DAILY_TANK_LEVEL,_KG", "HFO_TQ_DIA_WOIS");

                // Réguas
                var tq1rf = GetTagValueAny(date, "HFO_STORAGE_TANK_1_LEVEL,_(RULE)_M³", "HFO_TQ1_REGUA");
                var tq1ri = GetTagValueAny(date.AddDays(-1), "HFO_STORAGE_TANK_1_LEVEL,_(RULE)_M³", "HFO_TQ1_REGUA");
                var tq2rf = GetTagValueAny(date, "HFO_STORAGE_TANK_2_LEVEL,_(RULE)_M³", "HFO_TQ2_REGUA");
                var tq2ri = GetTagValueAny(date.AddDays(-1), "HFO_STORAGE_TANK_2_LEVEL,_(RULE)_M³", "HFO_TQ2_REGUA");
                var tqirf = GetTagValueAny(date, "HFO_BUFFER_TANK_LEVEL,_(RULE)_M³", "HFO_BUFFER__TANK_LEVEL,_(RULE)_M³", "HFO_TQ_INT_REGUA");
                var tqiri = GetTagValueAny(date.AddDays(-1), "HFO_BUFFER_TANK_LEVEL,_(RULE)_M³", "HFO_BUFFER__TANK_LEVEL,_(RULE)_M³", "HFO_TQ_INT_REGUA");
                var tqdrf = GetTagValueAny(date, "HFO_DAY_TANK_LEVEL,_(RULE)_M³", "HFO_DAY__TANK_LEVEL,_(RULE)_M³", "HFO_TQ_DIA_REGUA");
                var tqdri = GetTagValueAny(date.AddDays(-1), "HFO_DAY_TANK_LEVEL,_(RULE)_M³", "HFO_DAY__TANK_LEVEL,_(RULE)_M³", "HFO_TQ_DIA_REGUA");

                // Lastros fixos (configuração da usina — busca de tabela de configurações)
                decimal tq1Las  = Convert.ToDecimal(_operationalSettingsRepo.GetLastroHFOTanque1M3());
                decimal tq2Las  = Convert.ToDecimal(_operationalSettingsRepo.GetLastroHFOTanque2M3());
                decimal tqiLas  = Convert.ToDecimal(_operationalSettingsRepo.GetLastroHFOTanqueInterM3());
                decimal tqdLas  = Convert.ToDecimal(_operationalSettingsRepo.GetLastroHFOTanqueDiarioM3());

                decimal tq1Vol  = (tq1f ?? 0m) - tq1Las;
                decimal tq2Vol  = (tq2f ?? 0m) - tq2Las;
                decimal tqiVol  = (tqif ?? 0m) - tqiLas;
                decimal tqdVol  = (tqdf ?? 0m) - tqdLas;

                decimal totalHfoWf    = (tq1f ?? 0m) + (tq2f ?? 0m) + (tqif ?? 0m) + (tqdf ?? 0m);
                decimal totalHfoWi    = (tq1i ?? 0m) + (tq2i ?? 0m) + (tqii ?? 0m) + (tqdi ?? 0m);
                decimal totalHfoVol   = tq1Vol + tq2Vol + tqiVol + tqdVol;
                decimal totalHfoLas   = tq1Las + tq2Las + tqiLas + tqdLas;
                decimal totalHfoRegua = (tq1rf ?? 0m) + (tq2rf ?? 0m) + (tqirf ?? 0m) + (tqdrf ?? 0m);
                decimal totalHfoReguaInicial = (tq1ri ?? 0m) + (tq2ri ?? 0m) + (tqiri ?? 0m) + (tqdri ?? 0m);

                // Autonomia (regra Excel): Dias = (Volume s/ lastro / quantidade de UGs) / 42
                // Onde 42 representa o consumo diário de referência por UG.
                int totalUgs = GetTotalGeneratorCountForDay(date, isPreview);
                const decimal consumoRefDiaPorUg = 42m;

                decimal aut1Dias = totalUgs > 0 ? (Math.Max(0m, tq1Vol) / totalUgs) / consumoRefDiaPorUg : 0m;
                decimal aut2Dias = totalUgs > 0 ? (Math.Max(0m, tq2Vol) / totalUgs) / consumoRefDiaPorUg : 0m;
                decimal autTDias = totalUgs > 0 ? (Math.Max(0m, totalHfoVol) / totalUgs) / consumoRefDiaPorUg : 0m;

                // Campos de autonomia do snapshot permanecem em horas para compatibilidade de template.
                decimal aut1  = aut1Dias * 24m;
                decimal aut2  = aut2Dias * 24m;
                decimal autT  = autTDias * 24m;

                // LFO Tanque
                var lfoWf = GetTagValueAny(date, "LFO_STORANGE_TANK_LEVEL,_M³", "LFO_STORAGE_TANK_1_LEVEL,_M3", "LFO_STORAGE_TANK_1_LEVEL,_KG", "LFO_TQ_WOIS");
                var lfoWi = GetTagValueAny(date.AddDays(-1), "LFO_STORANGE_TANK_LEVEL,_M³", "LFO_STORAGE_TANK_1_LEVEL,_M3", "LFO_STORAGE_TANK_1_LEVEL,_KG", "LFO_TQ_WOIS");
                var lfoRf = GetTagValueAny(date, "LFO_STORAGE_TANK_LEVEL,_(RULE)_M³", "LFO_STORANGE_TANK_LEVEL,_(RULE)_M³", "LFO_TQ_REGUA");
                var lfoRi = GetTagValueAny(date.AddDays(-1), "LFO_STORAGE_TANK_LEVEL,_(RULE)_M³", "LFO_STORANGE_TANK_LEVEL,_(RULE)_M³", "LFO_TQ_REGUA");
                decimal lfoLas = Convert.ToDecimal(_operationalSettingsRepo.GetLastroTanqueLFOM3());
                decimal lfoVol = (lfoWf ?? 0m) - lfoLas;

                var dto = GetOrCreateGeral(date, isPreview);
                dto.FeederHfoFinalKg   = feederHojeKg;
                dto.FeederHfoInicialKg = feederOntemKg;
                dto.FeederHfoConsumoKg = consumoDia;
                dto.FeederHfoAcumMesKg = acumMes;
                dto.TotalHfoSfoc       = sfoc;
                dto.TotalHfoSfocKgMwh  = Math.Round(sfoc, 3);
                dto.TotalHfoConsumido  = consumoDia;
                dto.FeederLfoFinalKg = feederLfoFinalKg;
                dto.FeederLfoInicialKg = feederLfoInicialKg;
                dto.TotalLfoDiferencaFinalKg = feederLfoFinalKg;
                dto.TotalLfoDiferencaInicialKg = feederLfoInicialKg;
                dto.TotalLfoDiferenca  = totalLfoDiferencaKg;
                dto.TotalLfoFluxometro = totalLfoFluxometroKg;
                // Regra Global: Valores null = 0 (não deve haver null no snapshot)
                dto.HfoTq1WoisFinal    = tq1f ?? 0m;
                dto.HfoTq1WoisInicial  = tq1i ?? 0m;
                dto.HfoTq1Vol          = tq1Vol;
                dto.HfoTq1Lastro       = tq1Las;
                dto.HfoTq1ReguaFinal   = tq1rf ?? 0m;
                dto.HfoTq1ReguaInicial = tq1ri ?? 0m;
                dto.HfoTq1Autonomia    = aut1;
                dto.HfoTq2WoisFinal    = tq2f ?? 0m;
                dto.HfoTq2WoisInicial  = tq2i ?? 0m;
                dto.HfoTq2Vol          = tq2Vol;
                dto.HfoTq2Lastro       = tq2Las;
                dto.HfoTq2ReguaFinal   = tq2rf ?? 0m;
                dto.HfoTq2ReguaInicial = tq2ri ?? 0m;
                dto.HfoTq2Autonomia    = aut2;
                dto.HfoTqIntWoisFinal  = tqif ?? 0m;
                dto.HfoTqIntWoisInicial= tqii ?? 0m;
                dto.HfoTqIntVol        = tqiVol;
                dto.HfoTqIntLastro     = tqiLas;
                dto.HfoTqIntReguaFinal = tqirf ?? 0m;
                dto.HfoTqIntReguaInicial = tqiri ?? 0m;
                dto.HfoTqDiaWoisFinal  = tqdf ?? 0m;
                dto.HfoTqDiaWoisInicial= tqdi ?? 0m;
                dto.HfoTqDiaVol        = tqdVol;
                dto.HfoTqDiaLastro     = tqdLas;
                dto.HfoTqDiaReguaFinal = tqdrf ?? 0m;
                dto.HfoTqDiaReguaInicial = tqdri ?? 0m;
                dto.TotalHfoWoisFinal  = totalHfoWf;
                dto.TotalHfoWoisInicial= totalHfoWi;
                dto.TotalHfoVol        = totalHfoVol;
                dto.TotalHfoLastro     = totalHfoLas;
                dto.TotalHfoRegua      = totalHfoRegua;
                dto.TotalHfoReguaInicial = totalHfoReguaInicial;
                dto.TotalHfoAutonomia  = autT;
                dto.LfoTqWoisFinal     = lfoWf ?? 0m;
                dto.LfoTqWoisInicial   = lfoWi ?? 0m;
                dto.LfoTqVol           = lfoVol;
                dto.LfoTqLastro        = lfoLas;
                dto.LfoTqReguaFinal    = lfoRf ?? 0m;
                dto.LfoTqReguaInicial  = lfoRi ?? 0m;
                dto.TotalLfoWoisFinal  = lfoWf ?? 0m;
                dto.TotalLfoWoisInicial= lfoWi ?? 0m;
                dto.TotalLfoVol        = lfoVol;
                dto.TotalLfoLastro     = lfoLas;
                dto.TotalLfoRegua      = lfoRf ?? 0m;
                dto.TotalLfoReguaInicial = lfoRi ?? 0m;

                try
                {
                    var dieselRepo = new DieselControleRepository(_db);
                    var visao = dieselRepo.GetVisaoGeralDia(date);
                    var visaoMes = dieselRepo.GetVisaoGeralMes(date);

                    // Popula campos do snapshot com valores calculados do diesel
                    var caldeiraTotalKg = (decimal)(visao["CaldeiraConsumoKg"] ?? 0m);
                    var incendioTotalKg = (decimal)(visao["IncendioConsumoKg"] ?? 0m);
                    var caldeiraAcumMesKg = (decimal)(visaoMes["CaldeiraConsumoKg"] ?? 0m);
                    if (caldeiraAcumMesKg <= 0m && caldeiraTotalKg > 0m)
                    {
                        caldeiraAcumMesKg = caldeiraTotalKg;
                    }
                    
                    dto.LfoTransferidoCaldeiraKg = caldeiraTotalKg;
                    dto.LfoTransferidoCaldeiraAcumMesKg = caldeiraAcumMesKg;
                    dto.LfoTransferidoIncendioKg = incendioTotalKg;
                    dto.LfoConsumidoCaldeiraKg = caldeiraTotalKg;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[RdoSnapshotService] Diesel tabular snapshot fallback: {ex.Message}");
                }
                _snapshotRepo.UpsertGeral(dto);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoSnapshotService] HydrateFuelGeneral error: {ex.Message}");
            }
        }

        // ─────────────────────────────────────────────────────────────
        // ENERGIA LÍQUIDA — Seções 1.2 e 1.3
        // ─────────────────────────────────────────────────────────────

        private void HydrateEnergyLiquid(DateTime date, bool isPreview)
        {
            try
            {
                // BAA 901..904  (AEE = Auxiliar de Energia Elétrica = consumo próprio)
                const string tagBaa901 = "BAA_901_ACTIVE_ENERGY,_EXPORTED_MWH";
                const string tagBaa902 = "BAA_902_ACTIVE_ENERGY,_EXPORTED_MWH";
                const string tagBaa903 = "BAA_903_ACTIVE_ENERGY,_EXPORTED_MWH";
                const string tagBaa904 = "BAA_904_ACTIVE_ENERGY,_EXPORTED_MWH";

                decimal baa901 = CalcDelta(date, tagBaa901);
                decimal baa902 = CalcDelta(date, tagBaa902);
                decimal baa903 = CalcDelta(date, tagBaa903);
                decimal baa904 = CalcDelta(date, tagBaa904);

                decimal baa901Mes = CalcAcumMes(date, tagBaa901);
                decimal baa902Mes = CalcAcumMes(date, tagBaa902);
                decimal baa903Mes = CalcAcumMes(date, tagBaa903);
                decimal baa904Mes = CalcAcumMes(date, tagBaa904);

                decimal baa901Med = GetTagValueAny(date, tagBaa901, "AEE_BAA_901") ?? 0m;
                decimal baa902Med = GetTagValueAny(date, tagBaa902, "AEE_BAA_902") ?? 0m;
                decimal baa903Med = GetTagValueAny(date, tagBaa903, "AEE_BAA_903") ?? 0m;
                decimal baa904Med = GetTagValueAny(date, tagBaa904, "AEE_BAA_904") ?? 0m;

                // BAE 901 (Standby Alimentador Concessionaria)
                const string tagBae901 = "BAE_901_ACTIVE_ENERGY_(Alimentador Concessionaria),_MWH";
                decimal bae901   = CalcDelta(date, tagBae901);
                decimal bae901Mes = CalcAcumMes(date, tagBae901);
                decimal bae901Mf = GetTagValueAny(date, tagBae901, "AEE_BAE_901") ?? 0m;
                decimal bae901Mi = GetTagValueAny(date.AddDays(-1), tagBae901, "AEE_BAE_901") ?? 0m;

                // Totais de Consumo (BAA)
                // Apesar do rótulo histórico das tags conter "MWH", o valor inputado na UI é KWh.
                // Portanto, os deltas de BAA devem ser tratados integralmente em KWh.
                decimal totalConsumoKwh     = (baa901 + baa902 + baa903 + baa904);
                decimal totalConsumoAcumKwh = (baa901Mes + baa902Mes + baa903Mes + baa904Mes);

                // Geração Bruta
                decimal geracaoBrutaKwh = GetTotalGeracaoKwh(date, isPreview);
                decimal geracaoBrutaAcumMesKwh = GetTotalAcumMesKwh(date, isPreview);

                System.Diagnostics.Debug.WriteLine(
                    $"[RdoSnapshotService][HydrateEnergyLiquid] {date:dd/MM/yyyy} preview={isPreview} " +
                    $"geracaoBrutaDia={geracaoBrutaKwh} geracaoBrutaMes={geracaoBrutaAcumMesKwh} " +
                    $"consumoDia={totalConsumoKwh} consumoMes={totalConsumoAcumKwh}");

                // Geração Líquida (Bruta - BAAs) 
                // Nota: Por decisão de design aprovada, BAE (Standby) não é subtraído aqui.
                decimal geracaoLiqKwh = Math.Max(0m, geracaoBrutaKwh - totalConsumoKwh);
                decimal geracaoLiqAcumMesKwh = Math.Max(0m, geracaoBrutaAcumMesKwh - totalConsumoAcumKwh);

                // Potências Médias (Energia / 24h)
                decimal potLiqMedia      = Math.Round(geracaoLiqKwh / 24m, 0);
                decimal baa901PotMedia   = Math.Round(baa901 / 24m, 0);
                decimal baa902PotMedia   = Math.Round(baa902 / 24m, 0);
                decimal baa903PotMedia   = Math.Round(baa903 / 24m, 0);
                decimal baa904PotMedia   = Math.Round(baa904 / 24m, 0);
                decimal totalConsumoPot  = Math.Round(totalConsumoKwh / 24m, 0);
                decimal bae901PotMedia   = Math.Round(bae901 / 24m, 0);

                var dto = GetOrCreateGeral(date, isPreview);
                
                // 1.1 Energia Bruta
                dto.TotalGeracaoBrutaKwh = geracaoBrutaKwh;
                dto.TotalAcumMesBrutaKwh = geracaoBrutaAcumMesKwh;
                
                // 1.2 Energia Líquida (armazenar em KWh e MWh)
                dto.TotalGeracaoLiqKwh = geracaoLiqKwh;
                dto.TotalGeracaoLiqMwh = Math.Round(geracaoLiqKwh / 1000m, 3);
                dto.TotalPotLiqMedia   = potLiqMedia;
                dto.TotalPotLiqMediaMw = Math.Round(potLiqMedia / 1000m, 3);
                dto.TotalAcumMesLiqKwh = geracaoLiqAcumMesKwh;
                System.Diagnostics.Debug.WriteLine(
                    $"[RdoSnapshotService][HydrateEnergyLiquid] total_acum_mes_liq computed={geracaoLiqAcumMesKwh} " +
                    $"(brutaMes={geracaoBrutaAcumMesKwh} - consumoMes={totalConsumoAcumKwh})");
                
                // 1.3 Energia Consumida (BAA) - armazenar em KWh e MWh
                dto.Baa901ConsumoKwh   = baa901;
                dto.Baa901ConsumoMwh   = Math.Round(baa901 / 1000m, 3);
                dto.Baa901PotMedia     = baa901PotMedia;
                dto.Baa901PotMediaMw   = Math.Round(baa901PotMedia / 1000m, 3);
                dto.Baa901AcumMesKwh   = baa901Mes;
                dto.Baa901AcumMesMwh   = Math.Round(baa901Mes / 1000m, 3);
                dto.Baa901Medidor      = baa901Med;
                dto.Baa901MedidorMwh   = Math.Round(baa901Med / 1000m, 3);
                
                dto.Baa902ConsumoKwh   = baa902;
                dto.Baa902ConsumoMwh   = Math.Round(baa902 / 1000m, 3);
                dto.Baa902PotMedia     = baa902PotMedia;
                dto.Baa902PotMediaMw   = Math.Round(baa902PotMedia / 1000m, 3);
                dto.Baa902AcumMesKwh   = baa902Mes;
                dto.Baa902AcumMesMwh   = Math.Round(baa902Mes / 1000m, 3);
                dto.Baa902Medidor      = baa902Med;
                dto.Baa902MedidorMwh   = Math.Round(baa902Med / 1000m, 3);
                
                dto.Baa903ConsumoKwh   = baa903;
                dto.Baa903ConsumoMwh   = Math.Round(baa903 / 1000m, 3);
                dto.Baa903PotMedia     = baa903PotMedia;
                dto.Baa903PotMediaMw   = Math.Round(baa903PotMedia / 1000m, 3);
                dto.Baa903AcumMesKwh   = baa903Mes;
                dto.Baa903AcumMesMwh   = Math.Round(baa903Mes / 1000m, 3);
                dto.Baa903Medidor      = baa903Med;
                dto.Baa903MedidorMwh   = Math.Round(baa903Med / 1000m, 3);
                
                dto.Baa904ConsumoKwh   = baa904;
                dto.Baa904ConsumoMwh   = Math.Round(baa904 / 1000m, 3);
                dto.Baa904PotMedia     = baa904PotMedia;
                dto.Baa904PotMediaMw   = Math.Round(baa904PotMedia / 1000m, 3);
                dto.Baa904AcumMesKwh   = baa904Mes;
                dto.Baa904AcumMesMwh   = Math.Round(baa904Mes / 1000m, 3);
                dto.Baa904Medidor      = baa904Med;
                dto.Baa904MedidorMwh   = Math.Round(baa904Med / 1000m, 3);
                
                // Totais de Consumo (armazenar em KWh e MWh)
                dto.TotalConsumoKwh    = totalConsumoKwh;
                dto.TotalConsumoMwh    = Math.Round(totalConsumoKwh / 1000m, 3);
                dto.TotalConsumoPotMedia = totalConsumoPot; // kW
                dto.TotalConsumoPotMediaMw = Math.Round(totalConsumoPot / 1000m, 3);
                dto.TotalConsumoAcumMes= totalConsumoAcumKwh; // KWh
                dto.TotalConsumoAcumMesMwh = Math.Round(totalConsumoAcumKwh / 1000m, 3);
                
                // 1.4 Standby (BAE) - armazenar em KWh e MWh
                dto.Bae901ConsumoKwh   = bae901;
                dto.Bae901ConsumoMwh   = Math.Round(bae901 / 1000m, 3);
                dto.Bae901PotMedia     = bae901PotMedia;
                dto.Bae901PotMediaMw   = Math.Round(bae901PotMedia / 1000m, 3);
                dto.Bae901AcumMes      = bae901Mes;
                dto.Bae901AcumMesMwh   = Math.Round(bae901Mes / 1000m, 3);
                dto.Bae901MedidorFinal = bae901Mf;
                dto.Bae901MedidorInicial = bae901Mi;

                // Métricas adicionais para histórico SADO (medidores)
                var aee911Aliases = new[]
                {
                    "AEE 911 active energy (04T2), MWh",
                    "AEE_911_ACTIVE_ENERGY_(04T2),_MWH",
                    "AEE_911_ACTIVE_ENERGY_(04T2)_MWH"
                };

                var aee912Aliases = new[]
                {
                    "AEE 912 active energy, MWh AEB901 TELA WISE",
                    "AEE 912 active energy, MWh AEB901",
                    "AEE_912_ACTIVE_ENERGY,_MWH_AEB901_TELA_WISE",
                    "AEE_912_ACTIVE_ENERGY,_MWH_AEB901",
                    "AEB901 active energy MWh",
                    "AEB_901_ACTIVE_ENERGY_MWH"
                };

                var aee913Aliases = new[]
                {
                    "AEE 913 active energy (04T1), MWh",
                    "AEE_913_ACTIVE_ENERGY_(04T1),_MWH",
                    "AEE_913_ACTIVE_ENERGY_(04T1)_MWH"
                };

                var bao901DiaKwh = Math.Round(CalcDelta(date, "BAO_901_ACTIVE_ENERGY,_01G1-A_EXPORTED_MWH") * 1000m, 3);
                var bao902DiaKwh = Math.Round(CalcDelta(date, "BAO_902_ACTIVE_ENERGY,_01G1-B_EXPORTED_MWH") * 1000m, 3);
                var bao903DiaKwh = Math.Round(CalcDelta(date, "BAO_903_ACTIVE_ENERGY,_01G2-A_EXPORTED_MWH") * 1000m, 3);
                var bao904DiaKwh = Math.Round(CalcDelta(date, "BAO_904_ACTIVE_ENERGY,_01G2-B_EXPORTED_MWH") * 1000m, 3);

                var bao901AcumMesKwh = Math.Round(CalcAcumMes(date, "BAO_901_ACTIVE_ENERGY,_01G1-A_EXPORTED_MWH") * 1000m, 3);
                var bao902AcumMesKwh = Math.Round(CalcAcumMes(date, "BAO_902_ACTIVE_ENERGY,_01G1-B_EXPORTED_MWH") * 1000m, 3);
                var bao903AcumMesKwh = Math.Round(CalcAcumMes(date, "BAO_903_ACTIVE_ENERGY,_01G2-A_EXPORTED_MWH") * 1000m, 3);
                var bao904AcumMesKwh = Math.Round(CalcAcumMes(date, "BAO_904_ACTIVE_ENERGY,_01G2-B_EXPORTED_MWH") * 1000m, 3);

                var aee911DiaKwh = Math.Round(CalcDeltaAny(date, aee911Aliases) * 1000m, 3);
                var aee912DiaKwh = Math.Round(CalcDeltaAny(date, aee912Aliases) * 1000m, 3);
                var aee913DiaKwh = Math.Round(CalcDeltaAny(date, aee913Aliases) * 1000m, 3);

                var aee911AcumMesKwh = Math.Round(CalcAcumMesAny(date, aee911Aliases) * 1000m, 3);
                var aee912AcumMesKwh = Math.Round(CalcAcumMesAny(date, aee912Aliases) * 1000m, 3);
                var aee913AcumMesKwh = Math.Round(CalcAcumMesAny(date, aee913Aliases) * 1000m, 3);

                UpsertEnergyMeterDaily(date, "baa901_consumo", baa901, baa901 / 1000m, isPreview);
                UpsertEnergyMeterDaily(date, "baa902_consumo", baa902, baa902 / 1000m, isPreview);
                UpsertEnergyMeterDaily(date, "baa903_consumo", baa903, baa903 / 1000m, isPreview);
                UpsertEnergyMeterDaily(date, "baa904_consumo", baa904, baa904 / 1000m, isPreview);
                UpsertEnergyMeterDaily(date, "bae901_consumo", bae901, bae901 / 1000m, isPreview);

                UpsertEnergyMeterDaily(date, "bao901_energia_dia_kwh", bao901DiaKwh, bao901DiaKwh / 1000m, isPreview);
                UpsertEnergyMeterDaily(date, "bao902_energia_dia_kwh", bao902DiaKwh, bao902DiaKwh / 1000m, isPreview);
                UpsertEnergyMeterDaily(date, "bao903_energia_dia_kwh", bao903DiaKwh, bao903DiaKwh / 1000m, isPreview);
                UpsertEnergyMeterDaily(date, "bao904_energia_dia_kwh", bao904DiaKwh, bao904DiaKwh / 1000m, isPreview);
                UpsertEnergyMeterDaily(date, "bao901_acum_mes_mwh", bao901AcumMesKwh, bao901AcumMesKwh / 1000m, isPreview);
                UpsertEnergyMeterDaily(date, "bao902_acum_mes_mwh", bao902AcumMesKwh, bao902AcumMesKwh / 1000m, isPreview);
                UpsertEnergyMeterDaily(date, "bao903_acum_mes_mwh", bao903AcumMesKwh, bao903AcumMesKwh / 1000m, isPreview);
                UpsertEnergyMeterDaily(date, "bao904_acum_mes_mwh", bao904AcumMesKwh, bao904AcumMesKwh / 1000m, isPreview);
                UpsertEnergyMeterDaily(date, "bae901_energia_dia_kwh", bae901, bae901 / 1000m, isPreview);
                UpsertEnergyMeterDaily(date, "aee911_energia_dia_kwh", aee911DiaKwh, aee911DiaKwh / 1000m, isPreview);
                UpsertEnergyMeterDaily(date, "aee912_energia_dia_kwh", aee912DiaKwh, aee912DiaKwh / 1000m, isPreview);
                UpsertEnergyMeterDaily(date, "aee913_energia_dia_kwh", aee913DiaKwh, aee913DiaKwh / 1000m, isPreview);
                UpsertEnergyMeterDaily(date, "aee911_acum_mes_mwh", aee911AcumMesKwh, aee911AcumMesKwh / 1000m, isPreview);
                UpsertEnergyMeterDaily(date, "aee912_acum_mes_mwh", aee912AcumMesKwh, aee912AcumMesKwh / 1000m, isPreview);
                UpsertEnergyMeterDaily(date, "aee913_acum_mes_mwh", aee913AcumMesKwh, aee913AcumMesKwh / 1000m, isPreview);
                
                _snapshotRepo.UpsertGeral(dto);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoSnapshotService] HydrateEnergyLiquid error: {ex.Message}");
            }
        }

        private void UpsertEnergyMeterDaily(DateTime date, string meterId, decimal energiaDiaKwh, decimal energiaDiaMwh, bool isPreview)
        {
            try
            {
                _db.ExecuteCommand(@"
                    INSERT OR REPLACE INTO rdo_energy_meter_daily
                    (data_operacional, meter_id, energia_dia_kwh, energia_dia_mwh, is_preview, timestamp_atualizacao)
                    VALUES (@date, @meter, @kwh, @mwh, @preview, CURRENT_TIMESTAMP)",
                    ("@date", date.Date.ToString("yyyy-MM-dd")),
                    ("@meter", meterId),
                    ("@kwh", energiaDiaKwh),
                    ("@mwh", energiaDiaMwh),
                    ("@preview", isPreview ? 1 : 0));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoSnapshotService] UpsertEnergyMeterDaily error ({meterId}): {ex.Message}");
            }
        }

        private decimal CalcDeltaAny(DateTime date, string[] tags)
        {
            var hoje = GetTagValueAny(date, tags);
            var ontem = GetTagValueAny(date.AddDays(-1), tags);
            if (!hoje.HasValue) return 0m;
            return Math.Max(0m, hoje.Value - (ontem ?? 0m));
        }

        // ─────────────────────────────────────────────────────────────
        // PAA RECEBIMENTOS — Seção 2.4
        // ─────────────────────────────────────────────────────────────

        private void HydratePaaReceitas(DateTime date, bool isPreview)
        {
            try
            {
                // PAA = Posto de Abastecimento de Aeronaves (terminais de recebimento de combustível)
                // Os valores são leituras acumuladas dos hidrômetros de cada PAA
                var dto = GetOrCreateGeral(date, isPreview);

                for (int i = 901; i <= 904; i++)
                {
                    var tagPaaHfo = $"PAA_{i}_HFO_RECEBIMENTO,_KG";
                    decimal? final   = GetTagValueAny(date, tagPaaHfo, $"PAA_{i}_HFO");
                    decimal? inicial = GetTagValueAny(date.AddDays(-1), tagPaaHfo, $"PAA_{i}_HFO");
                    // Acumulado mês = leitura hoje - (leitura de último dia do mês anterior ?? 0)
                    decimal? mesAnteriorFim = GetLastTagValueOfPreviousMonthAny(date, new[] { tagPaaHfo, $"PAA_{i}_HFO" });
                    decimal rec   = Math.Max(0m, (final ?? 0m) - (inicial ?? 0m));
                    decimal acum  = Math.Max(0m, (final ?? 0m) - (mesAnteriorFim ?? 0m));

                    // Regra Global: Valores null = 0 (não deve haver null no snapshot)
                    switch (i)
                    {
                        case 901: dto.Paa901Final = final ?? 0m; dto.Paa901Inicial = inicial ?? 0m; dto.Paa901Rec = rec; dto.Paa901Acum = acum; break;
                        case 902: dto.Paa902Final = final ?? 0m; dto.Paa902Inicial = inicial ?? 0m; dto.Paa902Rec = rec; dto.Paa902Acum = acum; break;
                        case 903: dto.Paa903Final = final ?? 0m; dto.Paa903Inicial = inicial ?? 0m; dto.Paa903Rec = rec; dto.Paa903Acum = acum; break;
                        case 904: dto.Paa904Final = final ?? 0m; dto.Paa904Inicial = inicial ?? 0m; dto.Paa904Rec = rec; dto.Paa904Acum = acum; break;
                    }
                }

                // PAA 904 LFO
                decimal? paa904LfoFf = GetTagValueAny(date, "PAA_904_LFO_RECEBIMENTO,_KG", "PAA_904_LFO");
                decimal? paa904LfoFi = GetTagValueAny(date.AddDays(-1), "PAA_904_LFO_RECEBIMENTO,_KG", "PAA_904_LFO");
                // Acumulado mês = leitura hoje - (leitura de último dia do mês anterior ?? 0)
                decimal? paa904LfoMesAntFim = GetLastTagValueOfPreviousMonthAny(date, new[] { "PAA_904_LFO_RECEBIMENTO,_KG", "PAA_904_LFO" });
                // Regra Global: Valores null = 0
                dto.Paa904LfoFinal   = paa904LfoFf ?? 0m;
                dto.Paa904LfoInicial = paa904LfoFi ?? 0m;
                dto.Paa904LfoRec     = Math.Max(0m, (paa904LfoFf ?? 0m) - (paa904LfoFi ?? 0m));
                dto.Paa904LfoAcum    = Math.Max(0m, (paa904LfoFf ?? 0m) - (paa904LfoMesAntFim ?? 0m));

                // Caminhões (contagem de abastecimentos - tabela operacional)
                dto.HfoCaminhoesQtd  = GetAbastecimentoCount(date, "HFO");
                dto.LfoCaminhoesQtd  = GetAbastecimentoCount(date, "LFO");

                _snapshotRepo.UpsertGeral(dto);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoSnapshotService] HydratePaaReceitas error: {ex.Message}");
            }
        }

        // ─────────────────────────────────────────────────────────────
        // ÓLEO LUBRIFICANTE ESTOQUE — Seção 3
        // ─────────────────────────────────────────────────────────────

        private void HydrateOilStock(DateTime date, bool isPreview)
        {
            try
            {
                decimal? lubNovof = GetTagValueAny(date, "NIVEL_TANQUE_OLEO_NOVO,_M3", "LUB_OIL_NEW_TANK");
                decimal? lubNovoi = GetTagValueAny(date.AddDays(-1), "NIVEL_TANQUE_OLEO_NOVO,_M3", "LUB_OIL_NEW_TANK");

                // Regra operacional: Fluxometro de LO Novo, m³ = delta do flowmeter de óleo novo
                decimal? flowFinal = GetTagValueAny(
                    date,
                    "CONSUMO_OLEO_NOVO,_M3",
                    "OILY_TREAT.HOUSE_FLOWMETER_NEW_LUB_OIL,_M³",
                    "OILY_TREAT_HOUSE_FLOWMETER_NEW_LUB_OIL_M3");

                decimal? flowInicial = GetTagValueAny(
                    date.AddDays(-1),
                    "CONSUMO_OLEO_NOVO,_M3",
                    "OILY_TREAT.HOUSE_FLOWMETER_NEW_LUB_OIL,_M³",
                    "OILY_TREAT_HOUSE_FLOWMETER_NEW_LUB_OIL_M3");

                decimal lubNovoCons = flowFinal.HasValue && flowInicial.HasValue
                    ? Math.Max(0m, flowFinal.Value - flowInicial.Value)
                    : 0m;

                // Consumo do dia
                decimal totalConsumidoL = GetTotalOilConsumptionDia(date, isPreview);
                decimal geracaoMwh = GetTotalGeracaoKwh(date, isPreview) / 1000m;
                decimal slocDia = geracaoMwh > 0.001m ? totalConsumidoL / geracaoMwh : 0m;

                // Acumulados mensais
                decimal totalConsumidoAcumL = GetTotalOilConsumptionMes(date, isPreview);
                decimal totalAcumMesMwh = GetTotalAcumMesKwh(date, isPreview) / 1000m;
                decimal slocAcum = totalAcumMesMwh > 0.001m ? totalConsumidoAcumL / totalAcumMesMwh : 0m;
                decimal totalConsumidoAcumKg = totalConsumidoAcumL * 0.9m; // Aproximação Kg

                var dto = GetOrCreateGeral(date, isPreview);
                // Regra Global: Valores null = 0 (não deve haver null no snapshot)
                dto.LubNovoFinal         = lubNovof ?? 0m;
                dto.LubNovoInicial       = lubNovoi ?? 0m;
                dto.LubNovoConsumo       = lubNovoCons;
                dto.TotalLubConsumidoKg  = totalConsumidoAcumKg; // Bloco 3: Acumulado mensal em Kg
                dto.TotalLubSloc         = slocAcum;           // Bloco 3: Média SLOC acumulada
                dto.CorpLubConsumoDia    = totalConsumidoL;    // Resumo: Diário
                dto.CorpLubSloc          = slocDia;           // Resumo: Diário L/MWh
                dto.CorpLubConsumoAcum   = totalConsumidoAcumL;
                _snapshotRepo.UpsertGeral(dto);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoSnapshotService] HydrateOilStock error: {ex.Message}");
            }
        }

        // ─────────────────────────────────────────────────────────────
        // OUTROS — Seção 4
        // ─────────────────────────────────────────────────────────────

        private void HydrateOthers(DateTime date, bool isPreview)
        {
            try
            {
                var dto = GetOrCreateGeral(date, isPreview);

                // Osmose - Regra Global: null = 0
                var osmoseFinal = GetTagValueAny(date, "TRATAMENTO_DE_AGUA_OSMOSE_M3", "WATER_TREATAMENT_CONTAINER_FLOWMETER_WATER") ?? 0m;
                var osmoseInicial = GetTagValueAny(date.AddDays(-1), "TRATAMENTO_DE_AGUA_OSMOSE_M3", "WATER_TREATAMENT_CONTAINER_FLOWMETER_WATER") ?? 0m;
                dto.OsmoseFinal   = osmoseFinal;
                dto.OsmoseInicial = osmoseInicial;
                dto.OsmoseConsumo = Math.Max(0m, osmoseFinal - osmoseInicial);
                dto.OsmoseAcumMes = CalcAcumMesAny(date, new[] { "TRATAMENTO_DE_AGUA_OSMOSE_M3", "WATER_TREATAMENT_CONTAINER_FLOWMETER_WATER" });

                // Borra - Regra Global: null = 0
                var borraFinal = GetTagValueAny(date, "TANQUE_DE_BORRA_M3", "BORRA_ACUM") ?? 0m;
                var borraInicial = GetTagValueAny(date.AddDays(-1), "TANQUE_DE_BORRA_M3", "BORRA_ACUM") ?? 0m;
                dto.BorraFinal   = borraFinal;
                dto.BorraInicial = borraInicial;
                dto.BorraConsumo = Math.Max(0m, borraFinal - borraInicial);
                dto.BorraAcumMes = CalcAcumMesAny(date, new[] { "TANQUE_DE_BORRA_M3", "BORRA_ACUM" });

                // Óleo Usado - Regra Global: null = 0
                var oleoUsadoFinal = GetTagValueAny(date, "TANQUE_DE_OLEO_USADO_M3", "OLEO_USADO_ACUM") ?? 0m;
                var oleoUsadoInicial = GetTagValueAny(date.AddDays(-1), "TANQUE_DE_OLEO_USADO_M3", "OLEO_USADO_ACUM") ?? 0m;
                dto.OleoUsadoFinal   = oleoUsadoFinal;
                dto.OleoUsadoInicial = oleoUsadoInicial;
                dto.OleoUsadoConsumo = Math.Max(0m, oleoUsadoFinal - oleoUsadoInicial);
                dto.OleoUsadoAcumMes = CalcAcumMesAny(date, new[] { "TANQUE_DE_OLEO_USADO_M3", "OLEO_USADO_ACUM" });

                // Segurança (Lido da tabela de histórico diário populada pelo SafetyService no fechamento) - Regra Global: null = 0
                dto.SegDiasAmb  = GetSegurancaDias(date, "seg_dias_amb") ?? 0;
                dto.SegDiasCom  = GetSegurancaDias(date, "seg_dias_com") ?? 0;
                dto.SegAcidSem  = GetSegurancaDias(date, "seg_acid_sem") ?? 0;
                dto.SegAcidCom  = GetSegurancaDias(date, "seg_acid_com") ?? 0;

                _snapshotRepo.UpsertGeral(dto);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoSnapshotService] HydrateOthers error: {ex.Message}");
            }
        }

        // ─────────────────────────────────────────────────────────────
        // SEPARADORAS — Seção 3.4 (SEP-01 a SEP-20)
        // ─────────────────────────────────────────────────────────────

        private void HydrateSeparators(DateTime date, bool isPreview)
        {
            try
            {
                for (int i = 1; i <= 20; i++)
                {
                    // Tenta encontrar a tag de horímetro do separador
                    // Padrao: SEPARADOR_LUB_01, SEPARADOR_LUB_1, etc.
                    string tag = $"SEPARADOR_LUB_{i:D2}";
                    decimal? horimAtualRaw = GetTagValue(date, tag);
                    
                    // Fallback para sem padding se nao encontrar
                    if (!horimAtualRaw.HasValue)
                    {
                        tag = $"SEPARADOR_LUB_{i}";
                        horimAtualRaw = GetTagValue(date, tag);
                    }

                    decimal horimAtual = horimAtualRaw ?? 0m;
                    decimal horimOntem = GetTagValue(date.AddDays(-1), tag) ?? 0m;
                    // Horas do mês = leitura hoje - (leitura de último dia do mês anterior ?? 0)
                    decimal horimMesAntFim = GetLastTagValueOfPreviousMonth(date, tag) ?? 0m;

                    decimal dia = Math.Max(0m, horimAtual - horimOntem);
                    decimal mes = Math.Max(0m, horimAtual - horimMesAntFim);

                    _snapshotRepo.UpsertSeparador(date, isPreview, new RdoSnapshotSeparadorDto
                    {
                        SepNumero = i,
                        Horimetro = horimAtual,  // Regra Global: null = 0
                        HorasDia  = dia,
                        HorasMes  = mes
                    });
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoSnapshotService] HydrateSeparators error: {ex.Message}");
            }
        }

        // ─────────────────────────────────────────────────────────────
        // STATUS DAS UGs
        // ─────────────────────────────────────────────────────────────

        private void HydrateStatusUgs(DateTime date, bool isPreview)
        {
            try
            {
                // Busca status/motivo/previsão das UGs a partir da tabela de readings
                var dt = _db.ExecuteQuery(@"
                    SELECT gr.generator_number, gr.status, gr.descricao_indisponibilidade, gr.previsao_retorno
                    FROM GeneratorReadings gr
                    JOIN MidnightReadingSessions s ON s.id = gr.session_id
                    WHERE DATE(s.reading_date) = @date
                    ORDER BY gr.generator_number",
                    ("@date", date.Date.ToString("yyyy-MM-dd")));

                foreach (DataRow row in dt.Rows)
                {
                    int ugNum = Convert.ToInt32(row["generator_number"]);
                    string status = row["status"]?.ToString() ?? "";
                    string motivo = row["descricao_indisponibilidade"]?.ToString() ?? "";
                    string previsao = row["previsao_retorno"]?.ToString() ?? "";

                    string cor = DetermineStatusColor(status);

                    _snapshotRepo.UpsertStatusUg(date, isPreview, new RdoSnapshotStatusUgDto
                    {
                        UgNumero      = ugNum,
                        StatusCor     = cor,
                        StatusTexto   = status,
                        Motivo        = motivo,
                        PrevisaoRetorno = previsao
                    });
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoSnapshotService] HydrateStatusUgs error: {ex.Message}");
            }
        }

        // ─────────────────────────────────────────────────────────────
        // HELPERS PRIVADOS
        // ─────────────────────────────────────────────────────────────

        /// <summary>Retorna ou cria um DTO para a data (sem persistir ainda).</summary>
        private RdoSnapshotGeralDto GetOrCreateGeral(DateTime date, bool isPreview)
        {
            return _snapshotRepo.GetGeralForDate(date, isPreview) ?? new RdoSnapshotGeralDto
            {
                DataOperacional = date.Date,
                IsPreview = isPreview
            };
        }

        /// <summary>Lê um valor de tag de meia-noite para uma data.</summary>
        private decimal? GetTagValue(DateTime date, string tagName)
        {
            try
            {
                var tagNameNorm = tagName.ToUpperInvariant()
                    .Replace(" ", "_").Replace(".", "_").Replace(",", "_");

                var result = _db.ExecuteScalar(@"
                    SELECT mrv.reading_value
                    FROM MidnightReadingValues mrv
                    JOIN MidnightReadingSessions s ON s.id = mrv.session_id
                    WHERE DATE(s.reading_date) = @date
                      AND UPPER(REPLACE(REPLACE(REPLACE(mrv.tag_name,' ','_'),'.','_'),',','_')) = @tag
                    ORDER BY mrv.id DESC
                    LIMIT 1",
                    ("@date", date.Date.ToString("yyyy-MM-dd")),
                    ("@tag",  tagNameNorm));

                return ParseDbDecimal(result);
            }
            catch { return null; }
        }

        /// <summary>
        /// Converte valores numéricos vindos do SQLite sem inflar escala por cultura.
        /// </summary>
        private static decimal? ParseDbDecimal(object? dbValue)
        {
            if (dbValue == null || dbValue == DBNull.Value)
                return null;

            try
            {
                return dbValue switch
                {
                    decimal d => d,
                    double d => Convert.ToDecimal(d),
                    float f => Convert.ToDecimal(f),
                    long l => l,
                    int i => i,
                    short s => s,
                    byte b => b,
                    string str => ParseFlexibleDecimal(str),
                    _ => ParseFlexibleDecimal(Convert.ToString(dbValue, CultureInfo.InvariantCulture) ?? string.Empty)
                };
            }
            catch
            {
                return null;
            }
        }

        private static decimal? ParseFlexibleDecimal(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return null;

            var text = input.Trim();

            // Se possui os dois separadores, o último define o decimal.
            int comma = text.LastIndexOf(',');
            int dot = text.LastIndexOf('.');
            if (comma >= 0 && dot >= 0)
            {
                if (comma > dot)
                {
                    // 12.345,67 -> 12345.67
                    text = text.Replace(".", string.Empty).Replace(",", ".");
                }
                else
                {
                    // 12,345.67 -> 12345.67
                    text = text.Replace(",", string.Empty);
                }
            }
            else if (comma >= 0)
            {
                // 12345,67 -> 12345.67
                text = text.Replace(",", ".");
            }

            if (decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var normalized))
                return normalized;

            if (decimal.TryParse(input, NumberStyles.Any, CultureInfo.GetCultureInfo("pt-BR"), out var ptbr))
                return ptbr;

            if (decimal.TryParse(input, NumberStyles.Any, CultureInfo.InvariantCulture, out var inv))
                return inv;

            return null;
        }

        /// <summary>
        /// Tenta ler valor de uma tag tentando múltiplos aliases (fallback sequence).
        /// </summary>
        private decimal? GetTagValueAny(DateTime date, params string[] tagNames)
        {
            foreach (var tagName in tagNames)
            {
                if (string.IsNullOrWhiteSpace(tagName))
                    continue;

                var value = GetTagValue(date, tagName);
                if (value.HasValue)
                    return value;
            }
            return null;
        }

        /// <summary>Calcula delta Hoje-Ontem para uma tag acumulada.</summary>
        private decimal CalcDelta(DateTime date, string tag)
        {
            decimal? hoje   = GetTagValue(date, tag);
            decimal? ontem  = GetTagValue(date.AddDays(-1), tag);
            if (!hoje.HasValue) return 0m;
            return Math.Max(0m, hoje.Value - (ontem ?? 0m));
        }

        /// <summary>Calcula acumulado mês (hoje - primeiro dia do mês) para uma tag acumulada.</summary>
        private decimal CalcAcumMes(DateTime date, string tag)
        {
            decimal? hoje   = GetTagValue(date, tag);
            // Acumulado mês = leitura atual - leitura do último dia do mês anterior (baseline zero se não houver)
            decimal? mesAnteriorFim = GetLastTagValueOfPreviousMonth(date, tag);
            if (!hoje.HasValue) return 0m;
            return Math.Max(0m, hoje.Value - (mesAnteriorFim ?? 0m));
        }

        private decimal CalcAcumMesAny(DateTime date, string[] tags)
        {
            var hoje = GetTagValueAny(date, tags);
            // Acumulado mês = leitura atual - leitura do último dia do mês anterior (baseline zero se não houver)
            var mesAnteriorFim = GetLastTagValueOfPreviousMonthAny(date, tags);
            if (!hoje.HasValue) return 0m;
            return Math.Max(0m, hoje.Value - (mesAnteriorFim ?? 0m));
        }

        /// <summary>Busca leitura do primeiro dia do mês para uma tag.</summary>
        private decimal? GetFirstTagValueOfMonth(DateTime date, string tagName)
        {
            try
            {
                var tagNameNorm = tagName.ToUpperInvariant()
                    .Replace(" ", "_").Replace(".", "_").Replace(",", "_");
                var mesIni = new DateTime(date.Year, date.Month, 1).ToString("yyyy-MM-dd");
                var result = _db.ExecuteScalar(@"
                    SELECT mrv.reading_value
                    FROM MidnightReadingValues mrv
                    JOIN MidnightReadingSessions s ON s.id = mrv.session_id
                    WHERE DATE(s.reading_date) >= @mesIni
                      AND DATE(s.reading_date) <= @date
                      AND UPPER(REPLACE(REPLACE(REPLACE(mrv.tag_name,' ','_'),'.','_'),',','_')) = @tag
                    ORDER BY DATE(s.reading_date) ASC
                    LIMIT 1",
                    ("@mesIni", mesIni),
                    ("@date",   date.Date.ToString("yyyy-MM-dd")),
                    ("@tag",    tagNameNorm));
                return ParseDbDecimal(result);
            }
            catch { return null; }
        }

        /// <summary>Busca última leitura do mês anterior (para calcular acumulado mês corretamente).</summary>
        private decimal? GetLastTagValueOfPreviousMonth(DateTime date, string tagName)
        {
            try
            {
                var tagNameNorm = tagName.ToUpperInvariant()
                    .Replace(" ", "_").Replace(".", "_").Replace(",", "_");
                // Penúltimo dia do mês é dia 0 do mês atual
                var lastDayPreviousMonth = new DateTime(date.Year, date.Month, 1).AddDays(-1).ToString("yyyy-MM-dd");
                var result = _db.ExecuteScalar(@"
                    SELECT mrv.reading_value
                    FROM MidnightReadingValues mrv
                    JOIN MidnightReadingSessions s ON s.id = mrv.session_id
                    WHERE DATE(s.reading_date) = @lastDay
                      AND UPPER(REPLACE(REPLACE(REPLACE(mrv.tag_name,' ','_'),'.','_'),',','_')) = @tag
                    LIMIT 1",
                    ("@lastDay", lastDayPreviousMonth),
                    ("@tag",     tagNameNorm));
                return ParseDbDecimal(result);
            }
            catch { return null; }
        }

        private decimal? GetFirstTagValueOfMonthAny(DateTime date, string[] tagNames)
        {
            foreach (var tagName in tagNames)
            {
                if (string.IsNullOrWhiteSpace(tagName))
                    continue;

                var value = GetFirstTagValueOfMonth(date, tagName);
                if (value.HasValue)
                    return value;
            }
            return null;
        }

        private decimal? GetLastTagValueOfPreviousMonthAny(DateTime date, string[] tagNames)
        {
            foreach (var tagName in tagNames)
            {
                if (string.IsNullOrWhiteSpace(tagName))
                    continue;

                var value = GetLastTagValueOfPreviousMonth(date, tagName);
                if (value.HasValue)
                    return value;
            }
            return null;
        }

        /// <summary>Total de geração kWh do dia (soma de todas UGs pré-calculadas).</summary>
        private decimal GetTotalGeracaoKwh(DateTime date, bool isPreview)
        {
            try
            {
                var result = _db.ExecuteScalar(@"
                    SELECT COALESCE(SUM(kwh_delta_dia), 0)
                    FROM rdo_pre_calculated_daily
                    WHERE data_operacional = @date AND is_preview = @preview",
                    ("@date",    date.Date.ToString("yyyy-MM-dd")),
                    ("@preview", isPreview ? 1 : 0));
                return ParseDbDecimal(result) ?? 0m;
            }
            catch { return 0m; }
        }

        /// <summary>Total WOIS cumul do dia (soma de WOIS de todos os motores) — para cálculo de SFOC geral.</summary>
        private decimal GetTotalWoisCumulForDay(DateTime date, bool isPreview)
        {
            try
            {
                var result = _db.ExecuteScalar(@"
                    SELECT COALESCE(SUM(wois_sum_dia), 0)
                    FROM rdo_fuel_flux_per_generator
                    WHERE data_operacional = @date AND is_preview = @preview",
                    ("@date",    date.Date.ToString("yyyy-MM-dd")),
                    ("@preview", isPreview ? 1 : 0));
                return ParseDbDecimal(result) ?? 0m;
            }
            catch { return 0m; }
        }

        private decimal GetAverageSfocDia(DateTime date, bool isPreview)
        {
            try
            {
                var result = _db.ExecuteScalar(@"
                    SELECT COALESCE(AVG(sfoc_dia), 0)
                    FROM rdo_fuel_flux_per_generator
                    WHERE data_operacional = @date
                      AND is_preview = @preview
                      AND sfoc_dia > 0
                      AND sfoc_dia < 10000",
                    ("@date", date.Date.ToString("yyyy-MM-dd")),
                    ("@preview", isPreview ? 1 : 0));

                return ParseDbDecimal(result) ?? 0m;
            }
            catch { return 0m; }
        }

        /// <summary>Acumulado de geração kWh no mês (soma acum_mes de todas UGs).</summary>
        private decimal GetTotalAcumMesKwh(DateTime date, bool isPreview)
        {
            try
            {
                var result = _db.ExecuteQuery(@"
                    SELECT
                        COALESCE(SUM(kwh_acum_mes), 0) AS total_acum_mes,
                        COALESCE(SUM(kwh_delta_dia), 0) AS total_dia,
                        COUNT(*) AS total_ugs
                    FROM rdo_pre_calculated_daily
                    WHERE data_operacional = @date AND is_preview = @preview",
                    ("@date",    date.Date.ToString("yyyy-MM-dd")),
                    ("@preview", isPreview ? 1 : 0));

                if (result.Rows.Count == 0)
                {
                    return 0m;
                }

                decimal totalAcumMes = ParseDbDecimal(result.Rows[0]["total_acum_mes"]) ?? 0m;

                decimal totalDia = ParseDbDecimal(result.Rows[0]["total_dia"]) ?? 0m;

                long totalUgs = result.Rows[0]["total_ugs"] != DBNull.Value
                    ? Convert.ToInt64(result.Rows[0]["total_ugs"])
                    : 0;

                // Cenário comum no 1º dia com dados do mês/sistema:
                // kwh_acum_mes pode vir zerado para todas as UGs, mas kwh_delta_dia já contém geração válida.
                // Nesse caso, o acumulado do mês deve iniciar com o valor do próprio dia.
                if (totalUgs > 0 && totalAcumMes <= 0m && totalDia > 0m)
                {
                    return totalDia;
                }

                return totalAcumMes;
            }
            catch { return 0m; }
        }

        /// <summary>Soma de consumo de óleo lubrificante do dia de todas as UGs.</summary>
        private decimal GetTotalOilConsumptionDia(DateTime date, bool isPreview)
        {
            try
            {
                var result = _db.ExecuteScalar(@"
                    SELECT COALESCE(SUM(consumo_litros_dia), 0)
                    FROM rdo_oil_consumption_per_generator
                    WHERE data_operacional = @date AND is_preview = @preview",
                    ("@date",    date.Date.ToString("yyyy-MM-dd")),
                    ("@preview", isPreview ? 1 : 0));
                return ParseDbDecimal(result) ?? 0m;
            }
            catch { return 0m; }
        }

        /// <summary>Soma acumulada no mês de consumo de óleo.</summary>
        private decimal GetTotalOilConsumptionMes(DateTime date, bool isPreview)
        {
            try
            {
                var result = _db.ExecuteScalar(@"
                    SELECT COALESCE(SUM(completado_litros_mes), 0)
                    FROM rdo_oil_consumption_per_generator
                    WHERE data_operacional = @date AND is_preview = @preview",
                    ("@date",    date.Date.ToString("yyyy-MM-dd")),
                    ("@preview", isPreview ? 1 : 0));
                return ParseDbDecimal(result) ?? 0m;
            }
            catch { return 0m; }
        }

        /// <summary>Quantidade de UGs considerada para a fórmula de autonomia.</summary>
        private int GetTotalGeneratorCountForDay(DateTime date, bool isPreview)
        {
            try
            {
                var result = _db.ExecuteScalar(@"
                    SELECT COUNT(DISTINCT ug_numero)
                    FROM rdo_pre_calculated_daily
                    WHERE data_operacional = @date AND is_preview = @preview",
                    ("@date", date.Date.ToString("yyyy-MM-dd")),
                    ("@preview", isPreview ? 1 : 0));

                var count = Convert.ToInt32(result ?? 0);
                return count > 0 ? count : 20;
            }
            catch
            {
                return 20;
            }
        }

        /// <summary>Conta abastecimentos de um tipo de combustível no dia.</summary>
        private decimal? GetAbastecimentoCount(DateTime date, string tipoCombustivel)
        {
            try
            {
                var tableExists = Convert.ToInt32(_db.ExecuteScalar(
                    "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='recebimento_combustivel'") ?? 0) > 0;

                if (!tableExists)
                    return null;

                var result = _db.ExecuteScalar(@"
                    SELECT COUNT(*)
                    FROM recebimento_combustivel
                    WHERE DATE(data_operacional) = @date
                      AND UPPER(tipo_combustivel) = @tipo",
                    ("@date", date.Date.ToString("yyyy-MM-dd")),
                    ("@tipo", tipoCombustivel.ToUpperInvariant()));
                var count = Convert.ToInt32(result ?? 0);
                return count > 0 ? (decimal?)count : null;
            }
            catch { return null; }
        }

        /// <summary>Dias sem acidente de uma categoria (busca da tabela de segurança).</summary>
        private int? GetSegurancaDias(DateTime date, string campo)
        {
            try
            {
                var result = _db.ExecuteScalar($@"
                    SELECT {campo}
                    FROM seguranca_operacional
                    WHERE DATE(data_operacional) = @date
                    LIMIT 1",
                    ("@date", date.Date.ToString("yyyy-MM-dd")));
                if (result == null || result == DBNull.Value) return null;
                return Convert.ToInt32(result);
            }
            catch { return null; }
        }

        private static string DetermineStatusColor(string status)
        {
            if (string.IsNullOrWhiteSpace(status)) return "Gray";
            var s = status.ToUpperInvariant();
            if (s.Contains("OPERAD") || s.Contains("NORMAL") || s.Contains("DISPONÍVEL")) return "Green";
            if (s.Contains("MANUT") || s.Contains("PARAD")) return "Red";
            if (s.Contains("RESERVA") || s.Contains("STANDBY")) return "Yellow";
            return "Gray";
        }
    }
}
