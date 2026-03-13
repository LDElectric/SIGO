using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SIGO.Core.Helpers;
using SIGO.Core.Models;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.UI.Views
{
    public partial class ControleBalancaPage : Page
    {
        private readonly DatabaseManager _dbManager;
        private readonly MidnightReadingRepository _midnightReadingRepository;
        private readonly ControleResiduosOleososRepository _residuosRepository;
        private DateTime _operationalDate;
        private bool _operationalStartPending;

        public ObservableCollection<BalancaFieldViewModel> HfoItems { get; } = new();
        public ObservableCollection<BalancaFieldViewModel> LfoItems { get; } = new();
        public ObservableCollection<BalancaFieldViewModel> LubItems { get; } = new();
        public ObservableCollection<BalancaFieldViewModel> BorraItems { get; } = new();
        public ObservableCollection<BalancaFieldViewModel> OleoUsadoItems { get; } = new();

        public ControleBalancaPage()
        {
            InitializeComponent();

            _dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager
                ?? throw new InvalidOperationException("DatabaseManager nao inicializado");
            _midnightReadingRepository = new MidnightReadingRepository(_dbManager);
            _residuosRepository = new ControleResiduosOleososRepository(_dbManager);

            DataContext = this;
            BuildFieldDefinitions();
            SyncToOperationalDate();
            LoadAllData();
        }

        private void BuildFieldDefinitions()
        {
            HfoItems.Clear();
            LfoItems.Clear();
            LubItems.Clear();
            BorraItems.Clear();
            OleoUsadoItems.Clear();

            HfoItems.Add(CreateEditableField("CONTROLES DE BALANCA • HFO", "RECEBIDO DIA KG - BALANCA", "HFO_RECEBIDO_DIA_KG_BALANCA", "kg"));
            HfoItems.Add(CreateEditableField("CONTROLES DE BALANCA • HFO", "RECEBIDO DIA KG - NOTA FISCAL", "HFO_RECEBIDO_DIA_KG_NF", "kg"));
            HfoItems.Add(CreateEditableField("CONTROLES DE BALANCA • HFO", "QUANTIDADE DE CAMINHOES DIA", "HFO_QUANTIDADE_CAMINHOES_DIA", "qtd"));

            LfoItems.Add(CreateEditableField("CONTROLES DE BALANCA • LFO", "RECEBIDO DIA KG - BALANCA", "LFO_RECEBIDO_DIA_KG_BALANCA", "kg"));
            LfoItems.Add(CreateEditableField("CONTROLES DE BALANCA • LFO", "RECEBIDO DIA KG - NOTA FISCAL", "LFO_RECEBIDO_DIA_KG_NF", "kg"));
            LfoItems.Add(CreateEditableField("CONTROLES DE BALANCA • LFO", "QUANTIDADE DE CAMINHOES DIA", "LFO_QUANTIDADE_CAMINHOES_DIA", "qtd"));

            LubItems.Add(CreateEditableField("CONTROLES DE BALANCA • OLEO LUBRIFICANTE", "RECEBIDO DIA KG - BALANCA", "LO_RECEBIDO_DIA_KG_BALANCA", "kg"));
            LubItems.Add(CreateEditableField("CONTROLES DE BALANCA • OLEO LUBRIFICANTE", "RECEBIDO DIA KG - NOTA FISCAL", "LO_RECEBIDO_DIA_KG_NF", "kg"));
            LubItems.Add(CreateEditableField("CONTROLES DE BALANCA • OLEO LUBRIFICANTE", "QUANTIDADE DE CAMINHOES DIA", "LO_QUANTIDADE_CAMINHOES_DIA", "qtd"));

            BorraItems.Add(CreateEditableField("CONTROLES DE BALANCA • BORRA", "QUANTIDADE DE CAMINHOES CARREGADOS", "BORRA,_QUANTIDADES_DE_CAMINHÕES_DESC.", "qtd"));
            BorraItems.Add(CreateReadonlyField("CONTROLES DE BALANCA • BORRA", "VOLUME CARREGADO", "BORRA_VOLUME_M3", "m3", "Controle de Residuos Oleosos"));
            BorraItems.Add(CreateEditableField("CONTROLES DE BALANCA • BORRA", "KG CARREGADO", "BORRA,_VOLUME_DESCARREGADO_(KG)", "kg"));

            OleoUsadoItems.Add(CreateEditableField("CONTROLES DE BALANCA • OLEO USADO", "QUANTIDADE DE CAMINHOES CARREGADOS", "LUBE_OIL_USED,_QUANTIDADES_DE_CAMINHÕES_DESC.", "qtd"));
            OleoUsadoItems.Add(CreateReadonlyField("CONTROLES DE BALANCA • OLEO USADO", "VOLUME CARREGADO", "LUBE_OIL_USED_VOLUME_M3", "m3", "Controle de Residuos Oleosos"));
            OleoUsadoItems.Add(CreateEditableField("CONTROLES DE BALANCA • OLEO USADO", "KG CARREGADO", "LUBE_OIL_USED,_VOLUME_DESCARREGADO_(KG)", "kg"));
        }

        private static BalancaFieldViewModel CreateEditableField(string group, string label, string tagSource, string unit)
        {
            return new BalancaFieldViewModel
            {
                Group = group,
                Label = label,
                TagSource = tagSource,
                TagName = TagHelper.GetTagName(tagSource),
                Unit = unit,
                SourceHint = "Controles de Balanca",
                IsReadOnly = false
            };
        }

        private static BalancaFieldViewModel CreateReadonlyField(string group, string label, string tagSource, string unit, string sourceHint)
        {
            return new BalancaFieldViewModel
            {
                Group = group,
                Label = label,
                TagSource = tagSource,
                TagName = TagHelper.GetTagName(tagSource),
                Unit = unit,
                SourceHint = sourceHint,
                IsReadOnly = true
            };
        }

        private void SyncToOperationalDate()
        {
            try
            {
                _operationalStartPending = _midnightReadingRepository.RequiresExplicitOperationalStart();

                if (_operationalStartPending)
                {
                    _operationalDate = DateTime.Today.Date;
                    OperationalDateDisplay.Text = $"Data Operacional: {_operationalDate:dd/MM/yyyy}";
                    StatusText.Text = "⚠️ Operação não iniciada. Modo visualização.";
                    ApplyOperationalEditMode();
                    return;
                }

                _operationalDate = _midnightReadingRepository.GetCurrentOperationalDate().Date;
                _midnightReadingRepository.EnsureSession(_operationalDate);
                OperationalDateDisplay.Text = $"Data Operacional: {_operationalDate:dd/MM/yyyy}";
                StatusText.Text = "Pronto";
                ApplyOperationalEditMode();
            }
            catch (Exception ex)
            {
                _operationalDate = DateTime.MinValue;
                OperationalDateDisplay.Text = "Erro";
                StatusText.Text = $"Erro de sincronizacao: {ex.Message}";
                _operationalStartPending = true;
                ApplyOperationalEditMode();
            }
        }

        private void ApplyOperationalEditMode()
        {
            bool canEdit = !_operationalStartPending;

            foreach (var grid in FindVisualChildren<DataGrid>(this))
            {
                grid.IsReadOnly = !canEdit;
            }

            if (this.FindName("SaveButton") is Button saveButton)
            {
                saveButton.IsEnabled = canEdit;
            }
        }

        private static IEnumerable<T> FindVisualChildren<T>(DependencyObject? parent) where T : DependencyObject
        {
            if (parent == null)
            {
                yield break;
            }

            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
                if (child is T typedChild)
                {
                    yield return typedChild;
                }

                foreach (var descendant in FindVisualChildren<T>(child))
                {
                    yield return descendant;
                }
            }
        }

        private bool EnsureOperationalDateAvailable()
        {
            if (_operationalDate != DateTime.MinValue)
                return true;

            MessageBox.Show(
                "Nao ha data operacional ativa para vincular os controles de balanca.\n\n" +
                "Abra/Inicie a sessao em 'Preenchimento de Leituras' e tente novamente.",
                "Data Operacional Indisponivel",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return false;
        }

        private void LoadAllData()
        {
            if (_operationalDate == DateTime.MinValue)
            {
                ClearValues();
                return;
            }

            var session = _midnightReadingRepository.GetSession(_operationalDate);
            var readingByTag = new Dictionary<string, MidnightReadingValue>(StringComparer.OrdinalIgnoreCase);
            if (session.sessionId.HasValue)
            {
                foreach (var reading in _midnightReadingRepository.GetReadingsForSession(session.sessionId.Value))
                {
                    if (!string.IsNullOrWhiteSpace(reading.TagName))
                    {
                        readingByTag[reading.TagName] = reading;
                    }
                }
            }

            ApplyReadings(HfoItems, readingByTag);
            ApplyReadings(LfoItems, readingByTag);
            ApplyReadings(LubItems, readingByTag);
            ApplyReadings(BorraItems, readingByTag);
            ApplyReadings(OleoUsadoItems, readingByTag);

            SyncResidueVolumes();
            StatusText.Text = "Dados carregados.";
        }

        private void ApplyReadings(IEnumerable<BalancaFieldViewModel> fields, Dictionary<string, MidnightReadingValue> readingByTag)
        {
            foreach (var field in fields)
            {
                if (readingByTag.TryGetValue(field.TagName, out var reading) && reading.CurrentDayValue.HasValue)
                {
                    field.ValueText = FormatValue(reading.CurrentDayValue.Value, field.Unit);
                }
                else
                {
                    field.ValueText = string.Empty;
                }
            }
        }

        private void SyncResidueVolumes()
        {
            try
            {
                var resumo = _residuosRepository.GetResumo(_operationalDate);
                if (BorraItems.FirstOrDefault(x => x.TagName == TagHelper.GetTagName("BORRA_VOLUME_M3")) is { } borraVolume)
                {
                    var value = resumo.TryGetValue("BorraDia", out var borraDia) ? borraDia : 0m;
                    borraVolume.ValueText = value.ToString("N2", CultureInfo.GetCultureInfo("pt-BR"));
                }

                if (OleoUsadoItems.FirstOrDefault(x => x.TagName == TagHelper.GetTagName("LUBE_OIL_USED_VOLUME_M3")) is { } oleoVolume)
                {
                    var value = resumo.TryGetValue("OleoUsadoDia", out var oleoDia) ? oleoDia : 0m;
                    oleoVolume.ValueText = value.ToString("N2", CultureInfo.GetCultureInfo("pt-BR"));
                }
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Aviso: nao foi possivel sincronizar volume de residuos ({ex.Message}).";
            }
        }

        private void ClearValues()
        {
            foreach (var field in EnumerateAllFields())
            {
                field.ValueText = string.Empty;
            }
        }

        private IEnumerable<BalancaFieldViewModel> EnumerateAllFields()
        {
            foreach (var field in HfoItems) yield return field;
            foreach (var field in LfoItems) yield return field;
            foreach (var field in LubItems) yield return field;
            foreach (var field in BorraItems) yield return field;
            foreach (var field in OleoUsadoItems) yield return field;
        }

        private static string FormatValue(double value, string unit)
        {
            var culture = CultureInfo.GetCultureInfo("pt-BR");
            if (string.Equals(unit, "qtd", StringComparison.OrdinalIgnoreCase))
                return value.ToString("N0", culture);

            return value.ToString("N2", culture);
        }

        private static bool TryParseValue(string text, out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            return double.TryParse(text, NumberStyles.Any, CultureInfo.GetCultureInfo("pt-BR"), out value)
                || double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out value);
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalDateAvailable())
                return;

            try
            {
                SyncResidueVolumes();

                var (sessionId, _) = _midnightReadingRepository.EnsureSession(_operationalDate);
                int savedCount = 0;

                foreach (var field in EnumerateAllFields())
                {
                    // Regra de negocio: campo vazio nos controles equivale a zero para a data operacional.
                    double? numericValue = 0d;
                    if (TryParseValue(field.ValueText, out var parsed))
                    {
                        numericValue = parsed;
                    }

                    var reading = new MidnightReadingValue
                    {
                        Group = field.Group,
                        Item = field.Label,
                        TagName = field.TagName,
                        IsNumeric = true,
                        CurrentDayValue = numericValue,
                        CurrentDayText = null,
                        ReadingUnit = field.Unit
                    };

                    _midnightReadingRepository.SaveReading(sessionId, reading);
                    savedCount++;
                }

                StatusText.Text = $"{savedCount} campos salvos em {_operationalDate:dd/MM/yyyy}.";
                MessageBox.Show("Controles de balanca salvos com sucesso.", "Sucesso", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao salvar controles de balanca: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            SyncToOperationalDate();
            LoadAllData();
        }
    }

    public class BalancaFieldViewModel : INotifyPropertyChanged
    {
        private string _valueText = string.Empty;

        public string Group { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string TagSource { get; set; } = string.Empty;
        public string TagName { get; set; } = string.Empty;
        public string Unit { get; set; } = string.Empty;
        public string SourceHint { get; set; } = string.Empty;
        public bool IsReadOnly { get; set; }

        public string ValueText
        {
            get => _valueText;
            set
            {
                if (_valueText == value) return;
                _valueText = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ValueText)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
