using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.UI.Views
{
    public partial class AppearanceSettingsPage : Page
    {
        private const int HeaderLogoDisplayWidth = 96;
        private const int HeaderLogoDisplayHeight = 96;
        private const int RecommendedLogoPixelSize = 512;

        private readonly AppSettingsRepository _appSettingsRepository;
        private string? _selectedLogoPath;

        public AppearanceSettingsPage()
        {
            InitializeComponent();

            if (!Application.Current.Properties.Contains("DatabaseManager") ||
                Application.Current.Properties["DatabaseManager"] is not DatabaseManager dbManager)
            {
                throw new InvalidOperationException("DatabaseManager não está disponível no contexto da aplicação.");
            }

            _appSettingsRepository = new AppSettingsRepository(dbManager);

            LoadCurrentSettings();
        }

        private void LoadCurrentSettings()
        {
            _selectedLogoPath = _appSettingsRepository.GetCompanyLogoPath();
            UpdatePreview(_selectedLogoPath);
        }

        private void SelectLogoButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Selecionar logomarca",
                Filter = "Imagens (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png",
                CheckFileExists = true,
                Multiselect = false
            };

            if (dialog.ShowDialog() != true)
                return;

            if (!ValidateLogoDimensions(dialog.FileName, out var validationError))
            {
                MessageBox.Show(validationError,
                    "Logo inválida",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            ShowLogoDimensionGuidance(dialog.FileName);

            _selectedLogoPath = dialog.FileName;
            UpdatePreview(_selectedLogoPath);
        }

        private void RemoveLogoButton_Click(object sender, RoutedEventArgs e)
        {
            _selectedLogoPath = null;
            UpdatePreview(null);
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string? persistedPath = null;

                if (!string.IsNullOrWhiteSpace(_selectedLogoPath) && File.Exists(_selectedLogoPath))
                {
                    persistedPath = CopyLogoToAppFolder(_selectedLogoPath);
                }

                _appSettingsRepository.SaveCompanyLogoPath(persistedPath);

                MessageBox.Show("Configuração de logo salva com sucesso.",
                    "Sucesso",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao salvar logo: {ex.Message}",
                    "Erro",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            if (NavigationService?.CanGoBack == true)
            {
                NavigationService.GoBack();
                return;
            }

            NavigationService?.Navigate(new SettingsPage());
        }

        private static bool ValidateLogoDimensions(string filePath, out string error)
        {
            error = string.Empty;

            try
            {
                using var stream = File.OpenRead(filePath);
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnLoad);
                var frame = decoder.Frames[0];

                var width = frame.PixelWidth;
                var height = frame.PixelHeight;

                if (width < 120 || height < 40)
                {
                    error = "A imagem é muito pequena. Use ao menos 120x40 pixels.";
                    return false;
                }

                if (width > 5000 || height > 3000)
                {
                    error = "A imagem é muito grande. Use no máximo 5000x3000 pixels.";
                    return false;
                }

                return true;
            }
            catch
            {
                error = "Não foi possível ler a imagem selecionada.";
                return false;
            }
        }

        private static void ShowLogoDimensionGuidance(string filePath)
        {
            try
            {
                using var stream = File.OpenRead(filePath);
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnLoad);
                var frame = decoder.Frames[0];

                MessageBox.Show(
                    $"Logo selecionada: {frame.PixelWidth}x{frame.PixelHeight} px\n\n" +
                    $"Dimensão visual atual no header: {HeaderLogoDisplayWidth}x{HeaderLogoDisplayHeight} px\n" +
                    $"Recomendação para manter exatamente esse padrão: {RecommendedLogoPixelSize}x{RecommendedLogoPixelSize} px\n" +
                    "(área útil centralizada e sem bordas transparentes).",
                    "Recomendação de Dimensão da Logo",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch
            {
                // Falha em leitura aqui não deve bloquear a seleção; a validação já ocorreu antes.
            }
        }

        private string CopyLogoToAppFolder(string sourcePath)
        {
            var extension = Path.GetExtension(sourcePath);
            var targetDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SIGO", "Branding");
            Directory.CreateDirectory(targetDir);

            var targetPath = Path.Combine(targetDir, $"company_logo{extension}");
            File.Copy(sourcePath, targetPath, true);

            return targetPath;
        }

        private void UpdatePreview(string? logoPath)
        {
            LogoPathTextBox.Text = logoPath ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(logoPath) && File.Exists(logoPath))
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(logoPath, UriKind.Absolute);
                bitmap.EndInit();

                LogoPreviewImage.Source = bitmap;
                NoLogoText.Visibility = Visibility.Collapsed;
            }
            else
            {
                LogoPreviewImage.Source = null;
                NoLogoText.Visibility = Visibility.Visible;
            }
        }
    }
}
