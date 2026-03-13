using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using SIGO.Auth.Services;
using SIGO.Core.Models;
using SIGO.Core.Models.Enums;
using SIGO.Data;
using SIGO.Core.Services;
using SIGO.Data.Repositories;
using SIGO.Data.Providers;
using SIGO.UI.Services;

namespace SIGO.UI.Views
{
    /// <summary>
    /// Página para visualização do RDO em HTML
    /// OTIMIZADA: Agora usa WebViewManagerService para evitar re-inicializar Chromium a cada clique
    /// </summary>
    public partial class RDOViewPage : Page, INotifyPropertyChanged
    {
        private string _htmlFileName;
        private readonly ReportType _reportType;
        private DateTime _reportDate;
        private readonly DatabaseManager _dbManager;
        private readonly MidnightReadingRepository _midnightRepo;
        private readonly TemplateService _templateService;
        private readonly RdoDataPopulationService _populationService;
        private readonly DataInjectionService _injectionService;
        private readonly CalculationService _calculationService;
        private readonly WebViewManagerService _webViewManager;
        private readonly RdoDataGateway_v2 _rdoDataGateway;
        private readonly RdoConsolidatedArtifactsRepository _artifactsRepository;
        private readonly LogbookRepository _logbookRepository;
        private readonly LogbookRenderService _logbookRenderService;
        private readonly AppSettingsRepository _appSettingsRepository;
        private readonly CompanyLogoRepository _companyLogoRepository;
        private readonly EmailSendHistoryRepository _emailSendHistoryRepository;
        private readonly SemaphoreSlim _loadLock = new(1, 1);
        private bool _firstLoadCompleted;
        private readonly bool _followOperationalDateOnLoad;
        private bool _preferInlineLoading;

        private static readonly ConcurrentDictionary<string, CachedHtmlEntry> _htmlCache = new();

        private sealed class CachedHtmlEntry
        {
            public required string Html { get; init; }
            public required DateTime CreatedAtUtc { get; init; }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        public RDOViewPage(string htmlFileName = "RDO.html", DateTime? reportDate = null, SIGO.Core.Models.Enums.ReportType reportType = SIGO.Core.Models.Enums.ReportType.StandardRDO)
        {
            InitializeComponent();
            DataContext = this;
            _htmlFileName = htmlFileName;
            _reportType = reportType;
            _webViewManager = WebViewManagerService.Instance;

            // Injeção manual simplificada caso não venha pelo DI (para facilitar a navegação WPF)
            var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
            if (dbManager == null)
            {
                throw new InvalidOperationException("DatabaseManager não inicializado");
            }

            _dbManager = dbManager;
            _midnightRepo = new MidnightReadingRepository(_dbManager);
            
            // Inicializar novo pipeline de RDO
            _populationService = RdoDataPopulationServiceFactory.Create(_dbManager);
            _injectionService = new DataInjectionService();
            _calculationService = new CalculationService();
            
            // Criar RdoDataGateway_v2 com as dependências necessárias
            var generatorReadingRepo = new GeneratorReadingRepository(_dbManager);
            _rdoDataGateway = new RdoDataGateway_v2(_dbManager, generatorReadingRepo, _midnightRepo);
            _artifactsRepository = new RdoConsolidatedArtifactsRepository(_dbManager);
            _logbookRepository = new LogbookRepository(_dbManager);
            _logbookRenderService = new LogbookRenderService();
            _appSettingsRepository = new AppSettingsRepository(_dbManager);
            _companyLogoRepository = new CompanyLogoRepository(_dbManager);
            _emailSendHistoryRepository = new EmailSendHistoryRepository(_dbManager);
            
            // Criar provider de configurações operacionais e passar para TemplateService
            var settingsProvider = new OperationalSettingsProvider(_dbManager);
            _templateService = new TemplateService(settingsProvider);
            _templateService.SetPopulationService(_populationService);

            // Se não informou data (veio do menu lateral), abre sempre na data operacional ativa.
            // Isso garante alinhamento com a data em preview durante o preenchimento do dia.
            if (reportDate == null)
            {
                _reportDate = _midnightRepo.GetCurrentOperationalDate();
                _followOperationalDateOnLoad = true;
            }
            else
            {
                _reportDate = reportDate.Value;
                _followOperationalDateOnLoad = false;
            }

            // Inicializar calendário com a data do relatório
            ReportDatePicker.SelectedDate = _reportDate;
            UpdatePreviewModeUI();
            RefreshLastEmailStatus();

            // Vincular evento de carregamento da página
            this.Loaded += RDOViewPage_Loaded;
        }

        private async void RDOViewPage_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                SetInlineLoading(true, 1, "Preparando visualização...");

