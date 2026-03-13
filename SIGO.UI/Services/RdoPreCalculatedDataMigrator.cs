using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SIGO.Data.Repositories;
using SIGO.Data;
using SIGO.Core.Models;
using System.Data.SQLite;
using System.Data;

namespace SIGO.UI.Services
{
    /// <summary>
    /// RdoPreCalculatedDataMigrator: Migra dados históricos preenchidos para a estrutura de pré-cálculo
    /// Esta classe lê os dados crus do BD e gera os agregados sem apagar a base original.
    /// Operação idempotente (pode rodar várias vezes com segurança).
    /// </summary>
    public class RdoPreCalculatedDataMigrator
    {
        private readonly DatabaseManager _dbManager;
        private readonly GeneratorReadingRepository _generatorRepo;
        private readonly MidnightReadingRepository _midnightRepo;
        private readonly RdoPreCalculatedRepository _preCalculatedRepo;
        private readonly ReposicaoOleoLubRepository _oilRepo;

        public RdoPreCalculatedDataMigrator(DatabaseManager dbManager)
        {
            _dbManager = dbManager;
            _generatorRepo = new GeneratorReadingRepository(_dbManager);
            _midnightRepo = new MidnightReadingRepository(_dbManager);
            _preCalculatedRepo = new RdoPreCalculatedRepository(_dbManager);
            _oilRepo = new ReposicaoOleoLubRepository(_dbManager);
        }

        public async Task<int> MigrateHistoricalDataAsync(Action<double, string>? onProgress = null)
        {
            int migratedCount = 0;
            try
            {
                onProgress?.Invoke(0.1, "Iniciando verificação de hidratação de dados...");

                // 1. Encontrar todos os dias consolidados/fechados no sistema
                var sqlFetchSessions = @"
                    SELECT reading_date as operational_date, id as session_id 
                    FROM MidnightReadingSessions 
                    WHERE is_completed = 1 
                    ORDER BY reading_date ASC";

                var dtSessions = _dbManager.ExecuteQuery(sqlFetchSessions);
                if (dtSessions.Rows.Count == 0)
                {
                    onProgress?.Invoke(1.0, "Nenhum dia consolidado para hidratar.");
                    return 0;
                }

                int total = dtSessions.Rows.Count;
                int count = 0;

                // 2. Loop sobre os dias (não muito performático, mas seguro para script de migração one-off)
                foreach (System.Data.DataRow row in dtSessions.Rows)
                {
                    if (DateTime.TryParse(row["operational_date"].ToString(), out DateTime date) && 
                        int.TryParse(row["session_id"].ToString(), out int sessionId))
                    {
                        // 2.1 Verifica se já está hidratado hoje. Para forçar, pularíamos isso.
                        // Mas como queremos rapidez, vamos verificar.
                        bool hasPrecalc = _preCalculatedRepo.HasCalculatedDataForDate(date);
                        if (!hasPrecalc)
                        {
                            await ProcessDateMigrationAsync(date, sessionId);
                            migratedCount++;
                        }
                    }

                    count++;
                    onProgress?.Invoke(0.1 + (0.9 * ((double)count / total)), $"Verificando dados: {count}/{total}");
                }

                onProgress?.Invoke(1.0, $"Hidratação concluída. {migratedCount} dias processados.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoPreCalculatedDataMigrator] Erro: {ex.Message}");
                onProgress?.Invoke(1.0, "Erro na hidratação dos dados.");
            }
            return migratedCount;
        }

        public async Task<bool> MigrateDateAsync(DateTime date, Action<double, string>? onProgress = null)
        {
            try
            {
                onProgress?.Invoke(0.2, $"Verificando pré-cálculo de {date:dd/MM/yyyy}...");

                if (_preCalculatedRepo.HasCalculatedDataForDate(date))
                {
                    onProgress?.Invoke(1.0, "Pré-cálculo já existente para a data.");
                    return false;
                }

                var session = _midnightRepo.GetSession(date);
                if (!session.sessionId.HasValue)
                {
                    onProgress?.Invoke(1.0, "Sessão não encontrada para a data.");
                    return false;
                }

                onProgress?.Invoke(0.5, "Processando pré-cálculo diário...");
                await ProcessDateMigrationAsync(date, session.sessionId.Value);
                onProgress?.Invoke(1.0, "Pré-cálculo diário concluído.");
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoPreCalculatedDataMigrator] Erro MigrateDateAsync: {ex.Message}");
                onProgress?.Invoke(1.0, "Erro no pré-cálculo diário.");
                return false;
            }
        }

