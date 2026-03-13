using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using SIGO.Core.Models;
using SIGO.Core.Helpers;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.UI.Services
{
    /// <summary>
    /// RdoDataGateway - Orquestra o carregamento inteligente de dados da RDO baseado em:
    /// 1. Se é dia aberto (rascunho/preenchimento) = carrega de GeneratorReadings
    /// 2. Se é dia fechado (histórico) = carrega de UGxx_HourlyLog ou tabelas histórico
    /// 
    /// Funciona como um "cache inteligente" que:
    /// - Limpa GeneratorReadings ao mudar de data
    /// - Carrega dados apropriados (draft ou consolidated)
    /// - Deixa RdoDataPopulationService fazer o trabalho de transformação/cálculo
    /// 
    /// FLUXO DE DADOS:
    /// ├─ RASCUNHO (Dia Aberto / Hoje):
    /// │  ├─ UI preenchimento → salva em GeneratorReadings (SaveGeneratorReadingsForPreview)
    /// │  ├─ UI preenchimento → salva em UGxx_HourlyLog hora 23 (SaveHourlyData)
    /// │  └─ RdoDataGateway apenas valida que GeneratorReadings tem dados
    /// │
    /// └─ CONSOLIDADO (Dia Fechado / Passado):
    ///    ├─ Consulta GeneratorReadings para energia (gen_kwh delta)
    ///    ├─ Consulta UGxx_HourlyLog hora 23 para dados não-energéticos por UG
    ///    ├─ Insere em GeneratorReadings para RdoDataPopulationService processar
    ///    └─ SessionId é criado/reutilizado baseado na data
    /// </summary>
    public class RdoDataGateway_v2
    {
        private readonly DatabaseManager _dbManager;
        private readonly GeneratorReadingRepository _generatorReadingRepository;
        private readonly MidnightReadingRepository _midnightReadingRepository;

        private static double? ParseDbDouble(object? value)
        {
            if (value == null || value == DBNull.Value)
            {
                return null;
            }

            return value switch
            {
                double d => d,
                float f => f,
                decimal m => (double)m,
                int i => i,
                long l => l,
                short s => s,
                string str => ParseFlexibleDouble(str),
                _ => ParseFlexibleDouble(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty)
            };
        }

        private static double? ParseFlexibleDouble(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                return null;
            }

            var text = input.Trim();
            int comma = text.LastIndexOf(',');
            int dot = text.LastIndexOf('.');

            if (comma >= 0 && dot >= 0)
            {
                if (comma > dot)
                {
                    text = text.Replace(".", string.Empty).Replace(",", ".");
                }
                else
                {
                    text = text.Replace(",", string.Empty);
                }
            }
            else if (comma >= 0)
            {
                text = text.Replace(",", ".");
            }

            if (double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var normalized))
            {
                return normalized;
            }

            if (double.TryParse(input, NumberStyles.Any, CultureInfo.GetCultureInfo("pt-BR"), out var ptBr))
            {
                return ptBr;
            }

            if (double.TryParse(input, NumberStyles.Any, CultureInfo.InvariantCulture, out var inv))
            {
                return inv;
            }

            return null;
        }

        private DateTime? _lastLoadedDate = null; // Rastreia que data foi carregada
        private static readonly ConcurrentDictionary<DateOnly, bool> _consolidatedDatesCache = new();

        public RdoDataGateway_v2(
            DatabaseManager dbManager,
            GeneratorReadingRepository generatorReadingRepository,
            MidnightReadingRepository midnightReadingRepository)
        {
            _dbManager = dbManager ?? throw new ArgumentNullException(nameof(dbManager));
            _generatorReadingRepository = generatorReadingRepository ?? throw new ArgumentNullException(nameof(generatorReadingRepository));
            _midnightReadingRepository = midnightReadingRepository ?? throw new ArgumentNullException(nameof(midnightReadingRepository));
        }

        /// <summary>
        /// Carrega dados para RDO de uma data específica
        /// Orquestra: limpeza → determinação de fonte → carregamento
        /// </summary>
        public async Task<bool> LoadRdoForDateAsync(DateTime operationalDate, Action<double, string>? onProgress = null)
        {
            try
            {
                onProgress?.Invoke(0.05, "Iniciando carga de dados...");

                // Se a data é a mesma, não precisa recarregar
                if (_lastLoadedDate == operationalDate)
                {
                    System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Data {operationalDate:dd/MM/yyyy} já carregada em cache. Usando cache existente.");
                    onProgress?.Invoke(1.0, "Dados já disponíveis em cache");
                    return true;
                }

                // Determinar se é dia aberto ou fechado
                bool isDayOpen = await IsDayOpenAsync(operationalDate);
                var dateKey = DateOnly.FromDateTime(operationalDate.Date);

                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Carregando RDO para {operationalDate:dd/MM/yyyy} (Dia {(isDayOpen ? "Aberto" : "Fechado")})");

                // Carregar dados apropriados
                if (isDayOpen)
                {
                    // Dia aberto: dados já estão em GeneratorReadings
                    System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Carregando dados de rascunho...");
                    await LoadDraftDataAsync(operationalDate);
                    onProgress?.Invoke(1.0, "Dados de preview carregados");
                }
                else
                {
                    if (_consolidatedDatesCache.ContainsKey(dateKey))
                    {
                        if (HasConsolidatedArtifacts(operationalDate))
                        {
                            System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Data consolidada {operationalDate:dd/MM/yyyy} já aquecida em cache de sessão. Pulando reconsolidação.");
                            _lastLoadedDate = operationalDate;
                            onProgress?.Invoke(1.0, "Consolidação já em cache");
                            return true;
                        }

                        _consolidatedDatesCache.TryRemove(dateKey, out _);
                        System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Cache inválido para {operationalDate:dd/MM/yyyy}: artefatos não encontrados. Reprocessando consolidação.");
                    }

                    // Dia fechado: carrega de históricos consolidados
                    System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Carregando dados de históricos consolidados...");
                    await LoadConsolidatedDataAsync(operationalDate, onProgress);
                    if (HasConsolidatedArtifacts(operationalDate))
                    {
                        _consolidatedDatesCache[dateKey] = true;
                    }
                }

                _lastLoadedDate = operationalDate;
                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] RDO para {operationalDate:dd/MM/yyyy} carregada com sucesso");
                onProgress?.Invoke(1.0, "Consolidação concluída");

                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] ERRO ao carregar RDO: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Determina se um dia está aberto (em preenchimento) ou fechado (consolidado)
        /// Lógica: Se é hoje ou futuro = aberto | Se é passado = fechado
        /// </summary>
        private async Task<bool> IsDayOpenAsync(DateTime operationalDate)
        {
            return await Task.FromResult(operationalDate.Date >= DateTime.Today);
        }

        private bool HasConsolidatedArtifacts(DateTime operationalDate)
        {
            try
            {
                var dateText = operationalDate.Date.ToString("yyyy-MM-dd");

                var preCalcCount = _dbManager.ExecuteScalar(
                    "SELECT COUNT(*) FROM rdo_pre_calculated_daily WHERE data_operacional = @d AND is_preview = 0",
                    ("@d", dateText));

                var snapshotCount = _dbManager.ExecuteScalar(
                    "SELECT COUNT(*) FROM rdo_snapshot_geral WHERE data_operacional = @d AND is_preview = 0",
                    ("@d", dateText));

                int preCalc = preCalcCount == null || preCalcCount == DBNull.Value ? 0 : Convert.ToInt32(preCalcCount);
                int snapshot = snapshotCount == null || snapshotCount == DBNull.Value ? 0 : Convert.ToInt32(snapshotCount);

                return preCalc > 0 || snapshot > 0;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Verifica se existem dados consolidados para uma data
        /// </summary>
        private async Task<bool> HasHistoricalDataAsync(DateTime operationalDate)
        {
            try
            {
                string query = "SELECT COUNT(*) FROM GeneratorReadings WHERE DATE(datetime((SELECT timestamp_sistema FROM MidnightReadingSessions WHERE reading_date = DATE(?)))) = DATE(?)";
                var result = await _dbManager.ExecuteQueryAsync(query, 
                    ("data", operationalDate.ToString("yyyy-MM-dd")),
                    ("data2", operationalDate.ToString("yyyy-MM-dd")));

                if (result != null && result.Rows.Count > 0)
                {
                    int count = result.Rows[0][0] is DBNull ? 0 : Convert.ToInt32(result.Rows[0][0]);
                    return count > 0;
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Carrega dados do preenchimento (rascunho) para o cache
        /// Rascunho = dados sendo editados na UI, ainda não finalizados
        /// Fonte: GeneratorReadings (já está salvo por SaveDraft_Click em MidnightReadingInputPage)
        /// 
        /// O que já existe em GeneratorReadings:
        /// - UGs 1-20 com gen_kwh, fluxometro_kg, consumo_combustivel_s01, etc.
        /// - Dados foram salvos por SaveGeneratorReadingsForPreview()
        /// - Status, descrição de indisponibilidade, previsão de retorno
        /// - Abastecimento lub oil
        /// </summary>
        private async Task<bool> LoadDraftDataAsync(DateTime operationalDate)
        {
            try
            {
                // Rascunho já está em GeneratorReadings
                // SaveDraft_Click em MidnightReadingInputPage já popula GeneratorReadings
                // Nada a fazer aqui - apenas validar que dados existem

                var dateString = operationalDate.ToString("yyyy-MM-dd");
                string validateQuery = @"
                    SELECT COUNT(*) FROM GeneratorReadings gr
                    INNER JOIN MidnightReadingSessions mrs ON gr.session_id = mrs.id
                    WHERE DATE(mrs.reading_date) = DATE(?)";

                var result = await _dbManager.ExecuteQueryAsync(validateQuery, 
                    ("date", dateString));

                int recordCount = result != null && result.Rows.Count > 0 
                    ? Convert.ToInt32(result.Rows[0][0]) 
                    : 0;

                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway.LoadDraftDataAsync] {recordCount} registros de rascunho encontrados para {dateString}");
                
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Erro ao carregar dados de rascunho: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Carrega dados de históricos consolidados para GeneratorReadings (cache)
        /// Consolidado = dados finalizados e armazenados em múltiplas tabelas:
        /// 
        /// Prioridade de Fontes:
        /// 1. MidnightReadingValue - Dados salvos via UI (SaveReading) - PRIMARY
        /// 2. GeneratorReadings para kWh (Delta entre leituras)
        /// 3. UGxx_HourlyLog hora 23 para dados não-energéticos por UG
        /// 4. Insere consolidado em GeneratorReadings para RdoDataPopulationService ler
        /// 5. SessionId é criado baseado na data (ou reutilizado)
        /// 
        /// IMPORTANTE: MidnightReadingValue tem PRIORIDADE pois é a fonte mais atualizada!
        /// </summary>
        private async Task<bool> LoadConsolidatedDataAsync(DateTime operationalDate, Action<double, string>? onProgress = null)
        {
            try
            {
                var dateString = operationalDate.ToString("yyyy-MM-dd");
                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway.LoadConsolidatedDataAsync] Verificando consolidação para {dateString}");

                int sessionId = EnsureSessionForDate(operationalDate);
                onProgress?.Invoke(0.1, "Sessão operacional identificada.");

                // NOVA ARQUITETURA: Não ficamos mais montando os 20 INSERTS (um por UG) toda vez
                // que o RDO é aberto. O cálculo é feito no Backend/Save do aplicativo e gravado
                // nas tabelas de pré-cálculo (`rdo_pre_calculated_daily`).
                //
                // Aqui apenas verificamos se por algum motivo (ex: migração de versão) 
                // o dia atual não está pré-calculado. Se não estiver, rodaremos o migrador.
                var precalcRepo = new RdoPreCalculatedRepository(_dbManager);
                if (!precalcRepo.HasCalculatedDataForDate(operationalDate))
                {
                    System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] {dateString} não está na tabela de resumo pré-calculado. Disparando migrador/consolidador em fallback.");
                    onProgress?.Invoke(0.5, "Consolidando dia histórico pendente...");
                    var migrator = new RdoPreCalculatedDataMigrator(_dbManager);
                    // Opcionalmente podemos forçar para aquela data específica no futuro, mas o padrão avalia todas pendentes.
                    await migrator.MigrateDateAsync(operationalDate, onProgress);
                }

                // Garantir snapshot consolidado para o render (RDO / RDO Corporativo)
                var snapshotRepo = new RdoSnapshotRepository(_dbManager);
                var consolidatedSnapshot = snapshotRepo.GetGeralForDate(operationalDate, isPreview: false);
                if (consolidatedSnapshot == null)
                {
                    onProgress?.Invoke(0.8, "Gerando snapshot consolidado...");
                    var snapshotService = new RdoSnapshotService(_dbManager);
                    await snapshotService.HydrateAllAsync(operationalDate, isPreview: false);
                }

                // E agora retornamos true na velocidade da luz para o RdoDataPopulationService cuidar da visualização
                onProgress?.Invoke(1.0, "Consolidação concluída");
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Erro ao carregar dados consolidados: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Carrega TODAS as leituras de MidnightReadingValue para a data
        /// Retorna dicionário estruturado para fácil lookup por TagName
        /// </summary>
        private Dictionary<string, MidnightReadingValue> LoadMidnightReadingValuesAsync(DateTime operationalDate)
        {
            try
            {
                var dateString = operationalDate.ToString("yyyy-MM-dd");
                string query = @"
                    SELECT v.category, v.tag_name, v.tag_canonical, v.reading_value, v.text_value, v.reading_unit
                    FROM MidnightReadingValues v
                    INNER JOIN MidnightReadingSessions s ON v.session_id = s.id
                    WHERE DATE(s.reading_date) = DATE(?)";

                var result = _dbManager.ExecuteQuery(query, ("date", dateString));

                var readings = new Dictionary<string, MidnightReadingValue>(StringComparer.OrdinalIgnoreCase);

                if (result?.Rows.Count > 0)
                {
                    foreach (DataRow row in result.Rows)
                    {
                        var reading = new MidnightReadingValue
                        {
                            Group = row["category"]?.ToString() ?? string.Empty,
                            TagName = row["tag_name"]?.ToString() ?? string.Empty,
                            CurrentDayValue = ParseDbDouble(row["reading_value"]),
                            CurrentDayText = row["text_value"]?.ToString(),
                            ReadingUnit = row["reading_unit"]?.ToString() ?? string.Empty
                        };

                        if (!string.IsNullOrEmpty(reading.TagName))
                        {
                            readings[reading.TagName] = reading;

                            var canonical = row.Table.Columns.Contains("tag_canonical")
                                ? row["tag_canonical"]?.ToString()
                                : null;

                            if (string.IsNullOrWhiteSpace(canonical))
                            {
                                canonical = SemanticLabelDictionary.ToCanonicalKey(reading.TagName);
                            }

                            if (!string.IsNullOrWhiteSpace(canonical) && !readings.ContainsKey(canonical))
                            {
                                readings[canonical] = reading;
                            }
                        }
                    }
                }
                else
                {
                    // Fallback legado: leituras_meia_noite (evita perder dados antigos)
                    string legacyQuery = @"
                        SELECT numero_leitura, valor_leitura
                        FROM leituras_meia_noite
                        WHERE DATE(data_operacional) = DATE(?)";

                    var legacyResult = _dbManager.ExecuteQuery(legacyQuery, ("date", dateString));
                    if (legacyResult?.Rows.Count > 0)
                    {
                        foreach (DataRow row in legacyResult.Rows)
                        {
                            var tagName = row["numero_leitura"]?.ToString() ?? string.Empty;
                            if (string.IsNullOrEmpty(tagName))
                            {
                                continue;
                            }

                            readings[tagName] = new MidnightReadingValue
                            {
                                TagName = tagName,
                                CurrentDayValue = ParseDbDouble(row["valor_leitura"]),
                                CurrentDayText = row["valor_leitura"]?.ToString()
                            };
                        }
                    }
                }

                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] {readings.Count} leituras MidnightReadingValues carregadas para {dateString}");
                return readings;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Erro ao carregar MidnightReadingValue: {ex.Message}");
                return new Dictionary<string, MidnightReadingValue>();
            }
        }

        /// <summary>
        /// Carrega dados consolidados de uma UG específica de suas fontes
        /// Retorna um dicionário com os campos ordenados
        /// 
        /// Prioridade:
        /// 1. MidnightReadingValue (dados da UI, mais atualizados)
        /// 2. GeneratorReadings (para energia)
        /// 3. UGxx_HourlyLog hora 23 (para outros dados)
        /// </summary>
        private async Task<Dictionary<string, object>?> LoadUgConsolidatedDataAsync(int ugNumber, DateTime operationalDate, Dictionary<string, MidnightReadingValue>? midnightReadings = null)
        {
            try
            {
                var dateString = operationalDate.ToString("yyyy-MM-dd");
                var data = new Dictionary<string, object>();

                // PRIORIDADE 1: MidnightReadingValue (dados da UI) 
                // Mapear tags de UG para campos de GeneratorReadings
                if (midnightReadings != null && midnightReadings.Count > 0)
                {
                    // Mapeamento de TagName → campo GeneratorReadings
                    var ugPrefix = $"KWH {ugNumber}";
                    if (TryGetReading(midnightReadings, ugPrefix, out var val))
                        data["gen_kwh"] = Convert.ToDecimal(val.CurrentDayValue ?? 0);

                    ugPrefix = $"KVARH {ugNumber}";
                    if (TryGetReading(midnightReadings, ugPrefix, out val))
                        data["gen_kvarh"] = Convert.ToDecimal(val.CurrentDayValue ?? 0);

                    ugPrefix = $"S01 {ugNumber}";
                    if (TryGetReading(midnightReadings, ugPrefix, out val))
                        data["consumo_s01"] = Convert.ToDecimal(val.CurrentDayValue ?? 0);

                    ugPrefix = $"Engine {ugNumber}";
                    if (TryGetReading(midnightReadings, ugPrefix, out val))
                        data["numero_partidas"] = Convert.ToInt32(val.CurrentDayValue ?? 0);

                    ugPrefix = $"Fluxômetro Engine {ugNumber}";
                    if (TryGetReading(midnightReadings, ugPrefix, out val))
                        data["fluxometro_kg"] = Convert.ToDecimal(val.CurrentDayValue ?? 0);

                    ugPrefix = $"HMR {ugNumber}";
                    if (TryGetReading(midnightReadings, ugPrefix, out val))
                        data["hmr_1"] = Convert.ToDecimal(val.CurrentDayValue ?? 0);

                    ugPrefix = $"Nivel Carter DG {ugNumber}";
                    if (TryGetReading(midnightReadings, ugPrefix, out val))
                        data["nivel_carter_cm"] = Convert.ToDecimal(val.CurrentDayValue ?? 0);

                    ugPrefix = $"MOTOR {ugNumber}";
                    if (TryGetReading(midnightReadings, ugPrefix, out val))
                        data["lavagem_turbina"] = Convert.ToDecimal(val.CurrentDayValue ?? 0);

                    ugPrefix = $"STATUS UG # {ugNumber:D2}";
                    if (TryGetReading(midnightReadings, ugPrefix, out val))
                        data["status"] = val.CurrentDayText ?? "";

                    ugPrefix = $"DESCRIÇÃO DA INDISPONIBILIDADE UG # {ugNumber:D2}";
                    if (TryGetReading(midnightReadings, ugPrefix, out val))
                        data["descricao"] = val.CurrentDayText ?? "";

                    ugPrefix = $"PREVISÃO DE RETORNO UG # {ugNumber:D2}";
                    if (TryGetReading(midnightReadings, ugPrefix, out val))
                        data["previsao"] = val.CurrentDayText ?? "";

                    ugPrefix = $"COMPLETADO OLEO UG {ugNumber:D2}, LITROS";
                    if (!TryGetReading(midnightReadings, ugPrefix, out val))
                    {
                        ugPrefix = $"UG # {ugNumber:D2}";
                        TryGetReading(midnightReadings, ugPrefix, out val);
                    }
                    if (val != null)
                        data["abastecimento_lub"] = Convert.ToDecimal(val.CurrentDayValue ?? 0);

                    System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] UG{ugNumber:D2}: Carregada {data.Count} campos de MidnightReadingValue");
                }

                // PRIORIDADE 2: Se dados não estão em MidnightReadingValue, complementar de outras fontes
                
                // Se gen_kwh não foi carregado de MidnightReadingValue, tenta GeneratorReadings
                if (!data.ContainsKey("gen_kwh"))
                {
                    string kwhQuery = @"
                        SELECT gr.gen_kwh FROM GeneratorReadings gr
                        INNER JOIN MidnightReadingSessions mrs ON gr.session_id = mrs.id
                        WHERE gr.generator_number = ? AND DATE(mrs.reading_date) = DATE(?)
                        LIMIT 1";

                    var kwhResult = await _dbManager.ExecuteQueryAsync(kwhQuery,
                        ("ug", ugNumber),
                        ("date", dateString));

                    if (kwhResult?.Rows.Count > 0 && kwhResult.Rows[0][0] is not DBNull)
                    {
                        data["gen_kwh"] = Convert.ToDecimal(kwhResult.Rows[0][0]);
                        System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] UG{ugNumber:D2}: gen_kwh carregado de GeneratorReadings");
                    }
                }

                // PRIORIDADE 3: UGxx_HourlyLog hora 23 - Dados por hora (end-of-day snapshot) como fallback
                string tableName = $"UG{ugNumber:D2}_HourlyLog";
                string hourlyQuery = $@"
                    SELECT 
                        gen_kwh, gen_kvarh, consumo_s01, numero_partidas,
                        fluxometro_kg, nivel_carter_cm, lavagem_turbina, 
                        status, descricao_indisponibilidade, previsao_retorno, 
                        abastecimento_lub_oil, hmr_1, hmr_2, hmr_3, hmr_4, hmr_5
                    FROM {tableName}
                    WHERE operational_date = DATE(?) AND hour = 23
                    LIMIT 1";

                var hourlyResult = await _dbManager.ExecuteQueryAsync(hourlyQuery,
                    ("date", dateString));

                if (hourlyResult?.Rows.Count > 0)
                {
                    var row = hourlyResult.Rows[0];
                    
                    // Mapear colunas APENAS se não foram carregadas de MidnightReadingValue
                    if (!data.ContainsKey("gen_kwh") && row[0] is not DBNull) data["gen_kwh"] = Convert.ToDecimal(row[0]);
                    if (!data.ContainsKey("gen_kvarh") && row[1] is not DBNull) data["gen_kvarh"] = Convert.ToDecimal(row[1]);
                    if (!data.ContainsKey("consumo_s01") && row[2] is not DBNull) data["consumo_s01"] = Convert.ToDecimal(row[2]);
                    if (!data.ContainsKey("numero_partidas") && row[3] is not DBNull) data["numero_partidas"] = Convert.ToInt32(row[3]);
                    if (!data.ContainsKey("fluxometro_kg") && row[4] is not DBNull) data["fluxometro_kg"] = Convert.ToDecimal(row[4]);
                    if (!data.ContainsKey("nivel_carter_cm") && row[5] is not DBNull) data["nivel_carter_cm"] = Convert.ToDecimal(row[5]);
                    if (!data.ContainsKey("lavagem_turbina") && row[6] is not DBNull) data["lavagem_turbina"] = Convert.ToDecimal(row[6]);
                    if (!data.ContainsKey("status") && row[7] is not DBNull) data["status"] = row[7].ToString() ?? string.Empty;
                    if (!data.ContainsKey("descricao") && row[8] is not DBNull) data["descricao"] = row[8].ToString() ?? string.Empty;
                    if (!data.ContainsKey("previsao") && row[9] is not DBNull) data["previsao"] = row[9].ToString() ?? string.Empty;
                    if (!data.ContainsKey("abastecimento_lub") && row[10] is not DBNull) data["abastecimento_lub"] = Convert.ToDecimal(row[10]);
                    if (!data.ContainsKey("hmr_1") && row[11] is not DBNull) data["hmr_1"] = Convert.ToDecimal(row[11]);
                    if (!data.ContainsKey("hmr_2") && row[12] is not DBNull) data["hmr_2"] = Convert.ToDecimal(row[12]);
                    if (!data.ContainsKey("hmr_3") && row[13] is not DBNull) data["hmr_3"] = Convert.ToDecimal(row[13]);
                    if (!data.ContainsKey("hmr_4") && row[14] is not DBNull) data["hmr_4"] = Convert.ToDecimal(row[14]);
                    if (!data.ContainsKey("hmr_5") && row[15] is not DBNull) data["hmr_5"] = Convert.ToDecimal(row[15]);
                }

                return data.Count > 0 ? data : null;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Erro ao ler UG{ugNumber:D2}: {ex.Message}");
                return null;
            }
        }

        private static bool TryGetReading(
            Dictionary<string, MidnightReadingValue> midnightReadings,
            string description,
            [NotNullWhen(true)] out MidnightReadingValue? value)
        {
            var tag = TagHelper.GetTagName(description);
            return midnightReadings.TryGetValue(tag, out value);
        }

        /// <summary>
        /// Insere um registro consolidado em GeneratorReadings
        /// Mapeia dados do histórico para as colunas esperadas
        /// </summary>
        private async Task<bool> InsertConsolidatedReadingAsync(
            int sessionId, int ugNumber, Dictionary<string, object> data, DateTime operationalDate)
        {
            try
            {
                string insertQuery = @"
                    INSERT INTO GeneratorReadings (
                        session_id, generator_number, 
                        gen_kwh, gen_kvarh, consumo_combustivel_s01,
                        numero_partidas, fluxometro_kg, nivel_carter_cm,
                        lavagem_turbina, status, descricao_indisponibilidade,
                        previsao_retorno, abastecimento_lub_oil_litros,
                        hmr_1, hmr_2, hmr_3, hmr_4, hmr_5,
                        created_at
                    ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                    ON CONFLICT(session_id, generator_number) DO UPDATE SET
                        gen_kwh = excluded.gen_kwh,
                        gen_kvarh = excluded.gen_kvarh,
                        consumo_combustivel_s01 = excluded.consumo_combustivel_s01,
                        numero_partidas = excluded.numero_partidas,
                        fluxometro_kg = excluded.fluxometro_kg,
                        nivel_carter_cm = excluded.nivel_carter_cm,
                        lavagem_turbina = excluded.lavagem_turbina,
                        status = excluded.status,
                        descricao_indisponibilidade = excluded.descricao_indisponibilidade,
                        previsao_retorno = excluded.previsao_retorno,
                        abastecimento_lub_oil_litros = excluded.abastecimento_lub_oil_litros,
                        hmr_1 = excluded.hmr_1,
                        hmr_2 = excluded.hmr_2,
                        hmr_3 = excluded.hmr_3,
                        hmr_4 = excluded.hmr_4,
                        hmr_5 = excluded.hmr_5";

                var parameters = new List<(string, object)>
                {
                    ("sessionId", sessionId),
                    ("ugNumber", ugNumber),
                    ("gen_kwh", data.ContainsKey("gen_kwh") ? (data["gen_kwh"] ?? DBNull.Value) : DBNull.Value),
                    ("gen_kvarh", data.ContainsKey("gen_kvarh") ? (data["gen_kvarh"] ?? DBNull.Value) : DBNull.Value),
                    ("consumo_s01", data.ContainsKey("consumo_s01") ? (data["consumo_s01"] ?? DBNull.Value) : DBNull.Value),
                    ("numero_partidas", data.ContainsKey("numero_partidas") ? (data["numero_partidas"] ?? DBNull.Value) : DBNull.Value),
                    ("fluxometro", data.ContainsKey("fluxometro_kg") ? (data["fluxometro_kg"] ?? DBNull.Value) : DBNull.Value),
                    ("nivel_carter", data.ContainsKey("nivel_carter_cm") ? (data["nivel_carter_cm"] ?? DBNull.Value) : DBNull.Value),
                    ("lavagem", data.ContainsKey("lavagem_turbina") ? (data["lavagem_turbina"] ?? DBNull.Value) : DBNull.Value),
                    ("status", data.ContainsKey("status") ? (data["status"] ?? DBNull.Value) : DBNull.Value),
                    ("descricao", data.ContainsKey("descricao") ? (data["descricao"] ?? DBNull.Value) : DBNull.Value),
                    ("previsao", data.ContainsKey("previsao") ? (data["previsao"] ?? DBNull.Value) : DBNull.Value),
                    ("abastecimento", data.ContainsKey("abastecimento_lub") ? (data["abastecimento_lub"] ?? DBNull.Value) : DBNull.Value),
                    ("hmr_1", data.ContainsKey("hmr_1") ? (data["hmr_1"] ?? DBNull.Value) : DBNull.Value),
                    ("hmr_2", data.ContainsKey("hmr_2") ? (data["hmr_2"] ?? DBNull.Value) : DBNull.Value),
                    ("hmr_3", data.ContainsKey("hmr_3") ? (data["hmr_3"] ?? DBNull.Value) : DBNull.Value),
                    ("hmr_4", data.ContainsKey("hmr_4") ? (data["hmr_4"] ?? DBNull.Value) : DBNull.Value),
                    ("hmr_5", data.ContainsKey("hmr_5") ? (data["hmr_5"] ?? DBNull.Value) : DBNull.Value),
                    ("created_at", DateTime.Now)
                };

                await _dbManager.ExecuteQueryAsync(insertQuery, parameters.ToArray());
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Erro ao inserir UG{ugNumber:D2}: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Garante que existe uma sessão MidnightReadingSessions para a data operacional
        /// Retorna o session_id
        /// </summary>
        private int EnsureSessionForDate(DateTime operationalDate)
        {
            try
            {
                // Verificar se existe sessão
                string checkQuery = "SELECT id FROM MidnightReadingSessions WHERE DATE(reading_date) = DATE(?)";
                var result = _dbManager.ExecuteQuery(checkQuery,
                    ("date", operationalDate.ToString("yyyy-MM-dd")));

                if (result?.Rows.Count > 0 && result.Rows[0][0] is not DBNull)
                {
                    return Convert.ToInt32(result.Rows[0][0]);
                }

                // Criar nova sessão se não existir
                string insertQuery = @"
                    INSERT INTO MidnightReadingSessions (reading_date, usuario_id, is_completed, supervisor, operador)
                    VALUES (?, 1, 1, 'CONSOLIDATION', 'AUTO')";

                _dbManager.ExecuteCommand(insertQuery,
                    ("date", operationalDate.ToString("yyyy-MM-dd")));

                // Recuperar ID criado
                var newResult = _dbManager.ExecuteQuery("SELECT last_insert_rowid()");
                return Convert.ToInt32(newResult.Rows[0][0]);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Erro ao criar sessão: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Limpa todos os caches antes de carregar nova data
        /// Garante que dados antigos não "vazem" para nova data
        /// </summary>
        private async Task<bool> ClearAllCachesAsync()
        {
            try
            {
                // Limpar GeneratorReadings (cache principal)
                string clearGeneratorReadings = "DELETE FROM GeneratorReadings";
                await _dbManager.ExecuteQueryAsync(clearGeneratorReadings);

                System.Diagnostics.Debug.WriteLine("[RdoDataGateway] Cache limpo com sucesso");
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Erro ao limpar cache: {ex.Message}");
                throw;
            }
        }
    }
}
