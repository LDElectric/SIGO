using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;

namespace SIGO.Data.Repositories
{
    /// <summary>
    /// Repositório para gerenciar configurações operacionais da usina
    /// </summary>
    public class OperationalSettingsRepository
    {
        private readonly DatabaseManager _dbManager;

        public OperationalSettingsRepository(DatabaseManager dbManager)
        {
            _dbManager = dbManager;
        }

        // Métodos para obter configurações
        public double GetNivelMaxCarterCm()
        {
            return GetDecimalSetting("nivel_max_carter_cm", 18.0);
        }

        public double GetNivelMinCarterCm()
        {
            return GetDecimalSetting("nivel_min_carter_cm", 15.0);
        }

        public double GetFatorCmParaLitrosLO()
        {
            return GetDecimalSetting("fator_cm_para_litros_lo", 66.0);
        }

        public double GetDensidadeLFOKgDm3()
        {
            return GetDecimalSetting("densidade_lfo_kg_dm3", 0.85);
        }

        public double GetDensidadeHFOKgDm3()
        {
            return GetDecimalSetting("densidade_hfo_kg_dm3", 0.96);
        }

        public double GetDensidadeLubrificanteKgDm3()
        {
            return GetDecimalSetting("densidade_lubrificante_kg_dm3", 0.90);
        }

        public double GetDensidadeBorraKgDm3()
        {
            return GetDecimalSetting("densidade_borra_kg_dm3", 0.98);
        }

        // Lastros dos tanques HFO
        public double GetLastroHFOTanque1M3()
        {
            return GetDecimalSetting("lastro_hfo_tanque_1_m3", 250.0);
        }

        public double GetLastroHFOTanque2M3()
        {
            return GetDecimalSetting("lastro_hfo_tanque_2_m3", 250.0);
        }

        public double GetLastroHFOTanqueInterM3()
        {
            return GetDecimalSetting("lastro_hfo_tanque_inter_m3", 40.0);
        }

        public double GetLastroHFOTanqueDiarioM3()
        {
            return GetDecimalSetting("lastro_hfo_tanque_diario_m3", 60.0);
        }

        public double GetLastroTanqueLFOM3()
        {
            return GetDecimalSetting("lastro_tanque_lfo_m3", 25.0);
        }

        // Métodos para atualizar configurações
        public void SetNivelMaxCarterCm(double valor)
        {
            SetDecimalSetting("nivel_max_carter_cm", valor, "Nível máximo operacional do carter");
        }

        public void SetNivelMinCarterCm(double valor)
        {
            SetDecimalSetting("nivel_min_carter_cm", valor, "Nível mínimo operacional do carter");
        }

        public void SetFatorCmParaLitrosLO(double valor)
        {
            SetDecimalSetting("fator_cm_para_litros_lo", valor, "Fator de conversão cm → litros para óleo lubrificante");
        }

        public void SetDensidadeLFOKgDm3(double valor)
        {
            SetDecimalSetting("densidade_lfo_kg_dm3", valor, "Densidade do LFO/Diesel em kg/dm³");
        }

        public void SetDensidadeHFOKgDm3(double valor)
        {
            SetDecimalSetting("densidade_hfo_kg_dm3", valor, "Densidade do HFO em kg/dm3");
        }

        public void SetDensidadeLubrificanteKgDm3(double valor)
        {
            SetDecimalSetting("densidade_lubrificante_kg_dm3", valor, "Densidade do oleo lubrificante em kg/dm3");
        }

        public void SetDensidadeBorraKgDm3(double valor)
        {
            SetDecimalSetting("densidade_borra_kg_dm3", valor, "Densidade da borra em kg/dm3");
        }

        public void SetLastroHFOTanque1M3(double valor)
        {
            SetDecimalSetting("lastro_hfo_tanque_1_m3", valor, "Lastro do HFO Tanque 1");
        }

        public void SetLastroHFOTanque2M3(double valor)
        {
            SetDecimalSetting("lastro_hfo_tanque_2_m3", valor, "Lastro do HFO Tanque 2");
        }

        public void SetLastroHFOTanqueInterM3(double valor)
        {
            SetDecimalSetting("lastro_hfo_tanque_inter_m3", valor, "Lastro do HFO Tanque Intermediário");
        }

        public void SetLastroHFOTanqueDiarioM3(double valor)
        {
            SetDecimalSetting("lastro_hfo_tanque_diario_m3", valor, "Lastro do HFO Tanque Diário");
        }

        public void SetLastroTanqueLFOM3(double valor)
        {
            SetDecimalSetting("lastro_tanque_lfo_m3", valor, "Lastro do tanque de LFO/Diesel");
        }

        // === MÉTODOS PARA SFOC (Specific Fuel Oil Consumption) ===
        
