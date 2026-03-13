using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using SIGO.Core.Models;
using SIGO.Core.Utilities;

namespace SIGO.Data.Repositories
{
    /// <summary>
    /// Repositório para operações com usuários
    /// </summary>
    public class UserRepository
    {
        private const string BootstrapAdminPasswordEnvVar = "SIGO_BOOTSTRAP_ADMIN_PASSWORD";
        private readonly DatabaseManager _db;

        public UserRepository(DatabaseManager db)
        {
            _db = db;
        }

        /// <summary>
        /// Obtém usuário por ID
        /// </summary>
        public User? GetById(int id)
        {
            var dt = _db.ExecuteQuery("SELECT * FROM users WHERE id = @id", ("@id", id));
            return dt.Rows.Count > 0 ? MapToUser(dt.Rows[0]) : null;
        }

        /// <summary>
        /// Obtém usuário por username
        /// </summary>
        public User? GetByUsername(string username)
        {
            var dt = _db.ExecuteQuery("SELECT * FROM users WHERE username = @username", ("@username", username));
            return dt.Rows.Count > 0 ? MapToUser(dt.Rows[0]) : null;
        }

        /// <summary>
        /// Obtém usuário por e-mail
        /// </summary>
        public User? GetByEmail(string email)
        {
            var dt = _db.ExecuteQuery("SELECT * FROM users WHERE email = @email", ("@email", email));
            return dt.Rows.Count > 0 ? MapToUser(dt.Rows[0]) : null;
        }

        /// <summary>
        /// Obtém todos os usuários
        /// </summary>
        public List<User> GetAll()
        {
            var dt = _db.ExecuteQuery("SELECT * FROM users ORDER BY full_name");
            var users = new List<User>();
            foreach (DataRow row in dt.Rows)
            {
                users.Add(MapToUser(row));
            }
            return users;
        }

        /// <summary>
        /// Obtém apenas usuários ativos
        /// </summary>
        public List<User> GetActive()
        {
            var dt = _db.ExecuteQuery("SELECT * FROM users WHERE is_active = 1 ORDER BY full_name");
            var users = new List<User>();
            foreach (DataRow row in dt.Rows)
            {
                users.Add(MapToUser(row));
            }
            return users;
        }

        /// <summary>
        /// Obtém usuários por função
        /// </summary>
        public List<User> GetByFuncao(string funcao)
        {
            var dt = _db.ExecuteQuery("SELECT * FROM users WHERE funcao = @funcao ORDER BY full_name", ("@funcao", funcao));
            var users = new List<User>();
            foreach (DataRow row in dt.Rows)
            {
                users.Add(MapToUser(row));
            }
            return users;
        }

        /// <summary>
        /// Obtém usuários com privilégio admin
        /// </summary>
        public List<User> GetAdmins()
        {
            var dt = _db.ExecuteQuery("SELECT * FROM users WHERE tem_privilegio_admin = 1 OR funcao = 'Admin' ORDER BY full_name");
            var users = new List<User>();
            foreach (DataRow row in dt.Rows)
            {
                users.Add(MapToUser(row));
            }
            return users;
        }

        /// <summary>
        /// Obtém usuários de uma turma específica
        /// </summary>
        public List<User> GetByTurma(int turmaId)
        {
            var dt = _db.ExecuteQuery("SELECT * FROM users WHERE turma_id = @turma_id ORDER BY full_name", ("@turma_id", turmaId));
            var users = new List<User>();
            foreach (DataRow row in dt.Rows)
            {
                users.Add(MapToUser(row));
            }
            return users;
        }

        /// <summary>
        /// Cria novo usuário
        /// </summary>
        public int Create(User user)
        {
            PrepareAndValidateUser(user, isUpdate: false);

            // Validar se username já existe
            if (GetByUsername(user.Username) != null)
            {
                throw new InvalidOperationException($"Usuário '{user.Username}' já existe.");
            }

            // Validar se e-mail já existe (se fornecido)
            if (!string.IsNullOrWhiteSpace(user.Email) && GetByEmail(user.Email) != null)
            {
                throw new InvalidOperationException($"E-mail '{user.Email}' já está em uso.");
            }

            var result = _db.ExecuteCommand(
                @"INSERT INTO users (username, password_hash, email, full_name, funcao, tem_privilegio_admin, turma_id, is_active, created_at)
                  VALUES (@username, @password_hash, @email, @full_name, @funcao, @tem_privilegio_admin, @turma_id, @is_active, @created_at)",
                ("@username", user.Username),
                ("@password_hash", user.PasswordHash),
                ("@email", user.Email ?? (object)DBNull.Value),
                ("@full_name", user.FullName),
                ("@funcao", user.Funcao),
                ("@tem_privilegio_admin", user.TemPrivilegioAdmin ? 1 : 0),
                ("@turma_id", user.TurmaId ?? (object)DBNull.Value),
                ("@is_active", user.IsActive ? 1 : 0),
                ("@created_at", user.CreatedAt)
            );

            // Obter o ID inserido
            var lastId = _db.ExecuteScalar("SELECT last_insert_rowid()");
            return Convert.ToInt32(lastId);
        }

