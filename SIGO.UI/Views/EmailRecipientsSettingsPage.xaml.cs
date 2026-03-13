using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SIGO.Auth.Services;
using SIGO.Core.Models;
using SIGO.Data;
using SIGO.Data.Repositories;
using SIGO.UI.Services;

namespace SIGO.UI.Views
{
    public partial class EmailRecipientsSettingsPage : Page
    {
        private readonly DatabaseManager _dbManager;
        private readonly SessionManager _sessionManager;
        private readonly EmailSettingsRepository _repository;
        private readonly ObservableCollection<string> _rdoRecipients = new();
        private readonly ObservableCollection<string> _corporateRecipients = new();

        public EmailRecipientsSettingsPage()
        {
            InitializeComponent();

            if (!Application.Current.Properties.Contains("DatabaseManager") ||
                Application.Current.Properties["DatabaseManager"] is not DatabaseManager dbManager)
            {
                throw new InvalidOperationException("DatabaseManager não está disponível no contexto da aplicação.");
            }

            _dbManager = dbManager;
            _sessionManager = Application.Current.Properties["SessionManager"] as SessionManager ?? new SessionManager();
            _repository = new EmailSettingsRepository(_dbManager);

            RdoRecipientsList.ItemsSource = _rdoRecipients;
            CorporateRecipientsList.ItemsSource = _corporateRecipients;

            LoadData();
        }

        private void LoadData()
        {
            var recipients = _repository.GetRecipientsConfiguration();
            _rdoRecipients.Clear();
            _corporateRecipients.Clear();

            foreach (var item in recipients.RdoRecipients)
                _rdoRecipients.Add(item);

            foreach (var item in recipients.CorporateRecipients)
                _corporateRecipients.Add(item);

            BodyTemplateText.Text = recipients.BodyTemplate;

            var provider = _repository.GetProviderSettings();
            ProviderTypeCombo.SelectedIndex = provider.ProviderType switch
            {
                EmailProviderType.Office365Web => 1,
                _ => 0
            };
        }

        private void AddRdoRecipient_Click(object sender, RoutedEventArgs e)
        {
            AddRecipient(RdoEmailInput.Text, _rdoRecipients, RdoEmailInput);
        }

        private void AddCorporateRecipient_Click(object sender, RoutedEventArgs e)
        {
            AddRecipient(CorporateEmailInput.Text, _corporateRecipients, CorporateEmailInput);
        }

        private void RemoveRdoRecipient_Click(object sender, RoutedEventArgs e)
        {
            if (RdoRecipientsList.SelectedItem is string selected)
            {
                _rdoRecipients.Remove(selected);
            }
        }

        private void RemoveCorporateRecipient_Click(object sender, RoutedEventArgs e)
        {
            if (CorporateRecipientsList.SelectedItem is string selected)
            {
                _corporateRecipients.Remove(selected);
            }
        }

        private void MoveRdoToCorporate_Click(object sender, RoutedEventArgs e)
        {
            if (RdoRecipientsList.SelectedItem is string selected)
            {
                _rdoRecipients.Remove(selected);
                if (!_corporateRecipients.Any(x => string.Equals(x, selected, StringComparison.OrdinalIgnoreCase)))
                    _corporateRecipients.Add(selected);
            }
        }

        private void MoveCorporateToRdo_Click(object sender, RoutedEventArgs e)
        {
            if (CorporateRecipientsList.SelectedItem is string selected)
            {
                _corporateRecipients.Remove(selected);
                if (!_rdoRecipients.Any(x => string.Equals(x, selected, StringComparison.OrdinalIgnoreCase)))
                    _rdoRecipients.Add(selected);
            }
        }

        private async void TestSend_Click(object sender, RoutedEventArgs e)
        {
            var testRecipient = _sessionManager.CurrentSession?.Email;
            if (string.IsNullOrWhiteSpace(testRecipient))
            {
                MessageBox.Show("Usuário logado sem e-mail para teste. Configure um e-mail no cadastro do usuário.",
                    "Teste de envio", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var service = new EmailService(_repository);
            var result = await service.SendTestAsync(testRecipient);
            MessageBox.Show(result.Message,
                "Teste de envio",
                MessageBoxButton.OK,
                result.Success ? MessageBoxImage.Information : MessageBoxImage.Error);
        }

        private void Back_Click(object sender, RoutedEventArgs e)
        {
            if (NavigationService != null && NavigationService.CanGoBack)
            {
                NavigationService.GoBack();
                return;
            }

            NavigationService?.Navigate(new SettingsPage());
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateInputs(out var validationMessage))
            {
                MessageBox.Show(validationMessage, "Validação", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var recipients = new EmailRecipientsConfiguration
            {
                RdoRecipients = _rdoRecipients.ToList(),
                CorporateRecipients = _corporateRecipients.ToList(),
                BodyTemplate = BodyTemplateText.Text?.Trim() ?? string.Empty
            };

            var provider = new EmailProviderSettings
            {
                ProviderType = ProviderTypeCombo.SelectedIndex switch
                {
                    1 => EmailProviderType.Office365Web,
                    _ => EmailProviderType.OutlookAuto
                }
            };

            _repository.SaveRecipientsConfiguration(recipients, _sessionManager.CurrentSession?.UserId);
            _repository.SaveProviderSettings(provider);

            MessageBox.Show("Configurações de e-mail salvas com sucesso.", "Sucesso", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private bool ValidateInputs(out string message)
        {
            message = string.Empty;

            if (_rdoRecipients.Count == 0 && _corporateRecipients.Count == 0)
            {
                message = "Informe pelo menos um destinatário.";
                return false;
            }

            return true;
        }

        private static void AddRecipient(string rawEmail, ObservableCollection<string> collection, TextBox input)
        {
            var email = (rawEmail ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(email))
                return;

            if (!email.Contains("@") || !email.Contains("."))
            {
                MessageBox.Show("E-mail inválido.", "Validação", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (collection.Any(x => string.Equals(x, email, StringComparison.OrdinalIgnoreCase)))
            {
                input.Clear();
                return;
            }

            collection.Add(email);
            input.Clear();
        }
    }
}
