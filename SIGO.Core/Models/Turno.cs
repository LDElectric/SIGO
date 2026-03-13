using System;

namespace SIGO.Core.Models
{
    /// <summary>
    /// Modelo de turno de trabalho
    /// </summary>
    public class Turno
    {
        public int Id { get; set; }
        public string Codigo { get; set; } = string.Empty;
        public string Descricao { get; set; } = string.Empty;
        public TimeSpan HoraInicio { get; set; }
        public TimeSpan HoraFim { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }

        public Turno() { }

        public Turno(string codigo, string descricao, TimeSpan horaInicio, TimeSpan horaFim)
        {
            Codigo = codigo;
            Descricao = descricao;
            HoraInicio = horaInicio;
            HoraFim = horaFim;
            CreatedAt = DateTime.Now;
        }

        /// <summary>
        /// Verifica se o turno está ativo no horário especificado
        /// </summary>
        public bool IsActiveAt(DateTime dateTime)
        {
            var time = dateTime.TimeOfDay;
            
            if (HoraInicio < HoraFim)
            {
                // Turno normal: 06:00 - 14:00
                return time >= HoraInicio && time < HoraFim;
            }
            else
            {
                // Turno noturno: 22:00 - 06:00 (atravessa meia-noite)
                return time >= HoraInicio || time < HoraFim;
            }
        }
    }
}
