using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Globalization;
using System.Threading.Tasks;
using SIGO.Core.Interfaces;
using SIGO.Core.Models;

namespace SIGO.Core.Services
{
    /// <summary>
    /// Enums para tipos de históricos
    /// </summary>
    public enum TipoHistoricoEnum
    {
        KWH,
        HORIMETRO,
        COMBUSTIVEL,
        HEAT_RATE,
        MIDNIGHT_UG,
        MIDNIGHT_TAGS,
        RDO_METRICAS,
        REPOSICAO_LO_DIA,
        DIESEL_CALDEIRA,
        DIESEL_BLACK_START,
        DIESEL_INCENDIO,
        DIESEL_LIMPEZA,
        RESIDUO_BORRA,
        RESIDUO_OLEO_USADO,
        LOGBOOK,
        TANQUE,
        BAA,
        BAO,
        AEB,
        SEPARADORA,
        FLUXOMETRO
    }

    public enum SubtipoHistoricoEnum
    {
        DIESEL,
        HFO,
        OL, // Óleo Lubrificante
        AGUA,
        OCB1,
        OLEO,
        GASOLINA,
        NENHUM
    }

    /// <summary>
    /// Interface para serviço unificado de históricos
    /// Centraliza acesso aos dados históricos de todas as fontes
    /// </summary>
    public interface IHistoricoUnificadoService
    {
        // Recuperação básica
        Task<List<HistoricoUnificado>> GetByUGAndPeriodAsync(int ugNumero, 
            TipoHistoricoEnum tipo, DateTime dataInicio, DateTime dataFim);

        Task<List<HistoricoUnificado>> GetByPeriodAsync(TipoHistoricoEnum tipo, 
            DateTime dataInicio, DateTime dataFim);

        Task<List<HistoricoUnificado>> GetMultipleUGsAsync(int[] ugNumeros, 
            TipoHistoricoEnum tipo, DateTime dataInicio, DateTime dataFim);

        Task<List<HistoricoUnificado>> GetByEquipamentoAsync(string equipamentoId, 
            DateTime dataInicio, DateTime dataFim);

        Task<List<HistoricoUnificado>> GetByTanqueAsync(string tanqueId, 
            DateTime dataInicio, DateTime dataFim);

        Task<List<HistoricoUnificado>> SearchByItemAsync(string itemBusca,
            DateTime dataInicio, DateTime dataFim, int[]? ugNumeros = null);

        // Análise e estatísticas
        Task<HistoricoEstatisticasDTO> GetEstatisticasAsync(int ugNumero, 
            TipoHistoricoEnum tipo, DateTime dataInicio, DateTime dataFim);

        Task<List<TendenciaDataDTO>> GetTendenciaAsync(int ugNumero, 
            TipoHistoricoEnum tipo, DateTime dataInicio, DateTime dataFim);

        // Comparação lado a lado
        Task<List<ComparacaoHistoricoDTO>> CompararUGsAsync(int[] ugNumeros, 
            TipoHistoricoEnum tipo, DateTime dataInicio, DateTime dataFim);

        // Alertas e anomalias
        Task<List<AlertaHistoricoDTO>> GetAlertasAsync(int ugNumero, 
            DateTime dataInicio, DateTime dataFim);

        // Salvar e atualizar
        Task<bool> SaveAsync(HistoricoUnificado historico);
        Task<bool> UpdateAsync(HistoricoUnificado historico);
    }

    /// <summary>
    /// DTO para alertas históricos
    /// </summary>
    public class AlertaHistoricoDTO
    {
        public DateTime Data { get; set; }
        public string Tipo { get; set; } = string.Empty;
        public string Mensagem { get; set; } = string.Empty;
        public string Severidade { get; set; } = "Info"; // Info, Warning, Error
        public int? UgNumero { get; set; }
        public decimal? Valor { get; set; }
    }

    /// <summary>
    /// Implementação do serviço unificado de históricos
    /// </summary>
    public class HistoricoUnificadoService : IHistoricoUnificadoService
    {
        private readonly IDatabaseManager _dbManager;
        private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

        public HistoricoUnificadoService(IDatabaseManager dbManager)
        {
            _dbManager = dbManager ?? throw new ArgumentNullException(nameof(dbManager));
        }

        /// <summary>
        /// Obtém históricos de uma UG em um período para um tipo específico
        /// </summary>
        public async Task<List<HistoricoUnificado>> GetByUGAndPeriodAsync(int ugNumero, 
            TipoHistoricoEnum tipo, DateTime dataInicio, DateTime dataFim)
        {
            return await Task.Run(() =>
            {
                try
                {
                    if (TryQuerySpecialHistory(tipo, dataInicio, dataFim, new[] { ugNumero }, out var specialRows))
                    {
                        return specialRows;
                    }

                    if (tipo == TipoHistoricoEnum.HEAT_RATE)
                    {
                        return QueryHeatRateByUg(ugNumero, dataInicio, dataFim);
                    }

                    if (ShouldUseMetricFacts(tipo) && HasMetricFactsTable())
                    {
                        return QueryMetricFactsByUg(ugNumero, tipo, dataInicio, dataFim);
                    }

                    if (!HasHistoricosUnificadosTable())
                    {
                        return new List<HistoricoUnificado>();
                    }

                    string tipoStr = tipo.ToString();
                    string sql = @"
                        SELECT * FROM historicos_unificados 
                        WHERE ug_numero = @ugNumero 
                          AND tipo_historico = @tipoHistorico
                          AND DATE(data_operacional) >= DATE(@dataInicio)
                          AND DATE(data_operacional) <= DATE(@dataFim)
                        ORDER BY data_operacional DESC";

                    var dt = _dbManager.ExecuteQuery(sql,
                        ("@ugNumero", ugNumero),
                        ("@tipoHistorico", tipoStr),
                        ("@dataInicio", dataInicio),
                        ("@dataFim", dataFim));

                    return ConvertDataTableToList(dt);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Erro em GetByUGAndPeriodAsync: {ex.Message}");
                    return new List<HistoricoUnificado>();
                }
            });
        }

        /// <summary>
        /// Obtém todos os históricos de um tipo em um período (todas as UGs)
        /// </summary>
        public async Task<List<HistoricoUnificado>> GetByPeriodAsync(TipoHistoricoEnum tipo, 
            DateTime dataInicio, DateTime dataFim)
        {
            return await Task.Run(() =>
            {
                try
                {
                    if (TryQuerySpecialHistory(tipo, dataInicio, dataFim, null, out var specialRows))
                    {
                        return specialRows;
                    }

                    if (tipo == TipoHistoricoEnum.HEAT_RATE)
                    {
                        return QueryHeatRateByPeriod(dataInicio, dataFim);
                    }

                    if (ShouldUseMetricFacts(tipo) && HasMetricFactsTable())
                    {
                        return QueryMetricFactsByPeriod(tipo, dataInicio, dataFim);
                    }

                    if (!HasHistoricosUnificadosTable())
                    {
                        return new List<HistoricoUnificado>();
                    }

                    string tipoStr = tipo.ToString();
                    string sql = @"
                        SELECT * FROM historicos_unificados 
                        WHERE tipo_historico = @tipoHistorico
                          AND DATE(data_operacional) >= DATE(@dataInicio)
                          AND DATE(data_operacional) <= DATE(@dataFim)
                        ORDER BY data_operacional DESC, ug_numero";

                    var dt = _dbManager.ExecuteQuery(sql,
                        ("@tipoHistorico", tipoStr),
                        ("@dataInicio", dataInicio),
                        ("@dataFim", dataFim));

                    return ConvertDataTableToList(dt);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Erro em GetByPeriodAsync: {ex.Message}");
                    return new List<HistoricoUnificado>();
                }
            });
        }

        /// <summary>
        /// Comparação de múltiplas UGs lado a lado
        /// </summary>
        public async Task<List<HistoricoUnificado>> GetMultipleUGsAsync(int[] ugNumeros, 
            TipoHistoricoEnum tipo, DateTime dataInicio, DateTime dataFim)
        {
            return await Task.Run(() =>
            {
                try
                {
                    if (ugNumeros == null || ugNumeros.Length == 0)
                        return new List<HistoricoUnificado>();

                    if (TryQuerySpecialHistory(tipo, dataInicio, dataFim, ugNumeros, out var specialRows))
                    {
                        return specialRows;
                    }

                    if (tipo == TipoHistoricoEnum.HEAT_RATE)
                    {
                        return QueryHeatRateForMultipleUgs(ugNumeros, dataInicio, dataFim);
                    }

                    if (ShouldUseMetricFacts(tipo) && HasMetricFactsTable())
                    {
                        return QueryMetricFactsForMultipleUgs(ugNumeros, tipo, dataInicio, dataFim);
                    }

                    if (!HasHistoricosUnificadosTable())
                    {
                        return new List<HistoricoUnificado>();
                    }

                    string tipoStr = tipo.ToString();
                    string placeholders = string.Join(",", Enumerable.Range(0, ugNumeros.Length).Select(i => $"@ug{i}"));

                    string sql = @$"
                        SELECT * FROM historicos_unificados 
                        WHERE ug_numero IN ({placeholders})
                          AND tipo_historico = @tipoHistorico
                          AND DATE(data_operacional) >= DATE(@dataInicio)
                          AND DATE(data_operacional) <= DATE(@dataFim)
                        ORDER BY data_operacional DESC, ug_numero";

                    var parameters = new List<(string, object)>
                    {
                        ("@tipoHistorico", tipoStr),
                        ("@dataInicio", dataInicio),
                        ("@dataFim", dataFim)
                    };

                    for (int i = 0; i < ugNumeros.Length; i++)
                    {
                        parameters.Add(($"@ug{i}", ugNumeros[i]));
                    }

                    var dt = _dbManager.ExecuteQuery(sql, parameters.ToArray());
                    return ConvertDataTableToList(dt);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Erro em GetMultipleUGsAsync: {ex.Message}");
                    return new List<HistoricoUnificado>();
                }
            });
        }

