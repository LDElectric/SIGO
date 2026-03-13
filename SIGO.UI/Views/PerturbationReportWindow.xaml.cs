using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using Microsoft.Win32;
using SIGO.Core.Models;
using SIGO.UI.Services;

namespace SIGO.UI.Views
{
    public partial class PerturbationReportWindow : Window
    {
        private readonly string _html;
        private readonly List<PerturbationEvent> _records;
        private readonly string _reportKind;
        private static readonly Encoding Utf8BomEncoding = new UTF8Encoding(true);

        public PerturbationReportWindow(string html, List<PerturbationEvent> records, string reportKind, string windowTitle)
        {
            InitializeComponent();
            _html = html;
            _records = records;
            _reportKind = reportKind;
            Title = windowTitle;
            Loaded += OnLoaded;
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            try
            {
                var env = await WebViewManagerService.CreateDefaultEnvironmentAsync();
                await ReportWebView.EnsureCoreWebView2Async(env);
                if (ReportWebView.CoreWebView2 != null)
                {
                    ReportWebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                    ReportWebView.CoreWebView2.Settings.AreDevToolsEnabled = false;
                    ReportWebView.NavigateToString(EnsureUtf8Meta(_html));
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao inicializar preview: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void ExportarPdfButton_Click(object sender, RoutedEventArgs e)
        {
            if (ReportWebView.CoreWebView2 == null)
            {
                MessageBox.Show("WebView2 não inicializado.", "PDF", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var suggested = _reportKind == "individual"
                ? $"Perturbacoes_UG_{DateTime.Now:yyyyMMdd_HHmm}.pdf"
                : $"Perturbacoes_Consolidado_{DateTime.Now:yyyyMMdd_HHmm}.pdf";

            var sfd = new SaveFileDialog { Filter = "PDF (*.pdf)|*.pdf", FileName = suggested };
            if (sfd.ShowDialog() != true) return;

            await ReportWebView.CoreWebView2.PrintToPdfAsync(sfd.FileName);
            MessageBox.Show("PDF exportado com sucesso.", "Exportação", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ExportarCsvButton_Click(object sender, RoutedEventArgs e)
        {
            var sfd = new SaveFileDialog
            {
                Filter = "CSV (*.csv)|*.csv",
                FileName = $"Perturbacoes_{DateTime.Now:yyyyMMdd_HHmm}.csv"
            };
            if (sfd.ShowDialog() != true) return;

            var sb = new StringBuilder();
            sb.AppendLine("sep=;");
            sb.AppendLine("DataOperacional;UgNumero;Grupo;BaoCodigo;DataHoraInicio;DataHoraFim;DuracaoHoras;DescricaoPerturbacao;CausaProvavel;AcoesTomadas;Observacoes");
            foreach (var item in _records)
            {
                sb.AppendLine(string.Join(";", new[]
                {
                    item.DataOperacional.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                    item.UgNumero.ToString(CultureInfo.InvariantCulture),
                    EscapeCsv(item.Grupo),
                    EscapeCsv(item.BaoCodigo),
                    item.DataHoraInicio.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
                    item.DataHoraFim?.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) ?? string.Empty,
                    item.DuracaoHoras.ToString("N2", CultureInfo.InvariantCulture),
                    EscapeCsv(item.DescricaoPerturbacao),
                    EscapeCsv(item.CausaProvavel),
                    EscapeCsv(item.AcoesTomadas),
                    EscapeCsv(item.Observacoes)
                }));
            }
            File.WriteAllText(sfd.FileName, sb.ToString(), Utf8BomEncoding);
            MessageBox.Show("CSV exportado com sucesso.", "Exportação", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private static string EscapeCsv(string? value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Replace(';', ',').Replace('\r', ' ').Replace('\n', ' ');
        }

        private static string EnsureUtf8Meta(string html)
        {
            if (string.IsNullOrWhiteSpace(html))
            {
                return "<html><head><meta charset=\"UTF-8\"></head><body></body></html>";
            }

            if (html.IndexOf("charset", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return html;
            }

            var headClose = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
            if (headClose >= 0)
            {
                return html.Insert(headClose, "<meta charset=\"UTF-8\">\n");
            }

            return "<head><meta charset=\"UTF-8\"></head>" + html;
        }

        private void FecharButton_Click(object sender, RoutedEventArgs e) => Close();
    }
}
