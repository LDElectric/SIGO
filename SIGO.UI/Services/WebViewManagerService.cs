using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Web.WebView2.Core;

namespace SIGO.UI.Services
{
    /// <summary>
    /// Gerenciador singleton de WebView compartilhada.
    /// Evita reinicializar o Chromium embedding toda vez que o RDO é acessado.
    /// Mantém uma única instância viva durante toda a sessão.
    /// </summary>
    public class WebViewManagerService
    {
        private static WebViewManagerService? _instance;
        private static readonly object _instanceLock = new object();
        private WebView2? _webView;
        private bool _isInitialized = false;
        private readonly object _initLock = new object();

        public static string GetUserDataFolderPath()
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
            {
                localAppData = AppDomain.CurrentDomain.BaseDirectory;
            }

            var path = Path.Combine(localAppData, "SIGO", "WebView2");
            Directory.CreateDirectory(path);
            return path;
        }

        public static Task<CoreWebView2Environment> CreateDefaultEnvironmentAsync()
        {
            var userDataFolder = GetUserDataFolderPath();
            return CoreWebView2Environment.CreateAsync(null, userDataFolder);
        }

        /// <summary>
        /// Singleton pattern: obtém a instância única do gerenciador
        /// </summary>
        public static WebViewManagerService Instance
        {
            get
            {
                if (_instance == null)
                {
                    lock (_instanceLock)
                    {
                        if (_instance == null)
                        {
                            _instance = new WebViewManagerService();
                        }
                    }
                }
                return _instance;
            }
        }

        /// <summary>
        /// Obtém a WebView gerenciada. Se ainda não foi inicializada, retorna null.
        /// Use InitializeAsync() para inicializar antes de usar.
        /// </summary>
        public WebView2? WebView
        {
            get { return _webView; }
        }

        /// <summary>
        /// Flag indicando se a WebView está pronta para uso
        /// </summary>
        public bool IsInitialized
        {
            get { return _isInitialized; }
        }

        /// <summary>
        /// Define a instância de WebView quando é criada.
        /// Permite alternar entre múltiplas WebViews (útil para navegação entre páginas).
        /// </summary>
        public void SetWebView(WebView2 webView)
        {
            if (webView == null)
            {
                System.Diagnostics.Debug.WriteLine("[WebViewManagerService] ERRO: Tentativa de registrar WebView nula.");
                return;
            }

            // Se é a mesma WebView, não faz nada
            if (_webView == webView)
            {
                return;
            }

            // Se é uma WebView diferente (navegação para outra página), registra a nova
            if (_webView != null && _webView != webView)
            {
                System.Diagnostics.Debug.WriteLine("[WebViewManagerService] ⚠️ Alternando para nova instância de WebView (navegação entre páginas).");
                _isInitialized = false; // Reset para reinicializar na nova WebView
            }

            _webView = webView;
            System.Diagnostics.Debug.WriteLine("[WebViewManagerService] ✓ WebView definida e pronta para inicialização.");
        }