        /// <summary>
        /// Atualiza dados do usuário
        /// </summary>
        public bool Update(User user)
        {
            // Impedir edição do Admin nativo (ID 1)
            if (user.Id == 1)
            {
                throw new InvalidOperationException("O usuário Admin nativo não pode ser editado.");
            }

            PrepareAndValidateUser(user, isUpdate: true);

            // Validar username único (exceto para o próprio usuário)
            var existingUser = GetByUsername(user.Username);
            if (existingUser != null && existingUser.Id != user.Id)
            {
                throw new InvalidOperationException($"Usuário '{user.Username}' já existe.");
            }

            // Validar e-mail único (exceto para o próprio usuário)
            if (!string.IsNullOrWhiteSpace(user.Email))
            {
                var existingEmail = GetByEmail(user.Email);
                if (existingEmail != null && existingEmail.Id != user.Id)
                {
                    throw new InvalidOperationException($"E-mail '{user.Email}' já está em uso.");
                }
            }

            var result = _db.ExecuteCommand(
                @"UPDATE users SET 
                    username = @username, 
                    email = @email, 
                    full_name = @full_name, 
                    funcao = @funcao, 
                    tem_privilegio_admin = @tem_privilegio_admin,
                    turma_id = @turma_id,
                    is_active = @is_active, 
                    updated_at = @updated_at
                  WHERE id = @id",
                ("@id", user.Id),
                ("@username", user.Username),
                ("@email", user.Email ?? (object)DBNull.Value),
                ("@full_name", user.FullName),
                ("@funcao", user.Funcao),
                ("@tem_privilegio_admin", user.TemPrivilegioAdmin ? 1 : 0),
                ("@turma_id", user.TurmaId ?? (object)DBNull.Value),
                ("@is_active", user.IsActive ? 1 : 0),
                ("@updated_at", DateTime.Now)
            );
            return result > 0;
        }

        /// <summary>
        /// Atualiza senha do usuário
        /// </summary>
        public bool UpdatePassword(int userId, string newPasswordHash)
        {
            var result = _db.ExecuteCommand(
                "UPDATE users SET password_hash = @password_hash, updated_at = @updated_at WHERE id = @id",
                ("@id", userId),
                ("@password_hash", newPasswordHash),
                ("@updated_at", DateTime.Now)
            );
            return result > 0;
        }

        /// <summary>
        /// Atualiza último login
        /// </summary>
        public bool UpdateLastLogin(int userId)
        {
            var result = _db.ExecuteCommand(
                "UPDATE users SET last_login = @last_login WHERE id = @id",
                ("@id", userId),
                ("@last_login", DateTime.Now)
            );
            return result > 0;
        }

        /// <summary>
        /// Alterna status ativo/inativo
        /// </summary>
        public bool ToggleActive(int userId, bool isActive)
        {
            // Impedir desativar o Admin nativo
            if (userId == 1)
            {
                throw new InvalidOperationException("O usuário Admin nativo não pode ser desativado.");
            }

            var result = _db.ExecuteCommand(
                "UPDATE users SET is_active = @is_active, updated_at = @updated_at WHERE id = @id",
                ("@id", userId),
                ("@is_active", isActive ? 1 : 0),
                ("@updated_at", DateTime.Now)
            );
            return result > 0;
        }

        /// <summary>
        /// Deleta usuário (mantido para compatibilidade).
        /// Regra de negócio atual: não excluir fisicamente, apenas inativar.
        /// </summary>
        public bool Delete(int userId)
        {
            // Impedir deletar o Admin nativo
            if (userId == 1)
            {
                throw new InvalidOperationException("O usuário Admin nativo não pode ser deletado.");
            }

            return ToggleActive(userId, false);
        }

        /// <summary>
        /// Verifica se existe algum usuário
        /// </summary>
        public bool HasAnyUser()
        {
            var count = _db.ExecuteScalar("SELECT COUNT(*) FROM users");
            return Convert.ToInt32(count) > 0;
        }