        /// <summary>
        /// Obtém históricos de um equipamento específico (BAA, AEB, Separadora)
        /// </summary>
        public async Task<List<HistoricoUnificado>> GetByEquipamentoAsync(string equipamentoId, 
            DateTime dataInicio, DateTime dataFim)
        {
            return await Task.Run(() =>
            {
                try
                {
                    if (!HasHistoricosUnificadosTable())
                    {
                        return new List<HistoricoUnificado>();
                    }

                    string sql = @"
                        SELECT * FROM historicos_unificados 
                        WHERE equipamento_id = @equipamentoId
                          AND DATE(data_operacional) >= DATE(@dataInicio)
                          AND DATE(data_operacional) <= DATE(@dataFim)
                        ORDER BY data_operacional DESC";

                    var dt = _dbManager.ExecuteQuery(sql,
                        ("@equipamentoId", equipamentoId),
                        ("@dataInicio", dataInicio),
                        ("@dataFim", dataFim));

                    return ConvertDataTableToList(dt);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Erro em GetByEquipamentoAsync: {ex.Message}");
                    return new List<HistoricoUnificado>();
                }
            });
        }

        /// <summary>
        /// Obtém históricos de um tanque específico
        /// </summary>
        public async Task<List<HistoricoUnificado>> GetByTanqueAsync(string tanqueId, 
            DateTime dataInicio, DateTime dataFim)
        {
            return await Task.Run(() =>
            {
                try
                {
                    if (!HasHistoricosUnificadosTable())
                    {
                        return new List<HistoricoUnificado>();
                    }

                    string sql = @"
                        SELECT * FROM historicos_unificados 
                        WHERE tanque_id = @tanqueId
                          AND DATE(data_operacional) >= DATE(@dataInicio)
                          AND DATE(data_operacional) <= DATE(@dataFim)
                        ORDER BY data_operacional DESC";

                    var dt = _dbManager.ExecuteQuery(sql,
                        ("@tanqueId", tanqueId),
                        ("@dataInicio", dataInicio),
                        ("@dataFim", dataFim));

                    return ConvertDataTableToList(dt);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Erro em GetByTanqueAsync: {ex.Message}");
                    return new List<HistoricoUnificado>();
                }
            });
        }

        /// <summary>
        /// Calcula estatísticas de históricos em um período
        /// </summary>
        public async Task<HistoricoEstatisticasDTO> GetEstatisticasAsync(int ugNumero, 
            TipoHistoricoEnum tipo, DateTime dataInicio, DateTime dataFim)
        {
            return await Task.Run(() =>
            {
                try
                {
                    var historicos = GetByUGAndPeriodAsync(ugNumero, tipo, dataInicio, dataFim).Result;

                    if (historicos.Count == 0)
                        return new HistoricoEstatisticasDTO { TotalRegistros = 0 };

                    var valores = historicos
                        .Where(h => h.Consumo.HasValue || h.Volume.HasValue || h.LeituraFinal.HasValue)
                        .Select(h => h.Consumo ?? h.Volume ?? h.LeituraFinal ?? 0)
                        .ToList();

                    if (valores.Count == 0)
                        return new HistoricoEstatisticasDTO { TotalRegistros = historicos.Count };

                    var media = valores.Average();
                    var minimo = valores.Min();
                    var maximo = valores.Max();
                    var total = valores.Sum();
                    var desvio = CalcularDesvio(valores, media);

                    // Determinar tendência
                    var primeiraMetade = valores.Take(valores.Count / 2).Average();
                    var segundaMetade = valores.Skip(valores.Count / 2).Average();
                    var tendencia = segundaMetade > primeiraMetade ? "Aumentando" :
                                    segundaMetade < primeiraMetade ? "Diminuindo" : "Estável";

                    return new HistoricoEstatisticasDTO
                    {
                        Minimo = (decimal)minimo,
                        Maximo = (decimal)maximo,
                        Media = (decimal)media,
                        Total = (decimal)total,
                        Desvio = (decimal)desvio,
                        Tendencia = tendencia,
                        TotalRegistros = historicos.Count
                    };
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Erro em GetEstatisticasAsync: {ex.Message}");
                    return new HistoricoEstatisticasDTO { TotalRegistros = 0 };
                }
            });
        }

        /// <summary>
        /// Obtém dados de tendência para gráficos
        /// </summary>
        public async Task<List<TendenciaDataDTO>> GetTendenciaAsync(int ugNumero, 
            TipoHistoricoEnum tipo, DateTime dataInicio, DateTime dataFim)
        {
            return await Task.Run(() =>
            {
                try
                {
                    var historicos = GetByUGAndPeriodAsync(ugNumero, tipo, dataInicio, dataFim).Result;

                    return historicos
                        .OrderBy(h => h.DataOperacional)
                        .Select(h => new TendenciaDataDTO
                        {
                            Data = h.DataOperacional,
                            Valor = h.Consumo ?? h.Volume ?? h.LeituraFinal ?? 0,
                            UgNumero = ugNumero,
                            Categoria = h.SubtipoHistorico
                        })
                        .ToList();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Erro em GetTendenciaAsync: {ex.Message}");
                    return new List<TendenciaDataDTO>();
                }
            });
        }

        /// <summary>
        /// Comparação entre múltiplas UGs
        /// </summary>
        public async Task<List<ComparacaoHistoricoDTO>> CompararUGsAsync(int[] ugNumeros, 
            TipoHistoricoEnum tipo, DateTime dataInicio, DateTime dataFim)
        {
            return await Task.Run(async () =>
            {
                try
                {
                    var comparacoes = new List<ComparacaoHistoricoDTO>();

                    foreach (var ugNum in ugNumeros)
                    {
                        var historicos = await GetByUGAndPeriodAsync(ugNum, tipo, dataInicio, dataFim);
                        var stats = await GetEstatisticasAsync(ugNum, tipo, dataInicio, dataFim);

                        comparacoes.Add(new ComparacaoHistoricoDTO
                        {
                            UgNumero = ugNum,
                            NomeUG = $"UG-{ugNum}",
                            Historicos = historicos,
                            Estatisticas = stats
                        });
                    }

                    return comparacoes;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Erro em CompararUGsAsync: {ex.Message}");
                    return new List<ComparacaoHistoricoDTO>();
                }
            });
        }