        private async Task ProcessDateMigrationAsync(DateTime date, int sessionId)
        {
            // Usamos Transaction para acelerar os 20 INSERTS (um para cada UG)
            // IMPORTANTE: o _preCalculatedRepo faz upserts unitários e não expõe transaction, 
            // então abrimos uma transaction no nível do DBManager, que vai abraçar as 
            // operações síncronas se usarem a mesma conexão. Como o SQLite em C# 
            // não passa Transaction implicitamente sem Scope, vamos fazer as contas
            // e gerar o SQL Batch.
            
            var generatorsForSession = _generatorRepo.GetReadingsForSession(sessionId);
            if (generatorsForSession == null || generatorsForSession.Count == 0) return;

            using (var transaction = _dbManager.BeginTransaction())
            {
                try
                {
                    foreach (var gen in generatorsForSession)
                    {
                        var readingAnt = _generatorRepo.GetReadingByDate(gen.GeneratorNumber, date.AddDays(-1));
                        var readingMesBase = _generatorRepo.GetLastMonthEndReading(gen.GeneratorNumber, date);

                        decimal kwhAtual = gen.Gen_kWh ?? 0m;
                        decimal kwhAnterior = readingAnt?.Gen_kWh ?? 0m;
                        decimal kwhMesBase = readingMesBase?.Gen_kWh ?? 0m;
                        
                        // Correção: Se não tem leitura anterior, o delta é 0 (Primeiro Dia)
                        decimal kwhDeltaDia = (readingAnt != null) ? Math.Max(0m, kwhAtual - kwhAnterior) : 0m;
                        decimal kwhAcumMes = Math.Max(0m, kwhAtual - kwhMesBase);

                        decimal hmrAtual = gen.HMR_1 ?? 0m;
                        decimal hmrAnterior = readingAnt?.HMR_1 ?? 0m;
                        decimal hmrMesBase = readingMesBase?.HMR_1 ?? 0m;
                        
                        // Correção: Delta 0 no primeiro dia
                        decimal hmrDeltaDia = (readingAnt != null) ? Math.Max(0m, hmrAtual - hmrAnterior) : 0m;
                        decimal hmrAcumMes = Math.Max(0m, hmrAtual - hmrMesBase);

                        int partidasAtual = gen.NumeroPartidas ?? 0;
                        int partidasAnterior = readingAnt?.NumeroPartidas ?? 0;
                        int partidasDelta = (readingAnt != null) ? Math.Max(0, partidasAtual - partidasAnterior) : 0;

                        decimal fluxoAtual = gen.Fluxometro_KG ?? 0m;
                        decimal fluxoAnterior = readingAnt?.Fluxometro_KG ?? 0m;
                        decimal fluxoDelta = (readingAnt != null) ? Math.Max(0m, fluxoAtual - fluxoAnterior) : 0m;
                        
                        decimal oleoAtual = gen.AbastecimentoLubOil_Litros ?? 0m;

                        // Upsert Manual com Transaction
                        var sql = @"
                            INSERT OR REPLACE INTO rdo_pre_calculated_daily
                            (data_operacional, ug_numero, is_preview,
                             kwh_leitura, kwh_anterior, kwh_mes_inicio,
                             kwh_delta_dia, kwh_acum_mes,
                             hmr_leitura, hmr_anterior, hmr_mes_inicio,
                             hmr_delta_dia, hmr_acum_mes,
                             engine_starts_leitura, engine_starts_anterior, engine_starts_delta,
                             combustivel_delta_dia, combustivel_acum_mes,
                             fluxometro_leitura,
                             oleo_delta_dia, oleo_acum_mes,
                             lavagem_turbina, is_from_import,
                             timestamp_criacao, timestamp_atualizacao)
                            VALUES
                            (@data, @ug, @preview,
                             @kwh_leitura, @kwh_anterior, @kwh_mes_inicio,
                             @kwh_delta_dia, @kwh_acum_mes,
                             @hmr_leitura, @hmr_anterior, @hmr_mes_inicio,
                             @hmr_delta_dia, @hmr_acum_mes,
                             @engine_starts_leitura, @engine_starts_anterior, @engine_starts_delta,
                             @combustivel_delta_dia, @combustivel_acum_mes,
                             @fluxometro_leitura,
                             @oleo_delta_dia, @oleo_acum_mes,
                             @lavagem_turbina, @is_from_import,
                             CURRENT_TIMESTAMP, CURRENT_TIMESTAMP)";

                        // FASE 1: ÓLEO (agora vindo do repositório de reposição)
                        var oilSnapshot = _oilRepo.GetDailyOperationalSnapshotByDate(date);
                        var oilData = oilSnapshot.Rows.Cast<DataRow>()
                            .FirstOrDefault(r => Convert.ToInt32(r["ug_numero"]) == gen.GeneratorNumber);

                        decimal oleoDia = oilData != null ? Convert.ToDecimal(oilData["quantidade_litros"]) : 0m;
                        
                        // Para o acumulado do mês na migração, precisamos somar do início do mês até a data
                        var inicioMes = new DateTime(date.Year, date.Month, 1);
                        var oilAcumDataTable = _oilRepo.GetAggregatedByDateRange(inicioMes, date);
                        decimal oleoAcumMes = oilAcumDataTable.Rows.Cast<DataRow>()
                            .Where(r => Convert.ToInt32(r["ug_numero"]) == gen.GeneratorNumber)
                            .Sum(r => Convert.ToDecimal(r["quantidade_litros"]));

                        _dbManager.ExecuteCommandWithTransaction(sql, transaction,
                            ("@data", date.ToString("yyyy-MM-dd")),
                            ("@ug", gen.GeneratorNumber),
                            ("@preview", 0),  // Dias fechados
                            ("@kwh_leitura", N(kwhAtual)),
                            ("@kwh_anterior", N(kwhAnterior)),
                            ("@kwh_mes_inicio", N(kwhMesBase)),
                            ("@kwh_delta_dia", N(kwhDeltaDia)),
                            ("@kwh_acum_mes", N(kwhAcumMes)),
                            ("@hmr_leitura", N(hmrAtual)),
                            ("@hmr_anterior", N(hmrAnterior)),
                            ("@hmr_mes_inicio", N(hmrMesBase)),
                            ("@hmr_delta_dia", N(hmrDeltaDia)),
                            ("@hmr_acum_mes", N(hmrAcumMes)),
                            ("@engine_starts_leitura", partidasAtual),
                            ("@engine_starts_anterior", partidasAnterior),
                            ("@engine_starts_delta", partidasDelta),
                            ("@combustivel_delta_dia", N(fluxoDelta)),      // Correção: Usar Delta
                            ("@combustivel_acum_mes", N(fluxoDelta)),       // Simplificação na migração
                            ("@fluxometro_leitura", N(fluxoAtual)),        // Leitura correta
                            ("@oleo_delta_dia", N(oleoDia)),
                            ("@oleo_acum_mes", N(oleoAcumMes)),
                            ("@lavagem_turbina", (int)Math.Round(gen.LavagemTurbina ?? 0m)),
                            ("@is_from_import", 0)
                        );
                        
                        // FASE 2: RDO FUEL FLUX
                        decimal sfoc = kwhDeltaDia > 0 ? (fluxoDelta / (kwhDeltaDia / 1000m)) : 0m;
                        var sqlFuel = @"
                            INSERT OR REPLACE INTO rdo_fuel_flux_per_generator
                            (data_operacional, ug_numero, wois_sum_dia, sfoc_dia, fluxometro_leitura_kg,
                             sfoc_acum_mes, combustivel_acum_mes_kg, is_preview, timestamp_atualizacao)
                            VALUES (@date, @ug, @wois, @sfoc, @flux, @sfoc_acum, @comb_acum, 0, CURRENT_TIMESTAMP)";

                        _dbManager.ExecuteCommandWithTransaction(sqlFuel, transaction,
                            ("@date", date.ToString("yyyy-MM-dd")),
                            ("@ug", gen.GeneratorNumber),
                            ("@wois", N(fluxoDelta)),               // Correção: Usar Delta
                            ("@sfoc", N(sfoc)),
                            ("@flux", N(fluxoAtual)),               // Leitura do relógio
                            ("@sfoc_acum", N(sfoc)),
                            ("@comb_acum", N(fluxoDelta))           // Acumulado parcial na migração
                        );
                        
                        // FASE 3: RDO OIL CONSUMPTION
                        decimal nivelCm = oilData != null && oilData["nivel_atual_cm"] != DBNull.Value 
                            ? Convert.ToDecimal(oilData["nivel_atual_cm"]) 
                            : (gen.NivelCarter_CM ?? 0m);

                        decimal relacaoLKw = kwhDeltaDia > 0 ? (oleoDia / (kwhDeltaDia / 1000m)) : 0m;
                        decimal slocKgMwh = kwhDeltaDia > 0 ? ((oleoDia / (kwhDeltaDia / 1000m)) * 1000) : 0m;

                        var deleteSql = @"
                            DELETE FROM rdo_oil_consumption_per_generator
                            WHERE data_operacional = @date AND ug_numero = @ug AND is_preview = 0";
                        _dbManager.ExecuteCommandWithTransaction(deleteSql, transaction,
                            ("@date", date.ToString("yyyy-MM-dd")),
                            ("@ug", gen.GeneratorNumber)
                        );

                        var sqlOil = @"
                            INSERT INTO rdo_oil_consumption_per_generator
                            (data_operacional, ug_numero, nivel_carter_cm, var_carter_cm, consumo_litros_dia, relacao_l_kw,
                             completado_litros, completado_litros_mes, sloc_dia, is_preview, timestamp_atualizacao)
                            VALUES (@date, @ug, @nivel, @var, @consumo, @relacao, @completado, @completadoMes, @sloc, 0, CURRENT_TIMESTAMP)";
                            
                        _dbManager.ExecuteCommandWithTransaction(sqlOil, transaction,
                            ("@date", date.ToString("yyyy-MM-dd")),
                            ("@ug", gen.GeneratorNumber),
                            ("@nivel", N(nivelCm)),
                            ("@var", N(0m)),
                            ("@consumo", N(oleoDia)),
                            ("@relacao", N(relacaoLKw)),
                            ("@completado", N(oleoDia)),
                            ("@completadoMes", N(oleoAcumMes)), 
                            ("@sloc", N(slocKgMwh))
                        );
                    }
                    transaction.Commit();
                }
                catch
                {
                    transaction.Rollback();
                    throw;
                }
            }
        }
        private static object N(decimal? v) => v.HasValue ? (object)(double)v.Value : DBNull.Value;
    }
}
