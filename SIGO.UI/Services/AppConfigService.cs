using System;
using SIGO.Data;

namespace SIGO.UI.Services
{
    public class AppConfigService
    {
        private readonly DatabaseManager _db;

        public AppConfigService(DatabaseManager db)
        {
            _db = db;
        }

        public decimal GetPci()
        {
            try
            {
                var result = _db.ExecuteScalar("SELECT valor_decimal FROM operational_settings WHERE chave = 'PCI_PADRAO'");
                if (result != null && result != DBNull.Value)
                {
                    return Convert.ToDecimal(result);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AppConfigService] Erro ao buscar PCI: {ex.Message}");
            }
            return 40.97m; // Valor padrão estipulado no painel_heat_rate.txt
        }

        public void SetPci(decimal pciValue)
        {
            try
            {
                _db.ExecuteCommand(
                    "UPDATE operational_settings SET valor_decimal = @valor, updated_at = CURRENT_TIMESTAMP WHERE chave = 'PCI_PADRAO'",
                    ("@valor", pciValue)
                );
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AppConfigService] Erro ao definir PCI: {ex.Message}");
                throw;
            }
        }
    }
}
