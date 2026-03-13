using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SIGO.Core.Models;
using SIGO.Core.Models.Dtos;
using SIGO.Core.Services;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.UI.Services
{
    /// <summary>
    /// RdoDataGateway: Orquestrador central que gerencia o carregamento e cache de dados RDO.
    /// 
    /// Responsabilidades:
    /// 1. Determinar se uma data está aberta (em preenchimento) ou fechada (consolidada)
    /// 2. Buscar dados do rascunho (para dias abertos) ou históricos (para dias fechados)
    /// 3. Carregar dados nas tabelas de cache (GeneratorReadings, FuelFluxometroCache, etc)
    /// 4. Limpar caches ao mudar de data
    /// 5. Prover interface unificada para RDO e outras UIs
    /// 
    /// Padrão: Cache por Data
    /// - GeneratorReadings tem MAX 20 registros (1 data por vez)
    /// - Múltiplas tabelas de cache, uma para cada domínio
    /// - Limpa ao mudar data, recarrega com nova data
    /// </summary>
    public class RdoDataGateway
    {
        private readonly GeneratorReadingRepository _generatorRepo;
        private readonly MidnightReadingRepository _midnightRepo;
        private readonly LiquidEnergyRepository _energyRepo;
        private readonly FuelRepository _fuelRepo;
        private readonly OilRepository _oilRepo;
        private readonly OperationalDateService _operationalDateService;
        private readonly DatabaseManager _dbManager;

        public RdoDataGateway(
            GeneratorReadingRepository generatorRepo,
            MidnightReadingRepository midnightRepo,
            LiquidEnergyRepository energyRepo,
            FuelRepository fuelRepo,
            OilRepository oilRepo,
            OperationalDateService operationalDateService,
            DatabaseManager dbManager)
        {
            _generatorRepo = generatorRepo;
            _midnightRepo = midnightRepo;
            _energyRepo = energyRepo;
            _fuelRepo = fuelRepo;
            _oilRepo = oilRepo;
            _operationalDateService = operationalDateService;
            _dbManager = dbManager;
        }

        /// <summary>
        /// Carrega todos os dados RDO para uma data específica.
        /// Determina automaticamente: rascunho (se dia aberto) ou históricos (se fechado)
        /// </summary>
        public async Task LoadRdoForDateAsync(DateTime operationalDate)
        {
            System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] LoadRdoForDateAsync: {operationalDate:dd/MM/yyyy}");

            try
            {
                // Etapa 1: Limpar todos os caches da data anterior
                await ClearAllCachesAsync();
                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Caches limpos");

                // Etapa 2: Verificar se dia está aberto (em preenchimento) ou fechado
                bool isDayOpen = await IsDayOpenAsync(operationalDate);
                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Dia {operationalDate:dd/MM/yyyy} aberto? {isDayOpen}");

                // Etapa 3: Carregar dados de acordo com status do dia
                if (isDayOpen)
                {
                    // Dia aberto: busca rascunho (leitura_em_preenchimento)
                    System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Carregando dados de rascunho...");
                    await LoadDraftDataAsync(operationalDate);
                }
                else
                {
                    // Dia fechado: busca históricos (consolidado)
                    System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Carregando dados de históricos...");
                    await LoadConsolidatedDataAsync(operationalDate);
                }

                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Dados carregados com sucesso para {operationalDate:dd/MM/yyyy}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] ERRO ao carregar RDO: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Verifica se uma data está aberta (dia operacional atual ou em preenchimento)
        /// </summary>
        private async Task<bool> IsDayOpenAsync(DateTime date)
        {
            try
            {
                // Verificar se o dia é hoje e está em preenchimento
                var today = DateTime.Today;
                if (date.Date == today)
                {
                    // Se é hoje, verificar se tem rascunho em preenchimento
                    // Para agora, assume que hoje está sempre aberto
                    return true;
                }

                // Para datas antigas, verificar se foi consolidado (tem em históricos)
                // Se não tem em históricos, estava aberto
                // Se tem em históricos, foi fechado
                
                // Simplificação: dias passados que têm dados em históricos = fechados
                var hasHistoricalData = await HasHistoricalDataAsync(date);
                
                // Se tem em históricos, foi fechado
                return !hasHistoricalData;
            }
            catch
            {
                // Se erro, assume que está aberto (mais seguro)
                return true;
            }
        }

        /// <summary>
        /// Verifica se existem dados consolidados nos históricos para uma data
        /// </summary>
        private async Task<bool> HasHistoricalDataAsync(DateTime date)
        {
            try
            {
                // Buscar GeneratorReadings consolidados (simplificação)
                // Em produção, verificar tabela de históricos específica
                var query = "SELECT COUNT(*) as cnt FROM GeneratorReadings WHERE date(DataOperacional) = @data";
                var result = await _dbManager.ExecuteQueryAsync(query, ("@data", date.ToString("yyyy-MM-dd")));
                
                if (result.Rows.Count > 0)
                {
                    var count = result.Rows[0]["cnt"];
                    return count != null && (int)count > 0;
                }
                
                return false;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] HasHistoricalDataAsync erro: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Carrega dados do preenchimento (rascunho) para as tabelas de cache
        /// </summary>
        private async Task LoadDraftDataAsync(DateTime operationalDate)
        {
            // AQUI você implementaria a lógica de buscar dados da tabela
            // "leitura_em_preenchimento" ou "rascunho" e copiaria para GeneratorReadings
            
            // TODO: Implementar após definir estrutura de tabela de rascunho
            System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] TODO: Implementar LoadDraftDataAsync");
            
            // Por enquanto, retorna sem fazer nada (evita erro)
            await Task.CompletedTask;
        }

        /// <summary>
        /// Carrega dados consolidados (históricos) para as tabelas de cache
        /// </summary>
        private async Task LoadConsolidatedDataAsync(DateTime operationalDate)
        {
            // AQUI você implementaria a lógica de buscar dados de históricos
            // e copiaria para GeneratorReadings
            
            // TODO: Implementar após definir estrutura de tabelas históricas
            System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] TODO: Implementar LoadConsolidatedDataAsync");
            
            // Por enquanto, retorna sem fazer nada (evita erro)
            await Task.CompletedTask;
        }

        /// <summary>
        /// Limpa todas as tabelas de cache (quando muda de data)
        /// </summary>
        private async Task ClearAllCachesAsync()
        {
            try
            {
                // Lista de tabelas de cache que precisam ser limpas
                var cacheTables = new[]
                {
                    "GeneratorReadings",
                    "LiquidEnergyCache",           // Quando for implementar
                    "FuelFluxometroCache",         // Quando for implementar
                    "FuelGeneralCache",            // Quando for implementar
                    "OilConsumptionCache",         // Quando for implementar
                    "SeparadorCache",              // Quando for implementar
                    "MidnightReadingsSessionCache" // Quando for implementar
                };

                foreach (var table in cacheTables)
                {
                    try
                    {
                        var query = $"DELETE FROM {table}";
                        await _dbManager.ExecuteQueryAsync(query);
                        System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Limpo: {table}");
                    }
                    catch (Exception ex)
                    {
                        // Se tabela não existe, ignora erro
                        System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Aviso ao limpar {table}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoDataGateway] Erro ao limpar caches: {ex.Message}");
                throw;
            }
        }
    }
}
