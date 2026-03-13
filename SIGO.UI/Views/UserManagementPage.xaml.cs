using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using SIGO.Core.Models;
using SIGO.Core.Utilities;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.UI.Views
{
    public partial class UserManagementPage : Page
    {
        private readonly UserRepository _userRepo;
        private readonly TurmaRepository _turmaRepo;
        private List<User> _allUsers = new();
        private List<User> _filteredUsers = new();
        private User? _selectedUser;
        private bool _isEditMode = false;
        private string _activeFilter = "All";

        public UserManagementPage()
        {
            InitializeComponent();
            
            var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
            if (dbManager == null) throw new InvalidOperationException("DatabaseManager não inicializado");

            _userRepo = new UserRepository(dbManager);
            _turmaRepo = new TurmaRepository(dbManager);

            LoadData();
        }

        private void LoadData()
        {
            try
            {
                // Garantir que usuário Admin nativo existe
                _userRepo.EnsureNativeAdminExists();
                
                // Garantir que turmas padrão existam
                _turmaRepo.EnsureDefaultTurmasExist();

                // Carregar usuários
                _allUsers = _userRepo.GetAll();
                ApplyFilter();

                // Carregar funções no ComboBox
                FuncaoComboBox.Items.Clear();
                foreach (var funcao in UserFuncoes.FuncoesAssignaveis)
                {
                    FuncaoComboBox.Items.Add(funcao);
                }
                FuncaoComboBox.SelectedIndex = 0;

                // Carregar turmas no ComboBox
                TurmaComboBox.Items.Clear();
                TurmaComboBox.Items.Add("Nenhuma");
                var turmas = _turmaRepo.GetActive();
                foreach (var turma in turmas)
                {
                    TurmaComboBox.Items.Add($"Turma {turma.Codigo}");
                    TurmaComboBox.Tag = turmas; // Armazenar lista completa no Tag
                }
                TurmaComboBox.SelectedIndex = 0;

                // Marcar filtro "Todos" como ativo
                UpdateFilterButtonStates();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao carregar dados: {ex.Message}", "Erro", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ApplyFilter()
        {
            var searchText = SearchBox.Text.ToLower();

            _filteredUsers = _allUsers.Where(u =>
            {
                // Filtro de busca
                var matchesSearch = string.IsNullOrWhiteSpace(searchText) ||
                    u.FullName.ToLower().Contains(searchText) ||
                    u.Email.ToLower().Contains(searchText) ||
                    u.Username.ToLower().Contains(searchText);

                if (!matchesSearch) return false;

                // Filtro por tipo
                return _activeFilter switch
                {
                    "Admin" => u.TemPrivilegioAdmin || u.Funcao == "Admin",
                    "Active" => u.IsActive,
                    "Inactive" => !u.IsActive,
                    _ => true
                };
            }).ToList();

            UsersDataGrid.ItemsSource = _filteredUsers;
        }

        private void UpdateFilterButtonStates()
        {
            FilterAllButton.Tag = _activeFilter == "All" ? "Active" : null;
            FilterAdminButton.Tag = _activeFilter == "Admin" ? "Active" : null;
            FilterActiveButton.Tag = _activeFilter == "Active" ? "Active" : null;
            FilterInactiveButton.Tag = _activeFilter == "Inactive" ? "Active" : null;
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            ApplyFilter();
        }

        private void FilterAll_Click(object sender, RoutedEventArgs e)
        {
            _activeFilter = "All";
            UpdateFilterButtonStates();
            ApplyFilter();
        }

        private void FilterAdmin_Click(object sender, RoutedEventArgs e)
        {
            _activeFilter = "Admin";
            UpdateFilterButtonStates();
            ApplyFilter();
        }

        private void FilterActive_Click(object sender, RoutedEventArgs e)
        {
            _activeFilter = "Active";
            UpdateFilterButtonStates();
            ApplyFilter();
        }

        private void FilterInactive_Click(object sender, RoutedEventArgs e)
        {
            _activeFilter = "Inactive";
            UpdateFilterButtonStates();
            ApplyFilter();
        }

        private void UsersDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (UsersDataGrid.SelectedItem is User user)
            {
                LoadUserForEdit(user);
            }
        }

        private void AddUser_Click(object sender, RoutedEventArgs e)
        {
            ClearForm();
            _isEditMode = false;
            _selectedUser = null;
            FormTitle.Text = "Novo Usuário";
            FormPanel.Visibility = Visibility.Visible;
            PasswordCreateSection.Visibility = Visibility.Visible;
            PasswordEditSection.Visibility = Visibility.Collapsed;
            DeleteButton.Visibility = Visibility.Collapsed;
        }

        private void LoadUserForEdit(User user)
        {
            _selectedUser = user;
            _isEditMode = true;
            FormTitle.Text = $"Editar Usuário: {user.FullName}";

            FullNameTextBox.Text = user.FullName;
            UsernameTextBox.Text = user.Username;
            EmailTextBox.Text = user.Email;
            
            // Função
            if (user.Funcao == "Admin")
            {
                // Admin nativo não pode editar função
                FuncaoComboBox.SelectedIndex = -1;
                FuncaoComboBox.IsEnabled = false;
            }
            else
            {
                FuncaoComboBox.SelectedItem = user.Funcao;
                FuncaoComboBox.IsEnabled = true;
            }

            PrivilegioAdminCheckBox.IsChecked = user.TemPrivilegioAdmin;
            
            // Admin nativo não pode remover privilégio
            if (user.IsNativeAdmin)
            {
                PrivilegioAdminCheckBox.IsEnabled = false;
            }
            else
            {
                PrivilegioAdminCheckBox.IsEnabled = true;
            }

            // Turma
            if (user.TurmaId.HasValue)
            {
                var turmas = TurmaComboBox.Tag as List<Turma>;
                var turma = turmas?.FirstOrDefault(t => t.Id == user.TurmaId.Value);
                if (turma != null)
                {
                    TurmaComboBox.SelectedItem = $"Turma {turma.Codigo}";
                }
            }
            else
            {
                TurmaComboBox.SelectedIndex = 0; // "Nenhuma"
            }

            // Status
            if (user.IsNativeAdmin)
            {
                // Admin nativo sempre ativo
                StatusActiveRadio.IsChecked = true;
                StatusActiveRadio.IsEnabled = false;
                StatusInactiveRadio.IsEnabled = false;
            }
            else
            {
                StatusActiveRadio.IsChecked = user.IsActive;
                StatusInactiveRadio.IsChecked = !user.IsActive;
                StatusActiveRadio.IsEnabled = true;
                StatusInactiveRadio.IsEnabled = true;
            }

            FormPanel.Visibility = Visibility.Visible;
            PasswordCreateSection.Visibility = Visibility.Collapsed;
            PasswordEditSection.Visibility = Visibility.Visible;
            
            // Admin nativo não pode ser deletado
            DeleteButton.Visibility = user.IsNativeAdmin ? Visibility.Collapsed : Visibility.Visible;
            if (!user.IsNativeAdmin)
            {
                DeleteButton.Content = user.IsActive ? "⛔ Inativar" : "✅ Reativar";
            }
        }

        private void FuncaoComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Sugerir turma para Supervisores
            if (FuncaoComboBox.SelectedItem?.ToString() == "Supervisor" && !_isEditMode)
            {
                // Se for novo usuário Supervisor, sugerir selecionar turma
                // (não força, apenas deixa visível)
            }
        }

        private void SaveUser_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!ValidateForm())
                {
                    return;
                }

                var user = _isEditMode ? _selectedUser! : new User();

                user.FullName = FullNameTextBox.Text.Trim();
                user.Username = UsernameTextBox.Text.Trim();
                user.Email = EmailTextBox.Text.Trim();
                var funcao = FuncaoComboBox.SelectedItem?.ToString()?.Trim() ?? "Supervisor";
                user.Funcao = funcao;
                user.TemPrivilegioAdmin = PrivilegioAdminCheckBox.IsChecked ?? false;
                user.IsActive = StatusActiveRadio.IsChecked ?? true;

                // Turma
                if (string.Equals(funcao, "Supervisor", StringComparison.OrdinalIgnoreCase) && TurmaComboBox.SelectedIndex > 0)
                {
                    var turmas = TurmaComboBox.Tag as List<Turma>;
                    var selectedText = TurmaComboBox.SelectedItem?.ToString();
                    var codigo = selectedText?.Replace("Turma ", "");
                    var turma = turmas?.FirstOrDefault(t => t.Codigo == codigo);
                    user.TurmaId = turma?.Id;
                }
                else
                {
                    user.TurmaId = null;
                }

                if (_isEditMode)
                {
                    user.UpdatedAt = DateTime.Now;
                    _userRepo.Update(user);
                    ShowSuccess("Usuário atualizado com sucesso!");
                }
                else
                {
                    // Validar senha
                    if (string.IsNullOrWhiteSpace(PasswordBox.Password))
                    {
                        ShowValidation("Senha é obrigatória.");
                        return;
                    }

                    if (PasswordBox.Password.Length < 6)
                    {
                        ShowValidation("Senha deve ter no mínimo 6 caracteres.");
                        return;
                    }

                    if (PasswordBox.Password != ConfirmPasswordBox.Password)
                    {
                        ShowValidation("Senhas não conferem.");
                        return;
                    }

                    // Hash da senha
                    user.PasswordHash = PasswordHelper.HashPassword(PasswordBox.Password);
                    user.CreatedAt = DateTime.Now;
                    
                    _userRepo.Create(user);
                    ShowSuccess("Usuário criado com sucesso!");
                }

                // Recarregar lista
                LoadData();
                ClearForm();
                FormPanel.Visibility = Visibility.Collapsed;
            }
            catch (InvalidOperationException ex)
            {
                ShowValidation(ex.Message);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao salvar usuário: {ex.Message}", "Erro", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DeleteUser_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedUser == null) return;

            // Confirmação
            bool targetState = !_selectedUser.IsActive;
            string acao = targetState ? "reativar" : "inativar";
            var result = MessageBox.Show(
                $"Tem certeza que deseja {acao} o usuário '{_selectedUser.FullName}'?\n\nO usuário não será excluído do banco.",
                "Confirmar Alteração de Status",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    _userRepo.ToggleActive(_selectedUser.Id, targetState);
                    ShowSuccess(targetState ? "Usuário reativado com sucesso!" : "Usuário inativado com sucesso!");
                    LoadData();
                    ClearForm();
                    FormPanel.Visibility = Visibility.Collapsed;
                }
                catch (InvalidOperationException ex)
                {
                    MessageBox.Show(ex.Message, "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Erro ao alterar status do usuário: {ex.Message}", "Erro", 
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void ResetPassword_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedUser == null) return;

            if (_selectedUser.IsNativeAdmin)
            {
                MessageBox.Show(
                    "A senha do Admin nativo não pode ser redefinida pela interface.\nUse o procedimento externo de recuperação.",
                    "Operação não permitida",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            var result = MessageBox.Show(
                $"Deseja redefinir a senha do usuário '{_selectedUser.FullName}'?\n\nUma nova senha temporária será gerada.",
                "Confirmar Reset de Senha",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    // Gerar senha temporária
                    var tempPassword = PasswordHelper.GenerateTemporaryPassword();
                    var passwordHash = PasswordHelper.HashPassword(tempPassword);
                    
                    _userRepo.UpdatePassword(_selectedUser.Id, passwordHash);

                    // Mostrar senha gerada
                    MessageBox.Show(
                        $"Senha redefinida com sucesso!\n\nSenha temporária: {tempPassword}\n\nO usuário deve alterar esta senha no próximo login.",
                        "Senha Redefinida",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Erro ao redefinir senha: {ex.Message}", "Erro", 
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            ClearForm();
            FormPanel.Visibility = Visibility.Collapsed;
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

        private bool ValidateForm()
        {
            if (string.IsNullOrWhiteSpace(FullNameTextBox.Text))
            {
                ShowValidation("Nome completo é obrigatório.");
                return false;
            }

            if (string.IsNullOrWhiteSpace(UsernameTextBox.Text))
            {
                ShowValidation("Usuário (login) é obrigatório.");
                return false;
            }

            var isNativeAdminEditing = _isEditMode && (_selectedUser?.IsNativeAdmin ?? false);

            if (!isNativeAdminEditing && string.IsNullOrWhiteSpace(EmailTextBox.Text))
            {
                ShowValidation("E-mail é obrigatório.");
                return false;
            }

            // Validação básica de e-mail (quando informado)
            if (!string.IsNullOrWhiteSpace(EmailTextBox.Text) &&
                (!EmailTextBox.Text.Contains("@") || !EmailTextBox.Text.Contains(".")))
            {
                ShowValidation("E-mail inválido.");
                return false;
            }

            if (FuncaoComboBox.SelectedIndex < 0)
            {
                ShowValidation("Função é obrigatória.");
                return false;
            }

            var funcao = FuncaoComboBox.SelectedItem?.ToString()?.Trim() ?? string.Empty;
            if (string.Equals(funcao, "Supervisor", StringComparison.OrdinalIgnoreCase) && TurmaComboBox.SelectedIndex <= 0)
            {
                ShowValidation("Para função Supervisor, a Turma é obrigatória.");
                return false;
            }

            HideValidation();
            return true;
        }

        private void ShowValidation(string message)
        {
            ValidationText.Text = message;
            ValidationMessage.Visibility = Visibility.Visible;
        }

        private void HideValidation()
        {
            ValidationMessage.Visibility = Visibility.Collapsed;
        }

        private void ShowSuccess(string message)
        {
            MessageBox.Show(message, "Sucesso", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ClearForm()
        {
            FullNameTextBox.Clear();
            UsernameTextBox.Clear();
            EmailTextBox.Clear();
            FuncaoComboBox.SelectedIndex = 0;
            PrivilegioAdminCheckBox.IsChecked = false;
            TurmaComboBox.SelectedIndex = 0;
            StatusActiveRadio.IsChecked = true;
            PasswordBox.Clear();
            ConfirmPasswordBox.Clear();
            HideValidation();
            
            // Reabilitar campos
            FuncaoComboBox.IsEnabled = true;
            PrivilegioAdminCheckBox.IsEnabled = true;
            StatusActiveRadio.IsEnabled = true;
            StatusInactiveRadio.IsEnabled = true;
        }

        // Método GenerateTemporaryPassword removido - agora usa PasswordHelper.GenerateTemporaryPassword()
    }

    // ========== CONVERTERS ==========

    /// <summary>
    /// Converte bool para ✓ ou ✗
    /// </summary>
    public class BoolToCheckConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is bool b && b ? "✓" : "✗";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    /// <summary>
    /// Converte IsActive para cor de fundo
    /// </summary>
    public class StatusColorConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool isActive)
            {
                return isActive 
                    ? new SolidColorBrush(Color.FromRgb(16, 185, 129)) // Green
                    : new SolidColorBrush(Color.FromRgb(239, 68, 68));  // Red
            }
            return new SolidColorBrush(Colors.Gray);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    /// <summary>
    /// Converte IsActive para texto
    /// </summary>
    public class StatusTextConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is bool isActive && isActive ? "Ativo" : "Inativo";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
