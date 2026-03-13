using System;
using System.Collections.Generic;
using System.Linq;
using System.Data;
using SIGO.Core.Models;

namespace SIGO.Data.Repositories
{
    /// <summary>
    /// Repositório genérico para operações comuns com tabelas operacionais
    /// </summary>
    public class OperationalRepository
    {
        private readonly DatabaseManager _db;

        public OperationalRepository(DatabaseManager db)
        {
            _db = db;
        }

        public DataTable GetByDate(string tableName, DateTime dataOperacional)
        {
            return _db.ExecuteQuery(
                $"SELECT * FROM {tableName} WHERE data_operacional = @data ORDER BY id",
                ("@data", dataOperacional.Date)
            );
        }

        public DataTable GetByDateRange(string tableName, DateTime startDate, DateTime endDate)
        {
            return _db.ExecuteQuery(
                $"SELECT * FROM {tableName} WHERE data_operacional BETWEEN @start AND @end ORDER BY data_operacional DESC, id",
                ("@start", startDate.Date),
                ("@end", endDate.Date)
            );
        }

        public int Insert(string tableName, Dictionary<string, object> values)
        {
            var columns = string.Join(", ", values.Keys);
            var paramNames = string.Join(", ", values.Keys.Select(k => "@" + k));
            var sql = $"INSERT INTO {tableName} ({columns}) VALUES ({paramNames})";

            var parameters = values.Select(kvp => ("@" + kvp.Key, kvp.Value)).ToArray();
            _db.ExecuteCommand(sql, parameters);

            var lastId = _db.ExecuteScalar("SELECT last_insert_rowid()");
            return Convert.ToInt32(lastId);
        }

        public bool Update(string tableName, int id, Dictionary<string, object> values)
        {
            var setClause = string.Join(", ", values.Keys.Select(k => $"{k} = @{k}"));
            var sql = $"UPDATE {tableName} SET {setClause} WHERE id = @id";

            var parameters = values.Select(kvp => ("@" + kvp.Key, kvp.Value)).ToList();
            parameters.Add(("@id", id));

            var result = _db.ExecuteCommand(sql, parameters.ToArray());
            return result > 0;
        }

        public bool Delete(string tableName, int id)
        {
            return _db.ExecuteCommand($"DELETE FROM {tableName} WHERE id = @id", ("@id", id)) > 0;
        }

        public bool Lock(string tableName, int id)
        {
            return _db.ExecuteCommand($"UPDATE {tableName} SET locked = 1 WHERE id = @id", ("@id", id)) > 0;
        }

        public bool LockByDate(string tableName, DateTime dataOperacional)
        {
            return _db.ExecuteCommand(
                $"UPDATE {tableName} SET locked = 1 WHERE data_operacional = @data",
                ("@data", dataOperacional.Date)
            ) > 0;
        }

        public int CountByDate(string tableName, DateTime dataOperacional)
        {
            var result = _db.ExecuteScalar(
                $"SELECT COUNT(*) FROM {tableName} WHERE data_operacional = @data",
                ("@data", dataOperacional.Date)
            );
            return Convert.ToInt32(result ?? 0);
        }

        public bool IsDateLocked(string tableName, DateTime dataOperacional)
        {
            var result = _db.ExecuteScalar(
                $"SELECT COUNT(*) FROM {tableName} WHERE data_operacional = @data AND locked = 1",
                ("@data", dataOperacional.Date)
            );
            var count = Convert.ToInt32(result ?? 0);
            var totalCount = CountByDate(tableName, dataOperacional);
            return count > 0 && count == totalCount;
        }
    }
}