        public double GetSfocLimitPadrao()
        {
            return GetDecimalSetting("sfoc_limit_padrao_kg_mwh", 300.0);
        }

        public double GetSfocLimitAcumuladoPadrao()
        {
            return GetDecimalSetting("sfoc_limit_acumulado_padrao_kg_mwh", 220.0);
        }

        public void SetSfocLimitPadrao(double valor)
        {
            SetDecimalSetting("sfoc_limit_padrao_kg_mwh", valor, "Limite padrão SFOC para todas as UGs (kg/MWh)");
        }

        public void SetSfocLimitAcumuladoPadrao(double valor)
        {
            SetDecimalSetting("sfoc_limit_acumulado_padrao_kg_mwh", valor, "Limite padrão SFOC acumulado para todas as UGs (kg/MWh)");
        }

        // --- Novas Configurações Globais SADO v2.0 ---

        public double GetPotenciaNominalGlobal()
        {
            return GetDecimalSetting("PotenciaNominalGlobal", 8430.0);
        }

        public void SetPotenciaNominalGlobal(double valor)
        {
            SetDecimalSetting("PotenciaNominalGlobal", valor, "Potência Nominal das UGs (kW por UG)");
        }

        public double GetConsumoIdealGlobal()
        {
            // Compatibilidade: historicamente parte do sistema salvou em chave legacy.
            var valorCanonico = GetDecimalSetting("ConsumoIdealGlobal", double.NaN);
            if (!double.IsNaN(valorCanonico))
                return valorCanonico;

            return GetDecimalSetting("consumo_ideal_global_kgh", 1700.0);
        }

        public void SetConsumoIdealGlobal(double valor)
        {
            SetDecimalSetting("ConsumoIdealGlobal", valor, "Consumo Idel das UGs (kg/h por UG)");
            // Mantem chave legacy sincronizada para retrocompatibilidade.
            SetDecimalSetting("consumo_ideal_global_kgh", valor, "Consumo Idel das UGs (kg/h por UG)");
        }

        /// <summary>
        /// Obtém limite SFOC específico de um motor
        /// Se não configurado, retorna o limite padrão
        /// </summary>
        public double GetSfocLimitByEngine(int engineId)
        {
            var chave = $"sfoc_limit_engine_{engineId}_kg_mwh";
            var sql = "SELECT valor FROM app_settings WHERE chave = @chave";
            var result = _dbManager.ExecuteScalar(sql, ("@chave", chave));

            if (result != null && double.TryParse(result.ToString(), out double valor))
            {
                return valor;
            }

            // Se não houver valor específico, retorna o padrão
            return GetSfocLimitPadrao();
        }

        /// <summary>
        /// Define limite SFOC específico de um motor
        /// </summary>
        public void SetSfocLimitByEngine(int engineId, double valor)
        {
            var chave = $"sfoc_limit_engine_{engineId}_kg_mwh";
            SetDecimalSetting(chave, valor, $"Limite SFOC para UG {engineId} (kg/MWh)");
        }

        /// <summary>
        /// Obtém todos os limites SFOC configurados (padrão + específicos de motores)
        /// </summary>
        public Dictionary<int, double> GetAllSfocLimits()
        {
            var limits = new Dictionary<int, double>();
            double defaultLimit = GetSfocLimitPadrao();

            // Preencher com limite padrão para todos os 20 motores
            for (int i = 1; i <= 20; i++)
            {
                limits[i] = GetSfocLimitByEngine(i);
            }

            return limits;
        }

        // Métodos auxiliares privados
        private double GetDecimalSetting(string chave, double valorPadrao)
        {
            var sql = "SELECT valor FROM app_settings WHERE chave = @chave";
            var result = _dbManager.ExecuteScalar(sql, ("@chave", chave));

            if (result != null)
            {
                var raw = result.ToString() ?? string.Empty;

                if (double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out double valorInvariant))
                {
                    return valorInvariant;
                }

                if (double.TryParse(raw, NumberStyles.Any, CultureInfo.CurrentCulture, out double valorCurrent))
                {
                    return valorCurrent;
                }

                // Fallback adicional para strings legadas com separadores mistos.
                var normalized = raw.Replace(".", string.Empty).Replace(',', '.');
                if (double.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out double valorNormalized))
                {
                    return valorNormalized;
                }
            }

            return valorPadrao;
        }

        private void SetDecimalSetting(string chave, double valor, string descricao)
        {
            var sql = @"
                INSERT OR REPLACE INTO app_settings (chave, valor, tipo, descricao, updated_at)
                VALUES (@chave, @valor, 'decimal', @descricao, @updated_at)";

            _dbManager.ExecuteCommand(sql,
                ("@chave", chave),
                ("@valor", valor.ToString("F2", CultureInfo.InvariantCulture)),
                ("@descricao", descricao),
                ("@updated_at", DateTime.Now));
        }
    }
}
