using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using SIGO.Auth.Services;
using SIGO.Data;
using SIGO.Data.Repositories;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using SIGO.UI.Navigation;
using SIGO.UI.Controls;
using SIGO.UI.Services;
using System.Threading.Tasks;
namespace SIGO.UI.Views
{
    /// <summary>
    /// Dashboard principal com navegação para todas as telas do sistema
    /// </summary>
    public partial class DashboardPage : Page
    {
        private readonly SessionManager _sessionManager;
        private readonly PermissionService _permissionService;
        private readonly DatabaseManager _db;
        private readonly AuthenticationService _authService;
        private readonly AppSettingsRepository _appSettingsRepository;
        private readonly CompanyLogoRepository _companyLogoRepository;
        private DispatcherTimer? _clockTimer;
        private ScreenNavigationManager _navigationManager;
        private Dictionary<string, StackPanel> _categoryContainers = new Dictionary<string, StackPanel>();
        private Dictionary<string, bool> _expandedCategories = new Dictionary<string, bool>();
        private Guid? _pendingNavigationId;


        public DashboardPage(SessionManager sessionManager, PermissionService permissionService, DatabaseManager db, AuthenticationService authService)
        {
            InitializeComponent();
            _sessionManager = sessionManager;
            _permissionService = permissionService;
            _db = db;
            _authService = authService;
            _appSettingsRepository = new AppSettingsRepository(_db);
            _companyLogoRepository = new CompanyLogoRepository(_db);
            _navigationManager = new ScreenNavigationManager(db);

            InitializeDashboard();
        }

        private void InitializeDashboard()
        {
            ContentFrame.Navigated += ContentFrame_Navigated;
            Unloaded += DashboardPage_Unloaded;
            CompanyInfoChangeNotifier.CompanyNameSaved += OnCompanyNameSaved;
            LoadHeaderLogo();
            BackupStatusService.Instance.Initialize(_db);

            // Exibir dados da sessão
            var session = _sessionManager.CurrentSession;
            if (session != null)
            {
                UserNameDisplay.Text = $"Usuário: {session.FullName}";
            }

            // Criar menu de navegação
            CreateMenuItems();

            // Data Operacional no header (atualizada em tempo real)
            UpdateCurrentDateTime();
            UpdateFooterCompanyName();
            UpdateFooterVersion();
            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            _clockTimer.Tick += (s, e) =>
            {
                UpdateCurrentDateTime();
                UpdateFooterCompanyName();
                UpdateFooterVersion();
            };
            _clockTimer.Start();

            // Navegar para primeira tela
            NavigateWithProfiling(() => new HomeScreenPage(), "home:init");
        }

        private void DashboardPage_Unloaded(object sender, RoutedEventArgs e)
        {
            CompanyInfoChangeNotifier.CompanyNameSaved -= OnCompanyNameSaved;
            Unloaded -= DashboardPage_Unloaded;
        }

        private void OnCompanyNameSaved(string? companyName)
        {
            if (FooterCompanyText == null)
            {
                return;
            }

            var trimmedName = (companyName ?? string.Empty).Trim();
            FooterCompanyText.Text = string.IsNullOrWhiteSpace(trimmedName)
                ? "SIGO © 2026"
                : $"SIGO © 2026 - {trimmedName}";
        }

        private async void RetryBackupButton_Click(object sender, RoutedEventArgs e)
        {
            await BackupStatusService.Instance.RetryAsync();
        }

        private void LoadHeaderLogo()
        {
            try
            {
                // Tentar carregar logo do banco de dados
                if (_companyLogoRepository.HasActiveLogo())
                {
                    var logoData = _companyLogoRepository.GetActiveLogo();
                    var processed = BuildProcessedHeaderLogo(logoData);
                    if (processed != null)
                    {
                        HeaderLogoImage.Source = processed;
                        return;
                    }
                }

                // Fallback: Tentar carregar logo do arquivo (compatibilidade com versões anteriores)
                var configuredLogoPath = _appSettingsRepository.GetCompanyLogoPath();
                if (!string.IsNullOrWhiteSpace(configuredLogoPath) && File.Exists(configuredLogoPath))
                {
                    try
                    {
                        var logoData = File.ReadAllBytes(configuredLogoPath);
                        var processed = BuildProcessedHeaderLogo(logoData);
                        if (processed != null)
                        {
                            HeaderLogoImage.Source = processed;
                            return;
                        }

                        var bitmap = new BitmapImage(new Uri(configuredLogoPath, UriKind.Absolute));
                        bitmap.Freeze();
                        HeaderLogoImage.Source = bitmap;
                        return;
                    }
                    catch
                    {
                        // Se falhar ao carregar do arquivo, continua para fallback
                    }
                }
            }
            catch
            {
            }

            // Sem logo embutida por padrão: instalação limpa inicia sem logomarca.
            HeaderLogoImage.Source = null;
        }

