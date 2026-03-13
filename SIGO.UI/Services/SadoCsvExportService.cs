using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using SIGO.UI.Models;

namespace SIGO.UI.Services
{
    public sealed class SadoCsvExportService
    {
        public void ExportWide(string filePath, DataTable table, IReadOnlyDictionary<string, (string Short, string Long)> headerMap)
        {
            var lines = new List<string>();
            var headers = table.Columns.Cast<DataColumn>()
                .Select(c => headerMap.TryGetValue(c.ColumnName, out var labels) ? labels.Long : c.Caption);
            lines.Add(string.Join(";", headers.Select(EscapeCsv)));

            foreach (DataRow row in table.Rows)
            {
                lines.Add(string.Join(";", row.ItemArray.Select(v => EscapeCsv(v?.ToString()))));
            }

            File.WriteAllLines(filePath, lines, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }

        public void ExportBiNormalized(
            string filePath,
            DataTable table,
            IReadOnlyDictionary<string, (string Short, string Long)> headerMap,
            Func<string, string, string, SadoMetricClass> classifyMetric)
        {
            var lines = new List<string>
            {
                "data_operacional;ativo;metrica;valor;unidade;tipo_metrica"
            };

            foreach (DataRow row in table.Rows)
            {
                var dataOperacional = row["Data"]?.ToString() ?? string.Empty;

                foreach (DataColumn column in table.Columns)
                {
                    if (column.ColumnName.Equals("Data", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (row[column] == DBNull.Value)
                    {
                        continue;
                    }

                    var rawValue = Convert.ToString(row[column]) ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(rawValue))
                    {
                        continue;
                    }

                    var header = headerMap.TryGetValue(column.ColumnName, out var labels)
                        ? labels.Long
                        : column.Caption;

                    var (ativo, metrica, unidade) = ParseHeader(header);
                    var metricClass = classifyMetric(column.ColumnName, header, unidade);

                    lines.Add(string.Join(";", new[]
                    {
                        EscapeCsv(dataOperacional),
                        EscapeCsv(ativo),
                        EscapeCsv(metrica),
                        EscapeCsv(rawValue),
                        EscapeCsv(unidade),
                        EscapeCsv(metricClass.ToString())
                    }));
                }
            }

            File.WriteAllLines(filePath, lines, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }

        private static (string Ativo, string Metrica, string Unidade) ParseHeader(string header)
        {
            var source = (header ?? string.Empty).Trim();
            var unidade = "N/A";

            var open = source.LastIndexOf('(');
            var close = source.LastIndexOf(')');
            if (open >= 0 && close > open)
            {
                unidade = source.Substring(open + 1, close - open - 1).Trim();
                source = source.Substring(0, open).TrimEnd();
            }

            var separator = " - ";
            var splitIndex = source.IndexOf(separator, StringComparison.Ordinal);
            if (splitIndex > 0)
            {
                var ativo = source.Substring(0, splitIndex).Trim();
                var metrica = source.Substring(splitIndex + separator.Length).Trim();
                return (ativo, metrica, unidade);
            }

            return ("Sem ativo", source, unidade);
        }

        private static string EscapeCsv(string? value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            var escaped = value.Replace("\"", "\"\"");
            return escaped.Contains(';') || escaped.Contains('"') || escaped.Contains('\n') || escaped.Contains('\r')
                ? $"\"{escaped}\""
                : escaped;
        }
    }
}
