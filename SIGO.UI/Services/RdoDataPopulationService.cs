using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Globalization;
using SIGO.Core.Models.Dtos;
using SIGO.Core.Services;
using SIGO.Data;
using SIGO.Data.Repositories;
using SIGO.Core.Models;
using SIGO.Core.Helpers;

namespace SIGO.UI.Services
{
    /// <summary>
    /// RdoDataPopulationService: Orquestra a população do RdoDto a partir do banco de dados.
    /// Bridge entre os repositórios de dados (BD) e a lógica de cálculo/renderização.
    /// Implementa IRdoPopulationService para injeção de dependências.
    /// 
    /// Pipeline:
    /// 1. Recebe data operacional
    /// 2. Busca sessionId da data
    /// 3. Chama repositórios para trazer dados brutos
    /// 4. Transforma dados em RdoDto
    /// 5. Retorna RdoDto preenchido (pronto para cálculos)
    /// </summary>
    public class RdoDataPopulationService : IRdoPopulationService
    {
        private readonly GeneratorReadingRepository _generatorRepo;
        private readonly MidnightReadingRepository _midnightRepo;
        private readonly ReadingsGateway _readingsGateway;
        private readonly LiquidEnergyRepository _energyRepo;
        private readonly FuelRepository _fuelRepo;
        private readonly OilRepository _oilRepo;
        private readonly RepOleoRepository _repOleoRepo;
        private readonly CalculationService _calculationService;
        private readonly RdoPreCalculatedRepository _preCalculatedRepo;
        private readonly RdoSnapshotRepository _snapshotRepo;
        private readonly DatabaseManager _dbManager;
        private const bool UsePreCalculatedOnly = true;

        public RdoDataPopulationService(
            GeneratorReadingRepository generatorRepo,
            MidnightReadingRepository midnightRepo,
            LiquidEnergyRepository energyRepo,
            FuelRepository fuelRepo,
            OilRepository oilRepo,
            RepOleoRepository repOleoRepo,
            CalculationService calculationService,
            DatabaseManager? dbManagerOverride = null)
        {
            _generatorRepo = generatorRepo;
            _midnightRepo = midnightRepo;
            var dbManager = dbManagerOverride ?? Application.Current?.Properties["DatabaseManager"] as DatabaseManager;
            if (dbManager == null)
            {
                throw new InvalidOperationException("DatabaseManager não inicializado");
            }
            _dbManager = dbManager;
            _readingsGateway = new ReadingsGateway(
                midnightRepo,
                new ReposicaoOleoLubRepository(_dbManager),
                new ReposicaoOleoLubDiaRepository(_dbManager));
            _energyRepo = energyRepo;
            _fuelRepo = fuelRepo;
            _oilRepo = oilRepo;
            _repOleoRepo = repOleoRepo;
            _calculationService = calculationService;
            _preCalculatedRepo = new RdoPreCalculatedRepository(_dbManager);
            _snapshotRepo = new RdoSnapshotRepository(_dbManager);
        }

        public bool IsPreviewDate(DateTime operationalDate)
        {
            try
            {
                var session = _midnightRepo.GetSession(operationalDate);
                return !session.sessionId.HasValue || !session.isCompleted;
            }
            catch
            {
                return true;
            }
        }

        /// <summary>
        /// Popula RdoDto com dados do banco para uma data específica
        /// </summary>
        public async Task<RdoDto> PopulateFromDatabaseAsync(DateTime operationalDate, Action<double, string>? onProgress = null)
        {
            var swTotal = System.Diagnostics.Stopwatch.StartNew();
            var rdo = new RdoDto
            {
                DataOperacional = operationalDate
            };

            try
            {
                System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] ===== INICIANDO POPULAÇÃO DO RDO =====");
                System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] Data Operacional: {operationalDate:dd/MM/yyyy}");

                // Etapa 1: Garantir que sessão existe para a data
                var swSession = System.Diagnostics.Stopwatch.StartNew();
                var (sessionId, _) = _midnightRepo.EnsureSession(operationalDate);
                swSession.Stop();
                System.Diagnostics.Debug.WriteLine($"[PERF] EnsureSession: {swSession.ElapsedMilliseconds}ms");
                System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] Session ID: {sessionId}");

                bool isPreview = IsPreviewDate(operationalDate);
                onProgress?.Invoke(0.02, "Verificando dados pré-calculados...");
                
                var swPrecalc = System.Diagnostics.Stopwatch.StartNew();
                bool precalcHit = false;

