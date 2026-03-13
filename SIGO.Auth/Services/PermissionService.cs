using System.Linq;
using SIGO.Core.Models;

namespace SIGO.Auth.Services
{
    /// <summary>
    /// Serviço de permissões baseado em perfil
    /// </summary>
    public class PermissionService
    {
        private readonly SessionManager _session;

        public PermissionService(SessionManager session)
        {
            _session = session;
        }

        /// <summary>
        /// Verifica se o usuário atual tem acesso a uma tela
        /// </summary>
        public bool CanAccessScreen(string screenName)
        {
            if (!_session.IsLoggedIn)
                return false;

            // Admin pode acessar tudo
            if (_session.CurrentSession?.IsAdmin == true)
                return true;

            // Operacionais podem acessar telas operacionais
            var operationalScreens = new[]
            {
                "RDOScreen",
                "LavagemTurbinaScreen",
                "LeituraMeianoiteScreen",
                "ConsumoOleoScreen",
                "ConsumoCombustivelScreen",
                "LogOperacionalScreen",
                // ... adicionar outras telas operacionais
            };

            return operationalScreens.Contains(screenName);
        }

        /// <summary>
        /// Verifica se o usuário pode gerenciar usuários
        /// </summary>
        public bool CanManageUsers()
        {
            return _session.IsLoggedIn && _session.CurrentSession?.IsAdmin == true;
        }

        /// <summary>
        /// Verifica se o usuário pode gerenciar turnos
        /// </summary>
        public bool CanManageTurnos()
        {
            return _session.IsLoggedIn && _session.CurrentSession?.IsAdmin == true;
        }

        /// <summary>
        /// Verifica se o usuário pode acessar configurações globais
        /// </summary>
        public bool CanAccessSettings()
        {
            return _session.IsLoggedIn && _session.CurrentSession?.IsAdmin == true;
        }

        /// <summary>
        /// Verifica se o usuário pode editar dados
        /// </summary>
        public bool CanEditData()
        {
            return _session.IsLoggedIn;
        }

        /// <summary>
        /// Verifica se o usuário pode deletar dados
        /// </summary>
        public bool CanDeleteData()
        {
            return _session.IsLoggedIn && _session.CurrentSession?.IsAdmin == true;
        }

        /// <summary>
        /// Verifica se o usuário pode gerar relatórios
        /// </summary>
        public bool CanGenerateReports()
        {
            return _session.IsLoggedIn;
        }

        /// <summary>
        /// Verifica se o usuário pode exportar dados
        /// </summary>
        public bool CanExportData()
        {
            return _session.IsLoggedIn;
        }

        /// <summary>
        /// Verifica se o usuário pode fechar um dia
        /// </summary>
        public bool CanCloseDay()
        {
            return _session.IsLoggedIn && _session.CurrentSession?.IsAdmin == true;
        }

        /// <summary>
        /// Verifica se o usuário pode acessar auditoria
        /// </summary>
        public bool CanAccessAudit()
        {
            return _session.IsLoggedIn && _session.CurrentSession?.IsAdmin == true;
        }
    }
}
