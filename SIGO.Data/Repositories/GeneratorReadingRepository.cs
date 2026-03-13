using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using SIGO.Core.Models;

namespace SIGO.Data.Repositories
{
    public partial class GeneratorReadingRepository : GenericOperationalRepository
    {
        public GeneratorReadingRepository(DatabaseManager dbManager) 
            : base(dbManager, "GeneratorReadings") { }

        public void SaveReadings(IEnumerable<GeneratorReading> readings)
        {
            var readingList = readings.ToList();
            if (!readingList.Any()) return;

            string sql = @"
                INSERT INTO GeneratorReadings (
                    session_id, generator_number, aee_911_mwh, aee_912_mwh, aee_913_mwh,
                    gen_kwh, gen_kvarh, hmr_1, hmr_2, hmr_3, hmr_4, hmr_5,
                    numero_partidas, fluxometro_kg, consumo_combustivel_s01, separador_lub,
                    nivel_carter_cm, lavagem_turbina, status, descricao_indisponibilidade,
                    previsao_retorno, abastecimento_lub_oil_litros, updated_at
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                ON CONFLICT(session_id, generator_number) DO UPDATE SET
                    aee_911_mwh = excluded.aee_911_mwh,
                    aee_912_mwh = excluded.aee_912_mwh,
                    aee_913_mwh = excluded.aee_913_mwh,
                    gen_kwh = excluded.gen_kwh,
                    gen_kvarh = excluded.gen_kvarh,
                    hmr_1 = excluded.hmr_1,
                    hmr_2 = excluded.hmr_2,
                    hmr_3 = excluded.hmr_3,
                    hmr_4 = excluded.hmr_4,
                    hmr_5 = excluded.hmr_5,
                    numero_partidas = excluded.numero_partidas,
                    fluxometro_kg = excluded.fluxometro_kg,
                    consumo_combustivel_s01 = excluded.consumo_combustivel_s01,
                    separador_lub = excluded.separador_lub,
                    nivel_carter_cm = excluded.nivel_carter_cm,
                    lavagem_turbina = excluded.lavagem_turbina,
                    status = excluded.status,
                    descricao_indisponibilidade = excluded.descricao_indisponibilidade,
                    previsao_retorno = excluded.previsao_retorno,
                    abastecimento_lub_oil_litros = excluded.abastecimento_lub_oil_litros,
                    updated_at = CURRENT_TIMESTAMP";

            _dbManager.Connect();
            using (var transaction = _dbManager.BeginTransaction())
            {
                try
                {
                    foreach (var reading in readingList)
                    {
                        _dbManager.ExecuteCommandWithTransaction(sql, transaction,
                            ("sid", reading.SessionId),
                            ("gn", reading.GeneratorNumber),
                            ("a911", N(reading.AEE_911_MWh)),
                            ("a912", N(reading.AEE_912_MWh)),
                            ("a913", N(reading.AEE_913_MWh)),
                            ("gk",   N(reading.Gen_kWh)),
                            ("gkv",  N(reading.Gen_kVArh)),
                            ("h1",   N(reading.HMR_1)),
                            ("h2",   N(reading.HMR_2)),
                            ("h3",   N(reading.HMR_3)),
                            ("h4",   N(reading.HMR_4)),
                            ("h5",   N(reading.HMR_5)),
                            ("np",   reading.NumeroPartidas ?? (object)DBNull.Value),
                            ("fkg",  N(reading.Fluxometro_KG)),
                            ("cs01", N(reading.ConsumoCombustivel_S01)),
                            ("sl",   N(reading.SeparadorLub)),
                            ("nc",   N(reading.NivelCarter_CM)),
                            ("lt",   N(reading.LavagemTurbina)),
                            ("st",   reading.Status ?? (object)DBNull.Value),
                            ("desc", reading.DescricaoIndisponibilidade ?? (object)DBNull.Value),
                            ("prev", reading.PrevisaoRetorno ?? (object)DBNull.Value),
                            ("lub",  N(reading.AbastecimentoLubOil_Litros)),
                            ("up",   DateTime.Now)
                        );
                    }
                    transaction.Commit();
                    System.Diagnostics.Debug.WriteLine($"[Import][SaveReadings] Saved {readingList.Count} generator readings in transaction.");
                }
                catch (Exception ex)
                {
                    transaction.Rollback();
                    System.Diagnostics.Debug.WriteLine($"[Import][SaveReadings] ROLLBACK due to error: {ex.Message}");
                    throw;
                }
            }
        }

        public void SaveReading(GeneratorReading reading)
        {
            string sql = @"
                INSERT INTO GeneratorReadings (
                    session_id, generator_number, aee_911_mwh, aee_912_mwh, aee_913_mwh,
                    gen_kwh, gen_kvarh, hmr_1, hmr_2, hmr_3, hmr_4, hmr_5,
                    numero_partidas, fluxometro_kg, consumo_combustivel_s01, separador_lub,
                    nivel_carter_cm, lavagem_turbina, status, descricao_indisponibilidade,
                    previsao_retorno, abastecimento_lub_oil_litros, updated_at
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                ON CONFLICT(session_id, generator_number) DO UPDATE SET
                    aee_911_mwh = excluded.aee_911_mwh,
                    aee_912_mwh = excluded.aee_912_mwh,
                    aee_913_mwh = excluded.aee_913_mwh,
                    gen_kwh = excluded.gen_kwh,
                    gen_kvarh = excluded.gen_kvarh,
                    hmr_1 = excluded.hmr_1,
                    hmr_2 = excluded.hmr_2,
                    hmr_3 = excluded.hmr_3,
                    hmr_4 = excluded.hmr_4,
                    hmr_5 = excluded.hmr_5,
                    numero_partidas = excluded.numero_partidas,
                    fluxometro_kg = excluded.fluxometro_kg,
                    consumo_combustivel_s01 = excluded.consumo_combustivel_s01,
                    separador_lub = excluded.separador_lub,
                    nivel_carter_cm = excluded.nivel_carter_cm,
                    lavagem_turbina = excluded.lavagem_turbina,
                    status = excluded.status,
                    descricao_indisponibilidade = excluded.descricao_indisponibilidade,
                    previsao_retorno = excluded.previsao_retorno,
                    abastecimento_lub_oil_litros = excluded.abastecimento_lub_oil_litros,
                    updated_at = CURRENT_TIMESTAMP";

            _dbManager.ExecuteCommand(sql,
                ("sid", reading.SessionId),
                ("gn", reading.GeneratorNumber),
                ("a911", N(reading.AEE_911_MWh)),
                ("a912", N(reading.AEE_912_MWh)),
                ("a913", N(reading.AEE_913_MWh)),
                ("gk",   N(reading.Gen_kWh)),
                ("gkv",  N(reading.Gen_kVArh)),
                ("h1",   N(reading.HMR_1)),
                ("h2",   N(reading.HMR_2)),
                ("h3",   N(reading.HMR_3)),
                ("h4",   N(reading.HMR_4)),
                ("h5",   N(reading.HMR_5)),
                ("np",   reading.NumeroPartidas ?? (object)DBNull.Value),
                ("fkg",  N(reading.Fluxometro_KG)),
                ("cs01", N(reading.ConsumoCombustivel_S01)),
                ("sl",   N(reading.SeparadorLub)),
                ("nc",   N(reading.NivelCarter_CM)),
                ("lt",   N(reading.LavagemTurbina)),
                ("st",   reading.Status ?? (object)DBNull.Value),
                ("desc", reading.DescricaoIndisponibilidade ?? (object)DBNull.Value),
                ("prev", reading.PrevisaoRetorno ?? (object)DBNull.Value),
                ("lub",  N(reading.AbastecimentoLubOil_Litros)),
                ("up",   DateTime.Now)
            );
            System.Diagnostics.Debug.WriteLine($"[Import][SaveGeneratorReading] sessionId={reading.SessionId} generator={reading.GeneratorNumber} gen_kwh={reading.Gen_kWh}");
        }

        public List<GeneratorReading> GetReadingsForSession(int sessionId)
        {
            string sql = "SELECT * FROM GeneratorReadings WHERE session_id = ? ORDER BY generator_number";
            DataTable dt = _dbManager.ExecuteQuery(sql, ("sid", sessionId));

            return dt.Rows.Cast<DataRow>().Select(MapToGeneratorReading).ToList();
        }

        private GeneratorReading MapToGeneratorReading(DataRow row)
        {
            return new GeneratorReading
            {
                Id = Convert.ToInt32(row["id"]),
                SessionId = Convert.ToInt32(row["session_id"]),
                GeneratorNumber = Convert.ToInt32(row["generator_number"]),
                AEE_911_MWh = row["aee_911_mwh"] != DBNull.Value ? Convert.ToDecimal(row["aee_911_mwh"]) : null,
                AEE_912_MWh = row["aee_912_mwh"] != DBNull.Value ? Convert.ToDecimal(row["aee_912_mwh"]) : null,
                AEE_913_MWh = row["aee_913_mwh"] != DBNull.Value ? Convert.ToDecimal(row["aee_913_mwh"]) : null,
                Gen_kWh = row["gen_kwh"] != DBNull.Value ? Convert.ToDecimal(row["gen_kwh"]) : null,
                Gen_kVArh = row["gen_kvarh"] != DBNull.Value ? Convert.ToDecimal(row["gen_kvarh"]) : null,
                HMR_1 = row["hmr_1"] != DBNull.Value ? Convert.ToDecimal(row["hmr_1"]) : null,
                HMR_2 = row["hmr_2"] != DBNull.Value ? Convert.ToDecimal(row["hmr_2"]) : null,
                HMR_3 = row["hmr_3"] != DBNull.Value ? Convert.ToDecimal(row["hmr_3"]) : null,
                HMR_4 = row["hmr_4"] != DBNull.Value ? Convert.ToDecimal(row["hmr_4"]) : null,
                HMR_5 = row["hmr_5"] != DBNull.Value ? Convert.ToDecimal(row["hmr_5"]) : null,
                NumeroPartidas = row["numero_partidas"] != DBNull.Value ? Convert.ToInt32(row["numero_partidas"]) : null,
                Fluxometro_KG = row["fluxometro_kg"] != DBNull.Value ? Convert.ToDecimal(row["fluxometro_kg"]) : null,
                ConsumoCombustivel_S01 = row["consumo_combustivel_s01"] != DBNull.Value ? Convert.ToDecimal(row["consumo_combustivel_s01"]) : null,
                SeparadorLub = row["separador_lub"] != DBNull.Value ? Convert.ToDecimal(row["separador_lub"]) : null,
                NivelCarter_CM = row["nivel_carter_cm"] != DBNull.Value ? Convert.ToDecimal(row["nivel_carter_cm"]) : null,
                LavagemTurbina = row["lavagem_turbina"] != DBNull.Value ? Convert.ToDecimal(row["lavagem_turbina"]) : null,
                Status = row["status"]?.ToString() ?? string.Empty,
                DescricaoIndisponibilidade = row["descricao_indisponibilidade"]?.ToString() ?? string.Empty,
                PrevisaoRetorno = row["previsao_retorno"]?.ToString() ?? string.Empty,
                AbastecimentoLubOil_Litros = row["abastecimento_lub_oil_litros"] != DBNull.Value ? Convert.ToDecimal(row["abastecimento_lub_oil_litros"]) : null,
                CreatedAt = Convert.ToDateTime(row["created_at"]),
                UpdatedAt = row["updated_at"] != DBNull.Value ? Convert.ToDateTime(row["updated_at"]) : null
            };
        }

        public decimal GetMonthlyAccumulatedGeneration(int generatorNumber, DateTime referenceDate)
        {
            try
            {
                // Soma a geração (gen_kwh) de todas as sessões do mês/ano da data de referência, até a data atual
                // Dividimos por 100 porque o valor no banco parece estar escalado (como visto no PopulateEnergySection)
                string sql = @"
                    SELECT SUM(gr.gen_kwh)
                    FROM GeneratorReadings gr
                    INNER JOIN MidnightReadingSessions s ON gr.session_id = s.id
                    WHERE gr.generator_number = ? 
                      AND strftime('%Y', s.reading_date) = ?
                      AND strftime('%m', s.reading_date) = ?
                      AND date(s.reading_date) <= date(?)";

                var result = _dbManager.ExecuteScalar(sql, 
                    ("gn", generatorNumber),
                    ("year", referenceDate.ToString("yyyy")),
                    ("month", referenceDate.ToString("MM")),
                    ("date", referenceDate.ToString("yyyy-MM-dd")));

                if (result != null && result != DBNull.Value)
                {
                    return Convert.ToDecimal(result);
                }
                return 0;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error calculating monthly generation: {ex.Message}");
                return 0;
            }
        }

        public decimal GetMonthlyAccumulatedHours(int generatorNumber, DateTime referenceDate)
        {
            try
            {
                // Para horas acumuladas, pegamos a diferença entre o HMR atual e o HMR do último registro do mês anterior
                // Se não houver mês anterior, pegamos o primeiro registro deste mês como base (aproximação) ou 0
                
                // 1. Pegar HMR atual (da data de referência)
                string sqlCurrent = @"
                    SELECT gr.hmr_1
                    FROM GeneratorReadings gr
                    INNER JOIN MidnightReadingSessions s ON gr.session_id = s.id
                    WHERE gr.generator_number = ? 
                      AND date(s.reading_date) = date(?)";
                
                var currentHmrObj = _dbManager.ExecuteScalar(sqlCurrent, 
                    ("gn", generatorNumber), 
                    ("date", referenceDate.ToString("yyyy-MM-dd")));

                if (currentHmrObj == null || currentHmrObj == DBNull.Value) return 0;
                decimal currentHmr = Convert.ToDecimal(currentHmrObj);

                // 2. Pegar HMR do último dia do mês anterior
                var firstDayOfMonth = new DateTime(referenceDate.Year, referenceDate.Month, 1);
                var lastDayPrevMonth = firstDayOfMonth.AddDays(-1);

                // Busca o HMR mais próximo (max date) do mês anterior ou início deste mês
                // Melhor estratégia: Pegar o MENOR HMR registrado neste mês para este gerador
                string sqlStartOfMonth = @"
                    SELECT MIN(gr.hmr_1)
                    FROM GeneratorReadings gr
                    INNER JOIN MidnightReadingSessions s ON gr.session_id = s.id
                    WHERE gr.generator_number = ? 
                      AND strftime('%Y', s.reading_date) = ?
                      AND strftime('%m', s.reading_date) = ?";

                var startHmrObj = _dbManager.ExecuteScalar(sqlStartOfMonth,
                    ("gn", generatorNumber),
                    ("year", referenceDate.ToString("yyyy")),
                    ("month", referenceDate.ToString("MM")));

                if (startHmrObj != null && startHmrObj != DBNull.Value)
                {
                    decimal startHmr = Convert.ToDecimal(startHmrObj);
                    // A diferença entre o atual e o menor do mês dá as horas rodadas NO MÊS
                    // Nota: Isso assume que o menor HMR foi no dia 1 ou na primeira leitura. 
                    // Se o gerador rodou no dia 1 antes da leitura, essas horas seriam perdidas com essa lógica simples,
                    // mas é melhor do que tentar buscar mês anterior que pode não existir.
                    // Para maior precisão, deveríamos buscar o HMR do último dia do mês anterior. Vamos tentar isso.
                    
                    /* Lógica Refinada: Buscar último HMR do mês anterior */
                     string sqlLastMonth = @"
                        SELECT gr.hmr_1
                        FROM GeneratorReadings gr
                        INNER JOIN MidnightReadingSessions s ON gr.session_id = s.id
                        WHERE gr.generator_number = ? 
                          AND s.reading_date < ?
                        ORDER BY s.reading_date DESC
                        LIMIT 1";
                        
                     var lastMonthHmrObj = _dbManager.ExecuteScalar(sqlLastMonth,
                        ("gn", generatorNumber),
                        ("date", firstDayOfMonth.ToString("yyyy-MM-dd")));

                     if (lastMonthHmrObj != null && lastMonthHmrObj != DBNull.Value)
                     {
                         // Se temos leitura do mês anterior, usamos ela como base
                         return currentHmr - Convert.ToDecimal(lastMonthHmrObj);
                     }
                     
                     // Se não temos histórico, assumimos a diferença dentro do próprio mês (startHmr é o min do mês)
                     // Se hoje é dia 1, retorna 0 (ou 24 se rodou o dia todo? HMR é snapshot).
                     return currentHmr - startHmr;
                }

                return 0;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error calculating monthly hours: {ex.Message}");
                return 0;
            }
        }
        public GeneratorReading? GetReadingByDate(int generatorNumber, DateTime date)
        {
            string sql = @"
                SELECT gr.*
                FROM GeneratorReadings gr
                INNER JOIN MidnightReadingSessions s ON gr.session_id = s.id
                WHERE gr.generator_number = ? 
                  AND date(s.reading_date) = date(?)";

            var dt = _dbManager.ExecuteQuery(sql, 
                ("gn", generatorNumber), 
                ("date", date.ToString("yyyy-MM-dd")));

            if (dt.Rows.Count > 0)
            {
                return MapToGeneratorReading(dt.Rows[0]);
            }
            return null;
        }

        public GeneratorReading? GetLastMonthEndReading(int generatorNumber, DateTime referenceDate)
        {
            // First day of current month
            var firstDayOfCurrentMonth = new DateTime(referenceDate.Year, referenceDate.Month, 1);
            // Search for the last reading strictly before the first day of current month
            // This effectively finds the reading closest to the end of the previous month
            string sql = @"
                SELECT gr.*
                FROM GeneratorReadings gr
                INNER JOIN MidnightReadingSessions s ON gr.session_id = s.id
                WHERE gr.generator_number = ? 
                  AND date(s.reading_date) < date(?)
                ORDER BY s.reading_date DESC
                LIMIT 1";

            var dt = _dbManager.ExecuteQuery(sql, 
                ("gn", generatorNumber), 
                ("date", firstDayOfCurrentMonth.ToString("yyyy-MM-dd")));

            if (dt.Rows.Count > 0)
            {
                return MapToGeneratorReading(dt.Rows[0]);
            }
            return null;
        }
        private static object N(decimal? v) => v.HasValue ? (object)(double)v.Value : DBNull.Value;
    }
}
