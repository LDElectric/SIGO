using System;
using System.Windows;
using System.Windows.Controls;
using SIGO.Auth.Services;
using SIGO.Data;
using SIGO.Data.Repositories;
using SIGO.UI.Services;

namespace SIGO.UI.Views
{
    public partial class SettingsPage : Page
    {
        private readonly SessionManager _sessionManager;
        private readonly AppSettingsRepository _appSettingsRepository;

        public SettingsPage()
        {
            InitializeComponent();
            
            // Obter SessionManager do contexto global da aplicação
            _sessionManager = Application.Current.Properties["SessionManager"] as SessionManager 
                ?? new SessionManager();

            var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager
                ?? throw new InvalidOperationException("DatabaseManager nao inicializado");
            _appSettingsRepository = new AppSettingsRepository(dbManager);
            
            LoadSettings();
            ConfigureMenuVisibility();
        }

        private void ConfigureMenuVisibility()
        {
            // Verificar privilégio admin para exibir menus administrativos
            var hasAdminPrivilege = _sessionManager.CurrentSession?.IsAdmin ?? false;

            // Menus que requerem privilégio admin
            MenuUsuarios.Visibility = hasAdminPrivilege ? Visibility.Visible : Visibility.Collapsed;
            MenuBancoDados.Visibility = hasAdminPrivilege ? Visibility.Visible : Visibility.Collapsed;
            MenuEmailDestinatarios.Visibility = hasAdminPrivilege ? Visibility.Visible : Visibility.Collapsed;
            
            // Nota: "Operacionais" também pode ser restrito se necessário
            // OperacionaisItem.Visibility = hasAdminPrivilege ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SettingsMenu_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SettingsMenu.SelectedItem is ListBoxItem selectedItem)
            {
                string content = selectedItem.Content.ToString() ?? "";
                
                if (content.Contains("Usuários"))
                {
                    // Verificar privilégio admin antes de navegar
                    if (!(_sessionManager.CurrentSession?.IsAdmin ?? false))
                    {
                        MessageBox.Show("Acesso negado. Apenas usuários com privilégio administrativo podem acessar esta área.",
                            "Acesso Negado", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    NavigationService?.Navigate(new UserManagementPage());
                }
                else if (content.Contains("Banco de Dados"))
                {
                    if (!(_sessionManager.CurrentSession?.IsAdmin ?? false))
                    {
                        MessageBox.Show("Acesso negado. Apenas usuários com privilégio administrativo podem acessar esta área.",
                            "Acesso Negado", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    NavigationService?.Navigate(new DatabaseSettingsPage());
                }
                else if (content.Contains("Operacionais"))
                {
                    NavigationService?.Navigate(new OperationalSettingsPage());
                }
                else if (content.Contains("destinatarios", StringComparison.OrdinalIgnoreCase) || content.Contains("Email"))
                {
                    if (!(_sessionManager.CurrentSession?.IsAdmin ?? false))
                    {
                        MessageBox.Show("Acesso negado. Apenas usuários com privilégio administrativo podem acessar esta área.",
                            "Acesso Negado", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }

                    NavigationService?.Navigate(new EmailRecipientsSettingsPage());
                }
                else if (content.Contains("Logomarca", StringComparison.OrdinalIgnoreCase)
                    || content.Contains("Aparência", StringComparison.OrdinalIgnoreCase)
                    || content.Contains("Aparencia", StringComparison.OrdinalIgnoreCase))
                {
                    NavigationService?.Navigate(new AppearanceSettingsPage());
                }
            }
        }

        private void LoadSettings()
        {
            CompanyNameTextBox.Text = _appSettingsRepository.GetCompanyName();
            CompanyPhoneTextBox.Text = _appSettingsRepository.GetCompanyPhone();
            CompanyAddressTextBox.Text = _appSettingsRepository.GetCompanyAddress();
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            var companyName = CompanyNameTextBox.Text?.Trim();

            _appSettingsRepository.SaveCompanyInfo(
                companyName,
                CompanyPhoneTextBox.Text?.Trim(),
                CompanyAddressTextBox.Text?.Trim());

            CompanyInfoChangeNotifier.NotifyCompanyNameSaved(companyName);

            MessageBox.Show("Configurações salvas com sucesso!", "Sucesso", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            LoadSettings();
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            NavigationService?.GoBack();
        }
    }
}
