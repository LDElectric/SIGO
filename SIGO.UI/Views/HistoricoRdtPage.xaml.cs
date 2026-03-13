using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
using SIGO.Core.Services;
using SIGO.UI.Services;
using SIGO.Data;

namespace SIGO.UI.Views
{
    public partial class HistoricoRdtPage : Page
    {
        private readonly LogbookRenderService? _renderService;
        private readonly Data.Repositories.LogbookRepository? _logbookRepo;
        private Dictionary<DateTime, List<SIGO.Core.Models.LogbookEvent>> _filteredEventsByDate = new();

        private sealed class RdtDateItem
        {
            public DateTime Data { get; init; }
            public string Display { get; init; } = string.Empty;
        }

        public HistoricoRdtPage()
        {
            InitializeComponent();
            _renderService = new LogbookRenderService();
            
            var db = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
            if (db != null)
            {
                _logbookRepo = new Data.Repositories.LogbookRepository(db);
            }

            DataInicioPicker.SelectedDate = DateTime.Today.AddDays(-7);
            DataFimPicker.SelectedDate = DateTime.Today;
        }

        private async void BuscarRdts_Click(object sender, RoutedEventArgs e)
        {
            if (DataInicioPicker.SelectedDate == null || DataFimPicker.SelectedDate == null || _logbookRepo == null) return;

            DateTime ini = DataInicioPicker.SelectedDate.Value;
            DateTime fim = DataFimPicker.SelectedDate.Value;
            var supervisorFilter = SupervisorFilterTextBox.Text?.Trim() ?? string.Empty;
            var turmaFilter = ((TurmaFilterComboBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Todas").Trim();
            var freeTextFilter = FreeTextFilterTextBox.Text?.Trim() ?? string.Empty;

            try
            {
                BuscarRdtsBtn.IsEnabled = false;
                BuscarRdtsBtn.Content = "⏳ Buscando...";
                RdtDatasList.ItemsSource = null;
                RdtListaLabel.Visibility = Visibility.Collapsed;
                RdtNenhumaDataText.Visibility = Visibility.Collapsed;
                RdtBrowser.Visibility = Visibility.Collapsed;
                RdtVazioContainer.Visibility = Visibility.Visible;

                var todosPeriodo = await Task.Run(() => _logbookRepo.GetByPeriod(ini, fim));
                _filteredEventsByDate = BuildDisplayEventsByDate(todosPeriodo, supervisorFilter, turmaFilter, freeTextFilter);

                var datasComRdt = _filteredEventsByDate
                    .Keys
                    .OrderByDescending(d => d)
                    .Select(d => new RdtDateItem { Data = d, Display = d.ToString("dd/MM/yyyy - dddd") })
                    .ToList();

                if (datasComRdt.Any())
                {
                    RdtDatasList.ItemsSource = datasComRdt;
                    RdtDatasList.DisplayMemberPath = "Display";
                    RdtListaLabel.Visibility = Visibility.Visible;
                }
                else
                {
                    RdtNenhumaDataText.Visibility = Visibility.Visible;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao buscar RDTs: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                BuscarRdtsBtn.IsEnabled = true;
                BuscarRdtsBtn.Content = "🔍 Buscar RDTs";
            }
        }

        private async void RdtDatasList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (RdtDatasList.SelectedItem == null || _logbookRepo == null || _renderService == null) return;

            if (RdtDatasList.SelectedItem is not RdtDateItem item)
                return;

            DateTime data = item.Data;

            try
            {
                RdtVazioContainer.Visibility = Visibility.Visible;
                RdtVazioText.Text = "Gerando visualização do RDT...";
                RdtBrowser.Visibility = Visibility.Collapsed;

                List<SIGO.Core.Models.LogbookEvent> eventos;
                if (_filteredEventsByDate.TryGetValue(data.Date, out var filteredEvents))
                {
                    eventos = filteredEvents;
                }
                else
                {
                    // Fallback seguro: sem filtros em memória para essa data, mantém comportamento anterior.
                    eventos = await Task.Run(() => _logbookRepo.GetByOperationalDate(data));
                }

                var html = _renderService.BuildHtml(data, eventos);

                string tempFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"rdt_view_{Guid.NewGuid():N}.html");
                await System.IO.File.WriteAllTextAsync(tempFile, html);

                RdtVazioContainer.Visibility = Visibility.Collapsed;
                RdtBrowser.Visibility = Visibility.Visible;
                RdtBrowser.Navigate(new Uri(tempFile));
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao carregar RDT: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
                RdtVazioText.Text = "Erro ao carregar o documento.";
            }
        }

        private void ExportarPdf_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("A exportação para PDF nativa do relatório exibido usando MS Print to PDF ou bibliotecas como iText7 será implementada no módulo de exportação global.", "Impressão PDF", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private static Dictionary<DateTime, List<SIGO.Core.Models.LogbookEvent>> BuildDisplayEventsByDate(
            IEnumerable<SIGO.Core.Models.LogbookEvent> source,
            string supervisorFilter,
            string turmaFilter,
            string freeTextFilter)
        {
            var normalizedSupervisor = NormalizeForSearch(supervisorFilter);
            var normalizedTurma = NormalizeForSearch(turmaFilter);
            var normalizedFreeText = NormalizeForSearch(freeTextFilter);
            var hasSupervisor = !string.IsNullOrWhiteSpace(normalizedSupervisor);
            var hasTurma = !string.IsNullOrWhiteSpace(normalizedTurma) && !string.Equals(normalizedTurma, "todas", StringComparison.OrdinalIgnoreCase);
            var hasFreeText = !string.IsNullOrWhiteSpace(normalizedFreeText);
            var hasEventScopedFilter = hasSupervisor || hasTurma;

            bool MatchSupervisor(SIGO.Core.Models.LogbookEvent ev)
            {
                if (!hasSupervisor)
                    return true;

                return NormalizeForSearch(ev.Supervisor).Contains(normalizedSupervisor, StringComparison.Ordinal);
            }

            bool MatchTurma(SIGO.Core.Models.LogbookEvent ev)
            {
                if (!hasTurma)
                    return true;

                return NormalizeForSearch(ev.TurmaCodigo).Contains(normalizedTurma, StringComparison.Ordinal);
            }

            bool MatchFreeText(SIGO.Core.Models.LogbookEvent ev)
            {
                if (!hasFreeText)
                    return true;

                var searchable = NormalizeForSearch(
                    $"{ev.Descricao} {ev.Supervisor} {ev.Executantes} {ev.NumeroOrdemServico} {ev.TipoEvento} {ev.TurmaCodigo} {ev.TurnoCodigo}");

                return searchable.Contains(normalizedFreeText, StringComparison.Ordinal);
            }

            var result = new Dictionary<DateTime, List<SIGO.Core.Models.LogbookEvent>>();

            foreach (var dayGroup in source.GroupBy(ev => ev.DataOperacional.Date))
            {
                // Texto livre: decide se o dia entra na lista de arquivos, mas mantendo o arquivo completo.
                bool dayMatchesText = !hasFreeText || dayGroup.Any(MatchFreeText);
                bool dayMatchesSupervisor = !hasSupervisor || dayGroup.Any(MatchSupervisor);
                bool dayMatchesTurma = !hasTurma || dayGroup.Any(MatchTurma);

                if (!dayMatchesText || !dayMatchesSupervisor || !dayMatchesTurma)
                    continue;

                List<SIGO.Core.Models.LogbookEvent> displayEvents;
                if (hasEventScopedFilter)
                {
                    // Supervisor/Turma: exibe apenas as linhas desses filtros.
                    displayEvents = dayGroup
                        .Where(ev => MatchSupervisor(ev) && MatchTurma(ev))
                        .OrderBy(ev => ev.HoraEvento)
                        .ThenBy(ev => ev.Id)
                        .ToList();
                }
                else
                {
                    // Apenas data e/ou texto: exibe o arquivo completo do dia.
                    displayEvents = dayGroup
                        .OrderBy(ev => ev.HoraEvento)
                        .ThenBy(ev => ev.Id)
                        .ToList();
                }

                if (displayEvents.Count > 0)
                {
                    result[dayGroup.Key] = displayEvents;
                }
            }

            return result;
        }

        private static string NormalizeForSearch(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            string normalized = value.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(normalized.Length);
            foreach (char c in normalized)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(c);
            }

            return sb.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}