        private static BitmapSource? BuildProcessedHeaderLogo(byte[]? logoData)
        {
            if (logoData == null || logoData.Length == 0)
                return null;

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

                // Evita downsample agressivo e mantém boa nitidez no header.
                const int maxHeaderPixels = 512;
                var scaleX = normalizedFrame.PixelWidth > maxHeaderPixels ? (double)maxHeaderPixels / normalizedFrame.PixelWidth : 1.0;
                var scaleY = normalizedFrame.PixelHeight > maxHeaderPixels ? (double)maxHeaderPixels / normalizedFrame.PixelHeight : 1.0;
                var scale = Math.Min(scaleX, scaleY);

                BitmapSource outputSource = normalizedFrame;
                if (scale < 1.0)
                {
                    outputSource = new TransformedBitmap(normalizedFrame, new ScaleTransform(scale, scale));
                }

                outputSource.Freeze();
                return outputSource;
            }
            catch
            {
                return null;
            }
        }

        private void UpdateFooterCompanyName()
        {
            try
            {
                if (FooterCompanyText == null)
                {
                    return;
                }

                var companyName = (_appSettingsRepository.GetCompanyName() ?? string.Empty).Trim();
                FooterCompanyText.Text = string.IsNullOrWhiteSpace(companyName)
                    ? "SIGO © 2026"
                    : $"SIGO © 2026 - {companyName}";
            }
            catch
            {
                // Mantem valor atual do footer em caso de erro de leitura.
            }
        }

        private void UpdateFooterVersion()
        {
            try
            {
                if (FooterVersionText == null)
                {
                    return;
                }

                var informational = (Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly())
                    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                    .InformationalVersion;

                var version = string.IsNullOrWhiteSpace(informational)
                    ? "1.9"
                    : informational;

                FooterVersionText.Text = $" | Versão V{version}";
            }
            catch
            {
                // Mantem valor atual do footer em caso de erro de leitura.
            }
        }

        private void ContentFrame_Navigated(object sender, System.Windows.Navigation.NavigationEventArgs e)
        {
            if (_pendingNavigationId.HasValue)
            {
                NavigationPerformanceProfiler.MarkNavigated(_pendingNavigationId.Value);
            }
        }

        private void CreateMenuItems()
        {
            MenuItems.Children.Clear();
            _categoryContainers.Clear();

            // Home
            var homeItem = CreateMenuItem("📊 Home", "home");
            homeItem.MouseLeftButtonUp += (s, e) => NavigateWithProfiling(() => new HomeScreenPage(), "home:menu");
            MenuItems.Children.Add(homeItem);

            MenuItems.Children.Add(CreateSeparator());

            // Agrupar telas por categoria
            var grouped = ScreenNavigationManager.ScreenDefinitions
                .OrderBy(s => s.Priority)
                .GroupBy(s => s.Category)
                .OrderBy(g => ScreenNavigationManager.ScreenDefinitions
                    .Where(s => s.Category == g.Key)
                    .Min(s => s.Priority));

            foreach (var group in grouped)
            {
                string categoryName = group.Key;
                
                // Criar container para os itens da categoria
                var categoryContainer = new StackPanel
                {
                    Visibility = Visibility.Collapsed,
                    Tag = $"category_{categoryName}"
                };
                _categoryContainers[categoryName] = categoryContainer;
                _expandedCategories[categoryName] = false; // Inicialmente colapsado

                // Cabeçalho clicável de categoria
                var categoryHeader = CreateCategoryHeader(categoryName);
                categoryHeader.MouseLeftButtonUp += (s, e) => ToggleCategoryExpanded(categoryName);
                MenuItems.Children.Add(categoryHeader);

                // Itens da categoria
                foreach (var screen in group.OrderBy(s => s.Priority))
                {
                    var item = CreateMenuItem(screen.MenuName, screen.Id);
                    var screenDef = screen;
                    item.MouseLeftButtonUp += (s, e) => NavigateToScreen(screenDef);
                    categoryContainer.Children.Add(item);
                }

                MenuItems.Children.Add(categoryContainer);
                MenuItems.Children.Add(CreateSeparator());
            }
        }