        /// <summary>
        /// Inicializa a WebView de forma assíncrona.
        /// Configura os settings e a deixa pronta para receber conteúdo HTML.
        /// Deve ser chamado uma única vez após SetWebView().
        /// </summary>
        public async Task InitializeAsync()
        {
            lock (_initLock)
            {
                if (_isInitialized)
                {
                    System.Diagnostics.Debug.WriteLine("[WebViewManagerService] WebView já foi inicializada. Pulando re-inicialização.");
                    return;
                }

                if (_webView == null)
                {
                    throw new InvalidOperationException("WebView não foi definida. Chame SetWebView() antes de InitializeAsync()");
                }
            }

            try
            {
                System.Diagnostics.Debug.WriteLine("[WebViewManagerService] Iniciando inicialização assíncrona da WebView2...");

                // Garantir que CoreWebView2 está disponível
                System.Diagnostics.Debug.WriteLine("[WebViewManagerService] Chamando EnsureCoreWebView2Async com userData em LocalAppData...");
                var env = await CreateDefaultEnvironmentAsync();
                await _webView.EnsureCoreWebView2Async(env);
                System.Diagnostics.Debug.WriteLine("[WebViewManagerService] EnsureCoreWebView2Async completado.");

                // Configurações para comportamento profissional
                _webView.CoreWebView2.Settings.IsZoomControlEnabled = false;
                _webView.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = false;
                _webView.DefaultBackgroundColor = Color.White;
                System.Diagnostics.Debug.WriteLine("[WebViewManagerService] Settings configuradas.");

                lock (_initLock)
                {
                    _isInitialized = true;
                }

                System.Diagnostics.Debug.WriteLine("[WebViewManagerService] ✓ WebView inicializada com sucesso e pronta para uso.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[WebViewManagerService] ✗ ERRO durante inicialização: {ex.GetType().Name}: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"[WebViewManagerService] Stack: {ex.StackTrace}");
                throw;
            }
        }

        /// <summary>
        /// Injeta HTML na WebView.
        /// Use esta método para trocar o conteúdo sem reinicializar Chromium.
        /// </summary>
        public void LoadHtml(string htmlContent)
        {
            if (!_isInitialized || _webView?.CoreWebView2 == null)
            {
                throw new InvalidOperationException("WebView não foi inicializada. Chame InitializeAsync() primeiro.");
            }

            try
            {
                _webView.NavigateToString(htmlContent);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[WebViewManagerService] Erro ao carregar HTML: {ex.Message}");
                throw;
            }
        }

        public async Task LoadHtmlAndWaitAsync(string htmlContent, int timeoutMs = 15000)
        {
            if (!_isInitialized || _webView?.CoreWebView2 == null)
            {
                throw new InvalidOperationException("WebView não foi inicializada. Chame InitializeAsync() primeiro.");
            }

            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Handler(object? sender, CoreWebView2NavigationCompletedEventArgs args)
            {
                if (args.IsSuccess)
                {
                    tcs.TrySetResult(true);
                }
                else
                {
                    tcs.TrySetException(new InvalidOperationException($"Falha na navegação WebView2. Status={args.WebErrorStatus}"));
                }
            }

            try
            {
                _webView.CoreWebView2.NavigationCompleted += Handler;
                _webView.NavigateToString(htmlContent);

                var completed = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs));
                if (completed != tcs.Task)
                {
                    throw new TimeoutException($"WebView2 não concluiu a navegação em {timeoutMs}ms.");
                }

                await tcs.Task;
            }
            finally
            {
                if (_webView?.CoreWebView2 != null)
                {
                    _webView.CoreWebView2.NavigationCompleted -= Handler;
                }
            }
        }

        /// <summary>
        /// Executa JavaScript na WebView
        /// </summary>
        public async Task<string> ExecuteScriptAsync(string script)
        {
            if (!_isInitialized || _webView?.CoreWebView2 == null)
            {
                throw new InvalidOperationException("WebView não foi inicializada.");
            }

            try
            {
                return await _webView.ExecuteScriptAsync(script);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[WebViewManagerService] Erro ao executar script: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Exporta o conteúdo atual da WebView para PDF.
        /// </summary>
        public async Task ExportCurrentPageToPdfAsync(string outputFilePath)
        {
            if (!_isInitialized || _webView?.CoreWebView2 == null)
            {
                throw new InvalidOperationException("WebView não foi inicializada.");
            }

            var directory = System.IO.Path.GetDirectoryName(outputFilePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                System.IO.Directory.CreateDirectory(directory);
            }

            await EnsurePrintFidelityStylesAsync();

            var settings = _webView.CoreWebView2.Environment.CreatePrintSettings();
            settings.ShouldPrintBackgrounds = true;
            settings.ShouldPrintHeaderAndFooter = false;
            settings.ScaleFactor = 1.0;

            var ok = await _webView.CoreWebView2.PrintToPdfAsync(outputFilePath, settings);
            if (!ok)
            {
                throw new InvalidOperationException("Falha ao exportar PDF com WebView2.");
            }
        }

        /// <summary>
        /// Prepara o documento para impressão com fidelidade visual.
        /// Deve ser chamado antes de acionar window.print().
        /// </summary>
        public async Task PrepareCurrentPageForPrintAsync()
        {
            if (!_isInitialized || _webView?.CoreWebView2 == null)
            {
                throw new InvalidOperationException("WebView não foi inicializada.");
            }

            await EnsurePrintFidelityStylesAsync();
        }

        private async Task EnsurePrintFidelityStylesAsync()
        {
            await _webView!.ExecuteScriptAsync(@"(function(){
                const id = 'rdo-print-fidelity-style';
                if (document.getElementById(id)) return;
                const s = document.createElement('style');
                s.id = id;
                s.textContent = `
                    html, body {
                        -webkit-print-color-adjust: exact !important;
                        print-color-adjust: exact !important;
                    }
                    * {
                        -webkit-print-color-adjust: exact !important;
                        print-color-adjust: exact !important;
                    }
                `;
                document.head.appendChild(s);
            })();");
        }

        /// <summary>
        /// Define o fator de zoom da WebView
        /// </summary>
        public void SetZoom(double factor)
        {
            if (_webView == null)
                return;

            _webView.ZoomFactor = Math.Max(0.2, factor); // Mínimo 20%
        }

        /// <summary>
        /// Obtém o fator de zoom atual
        /// </summary>
        public double GetZoom()
        {
            return _webView?.ZoomFactor ?? 1.0;
        }
    }
}
