using System;
using SIGO.Core.Models;

namespace SIGO.Auth.Services
{
    /// <summary>
    /// Gerenciador de sessão global (Singleton)
    /// Mantém informações da sessão do usuário logado
    /// </summary>
    public sealed class SessionManager
    {
        private SessionContext? _currentSession;

        public SessionManager() { }

        /// <summary>
        /// Obtém a sessão atual
        /// </summary>
        public SessionContext? CurrentSession => _currentSession;

        /// <summary>
        /// Verifica se há uma sessão ativa
        /// </summary>
        public bool IsLoggedIn => _currentSession?.IsLoggedIn ?? false;

        /// <summary>
        /// Inicia uma nova sessão
        /// </summary>
        public void StartSession(SessionContext context)
        {
            _currentSession = context;
        }

        /// <summary>
        /// Encerra a sessão atual
        /// </summary>
        public void EndSession()
        {
            _currentSession?.Clear();
            _currentSession = null;
        }

        /// <summary>
        /// Atualiza o tempo da última atividade
        /// </summary>
        public void UpdateLastActivity()
        {
            if (_currentSession != null)
            {
                _currentSession.LastActivityTime = DateTime.Now;
            }
        }

        /// <summary>
        /// Verifica se a sessão expirou (30 minutos de inatividade)
        /// </summary>
        public bool IsSessionExpired(int timeoutMinutes = 30)
        {
            if (_currentSession == null || _currentSession.LastActivityTime == null)
                return true;

            var elapsed = DateTime.Now - _currentSession.LastActivityTime.Value;
            return elapsed.TotalMinutes > timeoutMinutes;
        }
    }
}