        /// <summary>
        /// Gera alertas baseado em anomalias nos históricos
        /// </summary>
        public async Task<List<AlertaHistoricoDTO>> GetAlertasAsync(int ugNumero, 
            DateTime dataInicio, DateTime dataFim)
        {
            return await Task.Run(() =>
            {
                var alertas = new List<AlertaHistoricoDTO>();

                try
                {
                    // Verificar se consumo está acima da média
                    var historicos = GetByPeriodAsync(TipoHistoricoEnum.COMBUSTIVEL, dataInicio, dataFim).Result
                        .Where(h => h.UgNumero == ugNumero).ToList();

                    if (historicos.Count > 0)
                    {
                        var media = historicos.Where(h => h.Consumo.HasValue)
                            .Average(h => h.Consumo ?? 0);
                        var desvio = CalcularDesvio(
                            historicos.Where(h => h.Consumo.HasValue).Select(h => h.Consumo ?? 0).ToList(),
                            media);

                        foreach (var h in historicos)
                        {
                            if (h.Consumo.HasValue && h.Consumo > media + 2 * desvio)
                            {
                                alertas.Add(new AlertaHistoricoDTO
                                {
                                    Data = h.DataOperacional,
                                    Tipo = "ConsumoBaixo",
                                    Mensagem = $"Consumo {h.SubtipoHistorico} acima do esperado: {h.Consumo} L",
                                    Severidade = "Warning",
                                    UgNumero = ugNumero,
                                    Valor = h.Consumo
                                });
                            }
                        }
                    }

                    // Verificar tanques em nível crítico
                    var tanques = GetByPeriodAsync(TipoHistoricoEnum.TANQUE, dataInicio, dataFim).Result
                        .Where(h => h.UgNumero == ugNumero && h.NivelPercentual.HasValue).ToList();

                    foreach (var t in tanques)
                    {
                        if (t.NivelPercentual < 20)
                        {
                            alertas.Add(new AlertaHistoricoDTO
                            {
                                Data = t.DataOperacional,
                                Tipo = "TanqueCritico",
                                Mensagem = $"Tanque {t.TanqueId} com nível crítico: {t.NivelPercentual}%",
                                Severidade = "Error",
                                UgNumero = ugNumero,
                                Valor = t.NivelPercentual
                            });
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Erro em GetAlertasAsync: {ex.Message}");
                }

                return alertas;
            });
        }

        /// <summary>
        /// Salva um novo histórico
        /// </summary>
        public async Task<bool> SaveAsync(HistoricoUnificado historico)
        {
            return await Task.Run(() =>
            {
                try
                {
                    string sql = @"
                        INSERT INTO historicos_unificados 
                        (data_operacional, ug_numero, tipo_historico, subtipo_historico, 
                         equipamento_id, tanque_id, leitura_inicial, leitura_final, 
                         consumo, volume, pressao, temperatura, eficiencia, nivel_percentual,
                         unidade, status, observacoes, timestamp_sistema, usuario_id)
                        VALUES 
                        (@dataOperacional, @ugNumero, @tipoHistorico, @subtipoHistorico,
                         @equipamentoId, @tanqueId, @leituraInicial, @leituraFinal,
                         @consumo, @volume, @pressao, @temperatura, @eficiencia, @nivelPercentual,
                         @unidade, @status, @observacoes, @timestampSistema, @usuarioId)";

                    _dbManager.ExecuteCommand(sql,
                        ("@dataOperacional", historico.DataOperacional),
                        ("@ugNumero", historico.UgNumero ?? (object)DBNull.Value),
                        ("@tipoHistorico", historico.TipoHistorico),
                        ("@subtipoHistorico", historico.SubtipoHistorico),
                        ("@equipamentoId", historico.EquipamentoId ?? (object)DBNull.Value),
                        ("@tanqueId", historico.TanqueId ?? (object)DBNull.Value),
                        ("@leituraInicial", historico.LeituraInicial ?? (object)DBNull.Value),
                        ("@leituraFinal", historico.LeituraFinal ?? (object)DBNull.Value),
                        ("@consumo", historico.Consumo ?? (object)DBNull.Value),
                        ("@volume", historico.Volume ?? (object)DBNull.Value),
                        ("@pressao", historico.Pressao ?? (object)DBNull.Value),
                        ("@temperatura", historico.Temperatura ?? (object)DBNull.Value),
                        ("@eficiencia", historico.Eficiencia ?? (object)DBNull.Value),
                        ("@nivelPercentual", historico.NivelPercentual ?? (object)DBNull.Value),
                        ("@unidade", historico.Unidade),
                        ("@status", historico.Status),
                        ("@observacoes", historico.Observacoes),
                        ("@timestampSistema", DateTime.Now),
                        ("@usuarioId", historico.UsuarioId ?? (object)DBNull.Value));

                    return true;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Erro em SaveAsync: {ex.Message}");
                    return false;
                }
            });
        }

        /// <summary>
        /// Atualiza um histórico existente
        /// </summary>
        public async Task<bool> UpdateAsync(HistoricoUnificado historico)
        {
            return await Task.Run(() =>
            {
                try
                {
                    string sql = @"
                        UPDATE historicos_unificados 
                        SET leitura_inicial = @leituraInicial,
                            leitura_final = @leituraFinal,
                            consumo = @consumo,
                            volume = @volume,
                            pressao = @pressao,
                            temperatura = @temperatura,
                            eficiencia = @eficiencia,
                            nivel_percentual = @nivelPercentual,
                            status = @status,
                            observacoes = @observacoes
                        WHERE id = @id";

                    _dbManager.ExecuteCommand(sql,
                        ("@leituraInicial", historico.LeituraInicial ?? (object)DBNull.Value),
                        ("@leituraFinal", historico.LeituraFinal ?? (object)DBNull.Value),
                        ("@consumo", historico.Consumo ?? (object)DBNull.Value),
                        ("@volume", historico.Volume ?? (object)DBNull.Value),
                        ("@pressao", historico.Pressao ?? (object)DBNull.Value),
                        ("@temperatura", historico.Temperatura ?? (object)DBNull.Value),
                        ("@eficiencia", historico.Eficiencia ?? (object)DBNull.Value),
                        ("@nivelPercentual", historico.NivelPercentual ?? (object)DBNull.Value),
                        ("@status", historico.Status),
                        ("@observacoes", historico.Observacoes),
                        ("@id", historico.Id));

                    return true;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Erro em UpdateAsync: {ex.Message}");
                    return false;
                }
            });
        }

        public async Task<List<HistoricoUnificado>> SearchByItemAsync(string itemBusca, DateTime dataInicio, DateTime dataFim, int[]? ugNumeros = null)
        {
            return await Task.Run(() =>
            {
                try
                {
                    var termo = (itemBusca ?? string.Empty).Trim();
                    if (string.IsNullOrWhiteSpace(termo))
                    {
                        return new List<HistoricoUnificado>();
                    }

                    var all = new List<HistoricoUnificado>();

                    all.AddRange(QueryMidnightTagHistory(dataInicio, dataFim));
                    all.AddRange(QueryRdoMetricasHistory(dataInicio, dataFim, ugNumeros));
                    all.AddRange(QueryReposicaoLoDiaHistory(dataInicio, dataFim, ugNumeros));
                    all.AddRange(QueryHeatRateForMultipleUgs(ugNumeros == null || ugNumeros.Length == 0 ? Enumerable.Range(1, 20).ToArray() : ugNumeros, dataInicio, dataFim));
                    all.AddRange(QueryTanquesHistory(dataInicio, dataFim));
                    all.AddRange(QueryBaaBaoHistory("historico_baa", TipoHistoricoEnum.BAA, dataInicio, dataFim));
                    all.AddRange(QueryBaaBaoHistory("historico_bao", TipoHistoricoEnum.BAO, dataInicio, dataFim));
                    all.AddRange(QueryAebHistory(dataInicio, dataFim));
                    all.AddRange(QuerySeparadorasHistory(dataInicio, dataFim));
                    all.AddRange(QueryFluxometroHistory(dataInicio, dataFim, ugNumeros));
                    all.AddRange(QueryDieselHistory("diesel_caldeira", "DIESEL_CALDEIRA", dataInicio, dataFim));
                    all.AddRange(QueryDieselHistory("diesel_black_start", "DIESEL_BLACK_START", dataInicio, dataFim));
                    all.AddRange(QueryDieselHistory("diesel_incendio", "DIESEL_INCENDIO", dataInicio, dataFim));
                    all.AddRange(QueryDieselHistory("diesel_limpeza", "DIESEL_LIMPEZA", dataInicio, dataFim));
                    all.AddRange(QueryResiduosHistory("controle_residuo_borra", "RESIDUO_BORRA", dataInicio, dataFim));
                    all.AddRange(QueryResiduosHistory("controle_residuo_oleo_usado", "RESIDUO_OLEO_USADO", dataInicio, dataFim));
                    all.AddRange(QueryLogbookHistory(dataInicio, dataFim));
                    all.AddRange(QueryDynamicItemHistory(termo, dataInicio, dataFim));

                    return all
                        .Where(h => MatchItemSearch(h, termo))
                        .OrderByDescending(h => h.DataOperacional)
                        .ThenBy(h => h.UgNumero)
                        .ThenBy(h => h.EquipamentoId)
                        .ToList();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Erro em SearchByItemAsync: {ex.Message}");
                    return new List<HistoricoUnificado>();
                }
            });
        }

        // ===== MÉTODOS PRIVADOS =====

        private List<HistoricoUnificado> ConvertDataTableToList(DataTable dt)
        {
            var historicos = new List<HistoricoUnificado>();

            foreach (DataRow row in dt.Rows)
            {
                historicos.Add(new HistoricoUnificado
                {
                    Id = GetInt(row, "id"),
                    DataOperacional = GetDateTime(row, "data_operacional"),
                    UgNumero = GetNullableInt(row, "ug_numero"),
                    TipoHistorico = GetString(row, "tipo_historico"),
                    SubtipoHistorico = GetString(row, "subtipo_historico"),
                    EquipamentoId = GetNullableString(row, "equipamento_id"),
                    TanqueId = GetNullableString(row, "tanque_id"),
                    LeituraInicial = GetNullableDecimal(row, "leitura_inicial"),
                    LeituraFinal = GetNullableDecimal(row, "leitura_final"),
                    Consumo = GetNullableDecimal(row, "consumo"),
                    Volume = GetNullableDecimal(row, "volume"),
                    Pressao = GetNullableDecimal(row, "pressao"),
                    Temperatura = GetNullableDecimal(row, "temperatura"),
                    Eficiencia = GetNullableDecimal(row, "eficiencia"),
                    NivelPercentual = GetNullableDecimal(row, "nivel_percentual"),
                    Unidade = GetString(row, "unidade"),
                    Status = GetString(row, "status"),
                    Observacoes = GetString(row, "observacoes"),
                    TimestampSistema = GetDateTime(row, "timestamp_sistema"),
                    UsuarioId = GetNullableInt(row, "usuario_id")
                });
            }

            return historicos;
        }

        private bool TryQuerySpecialHistory(TipoHistoricoEnum tipo, DateTime dataInicio, DateTime dataFim, int[]? ugNumeros, out List<HistoricoUnificado> historicos)
        {
            historicos = tipo switch
            {
                TipoHistoricoEnum.MIDNIGHT_UG => QueryMidnightUgHistory(dataInicio, dataFim, ugNumeros),
                TipoHistoricoEnum.MIDNIGHT_TAGS => QueryMidnightTagHistory(dataInicio, dataFim),
                TipoHistoricoEnum.RDO_METRICAS => QueryRdoMetricasHistory(dataInicio, dataFim, ugNumeros),
                TipoHistoricoEnum.REPOSICAO_LO_DIA => QueryReposicaoLoDiaHistory(dataInicio, dataFim, ugNumeros),
                TipoHistoricoEnum.DIESEL_CALDEIRA => QueryDieselHistory("diesel_caldeira", "DIESEL_CALDEIRA", dataInicio, dataFim),
                TipoHistoricoEnum.DIESEL_BLACK_START => QueryDieselHistory("diesel_black_start", "DIESEL_BLACK_START", dataInicio, dataFim),
                TipoHistoricoEnum.DIESEL_INCENDIO => QueryDieselHistory("diesel_incendio", "DIESEL_INCENDIO", dataInicio, dataFim),
                TipoHistoricoEnum.DIESEL_LIMPEZA => QueryDieselHistory("diesel_limpeza", "DIESEL_LIMPEZA", dataInicio, dataFim),
                TipoHistoricoEnum.RESIDUO_BORRA => QueryResiduosHistory("controle_residuo_borra", "RESIDUO_BORRA", dataInicio, dataFim),
                TipoHistoricoEnum.RESIDUO_OLEO_USADO => QueryResiduosHistory("controle_residuo_oleo_usado", "RESIDUO_OLEO_USADO", dataInicio, dataFim),
                TipoHistoricoEnum.LOGBOOK => QueryLogbookHistory(dataInicio, dataFim),
                TipoHistoricoEnum.TANQUE => QueryTanquesHistory(dataInicio, dataFim),
                TipoHistoricoEnum.BAA => QueryBaaBaoHistory("historico_baa", TipoHistoricoEnum.BAA, dataInicio, dataFim),
                TipoHistoricoEnum.BAO => QueryBaaBaoHistory("historico_bao", TipoHistoricoEnum.BAO, dataInicio, dataFim),
                TipoHistoricoEnum.AEB => QueryAebHistory(dataInicio, dataFim),
                TipoHistoricoEnum.SEPARADORA => QuerySeparadorasHistory(dataInicio, dataFim),
                TipoHistoricoEnum.FLUXOMETRO => QueryFluxometroHistory(dataInicio, dataFim, ugNumeros),
                _ => new List<HistoricoUnificado>()
            };

            return tipo == TipoHistoricoEnum.MIDNIGHT_UG ||
                   tipo == TipoHistoricoEnum.MIDNIGHT_TAGS ||
                   tipo == TipoHistoricoEnum.RDO_METRICAS ||
                   tipo == TipoHistoricoEnum.REPOSICAO_LO_DIA ||
                   tipo == TipoHistoricoEnum.DIESEL_CALDEIRA ||
                   tipo == TipoHistoricoEnum.DIESEL_BLACK_START ||
                   tipo == TipoHistoricoEnum.DIESEL_INCENDIO ||
                   tipo == TipoHistoricoEnum.DIESEL_LIMPEZA ||
                   tipo == TipoHistoricoEnum.RESIDUO_BORRA ||
                   tipo == TipoHistoricoEnum.RESIDUO_OLEO_USADO ||
                   tipo == TipoHistoricoEnum.LOGBOOK ||
                   tipo == TipoHistoricoEnum.TANQUE ||
                   tipo == TipoHistoricoEnum.BAA ||
                   tipo == TipoHistoricoEnum.BAO ||
                   tipo == TipoHistoricoEnum.AEB ||
                   tipo == TipoHistoricoEnum.SEPARADORA ||
                   tipo == TipoHistoricoEnum.FLUXOMETRO;
        }

        private List<HistoricoUnificado> QueryMidnightUgHistory(DateTime dataInicio, DateTime dataFim, int[]? ugNumeros)
        {
            var sql = @"
              SELECT data_operacional, ug_numero, kwh_leitura, kwh_anterior, kwh_delta_dia,
                  hmr_leitura, hmr_delta_dia, combustivel_delta_dia,
                      fluxometro_leitura, engine_starts_leitura, lavagem_turbina
                FROM rdo_pre_calculated_daily
                  WHERE COALESCE(is_preview, 0) = 0
                    AND DATE(data_operacional) >= DATE(@ini)
                  AND DATE(data_operacional) <= DATE(@fim)";

            var parameters = new List<(string, object)>
            {
                ("@ini", dataInicio.Date),
                ("@fim", dataFim.Date)
            };

            if (ugNumeros != null && ugNumeros.Length > 0)
            {
                string placeholders = string.Join(",", ugNumeros.Distinct().Select((_, i) => $"@ug{i}"));
                sql += $" AND ug_numero IN ({placeholders})";
                foreach (var (ug, idx) in ugNumeros.Distinct().Select((u, i) => (u, i)))
                {
                    parameters.Add(($"@ug{idx}", ug));
                }
            }

            sql += " ORDER BY DATE(data_operacional) DESC, ug_numero";

            var dt = _dbManager.ExecuteQuery(sql, parameters.ToArray());

            var result = new List<HistoricoUnificado>();

            foreach (var r in dt.Rows.Cast<DataRow>())
            {
                var data = Convert.ToDateTime(r["data_operacional"]);
                var ugNumero = r["ug_numero"] == DBNull.Value ? (int?)null : Convert.ToInt32(r["ug_numero"]);
                if (!ugNumero.HasValue)
                {
                    continue;
                }

                var ugPrefix = $"ug{ugNumero.Value:D2}";

                void AddMetric(string elementId, string sourceColumn, string unidade)
                {
                    if (!r.Table.Columns.Contains(sourceColumn) || r[sourceColumn] == DBNull.Value)
                    {
                        return;
                    }

                    result.Add(new HistoricoUnificado
                    {
                        DataOperacional = data,
                        UgNumero = ugNumero,
                        TipoHistorico = TipoHistoricoEnum.MIDNIGHT_UG.ToString(),
                        SubtipoHistorico = "LEITURAS_UG",
                        EquipamentoId = elementId,
                        LeituraFinal = Convert.ToDecimal(r[sourceColumn], CultureInfo.InvariantCulture),
                        Unidade = unidade,
                        Status = "Consolidado",
                        Observacoes = "Leituras brutas de meia-noite por UG"
                    });
                }

                AddMetric($"{ugPrefix}_kwh_leitura", "kwh_leitura", "kWh");
                AddMetric($"{ugPrefix}_hmr_leitura", "hmr_leitura", "h");
                AddMetric($"{ugPrefix}_fluxometro_leitura", "fluxometro_leitura", "kg");
                AddMetric($"{ugPrefix}_engine_starts_leitura", "engine_starts_leitura", "");
                AddMetric($"{ugPrefix}_lavagem_turbina", "lavagem_turbina", "h");
            }

            return result;
        }

        private List<HistoricoUnificado> QueryMidnightTagHistory(DateTime dataInicio, DateTime dataFim)
        {
            var dt = _dbManager.ExecuteQuery(@"
                SELECT s.reading_date, v.category, v.tag_name, v.previous_reading_value,
                       v.reading_value, v.difference_value, v.text_value, v.reading_unit,
                       s.is_completed
                FROM MidnightReadingValues v
                JOIN MidnightReadingSessions s ON s.id = v.session_id
                WHERE DATE(s.reading_date) >= DATE(@ini)
                  AND DATE(s.reading_date) <= DATE(@fim)
                ORDER BY DATE(s.reading_date) DESC, v.category, v.tag_name",
                ("@ini", dataInicio.Date),
                ("@fim", dataFim.Date));

            return dt.Rows.Cast<DataRow>().Select(r => new HistoricoUnificado
            {
                DataOperacional = Convert.ToDateTime(r["reading_date"]),
                TipoHistorico = TipoHistoricoEnum.MIDNIGHT_TAGS.ToString(),
                SubtipoHistorico = r["category"]?.ToString() ?? string.Empty,
                EquipamentoId = r["tag_name"]?.ToString() ?? string.Empty,
                LeituraInicial = r["previous_reading_value"] == DBNull.Value ? null : Convert.ToDecimal(r["previous_reading_value"], CultureInfo.InvariantCulture),
                LeituraFinal = r["reading_value"] == DBNull.Value ? null : Convert.ToDecimal(r["reading_value"], CultureInfo.InvariantCulture),
                Consumo = r["difference_value"] == DBNull.Value ? null : Convert.ToDecimal(r["difference_value"], CultureInfo.InvariantCulture),
                Unidade = r["reading_unit"]?.ToString() ?? string.Empty,
                Status = (r["is_completed"] != DBNull.Value && Convert.ToInt32(r["is_completed"]) == 1) ? "Finalizado" : "Prévia",
                Observacoes = r["text_value"]?.ToString() ?? string.Empty
            }).ToList();
        }

        private List<HistoricoUnificado> QueryRdoMetricasHistory(DateTime dataInicio, DateTime dataFim, int[]? ugNumeros)
        {
            var sql = @"
                SELECT data_operacional, ug_numero, metric_group, element_id, value_numeric, value_text, unidade
                FROM rdo_metric_facts
                WHERE report_type = 0
                  AND DATE(data_operacional) >= DATE(@ini)
                  AND DATE(data_operacional) <= DATE(@fim)";

            var parameters = new List<(string, object)>
            {
                ("@ini", dataInicio.Date),
                ("@fim", dataFim.Date)
            };

            if (ugNumeros != null && ugNumeros.Length > 0)
            {
                string placeholders = string.Join(",", ugNumeros.Distinct().Select((_, i) => $"@ug{i}"));
                sql += $" AND ug_numero IN ({placeholders})";
                foreach (var (ug, idx) in ugNumeros.Distinct().Select((u, i) => (u, i)))
                {
                    parameters.Add(($"@ug{idx}", ug));
                }
            }

            sql += " ORDER BY DATE(data_operacional) DESC, ug_numero, element_id";

            var dt = _dbManager.ExecuteQuery(sql, parameters.ToArray());
            var result = dt.Rows.Cast<DataRow>().Select(r => new HistoricoUnificado
            {
                DataOperacional = Convert.ToDateTime(r["data_operacional"]),
                UgNumero = r["ug_numero"] == DBNull.Value ? null : Convert.ToInt32(r["ug_numero"]),
                TipoHistorico = TipoHistoricoEnum.RDO_METRICAS.ToString(),
                SubtipoHistorico = r["metric_group"]?.ToString() ?? string.Empty,
                EquipamentoId = r["element_id"]?.ToString() ?? string.Empty,
                LeituraFinal = r["value_numeric"] == DBNull.Value ? null : Convert.ToDecimal(r["value_numeric"], CultureInfo.InvariantCulture),
                Unidade = r["unidade"]?.ToString() ?? string.Empty,
                Status = "Consolidado",
                Observacoes = r["value_text"]?.ToString() ?? string.Empty
            }).ToList();

            var meterSql = @"
                SELECT data_operacional, meter_id, energia_dia_kwh, energia_dia_mwh
                FROM rdo_energy_meter_daily
                WHERE COALESCE(is_preview, 0) = 0
                  AND DATE(data_operacional) >= DATE(@ini)
                  AND DATE(data_operacional) <= DATE(@fim)
                ORDER BY DATE(data_operacional) DESC, meter_id";

            var meterDt = _dbManager.ExecuteQuery(meterSql,
                ("@ini", dataInicio.Date),
                ("@fim", dataFim.Date));

            var meterRows = meterDt.Rows.Cast<DataRow>().Select(r =>
            {
                var meterId = r["meter_id"]?.ToString() ?? string.Empty;
                var isMwh = meterId.EndsWith("_consumo", StringComparison.OrdinalIgnoreCase)
                            || meterId.EndsWith("_mwh", StringComparison.OrdinalIgnoreCase)
                            || meterId.StartsWith("bao", StringComparison.OrdinalIgnoreCase)
                            || meterId.StartsWith("aee", StringComparison.OrdinalIgnoreCase);
                var isMw = meterId.EndsWith("_mw", StringComparison.OrdinalIgnoreCase);
                decimal? value = isMwh
                    ? (r["energia_dia_mwh"] == DBNull.Value ? (decimal?)null : Convert.ToDecimal(r["energia_dia_mwh"], CultureInfo.InvariantCulture))
                    : (r["energia_dia_kwh"] == DBNull.Value ? (decimal?)null : Convert.ToDecimal(r["energia_dia_kwh"], CultureInfo.InvariantCulture));

                return new HistoricoUnificado
                {
                    DataOperacional = Convert.ToDateTime(r["data_operacional"]),
                    TipoHistorico = TipoHistoricoEnum.RDO_METRICAS.ToString(),
                    SubtipoHistorico = "ENERGIA_MEDIDORES",
                    EquipamentoId = meterId,
                    LeituraFinal = value,
                    Unidade = isMw ? "MW" : (isMwh ? "MWh" : "kWh"),
                    Status = "Consolidado",
                    Observacoes = "Pré-calculado diário de medidores"
                };
            });

            result.AddRange(meterRows);
            return result;
        }

        private List<HistoricoUnificado> QueryReposicaoLoDiaHistory(DateTime dataInicio, DateTime dataFim, int[]? ugNumeros)
        {
            var sql = @"
                SELECT data_operacional, ug_numero, quantidade_litros, origem_oleo
                FROM reposicao_oleo_lub_dia
                WHERE DATE(data_operacional) >= DATE(@ini)
                  AND DATE(data_operacional) <= DATE(@fim)";

            var parameters = new List<(string, object)>
            {
                ("@ini", dataInicio.Date),
                ("@fim", dataFim.Date)
            };

            if (ugNumeros != null && ugNumeros.Length > 0)
            {
                string placeholders = string.Join(",", ugNumeros.Distinct().Select((_, i) => $"@ug{i}"));
                sql += $" AND ug_numero IN ({placeholders})";
                foreach (var (ug, idx) in ugNumeros.Distinct().Select((u, i) => (u, i)))
                {
                    parameters.Add(($"@ug{idx}", ug));
                }
            }

            sql += " ORDER BY DATE(data_operacional) DESC, ug_numero";

            var dt = _dbManager.ExecuteQuery(sql, parameters.ToArray());
            return dt.Rows.Cast<DataRow>().Select(r => new HistoricoUnificado
            {
                DataOperacional = Convert.ToDateTime(r["data_operacional"]),
                UgNumero = r["ug_numero"] == DBNull.Value ? null : Convert.ToInt32(r["ug_numero"]),
                TipoHistorico = TipoHistoricoEnum.REPOSICAO_LO_DIA.ToString(),
                SubtipoHistorico = r["origem_oleo"]?.ToString() ?? string.Empty,
                Consumo = r["quantidade_litros"] == DBNull.Value ? null : Convert.ToDecimal(r["quantidade_litros"], CultureInfo.InvariantCulture),
                Unidade = "L",
                Status = "Registrado",
                Observacoes = "Reposição diária de óleo lubrificante"
            }).ToList();
        }

        private List<HistoricoUnificado> QueryDieselHistory(string tableName, string subtipo, DateTime dataInicio, DateTime dataFim)
        {
            if (!HasTable(tableName))
            {
                return new List<HistoricoUnificado>();
            }

            var dt = _dbManager.ExecuteQuery($@"
                SELECT *
                FROM {tableName}
                WHERE DATE(data_operacional) >= DATE(@ini)
                  AND DATE(data_operacional) <= DATE(@fim)
                ORDER BY DATE(data_operacional) DESC, hora",
                ("@ini", dataInicio.Date),
                ("@fim", dataFim.Date));

            return dt.Rows.Cast<DataRow>().Select(r =>
            {
                decimal? leituraInicial = GetNullableDecimal(r, "fluxometro_inicial") ?? GetNullableDecimal(r, "regua_inicial");
                decimal? leituraFinal = GetNullableDecimal(r, "fluxometro_final") ?? GetNullableDecimal(r, "regua_final");
                decimal? consumo = GetNullableDecimal(r, "consumido");

                if (!consumo.HasValue && leituraInicial.HasValue && leituraFinal.HasValue)
                {
                    consumo = leituraFinal - leituraInicial;
                }

                return new HistoricoUnificado
                {
                    DataOperacional = Convert.ToDateTime(r["data_operacional"]),
                    TipoHistorico = subtipo,
                    SubtipoHistorico = subtipo,
                    EquipamentoId = subtipo,
                    LeituraInicial = leituraInicial,
                    LeituraFinal = leituraFinal,
                    Consumo = consumo,
                    Unidade = "L",
                    Status = "Registrado",
                    Observacoes = $"Hora: {GetString(r, "hora")}" + (r.Table.Columns.Contains("observacoes") ? $" | {GetString(r, "observacoes")}" : string.Empty)
                };
            }).ToList();
        }

        private List<HistoricoUnificado> QueryResiduosHistory(string tableName, string subtipo, DateTime dataInicio, DateTime dataFim)
        {
            if (!HasTable(tableName))
            {
                return new List<HistoricoUnificado>();
            }

            var dt = _dbManager.ExecuteQuery($@"
                SELECT data_operacional, hora, regua_inicial, regua_final, volume_descarregado
                FROM {tableName}
                WHERE DATE(data_operacional) >= DATE(@ini)
                  AND DATE(data_operacional) <= DATE(@fim)
                ORDER BY DATE(data_operacional) DESC, hora",
                ("@ini", dataInicio.Date),
                ("@fim", dataFim.Date));

            return dt.Rows.Cast<DataRow>().Select(r => new HistoricoUnificado
            {
                DataOperacional = Convert.ToDateTime(r["data_operacional"]),
                TipoHistorico = subtipo,
                SubtipoHistorico = subtipo,
                EquipamentoId = subtipo,
                LeituraInicial = r["regua_inicial"] == DBNull.Value ? null : Convert.ToDecimal(r["regua_inicial"], CultureInfo.InvariantCulture),
                LeituraFinal = r["regua_final"] == DBNull.Value ? null : Convert.ToDecimal(r["regua_final"], CultureInfo.InvariantCulture),
                Consumo = r["volume_descarregado"] == DBNull.Value ? null : Convert.ToDecimal(r["volume_descarregado"], CultureInfo.InvariantCulture),
                Unidade = "L",
                Status = "Registrado",
                Observacoes = $"Hora: {GetString(r, "hora")}"
            }).ToList();
        }

        private List<HistoricoUnificado> QueryLogbookHistory(DateTime dataInicio, DateTime dataFim)
        {
            if (!HasTable("logbook_eventos"))
            {
                return new List<HistoricoUnificado>();
            }

            var dt = _dbManager.ExecuteQuery(@"
                SELECT data_operacional, turno_codigo, turma_codigo, tipo_evento, hora_evento, descricao
                FROM logbook_eventos
                WHERE DATE(data_operacional) >= DATE(@ini)
                  AND DATE(data_operacional) <= DATE(@fim)
                ORDER BY DATE(data_operacional) DESC, hora_evento",
                ("@ini", dataInicio.Date),
                ("@fim", dataFim.Date));

            return dt.Rows.Cast<DataRow>().Select(r => new HistoricoUnificado
            {
                DataOperacional = Convert.ToDateTime(r["data_operacional"]),
                TipoHistorico = TipoHistoricoEnum.LOGBOOK.ToString(),
                SubtipoHistorico = GetString(r, "tipo_evento"),
                EquipamentoId = $"{GetString(r, "turno_codigo")} / {GetString(r, "turma_codigo")}".Trim(' ', '/'),
                Status = "RDT",
                Observacoes = $"{GetString(r, "hora_evento")} - {GetString(r, "descricao")}"
            }).ToList();
        }

        private List<HistoricoUnificado> QueryTanquesHistory(DateTime dataInicio, DateTime dataFim)
        {
            if (!HasTable("controle_combustivel"))
            {
                return new List<HistoricoUnificado>();
            }

            var dt = _dbManager.ExecuteQuery(@"
                SELECT *
                FROM controle_combustivel
                WHERE DATE(data_operacional) >= DATE(@ini)
                  AND DATE(data_operacional) <= DATE(@fim)
                ORDER BY DATE(data_operacional) DESC, id",
                ("@ini", dataInicio.Date),
                ("@fim", dataFim.Date));

            return dt.Rows.Cast<DataRow>().Select(r => new HistoricoUnificado
            {
                DataOperacional = GetDateTime(r, "data_operacional"),
                TipoHistorico = TipoHistoricoEnum.TANQUE.ToString(),
                SubtipoHistorico = GetString(r, "tipo_movimento"),
                TanqueId = GetString(r, "tipo_movimento"),
                Volume = GetNullableDecimal(r, "quantidade") ?? GetNullableDecimal(r, "saldo"),
                Unidade = "L",
                Status = "Registrado",
                Observacoes = GetString(r, "observacoes")
            }).ToList();
        }

        private List<HistoricoUnificado> QueryBaaBaoHistory(string tableName, TipoHistoricoEnum tipo, DateTime dataInicio, DateTime dataFim)
        {
            if (!HasTable(tableName))
            {
                return new List<HistoricoUnificado>();
            }

            var dt = _dbManager.ExecuteQuery($@"
                SELECT *
                FROM {tableName}
                WHERE DATE(data_operacional) >= DATE(@ini)
                  AND DATE(data_operacional) <= DATE(@fim)
                ORDER BY DATE(data_operacional) DESC",
                ("@ini", dataInicio.Date),
                ("@fim", dataFim.Date));

            return dt.Rows.Cast<DataRow>().Select(r => new HistoricoUnificado
            {
                DataOperacional = GetDateTime(r, "data_operacional"),
                TipoHistorico = tipo.ToString(),
                SubtipoHistorico = tipo.ToString(),
                EquipamentoId = GetNullableString(r, "equipamento_id"),
                LeituraInicial = GetNullableDecimal(r, "leitura_inicial"),
                LeituraFinal = GetNullableDecimal(r, "leitura_final"),
                Volume = GetNullableDecimal(r, "volume") ?? GetNullableDecimal(r, "vazao"),
                Pressao = GetNullableDecimal(r, "pressao"),
                Unidade = GetString(r, "unidade"),
                Status = GetString(r, "status"),
                Observacoes = GetString(r, "observacoes")
            }).ToList();
        }

        private List<HistoricoUnificado> QueryAebHistory(DateTime dataInicio, DateTime dataFim)
        {
            if (!HasTable("historico_aeb"))
            {
                return new List<HistoricoUnificado>();
            }

            var dt = _dbManager.ExecuteQuery(@"
                SELECT *
                FROM historico_aeb
                WHERE DATE(data_operacional) >= DATE(@ini)
                  AND DATE(data_operacional) <= DATE(@fim)
                ORDER BY DATE(data_operacional) DESC",
                ("@ini", dataInicio.Date),
                ("@fim", dataFim.Date));

            return dt.Rows.Cast<DataRow>().Select(r => new HistoricoUnificado
            {
                DataOperacional = GetDateTime(r, "data_operacional"),
                TipoHistorico = TipoHistoricoEnum.AEB.ToString(),
                SubtipoHistorico = TipoHistoricoEnum.AEB.ToString(),
                EquipamentoId = GetNullableString(r, "equipamento_id"),
                LeituraFinal = GetNullableDecimal(r, "leitura_final") ?? GetNullableDecimal(r, "valor"),
                Consumo = GetNullableDecimal(r, "consumo"),
                Unidade = GetString(r, "unidade"),
                Status = GetString(r, "status"),
                Observacoes = GetString(r, "observacoes")
            }).ToList();
        }

        private List<HistoricoUnificado> QuerySeparadorasHistory(DateTime dataInicio, DateTime dataFim)
        {
            if (!HasTable("rdo_snapshot_separadores"))
            {
                return new List<HistoricoUnificado>();
            }

            var dt = _dbManager.ExecuteQuery(@"
                SELECT *
                FROM rdo_snapshot_separadores
                WHERE DATE(data_operacional) >= DATE(@ini)
                  AND DATE(data_operacional) <= DATE(@fim)
                ORDER BY DATE(data_operacional) DESC, sep_numero",
                ("@ini", dataInicio.Date),
                ("@fim", dataFim.Date));

            var results = dt.Rows.Cast<DataRow>().Select(r => 
            {
                int sepNum = GetInt(r, "sep_numero");
                string eqId = $"Separador Lub {sepNum} (BJN{sepNum:D2}1)";
                
                return new HistoricoUnificado
                {
                    DataOperacional = GetDateTime(r, "data_operacional"),
                    TipoHistorico = TipoHistoricoEnum.SEPARADORA.ToString(),
                    SubtipoHistorico = TipoHistoricoEnum.SEPARADORA.ToString(),
                    EquipamentoId = eqId,
                    LeituraFinal = GetNullableDecimal(r, "horimetro"),
                    Consumo = GetNullableDecimal(r, "horas_dia"),
                    Unidade = "Horas",
                    Status = (r["is_preview"] != DBNull.Value && Convert.ToInt32(r["is_preview"]) == 1) ? "Prévia" : "Fechado",
                    Observacoes = "Horas diárias da separadora LO"
                };
            }).ToList();

            // Adicionar também as 6 separadoras de HFO, que vêm das leituras diárias e não dos snapshots
            var hfoConfigs = new (int Id, string Tag, string NomeId)[]
            {
                (1, "SEPARADOR_1", "Separador PBB901/1 (BJJ901)"),
                (2, "SEPARADOR_2", "Separador PBB901/2 (BJJ902)"),
                (3, "SEPARADOR_3", "Separador PBB901/3 (BJJ903)"),
                (4, "SEPARADOR_4", "Separador PBB902/1 (BJJ904)"),
                (5, "SEPARADOR_5", "Separador PBB902/2 (BJJ905)"),
                (6, "SEPARADOR_6", "Separador PBB902/3 (BJJ906)")
            };

            foreach (var hfo in hfoConfigs)
            {
                var hfoQuery = _dbManager.ExecuteQuery(@"
                    SELECT r1.reading_date as data_atual, r1.value_numeric as valor_atual, r2.value_numeric as valor_anterior
                    FROM midnight_reading_values r1
                    LEFT JOIN midnight_reading_values r2 ON r2.tag_name = r1.tag_name AND DATE(r2.reading_date) = DATE(r1.reading_date, '-1 day')
                    WHERE r1.tag_name = @tag
                      AND DATE(r1.reading_date) >= DATE(@ini)
                      AND DATE(r1.reading_date) <= DATE(@fim)
                    ORDER BY DATE(r1.reading_date) DESC",
                    ("@tag", hfo.Tag),
                    ("@ini", dataInicio.Date),
                    ("@fim", dataFim.Date));

                foreach (DataRow row in hfoQuery.Rows)
                {
                    decimal? valAtual = GetNullableDecimal(row, "valor_atual");
                    decimal? valAnterior = GetNullableDecimal(row, "valor_anterior");
                    decimal? consumo = null;
                    
                    if (valAtual.HasValue && valAnterior.HasValue)
                    {
                        consumo = Math.Max(0, valAtual.Value - valAnterior.Value);
                    }

                    results.Add(new HistoricoUnificado
                    {
                        DataOperacional = GetDateTime(row, "data_atual"),
                        TipoHistorico = TipoHistoricoEnum.SEPARADORA.ToString(),
                        SubtipoHistorico = TipoHistoricoEnum.SEPARADORA.ToString(),
                        EquipamentoId = hfo.NomeId,
                        LeituraFinal = valAtual,
                        Consumo = consumo,
                        Unidade = "Horas",
                        Status = "Fechado",
                        Observacoes = "Horas diárias da separadora HFO"
                    });
                }
            }
            
            // Reordenar por data para garantir ordenação visual mista
            return results.OrderByDescending(r => r.DataOperacional).ThenBy(r => r.EquipamentoId).ToList();
        }

        private List<HistoricoUnificado> QueryFluxometroHistory(DateTime dataInicio, DateTime dataFim, int[]? ugNumeros)
        {
            if (!HasTable("rdo_fuel_flux_per_generator"))
            {
                return new List<HistoricoUnificado>();
            }

            var sql = @"
                SELECT *
                FROM rdo_fuel_flux_per_generator
                WHERE DATE(data_operacional) >= DATE(@ini)
                  AND DATE(data_operacional) <= DATE(@fim)";

            var parameters = new List<(string, object)>
            {
                ("@ini", dataInicio.Date),
                ("@fim", dataFim.Date)
            };

            if (ugNumeros != null && ugNumeros.Length > 0)
            {
                var distinct = ugNumeros.Distinct().ToArray();
                var placeholders = string.Join(",", distinct.Select((_, i) => $"@ug{i}"));
                sql += $" AND generator_number IN ({placeholders})";
                for (var i = 0; i < distinct.Length; i++)
                {
                    parameters.Add(($"@ug{i}", distinct[i]));
                }
            }

            sql += " ORDER BY DATE(data_operacional) DESC, generator_number";

            var dt = _dbManager.ExecuteQuery(sql, parameters.ToArray());
            return dt.Rows.Cast<DataRow>().Select(r => new HistoricoUnificado
            {
                DataOperacional = GetDateTime(r, "data_operacional"),
                UgNumero = GetNullableInt(r, "generator_number"),
                TipoHistorico = TipoHistoricoEnum.FLUXOMETRO.ToString(),
                SubtipoHistorico = GetString(r, "fluxometro_tipo"),
                EquipamentoId = GetString(r, "fluxometro_tipo"),
                LeituraInicial = GetNullableDecimal(r, "leitura_anterior"),
                LeituraFinal = GetNullableDecimal(r, "leitura_atual"),
                Consumo = GetNullableDecimal(r, "volume_consumido"),
                Unidade = "L",
                Status = "Métrica",
                Observacoes = "Medição processada dos fluxômetros"
            }).ToList();
        }

        private bool HasMetricFactsTable()
        {
            try
            {
                return HasTable("rdo_metric_facts");
            }
            catch
            {
                return false;
            }
        }

        private bool HasHistoricosUnificadosTable()
        {
            return HasTable("historicos_unificados");
        }

        private bool HasTable(string tableName)
        {
            try
            {
                var dt = _dbManager.ExecuteQuery(
                    "SELECT COUNT(*) AS total FROM sqlite_master WHERE type='table' AND name=@tableName",
                    ("@tableName", tableName));

                if (dt.Rows.Count == 0)
                {
                    return false;
                }

                return Convert.ToInt32(dt.Rows[0]["total"], CultureInfo.InvariantCulture) > 0;
            }
            catch
            {
                return false;
            }
        }

        private static bool MatchItemSearch(HistoricoUnificado h, string termo)
        {
            if (string.IsNullOrWhiteSpace(termo))
            {
                return true;
            }

            var comp = StringComparison.OrdinalIgnoreCase;
            var ug = h.UgNumero.HasValue ? $"UG-{h.UgNumero.Value:D2}" : string.Empty;

            return (h.EquipamentoId?.Contains(termo, comp) ?? false)
                   || (h.TanqueId?.Contains(termo, comp) ?? false)
                   || (h.SubtipoHistorico?.Contains(termo, comp) ?? false)
                   || (h.TipoHistorico?.Contains(termo, comp) ?? false)
                   || (h.Observacoes?.Contains(termo, comp) ?? false)
                   || ug.Contains(termo, comp);
        }

        private List<HistoricoUnificado> QueryDynamicItemHistory(string itemBusca, DateTime dataInicio, DateTime dataFim)
        {
            try
            {
                var tables = _dbManager.ExecuteQuery(
                    "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'");

                var result = new List<HistoricoUnificado>();
                var itemColsPreferred = new[] { "equipamento_id", "tanque_id", "separadora_id", "tag_name", "element_id", "tipo_fluxometro", "item", "descricao", "nome", "numero_componente", "numero_turbina", "tipo_movimento", "tanque_destino" };
                var valueColsPreferred = new[] { "value_numeric", "reading_value", "difference_value", "leitura_final", "consumo", "volume", "quantidade_litros", "nivel_percentual", "valor", "quantidade_abastecida", "quantidade", "hmr_restante" };
                var dateColsPreferred = new[] { "data_operacional", "reading_date", "data" };

                foreach (DataRow tableRow in tables.Rows)
                {
                    var tableName = tableRow["name"]?.ToString();
                    if (string.IsNullOrWhiteSpace(tableName))
                    {
                        continue;
                    }

                    var table = EscapeSqlIdentifier(tableName);
                    var pragma = _dbManager.ExecuteQuery($"PRAGMA table_info(\"{table}\")");
                    var cols = pragma.Rows.Cast<DataRow>()
                        .Select(r => r["name"]?.ToString() ?? string.Empty)
                        .Where(c => !string.IsNullOrWhiteSpace(c))
                        .ToList();

                    var dateCol = dateColsPreferred.FirstOrDefault(c => cols.Contains(c, StringComparer.OrdinalIgnoreCase));
                    var itemCol = itemColsPreferred.FirstOrDefault(c => cols.Contains(c, StringComparer.OrdinalIgnoreCase));
                    var valueCol = valueColsPreferred.FirstOrDefault(c => cols.Contains(c, StringComparer.OrdinalIgnoreCase));

                    if (dateCol == null || itemCol == null || valueCol == null)
                    {
                        continue;
                    }

                    var dateId = EscapeSqlIdentifier(dateCol);
                    var itemId = EscapeSqlIdentifier(itemCol);
                    var valueId = EscapeSqlIdentifier(valueCol);

                    var dt = _dbManager.ExecuteQuery($@"
                        SELECT {dateId} AS data_ref, {itemId} AS item_ref, {valueId} AS value_ref
                                                FROM ""{table}""
                        WHERE DATE({dateId}) >= DATE(@ini)
                          AND DATE({dateId}) <= DATE(@fim)
                          AND CAST({itemId} AS TEXT) LIKE @itemBusca
                        ORDER BY DATE({dateId}) DESC",
                        ("@ini", dataInicio.Date),
                        ("@fim", dataFim.Date),
                        ("@itemBusca", $"%{itemBusca}%"));

                    foreach (DataRow row in dt.Rows)
                    {
                        decimal? leitura = null;
                        if (row["value_ref"] != DBNull.Value)
                        {
                            if (decimal.TryParse(row["value_ref"].ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsedInv) ||
                                decimal.TryParse(row["value_ref"].ToString(), NumberStyles.Any, PtBr, out parsedInv))
                            {
                                leitura = parsedInv;
                            }
                        }

                        result.Add(new HistoricoUnificado
                        {
                            DataOperacional = ParseOperationalDate(row["data_ref"]),
                            TipoHistorico = tableName,
                            SubtipoHistorico = tableName,
                            EquipamentoId = row["item_ref"]?.ToString(),
                            LeituraFinal = leitura,
                            Consumo = leitura,
                            Status = "Busca dinâmica",
                            Observacoes = "Origem dinâmica por item"
                        });
                    }
                }

                return result;
            }
            catch
            {
                return new List<HistoricoUnificado>();
            }
        }

        private static string EscapeSqlIdentifier(string identifier)
        {
            return identifier.Replace("\"", "\"\"");
        }

        private static bool ShouldUseMetricFacts(TipoHistoricoEnum tipo)
        {
            return tipo == TipoHistoricoEnum.KWH ||
                   tipo == TipoHistoricoEnum.COMBUSTIVEL ||
                   tipo == TipoHistoricoEnum.HORIMETRO;
        }

        private List<HistoricoUnificado> QueryHeatRateByPeriod(DateTime dataInicio, DateTime dataFim)
        {
            return QueryHeatRateForMultipleUgs(Enumerable.Range(1, 20).ToArray(), dataInicio, dataFim);
        }

        private List<HistoricoUnificado> QueryHeatRateForMultipleUgs(int[] ugNumeros, DateTime dataInicio, DateTime dataFim)
        {
            var all = new List<HistoricoUnificado>();
            foreach (var ug in ugNumeros.Distinct())
            {
                all.AddRange(QueryHeatRateByUg(ug, dataInicio, dataFim));
            }

            return all
                .OrderByDescending(h => h.DataOperacional)
                .ThenBy(h => h.UgNumero)
                .ToList();
        }

        private List<HistoricoUnificado> QueryHeatRateByUg(int ugNumero, DateTime dataInicio, DateTime dataFim)
        {
            const decimal pciDefault = 40.97m;
            const decimal kjToKcal = 0.2388459m;

            var dt = _dbManager.ExecuteQuery(@"
                SELECT
                    p.data_operacional,
                    p.ug_numero,
                    COALESCE(p.kwh_delta_dia, 0) AS geracao_kwh,
                    COALESCE(p.combustivel_delta_dia, 0) AS combustivel_kg
                FROM rdo_pre_calculated_daily p
                WHERE p.ug_numero = @ug
                  AND COALESCE(p.is_preview, 0) = 0
                  AND DATE(p.data_operacional) >= DATE(@ini)
                  AND DATE(p.data_operacional) <= DATE(@fim)
                ORDER BY DATE(p.data_operacional) DESC",
                ("@ug", ugNumero),
                ("@ini", dataInicio.Date),
                ("@fim", dataFim.Date));

            var output = new List<HistoricoUnificado>();
            foreach (DataRow row in dt.Rows)
            {
                var data = Convert.ToDateTime(row["data_operacional"]);
                var geracao = row["geracao_kwh"] == DBNull.Value ? 0m : Convert.ToDecimal(row["geracao_kwh"], CultureInfo.InvariantCulture);
                var combustivel = row["combustivel_kg"] == DBNull.Value ? 0m : Convert.ToDecimal(row["combustivel_kg"], CultureInfo.InvariantCulture);

                if (geracao <= 0m || combustivel <= 0m)
                {
                    continue;
                }

                var sfoc = (combustivel / geracao) * 1000m;
                var heatRate = sfoc * pciDefault * kjToKcal;

                output.Add(new HistoricoUnificado
                {
                    DataOperacional = data.Date,
                    UgNumero = ugNumero,
                    TipoHistorico = TipoHistoricoEnum.HEAT_RATE.ToString(),
                    SubtipoHistorico = "HEAT_RATE",
                    LeituraFinal = geracao,
                    Volume = combustivel,
                    Eficiencia = sfoc,
                    Consumo = heatRate,
                    Unidade = "kcal/kWh",
                    Status = "Consolidado",
                    Observacoes = "Cálculo unificado: Heat Rate derivado de geração diária e combustível"
                });
            }

            return output;
        }

        private List<HistoricoUnificado> QueryMetricFactsByUg(int ugNumero, TipoHistoricoEnum tipo, DateTime dataInicio, DateTime dataFim)
        {
            var ids = GetMetricElementIds(tipo, ugNumero);
            if (ids.Count == 0) return new List<HistoricoUnificado>();

            var dt = _dbManager.ExecuteQuery(@"
                SELECT data_operacional, element_id, value_numeric, value_text, unidade
                FROM rdo_metric_facts
                WHERE ug_numero = @ug
                  AND report_type = 0
                  AND DATE(data_operacional) >= DATE(@ini)
                  AND DATE(data_operacional) <= DATE(@fim)
                  AND element_id IN (@id1, @id2)
                ORDER BY DATE(data_operacional) DESC",
                ("@ug", ugNumero),
                ("@ini", dataInicio.Date),
                ("@fim", dataFim.Date),
                ("@id1", ids[0]),
                ("@id2", ids.Count > 1 ? ids[1] : ids[0]));

            return ConvertMetricFactsToHistorico(dt, tipo, ugNumero);
        }

        private List<HistoricoUnificado> QueryMetricFactsByPeriod(TipoHistoricoEnum tipo, DateTime dataInicio, DateTime dataFim)
        {
            var all = new List<HistoricoUnificado>();
            for (var ug = 1; ug <= 20; ug++)
            {
                all.AddRange(QueryMetricFactsByUg(ug, tipo, dataInicio, dataFim));
            }

            return all
                .OrderByDescending(h => h.DataOperacional)
                .ThenBy(h => h.UgNumero)
                .ToList();
        }

        private List<HistoricoUnificado> QueryMetricFactsForMultipleUgs(int[] ugNumeros, TipoHistoricoEnum tipo, DateTime dataInicio, DateTime dataFim)
        {
            var all = new List<HistoricoUnificado>();
            foreach (var ug in ugNumeros.Distinct())
            {
                all.AddRange(QueryMetricFactsByUg(ug, tipo, dataInicio, dataFim));
            }

            return all
                .OrderByDescending(h => h.DataOperacional)
                .ThenBy(h => h.UgNumero)
                .ToList();
        }

        private static List<string> GetMetricElementIds(TipoHistoricoEnum tipo, int ugNumero)
        {
            var ug = ugNumero.ToString("D2", CultureInfo.InvariantCulture);
            return tipo switch
            {
                TipoHistoricoEnum.KWH => new List<string> { $"ug{ug}_geracao", $"ug{ug}_pot_media" },
                TipoHistoricoEnum.HORIMETRO => new List<string> { $"ug{ug}_tempo_op", $"ug{ug}_horimetro" },
                TipoHistoricoEnum.COMBUSTIVEL => new List<string> { $"ug{ug}_comb_wois", $"ug{ug}_comb_sfoc" },
                _ => new List<string>()
            };
        }

        private static List<HistoricoUnificado> ConvertMetricFactsToHistorico(DataTable dt, TipoHistoricoEnum tipo, int ugNumero)
        {
            var grouped = dt.Rows.Cast<DataRow>()
                .GroupBy(r => ParseOperationalDate(r["data_operacional"]).Date)
                .ToList();

            var output = new List<HistoricoUnificado>();

            foreach (var g in grouped)
            {
                decimal? v1 = null;
                decimal? v2 = null;
                string? u1 = null;

                foreach (var row in g)
                {
                    var id = row["element_id"]?.ToString() ?? string.Empty;
                    var num = row["value_numeric"] == DBNull.Value ? (decimal?)null : Convert.ToDecimal(row["value_numeric"], CultureInfo.InvariantCulture);
                    var unit = row["unidade"]?.ToString();

                    if (id.Contains("sfoc", StringComparison.OrdinalIgnoreCase) ||
                        id.Contains("pot_media", StringComparison.OrdinalIgnoreCase) ||
                        id.Contains("horimetro", StringComparison.OrdinalIgnoreCase))
                    {
                        v2 = num;
                    }
                    else
                    {
                        v1 = num;
                        u1 = unit;
                    }
                }

                output.Add(new HistoricoUnificado
                {
                    DataOperacional = g.Key,
                    UgNumero = ugNumero,
                    TipoHistorico = tipo.ToString(),
                    SubtipoHistorico = tipo == TipoHistoricoEnum.COMBUSTIVEL ? "WOIS" : string.Empty,
                    LeituraInicial = null,
                    LeituraFinal = v1,
                    Consumo = v1,
                    Eficiencia = tipo == TipoHistoricoEnum.COMBUSTIVEL ? v2 : null,
                    Unidade = string.IsNullOrWhiteSpace(u1) ? InferUnitByTipo(tipo) : u1,
                    Status = "Consolidado",
                    Observacoes = tipo == TipoHistoricoEnum.COMBUSTIVEL
                        ? "WOIS = consumo acumulado (kg) do supervisório"
                        : "Fonte: espelho consolidado do RDO"
                });
            }

            return output;
        }

        private static DateTime ParseOperationalDate(object? rawValue)
        {
            if (rawValue == null || rawValue == DBNull.Value)
            {
                return DateTime.MinValue;
            }

            if (rawValue is DateTime dt)
            {
                return dt;
            }

            var text = rawValue.ToString();
            if (string.IsNullOrWhiteSpace(text))
            {
                return DateTime.MinValue;
            }

            var acceptedFormats = new[]
            {
                "yyyy-MM-dd",
                "yyyy-MM-dd HH:mm:ss",
                "yyyy-MM-ddTHH:mm:ss",
                "dd/MM/yyyy",
                "dd/MM/yyyy HH:mm:ss",
                "dd/MM/yyyy H:mm:ss",
                "MM/dd/yyyy",
                "MM/dd/yyyy HH:mm:ss"
            };

            if (DateTime.TryParseExact(text, acceptedFormats, CultureInfo.InvariantCulture,
                    DateTimeStyles.AllowWhiteSpaces, out var parsedExactInvariant))
            {
                return parsedExactInvariant;
            }

            if (DateTime.TryParseExact(text, acceptedFormats, PtBr,
                    DateTimeStyles.AllowWhiteSpaces, out var parsedExactPtBr))
            {
                return parsedExactPtBr;
            }

            if (DateTime.TryParse(text, PtBr, DateTimeStyles.AllowWhiteSpaces, out var parsedPtBr))
            {
                return parsedPtBr;
            }

            if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var parsedInvariant))
            {
                return parsedInvariant;
            }

            return DateTime.MinValue;
        }

