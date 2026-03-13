using System;
using System.Globalization;
using System.Windows.Data;

namespace SIGO.UI.Converters
{
    /// <summary>
    /// Remove zeros desnecessários de um número formatado
    /// Exemplo: "1.234,50" → "1.234,5", "1.234,00" → "1.234"
    /// </summary>
    public static class NumberFormatHelper
    {
        public static string TrimTrailingZeros(string formatted)
        {
            if (string.IsNullOrEmpty(formatted))
                return formatted;

            // Detectar separador decimal (vírgula ou ponto)
            char decimalSep = formatted.Contains(",") ? ',' : '.';
            
            if (formatted.Contains(decimalSep.ToString()))
            {
                // Remover zeros finais após o decimal
                formatted = formatted.TrimEnd('0');
                // Se terminou em separador, remover também ele
                formatted = formatted.TrimEnd(decimalSep);
            }
            
            return formatted;
        }
    }

    /// <summary>
    /// Converte valores de energia de acordo com a unidade selecionada (MW ou kW)
    /// Retorna com máximo 1 casa decimal, sem zeros desnecessários
    /// </summary>
    public class EnergyUnitConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value == null || !(value is double doubleValue))
                return "0";

            // Obter preferências de unidades
            var unitsPrefs = SIGO.UI.Helpers.UnitsPreferences.Load();
            
            // Converter para unidade selecionada
            double convertedValue = unitsPrefs.ConvertEnergyValue(doubleValue);

            // Formatar com máximo 1 casa decimal e limpar zeros
            string formatted = convertedValue.ToString("F1", culture);
            return NumberFormatHelper.TrimTrailingZeros(formatted);
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotImplementedException("Conversão reversa não suportada");
        }
    }

    /// <summary>
    /// Converte valores de combustível de acordo com a unidade selecionada (kg/MW ou g/kW)
    /// Retorna com máximo 1 casa decimal, sem zeros desnecessários
    /// </summary>
    public class FuelUnitConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value == null || !(value is double doubleValue))
                return "0";

            // Obter preferências de unidades
            var unitsPrefs = SIGO.UI.Helpers.UnitsPreferences.Load();

            // Converter para unidade selecionada
            double convertedValue = unitsPrefs.ConvertFuelValue(doubleValue);

            // Formatar com máximo 1 casa decimal e limpar zeros
            string formatted = convertedValue.ToString("F1", culture);
            return NumberFormatHelper.TrimTrailingZeros(formatted);
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotImplementedException("Conversão reversa não suportada");
        }
    }

    /// <summary>
    /// Retorna o rótulo de unidade dinamicamente (MW, kW, kg/MW, g/kW, etc)
    /// Parameter: tipo de unidade esperada ("energy", "fuel", etc)
    /// </summary>
    public class UnitLabelConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (parameter == null)
                return string.Empty;

            var unitsPrefs = SIGO.UI.Helpers.UnitsPreferences.Load();
            string unitType = parameter.ToString()?.ToLower() ?? string.Empty;

            return unitType switch
            {
                "energy" => unitsPrefs.GetEnergyUnitLabel(),
                "fuel" => unitsPrefs.GetFuelUnitLabel(),
                _ => string.Empty
            };
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    /// <summary>
    /// Formatador genérico que remove zeros desnecessários
    /// Parâmetro: número máximo de casas decimais (padrão: 1)
    /// </summary>
    public class SmartDecimalConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value == null || !(value is double doubleValue))
                return "0";

            int maxDecimals = parameter != null && int.TryParse(parameter.ToString(), out int pd) ? pd : 1;

            string formatted = doubleValue.ToString($"F{maxDecimals}", culture);
            return NumberFormatHelper.TrimTrailingZeros(formatted);
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}

