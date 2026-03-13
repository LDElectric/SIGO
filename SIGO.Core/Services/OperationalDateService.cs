using System;
using SIGO.Core.Models;

namespace SIGO.Core.Services
{
    /// <summary>
    /// Serviço responsável por inferir a Data Operacional correta com base no Turno e Horário.
    /// Resolve o problema de turnos que cruzam a meia-noite (Turno C).
    /// </summary>
    public class OperationalDateService
    {
        private static readonly TimeSpan SHIFT_C_END = new TimeSpan(6, 0, 0); // 06:00
        private static readonly TimeSpan SHIFT_C_START = new TimeSpan(22, 0, 0); // 22:00

        /// <summary>
        /// Infere a data operacional baseada no turno e no momento do registro.
        /// </summary>
        /// <param name="turnoCodigo">Código do turno (A, B, C)</param>
        /// <param name="timestamp">Timestamp real do registro (padrão: DateTime.Now)</param>
        /// <returns>Data Operacional (apenas Data)</returns>
        public DateTime InferirDataOperacional(string turnoCodigo, DateTime? timestamp = null)
        {
            DateTime dataBase = timestamp.HasValue ? timestamp.Value : DateTime.Now;
            TimeSpan horaRegistro = dataBase.TimeOfDay;

            // Normaliza código do turno
            string codigo = turnoCodigo?.ToUpper().Trim() ?? "A";

            // Lógica Específica para Turno C (22:00 - 06:00)
            // Se estamos no Turno C e a hora é entre 00:00 e 06:00, 
            // a data operacional ainda é o dia anterior.
            if (codigo == "C")
            {
                if (horaRegistro < SHIFT_C_END)
                {
                    return dataBase.Date.AddDays(-1);
                }
            }
            
            // Lógica de segurança para outros turnos (caso operador registre atrasado na madrugada)
            // Se for turno A (06-14) ou B (14-22), assumimos a data atual.
            // Opcional: Adicionar tolerância se necessário.

            return dataBase.Date;
        }

        /// <summary>
        /// Identifica o turno atual com base no horário.
        /// </summary>
        public string ObterTurnoAtual(TimeSpan? hora = null)
        {
            TimeSpan h = hora ?? DateTime.Now.TimeOfDay;

            // Turno A: 06:00 - 14:00
            if (h >= new TimeSpan(6, 0, 0) && h < new TimeSpan(14, 0, 0))
                return "A";

            // Turno B: 14:00 - 22:00
            if (h >= new TimeSpan(14, 0, 0) && h < new TimeSpan(22, 0, 0))
                return "B";

            // Turno C: 22:00 - 06:00
            return "C";
        }
    }
}