                if (TryPopulateFromPreCalculated(rdo, operationalDate, isPreview, onProgress))
                {
                    precalcHit = true;
                    swPrecalc.Stop();
                    System.Diagnostics.Debug.WriteLine($"[PERF] TryPopulateFromPreCalculated: {swPrecalc.ElapsedMilliseconds}ms");
                    System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] PRECALC_HIT para {operationalDate:dd/MM/yyyy} (preview={isPreview}).");
                }
                else
                {
                    swPrecalc.Stop();
                    System.Diagnostics.Debug.WriteLine($"[PERF] TryPopulateFromPreCalculated (MISS): {swPrecalc.ElapsedMilliseconds}ms");
                    System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] PRECALC_MISS para {operationalDate:dd/MM/yyyy} (preview={isPreview}).");

                    if (isPreview)
                    {
                        onProgress?.Invoke(0.04, "Preparando pré-cálculo para preview...");
                        var swHydrate = System.Diagnostics.Stopwatch.StartNew();
                        if (TryHydratePreviewPreCalculated(operationalDate, sessionId, onProgress) &&
                            TryPopulateFromPreCalculated(rdo, operationalDate, true, onProgress))
                        {
                            precalcHit = true;
                            swHydrate.Stop();
                            System.Diagnostics.Debug.WriteLine($"[PERF] TryHydratePreviewPreCalculated: {swHydrate.ElapsedMilliseconds}ms");
                            System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] PRECALC_HIT após hidratação preview para {operationalDate:dd/MM/yyyy}.");
                        }
                        else
                        {
                            swHydrate.Stop();
                            System.Diagnostics.Debug.WriteLine($"[PERF] TryHydratePreviewPreCalculated (falhou): {swHydrate.ElapsedMilliseconds}ms");
                        }
                    }

                    if (UsePreCalculatedOnly && !isPreview && !precalcHit)
                    {
                        System.Diagnostics.Debug.WriteLine(
                            "[RdoDataPopulationService] PRECALC_MISS consolidado: seguindo com fallback legado (sem lançar exceção).");
                    }
                }

                // Etapa 2: Buscar Dados Brutos
                var swReadings = System.Diagnostics.Stopwatch.StartNew();
                var midnightReadings = _midnightRepo.GetReadingsForSession(sessionId) ?? new List<MidnightReadingValue>();
                var generatorReadings = _generatorRepo.GetReadingsForSession(sessionId) ?? new List<GeneratorReading>();
                swReadings.Stop();
                System.Diagnostics.Debug.WriteLine($"[PERF] Buscar Dados Brutos: {swReadings.ElapsedMilliseconds}ms");

                // DIAGNOSTIC LOG: DUMP TAGS
                if (midnightReadings.Count > 0)
                {
                    System.Diagnostics.Debug.WriteLine($"[Diagnostic] Total Tags Loaded: {midnightReadings.Count}");
                    var tags = midnightReadings.Select(m => m.TagName).Distinct().OrderBy(t => t).ToList();
                    foreach (var tag in tags)
                        System.Diagnostics.Debug.WriteLine($"[Diagnostic] Tag: {tag}");
                }

                // Etapa 3: Buscar Dados Históricos (Dia Anterior e Fim Mês Anterior) para Cálculos Delta
                // Se um dia NÃO existe no BD, retorna null (não tenta buscar dias anteriores)
                // Isso é importante para manter o cálculo deltaCorreto (Hoje - Ontem = X - null = "-")
                var prevReadings = new Dictionary<int, GeneratorReading>();
                var lastMonthReadings = new Dictionary<int, GeneratorReading>();

                if (generatorReadings.Count > 0)
                {
                    foreach (var gen in generatorReadings)
                    {
                        // Busca EXATAMENTE o dia anterior. Se não existe, fica null
                        var prev = _generatorRepo.GetReadingByDate(gen.GeneratorNumber, operationalDate.AddDays(-1));
                        if (prev != null) prevReadings[gen.GeneratorNumber] = prev;

                        var lastMonth = _generatorRepo.GetLastMonthEndReading(gen.GeneratorNumber, operationalDate);
                        if (lastMonth != null) lastMonthReadings[gen.GeneratorNumber] = lastMonth;
                    }
                }

                // Etapa 3.1: Buscar Dados de Tags Históricos
                // Se um dia NÃO existe no BD, retorna vazio (não tenta buscar dias anteriores)
                var prevTags = _readingsGateway.GetPreviousDayReadings(operationalDate)
                    ?? new Dictionary<string, (double? num, string txt)>();
                var lastMonthTags = _readingsGateway.GetMonthReferenceReadings(operationalDate)
                    ?? new Dictionary<string, double?>();

                // Etapa 4: Popular Seções em PARALELO (independentes entre si) para acelerar
                // Cada seção escreve em propriedades diferentes do RDO
                onProgress?.Invoke(0.05, "Populando seções do RDO...");
                
                var tasks = new List<Task>();

                if (!precalcHit)
                {
                    var energyTask = Task.Run(async () =>
                    {
                        onProgress?.Invoke(0.08, "Seção Energia em andamento...");
                        await PopulateEnergySection(rdo, generatorReadings, prevReadings, lastMonthReadings, midnightReadings, prevTags, lastMonthTags, operationalDate);
                    });
                    tasks.Add(energyTask);
                    
                    var fuelTask = Task.Run(async () =>
                    {
                        onProgress?.Invoke(0.12, "Seção Combustível em andamento...");
                        await PopulateFuelSection(rdo, generatorReadings, prevReadings, lastMonthReadings, midnightReadings, prevTags, lastMonthTags, operationalDate);
                    });
                    tasks.Add(fuelTask);
                    
                    var oilTask = Task.Run(async () =>
                    {
                        onProgress?.Invoke(0.20, "Seção Óleo em andamento...");
                        await PopulateOilSection(rdo, generatorReadings, prevReadings, lastMonthReadings, midnightReadings, prevTags, operationalDate, sessionId);
                    });
                    tasks.Add(oilTask);
                    
                    var oilCorporativoTask = Task.Run(async () =>
                    {
                        onProgress?.Invoke(0.30, "Consumo corporativo em andamento...");
                        await PopulateOilConsumptionCorporativoAsync(rdo, operationalDate);
                    });
                    tasks.Add(oilCorporativoTask);
                    
                    var washingTask = Task.Run(() =>
                    {
                        onProgress?.Invoke(0.40, "Seção Lavagem em andamento...");
                        PopulateWashingSection(rdo, generatorReadings);
                    });
                    tasks.Add(washingTask);
                    
                    var substationTask = Task.Run(() =>
                    {
                        onProgress?.Invoke(0.15, "Seção Subestação em andamento...");
                        PopulateSubstationSection(rdo, midnightReadings, prevTags, lastMonthTags, operationalDate);
                    });
                    tasks.Add(substationTask);

                    var receiptTask = Task.Run(async () =>
                    {
                        onProgress?.Invoke(0.16, "Seção Recibos em andamento...");
                        await PopulateReceiptSection(rdo, midnightReadings, prevTags, lastMonthTags, operationalDate);
                    });
                    tasks.Add(receiptTask);
                    
                    var separatorsTask = Task.Run(async () =>
                    {
                        onProgress?.Invoke(0.50, "Seção Separadores em andamento...");
                        await PopulateSeparatorsSection(rdo, midnightReadings, lastMonthTags);
                    });
                    tasks.Add(separatorsTask);
                    
                    var otherTask = Task.Run(async () =>
                    {
                        onProgress?.Invoke(0.60, "Seção Outras Informações e Segurança em andamento...");
                        await PopulateOtherSection(rdo, midnightReadings, prevTags, lastMonthTags, operationalDate);
                    });
                    tasks.Add(otherTask);
                }

                // Aguardar todas as seções em paralelo (as sempre necessárias + pré-calculadas se miss)
                var swParallel = System.Diagnostics.Stopwatch.StartNew();
                await Task.WhenAll(tasks);
                swParallel.Stop();
                System.Diagnostics.Debug.WriteLine($"[PERF] Seções paralelas: {swParallel.ElapsedMilliseconds}ms (PrecalcHit={precalcHit})");
                onProgress?.Invoke(0.75, "Consolidando dados das seções...");

                ApplyResidueControlsToRdo(rdo, operationalDate);

                // ETAPA FINAL: "Aplainar" dados de UGs para propriedades individuais (para placeholders do HTML)
                var swFlatten = System.Diagnostics.Stopwatch.StartNew();
                onProgress?.Invoke(0.95, "Estruturando dados finais...");
                FlattenUgsToProperties(rdo);
                swFlatten.Stop();
                System.Diagnostics.Debug.WriteLine($"[PERF] FlattenUgsToProperties: {swFlatten.ElapsedMilliseconds}ms");
                
                onProgress?.Invoke(1.0, "Dados estruturados");
                swTotal.Stop();
                System.Diagnostics.Debug.WriteLine($"[PERF] PopulateFromDatabaseAsync TOTAL: {swTotal.ElapsedMilliseconds}ms (legacy path)");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Erro ao popular RdoDto: {ex.Message}");
            }

            return rdo;
        }

        private bool TryPopulateFromPreCalculated(RdoDto rdo, DateTime operationalDate, bool isPreview, Action<double, string>? onProgress)
        {
            if (!_preCalculatedRepo.HasPreCalculatedTable())
            {
                return false;
            }

            var preCalcRows = _preCalculatedRepo.GetForDate(operationalDate, isPreview);
            if (preCalcRows == null || preCalcRows.Count == 0)
            {
                return false;
            }

            var ptBr = new CultureInfo("pt-BR");
            onProgress?.Invoke(0.10, "Carregando dados pré-calculados...");

            // Tentar carregar dados refinados por UG (Fase 2)
            // Se não existir, tenta legacy
            var fuelFluxByUg = _preCalculatedRepo
                .GetFuelFluxPerGeneratorForDate(operationalDate, isPreview)
                .ToDictionary(x => x.UgNumero, x => x);

            var oilConsumptionByUg = _preCalculatedRepo
                .GetOilConsumptionPerGeneratorForDate(operationalDate, isPreview)
                .ToDictionary(x => x.UgNumero, x => x);

            // Fallback consolidado -> preview:
            // quando o consolidado vier zerado/incompleto, reutiliza os dados já corretos da preview do mesmo dia.
            if (!isPreview)
            {
                bool fuelFluxSemDados = fuelFluxByUg.Count == 0 || fuelFluxByUg.Values.All(v =>
                    (v.SfocDia ?? 0m) <= 0m &&
                    (v.SfocAcumMes ?? 0m) <= 0m &&
                    (v.WoisSumDia ?? 0m) <= 0m &&
                    (v.CombustivelAcumMesKg ?? 0m) <= 0m);

                if (fuelFluxSemDados)
                {
                    var previewFuelFlux = _preCalculatedRepo.GetFuelFluxPerGeneratorForDate(operationalDate, true);
                    if (previewFuelFlux != null && previewFuelFlux.Count > 0)
                    {
                        fuelFluxByUg = previewFuelFlux.ToDictionary(x => x.UgNumero, x => x);
                        System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] Fallback fuel flux consolidado->preview aplicado para {operationalDate:dd/MM/yyyy}.");
                    }
                }

                bool oilConsSemDados = oilConsumptionByUg.Count == 0 || oilConsumptionByUg.Values.All(v =>
                    (v.RelacaoLKw ?? 0m) <= 0m &&
                    (v.CompletadoLitrosMes ?? 0m) <= 0m &&
                    (v.SlocDia ?? 0m) <= 0m &&
                    (v.ConsumoLitrosDia ?? 0m) <= 0m);

                if (oilConsSemDados)
                {
                    var previewOilCons = _preCalculatedRepo.GetOilConsumptionPerGeneratorForDate(operationalDate, true);
                    if (previewOilCons != null && previewOilCons.Count > 0)
                    {
                        oilConsumptionByUg = previewOilCons.ToDictionary(x => x.UgNumero, x => x);
                        System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] Fallback oil consumption consolidado->preview aplicado para {operationalDate:dd/MM/yyyy}.");
                    }
                }
            }

            // Fallback para legacy se Fase 2 não existir
            var sfocByUg = _preCalculatedRepo
                .GetSfocSummaryForDate(operationalDate, isPreview)
                .ToDictionary(x => x.UgNumero, x => x);

            var oilByUg = _preCalculatedRepo
                .GetOilSummaryForDate(operationalDate, isPreview)
                .ToDictionary(x => x.UgNumero, x => x);

            rdo.Ugs = new List<UgDataDto>();
            rdo.CombustiveisUg = new List<CombustivelUgDto>();

            decimal totalGeracao = 0m;
            decimal totalAcumMes = 0m;
            decimal totalPartidas = 0m;
            decimal totalTempoOpDia = 0m;
            decimal totalTempoOpMes = 0m;
            decimal totalCombDia = 0m;
            decimal totalSloc = 0m;

            foreach (var row in preCalcRows.OrderBy(x => x.UgNumero))
            {
                decimal geracaoDia = row.KwhDeltaDia ?? 0m;
                decimal acumMes = row.KwhAcumMes ?? 0m;
                decimal tempoOpDia = row.HmrDeltaDia ?? 0m;
                decimal tempoOpMes = row.HmrAcumMes ?? 0m;
                decimal combustivelDia = row.CombustivelDeltaDia ?? 0m;
                decimal combustivelAcumMes = row.CombustivelAcumMes ?? 0m;
                decimal fluxometroLeitura = row.FluxometroLeitura ?? 0m;
                decimal sfocDia = 0m;
                decimal sfocMes = 0m;
                decimal oleoDia = 0m;
                decimal slocDia = 0m;

                // Guia v4.0: sem baseline do mês anterior, acumulado mensal deve iniciar com o valor do dia.
                if (acumMes <= 0m && geracaoDia > 0m)
                {
                    acumMes = geracaoDia;
                }

                if (tempoOpMes <= 0m && tempoOpDia > 0m)
                {
                    tempoOpMes = tempoOpDia;
                }

                if (combustivelAcumMes <= 0m && combustivelDia > 0m)
                {
                    combustivelAcumMes = combustivelDia;
                }

                // Preferir Fase 2 (rdo_fuel_flux_per_generator)
                if (fuelFluxByUg.TryGetValue(row.UgNumero, out var fuelFlux))
                {
                    sfocDia = fuelFlux.SfocDia ?? 0m;
                    sfocMes = fuelFlux.SfocAcumMes ?? 0m;
                    combustivelDia = fuelFlux.WoisSumDia ?? combustivelDia;
                    fluxometroLeitura = fuelFlux.FluxometroLeituraKg ?? fluxometroLeitura;
                }
                else if (sfocByUg.TryGetValue(row.UgNumero, out var sfoc))
                {
                    // Fallback para legacy
                    sfocDia = sfoc.SfocDia ?? 0m;
                    sfocMes = sfoc.SfocMes ?? 0m;
                }

                // Proteção para pré-cálculo inconsistente: em alguns cenários de lock/interrupção,
                // o delta de WOIS pode ser salvo igual à leitura acumulada do fluxômetro.
                // Quando detectado, recalcula diretamente a partir de GeneratorReadings do dia e dia anterior.
                bool suspiciousFuelDelta = combustivelDia > 0m
                    && fluxometroLeitura > 0m
                    && Math.Abs(combustivelDia - fluxometroLeitura) < 0.01m
                    && fluxometroLeitura > 100000m;

                if (suspiciousFuelDelta)
                {
                    var currentReading = _generatorRepo.GetReadingByDate(row.UgNumero, operationalDate);
                    var previousReading = _generatorRepo.GetReadingByDate(row.UgNumero, operationalDate.AddDays(-1));

                    if (currentReading?.ConsumoCombustivel_S01 != null)
                    {
                        decimal previousS01 = previousReading?.ConsumoCombustivel_S01 ?? 0m;
                        combustivelDia = currentReading.ConsumoCombustivel_S01.Value - previousS01;
                        if (combustivelDia < 0m)
                        {
                            combustivelDia = 0m;
                        }
                    }

                    if (currentReading?.Fluxometro_KG != null)
                    {
                        fluxometroLeitura = currentReading.Fluxometro_KG.Value;
                    }
                }

                // Preferir Fase 2 (rdo_oil_consumption_per_generator)
                decimal nivelCarter = 0m;
                decimal varCarter = 0m;
                decimal relacaoOleoLKw = 0m;
                decimal completadoMes = 0m;

                if (oilConsumptionByUg.TryGetValue(row.UgNumero, out var oilCons))
                {
                    nivelCarter = oilCons.NivelCarterCm ?? 0m;
                    varCarter = oilCons.VarCarterCm ?? 0m;
                    oleoDia = oilCons.ConsumoLitrosDia ?? 0m;
                    relacaoOleoLKw = oilCons.RelacaoLKw ?? 0m;
                    completadoMes = oilCons.CompletadoLitrosMes ?? 0m;
                    slocDia = oilCons.SlocDia ?? 0m;
                }
                else if (oilByUg.TryGetValue(row.UgNumero, out var oil))
                {
                    // Fallback para legacy
                    oleoDia = oil.QuantidadeLitros ?? 0m;
                }

                var ug = new UgDataDto
                {
                    Id = row.UgNumero,
                    Nome = $"UG-{row.UgNumero:D2}",
                    Geracao = geracaoDia.ToString("N0", ptBr),
                    PotMedia = (geracaoDia / 24m).ToString("N1", ptBr),
                    AcumMes = acumMes.ToString("N0", ptBr),
                    Partidas = (row.EngineStartsDelta ?? 0).ToString("N0", ptBr),
                    TempoOp = tempoOpDia.ToString("N1", ptBr),
                    TempoOpAcum = tempoOpMes.ToString("N1", ptBr),
                    Horimetro = (row.HmrLeitura ?? 0m).ToString("N0", ptBr),
                    Lavagem = (row.LavagemTurbina ?? 0).ToString("N0", ptBr),
                    CombWois = combustivelDia.ToString("N2", ptBr),
                    CombSfoc = sfocDia.ToString("N3", ptBr),
                    CombSfocAcum = sfocMes.ToString("N3", ptBr),
                    // Seção 3.3 - Óleo completa
                    CarterNivel = nivelCarter.ToString("N1", ptBr),
                    CarterVar = varCarter.ToString("N1", ptBr),
                    CarterConsumo = oleoDia.ToString("N2", ptBr), // Patched: F2/N2 para respeitar decimal
                    CarterRelacao = relacaoOleoLKw.ToString("N3", ptBr), // Patched: 3 casas decimais
                    CarterCompletado = completadoMes.ToString("N0", ptBr),
                    CarterSloc = slocDia.ToString("N3", ptBr) // Patched: N3
                };

                var comb = new CombustivelUgDto
                {
                    Id = row.UgNumero,
                    Nome = $"UG-{row.UgNumero:D2}",
                    WoisSum = combustivelDia > 0 ? combustivelDia.ToString("N2", ptBr) : "-",
                    Sfoc = sfocDia > 0 ? sfocDia.ToString("N3", ptBr) : "-",
                    SfocAcum = sfocMes > 0 ? sfocMes.ToString("N3", ptBr) : "-",
                    // PATCH V1.1: O Phase 2 estava preenchendo o 'FluxAcum' em vez do Medidor com a soma do mes...
                    // Acumulado Fluxometro: leitura bruta do Fluxometro Engine.
                    Medidor = fluxometroLeitura.ToString("N2", ptBr),
                    // Fluxometro Medio (kg): Consumo WOIS do dia dividido por 24h.
                    FluxAcum = (combustivelDia > 0m ? (combustivelDia / 24m) : 0m).ToString("N2", ptBr)
                };

                rdo.Ugs.Add(ug);
                rdo.CombustiveisUg.Add(comb);

                totalGeracao += geracaoDia;
                totalAcumMes += acumMes;
                totalPartidas += row.EngineStartsDelta ?? 0;
                totalTempoOpDia += tempoOpDia;
                totalTempoOpMes += tempoOpMes;
                totalCombDia += combustivelDia;
                totalSloc += slocDia;
            }

            rdo.TotalGeracao = totalGeracao.ToString("N0", ptBr);
            rdo.TotalPotMedia = (totalGeracao / 24m).ToString("N1", ptBr);
            rdo.TotalAcumMes = totalAcumMes.ToString("N0", ptBr);
            rdo.TotalPartidas = totalPartidas.ToString("N0", ptBr);
            rdo.TotalCombWois = totalCombDia.ToString("N2", ptBr);
            
            // PATCH V1.1: Totalizador de Combustível (Medidor = soma acumulada mês) corrigido na UI
            decimal totalCombMedidor = rdo.CombustiveisUg?.Sum(c => decimal.TryParse(c.Medidor, System.Globalization.NumberStyles.Any, ptBr, out decimal v) ? v : 0) ?? 0m;
            rdo.TotalCombMedidor = totalCombMedidor.ToString("N2", ptBr);
            // NOTA: TotalConsumoMedidor será calculado mais adiante após popular os valores BAA (seção 1.3)
            rdo.MediaPartidas = (rdo.Ugs.Count > 0 ? (totalPartidas / rdo.Ugs.Count) : 0m).ToString("N1", ptBr);

            rdo.MediaHsOpMes = preCalcRows.Count > 0 ? (totalTempoOpMes / preCalcRows.Count).ToString("N2", ptBr) : "-";

            // ── Fase 3+4: Ler dados do Snapshot Geral ──
            var snapshot = _snapshotRepo.GetGeralForDate(operationalDate, isPreview);
            if (!isPreview && snapshot == null)
            {
                var snapshotSvc = new RdoSnapshotService(_dbManager);
                snapshotSvc.HydrateAllAsync(operationalDate, false, null)
                    .GetAwaiter()
                    .GetResult();
                snapshot = _snapshotRepo.GetGeralForDate(operationalDate, false);
            }

            var previewSnapshot = !isPreview ? _snapshotRepo.GetGeralForDate(operationalDate, true) : null;
            snapshot ??= _snapshotRepo.GetGeralForDate(operationalDate, true);
            var statusUgs = _snapshotRepo.GetStatusUgsForDate(operationalDate, isPreview);
            if (statusUgs == null || statusUgs.Count == 0)
            {
                statusUgs = _snapshotRepo.GetStatusUgsForDate(operationalDate, true);
            }

            var separatorsSnapshot = _snapshotRepo.GetSeparadoresForDate(operationalDate, isPreview);
            if (separatorsSnapshot == null || separatorsSnapshot.Count == 0)
            {
                separatorsSnapshot = _snapshotRepo.GetSeparadoresForDate(operationalDate, true);
            }

            if (isPreview && (separatorsSnapshot == null || separatorsSnapshot.Count == 0))
            {
                var snapshotSvc = new RdoSnapshotService(_dbManager);
                snapshotSvc.HydrateAllAsync(operationalDate, true, null)
                    .GetAwaiter()
                    .GetResult();
                separatorsSnapshot = _snapshotRepo.GetSeparadoresForDate(operationalDate, isPreview);
            }

            if (!isPreview && (separatorsSnapshot == null || separatorsSnapshot.Count == 0 ||
                separatorsSnapshot.All(s => (s.HorasDia ?? 0m) <= 0m && (s.HorasMes ?? 0m) <= 0m && (s.Horimetro ?? 0m) <= 0m)))
            {
                var previewSeparators = _snapshotRepo.GetSeparadoresForDate(operationalDate, true);
                if (previewSeparators != null && previewSeparators.Count > 0)
                {
                    separatorsSnapshot = previewSeparators;
                    System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] Fallback separadores consolidado->preview aplicado para {operationalDate:dd/MM/yyyy}.");
                }
            }

            if (snapshot != null)
            {
                if (!isPreview)
                {
                    LogCriticalSnapshotDifferences(operationalDate, snapshot, previewSnapshot);
                }

                System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] Snapshot found for {operationalDate:dd/MM/yyyy} preview={isPreview} | TotalAcumMesBrutaKwh={snapshot.TotalAcumMesBrutaKwh} | TotalConsumoAcumMes={snapshot.TotalConsumoAcumMes} | TotalAcumMesLiqKwh={snapshot.TotalAcumMesLiqKwh}");
                // Energia Bruta
                rdo.TotalGeracao = (snapshot.TotalGeracaoBrutaKwh ?? 0m).ToString("N0", ptBr);
                rdo.TotalAcumMes = (snapshot.TotalAcumMesBrutaKwh ?? 0m).ToString("N0", ptBr);

                // Guia v4.0: quando acumulado mensal bruto vier zerado e houver geração no dia,
                // usar o acumulado já consolidado do pré-cálculo (com fallback para o próprio dia).
                if ((snapshot.TotalAcumMesBrutaKwh ?? 0m) <= 0m && totalAcumMes > 0m)
                {
                    rdo.TotalAcumMes = totalAcumMes.ToString("N0", ptBr);
                    System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] total_acum_mes corrigido por fallback pre-calculado: {rdo.TotalAcumMes}");
                }
                
                // Energia Líquida
                rdo.TotalGeracaoLiq = (snapshot.TotalGeracaoLiqKwh ?? 0m).ToString("N0", ptBr);
                rdo.TotalPotLiqMedia = ((snapshot.TotalGeracaoLiqKwh ?? 0m) / 24m).ToString("N2", ptBr);
                var totalAcumMesLiqKwh = Math.Max(0m, snapshot.TotalAcumMesLiqKwh ?? 0m);
                rdo.TotalAcumMesLiq = totalAcumMesLiqKwh.ToString("N0", ptBr);
                
                // BAA 901..904
                // 1.3 Energia Consumida (BAA)
                // CONSUMO DIA: exibir em MWh (dividir por 1000, apesar do valor interno ser KWh)
                // Potência Média: exibir em MW (dividir por 1000)
                // Acumulado Mês: manter em KWh
                rdo.Baa901Consumo = ((snapshot.Baa901ConsumoKwh ?? 0m) / 1000m).ToString("N3", ptBr);
                rdo.Baa901PotMedia = ((snapshot.Baa901PotMedia ?? 0m) / 1000m).ToString("N3", ptBr);
                rdo.Baa901AcumMes = (snapshot.Baa901AcumMesKwh ?? 0m).ToString("N0", ptBr);
                rdo.Baa901Medidor = (snapshot.Baa901Medidor ?? 0m).ToString("N0", ptBr);
                
                rdo.Baa902Consumo = ((snapshot.Baa902ConsumoKwh ?? 0m) / 1000m).ToString("N3", ptBr);
                rdo.Baa902PotMedia = ((snapshot.Baa902PotMedia ?? 0m) / 1000m).ToString("N3", ptBr);
                rdo.Baa902AcumMes = (snapshot.Baa902AcumMesKwh ?? 0m).ToString("N0", ptBr);
                rdo.Baa902Medidor = (snapshot.Baa902Medidor ?? 0m).ToString("N0", ptBr);
                
                rdo.Baa903Consumo = ((snapshot.Baa903ConsumoKwh ?? 0m) / 1000m).ToString("N3", ptBr);
                rdo.Baa903PotMedia = ((snapshot.Baa903PotMedia ?? 0m) / 1000m).ToString("N3", ptBr);
                rdo.Baa903AcumMes = (snapshot.Baa903AcumMesKwh ?? 0m).ToString("N0", ptBr);
                rdo.Baa903Medidor = (snapshot.Baa903Medidor ?? 0m).ToString("N0", ptBr);
                
                rdo.Baa904Consumo = ((snapshot.Baa904ConsumoKwh ?? 0m) / 1000m).ToString("N3", ptBr);
                rdo.Baa904PotMedia = ((snapshot.Baa904PotMedia ?? 0m) / 1000m).ToString("N3", ptBr);
                rdo.Baa904AcumMes = (snapshot.Baa904AcumMesKwh ?? 0m).ToString("N0", ptBr);
                rdo.Baa904Medidor = (snapshot.Baa904Medidor ?? 0m).ToString("N0", ptBr);

                rdo.TotalConsumoMwh = ((snapshot.TotalConsumoMwh ?? 0m) / 1000m).ToString("N3", ptBr);
                rdo.TotalConsumoPotMedia = ((snapshot.TotalConsumoPotMedia ?? 0m) / 1000m).ToString("N3", ptBr);
                rdo.TotalConsumoAcumMes = (snapshot.TotalConsumoAcumMes ?? 0m).ToString("N0", ptBr);

                // Total Acumulado Medidor = soma dos medidores BAA (valores cumulativos do próprio medidor)
                decimal totalBaaMedidor = (snapshot.Baa901Medidor ?? 0m) + (snapshot.Baa902Medidor ?? 0m) + 
                                          (snapshot.Baa903Medidor ?? 0m) + (snapshot.Baa904Medidor ?? 0m);
                rdo.TotalConsumoMedidor = totalBaaMedidor.ToString("N2", ptBr);

                if (decimal.TryParse(rdo.TotalAcumMes, System.Globalization.NumberStyles.Any, ptBr, out var brutoAcumMesKwh) &&
                    decimal.TryParse(rdo.TotalConsumoAcumMes, System.Globalization.NumberStyles.Any, ptBr, out var consumoAcumMesKwh))
                {
                    var liqAcumKwh = Math.Max(0m, brutoAcumMesKwh - consumoAcumMesKwh);
                    rdo.TotalAcumMesLiq = liqAcumKwh.ToString("N0", ptBr);
                    System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] total_acum_mes_liq recomputed from snapshot fields | bruto={brutoAcumMesKwh} consumo={consumoAcumMesKwh} liq={liqAcumKwh}");
                }

                // 1.4 Standby (BAE - em MWh para consumo diário)
                rdo.Bae901Consumo = (snapshot.Bae901ConsumoKwh ?? 0m).ToString("N3", ptBr);
                rdo.Bae901PotMedia = (snapshot.Bae901PotMedia ?? 0m).ToString("N2", ptBr);
                rdo.Bae901AcumMes = (snapshot.Bae901AcumMes ?? 0m).ToString("N0", ptBr);
                rdo.Bae901Final = (snapshot.Bae901MedidorFinal ?? 0m).ToString("N0", ptBr);
                rdo.Bae901Inicial = (snapshot.Bae901MedidorInicial ?? 0m).ToString("N0", ptBr);

                rdo.TotalHfoConsumido = (snapshot.TotalHfoConsumido ?? 0m).ToString("N2", ptBr);
                
                // 2.2 FLUXÔMETRO GERAL - Feeder HFO
                rdo.FeederHfoFinal = (snapshot.FeederHfoFinalKg ?? 0m).ToString("N2", ptBr);
                rdo.FeederHfoInicial = (snapshot.FeederHfoInicialKg ?? 0m).ToString("N2", ptBr);
                rdo.FeederHfoConsumo = (snapshot.FeederHfoConsumoKg ?? 0m).ToString("N2", ptBr);
                rdo.FeederHfoAcumMes = (snapshot.FeederHfoAcumMesKg ?? 0m).ToString("N2", ptBr);
                rdo.FeederHfoSfoc = (snapshot.TotalHfoSfocKgMwh ?? 0m).ToString("N3", ptBr);
                
                // 2.2 FLUXÔMETRO GERAL - Feeder LFO
                rdo.FeederLfoFinal = (snapshot.FeederLfoFinalKg ?? 0m).ToString("N2", ptBr);
                rdo.FeederLfoInicial = (snapshot.FeederLfoInicialKg ?? 0m).ToString("N2", ptBr);
                rdo.TotalLfoDiferencaFinal = (snapshot.TotalLfoDiferencaFinalKg ?? 0m).ToString("N2", ptBr);
                rdo.TotalLfoDiferencaInicial = (snapshot.TotalLfoDiferencaInicialKg ?? 0m).ToString("N2", ptBr);
                rdo.TotalLfoDiferenca = (snapshot.TotalLfoDiferenca ?? 0m).ToString("N2", ptBr);
                rdo.TotalLfoFluxometro = (snapshot.TotalLfoFluxometro ?? 0m).ToString("N2", ptBr);
                rdo.LfoTransferidoCaldeiraKg = (snapshot.LfoTransferidoCaldeiraKg ?? 0m).ToString("N2", ptBr);
                var lfoTransfCaldeiraMes = snapshot.LfoTransferidoCaldeiraAcumMesKg ?? 0m;
                if (lfoTransfCaldeiraMes <= 0m && (snapshot.LfoTransferidoCaldeiraKg ?? 0m) > 0m)
                {
                    lfoTransfCaldeiraMes = snapshot.LfoTransferidoCaldeiraKg ?? 0m;
                }
                rdo.LfoTransferidoCaldeiraAcumMesKg = lfoTransfCaldeiraMes.ToString("N2", ptBr);
                rdo.LfoTransferidoIncendioKg = (snapshot.LfoTransferidoIncendioKg ?? 0m).ToString("N2", ptBr);
                rdo.LfoConsumidoCaldeiraKg = (snapshot.LfoConsumidoCaldeiraKg ?? 0m).ToString("N2", ptBr);
                
                // 2.3 ESTOQUE DE COMBUSTÍVEL - HFO Tanques Individuais
                rdo.HfoTq1Lastro = (snapshot.HfoTq1Lastro ?? 0m).ToString("N2", ptBr);
                rdo.HfoTq1Vol = (snapshot.HfoTq1Vol ?? 0m).ToString("N2", ptBr);
                rdo.HfoTq1WoisFinal = (snapshot.HfoTq1WoisFinal ?? 0m).ToString("N2", ptBr);
                rdo.HfoTq1WoisInicial = (snapshot.HfoTq1WoisInicial ?? 0m).ToString("N2", ptBr);
                rdo.HfoTq1Autonomia = (snapshot.HfoTq1Autonomia ?? 0m).ToString("N2", ptBr);
                rdo.HfoTq1Regua = (snapshot.HfoTq1ReguaFinal ?? 0m).ToString("N2", ptBr);
                rdo.HfoTq1ReguaInicial = (snapshot.HfoTq1ReguaInicial ?? 0m).ToString("N2", ptBr);

                rdo.HfoTq2Lastro = (snapshot.HfoTq2Lastro ?? 0m).ToString("N2", ptBr);
                rdo.HfoTq2Vol = (snapshot.HfoTq2Vol ?? 0m).ToString("N2", ptBr);
                rdo.HfoTq2WoisFinal = (snapshot.HfoTq2WoisFinal ?? 0m).ToString("N2", ptBr);
                rdo.HfoTq2WoisInicial = (snapshot.HfoTq2WoisInicial ?? 0m).ToString("N2", ptBr);
                rdo.HfoTq2Autonomia = (snapshot.HfoTq2Autonomia ?? 0m).ToString("N2", ptBr);
                rdo.HfoTq2Regua = (snapshot.HfoTq2ReguaFinal ?? 0m).ToString("N2", ptBr);
                rdo.HfoTq2ReguaInicial = (snapshot.HfoTq2ReguaInicial ?? 0m).ToString("N2", ptBr);

                rdo.HfoTqIntLastro = (snapshot.HfoTqIntLastro ?? 0m).ToString("N2", ptBr);
                rdo.HfoTqIntVol = (snapshot.HfoTqIntVol ?? 0m).ToString("N2", ptBr);
                rdo.HfoTqIntTotal = (snapshot.HfoTqIntWoisFinal ?? 0m).ToString("N2", ptBr);
                rdo.HfoTqIntInicial = (snapshot.HfoTqIntWoisInicial ?? 0m).ToString("N2", ptBr);
                rdo.HfoTqIntReguaFinal = (snapshot.HfoTqIntReguaFinal ?? 0m).ToString("N2", ptBr);
                rdo.HfoTqIntReguaInicial = (snapshot.HfoTqIntReguaInicial ?? 0m).ToString("N2", ptBr);

                rdo.HfoTqDiaLastro = (snapshot.HfoTqDiaLastro ?? 0m).ToString("N2", ptBr);
                rdo.HfoTqDiaVol = (snapshot.HfoTqDiaVol ?? 0m).ToString("N2", ptBr);
                rdo.HfoTqDiaTotal = (snapshot.HfoTqDiaWoisFinal ?? 0m).ToString("N2", ptBr);
                rdo.HfoTqDiaInicial = (snapshot.HfoTqDiaWoisInicial ?? 0m).ToString("N2", ptBr);
                rdo.HfoTqDiaReguaFinal = (snapshot.HfoTqDiaReguaFinal ?? 0m).ToString("N2", ptBr);
                rdo.HfoTqDiaReguaInicial = (snapshot.HfoTqDiaReguaInicial ?? 0m).ToString("N2", ptBr);
                
                // 2.3 ESTOQUE DE COMBUSTÍVEL - LFO Tanques
                rdo.LfoTqLastro = (snapshot.LfoTqLastro ?? 0m).ToString("N2", ptBr);
                rdo.LfoTqVol = (snapshot.LfoTqVol ?? 0m).ToString("N2", ptBr);
                rdo.LfoTqWoisFinal = (snapshot.LfoTqWoisFinal ?? 0m).ToString("N2", ptBr);
                rdo.LfoTqWoisInicial = (snapshot.LfoTqWoisInicial ?? 0m).ToString("N2", ptBr);
                rdo.LfoTqReguaFinal = (snapshot.LfoTqReguaFinal ?? 0m).ToString("N2", ptBr);
                rdo.LfoTqReguaInicial = (snapshot.LfoTqReguaInicial ?? 0m).ToString("N2", ptBr);
                rdo.TotalHfoWoisFinal = (snapshot.TotalHfoWoisFinal ?? 0m).ToString("N2", ptBr);
                rdo.TotalHfoWoisInicial = (snapshot.TotalHfoWoisInicial ?? 0m).ToString("N2", ptBr);
                rdo.TotalHfoLastro = (snapshot.TotalHfoLastro ?? 0m).ToString("N2", ptBr);
                rdo.TotalHfoVol = (snapshot.TotalHfoVol ?? 0m).ToString("N2", ptBr);
                rdo.TotalHfoAutonomia = (snapshot.TotalHfoAutonomia ?? 0m).ToString("N2", ptBr);
                rdo.TotalHfoAutonomiaDisplay = rdo.TotalHfoAutonomia;
                var totalHfoAutonomiaHoras = snapshot.TotalHfoAutonomia ?? 0m;
                rdo.TotalHfoAutonomiaDias = (totalHfoAutonomiaHoras / 24m).ToString("N2", ptBr);
                rdo.TotalHfoRegua = (snapshot.TotalHfoRegua ?? 0m).ToString("N2", ptBr);
                rdo.TotalHfoReguaInicial = (snapshot.TotalHfoReguaInicial ?? 0m).ToString("N2", ptBr);
                rdo.TotalLfoWoisFinal = (snapshot.TotalLfoWoisFinal ?? 0m).ToString("N2", ptBr);
                rdo.TotalLfoWoisInicial = (snapshot.TotalLfoWoisInicial ?? 0m).ToString("N2", ptBr);
                rdo.TotalLfoLastro = (snapshot.TotalLfoLastro ?? 0m).ToString("N2", ptBr);
                rdo.TotalLfoVol = (snapshot.TotalLfoVol ?? 0m).ToString("N2", ptBr);
                rdo.TotalLfoRegua = (snapshot.TotalLfoRegua ?? 0m).ToString("N2", ptBr);
                rdo.TotalLfoReguaInicial = (snapshot.TotalLfoReguaInicial ?? 0m).ToString("N2", ptBr);
                rdo.TotalLfoFinal = rdo.TotalLfoWoisFinal;
                rdo.TotalLfoInicial = rdo.TotalLfoWoisInicial;
                decimal totalLfoFinal = snapshot.TotalLfoWoisFinal ?? 0m;
                decimal totalLfoInicial = snapshot.TotalLfoWoisInicial ?? 0m;
                rdo.TotalLfoAcum = Math.Max(0m, totalLfoFinal - totalLfoInicial).ToString("N2", ptBr);
                
                // 2.4 RECEBIMENTO DE COMBUSTÍVEL
                rdo.Paa901Final = (snapshot.Paa901Final ?? 0m).ToString("N2", ptBr);
                rdo.Paa901Inicial = (snapshot.Paa901Inicial ?? 0m).ToString("N2", ptBr);
                rdo.Paa901Rec = (snapshot.Paa901Rec ?? 0m).ToString("N2", ptBr);
                rdo.Paa901Acum = (snapshot.Paa901Acum ?? 0m).ToString("N2", ptBr);

                rdo.Paa902Final = (snapshot.Paa902Final ?? 0m).ToString("N2", ptBr);
                rdo.Paa902Inicial = (snapshot.Paa902Inicial ?? 0m).ToString("N2", ptBr);
                rdo.Paa902Rec = (snapshot.Paa902Rec ?? 0m).ToString("N2", ptBr);
                rdo.Paa902Acum = (snapshot.Paa902Acum ?? 0m).ToString("N2", ptBr);

                rdo.Paa903Final = (snapshot.Paa903Final ?? 0m).ToString("N2", ptBr);
                rdo.Paa903Inicial = (snapshot.Paa903Inicial ?? 0m).ToString("N2", ptBr);
                rdo.Paa903Rec = (snapshot.Paa903Rec ?? 0m).ToString("N2", ptBr);
                rdo.Paa903Acum = (snapshot.Paa903Acum ?? 0m).ToString("N2", ptBr);

                rdo.Paa904Final = (snapshot.Paa904Final ?? 0m).ToString("N2", ptBr);
                rdo.Paa904Inicial = (snapshot.Paa904Inicial ?? 0m).ToString("N2", ptBr);
                rdo.Paa904Rec = (snapshot.Paa904Rec ?? 0m).ToString("N2", ptBr);
                rdo.Paa904Acum = (snapshot.Paa904Acum ?? 0m).ToString("N2", ptBr);

                rdo.Paa904LfoFinal = (snapshot.Paa904LfoFinal ?? 0m).ToString("N2", ptBr);
                rdo.Paa904LfoInicial = (snapshot.Paa904LfoInicial ?? 0m).ToString("N2", ptBr);
                rdo.Paa904LfoRec = (snapshot.Paa904LfoRec ?? 0m).ToString("N2", ptBr);
                rdo.Paa904LfoAcum = (snapshot.Paa904LfoAcum ?? 0m).ToString("N2", ptBr);

                rdo.HfoCaminhoesQtd = (snapshot.HfoCaminhoesQtd ?? 0m).ToString("N0", ptBr);
                rdo.HfoVolumeMassico = (snapshot.HfoVolumeMassico ?? 0m).ToString("N2", ptBr);
                rdo.LfoCaminhoesQtd = (snapshot.LfoCaminhoesQtd ?? 0m).ToString("N0", ptBr);
                rdo.LfoVolumeMassico = (snapshot.LfoVolumeMassico ?? 0m).ToString("N2", ptBr);
                rdo.LoCaminhoesQtd = "-";
                rdo.LoVolumeMassico = "-";
                rdo.BorraCaminhoesQtd = "-";
                rdo.BorraVolumeKg = "-";
                rdo.LoUsedCaminhoesQtd = "-";
                rdo.LoUsedVolumeKg = "-";
                
                // Separadoras / Osmose / Borra
                rdo.OsmoseFinal = (snapshot.OsmoseFinal ?? 0m).ToString("N0", ptBr);
                rdo.OsmoseInicial = (snapshot.OsmoseInicial ?? 0m).ToString("N0", ptBr);
                rdo.OsmoseConsumo = (snapshot.OsmoseConsumo ?? 0m).ToString("N0", ptBr);
                rdo.OsmoseAcumMes = (snapshot.OsmoseAcumMes ?? 0m).ToString("N0", ptBr);

                rdo.BorraFinal = (snapshot.BorraFinal ?? 0m).ToString("N0", ptBr);
                rdo.BorraInicial = (snapshot.BorraInicial ?? 0m).ToString("N0", ptBr);
                rdo.BorraConsumo = (snapshot.BorraConsumo ?? 0m).ToString("N0", ptBr);
                rdo.BorraAcumMes = (snapshot.BorraAcumMes ?? 0m).ToString("N0", ptBr);

                rdo.OleoUsadoFinal = (snapshot.OleoUsadoFinal ?? 0m).ToString("N0", ptBr);
                rdo.OleoUsadoInicial = (snapshot.OleoUsadoInicial ?? 0m).ToString("N0", ptBr);
                rdo.OleoUsadoConsumo = (snapshot.OleoUsadoConsumo ?? 0m).ToString("N0", ptBr);
                rdo.OleoUsadoAcumMes = (snapshot.OleoUsadoAcumMes ?? 0m).ToString("N0", ptBr);
                
                // Pós-processamento de estoque óleo via snapshot_geral
                rdo.CorpLubConsumoDia = (snapshot.CorpLubConsumoDia ?? 0m).ToString("N2", ptBr);
                rdo.CorpLubAbastecimento = (snapshot.CorpLubReposicaoNovo ?? 0m).ToString("N2", ptBr); 
                rdo.CorpLubReposicaoNovo = (snapshot.CorpLubReposicaoNovo ?? 0m).ToString("N2", ptBr);
                rdo.CorpLubConsumoAcum = (snapshot.CorpLubConsumoAcum ?? 0m).ToString("N2", ptBr);
                rdo.CorpLubReposicaoAcum = (snapshot.CorpLubReposicaoAcum ?? 0m).ToString("N2", ptBr);
                rdo.CorpLubSloc = (snapshot.CorpLubSloc ?? 0m).ToString("N3", ptBr);

                rdo.LubNovoFinal = (snapshot.LubNovoFinal ?? 0m).ToString("N2", ptBr);
                rdo.LubNovoInicial = (snapshot.LubNovoInicial ?? 0m).ToString("N2", ptBr);
                rdo.LubNovoConsumo = (snapshot.LubNovoConsumo ?? 0m).ToString("N2", ptBr);
                rdo.LubNovoLeitura24 = "-";
                rdo.LubNovoLeitura00 = "-";
                rdo.TotalLubFinal = rdo.LubNovoFinal;
                rdo.TotalLubInicial = rdo.LubNovoInicial;
                rdo.LubManut1Final = (snapshot.LubManut1Final ?? 0m).ToString("N0", ptBr);
                rdo.LubManut1Inicial = (snapshot.LubManut1Inicial ?? 0m).ToString("N0", ptBr);
                rdo.LubManut2Final = (snapshot.LubManut2Final ?? 0m).ToString("N0", ptBr);
                rdo.LubManut2Inicial = (snapshot.LubManut2Inicial ?? 0m).ToString("N0", ptBr);

                // Novos campos do Bloco 3 (Linha de Total)
                rdo.TotalLubConsumido = (snapshot.TotalLubConsumidoKg ?? 0m).ToString("N0", ptBr);
                rdo.TotalLubSloc = (snapshot.TotalLubSloc ?? 0m).ToString("N3", ptBr);
                rdo.TotalCarterConsumoDia = (snapshot.CorpLubConsumoDia ?? 0m).ToString("N0", ptBr);
                rdo.TotalCarterRelacaoDia = (snapshot.CorpLubSloc ?? 0m).ToString("N3", ptBr);

                if (!isPreview)
                {
                    ApplyConsolidatedPreviewFallback(rdo, previewSnapshot, ptBr);
                }
                
                // Segurança (SSMA)
                rdo.SegDiasAmb = (snapshot.SegDiasAmb ?? 0).ToString();
                rdo.SegDiasCom = (snapshot.SegDiasCom ?? 0).ToString();
                rdo.SegAcidSem = (snapshot.SegAcidSem ?? 0).ToString();
                rdo.SegAcidCom = (snapshot.SegAcidCom ?? 0).ToString();

                // Complementa campos que não estão persistidos no snapshot_geral
                // (ou dependem de variações de nomes de tags no banco).
                PopulateReadingsOnlyFields(rdo, operationalDate, ptBr);
                System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] DTO final for {operationalDate:dd/MM/yyyy} preview={isPreview} | total_acum_mes={rdo.TotalAcumMes} | total_consumo_acum_mes={rdo.TotalConsumoAcumMes} | total_acum_mes_liq={rdo.TotalAcumMesLiq}");
            }
            else
            {
                // FALLBACK DINÂMICO (SQL): Se não existe registro estático de Snapshot, 
                // calculamos os totais agora a partir dos dados persistidos (Salvos durante o preenchimento)
                var dynamicTotals = _snapshotRepo.GetDynamicStationTotals(operationalDate, isPreview);

                // 1. Energia Líquida e Bruta (Dinâmico)
                rdo.TotalGeracao = dynamicTotals.TotalGeracaoBrutaKwh.ToString("N0", ptBr);
                rdo.TotalPotMedia = (dynamicTotals.TotalGeracaoBrutaKwh / 24m).ToString("N1", ptBr);
                rdo.TotalAcumMes = dynamicTotals.TotalAcumMesBrutaKwh.ToString("N0", ptBr);

                rdo.TotalGeracaoLiq = dynamicTotals.TotalGeracaoLiqKwh.ToString("N0", ptBr);
                rdo.TotalPotLiqMedia = (dynamicTotals.TotalGeracaoLiqKwh / 24m).ToString("N2", ptBr);
                rdo.TotalAcumMesLiq = dynamicTotals.TotalAcumMesLiqKwh.ToString("N0", ptBr);

                rdo.TotalConsumoMwh = (dynamicTotals.TotalConsumoDiaKwh / 1000m).ToString("N3", ptBr);
                rdo.TotalConsumoPotMedia = ((dynamicTotals.TotalConsumoDiaKwh / 24m) / 1000m).ToString("N3", ptBr);
                rdo.TotalConsumoAcumMes = dynamicTotals.TotalConsumoAcumMesKwh.ToString("N0", ptBr);

                System.Diagnostics.Debug.WriteLine(
                    $"[RdoDataPopulationService] Dynamic fallback {operationalDate:dd/MM/yyyy} preview={isPreview} " +
                    $"total_acum_mes={rdo.TotalAcumMes} total_consumo_acum_mes={rdo.TotalConsumoAcumMes} total_acum_mes_liq={rdo.TotalAcumMesLiq}");

                // 2. Óleo Lubrificante (Total LO - Bloco 3)
                // Usamos a soma real dos deltas capturados nos motores
                rdo.TotalCarterConsumoDia = dynamicTotals.TotalOilConsumoDia.ToString("N0", ptBr);
                rdo.TotalLubConsumido = (dynamicTotals.TotalOilConsumoDia * 0.9m).ToString("N0", ptBr); // Aprox kg

                if (dynamicTotals.TotalGeracaoBrutaKwh > 0)
                {
                    decimal sloc = (dynamicTotals.TotalOilConsumoDia / dynamicTotals.TotalGeracaoBrutaKwh) * 1000m;
                    rdo.TotalCarterRelacaoDia = sloc.ToString("N3", ptBr);
                    rdo.TotalLubSloc = sloc.ToString("N3", ptBr);
                }
                else
                {
                    rdo.TotalCarterRelacaoDia = "0";
                    rdo.TotalLubSloc = "0";
                }

                // 3. Fallback para Tanques (Combustível)
                var fuelSummary = _preCalculatedRepo.GetFuelSummaryForDate(operationalDate, isPreview);
                if (fuelSummary != null)
                {
                    rdo.TotalHfoWoisFinal = (fuelSummary.HfoWoisFinal ?? 0m).ToString("N2", ptBr);
                    rdo.TotalHfoWoisInicial = (fuelSummary.HfoWoisInicial ?? 0m).ToString("N2", ptBr);
                    rdo.TotalHfoRegua = (fuelSummary.HfoReguaFinal ?? 0m).ToString("N2", ptBr);
                    rdo.TotalHfoReguaInicial = (fuelSummary.HfoReguaInicial ?? 0m).ToString("N2", ptBr);
                    rdo.TotalLfoWoisFinal = (fuelSummary.LfoWoisFinal ?? 0m).ToString("N2", ptBr);
                    rdo.TotalLfoWoisInicial = (fuelSummary.LfoWoisInicial ?? 0m).ToString("N2", ptBr);
                }

                // 4. Copiar dados básicos de consumo corporativo
                rdo.CorpLubConsumoDia = dynamicTotals.TotalOilConsumoDia.ToString("N2", ptBr);
                rdo.CorpLubSloc = rdo.TotalCarterRelacaoDia;

                rdo.TotalLfoDiferenca = "-";
                rdo.TotalLfoFluxometro = "-";
                rdo.LfoTransferidoCaldeiraKg = "-";
                rdo.LfoTransferidoCaldeiraAcumMesKg = "-";
                rdo.LfoTransferidoIncendioKg = "-";
                rdo.LfoConsumidoCaldeiraKg = "-";
            }

            PopulateSfocSummaryFields(rdo, ptBr);

            // Atribuir status de UGs na lista principal de Ugs
            if (statusUgs != null && statusUgs.Count > 0 && rdo.Ugs != null)
            {
                foreach (var ug in rdo.Ugs)
                {
                    var st = statusUgs.FirstOrDefault(s => s.UgNumero == ug.Id);
                    if (st != null && !string.IsNullOrWhiteSpace(st.StatusTexto))
                    {
                        ug.StatusCor = st.StatusCor;
                        ug.StatusTexto = st.StatusTexto;
                        ug.Motivo = st.Motivo;
                        ug.PrevisaoRetorno = st.PrevisaoRetorno;
                    }
                }
            }

            // Atribuir dados de separadores
            if (separatorsSnapshot != null && separatorsSnapshot.Count > 0)
            {
                rdo.Separadores.Clear();
                foreach (var s in separatorsSnapshot)
                {
                    rdo.Separadores.Add(new SeparadorDataDto
                    {
                        Id = s.SepNumero,
                        Nome = $"SEP-{s.SepNumero:D2}",
                        Horimetro = (s.Horimetro ?? 0m).ToString("N0", ptBr),
                        HorasDia = (s.HorasDia ?? 0m).ToString("N0", ptBr),
                        HorasMes = (s.HorasMes ?? 0m).ToString("N0", ptBr)
                    });
                }
            }
            else if (rdo.Separadores == null || rdo.Separadores.Count == 0)
            {
                // Fallback para preencher lista vazia se não houver dados
                rdo.Separadores ??= new List<SeparadorDataDto>();
                for (int i = 1; i <= 20; i++)
                {
                    rdo.Separadores.Add(new SeparadorDataDto { Id = i, Nome = $"SEP-{i:D2}", Horimetro = "-", HorasDia = "-", HorasMes = "-" });
                }
            }

            FlattenUgsToProperties(rdo);
            onProgress?.Invoke(1.0, "Dados pré-calculados carregados");
            return true;
        }

        private bool TryHydratePreviewPreCalculated(DateTime operationalDate, int sessionId, Action<double, string>? onProgress)
        {
            try
            {
                var currentReadings = _generatorRepo.GetReadingsForSession(sessionId);
                if (currentReadings == null || currentReadings.Count == 0)
                {
                    return false;
                }

                int total = currentReadings.Count;
                int processed = 0;

                foreach (var gen in currentReadings)
                {
                    var previous = _generatorRepo.GetReadingByDate(gen.GeneratorNumber, operationalDate.AddDays(-1));
                    var monthBase = _generatorRepo.GetLastMonthEndReading(gen.GeneratorNumber, operationalDate);

                    decimal kwhAtual = gen.Gen_kWh ?? 0m;
                    decimal kwhAnterior = previous?.Gen_kWh ?? 0m;
                    decimal kwhMesBase = monthBase?.Gen_kWh ?? 0m;

                    decimal hmrAtual = gen.HMR_1 ?? 0m;
                    decimal hmrAnterior = previous?.HMR_1 ?? 0m;
                    decimal hmrMesBase = monthBase?.HMR_1 ?? 0m;

                    int partidasAtual = gen.NumeroPartidas ?? 0;
                    int partidasAnterior = previous?.NumeroPartidas ?? 0;

                    decimal fluxoAtual = gen.Fluxometro_KG ?? 0m;
                    decimal s01Atual = gen.ConsumoCombustivel_S01 ?? 0m;
                    decimal s01Anterior = previous?.ConsumoCombustivel_S01 ?? 0m;
                    decimal s01MesBase = monthBase?.ConsumoCombustivel_S01 ?? 0m;
                    decimal oleoAtual = gen.AbastecimentoLubOil_Litros ?? 0m;

                    _preCalculatedRepo.UpsertDaily(new RdoPreCalculatedDto
                    {
                        DataOperacional = operationalDate.Date,
                        UgNumero = gen.GeneratorNumber,
                        KwhLeitura = kwhAtual,
                        KwhAnterior = kwhAnterior,
                        KwhMesInicio = kwhMesBase,
                        KwhDeltaDia = Math.Max(0m, kwhAtual - kwhAnterior),
                        KwhAcumMes = Math.Max(0m, kwhAtual - kwhMesBase),
                        HmrLeitura = hmrAtual,
                        HmrAnterior = hmrAnterior,
                        HmrMesInicio = hmrMesBase,
                        HmrDeltaDia = Math.Max(0m, hmrAtual - hmrAnterior),
                        HmrAcumMes = Math.Max(0m, hmrAtual - hmrMesBase),
                        EngineStartsLeitura = partidasAtual,
                        EngineStartsAnterior = partidasAnterior,
                        EngineStartsDelta = Math.Max(0, partidasAtual - partidasAnterior),
                        CombustivelDeltaDia = Math.Max(0m, s01Atual - s01Anterior),
                        CombustivelAcumMes = Math.Max(0m, s01Atual - s01MesBase),
                        FluxometroLeitura = fluxoAtual,
                        OleoDeltaDia = Math.Max(0m, oleoAtual),
                        OleoAcumMes = Math.Max(0m, oleoAtual),
                        LavagemTurbina = (int?)Math.Max(0, (int)Math.Round(gen.LavagemTurbina ?? 0m)),
                        IsPreview = true,
                        IsFromImport = false,
                        TimestampAtualizacao = DateTime.Now
                    });

                    // FASE 2: Removido (Delegado puramente via triggers SQLite)
                    // TryHydrateFuelFluxPerGenerator(operationalDate, gen, kwhAtual);
                    // TryHydrateOilConsumptionPerGenerator(operationalDate, gen, kwhAtual);

                    processed++;
                    var hydrationProgress = 0.04 + ((double)processed / total) * 0.04;
                    onProgress?.Invoke(hydrationProgress, $"Pré-calculando preview (UG {gen.GeneratorNumber:D2})...");
                }

                // Dispara o pré-cálculo da Fase 3+4
                onProgress?.Invoke(0.08, "Hidratando Tabelão Geral...");
                var snapshotSvc = new RdoSnapshotService(_dbManager);
                snapshotSvc.HydrateAllAsync(operationalDate, true, (prog, msg) => {
                    onProgress?.Invoke(0.08 + (prog * 0.02), msg);
                }).GetAwaiter().GetResult();

                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] Erro ao hidratar pré-cálculo preview: {ex.Message}");
                return false;
            }
        }

        private async Task PopulateEnergySection(
            RdoDto rdo, 
            List<GeneratorReading> generators, 
            Dictionary<int, GeneratorReading> prevReadings,
            Dictionary<int, GeneratorReading> lastMonthReadings,
            List<MidnightReadingValue> readings,
            Dictionary<string, (double? num, string txt)> prevTags,
            Dictionary<string, double?> lastMonthTags,
            DateTime date)
        {
            try
            {
                // Declarar variáveis e funções auxiliares no escopo do método
                var ptBr = new System.Globalization.CultureInfo("pt-BR");
                
                double? GetTagValue(string tagName)
                {
                    return readings?.FirstOrDefault(r => r.TagName == tagName)?.CurrentDayValue;
                }

                double? GetPrevTagValue(string tagName)
                {
                    if (prevTags != null && prevTags.ContainsKey(tagName))
                    {
                        return prevTags[tagName].num;
                    }
                    var (prevVal, _) = _midnightRepo.GetLastReadingValue(date, tagName);
                    return prevVal;
                }

                double? GetLastMonthTagValue(string tagName)
                {
                    if (lastMonthTags != null && lastMonthTags.ContainsKey(tagName))
                    {
                        return lastMonthTags[tagName];
                    }
                    return _midnightRepo.GetMonthStartReading(date, tagName);
                }

                if (generators != null && generators.Count > 0)
                {
                    System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] PopulateEnergySection: Processando {generators.Count} geradores.");
                    rdo.Ugs = new List<UgDataDto>();
                    decimal somaTempOpeDia = 0;
                    int countUgsOperando = 0;

                    foreach (var gen in generators.OrderBy(g => g.GeneratorNumber))
                    {
                        // Buscar leituras históricas
                        var prev = prevReadings.ContainsKey(gen.GeneratorNumber) ? prevReadings[gen.GeneratorNumber] : null;
                        var lastMonth = lastMonthReadings.ContainsKey(gen.GeneratorNumber) ? lastMonthReadings[gen.GeneratorNumber] : null;

                        string kwhTag = TagHelper.GetTagName($"KWH {gen.GeneratorNumber}");
                        double? kwhToday = GetTagValue(kwhTag) ?? (gen.Gen_kWh.HasValue ? (double)gen.Gen_kWh.Value : null);
                        double? kwhPrev = GetPrevTagValue(kwhTag) ?? (prev?.Gen_kWh != null ? (double)prev.Gen_kWh.Value : null);
                        double? kwhMonth = GetLastMonthTagValue(kwhTag) ?? (lastMonth?.Gen_kWh != null ? (double)lastMonth.Gen_kWh.Value : null);

                        // 1. GERAÇÃO (kWh/dia) = Hoje - Ontem
                        // Se não existe referência anterior, trata como 0 (primeiro dia do sistema)
                        decimal geracaoDia = 0;
                        if (kwhToday.HasValue)
                        {
                            decimal baseline = kwhPrev.HasValue ? (decimal)kwhPrev.Value : 0m;
                            geracaoDia = (decimal)kwhToday.Value - baseline;
                            if (geracaoDia < 0) geracaoDia = 0;
                        }

                        // 2. POT. MÉDIA (kW) = Geração / 24
                        decimal potMedia = kwhToday.HasValue ? geracaoDia / 24m : 0;

                        // 3. ACUMULADO MÊS (kWh) = Hoje - Fim Mês Anterior
                        // Se não existe referência do mês anterior, trata como 0 (primeiro mês do sistema)
                        decimal acumMes = 0;
                        if (kwhToday.HasValue)
                        {
                            decimal baselineMonth = kwhMonth.HasValue ? (decimal)kwhMonth.Value : 0m;
                            acumMes = (decimal)kwhToday.Value - baselineMonth;
                            if (acumMes < 0) acumMes = 0;
                        }

                        string hmrTag = TagHelper.GetTagName($"HMR {gen.GeneratorNumber}");
                        double? hmrToday = GetTagValue(hmrTag);
                        double? hmrPrev = GetPrevTagValue(hmrTag);
                        double? hmrMonth = GetLastMonthTagValue(hmrTag);

                        // 4. TEMP. OPE. DIA (h) = HMR Hoje - HMR Ontem
                        // Se não existe referência anterior, trata como 0 (primeiro dia)
                        decimal tempOpeDia = 0;
                        if (hmrToday.HasValue)
                        {
                            decimal baselineHmr = hmrPrev.HasValue ? (decimal)hmrPrev.Value : 0m;
                            tempOpeDia = (decimal)hmrToday.Value - baselineHmr;
                            if (tempOpeDia < 0) tempOpeDia = 0;
                        }

                        // 5. ACUMULADO MÊS (h) = HMR Hoje - HMR Fim Mês Anterior
                        // Se não existe referência do mês anterior, trata como 0 (primeiro mês)
                        decimal tempOpeMes = 0;
                        if (hmrToday.HasValue)
                        {
                            decimal baselineHmrMonth = hmrMonth.HasValue ? (decimal)hmrMonth.Value : 0m;
                            tempOpeMes = (decimal)hmrToday.Value - baselineHmrMonth;
                            if (tempOpeMes < 0) tempOpeMes = 0;
                        }

                        // 6. NÚMERO DE PARTIDAS (Delta) = Hoje - Ontem
                        // Se não existe referência anterior, trata como 0 (primeiro dia)
                        string engineTag = TagHelper.GetTagName($"Engine {gen.GeneratorNumber}");
                        double? engineToday = GetTagValue(engineTag);
                        double? enginePrev = GetPrevTagValue(engineTag);
                        decimal partidasDia = 0;
                        if (engineToday.HasValue)
                        {
                            decimal baselineEngine = enginePrev.HasValue ? (decimal)enginePrev.Value : 0m;
                            partidasDia = (decimal)engineToday.Value - baselineEngine;
                            if (partidasDia < 0) partidasDia = 0;
                        }

                        var ugData = new UgDataDto
                        {
                            Id = gen.GeneratorNumber,
                            Nome = $"UG-{gen.GeneratorNumber:D2}",
                            StatusTexto = string.IsNullOrWhiteSpace(gen.Status) ? "-" : gen.Status,
                            Motivo = string.IsNullOrWhiteSpace(gen.DescricaoIndisponibilidade) ? "-" : gen.DescricaoIndisponibilidade,
                            PrevisaoRetorno = string.IsNullOrWhiteSpace(gen.PrevisaoRetorno) ? "-" : gen.PrevisaoRetorno,
                            Geracao = kwhToday.HasValue ? geracaoDia.ToString("N0", ptBr) : "-",
                            PotMedia = kwhToday.HasValue ? potMedia.ToString("N1", ptBr) : "-",
                            AcumMes = acumMes.ToString("N0", ptBr),
                            Partidas = partidasDia.ToString("N0", ptBr),
                            TempoOp = tempOpeDia > 0 ? tempOpeDia.ToString("N1", ptBr) : "-", // Temp. Ope. Dia
                            TempoOpAcum = tempOpeMes.ToString("N1", ptBr), // Acumulado mês (h)
                            Horimetro = hmrToday.HasValue ? hmrToday.Value.ToString("N0", ptBr) : "-", // Horímetro (h) - Valor Direto
                            Lavagem = gen.LavagemTurbina?.ToString("F0", ptBr) ?? "-"
                        };

                        System.Diagnostics.Debug.WriteLine($"[PopulateEnergySection][UG-{gen.GeneratorNumber:D2}] Status={ugData.StatusTexto} | Motivo={ugData.Motivo} | Previsão={ugData.PrevisaoRetorno}");

                        if (tempOpeDia > 0)
                        {
                            somaTempOpeDia += tempOpeDia;
                            countUgsOperando++;
                        }

                        rdo.Ugs.Add(ugData);
                    }
                    
                    // TOTAIS DA SEÇÃO
                    // As colunas Geração, Pot Média, Partidas e Acumulado Mês tem totais no rodapé.
                    
                    // Total Geração
                    decimal totalGen = rdo.Ugs.Sum(u => decimal.TryParse(u.Geracao, System.Globalization.NumberStyles.Any, ptBr, out decimal v) ? v : 0);
                    rdo.TotalGeracao = totalGen.ToString("N0", ptBr);
                    
                    // Total Pot Média
                    decimal totalPot = rdo.Ugs.Sum(u => decimal.TryParse(u.PotMedia, System.Globalization.NumberStyles.Any, ptBr, out decimal v) ? v : 0);
                    rdo.TotalPotMedia = totalPot.ToString("N0", ptBr);

                    // Total Partidas
                    decimal totalPartidas = rdo.Ugs.Sum(u => decimal.TryParse(u.Partidas, System.Globalization.NumberStyles.Any, ptBr, out decimal v) ? v : 0);
                    rdo.TotalPartidas = totalPartidas.ToString("N0", ptBr);
                    rdo.MediaPartidas = (rdo.Ugs.Count > 0 ? totalPartidas / rdo.Ugs.Count : 0).ToString("F1", ptBr);

                    // Total Acumulado Mês
                    decimal totalAcum = rdo.Ugs.Sum(u => decimal.TryParse(u.AcumMes, System.Globalization.NumberStyles.Any, ptBr, out decimal v) ? v : 0);
                    rdo.TotalAcumMes = totalAcum.ToString("N0", ptBr);
                    
                    // 7. TEMP. MED. OP. = SOMA(H12:H31)/N11 onde N11 = CONT.SE(H12:H31;">0")
                    System.Diagnostics.Debug.WriteLine($"[PopulateEnergySection] Soma Tempo Op: {somaTempOpeDia}");
                    if (countUgsOperando > 0)
                    {
                        decimal mediaHsOp = somaTempOpeDia / countUgsOperando;
                        rdo.MediaHsOpMes = mediaHsOp.ToString("F1", ptBr);
                    }
                    else
                    {
                        rdo.MediaHsOpMes = "0,0";
                    }
                }
                else
                {
                     System.Diagnostics.Debug.WriteLine($"[PopulateEnergySection] ALERTA: Lista de geradores vazia ou nula!");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[PopulateEnergySection] ERRO: {ex.Message}");
                throw;
            }
        }

        private void PopulateSubstationSection(
            RdoDto rdo, 
            List<MidnightReadingValue> readings, 
            Dictionary<string, (double? num, string txt)> prevTags,
            Dictionary<string, double?> lastMonthTags,
            DateTime date)
        {
            try
            {
                var ptBr = new System.Globalization.CultureInfo("pt-BR");
                
                double? GetTagValue(string tagName)
                {
                    return readings?.FirstOrDefault(r => r.TagName == tagName)?.CurrentDayValue;
                }

                double? GetPrevTagValue(string tagName)
                {
                    if (prevTags != null && prevTags.ContainsKey(tagName))
                    {
                        return prevTags[tagName].num;
                    }
                    var (prevVal, _) = _midnightRepo.GetLastReadingValue(date, tagName);
                    return prevVal;
                }

                double? GetLastMonthTagValue(string tagName)
                {
                    if (lastMonthTags != null && lastMonthTags.ContainsKey(tagName))
                    {
                        return lastMonthTags[tagName];
                    }
                    return _midnightRepo.GetMonthStartReading(date, tagName);
                }

                // 1.2 ENERGIA LÍQUIDA PRODUZIDA (Via Leituras BAO)
                double totalLiquidEnergy = 0;
                double totalLiquidEnergyAcum = 0;
                bool hasLiquidReadings = false;
                
                var baoTags = new[] {
                    "BAO_901_ACTIVE_ENERGY,_01G1-A_EXPORTED_MWH",
                    "BAO_902_ACTIVE_ENERGY,_01G1-B_EXPORTED_MWH",
                    "BAO_903_ACTIVE_ENERGY,_01G2-A_EXPORTED_MWH",
                    "BAO_904_ACTIVE_ENERGY,_01G2-B_EXPORTED_MWH"
                };

                foreach (var tag in baoTags)
                {
                    var curVal = GetTagValue(tag);
                    if (curVal.HasValue)
                    {
                        System.Diagnostics.Debug.WriteLine($"[PopulateSubstationSection] BAO Encontrado: {tag} = {curVal}");
                        hasLiquidReadings = true;
                        
                        var prevVal = GetPrevTagValue(tag);
                        double baselinePrev = prevVal ?? 0.0;
                        double deltaDia = curVal.Value - baselinePrev;
                        if (deltaDia < 0) deltaDia = 0;
                        totalLiquidEnergy += deltaDia;

                        var lastMonthVal = GetLastMonthTagValue(tag);
                        double baselineMonth = lastMonthVal ?? 0.0;
                        double deltaMes = curVal.Value - baselineMonth;
                        if (deltaMes < 0) deltaMes = 0;
                        totalLiquidEnergyAcum += deltaMes;
                    }
                }

                if (hasLiquidReadings)
                {
                    decimal kwh = (decimal)(totalLiquidEnergy * 1000.0);
                    decimal kwhMes = (decimal)(totalLiquidEnergyAcum * 1000.0);
                    rdo.TotalGeracaoLiq = kwh.ToString("N0", ptBr);
                    rdo.TotalPotLiqMedia = (kwh / 24m).ToString("N0", ptBr);
                    rdo.TotalAcumMesLiq = kwhMes.ToString("N0", ptBr);
                    System.Diagnostics.Debug.WriteLine($"[PopulateSubstationSection] Total Liq (BAO calculado): {rdo.TotalGeracaoLiq} kWh");
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("[PopulateSubstationSection] BAO não encontrado. Usando Fallback Repo.");
                    decimal liquidEnergy = 0m;
                    try
                    {
                        liquidEnergy = _energyRepo.GetLiquidEnergyByDate(date);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[PopulateSubstationSection] Fallback liquid repo falhou: {ex.Message}. Tentando energia bruta.");
                        try
                        {
                            liquidEnergy = _energyRepo.GetGrossEnergyByDate(date);
                        }
                        catch (Exception innerEx)
                        {
                            System.Diagnostics.Debug.WriteLine($"[PopulateSubstationSection] Fallback energia bruta também falhou: {innerEx.Message}");
                            liquidEnergy = 0m;
                        }
                    }

                    rdo.TotalGeracaoLiq = liquidEnergy > 0 ? liquidEnergy.ToString("N0", ptBr) : "-";
                    rdo.TotalPotLiqMedia = liquidEnergy > 0 ? (liquidEnergy / 24m).ToString("N0", ptBr) : "-";
                }

                // 1.3 ENERGIA CONSUMIDA (BAA)
                var baaTags = new[]
                {
                    "BAA_901_ACTIVE_ENERGY,_EXPORTED_MWH",
                    "BAA_902_ACTIVE_ENERGY,_EXPORTED_MWH",
                    "BAA_903_ACTIVE_ENERGY,_EXPORTED_MWH",
                    "BAA_904_ACTIVE_ENERGY,_EXPORTED_MWH"
                };

                double totalConsumoDia = 0;
                double totalConsumoAcumMes = 0;
                double totalConsumoMedidor = 0;
                bool hasConsumoReadings = false;

                for (int i = 0; i < baaTags.Length; i++)
                {
                    var tag = baaTags[i];
                    int baaIndex = i + 1;

                    var curVal = GetTagValue(tag);
                    if (curVal.HasValue)
                    {
                        System.Diagnostics.Debug.WriteLine($"[PopulateSubstationSection] BAA Encontrado: {tag} = {curVal}");
                        hasConsumoReadings = true;
                        
                        string medidorProp = $"Baa90{baaIndex}Medidor";
                        SetProp(rdo, medidorProp, curVal.Value.ToString("F2", ptBr));
                        totalConsumoMedidor += curVal.Value;

                        var prevVal = GetPrevTagValue(tag);
                        double baselinePrev = prevVal ?? 0.0;
                        double consumoDia = curVal.Value - baselinePrev;
                        if (consumoDia < 0) consumoDia = 0;

                        string consumoProp = $"Baa90{baaIndex}Consumo";
                        SetProp(rdo, consumoProp, consumoDia.ToString("F2", ptBr));

                        string potProp = $"Baa90{baaIndex}PotMedia";
                        SetProp(rdo, potProp, (consumoDia / 24.0).ToString("F0", ptBr));

                        var lastMonthVal = GetLastMonthTagValue(tag);
                        double baselineMonth = lastMonthVal ?? 0.0;
                        double acumMes = curVal.Value - baselineMonth;
                        if (acumMes < 0) acumMes = 0;

                        string acumProp = $"Baa90{baaIndex}AcumMes";
                        SetProp(rdo, acumProp, acumMes.ToString("F0", ptBr));
                        totalConsumoAcumMes += acumMes;
                        totalConsumoDia += consumoDia;
                    }
                }

                if (hasConsumoReadings)
                {
                    rdo.TotalConsumoMwh = totalConsumoDia.ToString("F0", ptBr);
                    rdo.TotalConsumoPotMedia = (totalConsumoDia / 24.0).ToString("F0", ptBr);
                    rdo.TotalConsumoAcumMes = totalConsumoAcumMes.ToString("F0", ptBr);
                    rdo.TotalConsumoMedidor = totalConsumoMedidor.ToString("F2", ptBr);

                    // Regra: Acumulado Líquido do mês = Acumulado Bruto (1.1) - Consumo Acumulado (1.3)
                    // com piso em zero para evitar valores negativos.
                    if (decimal.TryParse(rdo.TotalAcumMes, System.Globalization.NumberStyles.Any, ptBr, out var brutoAcumMesKwh))
                    {
                        var liqAcumMesKwh = Math.Max(0m, brutoAcumMesKwh - (decimal)totalConsumoAcumMes);
                        rdo.TotalAcumMesLiq = liqAcumMesKwh.ToString("N0", ptBr);
                    }
                }

                // BAE 901 (Standby Alimentador Concessionaria)
                var baeTag = "BAE_901_ACTIVE_ENERGY_(Alimentador Concessionaria),_MWH";
                var baeVal = GetTagValue(baeTag);
                if (baeVal.HasValue)
                {
                    var baePrev = GetPrevTagValue(baeTag);
                    var baeMonth = GetLastMonthTagValue(baeTag);
                    rdo.Bae901Final = baeVal.Value.ToString("F2", ptBr);
                    
                    double baselinePrev = baePrev ?? 0.0;
                    rdo.Bae901Inicial = baselinePrev.ToString("F2", ptBr);
                    double baeConsumo = Math.Max(0, baeVal.Value - baselinePrev);
                    rdo.Bae901Consumo = baeConsumo.ToString("F2", ptBr);
                    rdo.Bae901PotMedia = (baeConsumo / 24.0).ToString("F3", ptBr);

                    double baselineMonth = baeMonth ?? 0.0;
                    double baeAcum = Math.Max(0, baeVal.Value - baselineMonth);
                    rdo.Bae901AcumMes = baeAcum.ToString("F2", ptBr);
                }

                System.Diagnostics.Debug.WriteLine($"[PopulateSubstationSection] Concluído com sucesso.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[PopulateSubstationSection] ERRO: {ex.Message}");
                if (string.IsNullOrWhiteSpace(rdo.TotalGeracaoLiq)) rdo.TotalGeracaoLiq = "-";
                if (string.IsNullOrWhiteSpace(rdo.TotalPotLiqMedia)) rdo.TotalPotLiqMedia = "-";
                if (string.IsNullOrWhiteSpace(rdo.TotalAcumMesLiq)) rdo.TotalAcumMesLiq = "-";
                if (string.IsNullOrWhiteSpace(rdo.TotalConsumoMwh)) rdo.TotalConsumoMwh = "-";
                if (string.IsNullOrWhiteSpace(rdo.TotalConsumoPotMedia)) rdo.TotalConsumoPotMedia = "-";
                if (string.IsNullOrWhiteSpace(rdo.TotalConsumoAcumMes)) rdo.TotalConsumoAcumMes = "-";
                if (string.IsNullOrWhiteSpace(rdo.TotalConsumoMedidor)) rdo.TotalConsumoMedidor = "-";
            }
        }

        private void SetProp(object target, string propName, object value)
        {
            var prop = target.GetType().GetProperty(propName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
             if (prop == null)
             {
                 prop = target.GetType()
                     .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                     .FirstOrDefault(p =>
                     {
                         var attr = p.GetCustomAttribute<System.Text.Json.Serialization.JsonPropertyNameAttribute>();
                         return attr != null && string.Equals(attr.Name, propName, StringComparison.OrdinalIgnoreCase);
                     });
             }
             if (prop != null && prop.CanWrite)
             {
                 prop.SetValue(target, value);
             }
        }

        /// <summary>
        /// SEÇÃO 2: COMBUSTÍVEL
        /// </summary>
        private async Task PopulateFuelSection(
            RdoDto rdo, 
            List<GeneratorReading> generators, 
            Dictionary<int, GeneratorReading> prevReadings,
            Dictionary<int, GeneratorReading> lastMonthReadings,
            List<MidnightReadingValue> readings, 
            Dictionary<string, (double? num, string txt)> prevTags,
            Dictionary<string, double?> lastMonthTags,
            DateTime date)
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"[PopulateFuelSection] Iniciando população de Combustíveis...");

                // 2.1 CONSUMO INDIVIDUAL
                if (generators != null && generators.Count > 0)
                {
                    System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] PopulateFuelSection: Processando {generators.Count} geradores para combustível.");
                    rdo.CombustiveisUg = new List<CombustivelUgDto>();
                    foreach (var gen in generators.OrderBy(g => g.GeneratorNumber))
                    {
                        var comb = new CombustivelUgDto
                        {
                            Id = gen.GeneratorNumber,
                            Nome = $"UG-{gen.GeneratorNumber:D2}"
                        };

                        // DEBUG LOGGING
                        System.Diagnostics.Debug.WriteLine($"[UG-{gen.GeneratorNumber:D2}] Raw Data: Flux={gen.Fluxometro_KG}, Lavagem={gen.LavagemTurbina}");
                        System.Diagnostics.Debug.WriteLine($"[UG-{gen.GeneratorNumber:D2}] Partidas (DB): {gen.NumeroPartidas} -> DTO: {comb.WoisSum}"); // WoisSum is string, wait. 

                        var prev = prevReadings.ContainsKey(gen.GeneratorNumber) ? prevReadings[gen.GeneratorNumber] : null;
                        var lastMonth = lastMonthReadings.ContainsKey(gen.GeneratorNumber) ? lastMonthReadings[gen.GeneratorNumber] : null;

                        if (prev == null) System.Diagnostics.Debug.WriteLine($"[UG-{gen.GeneratorNumber:D2}] LEITURA ANTERIOR (ONTEM) NÃO ENCONTRADA.");
                        else System.Diagnostics.Debug.WriteLine($"[UG-{gen.GeneratorNumber:D2}] Leitura Anterior encontrada. S01: {prev.ConsumoCombustivel_S01}");

                        if (lastMonth == null) System.Diagnostics.Debug.WriteLine($"[UG-{gen.GeneratorNumber:D2}] LEITURA MÊS ANTERIOR NÃO ENCONTRADA.");

                        // WOIS (Kg) SUM cumul = Hoje(S01) - Ontem(S01)
                        // Se não existe referência anterior, trata como 0 (primeiro dia)
                        decimal wois = 0;
                        if (gen.ConsumoCombustivel_S01.HasValue)
                        {
                            decimal baselineS01 = prev?.ConsumoCombustivel_S01 != null ? prev.ConsumoCombustivel_S01.Value : 0m;
                            wois = gen.ConsumoCombustivel_S01.Value - baselineS01;
                            if (wois < 0) wois = 0;
                            System.Diagnostics.Debug.WriteLine($"[UG-{gen.GeneratorNumber:D2}] WOIS Calc: {gen.ConsumoCombustivel_S01.Value} - {baselineS01} = {wois}");
                        }
                        else
                        {
                             System.Diagnostics.Debug.WriteLine($"[UG-{gen.GeneratorNumber:D2}] WOIS Calc FAILED. Hoje: {gen.ConsumoCombustivel_S01}");
                        }
                        comb.WoisSum = wois > 0 ? wois.ToString("N2", new System.Globalization.CultureInfo("pt-BR")) : "-";

                        // Acumulado S01 do mês usado somente para SFOC acumulado.
                        decimal combustivelAcumS01 = 0;
                        if (gen.ConsumoCombustivel_S01.HasValue)
                        {
                            decimal baselineS01Month = lastMonth?.ConsumoCombustivel_S01 != null ? lastMonth.ConsumoCombustivel_S01.Value : 0m;
                            combustivelAcumS01 = gen.ConsumoCombustivel_S01.Value - baselineS01Month;
                            if (combustivelAcumS01 < 0) combustivelAcumS01 = 0;
                        }

                        // Acumulado Fluxometro: leitura bruta do Fluxometro Engine.
                        decimal medidor = gen.Fluxometro_KG ?? 0m;
                        if (gen.ConsumoCombustivel_S01.HasValue)
                        {
                            decimal baselineS01Month = lastMonth?.ConsumoCombustivel_S01 != null ? lastMonth.ConsumoCombustivel_S01.Value : 0m;
                            System.Diagnostics.Debug.WriteLine($"[UG-{gen.GeneratorNumber:D2}] AcumS01 Calc: {gen.ConsumoCombustivel_S01.Value} - {baselineS01Month} = {combustivelAcumS01}");
                        }
                            comb.Medidor = medidor.ToString("N2", new System.Globalization.CultureInfo("pt-BR"));
                        
                        // Fluxometro Medio (kg): WOIS / 24h.
                        comb.FluxAcum = (wois > 0m ? (wois / 24m).ToString("N2", new System.Globalization.CultureInfo("pt-BR")) : "-");

                        // Geração Diária para SFOC
                        decimal geracaoDia = 0;
                        if (gen.Gen_kWh.HasValue && prev?.Gen_kWh != null)
                        {
                            geracaoDia = gen.Gen_kWh.Value - prev.Gen_kWh.Value;
                            if (geracaoDia < 0) geracaoDia = 0;
                        }

                        // SFOC Diário = WOIS / Geração Dia
                        if (wois > 0 && geracaoDia > 0)
                        {
                            comb.Sfoc = (wois / geracaoDia * 1000).ToString("F3"); // kg/kWh -> g/kWh? WOIS é kg? 
                            // RDO pede g/kWh? Se WOIS é kg e Gen é kWh, resultado é kg/kWh. Para g/kWh * 1000.
                            // Mas CalculationService valida 220-300 range, que é g/kWh.
                            // Então WOIS (kg) / Gen (kWh) * 1000 = g/kWh.
                            comb.Sfoc = _calculationService.CalculateSfocWithValidation(comb.Id, (double)wois, (double)geracaoDia, false);
                        }
                        else
                        {
                            comb.Sfoc = "-";
                        }

                        // SFOC Acumulado = Medidor (kg) / Acumulado Mês (kWh)
                        decimal acumMesGen = 0;
                        if (gen.Gen_kWh.HasValue && lastMonth?.Gen_kWh != null)
                        {
                            acumMesGen = gen.Gen_kWh.Value - lastMonth.Gen_kWh.Value;
                        }

                        if (combustivelAcumS01 > 0 && acumMesGen > 0)
                        {
                            comb.SfocAcum = _calculationService.CalculateSfocWithValidation(comb.Id, (double)combustivelAcumS01, (double)acumMesGen, true);
                        }
                        else 
                        {
                             comb.SfocAcum = 0d.ToString("F3", new System.Globalization.CultureInfo("pt-BR"));
                             System.Diagnostics.Debug.WriteLine($"[UG-{gen.GeneratorNumber:D2}] SFOC Acumulado baseline 0 (AcumS01={combustivelAcumS01}, AcumMesGen={acumMesGen}).");
                        }

                        var ugMatch = rdo.Ugs?.FirstOrDefault(u => u.Id == gen.GeneratorNumber);
                        if (ugMatch != null)
                        {
                            System.Diagnostics.Debug.WriteLine($"[PopulateFuelSection][UG-{gen.GeneratorNumber:D2}] Medidor={comb.Medidor} | SFOC Acum={comb.SfocAcum} | Motivo={ugMatch.Motivo} | Previsão={ugMatch.PrevisaoRetorno}");
                        }

                        rdo.CombustiveisUg.Add(comb);
                    }
                }

                // 2.2 FLUXÔMETRO GERAL 
                // Somar Medidor (Deltas) ou Fluxometros (Totais)?
                // RDO costuma ter totalizadores.                // TOTAIS DA SEÇÃO COMBUSTÍVEIS
                decimal totalWois = rdo.CombustiveisUg.Sum(c => decimal.TryParse(c.WoisSum, System.Globalization.NumberStyles.Any, new System.Globalization.CultureInfo("pt-BR"), out decimal v) ? v : 0);
                decimal totalMedidorLíquido = rdo.CombustiveisUg.Sum(c => decimal.TryParse(c.Medidor, System.Globalization.NumberStyles.Any, new System.Globalization.CultureInfo("pt-BR"), out decimal v) ? v : 0);
                
                rdo.TotalCombWois = totalWois.ToString("N0", new System.Globalization.CultureInfo("pt-BR"));
                rdo.TotalCombMedidor = totalMedidorLíquido.ToString("N0", new System.Globalization.CultureInfo("pt-BR"));
                
                // NOTA: Conforme solicitado pelo usuário, a linha Total é somatório de cada coluna 
                // exceto 'Acumulado Fluxometro'.

                // DEBUG: Feeder Check
                var feederHfoReading = readings?.FirstOrDefault(r => r.TagName.Contains("FEEDER_HFO") || r.TagName.Contains("Feeder HFO"));
                System.Diagnostics.Debug.WriteLine($"[PopulateFuelSection] Feeder HFO Tag Search: {(feederHfoReading != null ? feederHfoReading.TagName + "=" + feederHfoReading.CurrentDayValue : "NOT FOUND")}");

                decimal totalMedidor = rdo.CombustiveisUg.Sum(c => decimal.TryParse(c.Medidor, System.Globalization.NumberStyles.Any, new System.Globalization.CultureInfo("pt-BR"), out decimal v) ? v : 0);
                rdo.TotalCombMedidor = totalMedidor.ToString("N2", new System.Globalization.CultureInfo("pt-BR"));
                
                decimal totalFlux = generators?.Sum(g => g.Fluxometro_KG ?? 0) ?? 0;

                // Feeder HFO - NOVO: Usar tag específica e dividir por 1000 conforme solicitado
                var feederTag = "FEEDER_HFO_CUMUL.,_KG";
                var feederVal = readings?.FirstOrDefault(r => r.TagName == feederTag)?.CurrentDayValue;
                
                System.Diagnostics.Debug.WriteLine($"[PopulateFuelSection][FeederHFO] Tag: {feederTag}, CurrentValue: {feederVal}, PrevTags!=null: {prevTags != null}, PrevTags.Count: {prevTags?.Count ?? 0}");
                
                if (feederVal.HasValue)
                {
                    rdo.FeederHfoFinal = feederVal.Value.ToString("N2", new System.Globalization.CultureInfo("pt-BR"));
                    System.Diagnostics.Debug.WriteLine($"[PopulateFuelSection][FeederHFO] FeederHfoFinal = {rdo.FeederHfoFinal}");
                    
                    if (prevTags != null && prevTags.ContainsKey(feederTag))
                    {
                        var prevFeeder = prevTags[feederTag].num;
                        System.Diagnostics.Debug.WriteLine($"[PopulateFuelSection][FeederHFO] prevFeeder.Value = {prevFeeder}");
                        
                        if (prevFeeder.HasValue)
                        {
                            rdo.FeederHfoInicial = prevFeeder.Value.ToString("N2", new System.Globalization.CultureInfo("pt-BR"));
                            double deltaFeeder = feederVal.Value - prevFeeder.Value;
                            if (deltaFeeder < 0) deltaFeeder = 0;
                            rdo.FeederHfoConsumo = deltaFeeder.ToString("N2", new System.Globalization.CultureInfo("pt-BR"));
                            System.Diagnostics.Debug.WriteLine($"[PopulateFuelSection][FeederHFO] ✓ CONSUMO CALCULADO: {rdo.FeederHfoConsumo} (delta={deltaFeeder}, feederVal={feederVal.Value}, prevFeeder={prevFeeder.Value})");
                        }
                        else
                        {
                            System.Diagnostics.Debug.WriteLine($"[PopulateFuelSection][FeederHFO] ✗ prevFeeder.HasValue = FALSE - CONSUMO NÃO ATRIBUÍDO");
                        }
                    }
                    else
                    {
                        rdo.FeederHfoInicial = rdo.FeederHfoFinal;
                        rdo.FeederHfoConsumo = 0d.ToString("N2", new System.Globalization.CultureInfo("pt-BR"));
                        System.Diagnostics.Debug.WriteLine("[PopulateFuelSection][FeederHFO] Sem leitura anterior. Consumo do dia definido para 0.");
                    }

                    if (lastMonthTags != null && lastMonthTags.ContainsKey(feederTag))
                    {
                        var lastMonthFeeder = lastMonthTags[feederTag];
                        if (lastMonthFeeder.HasValue)
                        {
                            double acumFeeder = feederVal.Value - lastMonthFeeder.Value;
                            if (acumFeeder < 0) acumFeeder = 0;
                            rdo.FeederHfoAcumMes = acumFeeder.ToString("N2", new System.Globalization.CultureInfo("pt-BR"));
                        }
                    }
                    else
                    {
                        rdo.FeederHfoAcumMes = 0d.ToString("N2", new System.Globalization.CultureInfo("pt-BR"));
                        System.Diagnostics.Debug.WriteLine("[PopulateFuelSection][FeederHFO] Sem referência mês anterior. Acumulado definido para 0.");
                    }
                }
                else
                {
                    // Fallback para soma dos motores se tag específica não existir
                    rdo.FeederHfoConsumo = totalFlux > 0 ? totalFlux.ToString("N2", new System.Globalization.CultureInfo("pt-BR")) : "-";
                    System.Diagnostics.Debug.WriteLine($"[PopulateFuelSection][FeederHFO] ⚠️  FALLBACK: feederVal não tem valor, usando totalFlux = {rdo.FeederHfoConsumo}");
                }
                
                System.Diagnostics.Debug.WriteLine($"[PopulateFuelSection][FeederHFO] FINAL: FeederHfoConsumo = '{rdo.FeederHfoConsumo}'");
                
                // 2.3 ESTOQUE (HFO & LFO TANKS DETALHADO)
                // Valores fixos para lastro dos tanques (m3)
                // HFO Storage 1 & 2: 250 | Settling: 40 | Daily: 60 | LFO: 24
                double? GetReadingValue(params string[] tagNames)
                {
                    if (tagNames == null || tagNames.Length == 0) return null;
                    foreach (var tagName in tagNames)
                    {
                        if (string.IsNullOrWhiteSpace(tagName)) continue;
                        var val = readings?.FirstOrDefault(r => r.TagName == tagName)?.CurrentDayValue;
                        if (val.HasValue) return val;
                    }
                    return null;
                }

                double? GetPrevTagValue(params string[] tagNames)
                {
                    if (prevTags == null) return null;
                    foreach (var tagName in tagNames)
                    {
                        if (prevTags.TryGetValue(tagName, out var previousTag) && previousTag.num.HasValue)
                        {
                            return previousTag.num;
                        }
                    }
                    return null;
                }

                var detailedTanks = new[] {
                    (Tag: "HFO_STORAGE_TANK_1_LEVEL,_M³", RuleTag: "HFO_STORAGE_TANK_1_LEVEL,_(RULE)_M³", PropFinal: "HfoTq1WoisFinal", PropInitial: "HfoTq1WoisInicial", PropVol: "HfoTq1Vol", PropLastro: "HfoTq1Lastro", PropReguaFinal: "HfoTq1Regua", PropReguaInitial: "HfoTq1ReguaInicial", Lastro: 250.0),
                    (Tag: "HFO_STORAGE_TANK_2_LEVEL,_M³", RuleTag: "HFO_STORAGE_TANK_2_LEVEL,_(RULE)_M³", PropFinal: "HfoTq2WoisFinal", PropInitial: "HfoTq2WoisInicial", PropVol: "HfoTq2Vol", PropLastro: "HfoTq2Lastro", PropReguaFinal: "HfoTq2Regua", PropReguaInitial: "HfoTq2ReguaInicial", Lastro: 250.0),
                    (Tag: "HFO_BUFFER_TANK_LEVEL,_M³", RuleTag: "HFO_BUFFER_TANK_LEVEL,_(RULE)_M³", PropFinal: "HfoTqIntTotal", PropInitial: "HfoTqIntInicial", PropVol: "HfoTqIntVol", PropLastro: "HfoTqIntLastro", PropReguaFinal: "HfoTqIntReguaFinal", PropReguaInitial: "HfoTqIntReguaInicial", Lastro: 40.0),
                    (Tag: "HFO_DAY_TANK_LEVEL,_M³", RuleTag: "HFO_DAY_TANK_LEVEL,_(RULE)_M³", PropFinal: "HfoTqDiaTotal", PropInitial: "HfoTqDiaInicial", PropVol: "HfoTqDiaVol", PropLastro: "HfoTqDiaLastro", PropReguaFinal: "HfoTqDiaReguaFinal", PropReguaInitial: "HfoTqDiaReguaInicial", Lastro: 60.0)
                };

                double totalHfoM3 = 0;
                double totalHfoLastro = 0;
                double totalHfoVol = 0;
                double totalHfoWoisInicial = 0;
                double totalHfoRegua = 0;
                double totalHfoReguaInicial = 0;
                bool hasHfo = false;

                foreach (var tank in detailedTanks)
                {
                    string[] woisTags = tank.Tag switch
                    {
                        "HFO_STORAGE_TANK_1_LEVEL,_M³" => new[] { "HFO_STORAGE_TANK_1_LEVEL,_M³", "HFO_STORAGE_TANK_1_LEVEL,_M3", "HFO_STORAGE_TANK_1_LEVEL,_KG" },
                        "HFO_STORAGE_TANK_2_LEVEL,_M³" => new[] { "HFO_STORAGE_TANK_2_LEVEL,_M³", "HFO_STORAGE_TANK_2_LEVEL,_M3", "HFO_STORAGE_TANK_2_LEVEL,_KG" },
                        "HFO_BUFFER_TANK_LEVEL,_M³" => new[] { "HFO_BUFFER_TANK_LEVEL,_M³", "HFO_BUFFER__TANK_LEVEL,_M³", "HFO_INTERMEDIATE_TANK_LEVEL,_M³", "HFO_INTERMEDIATE_TANK_LEVEL,_KG" },
                        "HFO_DAY_TANK_LEVEL,_M³" => new[] { "HFO_DAY_TANK_LEVEL,_M³", "HFO_DAY__TANK_LEVEL,_M³", "HFO_DAILY_TANK_LEVEL,_M³", "HFO_DAILY_TANK_LEVEL,_KG" },
                        _ => new[] { tank.Tag }
                    };

                    string[] reguaTags = tank.RuleTag switch
                    {
                        "HFO_STORAGE_TANK_1_LEVEL,_(RULE)_M³" => new[] { "HFO_STORAGE_TANK_1_LEVEL,_(RULE)_M³", "HFO_STORAGE_TANK_1_LEVEL,_(RULE)_M3" },
                        "HFO_STORAGE_TANK_2_LEVEL,_(RULE)_M³" => new[] { "HFO_STORAGE_TANK_2_LEVEL,_(RULE)_M³", "HFO_STORAGE_TANK_2_LEVEL,_(RULE)_M3" },
                        "HFO_BUFFER_TANK_LEVEL,_(RULE)_M³" => new[] { "HFO_BUFFER_TANK_LEVEL,_(RULE)_M³", "HFO_BUFFER__TANK_LEVEL,_(RULE)_M³", "HFO_INTERMEDIATE_TANK_LEVEL,_(RULE)_M³" },
                        "HFO_DAY_TANK_LEVEL,_(RULE)_M³" => new[] { "HFO_DAY_TANK_LEVEL,_(RULE)_M³", "HFO_DAY__TANK_LEVEL,_(RULE)_M³", "HFO_DAILY_TANK_LEVEL,_(RULE)_M³" },
                        _ => new[] { tank.RuleTag }
                    };

                    // Lastro (valor fixo)
                    SetProp(rdo, tank.PropLastro, tank.Lastro.ToString("F2"));
                    totalHfoLastro += tank.Lastro;

                    // WOIS Final vem da leitura do tanque na data operacional
                    double? val = GetReadingValue(woisTags);

                    if (val.HasValue)
                    {
                        SetProp(rdo, tank.PropFinal, val.Value.ToString("F2"));
                        double volSemLastro = val.Value - tank.Lastro;
                        if (volSemLastro < 0) volSemLastro = 0;
                        SetProp(rdo, tank.PropVol, volSemLastro.ToString("F2"));
                        totalHfoM3 += val.Value;
                        totalHfoVol += volSemLastro;
                        hasHfo = true;

                        // Inicial (Ontem)
                        var prevVal = GetPrevTagValue(woisTags);
                        if (prevVal.HasValue)
                        {
                            SetProp(rdo, tank.PropInitial, prevVal.Value.ToString("F2"));
                            totalHfoWoisInicial += prevVal.Value;
                        }
                    }

                    // RÉGUA FINAL / INICIAL
                    var reguaFinal = GetReadingValue(reguaTags);
                    if (reguaFinal.HasValue)
                    {
                        SetProp(rdo, tank.PropReguaFinal, reguaFinal.Value.ToString("F2"));
                        totalHfoRegua += reguaFinal.Value;
                    }

                    var reguaInicial = GetPrevTagValue(reguaTags);
                    if (reguaInicial.HasValue)
                    {
                        SetProp(rdo, tank.PropReguaInitial, reguaInicial.Value.ToString("F2"));
                        totalHfoReguaInicial += reguaInicial.Value;
                    }
                }

                if (hasHfo)
                {
                    rdo.TotalHfoWoisFinal = totalHfoM3.ToString("F2");
                    rdo.TotalHfoWoisInicial = totalHfoWoisInicial > 0 ? totalHfoWoisInicial.ToString("F2") : "-";
                    rdo.TotalHfoLastro = totalHfoLastro.ToString("F2");
                    rdo.TotalHfoVol = totalHfoVol.ToString("F2");
                    rdo.TotalHfoRegua = totalHfoRegua > 0 ? totalHfoRegua.ToString("F2") : "-";
                    rdo.TotalHfoReguaInicial = totalHfoReguaInicial > 0 ? totalHfoReguaInicial.ToString("F2") : "-";
                }
                else
                {
                    var stockFuel = _fuelRepo.GetFuelStockByDate(date);
                    rdo.TotalHfoWoisFinal = stockFuel > 0 ? stockFuel.ToString("F2") : "-";
                    totalHfoM3 = (double)(stockFuel);
                }

                // LFO - Tanque principal
                const double lfoLastro = 24.0;
                string lfoWoisTag = "LFO_STORANGE_TANK_LEVEL,_M³";
                string lfoWoisTagAlt = "LFO_STORAGE_TANK_LEVEL,_M³";
                string lfoReguaTag = "LFO_STORAGE_TANK_LEVEL,_(RULE)_M³";
                string lfoReguaTagAlt = "LFO_STORANGE_TANK_LEVEL,_(RULE)_M³";

                SetProp(rdo, "LfoTqLastro", lfoLastro.ToString("F2"));
                rdo.TotalLfoLastro = lfoLastro.ToString("F2");

                var lfoFinal = GetReadingValue(lfoWoisTag, lfoWoisTagAlt);
                if (lfoFinal.HasValue)
                {
                    SetProp(rdo, "LfoTqWoisFinal", lfoFinal.Value.ToString("F2"));
                    rdo.TotalLfoWoisFinal = lfoFinal.Value.ToString("F2");

                    double lfoVolSemLastro = lfoFinal.Value - lfoLastro;
                    if (lfoVolSemLastro < 0) lfoVolSemLastro = 0;
                    SetProp(rdo, "LfoTqVol", lfoVolSemLastro.ToString("F2"));
                    rdo.TotalLfoVol = lfoVolSemLastro.ToString("F2");
                }

                var lfoInicial = GetPrevTagValue(lfoWoisTag, lfoWoisTagAlt);
                if (lfoInicial.HasValue)
                {
                    SetProp(rdo, "LfoTqWoisInicial", lfoInicial.Value.ToString("F2"));
                    rdo.TotalLfoWoisInicial = lfoInicial.Value.ToString("F2");
                }

                var lfoReguaFinal = GetReadingValue(lfoReguaTag, lfoReguaTagAlt);
                if (lfoReguaFinal.HasValue)
                {
                    SetProp(rdo, "LfoTqReguaFinal", lfoReguaFinal.Value.ToString("F2"));
                    rdo.TotalLfoRegua = lfoReguaFinal.Value.ToString("F2");
                }

                var lfoReguaInicial = GetPrevTagValue(lfoReguaTag, lfoReguaTagAlt);
                if (lfoReguaInicial.HasValue)
                {
                    SetProp(rdo, "LfoTqReguaInicial", lfoReguaInicial.Value.ToString("F2"));
                    rdo.TotalLfoReguaInicial = lfoReguaInicial.Value.ToString("F2");
                }

                // Autonomia (regra Excel): Dias = (Vol s/ lastro / quantidade de UGs) / 42
                int totalUgs = (generators?.Count ?? 0) > 0 ? generators!.Count : (rdo.Ugs?.Count ?? 20);
                if (totalHfoVol > 0 && totalUgs > 0)
                {
                    decimal autonomiaDias = ((decimal)totalHfoVol / totalUgs) / 42m;
                    decimal autonomiaHoras = autonomiaDias * 24m;
                    rdo.TotalHfoAutonomia = autonomiaHoras.ToString("N2", new System.Globalization.CultureInfo("pt-BR"));
                    rdo.TotalHfoAutonomiaDisplay = rdo.TotalHfoAutonomia;
                    rdo.TotalHfoAutonomiaDias = autonomiaDias.ToString("N2", new System.Globalization.CultureInfo("pt-BR"));
                }
                else
                {
                    rdo.TotalHfoAutonomia = "-";
                    rdo.TotalHfoAutonomiaDisplay = "-";
                    rdo.TotalHfoAutonomiaDias = "-";
                }

                PopulateSfocSummaryFields(rdo, new System.Globalization.CultureInfo("pt-BR"));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[PopulateFuelSection] ERRO CRÍTICO: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private void PopulateSfocSummaryFields(RdoDto rdo, CultureInfo culture)
        {
            try
            {
                if (rdo == null)
                {
                    return;
                }

                if (rdo.CombustiveisUg == null || rdo.CombustiveisUg.Count == 0)
                {
                    rdo.MaiorSfocDia = "-";
                    rdo.MenorSfocDia = "-";
                    rdo.MaiorSfocAcumMes = "-";
                    rdo.MenorSfocAcumMes = "-";
                    return;
                }

                var sfocDiaValues = rdo.CombustiveisUg
                    .Select(c => TryParsePositive(c.Sfoc, culture))
                    .Where(v => v.HasValue)
                    .Select(v => v!.Value)
                    .ToList();

                var sfocAcumValues = rdo.CombustiveisUg
                    .Select(c => TryParsePositive(c.SfocAcum, culture))
                    .Where(v => v.HasValue)
                    .Select(v => v!.Value)
                    .ToList();

                if (sfocDiaValues.Count > 0)
                {
                    rdo.MaiorSfocDia = sfocDiaValues.Max().ToString("N3", culture);
                    rdo.MenorSfocDia = sfocDiaValues.Min().ToString("N3", culture);
                }
                else
                {
                    rdo.MaiorSfocDia = "-";
                    rdo.MenorSfocDia = "-";
                }

                if (sfocAcumValues.Count > 0)
                {
                    rdo.MaiorSfocAcumMes = sfocAcumValues.Max().ToString("N3", culture);
                    rdo.MenorSfocAcumMes = sfocAcumValues.Min().ToString("N3", culture);
                }
                else
                {
                    rdo.MaiorSfocAcumMes = "-";
                    rdo.MenorSfocAcumMes = "-";
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] PopulateSfocSummaryFields erro: {ex.Message}");
                rdo.MaiorSfocDia = "-";
                rdo.MenorSfocDia = "-";
                rdo.MaiorSfocAcumMes = "-";
                rdo.MenorSfocAcumMes = "-";
            }
        }

        private static decimal? TryParsePositive(string value, CultureInfo culture)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            if (value.Equals("-", StringComparison.OrdinalIgnoreCase) ||
                value.Equals("n/a", StringComparison.OrdinalIgnoreCase))
                return null;

            if (decimal.TryParse(value, NumberStyles.Any, culture, out var parsed) && parsed > 0m)
                return parsed;

            return null;
        }

        private static bool IsMissingNumericString(string? value, CultureInfo culture)
        {
            if (string.IsNullOrWhiteSpace(value) || value == "-")
                return true;

            if (decimal.TryParse(value, NumberStyles.Any, culture, out var parsed))
                return parsed <= 0m;

            return true;
        }

        private void LogCriticalSnapshotDifferences(
            DateTime operationalDate,
            RdoSnapshotGeralDto consolidated,
            RdoSnapshotGeralDto? preview)
        {
            if (preview == null)
                return;

            void LogIfMissing(string label, decimal? consolidatedValue, decimal? previewValue)
            {
                var cons = consolidatedValue ?? 0m;
                var prev = previewValue ?? 0m;

                if (cons <= 0m && prev > 0m)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"[RdoDataPopulationService][SnapshotDiff] {operationalDate:dd/MM/yyyy} campo={label} consolidado={cons} preview={prev}");
                }
            }

            LogIfMissing("total_hfo_sfoc_kg_mwh", consolidated.TotalHfoSfocKgMwh ?? consolidated.TotalHfoSfoc, preview.TotalHfoSfocKgMwh ?? preview.TotalHfoSfoc);
            LogIfMissing("feeder_hfo_consumo_kg", consolidated.FeederHfoConsumoKg, preview.FeederHfoConsumoKg);
            LogIfMissing("hfo_tq1_regua_final", consolidated.HfoTq1ReguaFinal, preview.HfoTq1ReguaFinal);
            LogIfMissing("hfo_tq1_regua_inicial", consolidated.HfoTq1ReguaInicial, preview.HfoTq1ReguaInicial);
            LogIfMissing("total_hfo_regua", consolidated.TotalHfoRegua, preview.TotalHfoRegua);
            LogIfMissing("total_hfo_regua_inicial", consolidated.TotalHfoReguaInicial, preview.TotalHfoReguaInicial);
            LogIfMissing("total_lfo_regua", consolidated.TotalLfoRegua, preview.TotalLfoRegua);
            LogIfMissing("total_lfo_regua_inicial", consolidated.TotalLfoReguaInicial, preview.TotalLfoReguaInicial);
            LogIfMissing("total_lub_consumido_kg", consolidated.TotalLubConsumidoKg, preview.TotalLubConsumidoKg);
            LogIfMissing("corp_lub_sloc", consolidated.CorpLubSloc, preview.CorpLubSloc);
            LogIfMissing("corp_lub_consumo_dia", consolidated.CorpLubConsumoDia, preview.CorpLubConsumoDia);
        }

        private static void AssignIfMissingFromPreview(
            Func<string> getTarget,
            Action<string> setTarget,
            decimal? previewValue,
            string format,
            CultureInfo culture)
        {
            var target = getTarget();
            if (!IsMissingNumericString(target, culture))
                return;

            if (!previewValue.HasValue || previewValue.Value <= 0m)
                return;

            setTarget(previewValue.Value.ToString(format, culture));
        }

        private void ApplyConsolidatedPreviewFallback(
            RdoDto rdo,
            RdoSnapshotGeralDto? previewSnapshot,
            CultureInfo ptBr)
        {
            if (previewSnapshot == null)
                return;

            AssignIfMissingFromPreview(() => rdo.FeederHfoConsumo, v => rdo.FeederHfoConsumo = v, previewSnapshot.FeederHfoConsumoKg, "N2", ptBr);
            AssignIfMissingFromPreview(() => rdo.FeederHfoSfoc, v => rdo.FeederHfoSfoc = v, previewSnapshot.TotalHfoSfocKgMwh ?? previewSnapshot.TotalHfoSfoc, "N3", ptBr);

            AssignIfMissingFromPreview(() => rdo.HfoTq1Regua, v => rdo.HfoTq1Regua = v, previewSnapshot.HfoTq1ReguaFinal, "N2", ptBr);
            AssignIfMissingFromPreview(() => rdo.HfoTq1ReguaInicial, v => rdo.HfoTq1ReguaInicial = v, previewSnapshot.HfoTq1ReguaInicial, "N2", ptBr);
            AssignIfMissingFromPreview(() => rdo.HfoTq2Regua, v => rdo.HfoTq2Regua = v, previewSnapshot.HfoTq2ReguaFinal, "N2", ptBr);
            AssignIfMissingFromPreview(() => rdo.HfoTq2ReguaInicial, v => rdo.HfoTq2ReguaInicial = v, previewSnapshot.HfoTq2ReguaInicial, "N2", ptBr);
            AssignIfMissingFromPreview(() => rdo.HfoTqIntReguaFinal, v => rdo.HfoTqIntReguaFinal = v, previewSnapshot.HfoTqIntReguaFinal, "N2", ptBr);
            AssignIfMissingFromPreview(() => rdo.HfoTqIntReguaInicial, v => rdo.HfoTqIntReguaInicial = v, previewSnapshot.HfoTqIntReguaInicial, "N2", ptBr);
            AssignIfMissingFromPreview(() => rdo.HfoTqDiaReguaFinal, v => rdo.HfoTqDiaReguaFinal = v, previewSnapshot.HfoTqDiaReguaFinal, "N2", ptBr);
            AssignIfMissingFromPreview(() => rdo.HfoTqDiaReguaInicial, v => rdo.HfoTqDiaReguaInicial = v, previewSnapshot.HfoTqDiaReguaInicial, "N2", ptBr);
            AssignIfMissingFromPreview(() => rdo.TotalHfoRegua, v => rdo.TotalHfoRegua = v, previewSnapshot.TotalHfoRegua, "N2", ptBr);
            AssignIfMissingFromPreview(() => rdo.TotalHfoReguaInicial, v => rdo.TotalHfoReguaInicial = v, previewSnapshot.TotalHfoReguaInicial, "N2", ptBr);

            AssignIfMissingFromPreview(() => rdo.LfoTqReguaFinal, v => rdo.LfoTqReguaFinal = v, previewSnapshot.LfoTqReguaFinal, "N2", ptBr);
            AssignIfMissingFromPreview(() => rdo.LfoTqReguaInicial, v => rdo.LfoTqReguaInicial = v, previewSnapshot.LfoTqReguaInicial, "N2", ptBr);
            AssignIfMissingFromPreview(() => rdo.TotalLfoRegua, v => rdo.TotalLfoRegua = v, previewSnapshot.TotalLfoRegua, "N2", ptBr);
            AssignIfMissingFromPreview(() => rdo.TotalLfoReguaInicial, v => rdo.TotalLfoReguaInicial = v, previewSnapshot.TotalLfoReguaInicial, "N2", ptBr);

            AssignIfMissingFromPreview(() => rdo.TotalLubConsumido, v => rdo.TotalLubConsumido = v, previewSnapshot.TotalLubConsumidoKg, "N0", ptBr);
            AssignIfMissingFromPreview(() => rdo.TotalCarterConsumoDia, v => rdo.TotalCarterConsumoDia = v, previewSnapshot.CorpLubConsumoDia, "N0", ptBr);
            AssignIfMissingFromPreview(() => rdo.TotalCarterRelacaoDia, v => rdo.TotalCarterRelacaoDia = v, previewSnapshot.CorpLubSloc, "N3", ptBr);
            AssignIfMissingFromPreview(() => rdo.TotalLubSloc, v => rdo.TotalLubSloc = v, previewSnapshot.TotalLubSloc, "N3", ptBr);

            if (IsMissingNumericString(rdo.CorpLubSloc, ptBr) && !IsMissingNumericString(rdo.TotalCarterRelacaoDia, ptBr))
            {
                rdo.CorpLubSloc = rdo.TotalCarterRelacaoDia;
            }

            // Se no consolidado o total de SFOC ficou sem valor e no preview existe, reaproveita.
            if (IsMissingNumericString(rdo.MaiorSfocDia, ptBr) &&
                decimal.TryParse(rdo.FeederHfoSfoc, NumberStyles.Any, ptBr, out var sfocPreview) && sfocPreview > 0m)
            {
                rdo.MaiorSfocDia = sfocPreview.ToString("N3", ptBr);
            }
            if (IsMissingNumericString(rdo.MenorSfocDia, ptBr) &&
                decimal.TryParse(rdo.FeederHfoSfoc, NumberStyles.Any, ptBr, out sfocPreview) && sfocPreview > 0m)
            {
                rdo.MenorSfocDia = sfocPreview.ToString("N3", ptBr);
            }
        }

        /// <summary>
        /// SEÇÃO 2.4: RECEBIMENTO DE COMBUSTÍVEL
        /// </summary>
        private async Task PopulateReceiptSection(
            RdoDto rdo,
            List<MidnightReadingValue> readings,
            Dictionary<string, (double? num, string txt)> prevTags,
            Dictionary<string, double?> lastMonthTags,
            DateTime date)
        {
            try
            {
                // Tags PAA (Fluxometros de Recebimento)
                // PAA 901 - 904 HFO (Kg)
                // PAA 904 LFO (m3)
                
                var paaConfig = new[]
                {
                    (Id: "paa_901", Tag: "PAA_901_HFO_CUMUL.UNLOADING,_KG", Label: "PAA 901"),
                    (Id: "paa_902", Tag: "PAA_902_HFO_CUMUL.UNLOADING,_KG", Label: "PAA 902"),
                    (Id: "paa_903", Tag: "PAA_903_HFO_CUMUL.UNLOADING,_KG", Label: "PAA 903"),
                    (Id: "paa_904", Tag: "PAA_904_HFO_CUMUL.UNLOADING,_KG", Label: "PAA 904"),
                    (Id: "paa_904_lfo", Tag: "PAA_904_LFO_CUMUL.UNLOADING,_M³", Label: "PAA 904 LFO")
                };

                List<string> GetTagCandidates(string baseTag)
                {
                    var tags = new List<string>();
                    if (string.IsNullOrWhiteSpace(baseTag)) return tags;

                    tags.Add(baseTag);

                    string recebimento = baseTag
                        .Replace("CUMUL.UNLOADING", "RECEBIMENTO")
                        .Replace("_M³", "_M3");
                    if (!tags.Contains(recebimento, StringComparer.OrdinalIgnoreCase))
                        tags.Add(recebimento);

                    string cumul = baseTag
                        .Replace("RECEBIMENTO", "CUMUL.UNLOADING")
                        .Replace("_M3", "_M³");
                    if (!tags.Contains(cumul, StringComparer.OrdinalIgnoreCase))
                        tags.Add(cumul);

                    return tags;
                }

                double? FindCurrentValue(IEnumerable<string> candidates)
                {
                    foreach (var tag in candidates)
                    {
                        var found = readings?.FirstOrDefault(r => string.Equals(r.TagName, tag, StringComparison.OrdinalIgnoreCase));
                        if (found?.CurrentDayValue.HasValue == true)
                            return found.CurrentDayValue.Value;
                    }
                    return null;
                }

                double? FindHistoricalValue(Dictionary<string, (double? num, string txt)> dict, DateTime refDate, IEnumerable<string> candidates)
                {
                    foreach (var tag in candidates)
                    {
                        if (dict != null && dict.TryGetValue(tag, out var historical) && historical.num.HasValue)
                            return historical.num.Value;

                        var (prevDb, _) = _midnightRepo.GetLastReadingValue(refDate, tag);
                        if (prevDb.HasValue)
                            return prevDb.Value;
                    }
                    return null;
                }

                double? FindLastMonthValue(Dictionary<string, double?> dict, IEnumerable<string> candidates)
                {
                    foreach (var tag in candidates)
                    {
                        if (dict != null && dict.TryGetValue(tag, out var monthValue) && monthValue.HasValue)
                            return monthValue.Value;
                    }
                    return null;
                }

                double totalHfoRec = 0;
                double totalLfoRec = 0;

                foreach (var item in paaConfig)
                {
                    var tagCandidates = GetTagCandidates(item.Tag);
                    var curVal = FindCurrentValue(tagCandidates);
                    
                    if (curVal.HasValue)
                    {
                        // 1. Leitura Final (Acumulado Hoje)
                        SetProp(rdo, $"{item.Id}_final", curVal.Value.ToString("F2"));

                        // 2. Leitura Inicial (Ontem)
                        double? prevVal = FindHistoricalValue(prevTags, date, tagCandidates);
                        
                        if (prevVal.HasValue)
                        {
                            SetProp(rdo, $"{item.Id}_inicial", prevVal.Value.ToString("F2"));
                            double recebido = curVal.Value - prevVal.Value;
                            if (recebido < 0) recebido = 0;
                            SetProp(rdo, $"{item.Id}_rec", recebido.ToString("F2"));
                            if (item.Id.Contains("lfo")) totalLfoRec += recebido;
                            else totalHfoRec += recebido;
                        }
                        else
                        {
                            SetProp(rdo, $"{item.Id}_inicial", curVal.Value.ToString("F2"));
                            SetProp(rdo, $"{item.Id}_rec", 0d.ToString("F2"));
                            System.Diagnostics.Debug.WriteLine($"[PopulateReceiptSection][{item.Id}] Sem leitura anterior. Recebimento do dia definido para 0.");
                        }

                        // 3. Acumulado Mês
                        var lastMonthVal = FindLastMonthValue(lastMonthTags, tagCandidates);
                        if (lastMonthVal.HasValue)
                        {
                            double acumMes = curVal.Value - lastMonthVal.Value;
                            if (acumMes < 0) acumMes = 0;
                            SetProp(rdo, $"{item.Id}_acum", acumMes.ToString("F2"));
                        }
                        else
                        {
                            SetProp(rdo, $"{item.Id}_acum", 0d.ToString("F2"));
                            System.Diagnostics.Debug.WriteLine($"[PopulateReceiptSection][{item.Id}] Sem referência mês anterior. Acumulado definido para 0.");
                        }

                        System.Diagnostics.Debug.WriteLine($"[PopulateReceiptSection][{item.Id}] Final={curVal.Value:F2}");
                    }
                }

                // DADOS MANUAIS (Caminhões e Volumes) com aliases e agregação HFO (DAX + BR)
                PopulateManualReceiptFromReadings(rdo, readings, new CultureInfo("pt-BR"));

                // Totais agregados para template corporativo
                if ((!decimal.TryParse(rdo.TotalHfoRec, NumberStyles.Any, new CultureInfo("pt-BR"), out var hfoRecManual) || hfoRecManual <= 0m) && totalHfoRec > 0)
                {
                    rdo.TotalHfoRec = totalHfoRec.ToString("N2", new CultureInfo("pt-BR"));
                }
                if ((!decimal.TryParse(rdo.Paa904LfoRec, NumberStyles.Any, new CultureInfo("pt-BR"), out var lfoRecManual) || lfoRecManual <= 0m) && totalLfoRec > 0)
                {
                    rdo.Paa904LfoRec = totalLfoRec.ToString("N2", new CultureInfo("pt-BR"));
                }

                if (decimal.TryParse(rdo.HfoVolumeMassico, NumberStyles.Any, new CultureInfo("pt-BR"), out var hfoNf) && hfoNf > 0m)
                {
                    rdo.TotalHfoRecebimentoNf = hfoNf.ToString("N2", new CultureInfo("pt-BR"));
                }

            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[PopulateReceiptSection] Erro: {ex.Message}");
            }
        }
        


        /// <summary>
        /// SEÇÃO 3: ÓLEO LUBRIFICANTE
        /// </summary>
        private async Task PopulateOilSection(
            RdoDto rdo, 
            List<GeneratorReading> generators, 
            Dictionary<int, GeneratorReading> prevReadings,
            Dictionary<int, GeneratorReading> lastMonthReadings,
            List<MidnightReadingValue> readings,
            Dictionary<string, (double? num, string txt)> prevTags,
            DateTime date,
            int sessionId)
        {
            try
            {
                // DEBUG: Stock Lub Check
                System.Diagnostics.Debug.WriteLine($"[PopulateOilSection] Iniciando. Readings Count: {readings?.Count ?? 0}");
                if (readings != null)
                {
                    var lubTags = readings.Where(r => r.TagName.Contains("LUB") || r.TagName.Contains("LO_")).ToList();
                    foreach (var t in lubTags) System.Diagnostics.Debug.WriteLine($"[PopulateOilSection] Found Lub Tag: {t.TagName} = {t.CurrentDayValue}");
                }

                decimal totalConsumoL = 0;
                var consumoReposicaoPorUg = new Dictionary<int, decimal>();
                var consumoReposicaoD1PorUg = new Dictionary<int, decimal>();
                var completadoMesPorUg = new Dictionary<int, decimal>();
                var nivelMaxPorUg = new Dictionary<int, decimal?>();
                var nivelSondagemPorUg = new Dictionary<int, decimal?>();
                const decimal fatorCmParaLitros = 66m;

                try
                {
                    var dbManager = Application.Current?.Properties["DatabaseManager"] as DatabaseManager;
                    if (dbManager != null)
                    {
                        var reposicaoRepo = new ReposicaoOleoLubRepository(dbManager);
                        var oleoDiaSnapshot = reposicaoRepo.GetDailyOperationalSnapshotByDate(date);
                        System.Diagnostics.Debug.WriteLine($"[PopulateOilSection] GetDailyOperationalSnapshotByDate({date:dd/MM/yyyy}) retornou {oleoDiaSnapshot.Rows.Count} linhas");
                        foreach (DataRow row in oleoDiaSnapshot.Rows)
                        {
                            if (row["ug_numero"] != DBNull.Value && row["quantidade_litros"] != DBNull.Value)
                            {
                                int ugNum = Convert.ToInt32(row["ug_numero"]);
                                decimal litros = Convert.ToDecimal(row["quantidade_litros"]);
                                consumoReposicaoPorUg[ugNum] = litros;
                                System.Diagnostics.Debug.WriteLine($"[PopulateOilSection] UG {ugNum}: {litros}L no dia {date:dd/MM/yyyy}");

                                decimal? nivelMax = row["nivel_max_cm"] != DBNull.Value
                                    ? Convert.ToDecimal(row["nivel_max_cm"])
                                    : null;
                                decimal? nivelAtual = row["nivel_atual_cm"] != DBNull.Value
                                    ? Convert.ToDecimal(row["nivel_atual_cm"])
                                    : null;

                                nivelMaxPorUg[ugNum] = nivelMax;
                                nivelSondagemPorUg[ugNum] = nivelAtual;
                            }
                        }

                        var oleoD1 = reposicaoRepo.GetAggregatedByDate(date.AddDays(-1));
                        System.Diagnostics.Debug.WriteLine($"[PopulateOilSection] GetAggregatedByDate({date.AddDays(-1):dd/MM/yyyy}) retornou {oleoD1.Rows.Count} linhas");
                        foreach (DataRow row in oleoD1.Rows)
                        {
                            if (row["ug_numero"] != DBNull.Value && row["quantidade_litros"] != DBNull.Value)
                            {
                                int ugNum = Convert.ToInt32(row["ug_numero"]);
                                decimal litrosD1 = Convert.ToDecimal(row["quantidade_litros"]);
                                consumoReposicaoD1PorUg[ugNum] = litrosD1;
                                System.Diagnostics.Debug.WriteLine($"[PopulateOilSection] UG {ugNum}: {litrosD1}L em D-1 ({date.AddDays(-1):dd/MM/yyyy})");
                            }
                        }

                        var inicioMes = new DateTime(date.Year, date.Month, 1);
                        var mesAteData = reposicaoRepo.GetAggregatedByDateRange(inicioMes, date);
                        System.Diagnostics.Debug.WriteLine($"[PopulateOilSection] GetAggregatedByDateRange({inicioMes:dd/MM/yyyy} a {date:dd/MM/yyyy}) retornou {mesAteData.Rows.Count} linhas");
                        foreach (DataRow row in mesAteData.Rows)
                        {
                            if (row["ug_numero"] == DBNull.Value || row["quantidade_litros"] == DBNull.Value)
                                continue;

                            int ugNum = Convert.ToInt32(row["ug_numero"]);
                            decimal litros = Convert.ToDecimal(row["quantidade_litros"]);
                            if (!completadoMesPorUg.ContainsKey(ugNum))
                                completadoMesPorUg[ugNum] = 0m;

                            completadoMesPorUg[ugNum] += litros;
                            System.Diagnostics.Debug.WriteLine($"[PopulateOilSection] UG {ugNum}: +{litros}L no mês (total até agora: {completadoMesPorUg[ugNum]}L)");
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[PopulateOilSection] Aviso ao carregar reposição por UG: {ex.Message}");
                }

                // 3.1 UGs Carter - popular todos os 20 UGs
                if (generators != null && rdo.Ugs != null)
                {
                    System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] PopulateOilSection: Processando UGs (Count: {rdo.Ugs.Count}).");
                    foreach (var gen in generators)
                    {
                        // Encontrar a UG pelo ID (não by index!)
                        var ug = rdo.Ugs.FirstOrDefault(u => u.Id == gen.GeneratorNumber);
                        System.Diagnostics.Debug.WriteLine($"[PopulateOilSection] Procurando UG {gen.GeneratorNumber}: encontrada? {(ug != null ? "SIM (Id=" + ug.Id + ", Nome=" + ug.Nome + ")" : "NÃO")}");
                        if (ug != null)
                        {
                            var prevGen = prevReadings.ContainsKey(gen.GeneratorNumber) ? prevReadings[gen.GeneratorNumber] : null;
                            var lastMonthGen = lastMonthReadings.ContainsKey(gen.GeneratorNumber) ? lastMonthReadings[gen.GeneratorNumber] : null;

                            ug.CarterNivel = gen.NivelCarter_CM?.ToString("F1") ?? "-";
                            decimal consumoDiaLitros = consumoReposicaoPorUg.TryGetValue(gen.GeneratorNumber, out var litrosHoje)
                                ? litrosHoje
                                : 0m;
                            decimal consumoD1Litros = consumoReposicaoD1PorUg.TryGetValue(gen.GeneratorNumber, out var litrosD1)
                                ? litrosD1
                                : 0m;
                            decimal consumoDiffDia = consumoDiaLitros - consumoD1Litros;
                            System.Diagnostics.Debug.WriteLine($"[PopulateOilSection] UG{gen.GeneratorNumber:D2}: Hoje={consumoDiaLitros}L, Ontem={consumoD1Litros}L, Diff={consumoDiffDia}L");

                            // 1) Var. Cárter (Cm/dia): nível final meia-noite versus nível-alvo após completamento
                            decimal? nivelFinal = gen.NivelCarter_CM;
                            decimal? nivelMax = nivelMaxPorUg.TryGetValue(gen.GeneratorNumber, out var nm) ? nm : null;
                            decimal? nivelSondagem = nivelSondagemPorUg.TryGetValue(gen.GeneratorNumber, out var ns) ? ns : null;

                            decimal? nivelAlvoAposCompletamento = null;
                            if (nivelMax.HasValue)
                            {
                                nivelAlvoAposCompletamento = nivelMax.Value;
                            }
                            else if (nivelSondagem.HasValue)
                            {
                                nivelAlvoAposCompletamento = nivelSondagem.Value + (consumoDiaLitros / fatorCmParaLitros);
                            }

                            if (nivelFinal.HasValue && nivelAlvoAposCompletamento.HasValue)
                            {
                                decimal varCm = nivelFinal.Value - nivelAlvoAposCompletamento.Value;
                                ug.CarterVar = varCm.ToString("F1", new System.Globalization.CultureInfo("pt-BR"));
                            }
                            else if (gen.NivelCarter_CM.HasValue && prevGen?.NivelCarter_CM != null)
                            {
                                decimal varFallback = gen.NivelCarter_CM.Value - prevGen.NivelCarter_CM.Value;
                                ug.CarterVar = varFallback.ToString("F1", new System.Globalization.CultureInfo("pt-BR"));
                            }
                            else
                            {
                                ug.CarterVar = "-";
                            }
                            
                            // 2) Consumo* (Litros): diferença do dia (hoje - ontem) representa o total consumido no dia
                            if (consumoDiffDia > 0)
                            {
                                ug.CarterConsumo = consumoDiffDia.ToString("N0", new System.Globalization.CultureInfo("pt-BR"));
                            }
                            else
                            {
                                ug.CarterConsumo = "0";
                            }
                            totalConsumoL += consumoDiffDia;

                            // 5) Completado (Litros/Mês): acumulado do mês até a data
                            decimal completadoMes = completadoMesPorUg.TryGetValue(gen.GeneratorNumber, out var mesLitros)
                                ? mesLitros
                                : consumoDiaLitros;
                            ug.CarterCompletado = completadoMes.ToString("N0", new System.Globalization.CultureInfo("pt-BR"));

                            // NOTA: CarterRelacao (Rel. L/MWh) e CarterSloc serão recalculados em CalculationService
                            // depois que PopulateEnergySection já calculou ug.Geracao e ug.AcumMes
                            // Por enquanto, setar valores padrão "0,0000" que serão sobrescritos
                            ug.CarterRelacao = "0,0000";
                            ug.CarterSloc = "0,0000";
                            System.Diagnostics.Debug.WriteLine($"[PopulateOilSection] UG{gen.GeneratorNumber:D2}: Rel e SLOC setados como 0,0000 (serão recalculados em CalculationService)");
                        }
                    }
                }

                // Total LO Consumido pelos Motores em kg (densidade óleo ~0.9 kg/L)
                const decimal densidadeOleo = 0.9m;
                decimal totalConsumoKg = totalConsumoL * densidadeOleo;
                System.Diagnostics.Debug.WriteLine($"[PopulateOilSection] Total: {totalConsumoL}L = {totalConsumoKg}kg");
                if (totalConsumoKg > 0)
                {
                    rdo.TotalLubConsumido = totalConsumoKg.ToString("N0", new System.Globalization.CultureInfo("pt-BR"));
                }
                else
                {
                    rdo.TotalLubConsumido = "0";
                }
                
                // Média SLOC: média aritmética dos SLOCs das UGs que têm valores
                var slocValues = new List<decimal>();
                foreach (var ug in rdo.Ugs ?? Enumerable.Empty<UgDataDto>())
                {
                    if (!string.IsNullOrEmpty(ug.CarterSloc) && 
                        ug.CarterSloc != "-" && 
                        ug.CarterSloc != "0,0000" &&
                        decimal.TryParse(ug.CarterSloc, System.Globalization.NumberStyles.Any, new System.Globalization.CultureInfo("pt-BR"), out decimal sloc))
                    {
                        slocValues.Add(sloc);
                    }
                }
                
                if (slocValues.Count > 0)
                {
                    decimal mediaSLOC = slocValues.Average();
                    rdo.TotalLubSloc = mediaSLOC.ToString("F4", new System.Globalization.CultureInfo("pt-BR"));
                }
                else
                {
                    rdo.TotalLubSloc = "0";
                }

                double? GetTagValue(params string[] tagNames)
                {
                    if (tagNames == null || tagNames.Length == 0) return null;
                    foreach (var tag in tagNames)
                    {
                        if (string.IsNullOrWhiteSpace(tag)) continue;
                        var val = readings?.FirstOrDefault(r => r.TagName == tag)?.CurrentDayValue;
                        if (val.HasValue) return val;
                    }
                    return null;
                }

                double? GetPrevTagValue(params string[] tagNames)
                {
                    if (prevTags == null) return null;
                    foreach (var tag in tagNames)
                    {
                        if (prevTags.TryGetValue(tag, out var previousTag) && previousTag.num.HasValue)
                            return previousTag.num;
                    }
                    return null;
                }

                // Estoque Oleo Novo (m3)
                var tagOleoNovo = "NEW_LUBE_OIL_TANK_LEVEL,_M³";
                var tagOleoNovoAlt = "NIVEL_TANQUE_OLEO_NOVO,_M3";
                var stockNovo = GetTagValue(tagOleoNovo, tagOleoNovoAlt);
                if (stockNovo.HasValue)
                {
                    rdo.LubNovoFinal = stockNovo.Value.ToString("F2");
                    rdo.TotalLubFinal = stockNovo.Value.ToString("F2");
                }

                var stockNovoPrev = GetPrevTagValue(tagOleoNovo, tagOleoNovoAlt);
                if (stockNovoPrev.HasValue)
                {
                    rdo.LubNovoInicial = stockNovoPrev.Value.ToString("F2");
                    rdo.TotalLubInicial = stockNovoPrev.Value.ToString("F2");
                }

                // Tanques de manutencao (percentual)
                var tagManut1 = "TRANSFER_LUBE_OIL_TANK_1_LEVEL,_%";
                var tagManut2 = "TRANSFER_LUBE_OIL_TANK_2_LEVEL,_%";

                var manut1Final = GetTagValue(tagManut1);
                if (manut1Final.HasValue) rdo.LubManut1Final = manut1Final.Value.ToString("F0");

                var manut1Prev = GetPrevTagValue(tagManut1);
                if (manut1Prev.HasValue) rdo.LubManut1Inicial = manut1Prev.Value.ToString("F0");

                var manut2Final = GetTagValue(tagManut2);
                if (manut2Final.HasValue) rdo.LubManut2Final = manut2Final.Value.ToString("F0");

                var manut2Prev = GetPrevTagValue(tagManut2);
                if (manut2Prev.HasValue) rdo.LubManut2Inicial = manut2Prev.Value.ToString("F0");

                // 3.2 Consumo de oleo lubrificante novo (m3)
                var tagFlowmeter = "CONSUMO_OLEO_NOVO,_M3";
                var tagFlowmeterAlt = "OILY_TREAT.HOUSE_FLOWMETER_NEW_LUB_OIL,_M³";
                var tagFlowmeterAlt2 = "Oily treat.house Flowmeter new lub oil, m³";

                var flowAtual = GetTagValue(tagFlowmeter, tagFlowmeterAlt, tagFlowmeterAlt2);
                if (flowAtual.HasValue)
                {
                    rdo.LubNovoLeitura24 = flowAtual.Value.ToString("F2");
                }

                var flowAnterior = GetPrevTagValue(tagFlowmeter, tagFlowmeterAlt, tagFlowmeterAlt2);
                var flowAnteriorValor = flowAnterior ?? flowAtual ?? 0d;

                if (flowAtual.HasValue)
                {
                    rdo.LubNovoLeitura00 = flowAnteriorValor.ToString("F2");
                    double consumoNovo = Math.Max(0d, flowAtual.Value - flowAnteriorValor);
                    rdo.LubNovoConsumo = consumoNovo.ToString("F2");
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[PopulateOilSection] ERRO: {ex.Message}"); }
        }

        private void PopulateWashingSection(RdoDto rdo, List<GeneratorReading> generators)
        {
            if (rdo.Ugs == null) return;
            
            foreach (var ug in rdo.Ugs)
            {
                // Tenta fazer parse do valor de lavagem
                if (decimal.TryParse(ug.Lavagem, System.Globalization.NumberStyles.Any, new System.Globalization.CultureInfo("pt-BR"), out decimal val)) 
                {
                    // > 120 Green
                    // 60-120 Blue
                    // 0-60 Yellow
                    // <= 0 Red
                    
                    if (val > 120) ug.LavagemCor = "Green";
                    else if (val > 60) ug.LavagemCor = "Blue";
                    else if (val > 0) ug.LavagemCor = "Yellow";
                    else ug.LavagemCor = "Red";
                }
                else
                {
                    ug.LavagemCor = "Gray";
                }
            }
        }

        /// <summary>
        /// SEÇÃO 3.4: SEPARADORES
        /// </summary>
        private async Task PopulateSeparatorsSection(RdoDto rdo, List<MidnightReadingValue> readings, Dictionary<string, double?> lastMonthTags)
        {
            try
            {
                // Precisamos da leitura do dia anterior para calcular o HS DIA
                var prevDate = rdo.DataOperacional.AddDays(-1);
                var prevTags = _midnightRepo.GetReadingsByExactDate(prevDate);
                // NOTA: prevTags retorna (double? num, string text). Usar .num.

                rdo.Separadores = new List<SeparadorDataDto>();
                
                // Mapeamento de IDs para Separadoras
                // O padrão parece ser SEP-XX.
                // Mas as tags podem ser variadas.
                // Vamos tentar varrer tags que contenham "SEPARADORA" e tentar extrair número ou usar índice fixo 1-20?
                // O código anterior iterava 1-20. Manteremos.

                for (int i = 1; i <= 20; i++)
                {
                    var sep = new SeparadorDataDto { Id = i, Nome = $"SEP-{i:D2}" };
                    var sepTag = FindLubSeparatorTag(readings, i);
                    var ptBr = new System.Globalization.CultureInfo("pt-BR");

                    if (sepTag != null)
                    {
                        // 1. Horímetro (Leitura Direta)
                        sep.Horimetro = sepTag.CurrentDayValue?.ToString("N0", ptBr) ?? "-";
                        
                        // 2. Hs DIA = Atual - Anterior
                        if (sepTag.CurrentDayValue.HasValue && prevTags != null && prevTags.ContainsKey(sepTag.TagName))
                        {
                            var prevVal = prevTags[sepTag.TagName].num;
                            if (prevVal.HasValue)
                            {
                                double dia = sepTag.CurrentDayValue.Value - prevVal.Value;
                                if (dia < 0) dia = 0; // Reset ou erro
                                sep.HorasDia = dia.ToString("N0", ptBr);
                            }
                        }
                        else
                        {
                             sep.HorasDia = "-"; // Sem leitura anterior
                        }

                        // 3. Hs MÊS = Atual - Fim Mês Anterior
                        if (sepTag.CurrentDayValue.HasValue && lastMonthTags != null && lastMonthTags.ContainsKey(sepTag.TagName))
                        {
                            var lastVal = lastMonthTags[sepTag.TagName];
                            if (lastVal.HasValue)
                            {
                                double mes = sepTag.CurrentDayValue.Value - lastVal.Value;
                                if (mes < 0) mes = 0;
                                sep.HorasMes = mes.ToString("N0", ptBr);
                                sep.HorimMesAnt = lastVal.Value.ToString("N0", ptBr);
                            }
                            else
                            {
                                sep.HorasMes = 0d.ToString("N0", ptBr);
                                sep.HorimMesAnt = 0d.ToString("N0", ptBr);
                            }
                        }
                        else
                        {
                            sep.HorasMes = 0d.ToString("N0", ptBr);
                            sep.HorimMesAnt = 0d.ToString("N0", ptBr);
                        }
                    }
                    rdo.Separadores.Add(sep);
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[PopulateSeparatorsSection] ERRO: {ex.Message}"); }
        }

        /// <summary>
        /// SEÇÃO 4: OUTRAS
        /// </summary>
        private async Task PopulateOtherSection(
            RdoDto rdo, 
            List<MidnightReadingValue> readings, 
            Dictionary<string, (double? num, string txt)> prevTags,
            Dictionary<string, double?> lastMonthTags,
            DateTime date)
        {
            System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] PopulateOtherSection: Iniciando...");
            try
            {
                var others = new[] {
                    (Tag: "TRATAMENTO_DE_AGUA_OSMOSE_M3", PropFinal: "OsmoseFinal", PropInitial: "OsmoseInicial", PropConsumo: "OsmoseConsumo", PropAcum: "OsmoseAcumMes"),
                    (Tag: "TANQUE_DE_BORRA_M3", PropFinal: "BorraFinal", PropInitial: "BorraInicial", PropConsumo: "BorraConsumo", PropAcum: "BorraAcumMes")
                };

                foreach (var item in others)
                {
                    var cur = readings?.FirstOrDefault(r => r.TagName == item.Tag);
                    if (cur != null && cur.CurrentDayValue.HasValue)
                    {
                        SetProp(rdo, item.PropFinal, cur.CurrentDayValue.Value.ToString("F2"));

                        // Inicial (Ontem)
                        if (prevTags != null && prevTags.TryGetValue(item.Tag, out var previousTag) && previousTag.num.HasValue)
                        {
                            double prevVal = previousTag.num.Value;
                            SetProp(rdo, item.PropInitial, prevVal.ToString("F2"));
                            SetProp(rdo, item.PropConsumo, (cur.CurrentDayValue.Value - prevVal).ToString("F2"));
                        }

                        // Acumulado Mês
                        if (lastMonthTags != null && lastMonthTags.TryGetValue(item.Tag, out var monthTag) && monthTag.HasValue)
                        {
                            double lastMonthVal = monthTag.Value;
                            double acumMes = cur.CurrentDayValue.Value - lastMonthVal;
                            if (acumMes < 0) acumMes = 0;
                            SetProp(rdo, item.PropAcum, acumMes.ToString("F2"));
                        }
                        else
                        {
                            SetProp(rdo, item.PropAcum, 0d.ToString("F2"));
                            System.Diagnostics.Debug.WriteLine($"[PopulateOtherSection][{item.Tag}] Sem referência mês anterior. Acumulado definido para 0.");
                        }
                    }
                }

                // Mapeamento dos campos de segurança do snapshot
                var segDiasAmbTag = readings?.FirstOrDefault(r => r.TagName == "SEG_DIAS_AMB");
                if (segDiasAmbTag != null && segDiasAmbTag.CurrentDayValue.HasValue)
                {
                    rdo.SegDiasAmb = segDiasAmbTag.CurrentDayValue.Value.ToString("N0");
                }
                else
                {
                    rdo.SegDiasAmb = "0"; // Default se não houver leitura
                }

                var segAcidSemTag = readings?.FirstOrDefault(r => r.TagName == "SEG_ACID_SEM");
                if (segAcidSemTag != null && segAcidSemTag.CurrentDayValue.HasValue)
                {
                    rdo.SegAcidSem = segAcidSemTag.CurrentDayValue.Value.ToString("N0");
                }
                else
                {
                    rdo.SegAcidSem = "0"; // Default se não houver leitura
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[PopulateOtherSection] ERRO: {ex.Message}"); }
        }

        /// <summary>
        /// CORPORATIVO - SEÇÃO 4.2: CONSUMO DE ÓLEO LUBRIFICANTE
        /// Popula 6 campos de consumo de óleo para RDO Corporativo
        /// Usa daily fact tables para garantir dados completos (incluso dias com 0 consumo)
        /// </summary>
        private async Task PopulateOilConsumptionCorporativoAsync(RdoDto rdo, DateTime operationalDate)
        {
            System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] PopulateOilConsumptionCorporativoAsync: Iniciando...");
            try
            {
                // Início do mês e data operacional
                DateTime monthStart = new DateTime(operationalDate.Year, operationalDate.Month, 1);
                
                // Criar repositório dinamicamente para acessar daily facts
                var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
                if (dbManager == null)
                    throw new InvalidOperationException("DatabaseManager não disponível");

                var repOleoLubDiaRepo = new ReposicaoOleoLubDiaRepository(dbManager);

                // Garantir daily facts para todo o período (preview e consolidado)
                // Isso evita zeros no preview quando o dia ainda não foi finalizado.
                for (DateTime d = monthStart; d.Date <= operationalDate.Date; d = d.AddDays(1))
                {
                    repOleoLubDiaRepo.EnsureDailyFactsForDate(d);
                }
                
                // Buscar dados de daily facts consolidados
                // Se a data é "hoje" (em preenchimento), usar daily facts em preenchimento
                // Se a data é passado, usar histórico consolidado
                var historicoTotal = repOleoLubDiaRepo.GetByDateRange(monthStart, operationalDate);
                
                // ===== DIA =====
                // 1. CONSUMO LITROS/DIA = Total de litros abastecidos no dia
                decimal consumoDiaTotal = 0;
                foreach (DataRow row in historicoTotal.Rows)
                {
                    if (row["data_operacional"] != DBNull.Value && 
                        Convert.ToDateTime(row["data_operacional"]).Date == operationalDate.Date)
                    {
                        if (row["quantidade_litros"] != DBNull.Value)
                        {
                            consumoDiaTotal += Convert.ToDecimal(row["quantidade_litros"]);
                        }
                    }
                }
                rdo.CorpLubConsumoDia = consumoDiaTotal > 0 ? consumoDiaTotal.ToString("N2") : "0";

                // 2. ABASTECIMENTO = Total em cm abastecidos no dia
                // Nota: Daily facts armazena quantidade_litros, não cm
                // Para cm: quantidade_litros / 66 (inverso da conversão normal)
                decimal abastecimentoDiaTotal = consumoDiaTotal > 0 ? (consumoDiaTotal / 66m) : 0;
                rdo.CorpLubAbastecimento = abastecimentoDiaTotal > 0 ? abastecimentoDiaTotal.ToString("N2") : "0";

                // 3. REPOSIÇÃO ÓLEO NOVO (dia) = Litros apenas de NEW_LUBE_OIL no dia
                decimal reposicaoNovoDia = 0;
                foreach (DataRow row in historicoTotal.Rows)
                {
                    if (row["data_operacional"] != DBNull.Value && 
                        Convert.ToDateTime(row["data_operacional"]).Date == operationalDate.Date &&
                        row["origem_oleo"] != DBNull.Value &&
                        row["origem_oleo"].ToString() == "NEW_LUBE_OIL")
                    {
                        if (row["quantidade_litros"] != DBNull.Value)
                        {
                            reposicaoNovoDia += Convert.ToDecimal(row["quantidade_litros"]);
                        }
                    }
                }
                rdo.CorpLubReposicaoNovo = reposicaoNovoDia > 0 ? reposicaoNovoDia.ToString("N2") : "0";

                // 4. SLOC (dia) = (Consumo L / Geração kWh) * 1000
                decimal sloc = 0;
                if (!string.IsNullOrEmpty(rdo.TotalGeracao) && rdo.TotalGeracao != "-" && 
                    decimal.TryParse(rdo.TotalGeracao, System.Globalization.NumberStyles.Any, 
                    new System.Globalization.CultureInfo("pt-BR"), out decimal geracaoDia) && 
                    geracaoDia > 0)
                {
                    sloc = (consumoDiaTotal / geracaoDia) * 1000m;
                    rdo.CorpLubSloc = sloc.ToString("N3");
                }
                else
                {
                    rdo.CorpLubSloc = "0";
                }

                // ===== ACUMULADO (Mês até data) =====
                // 5. CONSUMO ACUMULADO = Total de litros do mês até a data
                decimal consumoAcum = 0;
                foreach (DataRow row in historicoTotal.Rows)
                {
                    if (row["quantidade_litros"] != DBNull.Value)
                    {
                        consumoAcum += Convert.ToDecimal(row["quantidade_litros"]);
                    }
                }
                rdo.CorpLubConsumoAcum = consumoAcum > 0 ? consumoAcum.ToString("N2") : "0";

                // 6. REPOSIÇÃO ACUMULADO = Total apenas NEW_LUBE_OIL do mês até a data
                decimal reposicaoAcum = 0;
                foreach (DataRow row in historicoTotal.Rows)
                {
                    if (row["origem_oleo"] != DBNull.Value &&
                        row["origem_oleo"].ToString() == "NEW_LUBE_OIL" &&
                        row["quantidade_litros"] != DBNull.Value)
                    {
                        reposicaoAcum += Convert.ToDecimal(row["quantidade_litros"]);
                    }
                }
                rdo.CorpLubReposicaoAcum = reposicaoAcum > 0 ? reposicaoAcum.ToString("N2") : "0";

                System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] PopulateOilConsumptionCorporativoAsync: Concluído");
                System.Diagnostics.Debug.WriteLine($"  Consumo Dia: {rdo.CorpLubConsumoDia}, Acum: {rdo.CorpLubConsumoAcum}");
                System.Diagnostics.Debug.WriteLine($"  Reposição Novo Dia: {rdo.CorpLubReposicaoNovo}, Acum: {rdo.CorpLubReposicaoAcum}");
                System.Diagnostics.Debug.WriteLine($"  SLOC: {rdo.CorpLubSloc}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[PopulateOilConsumptionCorporativoAsync] ERRO: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private MidnightReadingValue? FindLubSeparatorTag(List<MidnightReadingValue> readings, int separatorNumber)
        {
            if (readings == null || readings.Count == 0)
                return null;

            string exact = $"SEPARADOR_LUB_{separatorNumber}";
            string exactZeroPadded = $"SEPARADOR_LUB_{separatorNumber:D2}";

            var direct = readings.FirstOrDefault(r =>
                r.TagName != null &&
                (string.Equals(r.TagName, exact, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(r.TagName, exactZeroPadded, StringComparison.OrdinalIgnoreCase)));

            if (direct != null)
                return direct;

            // Fallback para nomes legados/variantes, aceitando final ..._1 ou ..._01
            string pattern = $@"(?:^|[_\s])0?{separatorNumber}(?:$|[_\s/])";
            return readings.FirstOrDefault(r =>
                !string.IsNullOrWhiteSpace(r.TagName) &&
                r.TagName.Contains("SEPARADOR", StringComparison.OrdinalIgnoreCase) &&
                r.TagName.Contains("LUB", StringComparison.OrdinalIgnoreCase) &&
                Regex.IsMatch(r.TagName, pattern, RegexOptions.IgnoreCase));
        }

        private void PopulateReadingsOnlyFields(RdoDto rdo, DateTime operationalDate, CultureInfo ptBr)
        {
            try
            {
                var session = _midnightRepo.GetSession(operationalDate);
                if (!session.sessionId.HasValue)
                    return;

                var sessionId = session.sessionId.Value;
                var readings = _midnightRepo.GetReadingsForSession(sessionId);
                var prevTags = _readingsGateway.GetPreviousDayReadings(operationalDate);
                var monthTags = _readingsGateway.GetMonthReferenceReadings(operationalDate);

                if (readings == null || readings.Count == 0)
                    return;

                PopulateManualReceiptFromReadings(rdo, readings, ptBr);
                PopulateLubFlowmeterReadings(rdo, readings, prevTags, ptBr);
                PopulateFuelAndStockFallbackFromReadings(rdo, readings, prevTags, monthTags, operationalDate, ptBr);
                PopulateCarterFallbackFromReposicao(rdo, operationalDate, ptBr);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] PopulateReadingsOnlyFields erro: {ex.Message}");
            }
        }

        private void PopulateFuelAndStockFallbackFromReadings(
            RdoDto rdo,
            List<MidnightReadingValue> readings,
            Dictionary<string, (double? num, string txt)> prevTags,
            Dictionary<string, double?> monthTags,
            DateTime operationalDate,
            CultureInfo ptBr)
        {
            double GetCurrent(params string[] tags) => GetCurrentTagValue(readings, tags) ?? 0d;
            double GetPrev(params string[] tags) => GetHistoricalTagValue(prevTags, tags) ?? 0d;
            double? TryGetCurrent(params string[] tags) => GetCurrentTagValue(readings, tags);
            double? TryGetPrev(params string[] tags) => GetHistoricalTagValue(prevTags, tags);
            double GetMonth(params string[] tags)
            {
                if (monthTags != null)
                {
                    foreach (var candidate in tags.Where(t => !string.IsNullOrWhiteSpace(t)))
                    {
                        if (monthTags.TryGetValue(candidate, out var exact) && exact.HasValue)
                            return exact.Value;
                    }

                    var normalizedCandidates = tags
                        .Where(t => !string.IsNullOrWhiteSpace(t))
                        .Select(NormalizeTag)
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);

                    foreach (var kv in monthTags)
                    {
                        if (string.IsNullOrWhiteSpace(kv.Key) || !kv.Value.HasValue)
                            continue;

                        if (normalizedCandidates.Contains(NormalizeTag(kv.Key)))
                            return kv.Value.Value;
                    }
                }

                return 0d;
            }

            // 2.2 FLUXÔMETRO GERAL (Guia v4.0)
            var feederHfoFinalRaw = GetCurrent("FEEDER_HFO_CUMUL.,_KG");
            var feederHfoPrevRaw = GetPrev("FEEDER_HFO_CUMUL.,_KG");
            var feederHfoMonthRaw = GetMonth("FEEDER_HFO_CUMUL.,_KG");

            var feederHfoFinalKg = feederHfoFinalRaw;
            var feederHfoPrevKg = feederHfoPrevRaw;
            var feederHfoMonthKg = feederHfoMonthRaw;

            var feederHfoConsumoKg = Math.Max(0d, feederHfoFinalKg - feederHfoPrevKg);
            var feederHfoAcumMesKg = Math.Max(0d, feederHfoFinalKg - feederHfoMonthKg);

            if (feederHfoFinalKg > 0d || feederHfoPrevKg > 0d || feederHfoConsumoKg > 0d || feederHfoAcumMesKg > 0d)
            {
                rdo.FeederHfoFinal = feederHfoFinalKg.ToString("N2", ptBr);
                rdo.FeederHfoInicial = feederHfoPrevKg.ToString("N2", ptBr);
                rdo.FeederHfoConsumo = feederHfoConsumoKg.ToString("N2", ptBr);
                rdo.FeederHfoAcumMes = feederHfoAcumMesKg.ToString("N2", ptBr);
                rdo.TotalHfoConsumido = rdo.FeederHfoConsumo;
            }

            if (!decimal.TryParse(rdo.FeederHfoSfoc, NumberStyles.Any, ptBr, out var sfocAtual) || sfocAtual > 10000m)
            {
                decimal totalCombKg = 0m;
                decimal totalGeracaoKwh = 0m;
                decimal.TryParse(rdo.TotalCombWois, NumberStyles.Any, ptBr, out totalCombKg);
                decimal.TryParse(rdo.TotalGeracao, NumberStyles.Any, ptBr, out totalGeracaoKwh);

                var sfocRecalculado = totalGeracaoKwh > 0m
                    ? (totalCombKg * 1000m) / totalGeracaoKwh
                    : 0m;

                rdo.FeederHfoSfoc = sfocRecalculado.ToString("N3", ptBr);
            }

            // 2.3 ESTOQUE DE COMBUSTÍVEL (Guia v4.0)
            double tq1 = GetCurrent("HFO_STORAGE_TANK_1_LEVEL,_M³");
            double tq1Prev = GetPrev("HFO_STORAGE_TANK_1_LEVEL,_M³");
            double tq2 = GetCurrent("HFO_STORAGE_TANK_2_LEVEL,_M³");
            double tq2Prev = GetPrev("HFO_STORAGE_TANK_2_LEVEL,_M³");
            double tqBuffer = GetCurrent("HFO_BUFFER__TANK_LEVEL,_M³");
            double tqBufferPrev = GetPrev("HFO_BUFFER__TANK_LEVEL,_M³");
            double tqDay = GetCurrent("HFO_DAY__TANK_LEVEL,_M³", "HFO_DAILY_TANK_LEVEL,_M³");
            double tqDayPrev = GetPrev("HFO_DAY__TANK_LEVEL,_M³", "HFO_DAILY_TANK_LEVEL,_M³");
            double lfo = GetCurrent("LFO_STORANGE_TANK_LEVEL,_M³", "LFO_STORAGE_TANK_1_LEVEL,_M3");
            double lfoPrev = GetPrev("LFO_STORANGE_TANK_LEVEL,_M³", "LFO_STORAGE_TANK_1_LEVEL,_M3");

            var tq1Regua = TryGetCurrent("HFO_STORAGE_TANK_1_LEVEL,_(RULE)_M³", "HFO_STORAGE_TANK_1_LEVEL,_(RULE)_M3", "HFO_TQ1_REGUA");
            var tq1ReguaPrev = TryGetPrev("HFO_STORAGE_TANK_1_LEVEL,_(RULE)_M³", "HFO_STORAGE_TANK_1_LEVEL,_(RULE)_M3", "HFO_TQ1_REGUA");
            var tq2Regua = TryGetCurrent("HFO_STORAGE_TANK_2_LEVEL,_(RULE)_M³", "HFO_STORAGE_TANK_2_LEVEL,_(RULE)_M3", "HFO_TQ2_REGUA");
            var tq2ReguaPrev = TryGetPrev("HFO_STORAGE_TANK_2_LEVEL,_(RULE)_M³", "HFO_STORAGE_TANK_2_LEVEL,_(RULE)_M3", "HFO_TQ2_REGUA");
            var tqBufferRegua = TryGetCurrent("HFO_BUFFER_TANK_LEVEL,_(RULE)_M³", "HFO_BUFFER__TANK_LEVEL,_(RULE)_M³", "HFO_TQ_INT_REGUA");
            var tqBufferReguaPrev = TryGetPrev("HFO_BUFFER_TANK_LEVEL,_(RULE)_M³", "HFO_BUFFER__TANK_LEVEL,_(RULE)_M³", "HFO_TQ_INT_REGUA");
            var tqDayRegua = TryGetCurrent("HFO_DAY_TANK_LEVEL,_(RULE)_M³", "HFO_DAY__TANK_LEVEL,_(RULE)_M³", "HFO_DAILY_TANK_LEVEL,_(RULE)_M³", "HFO_TQ_DIA_REGUA");
            var tqDayReguaPrev = TryGetPrev("HFO_DAY_TANK_LEVEL,_(RULE)_M³", "HFO_DAY__TANK_LEVEL,_(RULE)_M³", "HFO_DAILY_TANK_LEVEL,_(RULE)_M³", "HFO_TQ_DIA_REGUA");
            var lfoRegua = TryGetCurrent("LFO_STORAGE_TANK_LEVEL,_(RULE)_M³", "LFO_STORANGE_TANK_LEVEL,_(RULE)_M³", "LFO_TQ_REGUA");
            var lfoReguaPrev = TryGetPrev("LFO_STORAGE_TANK_LEVEL,_(RULE)_M³", "LFO_STORANGE_TANK_LEVEL,_(RULE)_M³", "LFO_TQ_REGUA");

            var hasFuelStock = tq1 > 0d || tq2 > 0d || tqBuffer > 0d || tqDay > 0d || lfo > 0d;
            if (!hasFuelStock)
            {
                return;
            }

            decimal ParseCurrent(string value)
                => decimal.TryParse(value, NumberStyles.Any, ptBr, out var parsed) ? parsed : 0m;

            var tq1Lastro = ParseCurrent(rdo.HfoTq1Lastro);
            var tq2Lastro = ParseCurrent(rdo.HfoTq2Lastro);
            var tqIntLastro = ParseCurrent(rdo.HfoTqIntLastro);
            var tqDiaLastro = ParseCurrent(rdo.HfoTqDiaLastro);
            var lfoLastro = ParseCurrent(rdo.LfoTqLastro);

            if (_dbManager != null)
            {
                var operationalSettings = new OperationalSettingsRepository(_dbManager);
                if (tq1Lastro <= 0m) tq1Lastro = Convert.ToDecimal(operationalSettings.GetLastroHFOTanque1M3());
                if (tq2Lastro <= 0m) tq2Lastro = Convert.ToDecimal(operationalSettings.GetLastroHFOTanque2M3());
                if (tqIntLastro <= 0m) tqIntLastro = Convert.ToDecimal(operationalSettings.GetLastroHFOTanqueInterM3());
                if (tqDiaLastro <= 0m) tqDiaLastro = Convert.ToDecimal(operationalSettings.GetLastroHFOTanqueDiarioM3());
                if (lfoLastro <= 0m) lfoLastro = Convert.ToDecimal(operationalSettings.GetLastroTanqueLFOM3());
            }

            rdo.HfoTq1Lastro = tq1Lastro.ToString("N2", ptBr);
            rdo.HfoTq2Lastro = tq2Lastro.ToString("N2", ptBr);
            rdo.HfoTqIntLastro = tqIntLastro.ToString("N2", ptBr);
            rdo.HfoTqDiaLastro = tqDiaLastro.ToString("N2", ptBr);
            rdo.LfoTqLastro = lfoLastro.ToString("N2", ptBr);

            rdo.HfoTq1WoisFinal = tq1.ToString("N2", ptBr);
            rdo.HfoTq1WoisInicial = tq1Prev.ToString("N2", ptBr);
            if (tq1Regua.HasValue) rdo.HfoTq1Regua = tq1Regua.Value.ToString("N2", ptBr);
            if (tq1ReguaPrev.HasValue) rdo.HfoTq1ReguaInicial = tq1ReguaPrev.Value.ToString("N2", ptBr);
            rdo.HfoTq1Vol = Math.Max(0m, (decimal)tq1 - tq1Lastro).ToString("N2", ptBr);

            rdo.HfoTq2WoisFinal = tq2.ToString("N2", ptBr);
            rdo.HfoTq2WoisInicial = tq2Prev.ToString("N2", ptBr);
            if (tq2Regua.HasValue) rdo.HfoTq2Regua = tq2Regua.Value.ToString("N2", ptBr);
            if (tq2ReguaPrev.HasValue) rdo.HfoTq2ReguaInicial = tq2ReguaPrev.Value.ToString("N2", ptBr);
            rdo.HfoTq2Vol = Math.Max(0m, (decimal)tq2 - tq2Lastro).ToString("N2", ptBr);

            rdo.HfoTqIntTotal = tqBuffer.ToString("N2", ptBr);
            rdo.HfoTqIntInicial = tqBufferPrev.ToString("N2", ptBr);
            if (tqBufferRegua.HasValue) rdo.HfoTqIntReguaFinal = tqBufferRegua.Value.ToString("N2", ptBr);
            if (tqBufferReguaPrev.HasValue) rdo.HfoTqIntReguaInicial = tqBufferReguaPrev.Value.ToString("N2", ptBr);
            rdo.HfoTqIntVol = Math.Max(0m, (decimal)tqBuffer - tqIntLastro).ToString("N2", ptBr);

            rdo.HfoTqDiaTotal = tqDay.ToString("N2", ptBr);
            rdo.HfoTqDiaInicial = tqDayPrev.ToString("N2", ptBr);
            if (tqDayRegua.HasValue) rdo.HfoTqDiaReguaFinal = tqDayRegua.Value.ToString("N2", ptBr);
            if (tqDayReguaPrev.HasValue) rdo.HfoTqDiaReguaInicial = tqDayReguaPrev.Value.ToString("N2", ptBr);
            rdo.HfoTqDiaVol = Math.Max(0m, (decimal)tqDay - tqDiaLastro).ToString("N2", ptBr);

            var totalHfoFinal = (decimal)(tq1 + tq2 + tqBuffer + tqDay);
            var totalHfoInicial = (decimal)(tq1Prev + tq2Prev + tqBufferPrev + tqDayPrev);
            var totalHfoLastro = tq1Lastro + tq2Lastro + tqIntLastro + tqDiaLastro;
            var totalHfoVol = Math.Max(0m, totalHfoFinal - totalHfoLastro);

            rdo.TotalHfoWoisFinal = totalHfoFinal.ToString("N2", ptBr);
            rdo.TotalHfoWoisInicial = totalHfoInicial.ToString("N2", ptBr);
            var totalHfoReguaFinal = (decimal)((tq1Regua ?? 0d) + (tq2Regua ?? 0d) + (tqBufferRegua ?? 0d) + (tqDayRegua ?? 0d));
            var totalHfoReguaInicial = (decimal)((tq1ReguaPrev ?? 0d) + (tq2ReguaPrev ?? 0d) + (tqBufferReguaPrev ?? 0d) + (tqDayReguaPrev ?? 0d));
            if (tq1Regua.HasValue || tq2Regua.HasValue || tqBufferRegua.HasValue || tqDayRegua.HasValue)
                rdo.TotalHfoRegua = totalHfoReguaFinal.ToString("N2", ptBr);
            if (tq1ReguaPrev.HasValue || tq2ReguaPrev.HasValue || tqBufferReguaPrev.HasValue || tqDayReguaPrev.HasValue)
                rdo.TotalHfoReguaInicial = totalHfoReguaInicial.ToString("N2", ptBr);
            rdo.TotalHfoLastro = totalHfoLastro.ToString("N2", ptBr);
            rdo.TotalHfoVol = totalHfoVol.ToString("N2", ptBr);

            int totalUgs = (rdo.Ugs?.Count ?? 0) > 0 ? (rdo.Ugs?.Count ?? 20) : 20;
            var tq1VolSemLastro = Math.Max(0m, (decimal)tq1 - tq1Lastro);
            var tq2VolSemLastro = Math.Max(0m, (decimal)tq2 - tq2Lastro);
            var autonomiaTq1Dias = (tq1VolSemLastro / totalUgs) / 42m;
            var autonomiaTq2Dias = (tq2VolSemLastro / totalUgs) / 42m;
            var autonomiaTotalDias = (totalHfoVol / totalUgs) / 42m;
            rdo.HfoTq1Autonomia = (autonomiaTq1Dias * 24m).ToString("N2", ptBr);
            rdo.HfoTq2Autonomia = (autonomiaTq2Dias * 24m).ToString("N2", ptBr);
            rdo.TotalHfoAutonomia = (autonomiaTotalDias * 24m).ToString("N2", ptBr);
            rdo.TotalHfoAutonomiaDisplay = rdo.TotalHfoAutonomia;
            rdo.TotalHfoAutonomiaDias = autonomiaTotalDias.ToString("N2", ptBr);

            rdo.LfoTqWoisFinal = lfo.ToString("N2", ptBr);
            rdo.LfoTqWoisInicial = lfoPrev.ToString("N2", ptBr);
            if (lfoRegua.HasValue) rdo.LfoTqReguaFinal = lfoRegua.Value.ToString("N2", ptBr);
            if (lfoReguaPrev.HasValue) rdo.LfoTqReguaInicial = lfoReguaPrev.Value.ToString("N2", ptBr);
            rdo.LfoTqVol = Math.Max(0m, (decimal)lfo - lfoLastro).ToString("N2", ptBr);

            var totalLfoVol = Math.Max(0m, (decimal)lfo - lfoLastro);
            rdo.TotalLfoWoisFinal = ((decimal)lfo).ToString("N2", ptBr);
            rdo.TotalLfoWoisInicial = ((decimal)lfoPrev).ToString("N2", ptBr);
            if (lfoRegua.HasValue) rdo.TotalLfoRegua = ((decimal)lfoRegua.Value).ToString("N2", ptBr);
            if (lfoReguaPrev.HasValue) rdo.TotalLfoReguaInicial = ((decimal)lfoReguaPrev.Value).ToString("N2", ptBr);
            rdo.TotalLfoVol = totalLfoVol.ToString("N2", ptBr);
        }

        private void PopulateCarterFallbackFromReposicao(RdoDto rdo, DateTime operationalDate, CultureInfo ptBr)
        {
            if (_dbManager == null || rdo.Ugs == null || rdo.Ugs.Count == 0)
                return;

            try
            {
                var iniMes = new DateTime(operationalDate.Year, operationalDate.Month, 1);

                var diaRows = _dbManager.ExecuteQuery(@"
                    SELECT motor_numero AS ug_numero, COALESCE(SUM(quantidade_litros),0) AS litros
                    FROM reposicao_oleo_lubrificante
                    WHERE date(data_operacional) = date(@data)
                    GROUP BY motor_numero",
                    ("@data", operationalDate.ToString("yyyy-MM-dd")));

                var mesRows = _dbManager.ExecuteQuery(@"
                    SELECT motor_numero AS ug_numero, COALESCE(SUM(quantidade_litros),0) AS litros
                    FROM reposicao_oleo_lubrificante
                    WHERE date(data_operacional) BETWEEN date(@iniMes) AND date(@data)
                    GROUP BY motor_numero",
                    ("@iniMes", iniMes.ToString("yyyy-MM-dd")),
                    ("@data", operationalDate.ToString("yyyy-MM-dd")));

                var consumoDiaPorUg = diaRows.Rows.Cast<DataRow>()
                    .Where(r => r["ug_numero"] != DBNull.Value)
                    .ToDictionary(
                        r => Convert.ToInt32(r["ug_numero"]),
                        r => Convert.ToDecimal(r["litros"]));

                var completadoMesPorUg = mesRows.Rows.Cast<DataRow>()
                    .Where(r => r["ug_numero"] != DBNull.Value)
                    .ToDictionary(
                        r => Convert.ToInt32(r["ug_numero"]),
                        r => Convert.ToDecimal(r["litros"]));

                if (consumoDiaPorUg.Count == 0 && completadoMesPorUg.Count == 0)
                    return;

                decimal totalConsumoDia = 0m;
                decimal totalCompletadoMes = 0m;

                foreach (var ug in rdo.Ugs)
                {
                    var consumoDia = consumoDiaPorUg.TryGetValue(ug.Id, out var litrosDia) ? litrosDia : 0m;
                    var completadoMes = completadoMesPorUg.TryGetValue(ug.Id, out var litrosMes) ? litrosMes : 0m;

                    if (consumoDia > 0m)
                    {
                        ug.CarterConsumo = consumoDia.ToString("N2", ptBr);
                    }

                    if (completadoMes > 0m)
                    {
                        ug.CarterCompletado = completadoMes.ToString("N0", ptBr);
                    }

                    if (decimal.TryParse(ug.CarterNivel, NumberStyles.Any, ptBr, out var nivelAtual))
                    {
                        var prev = _generatorRepo.GetReadingByDate(ug.Id, operationalDate.AddDays(-1));
                        var nivelAnterior = prev?.NivelCarter_CM ?? 0m;
                        var varDia = nivelAtual - nivelAnterior;
                        ug.CarterVar = varDia.ToString("N1", ptBr);
                    }

                    if (decimal.TryParse(ug.Geracao, NumberStyles.Any, ptBr, out var geracaoDiaKwh) && geracaoDiaKwh > 0m)
                    {
                        var relDia = consumoDia > 0m ? (consumoDia / (geracaoDiaKwh / 1000m)) : 0m;
                        ug.CarterRelacao = relDia.ToString("N3", ptBr);
                    }

                    if (decimal.TryParse(ug.AcumMes, NumberStyles.Any, ptBr, out var geracaoMesKwh) && geracaoMesKwh > 0m)
                    {
                        var slocMes = completadoMes > 0m ? (completadoMes / (geracaoMesKwh / 1000m)) : 0m;
                        ug.CarterSloc = slocMes.ToString("N3", ptBr);
                    }

                    totalConsumoDia += consumoDia;
                    totalCompletadoMes += completadoMes;
                }

                if (totalConsumoDia > 0m)
                {
                    rdo.TotalCarterConsumoDia = totalConsumoDia.ToString("N0", ptBr);
                    rdo.CorpLubConsumoDia = totalConsumoDia.ToString("N2", ptBr);
                }

                if (decimal.TryParse(rdo.TotalGeracao, NumberStyles.Any, ptBr, out var totalGeracaoDiaKwh) && totalGeracaoDiaKwh > 0m)
                {
                    var relDiaTotal = totalConsumoDia / (totalGeracaoDiaKwh / 1000m);
                    rdo.TotalCarterRelacaoDia = relDiaTotal.ToString("N3", ptBr);
                    rdo.CorpLubSloc = rdo.TotalCarterRelacaoDia;
                }

                if (totalCompletadoMes > 0m)
                {
                    if (decimal.TryParse(rdo.TotalAcumMes, NumberStyles.Any, ptBr, out var totalAcumMesKwh) && totalAcumMesKwh > 0m)
                    {
                        var totalLubSloc = totalCompletadoMes / (totalAcumMesKwh / 1000m);
                        rdo.TotalLubSloc = totalLubSloc.ToString("N3", ptBr);
                    }

                    if (!decimal.TryParse(rdo.TotalLubConsumido, NumberStyles.Any, ptBr, out var lubAtual) || lubAtual <= 0m)
                    {
                        rdo.TotalLubConsumido = totalCompletadoMes.ToString("N0", ptBr);
                    }
                }

                // Mantemos Rel. diário e SLOC acumulado separados conforme regra do guia.
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoDataPopulationService] PopulateCarterFallbackFromReposicao erro: {ex.Message}");
            }
        }

        private void PopulateLubFlowmeterReadings(
            RdoDto rdo,
            List<MidnightReadingValue> readings,
            Dictionary<string, (double? num, string txt)> prevTags,
            CultureInfo ptBr)
        {
            var flowCandidates = new[]
            {
                "CONSUMO_OLEO_NOVO,_M3",
                "OILY_TREAT.HOUSE_FLOWMETER_NEW_LUB_OIL,_M³",
                "Oily treat.house Flowmeter new lub oil, m³",
                "OILY_TREAT_HOUSE_FLOWMETER_NEW_LUB_OIL_M3"
            };

            var flowAtual = GetCurrentTagValue(readings, flowCandidates);
            var flowAnterior = GetHistoricalTagValue(prevTags, flowCandidates);

            if (flowAtual.HasValue)
                rdo.LubNovoLeitura24 = flowAtual.Value.ToString("N2", ptBr);

            var flowAnteriorValor = flowAnterior ?? flowAtual ?? 0d;
            if (flowAtual.HasValue)
                rdo.LubNovoLeitura00 = flowAnteriorValor.ToString("N2", ptBr);

            if (flowAtual.HasValue)
            {
                var consumo = Math.Max(0d, flowAtual.Value - flowAnteriorValor);
                rdo.LubNovoConsumo = consumo.ToString("N2", ptBr);
            }
        }

        private void PopulateManualReceiptFromReadings(RdoDto rdo, List<MidnightReadingValue> readings, CultureInfo ptBr)
        {
            string[] hfoBalancaTags = { "HFO_RECEBIDO_DIA_KG_BALANCA" };
            string[] hfoNfTags = { "HFO_RECEBIDO_DIA_KG_NF" };
            string[] hfoTruckTags = { "HFO_QUANTIDADE_CAMINHOES_DIA" };
            string[] daxTruckTags = { "QUANTIDE_DE_CAMINHÕES_DAX_OIL", "QUANTIDADE_DE_CAMINHÕES_DAX_OIL" };
            string[] brTruckTags = { "QUANTIDADE_DE_CAMINHÕES_BR" };
            string[] daxKgTags = { "KG_DE_ACORDO_COM_NOTA_FISCAL(DAX_OIL)" };
            string[] brKgTags = { "KG_DE_ACORDO_COM_NOTA_FISCAL(BR)" };
            string[] lfoBalancaTags = { "LFO_RECEBIDO_DIA_KG_BALANCA" };
            string[] lfoNfTags = { "LFO_RECEBIDO_DIA_KG_NF", "KG_DE_ACORDO_COM_NOTA_FISCAL(LFO)" };
            string[] lfoTruckTags = { "LFO_QUANTIDADE_CAMINHOES_DIA", "QUANTIDE_DE_CAMINHÕES_DE_LFO", "QUANTIDE_DE_CAMINHÕES_DE_LFO_(DIESEL)", "QUANTIDE DE CAMINHÕES DE LFO (DIESEL)" };
            string[] loBalancaTags = { "LO_RECEBIDO_DIA_KG_BALANCA" };
            string[] loNfTags = { "LO_RECEBIDO_DIA_KG_NF", "COMB_LUB_VOLUME", "LO,_VOLUME_MÁSSICO_RECEBIDO" };
            string[] loTruckTags = { "LO_QUANTIDADE_CAMINHOES_DIA", "COMB_LUB_CAMINHOES", "LO,_QUANTIDADES_DE_CAMINHÕES_RECEB" };

            string[] borraTruckTags = { "BORRA_CAMINHOES", "BORRA,_QUANTIDADES_DE_CAMINHÕES_DESC." };
            string[] borraKgTags = { "BORRA_VOLUME", "BORRA,_VOLUME_DESCARREGADO_(KG)" };
            string[] loUsedTruckTags = { "LUBE_OIL_USED,_QUANTIDADES_DE_CAMINHÕES_DESC." };
            string[] loUsedKgTags = { "LUBE_OIL_USED,_VOLUME_DESCARREGADO_(KG)" };

            double hfoManualTrucks = GetCurrentTagValue(readings, hfoTruckTags) ?? 0d;
            double daxTrucks = GetCurrentTagValue(readings,
                daxTruckTags) ?? 0d;

            double brTrucks = GetCurrentTagValue(readings, brTruckTags) ?? 0d;

            double hfoTrucks = hfoManualTrucks > 0 ? hfoManualTrucks : (daxTrucks + brTrucks);
            if (hfoTrucks > 0)
                rdo.HfoCaminhoesQtd = hfoTrucks.ToString("N0", ptBr);

            double hfoBalanca = GetCurrentTagValue(readings, hfoBalancaTags) ?? 0d;
            if (hfoBalanca <= 0)
                hfoBalanca = (GetCurrentTagValue(readings, daxKgTags) ?? 0d) + (GetCurrentTagValue(readings, brKgTags) ?? 0d);
            if (hfoBalanca > 0)
                rdo.TotalHfoRec = hfoBalanca.ToString("N2", ptBr);

            double hfoNf = GetCurrentTagValue(readings, hfoNfTags) ?? 0d;
            double daxKg = GetCurrentTagValue(readings, daxKgTags) ?? 0d;
            double brKg = GetCurrentTagValue(readings, brKgTags) ?? 0d;
            if (hfoNf <= 0)
                hfoNf = daxKg + brKg;
            if (hfoNf > 0)
            {
                rdo.HfoVolumeMassico = hfoNf.ToString("N2", ptBr);
                rdo.TotalHfoRecebimentoNf = hfoNf.ToString("N2", ptBr);
            }

            double lfoTrucks = GetCurrentTagValue(readings,
                lfoTruckTags) ?? 0d;
            if (lfoTrucks > 0)
                rdo.LfoCaminhoesQtd = lfoTrucks.ToString("N0", ptBr);

            double lfoBalanca = GetCurrentTagValue(readings, lfoBalancaTags) ?? 0d;
            if (lfoBalanca <= 0)
                lfoBalanca = GetCurrentTagValue(readings, "LFO_RECEBIDO_DIA_KG_NF", "KG_DE_ACORDO_COM_NOTA_FISCAL(LFO)") ?? 0d;
            if (lfoBalanca > 0)
                rdo.Paa904LfoRec = lfoBalanca.ToString("N2", ptBr);

            double lfoNf = GetCurrentTagValue(readings, lfoNfTags) ?? 0d;
            if (lfoNf > 0)
                rdo.LfoVolumeMassico = lfoNf.ToString("N2", ptBr);

            double loTrucks = GetCurrentTagValue(readings,
                loTruckTags) ?? 0d;
            if (loTrucks > 0)
                rdo.LoCaminhoesQtd = loTrucks.ToString("N0", ptBr);

            double loBalanca = GetCurrentTagValue(readings, loBalancaTags) ?? 0d;
            if (loBalanca > 0)
                rdo.LoRecDiaKgBalanca = loBalanca.ToString("N2", ptBr);

            double loNf = GetCurrentTagValue(readings, loNfTags) ?? 0d;
            if (loNf > 0)
                rdo.LoVolumeMassico = loNf.ToString("N2", ptBr);

            // Acumulados mensais derivados dos dados de input de meia-noite
            double hfoTrucksMes = 0d;
            double lfoTrucksMes = 0d;
            double loTrucksMes = 0d;
            double hfoKgMes = 0d;
            double lfoKgMes = 0d;
            double loKgMes = 0d;
            double borraTrucksMes = 0d;
            double borraKgMes = 0d;
            double loUsedTrucksMes = 0d;
            double loUsedKgMes = 0d;

            try
            {
                var startMonth = new DateTime(rdo.DataOperacional.Year, rdo.DataOperacional.Month, 1);
                for (var day = startMonth; day <= rdo.DataOperacional.Date; day = day.AddDays(1))
                {
                    var dayReadings = _midnightRepo.GetReadingsForSession(day);
                    if (dayReadings == null || dayReadings.Count == 0)
                        continue;

                    var dayDaxTrucks = GetCurrentTagValue(dayReadings, daxTruckTags) ?? 0d;
                    var dayBrTrucks = GetCurrentTagValue(dayReadings, brTruckTags) ?? 0d;
                    var dayLfoTrucks = GetCurrentTagValue(dayReadings, lfoTruckTags) ?? 0d;
                    var dayLoTrucks = GetCurrentTagValue(dayReadings, loTruckTags) ?? 0d;
                    var dayHfoManualTrucks = GetCurrentTagValue(dayReadings, hfoTruckTags) ?? 0d;
                    var dayDaxKg = GetCurrentTagValue(dayReadings, daxKgTags) ?? 0d;
                    var dayBrKg = GetCurrentTagValue(dayReadings, brKgTags) ?? 0d;
                    var dayHfoBalanca = GetCurrentTagValue(dayReadings, hfoBalancaTags) ?? 0d;
                    var dayHfoNf = GetCurrentTagValue(dayReadings, hfoNfTags) ?? 0d;
                    var dayLfoBalanca = GetCurrentTagValue(dayReadings, lfoBalancaTags) ?? 0d;
                    var dayLfoNf = GetCurrentTagValue(dayReadings, lfoNfTags) ?? 0d;
                    var dayLoBalanca = GetCurrentTagValue(dayReadings, loBalancaTags) ?? 0d;
                    var dayLoNf = GetCurrentTagValue(dayReadings, loNfTags) ?? 0d;
                    var dayBorraTrucks = GetCurrentTagValue(dayReadings, borraTruckTags) ?? 0d;
                    var dayBorraKg = GetCurrentTagValue(dayReadings, borraKgTags) ?? 0d;
                    var dayLoUsedTrucks = GetCurrentTagValue(dayReadings, loUsedTruckTags) ?? 0d;
                    var dayLoUsedKg = GetCurrentTagValue(dayReadings, loUsedKgTags) ?? 0d;

                    if (dayHfoBalanca <= 0)
                        dayHfoBalanca = dayDaxKg + dayBrKg;
                    if (dayHfoNf <= 0)
                        dayHfoNf = dayDaxKg + dayBrKg;
                    if (dayLfoBalanca <= 0)
                        dayLfoBalanca = dayLfoNf;
                    if (dayLoBalanca <= 0)
                        dayLoBalanca = dayLoNf;

                    hfoTrucksMes += dayHfoManualTrucks > 0 ? dayHfoManualTrucks : (dayDaxTrucks + dayBrTrucks);
                    lfoTrucksMes += dayLfoTrucks;
                    loTrucksMes += dayLoTrucks;
                    hfoKgMes += dayHfoBalanca;
                    lfoKgMes += dayLfoBalanca;
                    loKgMes += dayLoBalanca;
                    borraTrucksMes += dayBorraTrucks;
                    borraKgMes += dayBorraKg;
                    loUsedTrucksMes += dayLoUsedTrucks;
                    loUsedKgMes += dayLoUsedKg;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[PopulateManualReceiptFromReadings] Erro ao derivar acumulados mensais dos inputs: {ex.Message}");
            }

            if (hfoTrucksMes > 0)
                rdo.HfoCaminhoesQtdMes = hfoTrucksMes.ToString("N0", ptBr);
            if (lfoTrucksMes > 0)
                rdo.LfoCaminhoesQtdMes = lfoTrucksMes.ToString("N0", ptBr);
            if (loTrucksMes > 0)
                rdo.LoCaminhoesQtdMes = loTrucksMes.ToString("N0", ptBr);
            if (hfoKgMes > 0)
                rdo.RecAcumulMesKgBalanca = hfoKgMes.ToString("N2", ptBr);
            if (lfoKgMes > 0)
                rdo.Paa904LfoAcum = lfoKgMes.ToString("N2", ptBr);
            if (loKgMes > 0)
                rdo.LoAcumulMesKgBalanca = loKgMes.ToString("N2", ptBr);

            double borraTrucks = GetCurrentTagValue(readings, borraTruckTags) ?? 0d;
            if (borraTrucks > 0)
                rdo.BorraCaminhoesQtd = borraTrucks.ToString("N0", ptBr);

            double borraKg = GetCurrentTagValue(readings, borraKgTags) ?? 0d;
            if (borraKg > 0)
                rdo.BorraVolumeKg = borraKg.ToString("N2", ptBr);
            if (borraKgMes > 0)
                rdo.BorraTotalDescarregadoMes = borraKgMes.ToString("N2", ptBr);
            if (borraTrucksMes > 0)
                rdo.BorraCaminhoesQtdMes = borraTrucksMes.ToString("N0", ptBr);

            double loUsedTrucks = GetCurrentTagValue(readings, loUsedTruckTags) ?? 0d;
            if (loUsedTrucks > 0)
                rdo.LoUsedCaminhoesQtd = loUsedTrucks.ToString("N0", ptBr);

            double loUsedKg = GetCurrentTagValue(readings, loUsedKgTags) ?? 0d;
            if (loUsedKg > 0)
                rdo.LoUsedVolumeKg = loUsedKg.ToString("N2", ptBr);
            if (loUsedKgMes > 0)
                rdo.LoUsedTotalDescarregadoMes = loUsedKgMes.ToString("N2", ptBr);
            if (loUsedTrucksMes > 0)
                rdo.LoUsedCaminhoesQtdMes = loUsedTrucksMes.ToString("N0", ptBr);

            // Fallback via controles operacionais (diesel e reposição de LO)
            if (_dbManager != null)
            {
                try
                {
                    var data = rdo.DataOperacional.Date;
                    var iniMes = new DateTime(data.Year, data.Month, 1);

                    // Abastecimento Diesel (controle tabular)
                    var dieselDia = _dbManager.ExecuteQuery(
                        @"SELECT COALESCE(SUM(quantidade_abastecida), 0) AS qtd_litros, COUNT(*) AS qtd_registros
                          FROM abastecimento_diesel
                          WHERE DATE(data_operacional) = DATE(?)",
                        ("data", data.ToString("yyyy-MM-dd")));

                    var dieselMes = _dbManager.ExecuteQuery(
                        @"SELECT COALESCE(SUM(quantidade_abastecida), 0) AS qtd_litros, COUNT(*) AS qtd_registros
                          FROM abastecimento_diesel
                          WHERE DATE(data_operacional) BETWEEN DATE(?) AND DATE(?)",
                        ("ini", iniMes.ToString("yyyy-MM-dd")),
                        ("fim", data.ToString("yyyy-MM-dd")));

                    var dieselLitrosDia = dieselDia.Rows.Count > 0 && dieselDia.Rows[0]["qtd_litros"] != DBNull.Value
                        ? Convert.ToDecimal(dieselDia.Rows[0]["qtd_litros"])
                        : 0m;
                    var dieselRegDia = dieselDia.Rows.Count > 0 && dieselDia.Rows[0]["qtd_registros"] != DBNull.Value
                        ? Convert.ToDecimal(dieselDia.Rows[0]["qtd_registros"])
                        : 0m;
                    var dieselLitrosMes = dieselMes.Rows.Count > 0 && dieselMes.Rows[0]["qtd_litros"] != DBNull.Value
                        ? Convert.ToDecimal(dieselMes.Rows[0]["qtd_litros"])
                        : 0m;

                    const decimal densidadeDieselKgL = 0.85m;
                    var dieselKgDia = dieselLitrosDia * densidadeDieselKgL;
                    var dieselKgMes = dieselLitrosMes * densidadeDieselKgL;

                    if ((!decimal.TryParse(rdo.LfoCaminhoesQtd, NumberStyles.Any, ptBr, out var lfoCam) || lfoCam <= 0m) && dieselRegDia > 0m)
                        rdo.LfoCaminhoesQtd = dieselRegDia.ToString("N0", ptBr);

                    if ((!decimal.TryParse(rdo.LfoVolumeMassico, NumberStyles.Any, ptBr, out var lfoKgAtual) || lfoKgAtual <= 0m) && dieselKgDia > 0m)
                        rdo.LfoVolumeMassico = dieselKgDia.ToString("N2", ptBr);

                    if ((!decimal.TryParse(rdo.Paa904LfoRec, NumberStyles.Any, ptBr, out var lfoRecDia) || lfoRecDia <= 0m) && dieselKgDia > 0m)
                        rdo.Paa904LfoRec = dieselKgDia.ToString("N2", ptBr);

                    if ((!decimal.TryParse(rdo.Paa904LfoAcum, NumberStyles.Any, ptBr, out var lfoRecMes) || lfoRecMes <= 0m) && dieselKgMes > 0m)
                        rdo.Paa904LfoAcum = dieselKgMes.ToString("N2", ptBr);

                    // Reposição LO (controles de reposição)
                    var loDia = _dbManager.ExecuteQuery(
                        @"SELECT COALESCE(SUM(quantidade_litros), 0) AS qtd_litros, COUNT(*) AS qtd_registros
                          FROM reposicao_oleo_lubrificante
                          WHERE DATE(data_operacional) = DATE(?)",
                        ("data", data.ToString("yyyy-MM-dd")));

                    var loMes = _dbManager.ExecuteQuery(
                        @"SELECT COALESCE(SUM(quantidade_litros), 0) AS qtd_litros, COUNT(*) AS qtd_registros
                          FROM reposicao_oleo_lubrificante
                          WHERE DATE(data_operacional) BETWEEN DATE(?) AND DATE(?)",
                        ("ini", iniMes.ToString("yyyy-MM-dd")),
                        ("fim", data.ToString("yyyy-MM-dd")));

                    var loLitrosDia = loDia.Rows.Count > 0 && loDia.Rows[0]["qtd_litros"] != DBNull.Value
                        ? Convert.ToDecimal(loDia.Rows[0]["qtd_litros"])
                        : 0m;
                    var loRegDia = loDia.Rows.Count > 0 && loDia.Rows[0]["qtd_registros"] != DBNull.Value
                        ? Convert.ToDecimal(loDia.Rows[0]["qtd_registros"])
                        : 0m;
                    var loLitrosMes = loMes.Rows.Count > 0 && loMes.Rows[0]["qtd_litros"] != DBNull.Value
                        ? Convert.ToDecimal(loMes.Rows[0]["qtd_litros"])
                        : 0m;

                    const decimal densidadeLoKgL = 0.90m;
                    var loKgDia = loLitrosDia * densidadeLoKgL;
                    var loKgMesFallback = loLitrosMes * densidadeLoKgL;

                    if ((!decimal.TryParse(rdo.LoCaminhoesQtd, NumberStyles.Any, ptBr, out var loCamAtual) || loCamAtual <= 0m) && loRegDia > 0m)
                        rdo.LoCaminhoesQtd = loRegDia.ToString("N0", ptBr);

                    if ((!decimal.TryParse(rdo.LoVolumeMassico, NumberStyles.Any, ptBr, out var loKgAtual) || loKgAtual <= 0m) && loKgDia > 0m)
                        rdo.LoVolumeMassico = loKgDia.ToString("N2", ptBr);

                    if ((!decimal.TryParse(rdo.CorpLubReposicaoNovo, NumberStyles.Any, ptBr, out var loRepDia) || loRepDia <= 0m) && loKgDia > 0m)
                        rdo.CorpLubReposicaoNovo = loKgDia.ToString("N2", ptBr);

                    if ((!decimal.TryParse(rdo.CorpLubReposicaoAcum, NumberStyles.Any, ptBr, out var loRepMes) || loRepMes <= 0m) && loKgMesFallback > 0m)
                        rdo.CorpLubReposicaoAcum = loKgMesFallback.ToString("N2", ptBr);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[PopulateManualReceiptFromReadings] Fallback controles erro: {ex.Message}");
                }
            }
        }

        private void ApplyResidueControlsToRdo(RdoDto rdo, DateTime operationalDate)
        {
            if (_dbManager == null)
                return;

            try
            {
                var ptBr = new CultureInfo("pt-BR");
                var monthStart = new DateTime(operationalDate.Year, operationalDate.Month, 1);

                var hasBorra = Convert.ToInt32(_dbManager.ExecuteScalar(
                    @"SELECT COUNT(1)
                      FROM controle_residuo_borra
                      WHERE DATE(data_operacional) BETWEEN DATE(?) AND DATE(?)
                        AND COALESCE(is_archived, 0) = 0",
                    ("ini", monthStart),
                    ("fim", operationalDate))) > 0;

                var hasOleoUsado = Convert.ToInt32(_dbManager.ExecuteScalar(
                    @"SELECT COUNT(1)
                      FROM controle_residuo_oleo_usado
                      WHERE DATE(data_operacional) BETWEEN DATE(?) AND DATE(?)
                        AND COALESCE(is_archived, 0) = 0",
                    ("ini", monthStart),
                    ("fim", operationalDate))) > 0;

                if (!hasBorra && !hasOleoUsado)
                    return;

                var repo = new ControleResiduosOleososRepository(_dbManager);
                var resumo = repo.GetResumo(operationalDate);

                if (hasBorra)
                {
                    rdo.BorraConsumo = resumo["BorraDia"].ToString("N2", ptBr);
                    rdo.BorraAcumMes = resumo["BorraMes"].ToString("N2", ptBr);
                }

                if (hasOleoUsado)
                {
                    rdo.OleoUsadoConsumo = resumo["OleoUsadoDia"].ToString("N2", ptBr);
                    rdo.OleoUsadoAcumMes = resumo["OleoUsadoMes"].ToString("N2", ptBr);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ApplyResidueControlsToRdo] Erro ao aplicar resíduos: {ex.Message}");
            }
        }

        private double? GetCurrentTagValue(List<MidnightReadingValue> readings, params string[] candidates)
        {
            if (readings == null || candidates == null || candidates.Length == 0)
                return null;

            foreach (var candidate in candidates.Where(c => !string.IsNullOrWhiteSpace(c)))
            {
                var exact = readings.FirstOrDefault(r =>
                    !string.IsNullOrWhiteSpace(r.TagName) &&
                    string.Equals(r.TagName, candidate, StringComparison.OrdinalIgnoreCase));
                if (exact?.CurrentDayValue.HasValue == true)
                    return exact.CurrentDayValue.Value;
            }

            var normalizedCandidates = candidates
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(NormalizeTag)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var item in readings)
            {
                if (item?.CurrentDayValue == null || string.IsNullOrWhiteSpace(item.TagName))
                    continue;

                if (normalizedCandidates.Contains(NormalizeTag(item.TagName)))
                    return item.CurrentDayValue.Value;
            }

            return null;
        }

        private double? GetHistoricalTagValue(
            Dictionary<string, (double? num, string txt)> prevTags,
            params string[] candidates)
        {
            if (prevTags == null || candidates == null || candidates.Length == 0)
                return null;

            foreach (var candidate in candidates.Where(c => !string.IsNullOrWhiteSpace(c)))
            {
                if (prevTags.TryGetValue(candidate, out var exact) && exact.num.HasValue)
                    return exact.num.Value;
            }

            var normalizedCandidates = candidates
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(NormalizeTag)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var kv in prevTags)
            {
                if (string.IsNullOrWhiteSpace(kv.Key) || !kv.Value.num.HasValue)
                    continue;

                if (normalizedCandidates.Contains(NormalizeTag(kv.Key)))
                    return kv.Value.num.Value;
            }

            return null;
        }

        private static string NormalizeTag(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return string.Empty;

            var decomposed = input.Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder(decomposed.Length);

            foreach (char c in decomposed)
            {
                var category = CharUnicodeInfo.GetUnicodeCategory(c);
                if (category != UnicodeCategory.NonSpacingMark)
                    builder.Append(c);
            }

            var noDiacritics = builder.ToString().Normalize(NormalizationForm.FormC).ToUpperInvariant();
            return Regex.Replace(noDiacritics, "[^A-Z0-9]", string.Empty);
        }

        private void FlattenUgsToProperties(RdoDto rdo)
        {
            if (rdo.Ugs == null) return;

            // 1. GERAL (Energia / Motor)
            foreach (var ug in rdo.Ugs)
            {
                string prefix = $"Ug{ug.Id:D2}"; 
                SetProp(rdo, $"{prefix}Geracao", ug.Geracao);
                SetProp(rdo, $"{prefix}PotMedia", ug.PotMedia);
                SetProp(rdo, $"{prefix}AcumMes", ug.AcumMes);
                SetProp(rdo, $"{prefix}Partidas", ug.Partidas);
                SetProp(rdo, $"{prefix}TempoOp", ug.TempoOp);
                SetProp(rdo, $"{prefix}TempoOpAcum", ug.TempoOpAcum);
                SetProp(rdo, $"{prefix}Horimetro", ug.Horimetro);
                SetProp(rdo, $"{prefix}Lavagem", ug.Lavagem);

                // Carter / Oleo
                SetProp(rdo, $"{prefix}CarterVar", ug.CarterVar);
                SetProp(rdo, $"{prefix}CarterConsumo", ug.CarterConsumo);
                SetProp(rdo, $"{prefix}CarterConsumoLit", ug.CarterConsumo);
                SetProp(rdo, $"{prefix}CarterRelacao", ug.CarterRelacao);
                SetProp(rdo, $"{prefix}CarterNivel", ug.CarterNivel);
                SetProp(rdo, $"{prefix}CarterCompletado", ug.CarterCompletado);
                SetProp(rdo, $"{prefix}CarterSloc", ug.CarterSloc);
            }

            // 2. COMBUSTÍVEL
            if (rdo.CombustiveisUg != null)
            {
                foreach (var c in rdo.CombustiveisUg)
                {
                    string prefix = $"Ug{c.Id:D2}";
                    SetProp(rdo, $"{prefix}CombWois", c.WoisSum);
                    SetProp(rdo, $"{prefix}CombSfoc", c.Sfoc);
                    SetProp(rdo, $"{prefix}CombMedidor", c.Medidor);
                    SetProp(rdo, $"{prefix}CombSfocAcum", c.SfocAcum);
                    SetProp(rdo, $"{prefix}CombFluxAcum", c.Medidor);
                    SetProp(rdo, $"{prefix}CombFluxMedia", c.FluxAcum);
                }
            }

            // 3. SEPARADORES
            if (rdo.Separadores != null)
            {
                foreach (var s in rdo.Separadores)
                {
                    string prefix = $"Sep{s.Id:D2}";
                    SetProp(rdo, $"{prefix}Horim", s.Horimetro);
                    SetProp(rdo, $"{prefix}Dia", s.HorasDia);
                    SetProp(rdo, $"{prefix}Mes", s.HorasMes);
                }
            }
        }

        private void SetProp(RdoDto rdo, string propName, string value)
        {
            if (string.IsNullOrEmpty(propName) || propName == "-") return;
            var prop = typeof(RdoDto).GetProperty(propName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (prop != null && prop.CanWrite && prop.PropertyType == typeof(string))
            {
                prop.SetValue(rdo, value);
            }
        }
    }

    /// <summary>
    /// Factory para criar instância de RdoDataPopulationService com todas as dependências
    /// </summary>
    public static class RdoDataPopulationServiceFactory
    {
        public static RdoDataPopulationService Create(DatabaseManager dbManager)
        {
            var operationalSettings = new OperationalSettingsRepository(dbManager);
            var sfocLimits = operationalSettings.GetAllSfocLimits();
            var sfocAccumulatedLimit = operationalSettings.GetSfocLimitAcumuladoPadrao();

            return new RdoDataPopulationService(
                new GeneratorReadingRepository(dbManager),
                new MidnightReadingRepository(dbManager),
                new LiquidEnergyRepository(dbManager),
                new FuelRepository(dbManager),
                new OilRepository(dbManager),
                new RepOleoRepository(dbManager),
                new CalculationService(sfocLimits, sfocAccumulatedLimit),
                dbManager
            );
        }
    }
}