        /// <summary>
        /// Cria usuário Admin nativo se não existir
        /// </summary>
        public void EnsureNativeAdminExists()
        {
            var admin = GetById(1);
            if (admin == null)
            {
                var bootstrapPassword = ResolveBootstrapAdminPassword();
                var passwordHash = PasswordHelper.HashPassword(bootstrapPassword);
                
                _db.ExecuteCommand(
                    @"INSERT OR REPLACE INTO users (id, username, password_hash, full_name, funcao, tem_privilegio_admin, is_active, created_at)
                      VALUES (@id, @username, @password_hash, @full_name, @funcao, @tem_privilegio_admin, @is_active, @created_at)",
                    ("@id", 1),
                    ("@username", "admin"),
                    ("@password_hash", passwordHash),
                    ("@full_name", "Administrador do Sistema"),
                    ("@funcao", "Admin"),
                    ("@tem_privilegio_admin", 1),
                    ("@is_active", 1),
                    ("@created_at", DateTime.Now)
                );
            }
        }

        private static string ResolveBootstrapAdminPassword()
        {
            var password = Environment.GetEnvironmentVariable(BootstrapAdminPasswordEnvVar);
            if (string.IsNullOrWhiteSpace(password))
            {
                throw new InvalidOperationException(
                    $"Variável de ambiente '{BootstrapAdminPasswordEnvVar}' não configurada para criação do admin nativo."
                );
            }

            ValidateBootstrapPassword(password);
            return password;
        }

        private static void ValidateBootstrapPassword(string password)
        {
            if (password.Length < 12)
            {
                throw new InvalidOperationException("A senha de bootstrap do admin deve ter no mínimo 12 caracteres.");
            }

            var hasUpper = false;
            var hasLower = false;
            var hasDigit = false;
            var hasSymbol = false;

            foreach (var c in password)
            {
                if (char.IsUpper(c)) hasUpper = true;
                else if (char.IsLower(c)) hasLower = true;
                else if (char.IsDigit(c)) hasDigit = true;
                else hasSymbol = true;
            }

            if (!hasUpper || !hasLower || !hasDigit || !hasSymbol)
            {
                throw new InvalidOperationException(
                    "A senha de bootstrap do admin deve conter maiúscula, minúscula, número e símbolo."
                );
            }
        }

        /// <summary>
        /// Mapeia DataRow para User
        /// </summary>
        private User MapToUser(DataRow row)
        {
            return new User
            {
                Id = Convert.ToInt32(row["id"]),
                Username = row["username"].ToString() ?? string.Empty,
                PasswordHash = row["password_hash"].ToString() ?? string.Empty,
                Email = row["email"] != DBNull.Value ? row["email"].ToString() ?? string.Empty : string.Empty,
                FullName = row["full_name"].ToString() ?? string.Empty,
                
                // Novos campos
                Funcao = row["funcao"] != DBNull.Value ? row["funcao"].ToString() ?? "Supervisor" : "Supervisor",
                TemPrivilegioAdmin = row["tem_privilegio_admin"] != DBNull.Value && Convert.ToInt32(row["tem_privilegio_admin"]) == 1,
                TurmaId = row["turma_id"] != DBNull.Value ? (int?)Convert.ToInt32(row["turma_id"]) : null,
                
                IsActive = Convert.ToInt32(row["is_active"]) == 1,
                CreatedAt = (DateTime)row["created_at"],
                UpdatedAt = row["updated_at"] != DBNull.Value ? (DateTime)row["updated_at"] : null,
                LastLogin = row["last_login"] != DBNull.Value ? (DateTime)row["last_login"] : null
            };
        }

        private static void PrepareAndValidateUser(User user, bool isUpdate)
        {
            user.Username = (user.Username ?? string.Empty).Trim();
            user.FullName = (user.FullName ?? string.Empty).Trim();
            user.Email = (user.Email ?? string.Empty).Trim();
            user.Funcao = string.IsNullOrWhiteSpace(user.Funcao) ? "Supervisor" : user.Funcao.Trim();

            if (string.IsNullOrWhiteSpace(user.Username))
                throw new InvalidOperationException("Usuário (login) é obrigatório.");

            if (string.IsNullOrWhiteSpace(user.FullName))
                throw new InvalidOperationException("Nome completo é obrigatório.");

            bool isNativeAdmin = isUpdate && user.Id == 1 && string.Equals(user.Funcao, "Admin", StringComparison.OrdinalIgnoreCase);

            if (!isNativeAdmin && string.IsNullOrWhiteSpace(user.Email))
                throw new InvalidOperationException("E-mail é obrigatório para usuários não nativos.");

            if (!string.IsNullOrWhiteSpace(user.Email) && (!user.Email.Contains("@") || !user.Email.Contains(".")))
                throw new InvalidOperationException("E-mail inválido.");

            if (string.Equals(user.Funcao, "Supervisor", StringComparison.OrdinalIgnoreCase))
            {
                if (!user.TurmaId.HasValue)
                    throw new InvalidOperationException("Para função Supervisor, a turma é obrigatória.");
            }
            else
            {
                user.TurmaId = null;
            }
        }
    }
}
