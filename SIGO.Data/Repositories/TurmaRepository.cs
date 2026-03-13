using System;
using System.Collections.Generic;
using System.Data;
using SIGO.Core.Models;

namespace SIGO.Data.Repositories
{
    /// <summary>
    /// Repositório para operações com turmas
    /// </summary>
    public class TurmaRepository
    {
        private readonly DatabaseManager _db;

        public TurmaRepository(DatabaseManager db)
        {
            _db = db;
        }

        /// <summary>
        /// Obtém turma por ID
        /// </summary>
        public Turma? GetById(int id)
        {
            var dt = _db.ExecuteQuery("SELECT * FROM turmas WHERE id = @id", ("@id", id));
            return dt.Rows.Count > 0 ? MapToTurma(dt.Rows[0]) : null;
        }

        /// <summary>
        /// Obtém turma por código (A, B, C, D, E)
        /// </summary>
        public Turma? GetByCodigo(string codigo)
        {
            var dt = _db.ExecuteQuery("SELECT * FROM turmas WHERE codigo = @codigo", ("@codigo", codigo));
            return dt.Rows.Count > 0 ? MapToTurma(dt.Rows[0]) : null;
        }

        /// <summary>
        /// Obtém todas as turmas
        /// </summary>
        public List<Turma> GetAll()
        {
            var dt = _db.ExecuteQuery("SELECT * FROM turmas ORDER BY codigo");
            var turmas = new List<Turma>();
            foreach (DataRow row in dt.Rows)
            {
                turmas.Add(MapToTurma(row));
            }
            return turmas;
        }

        /// <summary>
        /// Obtém apenas turmas ativas
        /// </summary>
        public List<Turma> GetActive()
        {
            var dt = _db.ExecuteQuery("SELECT * FROM turmas WHERE is_active = 1 ORDER BY codigo");
            var turmas = new List<Turma>();
            foreach (DataRow row in dt.Rows)
            {
                turmas.Add(MapToTurma(row));
            }
            return turmas;
        }

        /// <summary>
        /// Cria nova turma
        /// </summary>
        public int Create(Turma turma)
        {
            var result = _db.ExecuteCommand(
                @"INSERT INTO turmas (codigo, descricao, is_active, created_at)
                  VALUES (@codigo, @descricao, @is_active, @created_at)",
                ("@codigo", turma.Codigo),
                ("@descricao", turma.Descricao),
                ("@is_active", turma.IsActive ? 1 : 0),
                ("@created_at", turma.CreatedAt)
            );

            var lastId = _db.ExecuteScalar("SELECT last_insert_rowid()");
            return Convert.ToInt32(lastId);
        }

        /// <summary>
        /// Atualiza turma
        /// </summary>
        public bool Update(Turma turma)
        {
            var result = _db.ExecuteCommand(
                @"UPDATE turmas SET 
                    codigo = @codigo, 
                    descricao = @descricao, 
                    is_active = @is_active, 
                    updated_at = @updated_at
                  WHERE id = @id",
                ("@id", turma.Id),
                ("@codigo", turma.Codigo),
                ("@descricao", turma.Descricao),
                ("@is_active", turma.IsActive ? 1 : 0),
                ("@updated_at", DateTime.Now)
            );
            return result > 0;
        }

        /// <summary>
        /// Alterna status ativo/inativo
        /// </summary>
        public bool ToggleActive(int turmaId, bool isActive)
        {
            var result = _db.ExecuteCommand(
                "UPDATE turmas SET is_active = @is_active, updated_at = @updated_at WHERE id = @id",
                ("@id", turmaId),
                ("@is_active", isActive ? 1 : 0),
                ("@updated_at", DateTime.Now)
            );
            return result > 0;
        }

        /// <summary>
        /// Deleta turma
        /// </summary>
        public bool Delete(int turmaId)
        {
            // Verificar se há usuários nesta turma
            var usersCount = _db.ExecuteScalar("SELECT COUNT(*) FROM users WHERE turma_id = @turma_id", ("@turma_id", turmaId));
            if (Convert.ToInt32(usersCount) > 0)
            {
                throw new InvalidOperationException("Não é possível deletar turma com usuários associados.");
            }

            return _db.ExecuteCommand("DELETE FROM turmas WHERE id = @id", ("@id", turmaId)) > 0;
        }

        /// <summary>
        /// Garante que as 5 turmas padrão existam
        /// </summary>
        public void EnsureDefaultTurmasExist()
        {
            foreach (var codigo in TurmasCodigos.TodasTurmas)
            {
                var exists = GetByCodigo(codigo);
                if (exists == null)
                {
                    var turma = new Turma(codigo, $"Turma {codigo}");
                    Create(turma);
                }
            }
        }

        /// <summary>
        /// Mapeia DataRow para Turma
        /// </summary>
        private Turma MapToTurma(DataRow row)
        {
            return new Turma
            {
                Id = Convert.ToInt32(row["id"]),
                Codigo = row["codigo"].ToString() ?? string.Empty,
                Descricao = row["descricao"].ToString() ?? string.Empty,
                IsActive = Convert.ToInt32(row["is_active"]) == 1,
                CreatedAt = (DateTime)row["created_at"],
                UpdatedAt = row["updated_at"] != DBNull.Value ? (DateTime)row["updated_at"] : null
            };
        }
    }
}