                if (_followOperationalDateOnLoad)
                {
                    var operationalDate = _midnightRepo.GetCurrentOperationalDate().Date;
                    if (operationalDate != _reportDate.Date)
                    {
                        _reportDate = operationalDate;
                        ReportDatePicker.SelectedDate = _reportDate;
                        UpdatePreviewModeUI();
                        RefreshLastEmailStatus();
                    }
                }

                // ✓ CRÍTICO: Sempre registrar a WebView desta instância como a ativa no Singleton
                // Isso resolve o bug de tela branca ao navegar entre instâncias cacheadas
                System.Diagnostics.Debug.WriteLine($"[RDOViewPage] Registrando WebView para template: {_htmlFileName}");
                _webViewManager.SetWebView(webView);

                if (!_webViewManager.IsInitialized)
                {
                    System.Diagnostics.Debug.WriteLine("[RDOViewPage] Inicializando Chromium (primeira vez)...");
                    SetInlineLoading(true, 10, "Inicializando motor Web...");
                    await _webViewManager.InitializeAsync();
                }

                if (!_firstLoadCompleted)
                {
                    System.Diagnostics.Debug.WriteLine("[RDOViewPage] Iniciando primeira carga de dados...");
                    await InjectDataAsync(forceRefresh: false);
                    _firstLoadCompleted = true;
                }
                else 
                {
                    // Se for uma página retornada do cache do ScreenNavigationManager, 
                    // apenas reaplique o HTML que já deve estar no cache interno desta página
                    System.Diagnostics.Debug.WriteLine("[RDOViewPage] Página vinda do cache, reaplicando conteúdo...");
                    await InjectDataAsync(forceRefresh: false);
                }

                webView.Visibility = Visibility.Visible;
            }
            catch (Exception ex)
            {
                SetInlineLoading(false, 0);
                System.Diagnostics.Debug.WriteLine($"[RDOViewPage] Erro ao carregar página: {ex.Message}");
                // No MessageBox here to avoid UI blocking during navigation
            }
        }

        private void ZoomIn_Click(object sender, RoutedEventArgs e)
        {
            if (_webViewManager.IsInitialized)
            {
                double current = _webViewManager.GetZoom();
                _webViewManager.SetZoom(current + 0.1);
            }
        }

        private void ZoomOut_Click(object sender, RoutedEventArgs e)
        {
            if (_webViewManager.IsInitialized)
            {
                double current = _webViewManager.GetZoom();
                if (current > 0.2)
                {
                    _webViewManager.SetZoom(current - 0.1);
                }
            }
        }

