using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using SIGO.Core.Helpers;

namespace SIGO.Data.Repositories
{
    public sealed class RdoConsolidatedArtifactsRepository
    {
        private readonly DatabaseManager _db;

        public RdoConsolidatedArtifactsRepository(DatabaseManager db)
        {
            _db = db;
        }

        public string? GetMirrorHtml(DateTime date, int reportType)
        {
            var dt = _db.ExecuteQuery(
                @"SELECT html_content
                  FROM rdo_consolidated_mirror
                  WHERE data_operacional = @date AND report_type = @reportType
                  LIMIT 1",
                ("@date", date.Date.ToString("yyyy-MM-dd")),
                ("@reportType", reportType));

            if (dt.Rows.Count == 0) return null;
            return dt.Rows[0]["html_content"]?.ToString();
        }

        public void UpsertMirror(DateTime date, int reportType, string templateName, string htmlContent, string? sourceHash)
        {
            _db.ExecuteCommand(
                @"INSERT OR REPLACE INTO rdo_consolidated_mirror
                  (
                    data_operacional, report_type, template_name, html_content,
                    source_hash, timestamp_atualizacao
                  )
                  VALUES
                  (
                    @date, @reportType, @templateName, @htmlContent,
                    @sourceHash, CURRENT_TIMESTAMP
                  )",
                ("@date", date.Date.ToString("yyyy-MM-dd")),
                ("@reportType", reportType),
                ("@templateName", templateName),
                ("@htmlContent", htmlContent),
                ("@sourceHash", sourceHash ?? string.Empty));
        }

        public void ReplaceFactsForDate(DateTime date, int reportType, IEnumerable<RdoMetricFactRow> facts)
        {
            var dateKey = date.Date.ToString("yyyy-MM-dd");

            _db.ExecuteCommand(
                "DELETE FROM rdo_metric_facts WHERE data_operacional = @date AND report_type = @reportType",
                ("@date", dateKey),
                ("@reportType", reportType));

            foreach (var fact in facts)
            {
                                var elementCanonical = SemanticLabelDictionary.ToCanonicalKey(fact.ElementId);
                                var elementFriendly = SemanticLabelDictionary.ToDisplayName(fact.ElementId);

                _db.ExecuteCommand(
                    @"INSERT INTO rdo_metric_facts
                      (
                        data_operacional, report_type, element_id,
                                                element_canonical, element_friendly,
                        value_text, value_numeric, ug_numero,
                        metric_group, unidade, origem
                      )
                      VALUES
                      (
                        @date, @reportType, @elementId,
                                                @elementCanonical, @elementFriendly,
                        @valueText, @valueNumeric, @ugNumero,
                        @metricGroup, @unidade, @origem
                      )",
                    ("@date", dateKey),
                    ("@reportType", reportType),
                    ("@elementId", fact.ElementId),
                                        ("@elementCanonical", elementCanonical),
                                        ("@elementFriendly", elementFriendly),
                    ("@valueText", fact.ValueText ?? string.Empty),
                    ("@valueNumeric", (object?)fact.ValueNumeric ?? DBNull.Value),
                    ("@ugNumero", (object?)fact.UgNumero ?? DBNull.Value),
                    ("@metricGroup", fact.MetricGroup ?? string.Empty),
                    ("@unidade", fact.Unidade ?? string.Empty),
                    ("@origem", fact.Origem ?? "RDO_MIRROR"));
            }
        }

        public List<RdoMetricFactRow> GetMetricSeries(DateTime start, DateTime end, string elementId, int? ugNumero = null)
        {
                        var elementCanonical = SemanticLabelDictionary.ToCanonicalKey(elementId);

                        var sql = @"SELECT data_operacional, report_type, element_id, element_canonical, element_friendly, value_text, value_numeric,
                               ug_numero, metric_group, unidade, origem
                        FROM rdo_metric_facts
                        WHERE DATE(data_operacional) >= DATE(@start)
                          AND DATE(data_operacional) <= DATE(@end)
                                                    AND (element_id = @elementId OR element_canonical = @elementCanonical)";

            var parameters = new List<(string, object?)>
            {
                ("@start", start.Date.ToString("yyyy-MM-dd")),
                ("@end", end.Date.ToString("yyyy-MM-dd")),
                ("@elementId", elementId),
                ("@elementCanonical", elementCanonical)
            };

            if (ugNumero.HasValue)
            {
                sql += " AND ug_numero = @ugNumero";
                parameters.Add(("@ugNumero", ugNumero.Value));
            }

            sql += " ORDER BY DATE(data_operacional) ASC";

            var dt = _db.ExecuteQuery(sql, parameters.ToArray());
            return dt.Rows.Cast<DataRow>().Select(MapFact).ToList();
        }

        private static RdoMetricFactRow MapFact(DataRow row)
        {
            int? ugNumero = null;
            if (row.Table.Columns.Contains("ug_numero") && row["ug_numero"] != DBNull.Value)
                ugNumero = Convert.ToInt32(row["ug_numero"], CultureInfo.InvariantCulture);

            decimal? valueNumeric = null;
            if (row.Table.Columns.Contains("value_numeric") && row["value_numeric"] != DBNull.Value)
                valueNumeric = Convert.ToDecimal(row["value_numeric"], CultureInfo.InvariantCulture);

            return new RdoMetricFactRow
            {
                DataOperacional = DateTime.Parse(row["data_operacional"].ToString() ?? string.Empty, CultureInfo.InvariantCulture),
                ReportType = Convert.ToInt32(row["report_type"], CultureInfo.InvariantCulture),
                ElementId = row["element_id"]?.ToString() ?? string.Empty,
                ElementCanonical = row.Table.Columns.Contains("element_canonical") ? row["element_canonical"]?.ToString() : null,
                ElementFriendly = row.Table.Columns.Contains("element_friendly") ? row["element_friendly"]?.ToString() : null,
                ValueText = row["value_text"]?.ToString(),
                ValueNumeric = valueNumeric,
                UgNumero = ugNumero,
                MetricGroup = row["metric_group"]?.ToString(),
                Unidade = row["unidade"]?.ToString(),
                Origem = row["origem"]?.ToString()
            };
        }
    }

    public sealed class RdoMetricFactRow
    {
        public DateTime DataOperacional { get; set; }
        public int ReportType { get; set; }
        public string ElementId { get; set; } = string.Empty;
        public string? ElementCanonical { get; set; }
        public string? ElementFriendly { get; set; }
        public string? ValueText { get; set; }
        public decimal? ValueNumeric { get; set; }
        public int? UgNumero { get; set; }
        public string? MetricGroup { get; set; }
        public string? Unidade { get; set; }
        public string? Origem { get; set; }
    }
}
