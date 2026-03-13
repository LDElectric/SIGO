using System;
using System.Collections.Generic;
using System.Linq;
using System.Data;
using SIGO.Core.Models;

namespace SIGO.Data.Repositories
{
    /// <summary>
    /// Repositório para operações com turnos
    /// </summary>
    public class TurnoRepository
    {
        private readonly DatabaseManager _db;

        public TurnoRepository(DatabaseManager db)
        {
            _db = db;
        }

        public Turno? GetById(int id)
        {
            var dt = _db.ExecuteQuery("SELECT * FROM turnos WHERE id = @id", ("@id", id));
            return dt.Rows.Count > 0 ? MapToTurno(dt.Rows[0]) : null;
        }

        public Turno? GetByCodigo(string codigo)
        {
            var dt = _db.ExecuteQuery("SELECT * FROM turnos WHERE codigo = @codigo", ("@codigo", codigo));
            return dt.Rows.Count > 0 ? MapToTurno(dt.Rows[0]) : null;
        }

        public List<Turno> GetAll()
        {
            var dt = _db.ExecuteQuery("SELECT * FROM turnos ORDER BY codigo");
            var turnos = new List<Turno>();
            foreach (DataRow row in dt.Rows)
            {
                turnos.Add(MapToTurno(row));
            }
            return turnos;
        }

        public List<Turno> GetActive()
        {
            var dt = _db.ExecuteQuery("SELECT * FROM turnos WHERE is_active = 1 ORDER BY codigo");
            var turnos = new List<Turno>();
            foreach (DataRow row in dt.Rows)
            {
                turnos.Add(MapToTurno(row));
            }
            return turnos;
        }

        /// <summary>
        /// Obter o turno ativo no horário especificado
        /// </summary>
        public Turno? GetActiveAtTime(DateTime dateTime)
        {
            var turnos = GetActive();
            return turnos.FirstOrDefault(t => t.IsActiveAt(dateTime));
        }

        public List<Turno> GetByUsuario(int usuarioId)
        {
            var dt = _db.ExecuteQuery(
                @"SELECT t.* FROM turnos t
                  INNER JOIN usuario_turno ut ON t.id = ut.turno_id
                  WHERE ut.usuario_id = @usuario_id AND t.is_active = 1
                  ORDER BY t.codigo",
                ("@usuario_id", usuarioId)
            );
            var turnos = new List<Turno>();
            foreach (DataRow row in dt.Rows)
            {
                turnos.Add(MapToTurno(row));
            }
            return turnos;
        }

        public int Create(Turno turno)
        {
            var result = _db.ExecuteCommand(
                @"INSERT INTO turnos (codigo, descricao, hora_inicio, hora_fim, is_active, created_at)
                  VALUES (@codigo, @descricao, @hora_inicio, @hora_fim, @is_active, @created_at)",
                ("@codigo", turno.Codigo),
                ("@descricao", turno.Descricao),
                ("@hora_inicio", turno.HoraInicio.ToString(@"hh\:mm\:ss")),
                ("@hora_fim", turno.HoraFim.ToString(@"hh\:mm\:ss")),
                ("@is_active", turno.IsActive ? 1 : 0),
                ("@created_at", turno.CreatedAt)
            );

            var lastId = _db.ExecuteScalar("SELECT last_insert_rowid()");
            return Convert.ToInt32(lastId);
        }

        public bool Update(Turno turno)
        {
            var result = _db.ExecuteCommand(
                @"UPDATE turnos SET codigo = @codigo, descricao = @descricao, 
                  hora_inicio = @hora_inicio, hora_fim = @hora_fim, is_active = @is_active, updated_at = @updated_at
                  WHERE id = @id",
                ("@id", turno.Id),
                ("@codigo", turno.Codigo),
                ("@descricao", turno.Descricao),
                ("@hora_inicio", turno.HoraInicio.ToString(@"hh\:mm\:ss")),
                ("@hora_fim", turno.HoraFim.ToString(@"hh\:mm\:ss")),
                ("@is_active", turno.IsActive ? 1 : 0),
                ("@updated_at", DateTime.Now)
            );
            return result > 0;
        }

        public bool Delete(int turnoId)
        {
            return _db.ExecuteCommand("DELETE FROM turnos WHERE id = @id", ("@id", turnoId)) > 0;
        }

        private Turno MapToTurno(DataRow row)
        {
            return new Turno
            {
                Id = Convert.ToInt32(row["id"]),
                Codigo = row["codigo"].ToString() ?? string.Empty,
                Descricao = row["descricao"].ToString() ?? string.Empty,
                HoraInicio = ParseTimeSpan(row["hora_inicio"]),
                HoraFim = ParseTimeSpan(row["hora_fim"]),
                IsActive = Convert.ToInt32(row["is_active"]) == 1,
                CreatedAt = (DateTime)row["created_at"],
                UpdatedAt = row["updated_at"] != DBNull.Value ? (DateTime)row["updated_at"] : null
            };
        }

        private TimeSpan ParseTimeSpan(object value)
        {
            var strValue = value?.ToString() ?? "00:00:00";
            
            // Se for um formato de data completo (ex: 05/02/2026 06:00:00), extrair apenas o tempo
            if (DateTime.TryParse(strValue, out DateTime dt))
            {
                return dt.TimeOfDay;
            }
            
            // Caso contrário, tenta o parse padrão do TimeSpan
            if (TimeSpan.TryParse(strValue, out TimeSpan ts))
            {
                return ts;
            }
            
            return TimeSpan.Zero;
        }
    }
}
