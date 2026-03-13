using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using SIGO.Core.Models;

namespace SIGO.Data.Repositories
{
    /// <summary>
    /// Extensão com métodos assíncronos para MidnightReadingRepository
    /// Permite operações não-bloqueantes durante carregamento de dados
    /// </summary>
    public partial class MidnightReadingRepository
    {
        /// <summary>
        /// Obtém a data mais recente de sessão concluída assincronamente
        /// </summary>
        public async Task<DateTime?> GetLatestCompletedSessionDateAsync()
        {
            return await Task.Run(() => GetLatestCompletedSessionDate());
        }

        /// <summary>
        /// Obtém valor da última leitura assincronamente
        /// </summary>
        public async Task<(double? num, string txt)> GetLastReadingValueAsync(DateTime beforeDate, string tagName)
        {
            return await Task.Run(() => GetLastReadingValue(beforeDate, tagName));
        }

        /// <summary>
        /// Garante sessão de forma assíncrona
        /// </summary>
        public async Task<(int sessionId, bool isCompleted)> EnsureSessionAsync(DateTime date, int userId = 1)
        {
            return await Task.Run(() => EnsureSession(date, userId));
        }
    }
}

