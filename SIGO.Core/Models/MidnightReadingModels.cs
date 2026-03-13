using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SIGO.Core.Models
{
    public class ModelBase : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        protected bool SetField<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }
    }

    public class MidnightReadingSession : ModelBase
    {
        public int Id { get; set; }
        public DateTime ReadingDate { get; set; }
        public int UserId { get; set; }
        public bool IsCompleted { get; set; }
        public DateTime? CompletedAt { get; set; }
        public string Supervisor { get; set; } = string.Empty;
        public string Operador { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }

        public List<MidnightReadingValue> Values { get; set; } = new List<MidnightReadingValue>();
        public List<GeneratorReading> GeneratorReadings { get; set; } = new List<GeneratorReading>();

        // Tanques HFO/LFO - Leituras de Régua (Campo)
        public decimal? HFO_Tank1_Level_Rule { get; set; }
        public decimal? HFO_Tank2_Level_Rule { get; set; }
        public decimal? HFO_BufferTank_Level_Rule { get; set; }
        public decimal? HFO_DayTank_Level_Rule { get; set; }
        public decimal? LFO_StorageTankLevel_Rule { get; set; }

        // Medidores de Energia
        public decimal? AEE_911 { get; set; }
        public decimal? AEE_913 { get; set; }

        // Separadores HFO Genéricos
        public decimal? Separador_PBB901_1 { get; set; }
        public decimal? Separador_PBB901_2 { get; set; }
        public decimal? Separador_PBB901_3 { get; set; }
        public decimal? Separador_PBB902_1 { get; set; }
        public decimal? Separador_PBB902_2 { get; set; }
        public decimal? Separador_PBB902_3 { get; set; }
    }

    public class MidnightReadingValue : ModelBase
    {
        private double? _currentDayValue;
        private double? _previousDayValue;
        private double? _referenceMonthEnd;
        private double? _difference;
        private string? _currentDayText;
        private string? _previousDayText;

        public int Id { get; set; }
        public int SessionId { get; set; }
        public string Group { get; set; } = string.Empty; // Renamed from Category
        public string TagName { get; set; } = string.Empty;
        public string Item { get; set; } = string.Empty;  // Renamed from Description
        public bool IsNumeric { get; set; } = true;

        public double? CurrentDayValue
        {
            get => _currentDayValue;
            set 
            { 
                if (SetField(ref _currentDayValue, value)) 
                {
                    OnPropertyChanged(nameof(IsFilled));
                }
            }
        }

        public string? CurrentDayText
        {
            get => _currentDayText;
            set 
            { 
                if (SetField(ref _currentDayText, value))
                    OnPropertyChanged(nameof(IsFilled));
            }
        }

        public string ReadingUnit { get; set; } = string.Empty;

        public double? PreviousDayValue
        {
            get => _previousDayValue;
            set => SetField(ref _previousDayValue, value);
        }

        public string? PreviousDayText
        {
            get => _previousDayText;
            set => SetField(ref _previousDayText, value);
        }

        public double? ReferenceMonthEnd
        {
            get => _referenceMonthEnd;
            set => SetField(ref _referenceMonthEnd, value);
        }

        public double? Difference
        {
            get => _difference;
            set => SetField(ref _difference, value);
        }

        public bool IsFilled => IsNumeric ? CurrentDayValue.HasValue : !string.IsNullOrWhiteSpace(CurrentDayText);

        private bool _isCsv;
        public bool IsCSV
        {
            get => _isCsv;
            set => SetField(ref _isCsv, value);
        }

        private bool _isReadOnly;
        public bool IsReadOnly
        {
            get => _isReadOnly;
            set => SetField(ref _isReadOnly, value);
        }

        /// <summary>
        /// Número de casas decimais apropriado para este campo baseado em seu tipo
        /// </summary>
        public int DecimalPlaces
        {
            get
            {
                if (!IsNumeric) return 0;

                // Partidas: sempre inteiro
                if (TagName.StartsWith("ENGINE_") || Item.Contains("PARTIDAS", StringComparison.OrdinalIgnoreCase))
                    return 0;

                // Horímetros: sempre inteiro (motor conta de hora em hora)
                if (TagName.StartsWith("HMR_") || Item.Contains("HORIMETRO", StringComparison.OrdinalIgnoreCase) ||
                    Item.Contains("HRM", StringComparison.OrdinalIgnoreCase))
                    return 0;

                // Energia em MWh: 3 casas decimais
                if (Item.Contains("MWh", StringComparison.OrdinalIgnoreCase) ||
                    Item.Contains("MVArh", StringComparison.OrdinalIgnoreCase) ||
                    TagName.Contains("AEE") || TagName.Contains("BAO") || TagName.Contains("BAA") || TagName.Contains("BAE"))
                    return 3;

                // Combustível em KG: máximo 2 casas decimais (mas trim de zeros será aplicado)
                if (Item.Contains("KG", StringComparison.OrdinalIgnoreCase) ||
                    Item.Contains("COMBUSTIVEL", StringComparison.OrdinalIgnoreCase) ||
                    TagName.StartsWith("S01_") || TagName.StartsWith("FLUXOMETRO_") ||
                    Item.Contains("FEEDER HFO", StringComparison.OrdinalIgnoreCase))
                    return 2;

                // Nível de tanques em m³: 2 casas decimais
                if (Item.Contains("M3", StringComparison.OrdinalIgnoreCase) || Item.Contains("M³", StringComparison.OrdinalIgnoreCase) ||
                    Item.Contains("TANK LEVEL", StringComparison.OrdinalIgnoreCase) ||
                    Item.Contains("TANQUE", StringComparison.OrdinalIgnoreCase))
                    return 2;

                // Nível Carter em CM: inteiro
                if (Item.Contains("CM", StringComparison.OrdinalIgnoreCase) && Item.Contains("CARTER", StringComparison.OrdinalIgnoreCase))
                    return 0;

                // Litros (óleo): 1 casa decimal
                if (Item.Contains("LITROS", StringComparison.OrdinalIgnoreCase))
                    return 1;

                // Contadores (caminhões, acidentes, dias): inteiro
                if (Item.Contains("QUANTIDADE", StringComparison.OrdinalIgnoreCase) ||
                    Item.Contains("ACIDENTES", StringComparison.OrdinalIgnoreCase) ||
                    Item.Contains("DIAS SEM", StringComparison.OrdinalIgnoreCase) ||
                    Item.Contains("CAMINHÕES", StringComparison.OrdinalIgnoreCase))
                    return 0;

                // kWh geração: máximo 2 casas decimais (mas trim de zeros será aplicado)
                if (TagName.StartsWith("KWH_"))
                    return 2;

                // Padrão: 2 casas decimais
                return 2;
            }
        }

        /// <summary>
        /// String format apropriado para este campo (ex: "N0", "N2", "N3")
        /// </summary>
        public string StringFormat => $"N{DecimalPlaces}";
    }

    public enum UgFieldType
    {
        Horimetro,
        Partidas,
        Geracao,
        ConsumoCombustivelVol,
        ConsumoCombustivelPeso,
        NivelCarter,
        LavagemTurbina,
        Status,
        DescricaoIndisponibilidade,
        PrevisaoRetorno,
        AbastecimentoLubrificante,
        SeparadorLub,
        Unknown
    }

    public class UgFieldInfo
    {
        public int UgId { get; set; }
        public UgFieldType FieldType { get; set; }
        public string OriginalName { get; set; } = string.Empty;
    }

    public class GeneratorReading : ModelBase
    {
        private decimal? _genKwh;
        private decimal? _genKvarh;
        private decimal? _hmr1;
        private decimal? _fluxometroKg;
        private string _status = string.Empty;

        public int Id { get; set; }
        public int SessionId { get; set; }
        public int GeneratorNumber { get; set; }

        public decimal? AEE_911_MWh { get; set; }
        public decimal? AEE_912_MWh { get; set; }
        public decimal? AEE_913_MWh { get; set; }

        public decimal? Gen_kWh { get => _genKwh; set => SetField(ref _genKwh, value); }
        public decimal? Gen_kVArh { get => _genKvarh; set => SetField(ref _genKvarh, value); }
        public decimal? HMR_1 { get => _hmr1; set => SetField(ref _hmr1, value); }
        public decimal? HMR_2 { get; set; }
        public decimal? HMR_3 { get; set; }
        public decimal? HMR_4 { get; set; }
        public decimal? HMR_5 { get; set; }

        public int? NumeroPartidas { get; set; }
        public decimal? Fluxometro_KG { get => _fluxometroKg; set => SetField(ref _fluxometroKg, value); }
        public decimal? ConsumoCombustivel_S01 { get; set; }
        public decimal? SeparadorLub { get; set; }
        public decimal? NivelCarter_CM { get; set; }
        public decimal? LavagemTurbina { get; set; }

        public string Status { get => _status; set => SetField(ref _status, value); }
        public string DescricaoIndisponibilidade { get; set; } = string.Empty;
        public string PrevisaoRetorno { get; set; } = string.Empty;
        public decimal? AbastecimentoLubOil_Litros { get; set; }

        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }

        public string GeneratorName => $"Gerador {GeneratorNumber:D2}";
    }
}
