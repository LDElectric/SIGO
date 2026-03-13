using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace SIGO.UI.Services
{
    public sealed class SadoUiState
    {
        public DateTime? DataInicio { get; set; }
        public DateTime? DataFim { get; set; }
        public bool IsGraphMode { get; set; }
        public int DataGranularityIndex { get; set; }
        public int AnalysisModeIndex { get; set; }
        public int AxisModeIndex { get; set; }
        public int DataJoinModeIndex { get; set; }
        public List<string> SelectedAtivoIds { get; set; } = new();
        public List<string> SelectedMetricSuffixes { get; set; } = new();
    }

    public sealed class SadoUiStateService
    {
        private static readonly Encoding Utf8BomEncoding = new UTF8Encoding(true);

        private static readonly string StateFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SIGO",
            "sado_ui_state.json");

        public SadoUiState Load()
        {
            try
            {
                if (!File.Exists(StateFilePath))
                {
                    return new SadoUiState();
                }

                var json = File.ReadAllText(StateFilePath);
                var state = JsonSerializer.Deserialize<SadoUiState>(json);
                return state ?? new SadoUiState();
            }
            catch
            {
                return new SadoUiState();
            }
        }

        public void Save(SadoUiState state)
        {
            try
            {
                var directory = Path.GetDirectoryName(StateFilePath);
                if (!string.IsNullOrWhiteSpace(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var json = JsonSerializer.Serialize(state, new JsonSerializerOptions
                {
                    WriteIndented = true
                });

                File.WriteAllText(StateFilePath, json, Utf8BomEncoding);
            }
            catch
            {
                // Intencionalmente silencioso para nao interromper fluxo da tela.
            }
        }
    }
}
