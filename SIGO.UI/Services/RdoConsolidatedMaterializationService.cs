using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SIGO.Core.Models;
using SIGO.Core.Models.Enums;
using SIGO.Core.Services;
using SIGO.Data;
using SIGO.Data.Providers;
using SIGO.Data.Repositories;

namespace SIGO.UI.Services
{
    /// <summary>
    /// Materializa artefatos consolidados do RDO no fechamento do dia:
    /// 1) Espelho HTML por tipo de relatório (renderização instantânea)
    /// 2) Facts por ID do relatório (consultas históricas por métrica/UG)
    /// </summary>
    public sealed class RdoConsolidatedMaterializationService
    {
        private readonly DatabaseManager _db;
        private readonly RdoConsolidatedArtifactsRepository _artifactsRepo;
        private readonly LogbookRenderService _logbookRenderService;

        public RdoConsolidatedMaterializationService(DatabaseManager db)
        {
            _db = db;
            _artifactsRepo = new RdoConsolidatedArtifactsRepository(db);
            _logbookRenderService = new LogbookRenderService();
        }

        public async Task MaterializeAsync(DateTime date)
        {
            await MaterializeOneAsync(date, "RDO.html", ReportType.StandardRDO);
            await MaterializeOneAsync(date, "RDO_CORPORATIVO.html", ReportType.CorporateRDO);
            await MaterializeLogbookAsync(date);
        }

        private Task MaterializeLogbookAsync(DateTime date)
        {
            var logbookRepository = new LogbookRepository(_db);
            var events = logbookRepository.GetByOperationalDate(date);
            var html = _logbookRenderService.BuildHtml(date, events);

            var hash = ComputeHash(html);
            _artifactsRepo.UpsertMirror(date, (int)ReportType.OperationalLog, "LOG-RDT.html", html, hash);

            var facts = ExtractFactsFromHtml(html, ReportType.OperationalLog, date);
            _artifactsRepo.ReplaceFactsForDate(date, (int)ReportType.OperationalLog, facts);

            System.Diagnostics.Debug.WriteLine($"[RdoConsolidatedMaterialization] LOGBOOK materializado date={date:yyyy-MM-dd} eventos={events.Count}");
            return Task.CompletedTask;
        }

        private async Task MaterializeOneAsync(DateTime date, string templateName, ReportType reportType)
        {
            var settingsProvider = new OperationalSettingsProvider(_db);
            var templateService = new TemplateService(settingsProvider);
            templateService.SetPopulationService(RdoDataPopulationServiceFactory.Create(_db));

            var html = await templateService.RenderRdoFromDatabaseAsync(date, templateName, null, reportType);
            if (string.IsNullOrWhiteSpace(html))
                return;

            var hash = ComputeHash(html);
            _artifactsRepo.UpsertMirror(date, (int)reportType, templateName, html, hash);

            var facts = ExtractFactsFromHtml(html, reportType, date);
            _artifactsRepo.ReplaceFactsForDate(date, (int)reportType, facts);

            System.Diagnostics.Debug.WriteLine($"[RdoConsolidatedMaterialization] Artefatos gravados date={date:yyyy-MM-dd} type={reportType} facts={facts.Count}");
        }

        private static List<RdoMetricFactRow> ExtractFactsFromHtml(string html, ReportType reportType, DateTime operationalDate)
        {
            var results = new List<RdoMetricFactRow>();

            // Captura elementos com id e seu conteúdo interno (não inclui atributos filhos)
            var regex = new Regex(@"<(?<tag>[a-zA-Z0-9]+)[^>]*\sid\s*=\s*\""(?<id>[^\""\s>]+)\""[^>]*>(?<value>.*?)</\k<tag>>",
                RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

            foreach (Match match in regex.Matches(html))
            {
                var id = match.Groups["id"].Value.Trim();
                if (string.IsNullOrWhiteSpace(id))
                    continue;

                var raw = match.Groups["value"].Value;
                var normalizedText = NormalizeValueText(raw);

                decimal? numeric = TryParseDecimal(normalizedText);
                int? ugNumero = TryExtractUgNumero(id);

                results.Add(new RdoMetricFactRow
                {
                    DataOperacional = operationalDate.Date,
                    ReportType = (int)reportType,
                    ElementId = id,
                    ValueText = normalizedText,
                    ValueNumeric = numeric,
                    UgNumero = ugNumero,
                    MetricGroup = InferMetricGroup(id),
                    Unidade = InferUnit(id, normalizedText),
                    Origem = "RDO_MIRROR"
                });
            }

            // Remove duplicados por ID mantendo o último valor capturado
            return results
                .GroupBy(x => x.ElementId, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.Last())
                .ToList();
        }

        private static string NormalizeValueText(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return "-";

            var noTags = Regex.Replace(raw, "<.*?>", " ", RegexOptions.Singleline);
            var decoded = System.Net.WebUtility.HtmlDecode(noTags)?.Trim() ?? "-";
            decoded = Regex.Replace(decoded, "\\s+", " ").Trim();

            return string.IsNullOrWhiteSpace(decoded) ? "-" : decoded;
        }

        private static decimal? TryParseDecimal(string? value)
        {
            if (string.IsNullOrWhiteSpace(value) || value == "-")
                return null;

            if (decimal.TryParse(value, NumberStyles.Any, CultureInfo.GetCultureInfo("pt-BR"), out var ptBrValue))
                return ptBrValue;

            if (decimal.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out var invValue))
                return invValue;

            return null;
        }

        private static int? TryExtractUgNumero(string id)
        {
            var m = Regex.Match(id, @"ug(?<ug>\d{2})", RegexOptions.IgnoreCase);
            if (!m.Success) return null;

            if (int.TryParse(m.Groups["ug"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ug))
                return ug;

            return null;
        }

        private static string InferMetricGroup(string id)
        {
            id = id.ToLowerInvariant();

            if (id.Contains("sfoc") || id.Contains("wois") || id.Contains("comb")) return "COMBUSTIVEL";
            if (id.Contains("geracao") || id.Contains("kwh") || id.Contains("pot")) return "ENERGIA";
            if (id.Contains("carter") || id.Contains("lub") || id.Contains("oleo")) return "OLEO";
            if (id.Contains("sep")) return "SEPARADORES";
            if (id.Contains("status") || id.Contains("motivo")) return "STATUS";
            if (id.Contains("data")) return "DATA";
            return "GERAL";
        }

        private static string? InferUnit(string id, string value)
        {
            id = id.ToLowerInvariant();
            if (id.Contains("sfoc")) return "kg/MWh";
            if (id.Contains("wois") || id.Contains("comb") || id.Contains("kg")) return "kg";
            if (id.Contains("kwh") || id.Contains("geracao")) return "kWh";
            if (id.Contains("pot") || id.Contains("mw")) return "MW";
            if (id.Contains("litro") || id.Contains("lfo") || id.Contains("hfo")) return "L";

            if (value.Contains("kg/MWh", StringComparison.OrdinalIgnoreCase)) return "kg/MWh";
            if (value.Contains("kWh", StringComparison.OrdinalIgnoreCase)) return "kWh";
            if (value.Contains("kg", StringComparison.OrdinalIgnoreCase)) return "kg";

            return null;
        }

        private static string ComputeHash(string text)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
            return Convert.ToHexString(bytes);
        }
    }
}
