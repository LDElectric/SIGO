using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SIGO.Data.Repositories
{
    /// <summary>
    /// Extensão com métodos assíncronos para GeneratorReadingRepository
    /// </summary>
    public partial class GeneratorReadingRepository
    {
        /// <summary>
        /// Salva leituras do gerador de forma assíncrona
        /// </summary>
        public async Task SaveReadingsAsync(IEnumerable<Core.Models.GeneratorReading> readings)
        {
            await Task.Run(() => SaveReadings(readings));
        }

        /// <summary>
        /// Salva uma leitura do gerador de forma assíncrona
        /// </summary>
        public async Task SaveReadingAsync(Core.Models.GeneratorReading reading)
        {
            await Task.Run(() => SaveReading(reading));
        }
    }
}

