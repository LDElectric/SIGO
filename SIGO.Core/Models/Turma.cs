using System;

namespace SIGO.Core.Models
{
    /// <summary>
    /// Modelo de Turma
    /// Representa uma equipe de trabalho (A, B, C, D, E)
    /// </summary>
    public class Turma
    {
        public int Id { get; set; }
        public string Codigo { get; set; } = string.Empty; // 'A', 'B', 'C', 'D', 'E'
        public string Descricao { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }

        public Turma() { }

        public Turma(string codigo, string descricao)
        {
            Codigo = codigo;
            Descricao = descricao;
            CreatedAt = DateTime.Now;
        }
    }

    /// <summary>
    /// Turmas padrão do sistema
    /// </summary>
    public static class TurmasCodigos
    {
        public const string TurmaA = "A";
        public const string TurmaB = "B";
        public const string TurmaC = "C";
        public const string TurmaD = "D";
        public const string TurmaE = "E";

        public static readonly string[] TodasTurmas = { TurmaA, TurmaB, TurmaC, TurmaD, TurmaE };
    }
}
