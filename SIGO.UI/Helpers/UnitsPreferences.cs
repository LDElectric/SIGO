using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Diagnostics;

namespace SIGO.UI.Helpers
{
    /// <summary>
    /// Gerencia preferências de unidades de medida entre sessões
    /// Permite alternância entre MW/kW e outros pares de unidades
    /// </summary>
    public class UnitsPreferences
    {
        private static readonly Encoding Utf8BomEncoding = new UTF8Encoding(true);

        public enum EnergyUnit { MW, kW }
        public enum FuelConsumptionUnit { kgMW, gkW }

        private static readonly string PreferencesFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SIGO",
            "units_preferences.json"
        );

        /// <summary>
        /// Unidade de energia (Energia Ativa, MWh, etc): MW ou kW
        /// Padrão: MW (conforme especificado)
        /// </summary>
        public EnergyUnit EnergyUnitPreference { get; set; } = EnergyUnit.MW;

        /// <summary>
        /// Unidade de consumo de combustível: kg/MW ou g/kW
        /// Padrão: kg/MW
        /// </summary>
        public FuelConsumptionUnit FuelUnitPreference { get; set; } = FuelConsumptionUnit.kgMW;

        /// <summary>
        /// Carrega preferências do arquivo. Retorna instância padrão se arquivo não existir.
        /// </summary>
        public static UnitsPreferences Load()
        {
            try
            {
                Debug.WriteLine($"[UnitsPreferences] Tentando carregar de: {PreferencesFilePath}");
                if (File.Exists(PreferencesFilePath))
                {
                    string json = File.ReadAllText(PreferencesFilePath);
                    Debug.WriteLine($"[UnitsPreferences] JSON lido: {json}");
                    var prefs = JsonSerializer.Deserialize<UnitsPreferences>(json);
                    if (prefs != null)
                    {
                        Debug.WriteLine($"[UnitsPreferences] Carregado: EnergyUnit={prefs.EnergyUnitPreference}, FuelUnit={prefs.FuelUnitPreference}");
                        return prefs;
                    }
                }
                else
                {
                    Debug.WriteLine($"[UnitsPreferences] Arquivo não existe, usando valores padrão");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[UnitsPreferences] Erro ao carregar: {ex.Message}");
            }

            return new UnitsPreferences();
        }

        /// <summary>
        /// Salva preferências no arquivo
        /// </summary>
        public void Save()
        {
            try
            {
                string? directory = Path.GetDirectoryName(PreferencesFilePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
                Debug.WriteLine($"[UnitsPreferences] Salvando: {json}");
                File.WriteAllText(PreferencesFilePath, json, Utf8BomEncoding);
                Debug.WriteLine($"[UnitsPreferences] Salvo em: {PreferencesFilePath}");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[UnitsPreferences] Erro ao salvar: {ex.Message}");
            }
        }

        /// <summary>
        /// Converte valor de MW para kW (multiplica por 1000)
        /// </summary>
        public static double ConvertMWtoKW(double valueMW)
        {
            return valueMW * 1000;
        }

        /// <summary>
        /// Converte valor de kW para MW (divide por 1000)
        /// </summary>
        public static double ConvertKWtoMW(double valueKW)
        {
            return valueKW / 1000;
        }

        /// <summary>
        /// Converte valor de kg/MW para g/kW (divide por 1000)
        /// 1 kg/MW = 1000 g / (1000 kW) = 1 g/kW
        /// Portanto: 1 kg/MW = 1 g/kW (proporcionalmente igual)
        /// Mas a conversão literal é: valor em kg/MW * (1000 g/kg) / (1000 kW/MW) = valor em g/kW
        /// </summary>
        public static double ConvertKgMWtoGkW(double valueKgMW)
        {
            // 1 kg/MW = (1000 g)/(1000 kW) = 1 g/kW numericamente
            // Mas temos que pensar em SFOC real: se é 1 kg/MW, é 1 g/kW
            // Fórmula correta: 1 kg/MW × (1000 g/kg) ÷ (1000 kW/MW) = 1 g/kW
            // Simplificando: valor permanece igual numericamente
            return valueKgMW;
        }

        /// <summary>
        /// Converte valor de g/kW para kg/MW
        /// Operação inversa
        /// </summary>
        public static double ConvertGkWtoKgMW(double valueGkW)
        {
            // Inversa da conversão anterior
            return valueGkW;
        }

        /// <summary>
        /// Retorna o rótulo de unidade para Energia baseado na preferência
        /// </summary>
        public string GetEnergyUnitLabel()
        {
            return EnergyUnitPreference == EnergyUnit.MW ? "MWh" : "kWh";
        }

        /// <summary>
        /// Retorna o rótulo de unidade para Combustível baseado na preferência
        /// </summary>
        public string GetFuelUnitLabel()
        {
            return FuelUnitPreference == FuelConsumptionUnit.kgMW ? "kg/MW" : "g/kW";
        }

        /// <summary>
        /// Converte valor de energia para unidade selecionada
        /// Assume que o valor do banco é sempre em MWh
        /// </summary>
        public double ConvertEnergyValue(double? valueMWh)
        {
            if (valueMWh == null) return 0;

            return EnergyUnitPreference == EnergyUnit.MW
                ? valueMWh.Value
                : ConvertMWtoKW(valueMWh.Value);
        }

        /// <summary>
        /// Converte valor de combustível para unidade selecionada
        /// Assume que o valor do banco é sempre em kg/MW
        /// </summary>
        public double ConvertFuelValue(double? valueKgMW)
        {
            if (valueKgMW == null) return 0;

            return FuelUnitPreference == FuelConsumptionUnit.kgMW
                ? valueKgMW.Value
                : ConvertKgMWtoGkW(valueKgMW.Value);
        }
    }
}
