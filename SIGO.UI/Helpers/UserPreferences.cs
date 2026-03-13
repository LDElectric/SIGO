using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace SIGO.UI.Helpers
{
    /// <summary>
    /// Gerencia preferências do usuário persistidas entre sessões
    /// </summary>
    public class UserPreferences
    {
        private static readonly Encoding Utf8BomEncoding = new UTF8Encoding(true);

        private static readonly string PreferencesFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SIGO",
            "user_preferences.json"
        );

        public bool ShowPreviousDayColumn { get; set; } = false;
        public bool ShowMonthReferenceColumn { get; set; } = false;

        /// <summary>
        /// Carrega preferências do arquivo. Retorna instância padrão se arquivo não existir.
        /// </summary>
        public static UserPreferences Load()
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"[UserPreferences] Tentando carregar de: {PreferencesFilePath}");
                if (File.Exists(PreferencesFilePath))
                {
                    string json = File.ReadAllText(PreferencesFilePath);
                    System.Diagnostics.Debug.WriteLine($"[UserPreferences] JSON lido: {json}");
                    var prefs = JsonSerializer.Deserialize<UserPreferences>(json);
                    if (prefs != null)
                    {
                        System.Diagnostics.Debug.WriteLine($"[UserPreferences] Carregado: ShowPreviousDay={prefs.ShowPreviousDayColumn}, ShowMonthReference={prefs.ShowMonthReferenceColumn}");
                        return prefs;
                    }
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"[UserPreferences] Arquivo não existe, usando valores padrão");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[UserPreferences] Erro ao carregar: {ex.Message}");
            }

            return new UserPreferences();
        }

        /// <summary>
        /// Salva preferências no arquivo
        /// </summary>
        public void Save()
        {
            try
            {
                string? directory = Path.GetDirectoryName(PreferencesFilePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
                System.Diagnostics.Debug.WriteLine($"[UserPreferences] Salvando: {json}");
                File.WriteAllText(PreferencesFilePath, json, Utf8BomEncoding);
                System.Diagnostics.Debug.WriteLine($"[UserPreferences] Salvo em: {PreferencesFilePath}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[UserPreferences] Erro ao salvar: {ex.Message}");
            }
        }
    }
}