        private async Task InjectDataAsync(bool forceRefresh = false)
        {
            await _loadLock.WaitAsync();
            try
            {
                if (!_webViewManager.IsInitialized)
                {
                    System.Diagnostics.Debug.WriteLine("[RDOViewPage] WebView não está inicializada. Aguardando...");
                    return;
                }

                bool isPreview = IsPreviewMode();
                var logoSignature = GetLogoCacheSignature();
                string cacheKey = BuildCacheKey(_reportDate, _htmlFileName, isPreview, _reportType, logoSignature);
                System.Diagnostics.Debug.WriteLine($"[RDOViewPage] Render request data={_reportDate:dd/MM/yyyy} preview={isPreview} template={_htmlFileName} cacheKey={cacheKey}");

                if (!forceRefresh && !isPreview && TryGetCachedHtml(cacheKey, isPreview, out var cachedHtml))
                {
                    SetInlineLoading(true, 70, "Aplicando cache de renderização...");
                    SetInlineLoading(true, 92, "Atualizando WebView2...");
                    await _webViewManager.LoadHtmlAndWaitAsync(cachedHtml);
                    webView.Visibility = Visibility.Visible;
                    SetInlineLoading(true, 100, "✓ RDO pronto para visualização");
                    return;
                }

                SetInlineLoading(true, 5, $"Carregando {_reportDate:dd/MM/yyyy}...");
                System.Diagnostics.Debug.WriteLine($"[RDOViewPage] Iniciando carregamento de RDO para {_reportDate:dd/MM/yyyy} usando template: {_htmlFileName}");
                var sw = Stopwatch.StartNew();

                // Consolidar apenas quando necessário (dados consolidados)
                // Progress: 5-35% for consolidation
                if (!isPreview)
                {
                    // FAST-PATH: usar espelho consolidado já materializado no fechamento do dia
                    if (!forceRefresh && _reportType == ReportType.OperationalLog)
                    {
                        var mirroredHtml = _artifactsRepository.GetMirrorHtml(_reportDate, (int)_reportType);
                        if (!string.IsNullOrWhiteSpace(mirroredHtml))
                        {
                            mirroredHtml = ComposeRdoWithLogbookIfNeeded(mirroredHtml);
                            mirroredHtml = NormalizeRdoHtmlForDisplayAndPrint(mirroredHtml);

                            SetInlineLoading(true, 78, "Aplicando espelho consolidado...");
                            _htmlCache[cacheKey] = new CachedHtmlEntry
                            {
                                Html = mirroredHtml,
                                CreatedAtUtc = DateTime.UtcNow
                            };

                            SetInlineLoading(true, 94, "Atualizando WebView2...");
                            await _webViewManager.LoadHtmlAndWaitAsync(mirroredHtml);
                            webView.Visibility = Visibility.Visible;
                            SetInlineLoading(true, 100, "✓ RDO pronto para visualização");
                            return;
                        }
                    }

                    SetInlineLoading(true, 12, "Consolidando dados históricos...");
                    System.Diagnostics.Debug.WriteLine("[RDOViewPage] ⭐ Consolidando dados de sessão fechada...");
                    await _rdoDataGateway.LoadRdoForDateAsync(_reportDate, (gatewayProgress, message) =>
                    {
                        int mapped = 12 + (int)Math.Round(gatewayProgress * 0.33); // 12-45%
                        SetInlineLoading(true, mapped, message);
                    });
                    System.Diagnostics.Debug.WriteLine("[RDOViewPage] ✓ Dados consolidados. Iniciando população...");
                }
                else
                {
                    SetInlineLoading(true, 12, "Carregando dados em modo preview...");
                }

                // Progress: 45-92% for population and template rendering
                var rdoHtml = await _templateService.RenderRdoFromDatabaseAsync(
                    _reportDate,
                    _htmlFileName,
                    (progress, message) =>
                    {
                        int mapped = 45 + (int)Math.Round(progress * 0.47); // 45-92%
                        SetInlineLoading(true, mapped, message);
                    },
                    _reportType);

                rdoHtml = ComposeRdoWithLogbookIfNeeded(rdoHtml);
                rdoHtml = NormalizeRdoHtmlForDisplayAndPrint(rdoHtml);
                
                System.Diagnostics.Debug.WriteLine($"[RDOViewPage] RDO renderizado com sucesso ({rdoHtml.Length} caracteres) em {sw.ElapsedMilliseconds}ms");

                if (!isPreview)
                {
                    _htmlCache[cacheKey] = new CachedHtmlEntry
                    {
                        Html = rdoHtml,
                        CreatedAtUtc = DateTime.UtcNow
                    };
                }

                SetInlineLoading(true, 94, "Atualizando WebView2...");
                await _webViewManager.LoadHtmlAndWaitAsync(rdoHtml);
                webView.Visibility = Visibility.Visible;
                SetInlineLoading(true, 100, "✓ RDO pronto para visualização");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RDOViewPage] Erro ao injetar dados: {ex.Message}\n{ex.StackTrace}");
                
                string errorHtml = $@"
                    <html>
                    <body style='padding:20px;font-family:Arial'>
                        <h1>❌ Erro ao carregar RDO</h1>
                        <p><strong>Template:</strong> {_htmlFileName}</p>
                        <p><strong>Data:</strong> {_reportDate:dd/MM/yyyy}</p>
                        <p><strong>Mensagem:</strong> {ex.Message}</p>
                        <pre>{ex.StackTrace}</pre>
                    </body>
                    </html>";

                try
                {
                    _webViewManager.LoadHtml(errorHtml);
                    webView.Visibility = Visibility.Visible;
                }
                catch
                {
                    // Se até carregar erro falhar, ignora
                }
            }
            finally
            {
                _loadLock.Release();
                await Task.Delay(250);
                SetInlineLoading(false, 0);
            }
        }

        private void SetInlineLoading(bool visible, int progress, string? step = null)
        {
            Dispatcher.Invoke(() =>
            {
                InlineLoadingBar.Visibility = visible && _preferInlineLoading ? Visibility.Visible : Visibility.Collapsed;
                RenderLoadingOverlay.Visibility = visible && !_preferInlineLoading ? Visibility.Visible : Visibility.Collapsed;
                int clamped = Math.Clamp(progress, 0, 100);
                InlineProgressBar.Value = clamped;
                RenderOverlayProgressBar.Value = clamped;
                InlineLoadingText.Text = $"Carregando {clamped}%";
                RenderOverlayPercentText.Text = $"{clamped}%";
                InlineLoadingStepText.Text = step ?? string.Empty;
                RenderLoadingStepText.Text = step ?? string.Empty;
            });
        }

        private static string BuildCacheKey(DateTime reportDate, string htmlFileName, bool isPreviewMode, SIGO.Core.Models.Enums.ReportType reportType, string logoSignature)
        {
            var mode = isPreviewMode ? "preview" : "consolidado";
            return $"{reportDate:yyyy-MM-dd}|{htmlFileName}|{(int)reportType}|{mode}|{logoSignature}|compose-v5";
        }

        private string GetLogoCacheSignature()
        {
            try
            {
                var logoPath = _appSettingsRepository.GetCompanyLogoPath();
                if (string.IsNullOrWhiteSpace(logoPath) || !File.Exists(logoPath))
                    return "no-logo";

                var fi = new FileInfo(logoPath);
                return $"{fi.Length}-{fi.LastWriteTimeUtc.Ticks}";
            }
            catch
            {
                return "logo-unknown";
            }
        }

        private static bool TryGetCachedHtml(string cacheKey, bool isPreviewMode, out string html)
        {
            html = string.Empty;

            if (!_htmlCache.TryGetValue(cacheKey, out var entry))
            {
                return false;
            }

            var maxAge = isPreviewMode ? TimeSpan.FromSeconds(20) : TimeSpan.FromMinutes(10);
            if (DateTime.UtcNow - entry.CreatedAtUtc > maxAge)
            {
                _htmlCache.TryRemove(cacheKey, out _);
                return false;
            }

            html = entry.Html;
            return true;
        }

        private async System.Threading.Tasks.Task InjectData()
        {
            // Método legado para compatibilidade
            await InjectDataAsync();
        }

        private async void PrintButton_Click(object sender, RoutedEventArgs e)
        {
            if (IsPreviewMode())
            {
                MessageBox.Show(
                    "⚠️ Este relatório está em modo PREVIEW.\n\n" +
                    "O RDO está sendo atualizado conforme você preenche as leituras, mas ainda não foi oficialmente consolidado.\n\n" +
                    "Para liberar impressão, exportação em PDF e envio por e-mail:\n\n" +
                    "1. Vá para o menu 'Leituras'\n" +
                    "2. Complete o preenchimento das leituras de meia noite\n" +
                    "3. Clique em 'FINALIZAR E REGISTRAR'\n\n" +
                    "Após a finalização, você poderá imprimir e enviar este RDO.",
                    "Exportação Indisponível - Modo Preview",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            if (_webViewManager.IsInitialized)
            {
                try
                {
                    var reportKind = _reportType == ReportType.CorporateRDO ? "RDO_CORPORATIVO" : "RDO";
                    var defaultFileName = $"{reportKind}_{_reportDate:yyyyMMdd}.pdf";

                    var saveDialog = new SaveFileDialog
                    {
                        Title = "Salvar PDF do relatório",
                        Filter = "PDF (*.pdf)|*.pdf",
                        DefaultExt = ".pdf",
                        AddExtension = true,
                        FileName = defaultFileName,
                        OverwritePrompt = true
                    };

                    var confirmed = saveDialog.ShowDialog();
                    if (confirmed != true)
                    {
                        return;
                    }

                    var printPdfPath = saveDialog.FileName;
                    await ExportReportPdfAsync(printPdfPath);

                    Process.Start(new ProcessStartInfo
                    {
                        FileName = printPdfPath,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Erro ao gerar PDF para impressão: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private async void ReportDatePicker_SelectedDateChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ReportDatePicker.SelectedDate.HasValue)
            {
                var selectedDate = ReportDatePicker.SelectedDate.Value;
                if (selectedDate.Date == _reportDate.Date)
                {
                    return;
                }

                _reportDate = selectedDate;
                UpdatePreviewModeUI();
                RefreshLastEmailStatus();

                if (_webViewManager.IsInitialized)
                {
                    try
                    {
                        _preferInlineLoading = true;
                        ReportDatePicker.IsEnabled = false;
                        PrintButton.IsEnabled = false;
                        EmailButton.IsEnabled = false;
                        SetInlineLoading(true, 1, $"Mudando para {_reportDate:dd/MM/yyyy}...");
                        await Task.Yield();
                        await InjectDataAsync(forceRefresh: true);
                    }
                    finally
                    {
                        _preferInlineLoading = false;
                        ReportDatePicker.IsEnabled = true;
                        PrintButton.IsEnabled = true;
                        EmailButton.IsEnabled = true;
                    }
                }
            }
        }

        private async void EmailButton_Click(object sender, RoutedEventArgs e)
        {
            if (IsPreviewMode())
            {
                MessageBox.Show(
                    "⚠️ Este relatório está em modo PREVIEW.\n\n" +
                    "O RDO está sendo atualizado conforme você preenche as leituras, mas ainda não foi oficialmente consolidado.\n\n" +
                    "Para liberar impressão, exportação em PDF e envio por e-mail:\n\n" +
                    "1. Vá para o menu 'Leituras'\n" +
                    "2. Complete o preenchimento das leituras de meia noite\n" +
                    "3. Clique em 'FINALIZAR E REGISTRAR'\n\n" +
                    "Após a finalização, você poderá imprimir e enviar este RDO.",
                    "Envio Indisponível - Modo Preview",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            try
            {
                if (!_webViewManager.IsInitialized)
                {
                    MessageBox.Show("WebView não está pronta para exportar o PDF.",
                        "Enviar por E-mail", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var reportDisplayName = _reportType == ReportType.CorporateRDO ? "RDO Corporativo" : "RDO";
                var sendConfirmation = MessageBox.Show(
                    $"Confirma o envio por e-mail do {reportDisplayName} da data {_reportDate:dd/MM/yyyy}?",
                    "Confirmar envio",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question,
                    MessageBoxResult.No);

                if (sendConfirmation != MessageBoxResult.Yes)
                {
                    return;
                }

                EmailButton.IsEnabled = false;
                System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;

                var sessionManager = Application.Current.Properties["SessionManager"] as SessionManager;
                var request = new SIGO.Core.Models.EmailSendRequest
                {
                    ReportDate = _reportDate,
                    ReportType = _reportType,
                    LoggedUserId = sessionManager?.CurrentSession?.UserId,
                    LoggedUserEmail = sessionManager?.CurrentSession?.Email,
                    LoggedUserName = sessionManager?.CurrentSession?.FullName,
                    AttachmentPath = BuildAttachmentPdfPath()
                };

                await ExportReportPdfAsync(request.AttachmentPath);

                var emailRepository = new EmailSettingsRepository(_dbManager);
                var historyRepository = new EmailSendHistoryRepository(_dbManager);
                var emailService = new EmailService(emailRepository, historyRepository);
                var result = await emailService.SendReportAsync(request);

                if (result.RequiresUserConfirmation)
                {
                    var confirmation = MessageBox.Show(
                        result.Message,
                        "Assinatura de E-mail Não Detectada",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);

                    if (confirmation == MessageBoxResult.Yes)
                    {
                        request.ForceSendWithoutSignature = true;
                        result = await emailService.SendReportAsync(request);
                    }
                    else
                    {
                        result = new SIGO.Core.Models.EmailSendResult
                        {
                            Success = false,
                            Message = "Envio cancelado pelo usuário para ajuste de assinatura."
                        };
                    }
                }

                MessageBox.Show(result.Message,
                    "Enviar por E-mail",
                    MessageBoxButton.OK,
                    result.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);

                RefreshLastEmailStatus();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao enviar relatório por e-mail: {ex.Message}",
                    "Enviar por E-mail", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                EmailButton.IsEnabled = true;
                System.Windows.Input.Mouse.OverrideCursor = null;
            }
        }

        private string BuildAttachmentPdfPath()
        {
            var reportKind = _reportType == ReportType.CorporateRDO ? "RDO_CORPORATIVO" : "RDO";
            var fileName = $"{reportKind}_{_reportDate:yyyyMMdd}.pdf";
            var directory = Path.Combine(Path.GetTempPath(), "SIGO", "EmailAttachments");
            Directory.CreateDirectory(directory);
            return Path.Combine(directory, fileName);
        }

        private void RefreshLastEmailStatus()
        {
            if (LastEmailStatusText == null)
                return;

            var latest = _emailSendHistoryRepository.GetLastAttemptByReport(_reportDate, _reportType);
            if (latest == null)
            {
                LastEmailStatusText.Text = "Último envio: sem histórico para este relatório.";
                LastEmailStatusText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4B5563"));
                return;
            }

            var statusText = latest.Status switch
            {
                EmailSendStatus.Success => "Sucesso",
                EmailSendStatus.PreparedInBrowser => "Preparado no navegador",
                EmailSendStatus.CanceledNoInternet => "Cancelado sem internet",
                EmailSendStatus.BlockedDuplicate => "Bloqueado por duplicidade",
                _ => "Falha"
            };

            var color = latest.Status switch
            {
                EmailSendStatus.Success => "#166534",
                EmailSendStatus.PreparedInBrowser => "#1D4ED8",
                EmailSendStatus.CanceledNoInternet => "#B45309",
                EmailSendStatus.BlockedDuplicate => "#B45309",
                _ => "#B91C1C"
            };

            var userLabel = string.IsNullOrWhiteSpace(latest.UserName) ? "usuário não identificado" : latest.UserName;
            LastEmailStatusText.Text = $"Último envio: {latest.CreatedAt:dd/MM/yyyy HH:mm} | {statusText} | {userLabel}";
            LastEmailStatusText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        }

        private async Task ExportReportPdfAsync(string outputPath)
        {
            if (!_webViewManager.IsInitialized)
            {
                throw new InvalidOperationException("WebView não está pronta para exportar o PDF.");
            }

            await _webViewManager.ExportCurrentPageToPdfAsync(outputPath);
        }

        private bool IsPreviewMode()
        {
            try
            {
                var session = _midnightRepo.GetSession(_reportDate);
                return !session.sessionId.HasValue || !session.isCompleted;
            }
            catch
            {
                return true;
            }
        }

        private void UpdatePreviewModeUI()
        {
            if (PreviewModeBadge == null || PrintButton == null || EmailButton == null)
                return;

            bool isPreview = IsPreviewMode();
            
            // Mostrar/ocultar badge de preview
            PreviewModeBadge.Visibility = isPreview ? Visibility.Visible : Visibility.Collapsed;
            
            // Desabilitar visualmente os botões quando em modo preview
            if (isPreview)
            {
                PrintButton.Opacity = 0.5;
                PrintButton.Cursor = System.Windows.Input.Cursors.No;
                EmailButton.Opacity = 0.5;
                EmailButton.Cursor = System.Windows.Input.Cursors.No;
            }
            else
            {
                PrintButton.Opacity = 1.0;
                PrintButton.Cursor = System.Windows.Input.Cursors.Hand;
                EmailButton.Opacity = 1.0;
                EmailButton.Cursor = System.Windows.Input.Cursors.Hand;
            }
        }

        private string ComposeRdoWithLogbookIfNeeded(string baseHtml)
        {
            if (string.IsNullOrWhiteSpace(baseHtml))
                return baseHtml;

            if (_reportType == ReportType.CorporateRDO)
                return InjectCorporateImportantOccurrences(baseHtml);

            if (_reportType != ReportType.StandardRDO)
                return baseHtml;

            if (baseHtml.Contains("id=\"data_operacional\"", StringComparison.OrdinalIgnoreCase)
                && baseHtml.Contains("RDT - RELATÓRIO DIÁRIO DE TURNO", StringComparison.OrdinalIgnoreCase))
            {
                return baseHtml;
            }

            var events = _logbookRepository.GetByOperationalDate(_reportDate);
            var logbookHtml = _logbookRenderService.BuildHtmlFragment(_reportDate, events);

            if (string.IsNullOrWhiteSpace(logbookHtml))
                return baseHtml;

            const string separator = "<div style='margin-top:8px;'></div>";
            return $"{baseHtml}{Environment.NewLine}{separator}{Environment.NewLine}{logbookHtml}";
        }

        private string InjectCorporateImportantOccurrences(string baseHtml)
        {
            if (baseHtml.Contains("id=\"rdo-occurrences-importantes\"", StringComparison.OrdinalIgnoreCase))
                return baseHtml;

            var events = _logbookRepository.GetByOperationalDate(_reportDate);
            var accidentEvents = events
                .Where(IsAccidentEvent)
                .OrderBy(e => ParseEventHour(e.HoraEvento))
                .ThenBy(e => e.Id)
                .ToList();

            var occurrencesHtml = BuildCorporateImportantOccurrencesHtml(accidentEvents);
            const string sectionHeaderPattern = "(<div\\s+class=\\\"sub-header\\\">\\s*6\\.\\s*2\\s*OCORRENCIAS IMPORTANTES\\s*</div>)";

            if (Regex.IsMatch(baseHtml, sectionHeaderPattern, RegexOptions.IgnoreCase))
            {
                return Regex.Replace(
                    baseHtml,
                    sectionHeaderPattern,
                    $"$1{Environment.NewLine}{occurrencesHtml}",
                    RegexOptions.IgnoreCase);
            }

            return $"{baseHtml}{Environment.NewLine}{occurrencesHtml}";
        }

        private static bool IsAccidentEvent(LogbookEvent item)
        {
            var eventType = item?.TipoEvento?.Trim() ?? string.Empty;
            return string.Equals(eventType, LogbookEventTypes.Acidente, StringComparison.OrdinalIgnoreCase)
                || string.Equals(eventType, LogbookEventTypes.SinistroLegacy, StringComparison.OrdinalIgnoreCase);
        }

        private static TimeSpan ParseEventHour(string? value)
        {
            if (TimeSpan.TryParse(value, out var ts))
                return ts;

            return TimeSpan.MaxValue;
        }

        private static string BuildCorporateImportantOccurrencesHtml(IReadOnlyList<LogbookEvent> accidentEvents)
        {
            if (accidentEvents == null || accidentEvents.Count == 0)
            {
                return "<table style=\"width: 100%;\" id=\"rdo-occurrences-importantes\"><tbody><tr><td class=\"input-cell\">Nenhum evento a relatar</td></tr></tbody></table>";
            }

            var rows = string.Join(
                Environment.NewLine,
                accidentEvents.Select(item =>
                {
                    var hora = string.IsNullOrWhiteSpace(item.HoraEvento) ? "--:--" : item.HoraEvento.Trim();
                    var turno = string.IsNullOrWhiteSpace(item.TurnoCodigo) ? "-" : item.TurnoCodigo.Trim();
                    var turma = string.IsNullOrWhiteSpace(item.TurmaCodigo) ? "-" : item.TurmaCodigo.Trim();
                    var descricao = string.IsNullOrWhiteSpace(item.Descricao) ? "Sem descrição" : item.Descricao.Trim();
                    var line = $"{hora} | Turno {turno} | Turma {turma} | {descricao}";

                    return $"<tr><td class=\"input-cell\">{WebUtility.HtmlEncode(line)}</td></tr>";
                }));

            return $"<table style=\"width: 100%;\" id=\"rdo-occurrences-importantes\"><tbody>{Environment.NewLine}{rows}{Environment.NewLine}</tbody></table>";
        }

        private string NormalizeRdoHtmlForDisplayAndPrint(string html)
        {
            if (string.IsNullOrWhiteSpace(html))
                return html;

            var normalized = html;

            if (_htmlFileName.Equals("RDO.html", StringComparison.OrdinalIgnoreCase))
            {
                normalized = Regex.Replace(
                    normalized,
                    @"<div\s+class=\""date-col-(geracao|potencia|vazio|horimetro|var)\""[^>]*>.*?</div>",
                    string.Empty,
                    RegexOptions.IgnoreCase | RegexOptions.Singleline);

                normalized = Regex.Replace(
                    normalized,
                    @"document\.getElementById\(\""data-atual\""\)\.textContent\s*=\s*.*?;",
                    string.Empty,
                    RegexOptions.IgnoreCase);

                normalized = Regex.Replace(
                    normalized,
                    @"document\.getElementById\(\""data-anterior\""\)\.textContent\s*=\s*.*?;",
                    string.Empty,
                    RegexOptions.IgnoreCase);
            }

                    normalized = ApplyConfiguredLogo(normalized);

            normalized = Regex.Replace(
                normalized,
                @"<div\s+class=\""page-break\""\s*></div>",
                string.Empty,
                RegexOptions.IgnoreCase);

            if (!normalized.Contains("id=\"rdo-runtime-print-style\"", StringComparison.OrdinalIgnoreCase))
            {
                var pageSize = _htmlFileName.Equals("RDO.html", StringComparison.OrdinalIgnoreCase)
                    ? "A4 landscape"
                    : "A4";

                var runtimeStyle = $@"<style id=""rdo-runtime-print-style"">
@media print {{
    @page {{ size: {pageSize}; margin: 0.5cm; }}
    table {{ width: 100% !important; table-layout: fixed !important; }}
    .page-break {{ page-break-after: auto !important; break-after: auto !important; }}
    .section-header, .sub-header, .section-title {{
        page-break-after: avoid !important;
        break-after: avoid-page !important;
    }}
    table, thead, tbody, tr {{
        page-break-inside: auto !important;
        break-inside: auto !important;
    }}
    tr {{
        page-break-inside: avoid !important;
        break-inside: avoid-page !important;
    }}
    th, td {{
        overflow: visible !important;
        white-space: normal !important;
        overflow-wrap: anywhere !important;
        word-break: break-word !important;
        line-height: 1.12 !important;
        height: auto !important;
    }}
    th {{
        font-size: 6pt !important;
        padding: 1px 2px !important;
        white-space: nowrap !important;
        overflow-wrap: normal !important;
        word-break: keep-all !important;
    }}
    .label-cell, .row-label {{
        white-space: normal !important;
        word-break: break-word !important;
    }}
}}
</style>";

                if (normalized.Contains("</head>", StringComparison.OrdinalIgnoreCase))
                {
                    normalized = Regex.Replace(
                        normalized,
                        "</head>",
                        runtimeStyle + Environment.NewLine + "</head>",
                        RegexOptions.IgnoreCase);
                }
                else
                {
                    normalized = runtimeStyle + Environment.NewLine + normalized;
                }
            }

            return normalized;
        }

        private string ApplyConfiguredLogo(string html)
        {
            var logoSrc = GetCompanyLogoImageSource();
            if (string.IsNullOrWhiteSpace(logoSrc))
            {
                if (_reportType == ReportType.CorporateRDO
                    || _htmlFileName.Equals("RDO_CORPORATIVO.html", StringComparison.OrdinalIgnoreCase))
                {
                    var withoutPlaceholder = html.Replace("__LOGO_HTML__", string.Empty, StringComparison.OrdinalIgnoreCase);
                    withoutPlaceholder = Regex.Replace(
                        withoutPlaceholder,
                        @"<div\s+class=\""logo-box\""[^>]*>\s*</div>",
                        string.Empty,
                        RegexOptions.IgnoreCase | RegexOptions.Singleline);
                    return withoutPlaceholder;
                }

                return html;
            }

            var result = html;

            result = Regex.Replace(
                result,
                @"<div\s+class=\""logo-box\""[^>]*>.*?</div>",
                $"<div class=\"logo-box\"><img src=\"{logoSrc}\" alt=\"Logo Empresa\" /></div>",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);

            result = Regex.Replace(
                result,
                @"<div\s+class=\""logo-placeholder\""[^>]*>.*?</div>",
                $"<div class=\"logo-placeholder\"><img src=\"{logoSrc}\" alt=\"Logo Empresa\" /></div>",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);

            if (!result.Contains("id=\"rdo-runtime-logo-style\"", StringComparison.OrdinalIgnoreCase))
            {
                var logoStyle = @"<style id=""rdo-runtime-logo-style"">
.logo-box,
.logo-placeholder {
    background: transparent !important;
    border: none !important;
    padding: 0 !important;
    align-self: center !important;
    overflow: hidden !important;
    display: flex !important;
    align-items: center !important;
    justify-content: center !important;
}

.header-main {
    padding-top: 6px !important;
    padding-bottom: 6px !important;
    min-height: 72px !important;
}

.header-main .logo-box {
    width: 104px !important;
    height: 64px !important;
    min-height: 64px !important;
    padding: 2px 0 !important;
    flex-shrink: 0 !important;
}

.header-container {
    align-items: center !important;
    min-height: 74px !important;
}

.header-container .logo-placeholder {
    width: 108px !important;
    height: 66px !important;
    min-height: 66px !important;
    padding: 2px 0 !important;
    flex-shrink: 0 !important;
}

.main-title {
    padding-top: 0 !important;
}

.logo-box img,
.logo-placeholder img {
    width: 100%;
    height: 100%;
    object-fit: contain;
    object-position: center center;
    display: block;
}
</style>";

                if (result.Contains("</head>", StringComparison.OrdinalIgnoreCase))
                {
                    result = Regex.Replace(result, "</head>", logoStyle + Environment.NewLine + "</head>", RegexOptions.IgnoreCase);
                }
                else
                {
                    result = logoStyle + Environment.NewLine + result;
                }
            }

            return result;
        }

        private string? GetCompanyLogoImageSource()
        {
            try
            {
                byte[]? logoData = null;

                // Prioridade 1: Carregar logo do banco de dados
                if (_companyLogoRepository.HasActiveLogo())
                {
                    logoData = _companyLogoRepository.GetActiveLogo();
                }

                // Prioridade 2: Fallback para arquivo (compatibilidade com versões anteriores)
                if (logoData == null || logoData.Length == 0)
                {
                    var logoPath = _appSettingsRepository.GetCompanyLogoPath();
                    if (!string.IsNullOrWhiteSpace(logoPath) && File.Exists(logoPath))
                    {
                        try
                        {
                            logoData = File.ReadAllBytes(logoPath);
                        }
                        catch
                        {
                            logoData = null;
                        }
                    }
                }

                if (logoData == null || logoData.Length == 0)
                    return null;

                // Processar imagem com redimensionamento e crop
                return ProcessLogoImageData(logoData);
            }
            catch
            {
                return null;
            }
        }

        private string? ProcessLogoImageData(byte[] logoData)
        {
            try
            {
                using var stream = new MemoryStream(logoData);
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var frame = decoder.Frames[0];

                BitmapSource normalizedFrame = frame;
                try
                {
                    var converted = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
                    var width = converted.PixelWidth;
                    var height = converted.PixelHeight;
                    var stride = width * 4;
                    var pixels = new byte[stride * height];
                    converted.CopyPixels(pixels, stride, 0);

                    var minX = width;
                    var minY = height;
                    var maxX = -1;
                    var maxY = -1;

                    for (var y = 0; y < height; y++)
                    {
                        var rowOffset = y * stride;
                        for (var x = 0; x < width; x++)
                        {
                            var alpha = pixels[rowOffset + (x * 4) + 3];
                            if (alpha <= 10)
                                continue;

                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }

                    if (maxX >= 0 && maxY >= 0)
                    {
                        var cropWidth = maxX - minX + 1;
                        var cropHeight = maxY - minY + 1;

                        if (cropWidth > 0 && cropHeight > 0
                            && (cropWidth < frame.PixelWidth || cropHeight < frame.PixelHeight))
                        {
                            normalizedFrame = new CroppedBitmap(frame, new Int32Rect(minX, minY, cropWidth, cropHeight));
                        }
                    }
                }
                catch
                {
                    normalizedFrame = frame;
                }

                const int maxHeaderPixels = 320;
                var scaleX = normalizedFrame.PixelWidth > maxHeaderPixels ? (double)maxHeaderPixels / normalizedFrame.PixelWidth : 1.0;
                var scaleY = normalizedFrame.PixelHeight > maxHeaderPixels ? (double)maxHeaderPixels / normalizedFrame.PixelHeight : 1.0;
                var scale = Math.Min(scaleX, scaleY);

                BitmapSource outputSource = normalizedFrame;
                if (scale < 1.0)
                {
                    outputSource = new TransformedBitmap(normalizedFrame, new ScaleTransform(scale, scale));
                }

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(outputSource));

                using var ms = new MemoryStream();
                encoder.Save(ms);
                var base64 = Convert.ToBase64String(ms.ToArray());
                return $"data:image/png;base64,{base64}";
            }
            catch
            {
                return null;
            }
        }
    }
}
