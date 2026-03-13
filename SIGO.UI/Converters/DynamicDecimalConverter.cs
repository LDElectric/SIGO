using System;
using System.Globalization;
using System.Linq;
using System.Windows.Data;
using SIGO.Core.Models;

namespace SIGO.UI.Converters
{
    internal static class DecimalDisplayHelper
    {
        public static string FormatTrimmed(double value, int maxDecimals, CultureInfo culture)
        {
            // Se maxDecimals é 0, formatar como inteiro diretamente
            if (maxDecimals == 0)
            {
                return Math.Round(value, 0).ToString("N0", culture);
            }

            // Formatar com o número máximo de casas decimais especificado
            string formatted = value.ToString($"N{Math.Max(0, maxDecimals)}", culture);
            string decimalSeparator = culture.NumberFormat.NumberDecimalSeparator;

            // Remover zeros desnecessários à direita
            if (formatted.Contains(decimalSeparator))
            {
                formatted = formatted.TrimEnd('0');
                formatted = formatted.TrimEnd(decimalSeparator.ToCharArray());
            }

            return formatted;
        }
    }

    /// <summary>
    /// Conversor que formata números com precisão decimal dinâmica baseada no tipo de campo
    /// </summary>
    public class DynamicDecimalConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null) return string.Empty;

            // Se for passado um MidnightReadingValue como parâmetro, usar sua configuração de decimais
            if (parameter is MidnightReadingValue reading && value is double doubleValue)
            {
                return DecimalDisplayHelper.FormatTrimmed(doubleValue, reading.DecimalPlaces, CultureInfo.CurrentCulture);
            }

            // Fallback: tentar inferir do texto do binding path ou usar padrão
            if (value is double dVal)
            {
                return dVal.ToString("0.################", CultureInfo.CurrentCulture);
            }

            return value.ToString() ?? string.Empty;
        }

        public object? ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null || string.IsNullOrWhiteSpace(value.ToString()))
                return null;

            var valueStr = value.ToString()?.Trim();
            if (string.IsNullOrEmpty(valueStr))
                return null;

            // Permite digitação progressiva sem limpar o campo quando o usuário
            // ainda está compondo um número com separador decimal.
            if (valueStr.EndsWith(",", StringComparison.Ordinal) || valueStr.EndsWith(".", StringComparison.Ordinal))
                return Binding.DoNothing;

            if (TryParseFlexible(valueStr, out var result))
                return result;

            // Mantém o texto digitado quando ainda não for parseável,
            // evitando o efeito de "apagar" durante a edição.
            return Binding.DoNothing;
        }

        private static bool TryParseFlexible(string input, out double result)
        {
            result = 0;

            string normalized = input.Replace(" ", string.Empty)
                                     .Replace("\u00A0", string.Empty);

            if (double.TryParse(normalized, NumberStyles.Any, CultureInfo.GetCultureInfo("pt-BR"), out result))
                return true;

            if (double.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out result))
                return true;

            int lastComma = normalized.LastIndexOf(',');
            int lastDot = normalized.LastIndexOf('.');

            if (lastComma >= 0 && lastDot >= 0)
            {
                char decimalSep = lastComma > lastDot ? ',' : '.';
                char thousandSep = decimalSep == ',' ? '.' : ',';
                string mixed = normalized.Replace(thousandSep.ToString(), string.Empty)
                                         .Replace(decimalSep.ToString(), ".");
                return double.TryParse(mixed, NumberStyles.Any, CultureInfo.InvariantCulture, out result);
            }

            if (normalized.Count(c => c == ',') > 1)
            {
                string commasAsThousands = normalized.Replace(",", string.Empty);
                if (double.TryParse(commasAsThousands, NumberStyles.Any, CultureInfo.InvariantCulture, out result))
                    return true;
            }

            if (normalized.Count(c => c == '.') > 1)
            {
                string dotsAsThousands = normalized.Replace(".", string.Empty);
                if (double.TryParse(dotsAsThousands, NumberStyles.Any, CultureInfo.InvariantCulture, out result))
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Conversor multibinding que usa o objeto pai (MidnightReadingValue) para determinar formatação
    /// </summary>
    public class ContextualDecimalConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values == null || values.Length < 2) return string.Empty;

            // values[0] = o valor numérico
            // values[1] = o objeto MidnightReadingValue completo
            if (values[0] == null) return string.Empty;
            if (!(values[1] is MidnightReadingValue reading)) return values[0].ToString() ?? string.Empty;

            if (parameter is string context && context.Equals("PreviousDay", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrWhiteSpace(reading.PreviousDayText))
                {
                    return reading.PreviousDayText;
                }
            }

            if (values[0] is double doubleValue)
            {
                return DecimalDisplayHelper.FormatTrimmed(doubleValue, reading.DecimalPlaces, CultureInfo.CurrentCulture);
            }

            return values[0].ToString() ?? string.Empty;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
