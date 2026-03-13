using System;
using System.Collections.Generic;
using System.Data;
using SIGO.Data;

namespace SIGO.UI.Services
{
    public class SafetyService
    {
        private readonly DatabaseManager _db;

        public SafetyService(DatabaseManager db)
        {
            _db = db;
        }

        /// <summary>
        /// Obtém o estado atual de todos os contadores mestres para o placar.
        /// </summary>
        public Dictionary<string, int> GetCurrentCounters()
        {
            var counters = new Dictionary<string, int>
            {
                { "seg_dias_amb", 0 },
                { "seg_acid_sem", 0 },
                { "seg_dias_com", 0 },
                { "seg_acid_com", 0 }
            };

            try
            {
                var dt = _db.ExecuteQuery("SELECT counter_key, current_value FROM safety_master_counters");
                foreach (DataRow row in dt.Rows)
                {
                    var key = row["counter_key"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(key) && counters.ContainsKey(key))
                    {
                        counters[key] = Convert.ToInt32(row["current_value"]);
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Erro ao obter contadores de segurança: {ex.Message}");
            }

            return counters;
        }

        /// <summary>
        /// Atualiza um contador mestre (Set).
        /// </summary>
        public void UpdateCounter(string key, int newValue)
        {
            _db.ExecuteCommand(
                "UPDATE safety_master_counters SET current_value = @val, last_reset_date = @date WHERE counter_key = @key",
                ("@val", newValue),
                ("@date", DateTime.Now.ToString("yyyy-MM-dd")),
                ("@key", key));
        }

        /// <summary>
        /// Incrementa em 1 dia todos os contadores do tipo 'dias'.
        /// Chamado no fechamento do dia.
        /// </summary>
        public void IncrementDays()
        {
            _db.ExecuteCommand(@"
                UPDATE safety_master_counters 
                SET current_value = current_value + 1 
                WHERE counter_key IN ('seg_dias_amb', 'seg_dias_com')");
        }

        /// <summary>
        /// Reseta um contador para zero (ex: ocorreu um acidente).
        /// </summary>
        public void ResetCounter(string key)
        {
            UpdateCounter(key, 0);
        }

        /// <summary>
        /// Persiste o estado atual dos contadores como histórico para uma data específica.
        /// </summary>
        public void PersistDailySnapshot(DateTime operationalDate)
        {
            var current = GetCurrentCounters();
            _db.ExecuteCommand(@"
                INSERT OR REPLACE INTO seguranca_operacional 
                (data_operacional, seg_dias_amb, seg_dias_com, seg_acid_sem, seg_acid_com, updated_at)
                VALUES (@date, @amb, @com, @sem, @acid_com, CURRENT_TIMESTAMP)",
                ("@date", operationalDate.Date.ToString("yyyy-MM-dd")),
                ("@amb", current["seg_dias_amb"]),
                ("@com", current["seg_dias_com"]),
                ("@sem", current["seg_acid_sem"]),
                ("@acid_com", current["seg_acid_com"]));
        }
    }
}