        private TextBlock CreateCategoryHeader(string categoryName)
        {
            var header = new TextBlock
            {
                Text = $"▶ {categoryName}",
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 140, 0)),
                Margin = new Thickness(16, 12, 16, 8),
                Cursor = System.Windows.Input.Cursors.Hand,
                Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 245, 245)),
                Padding = new Thickness(8, 6, 8, 6),
                Tag = categoryName
            };

            // Efeito hover
            header.MouseEnter += (s, e) =>
            {
                header.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(238, 238, 238));
            };

            header.MouseLeave += (s, e) =>
            {
                header.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 245, 245));
            };

            return header;
        }

        private void ToggleCategoryExpanded(string categoryName)
        {
            if (_categoryContainers.TryGetValue(categoryName, out var container))
            {
                bool isExpanded = _expandedCategories[categoryName];
                _expandedCategories[categoryName] = !isExpanded;

                if (isExpanded)
                {
                    // Colapsar
                    container.Visibility = Visibility.Collapsed;
                    UpdateCategoryHeaderIcon(categoryName, false);
                }
                else
                {
                    // Expandir
                    container.Visibility = Visibility.Visible;
                    UpdateCategoryHeaderIcon(categoryName, true);
                }
            }
        }

        private void UpdateCategoryHeaderIcon(string categoryName, bool isExpanded)
        {
            // Encontrar o TextBlock do cabeçalho e atualizar o ícone
            foreach (var child in MenuItems.Children)
            {
                if (child is TextBlock header && header.Tag?.ToString() == categoryName)
                {
                    header.Text = isExpanded ? $"▼ {categoryName}" : $"▶ {categoryName}";
                    break;
                }
            }
        }

        private StackPanel CreateMenuItem(string text, string tag)
        {
            var item = new StackPanel
            {
                Height = 40,
                Margin = new Thickness(16, 8, 16, 8),
                Background = Brushes.White,
                Cursor = System.Windows.Input.Cursors.Hand,
                    Tag = tag
            };

            item.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = 12,
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 0, 0)),
                VerticalAlignment = VerticalAlignment.Center
            });

            // Efeito hover
            item.MouseEnter += (s, e) =>
            {
                item.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 230, 204)); // VeryLightOrange
            };

            item.MouseLeave += (s, e) =>
            {
                item.Background = Brushes.White;
            };

            return item;
        }

        private Separator CreateSeparator()
        {
            return new Separator
            {
                Margin = new Thickness(16, 8, 16, 8),
                Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(204, 204, 204))
            };
        }

        private void NavigateToScreen(ScreenDefinition screen)
        {
            try
            {
                NavigateWithProfiling(
                    () => _navigationManager.GetPageForScreen(screen),
                    $"screen:{screen.Id}",
                    screen.MenuName);
            }
            catch (Exception ex)
            {
                SelectableMessageBox.Show($"Erro ao navegar para {screen.MenuName}:\n{ex.Message}", "Erro");
            }
        }

        private async void NavigateWithProfiling(Func<Page?> pageFactory, string route, string menuName = "")
        {
            var navigationId = NavigationPerformanceProfiler.Start(route);
            var sw = Stopwatch.StartNew();

            string loadingText = string.IsNullOrEmpty(menuName) ? "Carregando tela..." : $"Carregando {menuName}...";
            LoadingService.Instance.StartLoading(loadingText);
            
            // Força a renderização do Loading Overlay antes de construir a página
            await Task.Delay(50);

            try
            {
                var page = pageFactory();
                NavigationPerformanceProfiler.MarkPageCreated(
                    navigationId,
                    sw.ElapsedMilliseconds,
                    page?.GetType().Name ?? "(null)");

                if (page == null)
                {
                    NavigationPerformanceProfiler.MarkFailed(navigationId, "Página retornou null");
                    SelectableMessageBox.Show("Página não implementada para este menu.", "Informação");
                    LoadingService.Instance.StopLoading();
                    return;
                }

                RoutedEventHandler? loadedHandler = null;
                loadedHandler = (s, e) =>
                {
                    page.Loaded -= loadedHandler;
                    NavigationPerformanceProfiler.MarkLoaded(navigationId);
                    
                    // Esconde após a página estar carregada totalmente
                    LoadingService.Instance.StopLoading();
                };
                page.Loaded += loadedHandler;

                _pendingNavigationId = navigationId;
                ContentFrame.Navigate(page);
            }
            catch (Exception ex)
            {
                NavigationPerformanceProfiler.MarkFailed(navigationId, ex.Message);
                LoadingService.Instance.StopLoading();
                throw;
            }
        }

        private void StartClock()
        {
            _clockTimer = new DispatcherTimer();
            _clockTimer.Interval = TimeSpan.FromSeconds(1);
            _clockTimer.Tick += (s, e) =>
            {
                CurrentDateTime.Text = DateTime.Now.ToString("dddd, dd/MM/yyyy - HH:mm:ss");
            };
            _clockTimer.Start();
            CurrentDateTime.Text = DateTime.Now.ToString("dddd, dd/MM/yyyy - HH:mm:ss");
        }

        private void LogoutButton_Click(object sender, RoutedEventArgs e)
        {
            if (_clockTimer != null)
            {
                _clockTimer.Stop();
            }
            
            // Derrubar todas as janelas do Módulo SADO em segundo plano
            CloseAllSadoWindows();

            _sessionManager.EndSession();

            var hostWindow = Window.GetWindow(this);
            var navigateToLogin = hostWindow?.GetType().GetMethod("NavigateToLogin");
            if (navigateToLogin != null)
            {
                navigateToLogin.Invoke(hostWindow, null);
                return;
            }

            NavigationService?.Navigate(new LoginPage(_authService, _sessionManager));
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            NavigateWithProfiling(() => new SettingsPage(), "settings");
        }

        private void SadoButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Verifica se já existe uma instância aberta (Singleton Visual)
                var existingSado = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w is SadoWindow);
                
                if (existingSado != null)
                {
                    if (existingSado.WindowState == WindowState.Minimized)
                        existingSado.WindowState = WindowState.Maximized;
                    
                    existingSado.Activate();
                    existingSado.Focus();
                }
                else
                {
                    var sadoWindow = new SadoWindow();
                    // SADO precisa ser uma janela de topo para exibir ícone próprio na barra do Windows.
                    sadoWindow.Show();
                }
            }
            catch (Exception ex)
            {
                SelectableMessageBox.Show($"Falha ao iniciar o módulo analítico SADO:\n{ex.Message}", "Erro");
            }
        }

        private static void CloseAllSadoWindows()
        {
            var sadoWindows = Application.Current.Windows
                .OfType<Window>()
                .Where(w => w is SadoWindow)
                .ToList();

            foreach (var sado in sadoWindows)
            {
                if (sado.IsVisible)
                    sado.Close();
            }
        }

        private void GuideButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var guideWindow = new GuideWindow();
                guideWindow.Show();
            }
            catch (Exception ex)
            {
                SelectableMessageBox.Show($"Erro ao abrir o guia:\n{ex.Message}", "Erro");
            }
        }

        private void InfoButton_Click(object sender, RoutedEventArgs e)
        {
            var about = new AboutWindow();
            about.Owner = Window.GetWindow(this);
            about.ShowDialog();
        }
        private void UpdateCurrentDateTime()
        {
            // Data operacional atual (regra central):
            // - pendência aberta válida, ou
            // - próxima data após a última concluída.
            try
            {
                var midnightRepo = new MidnightReadingRepository(_db);
                var operationalDate = midnightRepo.GetCurrentOperationalDate();
                CurrentDateTime.Text = $"Data Op.: {operationalDate:dd/MM/yyyy}";
            }
            catch
            {
                CurrentDateTime.Text = $"Data Op.: {DateTime.Today:dd/MM/yyyy}";
            }
        }
    }
}
