using System.Data;

namespace SIGO.Core.Interfaces
{
    public interface IDatabaseManager
    {
        DataTable ExecuteQuery(string sql, params (string, object?)[] parameters);
        int ExecuteCommand(string sql, params (string, object?)[] parameters);
    }
}
