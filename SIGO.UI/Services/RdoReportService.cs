using System;
using System.IO;
using System.Text.Json;
using System.Reflection;
using System.Collections.Generic;
using SIGO.Core.Models.Dtos;

namespace SIGO.UI.Services
{
    public class RdoReportService
    {
        public string GenerateRdoHtml(RdoDto data, string templatePath)
        {
            if (!File.Exists(templatePath))
            {
                throw new FileNotFoundException("Template não encontrado", templatePath);
            }

            string htmlContent = File.ReadAllText(templatePath);

            // Replace cells with IDs
            // Simplified approach: Serialize DTO to Dict or use Reflection
            var properties = typeof(RdoDto).GetProperties();
            foreach (var prop in properties)
            {
                var attr = Attribute.GetCustomAttribute(prop, typeof(System.Text.Json.Serialization.JsonPropertyNameAttribute)) as System.Text.Json.Serialization.JsonPropertyNameAttribute;
                if (attr != null)
                {
                    string id = attr.Name;
                    var value = prop.GetValue(data)?.ToString() ?? "";
                    
                    // Simple replacement for id="id_name"></td>
                    // This covers the empty case
                    htmlContent = htmlContent.Replace($"id=\"{id}\"></td>", $"id=\"{id}\">{value}</td>");
                    
                    // Also cover case where there might be whitespace or existing content (though template is empty)
                    // A more robust regex could be used, but strict replacement is safer for now to avoid accidental changes
                    // If the template has id="x" ></td> with spaces, this simple replace might fail. 
                    // Let's use a slightly more flexible approach if needed, but the template looked clean.
                }
            }

            return htmlContent;
        }

        public RdoDto GetMockData()
        {
            // December 7, 2025 mock data - simulating realistic operational values
            var data = new RdoDto
            {
                DataOperacional = new DateTime(2025, 12, 7),
                
                // 1. ENERGIA / ENERGY TOTALS
                TotalGeracao = "283.6",
                TotalPotMedia = "16.2",
                TotalAcumMes = "2850.7",
                TotalPartidas = "120",
                MediaPartidas = "6.0",
                MediaHsOpMes = "720.5",
                
                // 2. LIQUID ENERGY
                TotalGeracaoLiq = "278.4",
                TotalPotLiqMedia = "15.9",
                TotalAcumMesLiq = "2795.2",
                
                // 3. OIL LEVELS
                Ug01CarterNivel = "18.0",
                Ug02CarterNivel = "17.5",
                
                // 4. FUEL TANKS
                HfoTq1WoisFinal = "500.0",
                HfoTq1WoisInicial = "510.0",
                HfoTq2WoisFinal = "450.0",
                HfoTq2WoisInicial = "460.0",
                
                // 5. Daily performance
                Ug01Geracao = "14.1",
                Ug01PotMedia = "0.8",
                Ug02Geracao = "13.8",
                Ug02PotMedia = "0.79",
            };

            // 6. Populate UGs list (20 units)
            for (int i = 1; i <= 20; i++)
            {
                data.Ugs.Add(new UgDataDto 
                { 
                    Id = i, 
                    Nome = $"UG-{i:D2}",
                    Geracao = (14.0 + (i % 3)).ToString(),
                    PotMedia = "0.8",
                    AcumMes = (280.0 + (i * 5)).ToString(),
                    Partidas = "6",
                    TempoOp = "24:00",
                    Horimetro = "35000",
                    Lavagem = i % 5 == 0 ? "Sim" : "Não",
                    LavagemPerc = i % 5 == 0 ? 0 : 5
                });
            }

            // 7. BAA Consumption (Auxiliar Power)
            data.Baa901Consumo = "2.5";
            data.Baa901PotMedia = "0.10";
            data.Baa901AcumMes = "60.2";
            data.Baa902Consumo = "2.3";
            data.Baa902PotMedia = "0.09";
            data.Baa902AcumMes = "55.8";
            data.Baa903Consumo = "2.1";
            data.Baa903PotMedia = "0.09";
            data.Baa903AcumMes = "50.4";
            data.Baa904Consumo = "1.9";
            data.Baa904PotMedia = "0.08";
            data.Baa904AcumMes = "45.6";

            // 8. Total auxiliar consumption
            data.TotalConsumoMwh = "8.8";
            data.TotalConsumoPotMedia = "0.36";
            data.TotalConsumoAcumMes = "212.0";

            // 9. Populate Separadores list (20 oil separators)
            for (int i = 1; i <= 20; i++)
            {
                data.Separadores.Add(new SeparadorDataDto
                {
                    Id = i,
                    Nome = $"SEP-{i:D2}",
                    HorasDia = "24",
                    HorasMes = (720 + (i * 10)).ToString(),
                    Horimetro = (28000 + (i * 500)).ToString()
                });
            }

            return data;
        }
    }
}
