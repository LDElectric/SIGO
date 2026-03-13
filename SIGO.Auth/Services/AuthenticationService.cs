using System;
using System.Linq;
using SIGO.Core.Models;
using SIGO.Core.Utilities;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.Auth.Services
{
    /// <summary>
    /// Serviço de autenticação e gerenciamento de usuários
    /// </summary>
    public class AuthenticationService
    {
        private readonly UserRepository _userRepository;
        private readonly TurnoRepository _turnoRepository;
        private readonly DatabaseManager _db;

        public AuthenticationService(DatabaseManager db)
        {
            _db = db;
            _userRepository = new UserRepository(db);
            _turnoRepository = new TurnoRepository(db);
        }

        /// <summary>
        /// Autentica um usuário com base em credenciais
        /// </summary>
        public OperationResult Login(string username, string password)
        {
            var user = _userRepository.GetByUsername(username);

            if (user == null)
                return OperationResult.Failure("Usuário não encontrado");

            if (!user.IsActive)
                return OperationResult.Failure("Usuário inativo");

            if (!PasswordHelper.VerifyPassword(password, user.PasswordHash))
                return OperationResult.Failure("Senha incorreta");

            // Atualizar último login
            _userRepository.UpdateLastLogin(user.Id);

            return OperationResult.Success("Login realizado com sucesso", user);
        }

        /// <summary>
        /// Cria um novo usuário (admin only)
        /// </summary>
        public OperationResult CreateUser(string username, string email, string fullName, string password, string funcao, bool temPrivilegioAdmin = false)
        {
            // Validar se usuário já existe
            var existing = _userRepository.GetByUsername(username);
            if (existing != null)
                return OperationResult.Failure("Usuário já existe");

            var funcaoNormalizada = string.IsNullOrWhiteSpace(funcao)
                ? UserFuncoes.Supervisor
                : funcao.Trim();

            var user = new User(username, email, fullName)
            {
                PasswordHash = PasswordHelper.HashPassword(password),
                Funcao = funcaoNormalizada,
                TemPrivilegioAdmin = temPrivilegioAdmin
            };

            try
            {
                user.Id = _userRepository.Create(user);
                return OperationResult.Success("Usuário criado com sucesso", user);
            }
            catch (Exception ex)
            {
                return OperationResult.Failure($"Erro ao criar usuário: {ex.Message}");
            }
        }

        /// <summary>
        /// Altera a senha de um usuário
        /// </summary>
        public OperationResult ChangePassword(int userId, string oldPassword, string newPassword)
        {
            var user = _userRepository.GetById(userId);
            if (user == null)
                return OperationResult.Failure("Usuário não encontrado");

            if (!PasswordHelper.VerifyPassword(oldPassword, user.PasswordHash))
                return OperationResult.Failure("Senha atual incorreta");

            var newHash = PasswordHelper.HashPassword(newPassword);
            if (_userRepository.UpdatePassword(userId, newHash))
                return OperationResult.Success("Senha alterada com sucesso");

            return OperationResult.Failure("Erro ao alterar senha");
        }

        /// <summary>
        /// Reseta a senha de um usuário (admin only)
        /// </summary>
        public OperationResult ResetPassword(int userId, string newPassword)
        {
            var user = _userRepository.GetById(userId);
            if (user == null)
                return OperationResult.Failure("Usuário não encontrado");

            if (user.IsNativeAdmin)
                return OperationResult.Failure("A senha do Admin nativo não pode ser redefinida pela interface.");

            var newHash = PasswordHelper.HashPassword(newPassword);
            if (_userRepository.UpdatePassword(userId, newHash))
                return OperationResult.Success("Senha resetada com sucesso");

            return OperationResult.Failure("Erro ao resetar senha");
        }

        /// <summary>
        /// Ativa ou desativa um usuário
        /// </summary>
        public OperationResult SetUserActive(int userId, bool isActive)
        {
            var user = _userRepository.GetById(userId);
            if (user == null)
                return OperationResult.Failure("Usuário não encontrado");

            user.IsActive = isActive;
            if (_userRepository.Update(user))
                return OperationResult.Success(isActive ? "Usuário ativado" : "Usuário desativado");

            return OperationResult.Failure("Erro ao atualizar usuário");
        }

        /// <summary>
        /// Obter sessão do usuário com informações de turno
        /// </summary>
        public SessionContext CreateSessionContext(User user)
        {
            var context = new SessionContext
            {
                UserId = user.Id,
                Username = user.Username,
                FullName = user.FullName,
                Email = user.Email,
                Funcao = user.Funcao,
                TemPrivilegioAdmin = user.TemPrivilegioAdmin,
                TurmaId = user.TurmaId,
                LoginTime = DateTime.Now
            };

            // Para admin, obter turno ativo por hora
            if (user.IsAdmin)
            {
                var turnoAtivo = _turnoRepository.GetActiveAtTime(DateTime.Now);
                if (turnoAtivo != null)
                {
                    context.TurnoId = turnoAtivo.Id;
                    context.TurnoCodigo = turnoAtivo.Codigo;
                }
            }
            else
            {
                // Para operacional, obter primeiro turno do usuário
                var turnos = _turnoRepository.GetByUsuario(user.Id);
                if (turnos.Count > 0)
                {
                    context.TurnoId = turnos[0].Id;
                    context.TurnoCodigo = turnos[0].Codigo;
                }
            }

            return context;
        }
    }
}