        private static string InferUnitByTipo(TipoHistoricoEnum tipo)
        {
            return tipo switch
            {
                TipoHistoricoEnum.KWH => "kWh",
                TipoHistoricoEnum.COMBUSTIVEL => "kg",
                TipoHistoricoEnum.HORIMETRO => "h",
                TipoHistoricoEnum.HEAT_RATE => "kcal/kWh",
                _ => string.Empty
            };
        }

        private int GetInt(DataRow row, string columnName)
        {
            return row.Table.Columns.Contains(columnName) && row[columnName] != DBNull.Value 
                ? Convert.ToInt32(row[columnName]) 
                : 0;
        }

        private int? GetNullableInt(DataRow row, string columnName)
        {
            return row.Table.Columns.Contains(columnName) && row[columnName] != DBNull.Value 
                ? Convert.ToInt32(row[columnName]) 
                : null;
        }

        private string GetString(DataRow row, string columnName)
        {
            return row.Table.Columns.Contains(columnName) && row[columnName] != DBNull.Value 
                ? row[columnName].ToString() ?? string.Empty 
                : string.Empty;
        }

        private string? GetNullableString(DataRow row, string columnName)
        {
            return row.Table.Columns.Contains(columnName) && row[columnName] != DBNull.Value 
                ? row[columnName].ToString() 
                : null;
        }

        private DateTime GetDateTime(DataRow row, string columnName)
        {
            return row.Table.Columns.Contains(columnName) && row[columnName] != DBNull.Value 
                ? Convert.ToDateTime(row[columnName]) 
                : DateTime.MinValue;
        }

        private decimal? GetNullableDecimal(DataRow row, string columnName)
        {
            return row.Table.Columns.Contains(columnName) && row[columnName] != DBNull.Value 
                ? Convert.ToDecimal(row[columnName]) 
                : null;
        }

        private decimal CalcularDesvio(List<decimal> valores, decimal media)
        {
            if (valores.Count <= 1) return 0;

            var variancia = valores
                .Select(v => (double)(v - media))
                .Sum(d => d * d) / (valores.Count - 1);
            return (decimal)Math.Sqrt(variancia);
        }
    }
}
