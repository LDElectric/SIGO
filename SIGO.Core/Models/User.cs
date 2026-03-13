using System;

namespace SIGO.Core.Models
{
    /// <summary>
    /// Modelo de usuário do sistema
    /// </summary>
    public class User
    {
        public int Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public string PasswordHash { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        
        // LEGACY: Mantido para compatibilidade (será migrado para Funcao)
        [Obsolete("Use Funcao e TemPrivilegioAdmin ao invés de Role")]
        public UserRole Role { get; set; } = UserRole.Operacional;
        
        // NOVO SISTEMA: Funções e privilégios
        public string Funcao { get; set; } = "Supervisor"; // Admin, Gerente, Coordenador, Supervisor
        public bool TemPrivilegioAdmin { get; set; } = false;
        public int? TurmaId { get; set; }
        
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public DateTime? LastLogin { get; set; }

        // Propriedades computadas
        public bool IsAdmin => Funcao == "Admin" || TemPrivilegioAdmin;
        public bool IsNativeAdmin => Funcao == "Admin" && Id == 1;

        public User() { }

        public User(string username, string email, string fullName)
        {
            Username = username;
            Email = email;
            FullName = fullName;
            CreatedAt = DateTime.Now;
        }
    }

    /// <summary>
    /// Funções disponíveis no sistema
    /// </summary>
    public static class UserFuncoes
    {
        public const string Admin = "Admin";
        public const string Gerente = "Gerente";
        public const string Coordenador = "Coordenador";
        public const string Supervisor = "Supervisor";

        public static readonly string[] TodasFuncoes = { Admin, Gerente, Coordenador, Supervisor };
        
        /// <summary>
        /// Funções que podem ser atribuídas a novos usuários (exclui Admin)
        /// </summary>
        public static readonly string[] FuncoesAssignaveis = { Gerente, Coordenador, Supervisor };
    }

    /// <summary>
    /// Papéis de usuário no sistema (LEGACY - usar Funcao + TemPrivilegioAdmin)
    /// </summary>
    [Obsolete("Use Funcao e TemPrivilegioAdmin ao invés deste enum")]
    public enum UserRole
    {
        Admin = 1,
        Operacional = 2
    }
}
