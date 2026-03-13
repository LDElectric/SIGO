using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using SIGO.Auth.Services;
using SIGO.Core.Helpers;
using SIGO.Core.Models;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.UI.Views
{
    public partial class FieldReadingsCollectionPage : Page
    {
        private readonly DatabaseManager _dbManager;
        private readonly MidnightReadingRepository _midnightRepository;
        private readonly AppSettingsRepository _appSettingsRepository;
        private readonly CompanyLogoRepository _companyLogoRepository;
        private readonly SessionManager _sessionManager;

        private DateTime _operationalDate;

        public FieldReadingsCollectionPage()
        {
            InitializeComponent();

            _dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager
                ?? throw new InvalidOperationException("DatabaseManager não inicializado");

            _sessionManager = Application.Current.Properties["SessionManager"] as SessionManager
                ?? new SessionManager();

            _midnightRepository = new MidnightReadingRepository(_dbManager);
            _appSettingsRepository = new AppSettingsRepository(_dbManager);
            _companyLogoRepository = new CompanyLogoRepository(_dbManager);

            Loaded += FieldReadingsCollectionPage_Loaded;
        }

        private async void FieldReadingsCollectionPage_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                if (CollectionWebView.CoreWebView2 == null)
                {
                    var env = await SIGO.UI.Services.WebViewManagerService.CreateDefaultEnvironmentAsync();
                    await CollectionWebView.EnsureCoreWebView2Async(env);
                }

                if (CollectionWebView.CoreWebView2 != null)
                {
                    CollectionWebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                }

                LoadTemplate();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao carregar formulário de coleta: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Refresh_Click(object sender, RoutedEventArgs e)
        {
            LoadTemplate();
        }

        private async void Print_Click(object sender, RoutedEventArgs e)
        {
            var operadorAtual = _appSettingsRepository.GetFieldCollectionOperators() ?? string.Empty;
            var operadorInformado = PromptOperatorNames(operadorAtual);
            if (operadorInformado == null)
            {
                return;
            }

            _appSettingsRepository.SaveFieldCollectionOperators(operadorInformado);
            SaveResponsaveisForOperationalDate(operadorInformado);
            LoadTemplate();

            if (CollectionWebView.CoreWebView2 == null)
            {
                var env = await SIGO.UI.Services.WebViewManagerService.CreateDefaultEnvironmentAsync();
                await CollectionWebView.EnsureCoreWebView2Async(env);
            }

            if (CollectionWebView.CoreWebView2 != null)
            {
                await CollectionWebView.CoreWebView2.ExecuteScriptAsync("window.focus(); window.print();");
            }
        }

        private void LoadTemplate()
        {
            _operationalDate = _midnightRepository.GetCurrentOperationalDate();
            OperationalDateText.Text = $"Data operacional: {_operationalDate:dd/MM/yyyy}";

            string htmlPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "html", "coleta_leituras_de_campo.html");
            if (!File.Exists(htmlPath))
            {
                MessageBox.Show($"Template não encontrado: {htmlPath}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var supervisor = (_sessionManager.CurrentSession?.FullName ?? _sessionManager.CurrentSession?.Username ?? string.Empty).Trim();
            var operador = (_appSettingsRepository.GetFieldCollectionOperators() ?? string.Empty).Trim();
            var dataExtenso = FormatDateLongPtBr(_operationalDate);
            var logoHtml = BuildLogoHtml();

            var html = File.ReadAllText(htmlPath)
                .Replace("__DATA_EXTENSO__", WebUtility.HtmlEncode(dataExtenso))
                .Replace("__SUPERVISOR__", WebUtility.HtmlEncode(supervisor))
                .Replace("__OPERADOR__", WebUtility.HtmlEncode(operador))
                .Replace("__LOGO_HTML__", logoHtml);

            try
            {
                CollectionWebView.NavigateToString(html);
            }
            catch (ArgumentException)
            {
                // Fallback defensivo: se o HTML ficar grande demais para NavigateToString,
                // remove a logo e renderiza o restante do formulário.
                var htmlSemLogo = Regex.Replace(
                    html,
                    "<div class=\\\"(?:logo-box|logo-placeholder)\\\">.*?</div>",
                    "<div class=\"logo-box\"></div>",
                    RegexOptions.Singleline | RegexOptions.IgnoreCase);

                CollectionWebView.NavigateToString(htmlSemLogo);
            }
        }

        private string BuildLogoHtml()
        {
            try
            {
                byte[]? logoData = null;

                if (_companyLogoRepository.HasActiveLogo())
                {
                    logoData = _companyLogoRepository.GetActiveLogo();
                }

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
                    return "";

                var base64 = ProcessLogoImageData(logoData);
                if (string.IsNullOrWhiteSpace(base64))
                    return "";

                return $"<img src=\"data:image/png;base64,{base64}\" alt=\"Logo\"/>";
            }
            catch
            {
                return "";
            }
        }

        private static string? ProcessLogoImageData(byte[] logoData)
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

                    if (maxX >= minX && maxY >= minY)
                    {
                        var contentWidth = maxX - minX + 1;
                        var contentHeight = maxY - minY + 1;

                        if (contentWidth > 0 && contentHeight > 0
                            && (contentWidth < width || contentHeight < height))
                        {
                            var paddingX = Math.Max(2, (int)Math.Round(contentWidth * 0.04));
                            var paddingY = Math.Max(2, (int)Math.Round(contentHeight * 0.06));

                            var cropX = Math.Max(0, minX - paddingX);
                            var cropY = Math.Max(0, minY - paddingY);
                            var cropW = Math.Min(width - cropX, contentWidth + (paddingX * 2));
                            var cropH = Math.Min(height - cropY, contentHeight + (paddingY * 2));

                            if (cropW > 0 && cropH > 0)
                            {
                                normalizedFrame = new CroppedBitmap(frame, new Int32Rect(cropX, cropY, cropW, cropH));
                            }
                        }
                    }
                }
                catch
                {
                    normalizedFrame = frame;
                }

                const int targetWidth = 420;
                const int targetHeight = 140;

                BitmapSource outputSource = normalizedFrame;
                var scaleX = (double)targetWidth / outputSource.PixelWidth;
                var scaleY = (double)targetHeight / outputSource.PixelHeight;
                var scale = Math.Min(scaleX, scaleY);

                if (scale < 1.0)
                {
                    outputSource = new TransformedBitmap(outputSource, new ScaleTransform(scale, scale));
                }

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(outputSource));

                using var ms = new MemoryStream();
                encoder.Save(ms);
                return Convert.ToBase64String(ms.ToArray());
            }
            catch
            {
                return null;
            }
        }

        private void SaveResponsaveisForOperationalDate(string operador)
        {
            var supervisor = (_sessionManager.CurrentSession?.FullName ?? _sessionManager.CurrentSession?.Username ?? string.Empty).Trim();
            var (sessionId, _) = _midnightRepository.EnsureSession(_operationalDate);

            var readings = new[]
            {
                new MidnightReadingValue
                {
                    Group = "RESPONSAVEIS PELOS DADOS COLETADOS",
                    Item = "Supervisor",
                    TagName = TagHelper.GetTagName("Supervisor"),
                    IsNumeric = false,
                    CurrentDayText = supervisor
                },
                new MidnightReadingValue
                {
                    Group = "RESPONSAVEIS PELOS DADOS COLETADOS",
                    Item = "Operador",
                    TagName = TagHelper.GetTagName("Operador"),
                    IsNumeric = false,
                    CurrentDayText = operador
                }
            };

            _midnightRepository.SaveReadings(sessionId, readings);
        }

        private static string? PromptOperatorNames(string defaultValue)
        {
            var window = new Window
            {
                Title = "Operadores da coleta de campo",
                Width = 540,
                Height = 210,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false
            };

            var root = new Grid { Margin = new Thickness(16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var title = new TextBlock
            {
                Text = "Informe o(s) nome(s) do(s) Operador(es)",
                FontWeight = FontWeights.Bold,
                FontSize = 14
            };
            Grid.SetRow(title, 0);
            root.Children.Add(title);

            var help = new TextBlock
            {
                Text = "Ex.: João Silva / Maria Souza",
                Margin = new Thickness(0, 6, 0, 8),
                Foreground = System.Windows.Media.Brushes.DimGray
            };
            Grid.SetRow(help, 1);
            root.Children.Add(help);

            var input = new TextBox
            {
                Text = defaultValue ?? string.Empty,
                Height = 34,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(input, 2);
            root.Children.Add(input);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0)
            };

            var cancel = new Button { Content = "Cancelar", Width = 100, Height = 32, Margin = new Thickness(0, 0, 8, 0) };
            var confirm = new Button { Content = "Confirmar", Width = 100, Height = 32 };

            string? result = null;
            cancel.Click += (_, __) => window.DialogResult = false;
            confirm.Click += (_, __) =>
            {
                result = (input.Text ?? string.Empty).Trim();
                window.DialogResult = true;
            };

            buttons.Children.Add(cancel);
            buttons.Children.Add(confirm);
            Grid.SetRow(buttons, 3);
            root.Children.Add(buttons);

            window.Content = root;
            window.Owner = Application.Current.MainWindow;

            return window.ShowDialog() == true ? result : null;
        }

        private static string FormatDateLongPtBr(DateTime date)
        {
            var culture = new CultureInfo("pt-BR");
            var formatted = date.ToString("dddd, d 'de' MMMM 'de' yyyy", culture);
            return culture.TextInfo.ToTitleCase(formatted);
        }
    }
}
