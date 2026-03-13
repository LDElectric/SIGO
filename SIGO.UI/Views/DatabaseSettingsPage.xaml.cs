using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using SIGO.Auth.Services;
using SIGO.Data;
using SIGO.Data.Repositories;
using SIGO.UI.Services;

namespace SIGO.UI.Views
{
    public partial class DatabaseSettingsPage : Page
    {
        private readonly SessionManager _sessionManager;
        private readonly DatabaseMaintenanceRepository? _databaseRepository;
        private readonly DatabaseManager? _databaseManager;

        public DatabaseSettingsPage()
        {
            InitializeComponent();

            _sessionManager = Application.Current.Properties["SessionManager"] as SessionManager
                ?? Application.Current.TryFindResource("SessionManager") as SessionManager
                ?? new SessionManager();

            if (!(_sessionManager.CurrentSession?.IsAdmin ?? false))
            {
                ChooseDirectoryButton.IsEnabled = false;
                SaveBackupSettingsButton.IsEnabled = false;
                TestBackupButton.IsEnabled = false;
                ClearDatabaseButton.IsEnabled = false;
                OpenDatabaseFolderButton.IsEnabled = false;
                StatusText.Text = "Acesso negado para configurações de banco.";

                MessageBox.Show("Acesso negado. Apenas administradores podem acessar as configurações de banco.",
                    "Acesso Negado", MessageBoxButton.OK, MessageBoxImage.Warning);
                NavigationService?.GoBack();
                return;
            }

            _databaseManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
            if (_databaseManager == null)
            {
                StatusText.Text = "✗ DatabaseManager não inicializado.";
                MessageBox.Show("DatabaseManager não inicializado.", "Erro",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            _databaseRepository = new DatabaseMaintenanceRepository(_databaseManager);
            DatabasePathTextBox.Text = _databaseManager.DatabasePath;
            BackupDirectoryTextBox.Text = _databaseRepository.GetBackupDirectory();
        }

        private bool EnsureDatabaseRepository()
        {
            if (_databaseRepository != null)
            {
                return true;
            }

            StatusText.Text = "✗ Repositório de banco não inicializado.";
            MessageBox.Show("Repositório de banco não inicializado. Reabra a tela e tente novamente.",
                "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }

        private void ChooseDirectoryButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog
            {
                Title = "Selecione o diretório de backup",
                InitialDirectory = string.IsNullOrWhiteSpace(BackupDirectoryTextBox.Text)
                    ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                    : BackupDirectoryTextBox.Text
            };

            if (dialog.ShowDialog() == true)
            {
                BackupDirectoryTextBox.Text = dialog.FolderName;
            }
        }

        private void SaveBackupSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureDatabaseRepository())
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(BackupDirectoryTextBox.Text))
            {
                MessageBox.Show("Selecione um diretório válido para backup.", "Validação",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            _databaseRepository!.SetBackupDirectory(BackupDirectoryTextBox.Text.Trim());
            StatusText.Text = "✓ Diretório de backup salvo com sucesso.";
        }

        private void TestBackupButton_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureDatabaseRepository())
            {
                return;
            }

            try
            {
                _databaseRepository!.SetBackupDirectory(BackupDirectoryTextBox.Text.Trim());
                var date = DateTime.Today;
                string backupPath = _databaseRepository.CreateOperationalDayBackup(date);
                _databaseRepository.SetLastBackupAt(DateTime.Now);
                var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
                if (dbManager != null)
                {
                    BackupStatusService.Instance.Initialize(dbManager);
                }
                StatusText.Text = $"✓ Backup gerado: {backupPath}";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao gerar backup: {ex.Message}", "Erro",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OpenDatabaseFolderButton_Click(object sender, RoutedEventArgs e)
        {
            var dbPath = DatabasePathTextBox.Text?.Trim();
            if (string.IsNullOrWhiteSpace(dbPath))
            {
                MessageBox.Show("Caminho do banco não está disponível.", "Banco de Dados",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var folderPath = Path.GetDirectoryName(dbPath);
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            {
                MessageBox.Show("A pasta do banco não foi encontrada.", "Banco de Dados",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = folderPath,
                UseShellExecute = true
            });
        }

        private void ClearDatabaseButton_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureDatabaseRepository())
            {
                return;
            }

            var confirmation = MessageBox.Show(
                "Confirma limpar todos os dados operacionais do banco em uso?\n\nEsta ação não pode ser desfeita.",
                "Confirmar Limpeza Total",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (confirmation != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                int affected = _databaseRepository!.ClearAllOperationalData();
                StatusText.Text = $"✓ Limpeza concluída. Registros removidos: {affected}.";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao limpar o banco: {ex.Message}", "Erro",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            if (NavigationService != null && NavigationService.CanGoBack)
            {
                NavigationService.GoBack();
                return;
            }

            NavigationService?.Navigate(new SettingsPage());
        }
    }
}