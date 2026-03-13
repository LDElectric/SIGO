using System;
using System.Collections.Generic;
using System.Data;
using SIGO.Core.Models;

namespace SIGO.Data.Repositories
{
    public class GeneratorHistoryRepository : GenericOperationalRepository
    {
        public GeneratorHistoryRepository(DatabaseManager dbManager) 
            : base(dbManager, "UG01_HourlyLog") { } // Nome base, será alterado dinamicamente

        public void SaveHourlyData(int generatorNumber, DateTime date, int hour, 
            double? kwh, double? kvarh, double? s01,
            double? h1, double? h2, double? h3, double? h4, double? h5,
            int? partidas, double? fluxKg, double? nivelCarter, double? lavagem,
            string? status, string? desc, string? retorno, double? lub)
        {
            string tableName = $"UG{generatorNumber:D2}_HourlyLog";
            string sql = $@"
                INSERT INTO {tableName} (
                    operational_date, hour, gen_kwh, gen_kvarh, consumo_s01,
                    hmr_1, hmr_2, hmr_3, hmr_4, hmr_5,
                    numero_partidas, fluxometro_kg, nivel_carter_cm, lavagem_turbina,
                    status, descricao_indisponibilidade, previsao_retorno, abastecimento_lub_oil
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                ON CONFLICT(operational_date, hour) DO UPDATE SET
                    gen_kwh = excluded.gen_kwh,
                    gen_kvarh = excluded.gen_kvarh,
                    consumo_s01 = excluded.consumo_s01,
                    hmr_1 = excluded.hmr_1, hmr_2 = excluded.hmr_2, hmr_3 = excluded.hmr_3,
                    hmr_4 = excluded.hmr_4, hmr_5 = excluded.hmr_5,
                    numero_partidas = excluded.numero_partidas,
                    fluxometro_kg = excluded.fluxometro_kg,
                    nivel_carter_cm = excluded.nivel_carter_cm,
                    lavagem_turbina = excluded.lavagem_turbina,
                    status = excluded.status,
                    descricao_indisponibilidade = excluded.descricao_indisponibilidade,
                    previsao_retorno = excluded.previsao_retorno,
                    abastecimento_lub_oil = excluded.abastecimento_lub_oil";

            _dbManager.ExecuteCommand(sql,
                ("d", date.ToString("yyyy-MM-dd")),
                ("h", hour),
                ("kwh", (object?)kwh ?? DBNull.Value),
                ("kv", (object?)kvarh ?? DBNull.Value),
                ("s01", (object?)s01 ?? DBNull.Value),
                ("h1", (object?)h1 ?? DBNull.Value),
                ("h2", (object?)h2 ?? DBNull.Value),
                ("h3", (object?)h3 ?? DBNull.Value),
                ("h4", (object?)h4 ?? DBNull.Value),
                ("h5", (object?)h5 ?? DBNull.Value),
                ("pt", (object?)partidas ?? DBNull.Value),
                ("fkg", (object?)fluxKg ?? DBNull.Value),
                ("nc", (object?)nivelCarter ?? DBNull.Value),
                ("lv", (object?)lavagem ?? DBNull.Value),
                ("st", (object?)status ?? DBNull.Value),
                ("desc", (object?)desc ?? DBNull.Value),
                ("ret", (object?)retorno ?? DBNull.Value),
                ("lub", (object?)lub ?? DBNull.Value));
        }

        public DataTable GetHourlyHistory(int generatorNumber, DateTime date)
        {
            string tableName = $"UG{generatorNumber:D2}_HourlyLog";
            string sql = $"SELECT * FROM {tableName} WHERE operational_date = ? ORDER BY hour";
            return _dbManager.ExecuteQuery(sql, ("d", date.ToString("yyyy-MM-dd")));
        }

        public void SaveUtilityHourlyData(DateTime date, int hour, string tagName, 
            double? active, double? activeAcc, double? reactive, double? reactiveAcc)
        {
            string sql = @"
                INSERT INTO Utility_HourlyLog (
                    operational_date, hour, tag_name, active_value, active_accumulated, 
                    reactive_value, reactive_accumulated
                ) VALUES (?, ?, ?, ?, ?, ?, ?)
                ON CONFLICT(operational_date, hour, tag_name) DO UPDATE SET
                    active_value = excluded.active_value,
                    active_accumulated = excluded.active_accumulated,
                    reactive_value = excluded.reactive_value,
                    reactive_accumulated = excluded.reactive_accumulated";

            _dbManager.ExecuteCommand(sql,
                ("d", date.ToString("yyyy-MM-dd")),
                ("h", hour),
                ("tag", tagName),
                ("act", (object?)active ?? DBNull.Value),
                ("actAcc", (object?)activeAcc ?? DBNull.Value),
                ("react", (object?)reactive ?? DBNull.Value),
                ("reactAcc", (object?)reactiveAcc ?? DBNull.Value));
        }
    }
}
