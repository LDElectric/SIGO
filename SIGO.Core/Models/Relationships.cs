using System;

namespace SIGO.Core.Models
{
    /// <summary>
    /// Associação entre Usuário e Turno
    /// </summary>
    public class UsuarioTurno
    {
        public int Id { get; set; }
        public int UsuarioId { get; set; }
        public int TurnoId { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; }

        public UsuarioTurno() { }

        public UsuarioTurno(int usuarioId, int turnoId)
        {
            UsuarioId = usuarioId;
            TurnoId = turnoId;
            CreatedAt = DateTime.Now;
        }
    }

    /// <summary>
    /// Resultado de operação com sucesso/erro
    /// </summary>
    public class OperationResult
    {
        public bool IsSuccess { get; set; }
        public string Message { get; set; } = string.Empty;
        public object? Data { get; set; }

        public static OperationResult Success(string message = "Operação concluída com sucesso", object? data = null)
        {
            return new OperationResult { IsSuccess = true, Message = message, Data = data };
        }

        public static OperationResult Failure(string message)
        {
            return new OperationResult { IsSuccess = false, Message = message };
        }
    }

    /// <summary>
    /// Contexto de sessão do usuário
    /// </summary>
    public class SessionContext
    {
        public int UserId { get; set; }
        public string Username { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        
        // LEGACY: Mantido para compatibilidade
        [Obsolete("Use Funcao e TemPrivilegioAdmin")]
        public UserRole Role { get; set; }
        
        // NOVO SISTEMA
        public string Funcao { get; set; } = "Supervisor";
        public bool TemPrivilegioAdmin { get; set; }
        public int? TurmaId { get; set; }
        public string? TurmaCodigo { get; set; }
        
        public int? TurnoId { get; set; }
        public string? TurnoCodigo { get; set; }
        public DateTime LoginTime { get; set; }
        public DateTime? LastActivityTime { get; set; }

        public bool IsAdmin => Funcao == "Admin" || TemPrivilegioAdmin;
        public bool IsNativeAdmin => Funcao == "Admin" && UserId == 1;
        public bool IsLoggedIn => UserId > 0;

        public void Clear()
        {
            UserId = 0;
            Username = string.Empty;
            FullName = string.Empty;
            Email = string.Empty;
            Funcao = string.Empty;
            TemPrivilegioAdmin = false;
            TurmaId = null;
            TurmaCodigo = null;
            TurnoId = null;
            TurnoCodigo = null;
        }
    }
}
