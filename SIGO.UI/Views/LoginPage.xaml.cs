using System.Windows.Controls;
using SIGO.Auth.Services;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.UI.Views
{
    /// <summary>
    /// Página de Login
    /// </summary>
    public partial class LoginPage : Page
    {
        private readonly AuthenticationService _authService;
        private readonly SessionManager _sessionManager;
        private readonly AppSettingsRepository? _appSettingsRepository;

        public LoginPage(AuthenticationService authService, SessionManager sessionManager)
        {
            InitializeComponent();
            _authService = authService;
            _sessionManager = sessionManager;

            var dbManager = System.Windows.Application.Current.Properties["DatabaseManager"] as DatabaseManager;
            if (dbManager != null)
            {
                _appSettingsRepository = new AppSettingsRepository(dbManager);
            }

            UpdateLoginCompanyName();
        }

        private void UpdateLoginCompanyName()
        {
            try
            {
                if (LoginFooterCompanyText == null)
                {
                    return;
                }

                var companyName = (_appSettingsRepository?.GetCompanyName() ?? string.Empty).Trim();
                LoginFooterCompanyText.Text = string.IsNullOrWhiteSpace(companyName)
                    ? "© 2026 SIGO - Todos os direitos reservados"
                    : $"© 2026 {companyName} - Todos os direitos reservados";
            }
            catch
            {
                // Mantém texto padrão do rodapé em caso de erro de leitura.
            }
        }

        private void LoginButton_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            var username = UsernameInput.Text;
            var password = PasswordInput.Password;

            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                ShowError("Usuário e senha são obrigatórios");
                return;
            }

            var result = _authService.Login(username, password);

            if (result.IsSuccess)
            {
                var user = result.Data as SIGO.Core.Models.User;
                if (user != null)
                {
                    var context = _authService.CreateSessionContext(user);
                    _sessionManager.StartSession(context);
                    
                    // Navegar para dashboard passando os serviços injetados
                    var permissionService = new PermissionService(_sessionManager);
                    var db = _authService.GetType().GetField("_db", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(_authService) as DatabaseManager;
                    
                    if (db == null && System.Windows.Application.Current.Properties["DatabaseManager"] != null)
                        db = System.Windows.Application.Current.Properties["DatabaseManager"] as DatabaseManager; 

                    NavigationService?.Navigate(new DashboardPage(_sessionManager, permissionService, db!, _authService));
                }
            }
            else
            {
                ShowError(result.Message);
            }
        }

        private void ShowError(string message)
        {
            ErrorMessage.Text = message;
            ErrorMessage.Visibility = System.Windows.Visibility.Visible;
        }
    }
}
