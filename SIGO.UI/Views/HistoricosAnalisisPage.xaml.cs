using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Input;
using Microsoft.Win32;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;
using OxyPlot.Wpf;
using SIGO.Core.Models;
using SIGO.Core.Services;
using SIGO.Data;
using SIGO.Data.Repositories;
using SIGO.UI.Models;
using SIGO.UI.Services;

namespace SIGO.UI.Views
{
    public partial class HistoricosAnalisisPage : Page
    {
        private IHistoricoUnificadoService? _historicoService;
        private OperationalSettingsRepository? _settingsRepo;
        private DateTime _dataInicio;
        private DateTime _dataFim;
        private List<HistoricoUnificado> _dadosBrutos = new();
        private DataTable _matrizDados = new();
        private readonly Dictionary<string, (string Short, string Long)> _columnHeaderMap = new(StringComparer.OrdinalIgnoreCase);
        private bool _painelMetricasVisivel = true;
        private AtivoDef? _entidadeEmFoco;
        private readonly List<(AtivoDef Ativo, MetricaDef Metrica)> _metricasCruzadas = new();
        private readonly List<string> _metricSelectionOrder = new();
        private bool _isApplyingMetricSelection;
        private OxyPlot.Annotations.PointAnnotation? _rulerStart;
        private OxyPlot.Annotations.TextAnnotation? _hoverValueLabel;
        private OxyPlot.Annotations.PointAnnotation? _hoverValuePoint;
        private readonly Dictionary<string, OxyColor> _seriesColorOverrides = new(StringComparer.OrdinalIgnoreCase);
        private const int MinDownsampleBudget = 280;
        private const double DownsampleActivationFactor = 1.35;
        private bool _isHourlyMode;
        private IPlotController? _plotController;
        private GridLength _metricsPanelWidthBeforeGraph = new GridLength(290);
        private GridLength _ativosPanelWidthBeforeGraph = new GridLength(240);
        private bool _isCompactLayout;
        private bool _isGraphMode;
        private bool _isRestoringUiState;
        private bool _isApplyingAutoYAxis;
        private readonly string? _initialPreset;
        private bool _metricasContainerNullLogged;
        private bool _primaryTableTitleNullLogged;
        private readonly SadoMetricClassificationService _metricClassificationService = new();
        private readonly SadoChartRecommendationService _chartRecommendationService = new();
        private readonly SadoCsvExportService _csvExportService = new();
        private readonly SadoUiStateService _uiStateService = new();
        private readonly Dictionary<string, bool> _referenceLineStates = new(StringComparer.OrdinalIgnoreCase)
        {
            ["sfoc_project"] = true,
            ["sfoc_meta"] = true,
            ["tank_wois_avg"] = false,
            ["energy_avg"] = false,
        };

        private static readonly Color[] MatrixAssetSoftPalette =
        {
            Color.FromRgb(147, 197, 253), // azul suave
            Color.FromRgb(134, 239, 172), // verde suave
            Color.FromRgb(253, 186, 116), // laranja suave
            Color.FromRgb(196, 181, 253), // violeta suave
            Color.FromRgb(125, 211, 252), // ciano suave
            Color.FromRgb(253, 224, 71),  // amarelo suave
            Color.FromRgb(244, 114, 182), // rosa suave
            Color.FromRgb(165, 243, 252)  // aqua suave
        };

        public record AtivoDef(string Id, string Label, string Categoria, string[] MatchTokens);
        public record MetricaDef(string Suffix, string Label, string Unidade, string[] ApplicableTo, bool IsText = false);
        private sealed record ReferenceLineOption(string Key, string Label);
        private sealed record ColorChoice(string Nome, string Hex);
        private sealed record CrossMetricSelectionItem(string AtivoId, string MetricaSuffix, string Label);
        private sealed record SeriesCompareItem(string ColumnName, string Label);
        private enum HourlySeriesSource
        {
            UgTable,
            UtilityTable
        }

        private sealed record HourlySeriesDef(
            string ColName,
            string Caption,
            HourlySeriesSource Source,
            int GeneratorNumber,
            string ValueColumn,
            string? UtilityTag = null);

        public HistoricosAnalisisPage()
        {
            InitializeComponent();
        }

        public HistoricosAnalisisPage(string preset)
        {
            _initialPreset = preset;
            InitializeComponent();
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
                if (dbManager == null) throw new InvalidOperationException("DatabaseManager não inicializado");

                _historicoService = new HistoricoUnificadoService(dbManager);
                _settingsRepo = new OperationalSettingsRepository(dbManager);

                DataFimPicker.SelectedDate = DateTime.Today;
                DataInicioPicker.SelectedDate = DateTime.Today.AddMonths(-1);
                if (GraphDataInicioPicker != null)
                    GraphDataInicioPicker.SelectedDate = DataInicioPicker.SelectedDate;
                if (GraphDataFimPicker != null)
                    GraphDataFimPicker.SelectedDate = DataFimPicker.SelectedDate;

                ConstruirPaineisMatrix();
                AtualizarTextoEntidadeAtiva();
                EnsurePlotController();
                ApplyResponsiveLayout();
                UpdateViewModeButtons();
                
                // Força um ciclo de hide/visile inicial baseado em (nenhum ativo selecionado)
                AtualizarVisibilidadeMetricas();
                if (DataGranularityCombo != null)
                {
                    DataGranularityCombo.SelectedIndex = 0;
                }

                if (AnalysisModeCombo != null)
                {
                    AnalysisModeCombo.SelectedIndex = 0;
                }

                if (AxisModeCombo != null)
                {
                    AxisModeCombo.SelectedIndex = 0;
                }

                if (DataJoinModeCombo != null)
                {
                    DataJoinModeCombo.SelectedIndex = 0;
                }

                UpdateDataGranularityUi();

                if (string.IsNullOrWhiteSpace(_initialPreset))
                {
                    RestoreUiStateIfAny();
                }
                else
                {
                    ApplyInitialPresetIfAny();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao inicializar página: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Page_Unloaded(object sender, RoutedEventArgs e)
        {
            SaveUiState();
        }

        private void ApplyInitialPresetIfAny()
        {
            if (string.IsNullOrWhiteSpace(_initialPreset))
                return;

            var preset = _initialPreset.Trim().ToLowerInvariant();
            DataFimPicker.SelectedDate = DateTime.Today;
            DataInicioPicker.SelectedDate = DateTime.Today.AddDays(-30);

            switch (preset)
            {
                case "sfoc_sloc":
                    SetAtivoCheckedById("ug01", true);
                    SetMetricaCheckedBySuffix("_comb_sfoc", true);
                    SetMetricaCheckedBySuffix("_carter_sloc", true);
                    break;

                case "autonomia_wois":
                    SetAtivoCheckedById("hfo_storage_tk_1", true);
                    SetAtivoCheckedById("hfo_buffer_tk", true);
                    SetAtivoCheckedById("hfo_day_tk", true);
                    SetAtivoCheckedById("lfo_storage_tk", true);
                    SetMetricaCheckedBySuffix("_wois", true);
                    break;
            }

            SetGraphMode(true);
            AplicarMatriz_Click(this, new RoutedEventArgs());
        }

        private bool IsGraphModeActive()
        {
            return _isGraphMode;
        }

        private void SetGraphMode(bool isGraph)
        {
            _isGraphMode = isGraph;
            UpdateViewModeButtons();

            ViewMode_Changed(this, new RoutedEventArgs());
        }

        private void UpdateViewModeButtons()
        {
            ApplyModeButtonVisual(ModeTabelaBtn, !_isGraphMode);
            ApplyModeButtonVisual(ModeGraficoBtn, _isGraphMode);
            ApplyModeButtonVisual(GraphSideModeTabelaBtn, !_isGraphMode);
            ApplyModeButtonVisual(GraphSideModeGraficoBtn, _isGraphMode);
        }

        private static void ApplyModeButtonVisual(Button? button, bool isActive)
        {
            if (button == null)
                return;

            if (isActive)
            {
                button.Background = new SolidColorBrush(Color.FromRgb(37, 99, 235));
                button.Foreground = Brushes.White;
                button.BorderBrush = new SolidColorBrush(Color.FromRgb(29, 78, 216));
                button.BorderThickness = new Thickness(1);
            }
            else
            {
                button.Background = new SolidColorBrush(Color.FromRgb(248, 250, 252));
                button.Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85));
                button.BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225));
                button.BorderThickness = new Thickness(1);
            }
        }

        private void ModeTabelaBtn_Click(object sender, RoutedEventArgs e)
        {
            SetGraphMode(false);
            SaveUiState();
        }

        private void ModeGraficoBtn_Click(object sender, RoutedEventArgs e)
        {
            SetGraphMode(true);
            SaveUiState();
        }

        private void AddGraphSeriesBtn_Click(object sender, RoutedEventArgs e)
        {
            var ativosDisponiveis = GetGraphDialogAtivosDisponiveis();
            var metricasDisponiveis = GetGraphDialogMetricasDisponiveis();

            if (ativosDisponiveis.Count == 0 || metricasDisponiveis.Count == 0)
            {
                MessageBox.Show(
                    "Nao ha combinacoes compativeis para o contexto atual do grafico. Limpe o grafico para liberar qualquer ativo/metrica.",
                    "Adicionar serie",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var dialog = new CrossAnalysisDialog(ativosDisponiveis, metricasDisponiveis, allowMultiSelection: true)
            {
                Title = "Adicionar Serie ao Grafico",
                Owner = Window.GetWindow(this)
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            var selectedPairs = dialog.SelectedPairs;
            if (selectedPairs.Count == 0 && dialog.SelectedAtivo != null && dialog.SelectedMetrica != null)
            {
                selectedPairs.Add((dialog.SelectedAtivo, dialog.SelectedMetrica));
            }

            if (selectedPairs.Count == 0)
            {
                return;
            }

            foreach (var pair in selectedPairs)
            {
                SetAtivoCheckedById(pair.Ativo.Id, true);
                SetMetricaCheckedBySuffix(pair.Metrica.Suffix, true);
            }

            _entidadeEmFoco = selectedPairs[0].Ativo;

            AtualizarTextoEntidadeAtiva();
            AtualizarVisibilidadeMetricas();
            AtualizarContador();
            SetGraphMode(true);

            if (IsGraphModeActive())
            {
                ApplyGraphPeriodButton_Click(sender, new RoutedEventArgs());
            }
            else
            {
                AplicarMatriz_Click(sender, new RoutedEventArgs());
            }
        }

        private void ClearGraphOnlyBtn_Click(object sender, RoutedEventArgs e)
        {
            _matrizDados = new DataTable();
            _columnHeaderMap.Clear();

            MatrizPlot.Model = null;
            SetPlotVisualState(false, "Grafico limpo. Use 'Adicionar Ativo/Metrica' para montar um novo grafico.");

            MatrizGrid.Columns.Clear();
            MatrizGrid.ItemsSource = null;
            MatrizGridCross.Columns.Clear();
            MatrizGridCross.ItemsSource = null;
            CrossTableBorder.Visibility = Visibility.Collapsed;
            ComparisonCrossColumn.Width = new GridLength(0);
            ComparisonPrimaryColumn.Width = new GridLength(1, GridUnitType.Star);

            TabelaSummaryText.Text = "Sem dados";
            TabelaStatusText.Text = "Grafico limpo. Selecione/adicione series para plotar novamente.";
            RefreshReferenceLineOptions();
        }

        private List<AtivoDef> GetGraphDialogAtivosDisponiveis()
        {
            var allAtivos = ObterTodosAtivosDisponiveis();
            if (!HasActiveGraphContext())
            {
                return allAtivos;
            }

            var allMetricas = ObterTodasMetricasDisponiveis();
            var buckets = GetCurrentGraphBucketKeys();
            if (buckets.Count == 0 || IsIndexedTemporalMode())
            {
                return allAtivos;
            }

            return allAtivos
                .Where(ativo => allMetricas.Any(m =>
                    IsMetricaAplicavelAoAtivo(ativo, m)
                    && IsMetricaPlotavelNoGrafico(ativo, m)
                    && IsMetricCompatibleWithGraphContext(m, buckets)))
                .ToList();
        }

        private List<MetricaDef> GetGraphDialogMetricasDisponiveis()
        {
            var allMetricas = ObterTodasMetricasDisponiveis();
            if (!HasActiveGraphContext())
            {
                return allMetricas;
            }

            var buckets = GetCurrentGraphBucketKeys();
            if (buckets.Count == 0 || IsIndexedTemporalMode())
            {
                return allMetricas;
            }

            return allMetricas
                .Where(m => IsMetricCompatibleWithGraphContext(m, buckets))
                .ToList();
        }

        private bool HasActiveGraphContext()
        {
            if (MatrizPlot?.Model != null && MatrizPlot.Model.Series.Count > 0)
                return true;

            return _matrizDados != null && _matrizDados.Rows.Count > 0
                && _matrizDados.Columns.Cast<DataColumn>().Any(c => c.ColumnName != "Data" && c.DataType == typeof(double));
        }

        private HashSet<string> GetCurrentGraphBucketKeys()
        {
            var buckets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (MatrizPlot?.Model != null)
            {
                foreach (var axis in MatrizPlot.Model.Axes.OfType<LinearAxis>())
                {
                    if (string.IsNullOrWhiteSpace(axis.Key))
                        continue;

                    var key = axis.Key.Split(new[] { "::" }, StringSplitOptions.None)[0];
                    if (!string.IsNullOrWhiteSpace(key))
                        buckets.Add(key);
                }
            }

            return buckets;
        }

        private static bool IsMetricCompatibleWithGraphContext(MetricaDef metrica, HashSet<string> bucketKeys)
        {
            if (bucketKeys.Count == 0)
                return true;

            var unitRaw = metrica.Unidade?.Trim() ?? string.Empty;
            if (unitRaw.StartsWith("(") && unitRaw.EndsWith(")") && unitRaw.Length > 2)
                unitRaw = unitRaw.Substring(1, unitRaw.Length - 2);

            var unitNormalized = NormalizeUnitKey(unitRaw);
            var bucket = SelectAxisBucketKey(unitNormalized, metrica.Label ?? string.Empty, metrica.Suffix ?? string.Empty);

            if (bucketKeys.Contains(bucket))
                return true;

            // Eficiencia aceita metricas de SFOC mesmo quando nomenclatura variar.
            if (bucketKeys.Contains("EFFICIENCY")
                && ((metrica.Suffix?.Contains("sfoc", StringComparison.OrdinalIgnoreCase) ?? false)
                    || (metrica.Label?.Contains("SFOC", StringComparison.OrdinalIgnoreCase) ?? false)))
            {
                return true;
            }

            return false;
        }

        private void RestoreUiStateIfAny()
        {
            var state = _uiStateService.Load();
            if (state == null)
            {
                return;
            }

            if ((state.SelectedAtivoIds == null || state.SelectedAtivoIds.Count == 0)
                && (state.SelectedMetricSuffixes == null || state.SelectedMetricSuffixes.Count == 0)
                && !state.DataInicio.HasValue
                && !state.DataFim.HasValue)
            {
                return;
            }

            _isRestoringUiState = true;
            try
            {
                if (state.DataInicio.HasValue)
                    DataInicioPicker.SelectedDate = state.DataInicio.Value;
                if (state.DataFim.HasValue)
                    DataFimPicker.SelectedDate = state.DataFim.Value;
                if (GraphDataInicioPicker != null)
                    GraphDataInicioPicker.SelectedDate = DataInicioPicker.SelectedDate;
                if (GraphDataFimPicker != null)
                    GraphDataFimPicker.SelectedDate = DataFimPicker.SelectedDate;

                if (DataGranularityCombo != null && state.DataGranularityIndex >= 0 && state.DataGranularityIndex < DataGranularityCombo.Items.Count)
                    DataGranularityCombo.SelectedIndex = state.DataGranularityIndex;

                if (AnalysisModeCombo != null && state.AnalysisModeIndex >= 0 && state.AnalysisModeIndex < AnalysisModeCombo.Items.Count)
                    AnalysisModeCombo.SelectedIndex = state.AnalysisModeIndex;

                if (AxisModeCombo != null && state.AxisModeIndex >= 0 && state.AxisModeIndex < AxisModeCombo.Items.Count)
                    AxisModeCombo.SelectedIndex = state.AxisModeIndex;

                if (DataJoinModeCombo != null && state.DataJoinModeIndex >= 0 && state.DataJoinModeIndex < DataJoinModeCombo.Items.Count)
                    DataJoinModeCombo.SelectedIndex = state.DataJoinModeIndex;

                foreach (var id in state.SelectedAtivoIds ?? Enumerable.Empty<string>())
                    SetAtivoCheckedById(id, true);

                foreach (var suffix in state.SelectedMetricSuffixes ?? Enumerable.Empty<string>())
                    SetMetricaCheckedBySuffix(suffix, true);
            }
            finally
            {
                _isRestoringUiState = false;
            }

            SetGraphMode(state.IsGraphMode);
            AtualizarTextoEntidadeAtiva();
            AtualizarVisibilidadeMetricas();
            AtualizarContador();
            UpdateSeriesCompareSelectors();
        }

        private void SaveUiState()
        {
            if (_isRestoringUiState)
            {
                return;
            }

            var metricSuffixes = GetMetricCheckBoxes(onlyVisible: false)
                .Where(cb => cb.IsChecked == true && cb.Tag is MetricaDef)
                .Select(cb => ((MetricaDef)cb.Tag).Suffix)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var state = new SadoUiState
            {
                DataInicio = DataInicioPicker?.SelectedDate,
                DataFim = DataFimPicker?.SelectedDate,
                IsGraphMode = IsGraphModeActive(),
                DataGranularityIndex = DataGranularityCombo?.SelectedIndex ?? 0,
                AnalysisModeIndex = AnalysisModeCombo?.SelectedIndex ?? 0,
                AxisModeIndex = AxisModeCombo?.SelectedIndex ?? 0,
                DataJoinModeIndex = DataJoinModeCombo?.SelectedIndex ?? 0,
                SelectedAtivoIds = ObterAtivosSelecionados()
                    .Select(a => a.Id)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                SelectedMetricSuffixes = metricSuffixes
            };

            _uiStateService.Save(state);
        }

        private void Page_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            ApplyResponsiveLayout();
        }

        private void ApplyResponsiveLayout()
        {
            double h = ActualHeight;
            double w = ActualWidth;

            bool compact = h < 820 || w < 1280;
            if (_isCompactLayout == compact && MatrizPlot?.Model == null)
                return;

            _isCompactLayout = compact;

            if (AtivosPanelColumn != null)
                AtivosPanelColumn.Width = compact ? new GridLength(210) : new GridLength(240);

            if (MatrizPlot != null)
                MatrizPlot.MinHeight = compact ? 420 : 540;

            if (InChartLegendBorder != null)
                InChartLegendBorder.Padding = new Thickness(0);

            bool isGrafico = IsGraphModeActive();
            if (!isGrafico && MetricasPanelColumn != null && _painelMetricasVisivel)
                MetricasPanelColumn.Width = compact ? new GridLength(250) : new GridLength(290);

            var pm = MatrizPlot?.Model;
            if (pm != null)
            {
                var xAxis = pm.Axes.OfType<DateTimeAxis>().FirstOrDefault(a => a.Position == AxisPosition.Bottom);
                if (xAxis != null)
                    ConfigureDateAxisForLayout(xAxis);

                AtualizarLegendaInterna(pm);
                pm.InvalidatePlot(false);
            }
        }

        private void ConfigureDateAxisForLayout(DateTimeAxis axis)
        {
            if (_isCompactLayout)
            {
                axis.FontSize = 9;
                axis.TitleFontSize = 10;
                axis.IntervalLength = 78;
                axis.Angle = _isHourlyMode ? -35 : -20;
                axis.StringFormat = _isHourlyMode ? "dd/MM HH:mm" : "dd/MM";
            }
            else
            {
                axis.FontSize = 10;
                axis.TitleFontSize = 11;
                axis.IntervalLength = 96;
                axis.Angle = _isHourlyMode ? -25 : 0;
                axis.StringFormat = _isHourlyMode ? "dd/MM HH:mm" : "dd/MM";
            }
        }

        private void SetAtivoCheckedById(string ativoId, bool isChecked)
        {
            foreach (var cb in EnumerateAtivoCheckBoxes(AtivosTree.Items))
            {
                if (cb.Tag is AtivoDef a && a.Id.Equals(ativoId, StringComparison.OrdinalIgnoreCase))
                {
                    cb.IsChecked = isChecked;
                    return;
                }
            }
        }

        private IEnumerable<CheckBox> EnumerateAtivoCheckBoxes(ItemCollection items)
        {
            foreach (var item in items)
            {
                if (item is TreeViewItem tvi)
                {
                    foreach (var child in EnumerateAtivoCheckBoxes(tvi.Items))
                        yield return child;
                }
                else if (item is CheckBox cb && cb.Tag is AtivoDef)
                {
                    yield return cb;
                }
            }
        }

        private void SetMetricaCheckedBySuffix(string suffix, bool isChecked)
        {
            foreach (var cb in GetMetricCheckBoxes(onlyVisible: false))
            {
                if (cb.Tag is MetricaDef m && m.Suffix.Equals(suffix, StringComparison.OrdinalIgnoreCase))
                    cb.IsChecked = isChecked;
            }
        }

        private bool TryGetMetricasContainer(out StackPanel container)
        {
            var resolvedContainer = MetricasContainer ?? (FindName("MetricasContainer") as StackPanel);
            if (resolvedContainer != null)
            {
                container = resolvedContainer;
                return true;
            }

            container = null!;

            if (!_metricasContainerNullLogged)
            {
                _metricasContainerNullLogged = true;
                System.Diagnostics.Debug.WriteLine("[HistoricosAnalisisPage] MetricasContainer era null.");
            }

            return false;
        }

        private bool TryGetPrimaryTableTitleText(out TextBlock titleText)
        {
            var resolvedTitleText = PrimaryTableTitleText ?? (FindName("PrimaryTableTitleText") as TextBlock);
            if (resolvedTitleText != null)
            {
                titleText = resolvedTitleText;
                return true;
            }

            titleText = null!;

            if (!_primaryTableTitleNullLogged)
            {
                _primaryTableTitleNullLogged = true;
                System.Diagnostics.Debug.WriteLine("[HistoricosAnalisisPage] PrimaryTableTitleText era null.");
            }

            return false;
        }

        // ===== 1. CONSTRUÇÃO DA UI (ATIVOS E MÉTRICAS) =====

        private void ConstruirPaineisMatrix()
        {
            if (!TryGetMetricasContainer(out var metricasContainer))
                return;

            // Page_Loaded can be fired multiple times in WPF navigation scenarios.
            // Always reset containers before rebuilding to avoid duplicated groups/items.
            AtivosTree.Items.Clear();
            metricasContainer.Children.Clear();
            _metricSelectionOrder.Clear();
            _isApplyingMetricSelection = true;
            SelectAllMetricasCheckBox.IsChecked = false;
            _isApplyingMetricSelection = false;

            // --- ATIVOS (TreeView Esquerda) ---
            var ugNode = new TreeViewItem { Header = "⚡ Unidades Geradoras", IsExpanded = false, FontWeight = System.Windows.FontWeights.SemiBold };
            for (int i = 1; i <= 20; i++)
            {
                ugNode.Items.Add(CriarCheckboxAtivo($"ug{i:00}", $"UG {i:00}", "UG", $"ug{i:00}_"));
            }
            AtivosTree.Items.Add(ugNode);

            var energiaNode = new TreeViewItem { Header = "🔌 Energia", IsExpanded = false, FontWeight = System.Windows.FontWeights.SemiBold };
            for (int i = 1; i <= 4; i++) energiaNode.Items.Add(CriarCheckboxAtivo($"baa_90{i}", $"BAA 90{i}", "Medidor", $"baa_90{i}", $"baa90{i}"));
            for (int i = 1; i <= 4; i++) energiaNode.Items.Add(CriarCheckboxAtivo($"bao_90{i}", $"BAO 90{i}", "Medidor", $"bao_90{i}", $"bao90{i}"));
            energiaNode.Items.Add(CriarCheckboxAtivo("aee_911", "AEE 911 (04T2)", "Medidor", "aee_911"));
            energiaNode.Items.Add(CriarCheckboxAtivo("aee_912", "AEE 912 (AEB901)", "Medidor", "aee_912", "aeb_901"));
            energiaNode.Items.Add(CriarCheckboxAtivo("aee_913", "AEE 913 (04T1)", "Medidor", "aee_913"));
            energiaNode.Items.Add(CriarCheckboxAtivo("bae_901", "BAE 901 (Alimentador Concessionaria)", "Medidor", "bae_901", "bae901"));
            AtivosTree.Items.Add(energiaNode);

            var tanquesHfoNode = new TreeViewItem { Header = "🛢️ Tanques de HFO", IsExpanded = false, FontWeight = System.Windows.FontWeights.SemiBold };
            tanquesHfoNode.Items.Add(CriarCheckboxAtivo("hfo_storage_tk_1", "HFO Storage 1", "Tanque", "hfo_storage_tk_1_", "hfo_tq1_", "hfo_storage_tank_1"));
            tanquesHfoNode.Items.Add(CriarCheckboxAtivo("hfo_storage_tk_2", "HFO Storage 2", "Tanque", "hfo_storage_tk_2_", "hfo_tq2_", "hfo_storage_tank_2"));
            tanquesHfoNode.Items.Add(CriarCheckboxAtivo("hfo_buffer_tk", "HFO Buffer Tank", "Tanque", "hfo_buffer_tk_", "hfo_tq_int_", "hfo_buffer"));
            tanquesHfoNode.Items.Add(CriarCheckboxAtivo("hfo_day_tk", "HFO Day Tank", "Tanque", "hfo_day_tk_", "hfo_tq_dia_", "hfo_day"));
            AtivosTree.Items.Add(tanquesHfoNode);

            var tanquesLfoNode = new TreeViewItem { Header = "🛢️ Tanques de LFO", IsExpanded = false, FontWeight = System.Windows.FontWeights.SemiBold };
            tanquesLfoNode.Items.Add(CriarCheckboxAtivo("lfo_storage_tk", "LFO Storage Tank", "Tanque", "lfo_storage_tk_", "lfo_tq_", "lfo_storange_tank", "lfo_storagetank"));
            AtivosTree.Items.Add(tanquesLfoNode);

            var separadorasLubNode = new TreeViewItem { Header = "🧴 Separadoras Lub Oil", IsExpanded = false, FontWeight = System.Windows.FontWeights.SemiBold };
            for (int i = 1; i <= 20; i++)
            {
                separadorasLubNode.Items.Add(CriarCheckboxAtivo($"seplub{i:00}", $"Separador Lub {i}", "Separadora", $"separador_lub_{i}", $"sep{i:00}_"));
            }
            AtivosTree.Items.Add(separadorasLubNode);

            var separadorasHfoNode = new TreeViewItem { Header = "🛢️ Separadoras HFO", IsExpanded = false, FontWeight = System.Windows.FontWeights.SemiBold };
            for (int i = 1; i <= 6; i++)
            {
                separadorasHfoNode.Items.Add(CriarCheckboxAtivo($"sephfo{i:00}", $"Separador HFO {i}", "Separadora", $"separador_{i}", $"sep{i:00}_"));
            }
            AtivosTree.Items.Add(separadorasHfoNode);

            var compStartNode = new TreeViewItem { Header = "🌀 Comp. Start Air", IsExpanded = false, FontWeight = System.Windows.FontWeights.SemiBold };
            compStartNode.Items.Add(CriarCheckboxAtivo("tsa_901_d01", "TSA 901 D01", "Compressor", "tsa_901_d01"));
            compStartNode.Items.Add(CriarCheckboxAtivo("tsa_901_d02", "TSA 901 D02", "Compressor", "tsa_901_d02"));
            compStartNode.Items.Add(CriarCheckboxAtivo("tsa_902_d01", "TSA 902 D01", "Compressor", "tsa_902_d01"));
            compStartNode.Items.Add(CriarCheckboxAtivo("tsa_902_d02", "TSA 902 D02", "Compressor", "tsa_902_d02"));
            AtivosTree.Items.Add(compStartNode);

            var compControlNode = new TreeViewItem { Header = "🌀 Comp. Control Air", IsExpanded = false, FontWeight = System.Windows.FontWeights.SemiBold };
            compControlNode.Items.Add(CriarCheckboxAtivo("tca_901", "TCA 901", "Compressor", "tca_901"));
            compControlNode.Items.Add(CriarCheckboxAtivo("tca_902", "TCA 902", "Compressor", "tca_902"));
            compControlNode.Items.Add(CriarCheckboxAtivo("tca_903", "TCA 903", "Compressor", "tca_903"));
            AtivosTree.Items.Add(compControlNode);

            var feederNode = new TreeViewItem { Header = "⛽ Feeders de Combustível", IsExpanded = false, FontWeight = System.Windows.FontWeights.SemiBold };
            feederNode.Items.Add(CriarCheckboxAtivo("feeder_hfo", "Feeder HFO", "Feeder", "feeder_hfo"));
            feederNode.Items.Add(CriarCheckboxAtivo("feeder_lfo", "Feeder LFO", "Feeder", "feeder_lfo"));
            AtivosTree.Items.Add(feederNode);

            var caldeiraNode = new TreeViewItem { Header = "🔥 Caldeira Auxiliar", IsExpanded = false, FontWeight = System.Windows.FontWeights.SemiBold };
            caldeiraNode.Items.Add(CriarCheckboxAtivo("caldeira_aux", "RCE 901 - Caldeira Auxiliar", "Caldeira", "rce_901", "caldeira", "lfo_consumido_caldeira", "lfo_transferido_caldeira"));
            AtivosTree.Items.Add(caldeiraNode);

            var lubNode = new TreeViewItem { Header = "🧴 Tanques de Óleo Lubrificante", IsExpanded = false, FontWeight = System.Windows.FontWeights.SemiBold };
            lubNode.Items.Add(CriarCheckboxAtivo("lub_novo", "Óleo Lubrificante Novo", "LubOil", "lub_novo_", "new_lube_oil_tank"));
            lubNode.Items.Add(CriarCheckboxAtivo("lub_manut1", "Tanque Manutenção Lub 1", "LubOil", "lub_manut1", "transfer_lube_oil_tank_1"));
            lubNode.Items.Add(CriarCheckboxAtivo("lub_manut2", "Tanque Manutenção Lub 2", "LubOil", "lub_manut2", "transfer_lube_oil_tank_2"));
            AtivosTree.Items.Add(lubNode);

            var residuosNode = new TreeViewItem { Header = "♻️ Tanques de Resíduo", IsExpanded = false, FontWeight = System.Windows.FontWeights.SemiBold };
            residuosNode.Items.Add(CriarCheckboxAtivo("borra", "Borra", "Residuo", "borra_", "tanque_de_borra", "sludge_tank"));
            residuosNode.Items.Add(CriarCheckboxAtivo("oleo_usado", "Óleo Usado", "Residuo", "oleo_usado_", "used_lube_oil"));
            AtivosTree.Items.Add(residuosNode);

            var especiaisNode = new TreeViewItem { Header = "🚨 Equipamentos Especiais", IsExpanded = false, FontWeight = System.Windows.FontWeights.SemiBold };
            especiaisNode.Items.Add(CriarCheckboxAtivo("black_start", "Black Start", "Especial", "black_start"));
            especiaisNode.Items.Add(CriarCheckboxAtivo("bomba_incendio", "Bomba de Combate a Incêndio", "Especial", "incendio", "bomba_incendio"));
            AtivosTree.Items.Add(especiaisNode);

            var aguaNode = new TreeViewItem { Header = "💧 Tanques de Água", IsExpanded = false, FontWeight = System.Windows.FontWeights.SemiBold };
            aguaNode.Items.Add(CriarCheckboxAtivo("fire_raw_water", "Fire Water & Raw Water Tank", "Agua", "fire_water", "raw_water"));
            aguaNode.Items.Add(CriarCheckboxAtivo("treated_water", "Treated Water Storage Tank", "Agua", "treated_water"));
            AtivosTree.Items.Add(aguaNode);

            var fluxNode = new TreeViewItem { Header = "📈 Fluxômetros", IsExpanded = false, FontWeight = System.Windows.FontWeights.SemiBold };
            fluxNode.Items.Add(CriarCheckboxAtivo("flux_lo_novo", "Fluxômetro LO Novo", "Fluxometro", "pca901", "new_lub_oil", "oily_treat", "lo_recebido_dia_kg", "lo_quantidade_caminhoes_dia"));
            fluxNode.Items.Add(CriarCheckboxAtivo("flow_water_treat", "Flowmeter Water Treatment Container", "Fluxometro", "water_treatament_container_flowmeter_water", "water_treatment_flowmeter"));
            AtivosTree.Items.Add(fluxNode);

            var recebNode = new TreeViewItem { Header = "🚚 Dados de Recebimento", IsExpanded = false, FontWeight = System.Windows.FontWeights.SemiBold };
            recebNode.Items.Add(CriarCheckboxAtivo("paa_901_hfo", "PAA 901 HFO", "Recebimento", "paa_901"));
            recebNode.Items.Add(CriarCheckboxAtivo("paa_902_hfo", "PAA 902 HFO", "Recebimento", "paa_902"));
            recebNode.Items.Add(CriarCheckboxAtivo("paa_903_hfo", "PAA 903 HFO", "Recebimento", "paa_903"));
            recebNode.Items.Add(CriarCheckboxAtivo("paa_904_hfo", "PAA 904 HFO", "Recebimento", "paa_904_hfo", "paa_904_rec"));
            recebNode.Items.Add(CriarCheckboxAtivo("paa_904_lfo", "PAA 904 LFO", "Recebimento", "paa_904_lfo"));
            recebNode.Items.Add(CriarCheckboxAtivo("rrc_lfo", "Caminhões LFO / NF", "Recebimento", "lfo_caminhoes", "kg_notafiscal_lfo", "quantide_de_caminhões_de_lfo"));
            recebNode.Items.Add(CriarCheckboxAtivo("rrc_hfo", "Caminhões HFO / NF", "Recebimento", "hfo_caminhoes", "hfo_recebido_dia_kg", "kg_notafiscal"));
            recebNode.Items.Add(CriarCheckboxAtivo("rrc_lo", "Caminhões Óleo Lub / NF", "Recebimento", "lo_quantidade_caminhoes", "lo_recebido_dia_kg", "lo_recebido_dia_kg_nf"));
            AtivosTree.Items.Add(recebNode);

            // --- MÉTRICAS (WrapPanel Superior) ---
            AdicionarGrupoMetricas("Energia Elétrica", new[]
            {
                new MetricaDef("_geracao", "Energia Gerada (Dia)", "(kWh)", new[] { "UG" }),
                new MetricaDef("_pot_media", "Potência Média", "(kW)", new[] { "UG" }),
                new MetricaDef("_acum_mes", "Energia Acumulada (Mês)", "(kWh)", new[] { "UG", "Global", "Medidor" }), // Totalizadores e medidores tem acumulado
                new MetricaDef("_consumo", "Energia Cons. dia", "(MWh)", new[] { "Medidor" }),
                new MetricaDef("_energia_dia_kwh", "Energia Cons.", "(MWh)", new[] { "Medidor" }),
                new MetricaDef("_pot_media_mw", "Pot. Méd.", "(MW)", new[] { "Medidor" }),
                new MetricaDef("_acum_mes_mwh", "Energia Cons. Mês", "(MWh)", new[] { "Medidor" }),
                new MetricaDef("_leitura", "Leitura Bruta", "(Medidor)", new[] { "Medidor" }),
            });

            AdicionarGrupoMetricas("Performance Mecânica", new[]
            {
                new MetricaDef("_tempo_op", "Hr. Operação", "(h)", new[] { "UG" }),
                new MetricaDef("_horimetro", "Horímetro", "(h)", new[] { "UG" }),
                new MetricaDef("_tempo_op_acum", "Hr. Operação Mês", "(h)", new[] { "UG" }),
                new MetricaDef("_partidas", "Nº de Partidas dia", "()", new[] { "UG" }),
            });

            AdicionarGrupoMetricas("Combustível", new[]
            {
                new MetricaDef("_comb_wois", "Consumo Comb, WOIS", "(Kg)", new[] { "UG" }),
                new MetricaDef("_comb_flux_media", "Consumo Medio Comb.", "(kg)", new[] { "UG" }),
                new MetricaDef("_comb_sfoc", "SFOC (Dia)", "(kg/MWh)", new[] { "UG" }),
                new MetricaDef("_comb_sfoc_acum", "SFOC Acumulado (Mês)", "(kg/MWh)", new[] { "UG" }),
                new MetricaDef("_comb_flux_acum", "Acumulado Fluxometro", "(kg)", new[] { "UG" }),
                new MetricaDef("_regua", "Volume RÉGUA", "(m³)", new[] { "Tanque" }),
                new MetricaDef("_wois", "Volume WOIS", "(m³)", new[] { "Tanque" }),
                new MetricaDef("_vol", "Vol. Sem Lastro", "(m³)", new[] { "Tanque" }),
            });

            AdicionarGrupoMetricas("Temperaturas", new[]
            {
                new MetricaDef("_temperatura_inicial_c", "Temp. Inicial", "(°C)", new[] { "Global" }),
                new MetricaDef("_temperatura_final_c", "Temp. Final", "(°C)", new[] { "Global" }),
                new MetricaDef("_temp", "Temperatura", "(°C)", new[] { "Tanque", "Global" }),
                new MetricaDef("_temp_med_op", "Temp. Med. Op.", "(°C)", new[] { "Global" })
            });

            AdicionarGrupoMetricas("Óleo Lubrificante", new[]
            {
                new MetricaDef("_carter_consumo", "Consumo Óleo (LO)", "(L)", new[] { "UG" }),
                new MetricaDef("_carter_var", "Var. Cárter (variação do cárter cm)", "(cm)", new[] { "UG" }),
                new MetricaDef("_carter_nivel", "Nível do Cárter", "(cm)", new[] { "UG" }),
                new MetricaDef("_carter_completado", "Completação Mês", "(L)", new[] { "UG" }),
                new MetricaDef("_carter_relacao", "Rel. (L/MWh) Diária", "(L/MWh)", new[] { "UG" }),
                new MetricaDef("_carter_sloc", "SLOC (Mês/Acumulado)", "(L/MWh)", new[] { "UG" }),
            });

            AdicionarGrupoMetricas("Leituras Brutas UG", new[]
            {
                new MetricaDef("_kwh_leitura", "Total de Geração", "(kWh)", new[] { "UG" }),
                new MetricaDef("_hmr_leitura", "Horímetro Total", "(h)", new[] { "UG" }),
                new MetricaDef("_fluxometro_leitura", "Fluxômetro Engine", "(kg)", new[] { "UG" }),
                new MetricaDef("_engine_starts_leitura", "Nº de Partidas Total", "()", new[] { "UG" }),
                new MetricaDef("_lavagem_turbina", "Hr para lavagem de TC", "(h)", new[] { "UG" }),
            });

            AdicionarGrupoMetricas("Disponibilidade", new[]
            {
                new MetricaDef("_status", "Status Ativo", "()", new[] { "Global" }, true),
                new MetricaDef("_status_motivo", "Motivo", "()", new[] { "Global" }, true),
                new MetricaDef("_status_retorno", "Prev. Retorno", "()", new[] { "Global" }, true),
            });

            AdicionarGrupoMetricas("Caldeira Auxiliar", new[]
            {
                new MetricaDef("consumido_caldeira", "LFO Consumido", "(kg)", new[] { "Caldeira" }),
                new MetricaDef("transferido_caldeira", "LFO Transferido", "(kg)", new[] { "Caldeira" }),
            });

            AdicionarGrupoMetricas("Equipamentos Auxiliares", new[]
            {
                new MetricaDef("_dia", "Horas Op. dia", "(h)", new[] { "Separadora", "Compressor", "Especial" }),
                new MetricaDef("_mes", "Horas Op. Mês", "(h)", new[] { "Separadora", "Compressor", "Especial" }),
                new MetricaDef("_horim", "Horímetro", "(h)", new[] { "Separadora" }),
                new MetricaDef("_hrm", "Horímetro", "(h)", new[] { "Compressor", "Especial" }),
            });

            AdicionarGrupoMetricas("Feeders e Fluxômetros", new[]
            {
                new MetricaDef("_consumo", "Consumo Dia", "(m³)", new[] { "Feeder", "Fluxometro" }),
                new MetricaDef("_acum_mes", "Consumo Acumul. mês", "(m³)", new[] { "Feeder", "Fluxometro" }),
                new MetricaDef("_final", "Fluxômetro total", "(m³)", new[] { "Feeder", "Fluxometro" }),
            });

            AdicionarGrupoMetricas("Recebimento e Resíduos", new[]
            {
                new MetricaDef("_rec", "Recebido dia", "(kg)", new[] { "Recebimento" }),
                new MetricaDef("_acum", "Recebido acumulado mês", "(kg)", new[] { "Recebimento" }),
                new MetricaDef("_dia_kg", "Recebido dia kg", "(kg)", new[] { "Recebimento" }),
                new MetricaDef("_qtd", "Quantidade de caminhões dia", "(qtd)", new[] { "Recebimento" }),
                new MetricaDef("_qtd_mes", "Quantidade de caminhões mensal", "(qtd)", new[] { "Recebimento" }),
                new MetricaDef("_nf", "Recebido dia kg NF", "(kg)", new[] { "Recebimento" }),
                new MetricaDef("_nota_fiscal", "Recebido dia kg NF", "(kg)", new[] { "Recebimento" }),
            });

            AdicionarGrupoMetricas("Tanques Auxiliares", new[]
            {
                new MetricaDef("_final", "Volume WOIS", "(m³)", new[] { "LubOil", "Residuo", "Agua" }),
                new MetricaDef("_inicial", "Volume Régua", "(m³)", new[] { "LubOil", "Residuo", "Agua" }),
                new MetricaDef("_percent", "Volume %", "(%)", new[] { "LubOil" }),
            });
        }

        private CheckBox CriarCheckboxAtivo(string id, string label, string cat, params string[] matchTokens)
        {
            var tokens = (matchTokens != null && matchTokens.Length > 0) ? matchTokens : new[] { id };
            var cb = new CheckBox { Content = label, Tag = new AtivoDef(id, label, cat, tokens), Margin = new Thickness(0, 3, 0, 3) };
            cb.Checked += AtivoCheckbox_Changed;
            cb.Unchecked += AtivoCheckbox_Changed;
            return cb;
        }

        private void AtivoCheckbox_Changed(object sender, RoutedEventArgs e)
        {
            if (_isRestoringUiState)
            {
                return;
            }

            if (sender is CheckBox cb && cb.Tag is AtivoDef ativo)
            {
                if (cb.IsChecked == true)
                {
                    _entidadeEmFoco = ativo;
                }
                else if (_entidadeEmFoco?.Id == ativo.Id)
                {
                    _entidadeEmFoco = ObterAtivosSelecionados().FirstOrDefault();
                }
            }

            SanitizeSelectionStateAfterAtivoChange();
            UpdateDataGranularityUi();
            AtualizarContador();
            AtualizarTextoEntidadeAtiva();
            RefreshReferenceLineOptions();
            AtualizarMatrizPorSelecaoAtual();
            SaveUiState();
        }

        private void SanitizeSelectionStateAfterAtivoChange()
        {
            var ativosSelecionados = ObterAtivosSelecionados();
            var ativosIds = ativosSelecionados
                .Select(a => a.Id)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            // Evita "ecos": cruzamentos de ativos que nao estao mais no contexto atual.
            _metricasCruzadas.RemoveAll(c => !ativosIds.Contains(c.Ativo.Id));

            // Remove chaves antigas da ordem de selecao de metricas que nao estao mais ativas.
            var metricKeysAtivos = GetMetricCheckBoxes(onlyVisible: false)
                .Where(cb => cb.IsChecked == true && cb.Tag is MetricaDef)
                .Select(cb => GetMetricaKey((MetricaDef)cb.Tag))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            _metricSelectionOrder.RemoveAll(k => !metricKeysAtivos.Contains(k));
            RefreshCrossMetricsUi();
        }

        private void AtualizarTextoEntidadeAtiva()
        {
            if (_entidadeEmFoco == null)
            {
                EntidadeAtivaText.Text = "Selecione um ativo...";
                return;
            }

            EntidadeAtivaText.Text = $"Em foco: {_entidadeEmFoco.Label} ({_entidadeEmFoco.Categoria})";
        }

        private void AdicionarGrupoMetricas(string header, MetricaDef[] metricas)
        {
            if (!TryGetMetricasContainer(out var metricasContainer))
                return;

            var stack = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
            stack.Children.Add(new TextBlock { Text = header, FontSize = 10, Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(107, 114, 128)), FontWeight = System.Windows.FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) });
            
            foreach (var m in metricas)
            {
                var metricText = $"{m.Label} {m.Unidade}".Trim();
                var cb = new CheckBox
                {
                    Content = new TextBlock
                    {
                        Text = metricText,
                        TextWrapping = TextWrapping.Wrap
                    },
                    ToolTip = metricText,
                    Tag = m,
                    Margin = new Thickness(0, 2, 0, 2),
                    FontSize = 11
                };
                cb.Checked += MetricCheckbox_Changed;
                cb.Unchecked += MetricCheckbox_Changed;
                stack.Children.Add(cb);
            }
            metricasContainer.Children.Add(stack);
        }

        private void MetricCheckbox_Changed(object sender, RoutedEventArgs e)
        {
            if (_isRestoringUiState)
            {
                return;
            }

            if (sender is not CheckBox cb || cb.Tag is not MetricaDef metrica)
            {
                return;
            }

            var key = GetMetricaKey(metrica);
            if (cb.IsChecked == true)
            {
                if (!_metricSelectionOrder.Contains(key, StringComparer.OrdinalIgnoreCase))
                {
                    _metricSelectionOrder.Add(key);
                }
            }
            else
            {
                _metricSelectionOrder.RemoveAll(x => string.Equals(x, key, StringComparison.OrdinalIgnoreCase));
            }

            if (!_isApplyingMetricSelection)
            {
                AtualizarEstadoSelectAllMetricas();
            }

            AtualizarContador();
            AtualizarMatrizPorSelecaoAtual();
            SaveUiState();
        }

        private IEnumerable<CheckBox> GetMetricCheckBoxes(bool onlyVisible = false)
        {
            if (!TryGetMetricasContainer(out var metricasContainer))
                yield break;

            foreach (var child in metricasContainer.Children)
            {
                if (child is not StackPanel sp) continue;

                foreach (var spC in sp.Children)
                {
                    if (spC is CheckBox cb && cb.Tag is MetricaDef)
                    {
                        if (!onlyVisible || cb.Visibility == Visibility.Visible)
                        {
                            yield return cb;
                        }
                    }
                }
            }
        }

        private void AtualizarEstadoSelectAllMetricas()
        {
            AtualizarDisponibilidadeSelectAllMetricas();

            if (SelectAllMetricasCheckBox.Visibility != Visibility.Visible || !SelectAllMetricasCheckBox.IsEnabled)
            {
                _isApplyingMetricSelection = true;
                SelectAllMetricasCheckBox.IsChecked = false;
                _isApplyingMetricSelection = false;
                return;
            }

            var visibleMetricBoxes = GetMetricCheckBoxes(onlyVisible: true).ToList();
            if (visibleMetricBoxes.Count == 0)
            {
                _isApplyingMetricSelection = true;
                SelectAllMetricasCheckBox.IsChecked = false;
                _isApplyingMetricSelection = false;
                return;
            }

            bool allChecked = visibleMetricBoxes.All(x => x.IsChecked == true);
            _isApplyingMetricSelection = true;
            SelectAllMetricasCheckBox.IsChecked = allChecked;
            _isApplyingMetricSelection = false;
        }

        private static bool IsCategoriaCompativelParaSelecaoEmMassa(string categoria)
        {
            return categoria.Equals("Tanque", StringComparison.OrdinalIgnoreCase)
                || categoria.Equals("LubOil", StringComparison.OrdinalIgnoreCase)
                || categoria.Equals("Residuo", StringComparison.OrdinalIgnoreCase)
                || categoria.Equals("Agua", StringComparison.OrdinalIgnoreCase)
                || categoria.Equals("Feeder", StringComparison.OrdinalIgnoreCase)
                || categoria.Equals("Fluxometro", StringComparison.OrdinalIgnoreCase)
                || categoria.Equals("Recebimento", StringComparison.OrdinalIgnoreCase)
                || categoria.Equals("Caldeira", StringComparison.OrdinalIgnoreCase);
        }

        private void AtualizarDisponibilidadeSelectAllMetricas()
        {
            if (SelectAllMetricasCheckBox == null)
                return;

            // Matriz: permitir seleção em massa para qualquer contexto visível.
            if (!IsGraphModeActive())
            {
                SelectAllMetricasCheckBox.Visibility = Visibility.Visible;
                SelectAllMetricasCheckBox.IsEnabled = true;
                SelectAllMetricasCheckBox.ToolTip = "Seleciona todas as métricas visíveis para este contexto da matriz.";
                return;
            }

            var ativos = ObterAtivosSelecionados();
            if (ativos.Count == 0)
            {
                SelectAllMetricasCheckBox.Visibility = Visibility.Visible;
                SelectAllMetricasCheckBox.IsEnabled = true;
                SelectAllMetricasCheckBox.ToolTip = "Seleciona todas as métricas visíveis para o contexto atual.";
                return;
            }

            // No modo gráfico mantemos a regra mais restritiva.
            if (ativos.Any(a => a.Categoria.Equals("UG", StringComparison.OrdinalIgnoreCase)))
            {
                SelectAllMetricasCheckBox.Visibility = Visibility.Collapsed;
                SelectAllMetricasCheckBox.IsEnabled = false;
                return;
            }

            bool mesmaCategoria = ativos
                .Select(a => a.Categoria)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count() == 1;

            var categoriaBase = ativos[0].Categoria;
            bool categoriaCompativel = IsCategoriaCompativelParaSelecaoEmMassa(categoriaBase);

            bool permitido = mesmaCategoria && categoriaCompativel;
            SelectAllMetricasCheckBox.Visibility = permitido ? Visibility.Visible : Visibility.Collapsed;
            SelectAllMetricasCheckBox.IsEnabled = permitido;

            if (permitido)
            {
                SelectAllMetricasCheckBox.ToolTip = "Seleciona todas as métricas visíveis para este tipo de ativo.";
            }
        }

        private void AplicarSelecaoEmMassaMetricas(bool selected)
        {
            _isApplyingMetricSelection = true;
            foreach (var cb in GetMetricCheckBoxes(onlyVisible: true))
            {
                cb.IsChecked = selected;
            }

            _metricSelectionOrder.Clear();
            if (selected)
            {
                foreach (var cb in GetMetricCheckBoxes(onlyVisible: true))
                {
                    if (cb.Tag is MetricaDef def)
                    {
                        _metricSelectionOrder.Add(GetMetricaKey(def));
                    }
                }
            }
            _isApplyingMetricSelection = false;

            AtualizarEstadoSelectAllMetricas();
            AtualizarContador();
            AtualizarMatrizPorSelecaoAtual();
        }

        private void SelectAllMetricasCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            if (_isApplyingMetricSelection)
            {
                return;
            }

            if (SelectAllMetricasCheckBox.Visibility != Visibility.Visible || !SelectAllMetricasCheckBox.IsEnabled)
            {
                return;
            }

            AplicarSelecaoEmMassaMetricas(selected: true);
        }

        private void SelectAllMetricasCheckBox_Unchecked(object sender, RoutedEventArgs e)
        {
            if (_isApplyingMetricSelection)
            {
                return;
            }

            if (SelectAllMetricasCheckBox.Visibility != Visibility.Visible || !SelectAllMetricasCheckBox.IsEnabled)
            {
                return;
            }

            AplicarSelecaoEmMassaMetricas(selected: false);
        }

        private void AtualizarMatrizPorSelecaoAtual()
        {
            if (_dadosBrutos.Count == 0 || _matrizDados.Columns.Count <= 1)
            {
                return;
            }

            var ativos = ObterAtivosSelecionados();
            var metricas = ObterMetricasSelecionadas();

            if (ativos.Count == 0 || metricas.Count == 0)
            {
                _matrizDados = new DataTable();
                MatrizGrid.Columns.Clear();
                MatrizGrid.ItemsSource = null;
                MatrizGridCross.Columns.Clear();
                MatrizGridCross.ItemsSource = null;
                CrossTableBorder.Visibility = Visibility.Collapsed;
                ComparisonCrossColumn.Width = new GridLength(0);
                ComparisonPrimaryColumn.Width = new GridLength(1, GridUnitType.Star);
                MatrizPlot.Model = null;
                SetPlotVisualState(false, "Gere a matriz para visualizar o grafico.");
                TabelaSummaryText.Text = "Sem dados";
                TabelaStatusText.Text = "Selecione ativos e métricas para gerar a matriz.";
                AtualizarTituloTabelaPrincipal(ativos);
                return;
            }

            ConstruirDataTable(ativos, metricas);
            RenderizarTabela();
            RenderizarGrafico(ativos, metricas);
            TabelaSummaryText.Text = $"{_matrizDados.Rows.Count} Linhas | {_matrizDados.Columns.Count - 1} Séries";
            TabelaStatusText.Text = "Matriz atualizada automaticamente pela seleção de métricas.";
            AtualizarTituloTabelaPrincipal(ativos);
            RefreshReferenceLineOptions();
        }

        private void AtualizarContador()
        {
            AtualizarVisibilidadeMetricas();
            RefreshCrossMetricsUi();

            var ativos = ObterAtivosSelecionados();
            var metricas = ObterMetricasSelecionadas();
            int cruzamentosBase = ativos.Count * metricas.Count;
            int cruzamentosExtras = _metricasCruzadas.Count;
            int cruzamentos = cruzamentosBase + cruzamentosExtras;

            SelecaoCountText.Text = cruzamentos == 0 
                ? "Selecione Ativos e Métricas" 
                : cruzamentosExtras > 0
                    ? $"{ativos.Count} Atv × {metricas.Count} Met + {cruzamentosExtras} cruzada(s) = {cruzamentos} colunas"
                    : $"{ativos.Count} Atv × {metricas.Count} Met = {cruzamentos} colunas";

            AtualizarTituloTabelaPrincipal(ativos);
        }

        private void AtualizarTituloTabelaPrincipal(List<AtivoDef>? ativos = null)
        {
            if (!TryGetPrimaryTableTitleText(out var titleText))
                return;

            ativos ??= ObterAtivosSelecionados();

            if (ativos.Count == 0)
            {
                titleText.Text = "Tabela Principal";
                return;
            }

            if (ativos.Count == 1)
            {
                titleText.Text = $"Tabela Principal - {ativos[0].Label}";
                return;
            }

            titleText.Text = $"Tabela Principal - {ativos.Count} ativos selecionados";
        }

        private void AtualizarVisibilidadeMetricas()
        {
            if (!TryGetMetricasContainer(out var metricasContainer))
                return;

            bool isGrafico = IsGraphModeActive();

            var ativosSelecionados = ObterAtivosSelecionados();

            // Seleção contextual: se houver entidade em foco, filtra só por ela.
            // Caso contrário, mantém comportamento anterior com categorias selecionadas.
            var ativosEmFoco = _entidadeEmFoco != null
                ? new List<AtivoDef> { _entidadeEmFoco }
                : ativosSelecionados;

            // Varre o Grid superior colapsando tudo que não possuir intersecção
            foreach (UIElement child in metricasContainer.Children)
            {
                if (child     is StackPanel stack)
                {
                    bool algumVisivelNoStack = false;
                    foreach (UIElement stackChild in stack.Children)
                    {
                        if (stackChild is CheckBox cb && cb.Tag is MetricaDef md)
                        {
                            // A métrica deve ser mostrada CASO ELA SEJA COMPATÍVEL com QUALQUER UMA das categorias ativas
                            // Se nenhuma categoria à esquerda foi selecionada, mostramos todas (estado inicial)
                            bool belongsToAtivo = !ativosEmFoco.Any()
                                ? !_isHourlyMode || IsMetricaCompativelModoHorarioSemAtivo(md)
                                : ativosEmFoco.Any(a =>
                                    IsMetricaAplicavelAoAtivo(a, md)
                                    && (!_isHourlyMode || IsMetricaCompativelModoHorario(a, md)));

                            if (isGrafico && belongsToAtivo && ativosEmFoco.Any())
                            {
                                belongsToAtivo = ativosEmFoco.Any(a => IsMetricaPlotavelNoGrafico(a, md));
                            }

                            if (belongsToAtivo)
                            {
                                cb.Visibility = Visibility.Visible;
                                algumVisivelNoStack = true;
                            }
                            else
                            {
                                cb.Visibility = Visibility.Collapsed;
                                // Mantém seleção no modo gráfico para preservar o contexto da matriz.
                                if (!isGrafico)
                                {
                                    cb.IsChecked = false; // Desmarca compulsoriamente se as entidades mudaram para não dar erro no cruzamento Query SQL
                                }
                            }
                        }
                    }

                    // Se o bloco inteiro com o Header (ex: "Performance") ficar vazio, escondemos o Header/StackPanel
                    stack.Visibility = algumVisivelNoStack ? Visibility.Visible : Visibility.Collapsed;
                }
            }

            AtualizarEstadoSelectAllMetricas();
        }

        private List<AtivoDef> ObterAtivosSelecionados()
        {
            var list = new List<AtivoDef>();
            void Scan(ItemCollection items)
            {
                foreach (var item in items)
                {
                    if (item is TreeViewItem tvi) Scan(tvi.Items);
                    else if (item is CheckBox cb && cb.IsChecked == true && cb.Tag is AtivoDef def) list.Add(def);
                }
            }
            Scan(AtivosTree.Items);
            return list
                .GroupBy(a => a.Id, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();
        }

        private List<MetricaDef> ObterMetricasSelecionadas()
        {
            var list = new List<MetricaDef>();
            if (!TryGetMetricasContainer(out var metricasContainer))
                return list;

            bool isGrafico = IsGraphModeActive();

            foreach (var child in metricasContainer.Children)
            {
                if (child is StackPanel sp)
                {
                    foreach (var spC in sp.Children)
                    {
                        if (spC is CheckBox cb && cb.IsChecked == true && cb.Tag is MetricaDef def)
                        {
                            if (isGrafico && cb.Visibility != Visibility.Visible)
                            {
                                continue;
                            }

                            list.Add(def);
                        }
                    }
                }
            }
            var dedup = list
                .GroupBy(GetMetricaKey, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();

            if (SelectAllMetricasCheckBox.IsChecked == true)
            {
                return dedup;
            }

            var orderIndex = _metricSelectionOrder
                .Select((key, idx) => new { key, idx })
                .ToDictionary(x => x.key, x => x.idx, StringComparer.OrdinalIgnoreCase);

            return dedup
                .OrderBy(m => orderIndex.TryGetValue(GetMetricaKey(m), out var idx) ? idx : int.MaxValue)
                .ThenBy(m => m.Label)
                .ToList();
        }

        private static string GetMetricaKey(MetricaDef metrica)
        {
            var applicable = metrica.ApplicableTo
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim().ToLowerInvariant())
                .OrderBy(x => x);

            return string.Join("|", new[]
            {
                metrica.Suffix?.Trim().ToLowerInvariant() ?? string.Empty,
                metrica.Label?.Trim().ToLowerInvariant() ?? string.Empty,
                metrica.Unidade?.Trim().ToLowerInvariant() ?? string.Empty,
                string.Join(",", applicable),
                metrica.IsText ? "text" : "numeric"
            });
        }

        private static bool IsMetricaAplicavelAoAtivo(AtivoDef ativo, MetricaDef metrica)
        {
            if (!metrica.ApplicableTo.Any(x => string.Equals(x, ativo.Categoria, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            var suffix = metrica.Suffix?.Trim().ToLowerInvariant() ?? string.Empty;
            var ativoId = ativo.Id.Trim().ToLowerInvariant();

            if (ativo.Categoria.Equals("Separadora", StringComparison.OrdinalIgnoreCase))
            {
                return suffix is "_dia" or "_mes" or "_horim";
            }

            if (ativo.Categoria.Equals("Feeder", StringComparison.OrdinalIgnoreCase))
            {
                return suffix is "_consumo" or "_acum_mes" or "_final";
            }

            if (ativo.Categoria.Equals("Caldeira", StringComparison.OrdinalIgnoreCase))
            {
                return suffix is "consumido_caldeira" or "transferido_caldeira";
            }

            if (ativo.Categoria.Equals("LubOil", StringComparison.OrdinalIgnoreCase))
            {
                if (ativoId is "lub_manut1" or "lub_manut2")
                {
                    return suffix == "_percent";
                }

                if (ativoId == "lub_novo")
                {
                    return suffix is "_inicial" or "_final";
                }
            }

            if (ativo.Categoria.Equals("Residuo", StringComparison.OrdinalIgnoreCase)
                || ativo.Categoria.Equals("Agua", StringComparison.OrdinalIgnoreCase))
            {
                return suffix is "_inicial" or "_final";
            }

            if (ativo.Categoria.Equals("Fluxometro", StringComparison.OrdinalIgnoreCase))
            {
                return suffix is "_consumo" or "_acum_mes" or "_final";
            }

            if (ativo.Categoria.Equals("Especial", StringComparison.OrdinalIgnoreCase))
            {
                return suffix is "_dia" or "_mes" or "_hrm";
            }

            return true;
        }

        private static bool IsMetricaPlotavelNoGrafico(AtivoDef ativo, MetricaDef metrica)
        {
            if (metrica.IsText)
            {
                return false;
            }

            if (ativo.Categoria.Equals("UG", StringComparison.OrdinalIgnoreCase))
            {
                return ClassifyUgMetricFamily(metrica) != UgMetricFamily.RawTotalizer;
            }

            if (ativo.Categoria.Equals("Medidor", StringComparison.OrdinalIgnoreCase))
            {
                var suffix = metrica.Suffix?.Trim().ToLowerInvariant() ?? string.Empty;
                if (suffix == "_leitura")
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsMetricaCompativelModoHorarioSemAtivo(MetricaDef metrica)
        {
            var categorias = metrica.ApplicableTo
                .Select(x => x?.Trim() ?? string.Empty)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (categorias.Contains("UG"))
            {
                return TryMapUgHourlyColumn(metrica.Suffix, out _);
            }

            if (categorias.Contains("Medidor"))
            {
                return IsUtilityMetricSupportedInHourlyMode(metrica.Suffix);
            }

            return false;
        }

        private static bool IsMetricaCompativelModoHorario(AtivoDef ativo, MetricaDef metrica)
        {
            if (ativo.Categoria.Equals("UG", StringComparison.OrdinalIgnoreCase))
            {
                return TryMapUgHourlyColumn(metrica.Suffix, out _);
            }

            if (ativo.Categoria.Equals("Medidor", StringComparison.OrdinalIgnoreCase))
            {
                return IsUtilityMetricSupportedInHourlyMode(metrica.Suffix);
            }

            return false;
        }

        private static bool IsUtilityMetricSupportedInHourlyMode(string suffix)
        {
            var key = suffix?.Trim().ToLowerInvariant() ?? string.Empty;
            return key is "_consumo"
                or "_energia_dia_kwh"
                or "_pot_media_mw"
                or "_acum_mes_mwh"
                or "_acum_mes"
                or "_leitura";
        }

        // ===== 2. CONTROLE DE ABAS E EVENTOS =====

        private void ViewMode_Changed(object sender, RoutedEventArgs e)
        {
            if (GradeTabelaContainer == null || GradeGraficoContainer == null) return;
            
            bool isGrafico = IsGraphModeActive();
            UpdateViewModeButtons();
            GradeTabelaContainer.Visibility = isGrafico ? Visibility.Collapsed : Visibility.Visible;
            GradeGraficoContainer.Visibility = isGrafico ? Visibility.Visible : Visibility.Collapsed;

            // No modo grafico, prioriza area de plotagem: colapsa painéis laterais.
            if (isGrafico)
            {
                _ativosPanelWidthBeforeGraph = AtivosPanelColumn.Width;
                _metricsPanelWidthBeforeGraph = MetricasPanelColumn.Width;

                AtivosPanelColumn.Width = new GridLength(0);
                MetricasPanelColumn.Width = new GridLength(0);
                _painelMetricasVisivel = false;

                if (LeftSpacerColumn != null)
                {
                    LeftSpacerColumn.Width = new GridLength(0);
                }

                if (RightSpacerColumn != null)
                {
                    RightSpacerColumn.Width = new GridLength(0);
                }

                if (GraphAnalysisToolbar != null)
                {
                    GraphAnalysisToolbar.Visibility = Visibility.Visible;
                }

                if (ViewModeTopBarCard != null)
                {
                    ViewModeTopBarCard.Visibility = Visibility.Collapsed;
                }

                if (GraphModeSwitchBar != null)
                {
                    GraphModeSwitchBar.Visibility = Visibility.Visible;
                }

                if (ReferenceLinesPanel != null)
                    ReferenceLinesPanel.Visibility = Visibility.Visible;

                if (ToggleMetricasBtn != null)
                {
                    ToggleMetricasBtn.Visibility = Visibility.Collapsed;
                }

                if (MainTopActionsBar != null)
                {
                    MainTopActionsBar.Visibility = Visibility.Collapsed;
                }

                if (PageHeaderCard != null)
                {
                    PageHeaderCard.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                var ativosTargetWidth = _ativosPanelWidthBeforeGraph;
                if (ativosTargetWidth.Value <= 0)
                    ativosTargetWidth = new GridLength(240);
                AtivosPanelColumn.Width = ativosTargetWidth;

                var targetWidth = _painelMetricasVisivel ? _metricsPanelWidthBeforeGraph : new GridLength(0);
                if (targetWidth.Value <= 0 && _painelMetricasVisivel)
                    targetWidth = new GridLength(200);
                MetricasPanelColumn.Width = targetWidth;

                if (LeftSpacerColumn != null)
                {
                    LeftSpacerColumn.Width = new GridLength(10);
                }

                if (RightSpacerColumn != null)
                {
                    RightSpacerColumn.Width = new GridLength(10);
                }

                if (GraphAnalysisToolbar != null)
                {
                    GraphAnalysisToolbar.Visibility = Visibility.Collapsed;
                }

                if (ViewModeTopBarCard != null)
                {
                    ViewModeTopBarCard.Visibility = Visibility.Visible;
                }

                if (GraphModeSwitchBar != null)
                {
                    GraphModeSwitchBar.Visibility = Visibility.Collapsed;
                }

                if (ToggleMetricasBtn != null)
                {
                    ToggleMetricasBtn.Visibility = Visibility.Visible;
                }

                if (MainTopActionsBar != null)
                {
                    MainTopActionsBar.Visibility = Visibility.Visible;
                }

                if (ReferenceLinesPanel != null)
                    ReferenceLinesPanel.Visibility = Visibility.Collapsed;

                if (PageHeaderCard != null)
                {
                    PageHeaderCard.Visibility = Visibility.Visible;
                }
            }

            SyncMetricasToggleButtonState();
            AtualizarVisibilidadeMetricas();
            AtualizarContador();
            UpdateSeriesCompareSelectors();

            RefreshReferenceLineOptions();
            
            if (isGrafico && _matrizDados != null && _matrizDados.Rows.Count > 0) 
                AtualizarMatrizEGráfico();

            if (isGrafico)
            {
                int ocultadas = GetMetricCheckBoxes(onlyVisible: false)
                    .Count(cb => cb.IsChecked == true && cb.Visibility != Visibility.Visible);
                int plotaveis = ObterMetricasSelecionadas().Count;

                if (ocultadas > 0)
                {
                    TabelaStatusText.Text = $"Modo gráfico: {plotaveis} métricas plotáveis exibidas ({ocultadas} ocultadas por não serem adequadas ao gráfico).";
                }
            }
        }

        private void DataGranularityCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _isHourlyMode = DataGranularityCombo?.SelectedIndex == 1;
            UpdateDataGranularityUi();
            AtualizarVisibilidadeMetricas();
            AtualizarContador();

            if (_matrizDados.Rows.Count > 0)
            {
                TabelaStatusText.Text = _isHourlyMode
                    ? "Modo Horário ativo: selecione métricas compatíveis e clique em Gerar Matriz."
                    : "Modo Diário ativo: selecione métricas e clique em Gerar Matriz.";
            }

            SaveUiState();
        }

        private void AnalysisOptions_Changed(object sender, SelectionChangedEventArgs e)
        {
            UpdateSeriesCompareSelectors();

            if (!IsGraphModeActive())
            {
                return;
            }

            if (_matrizDados.Rows.Count > 0)
            {
                RenderizarGrafico(ObterAtivosSelecionados(), ObterMetricasSelecionadas());
            }

            SaveUiState();
        }

        private void UpdateDataGranularityUi()
        {
            bool allowHourly = HasHourlyCsvSupportForCurrentSelection();

            if (DataGranularityContainer != null)
            {
                DataGranularityContainer.Visibility = allowHourly ? Visibility.Visible : Visibility.Collapsed;
            }

            // Se o contexto atual nao suporta CSV horario, forca retorno para diario.
            if (!allowHourly)
            {
                if (DataGranularityCombo != null && DataGranularityCombo.SelectedIndex != 0)
                {
                    DataGranularityCombo.SelectedIndex = 0;
                }

                _isHourlyMode = false;
            }

            if (HourlyModeWarningText != null)
            {
                HourlyModeWarningText.Visibility = allowHourly && _isHourlyMode ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private bool HasHourlyCsvSupportForCurrentSelection()
        {
            var ativos = ObterAtivosSelecionados();
            if (ativos.Count == 0)
                return false;

            foreach (var ativo in ativos)
            {
                if (ativo.Categoria.Equals("UG", StringComparison.OrdinalIgnoreCase))
                    return true;

                if (ativo.Categoria.Equals("Medidor", StringComparison.OrdinalIgnoreCase)
                    && TryMapUtilityTag(ativo.Id, out _))
                {
                    return true;
                }
            }

            return false;
        }

        private void ToggleMetricasBtn_Click(object sender, RoutedEventArgs e)
        {
            bool visibleNow = MetricasPanelColumn.Width.Value > 0;
            _painelMetricasVisivel = !visibleNow;

            if (_painelMetricasVisivel)
            {
                var targetWidth = _metricsPanelWidthBeforeGraph.Value > 0 ? _metricsPanelWidthBeforeGraph : new GridLength(290);
                MetricasPanelColumn.Width = targetWidth;
            }
            else
            {
                if (MetricasPanelColumn.Width.Value > 0)
                    _metricsPanelWidthBeforeGraph = MetricasPanelColumn.Width;
                MetricasPanelColumn.Width = new GridLength(0);
            }

            SyncMetricasToggleButtonState();
        }

        private void SyncMetricasToggleButtonState()
        {
            bool isVisible = MetricasPanelColumn.Width.Value > 0;
            _painelMetricasVisivel = isVisible;

            if (ToggleMetricasBtn != null)
                ToggleMetricasBtn.Content = isVisible ? "Ocultar Metricas" : "Exibir Metricas";
        }

        // ===== 3. MOTOR DA MATRIZ (PULL DE DADOS E CRUZAMENTO) =====

        private async void AplicarMatriz_Click(object sender, RoutedEventArgs e)
        {
            var inicio = DataInicioPicker.SelectedDate ?? DateTime.Today.AddMonths(-1);
            var fim = DataFimPicker.SelectedDate ?? DateTime.Today;
            await GerarDadosMatrizGraficoAsync(inicio, fim, triggeredFromGraphPanel: false);
        }

        private async void ApplyGraphPeriodButton_Click(object sender, RoutedEventArgs e)
        {
            var inicio = GraphDataInicioPicker?.SelectedDate
                ?? DataInicioPicker.SelectedDate
                ?? DateTime.Today.AddMonths(-1);
            var fim = GraphDataFimPicker?.SelectedDate
                ?? DataFimPicker.SelectedDate
                ?? DateTime.Today;

            await GerarDadosMatrizGraficoAsync(inicio, fim, triggeredFromGraphPanel: true);
        }

        private async Task GerarDadosMatrizGraficoAsync(DateTime inicio, DateTime fim, bool triggeredFromGraphPanel)
        {
            try
            {
                var ativos = ObterAtivosSelecionados();
                var metricas = ObterMetricasSelecionadas();

                if (ativos.Count == 0)
                {
                    MessageBox.Show("Você precisa selecionar pelo menos 1 Ativo para cruzar os dados.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (metricas.Count == 0)
                {
                    MessageBox.Show("Selecione pelo menos 1 métrica para gerar a matriz.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (inicio.Date > fim.Date)
                {
                    MessageBox.Show("A data inicial não pode ser maior que a data final.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                _dataInicio = inicio.Date;
                _dataFim = fim.Date;

                if (triggeredFromGraphPanel)
                {
                    if (GraphDataInicioPicker != null)
                        GraphDataInicioPicker.SelectedDate = _dataInicio;
                    if (GraphDataFimPicker != null)
                        GraphDataFimPicker.SelectedDate = _dataFim;
                }
                else
                {
                    if (DataInicioPicker != null)
                        DataInicioPicker.SelectedDate = _dataInicio;
                    if (DataFimPicker != null)
                        DataFimPicker.SelectedDate = _dataFim;
                    if (GraphDataInicioPicker != null)
                        GraphDataInicioPicker.SelectedDate = _dataInicio;
                    if (GraphDataFimPicker != null)
                        GraphDataFimPicker.SelectedDate = _dataFim;
                }

                TabelaStatusText.Text = "Carregando dados (isso pode levar alguns segundos)...";
                AplicarMatrizBtn.IsEnabled = false;
                if (ApplyGraphPeriodButton != null)
                    ApplyGraphPeriodButton.IsEnabled = false;

                if (_isHourlyMode)
                {
                    TabelaStatusText.Text = "Carregando série horária dos CSV importados...";
                    ConstruirDataTableHorarioCsv(ativos, metricas);
                    AtualizarMatrizEGráfico();
                    AtualizarTituloTabelaPrincipal(ativos);
                    TabelaSummaryText.Text = $"{_matrizDados.Rows.Count} Horas | {_matrizDados.Columns.Count - 1} Séries";

                    if (_matrizDados.Rows.Count == 0)
                    {
                        TabelaStatusText.Text = "Sem dados horários CSV para os filtros selecionados.";
                    }
                    else
                    {
                        TabelaStatusText.Text = "Série horária CSV gerada ✔";
                    }
                    return;
                }

                // Buscamos absolutamente todas as métricas gerenciais do período de uma vez para filtrar em memória
                _dadosBrutos = await Task.Run(() => _historicoService!.GetByPeriodAsync(TipoHistoricoEnum.RDO_METRICAS, _dataInicio, _dataFim));
                
                // Adicionamos também os tags raw Midnights (caso o usuário peça a régua de um tanque ou o BAA puro)
                var rawTags = await Task.Run(() => _historicoService!.GetByPeriodAsync(TipoHistoricoEnum.MIDNIGHT_TAGS, _dataInicio, _dataFim));
                _dadosBrutos.AddRange(rawTags.Where(x => !string.Equals(x.Status, "Prévia", StringComparison.OrdinalIgnoreCase)));

                // Adicionamos leituras brutas de UGs (totalizadores de meia-noite)
                var rawUgs = await Task.Run(() => _historicoService!.GetByPeriodAsync(TipoHistoricoEnum.MIDNIGHT_UG, _dataInicio, _dataFim));
                _dadosBrutos.AddRange(rawUgs);

                ConstruirDataTable(ativos, metricas);
                AtualizarMatrizEGráfico();
                AtualizarTituloTabelaPrincipal(ativos);

                TabelaSummaryText.Text = $"{_matrizDados.Rows.Count} Linhas | {_matrizDados.Columns.Count - 1} Séries";
                TabelaStatusText.Text = triggeredFromGraphPanel
                    ? "Grafico gerado com periodo do painel lateral ✔"
                    : "Matriz Cruzada gerada ✔";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro: {ex.Message}\n{ex.StackTrace}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
                TabelaStatusText.Text = "Erro ao carregar dados.";
            }
            finally
            {
                AplicarMatrizBtn.IsEnabled = true;
                if (ApplyGraphPeriodButton != null)
                    ApplyGraphPeriodButton.IsEnabled = true;
                SaveUiState();
            }
        }

        private enum UgMetricFamily
        {
            DailyRelational,
            MonthlyAccumulated,
            RawTotalizer
        }

        private bool TryValidateUgMetricCoherence(List<AtivoDef> ativos, List<MetricaDef> metricas, out string reason)
        {
            reason = string.Empty;
            if (!ativos.Any(a => a.Categoria.Equals("UG", StringComparison.OrdinalIgnoreCase)))
                return true;

            var ugMetricas = metricas
                .Where(m => m.ApplicableTo.Any(c => c.Equals("UG", StringComparison.OrdinalIgnoreCase)))
                .ToList();

            if (ugMetricas.Count <= 1)
                return true;

            var families = ugMetricas
                .Select(ClassifyUgMetricFamily)
                .Distinct()
                .ToList();

            if (families.Count <= 1)
                return true;

            reason = "Selecao incoerente para UG: misturar leitura bruta, acumulado mensal e indicadores diarios na mesma analise distorce o grafico. " +
                     "Escolha apenas um grupo por vez: Indicadores diarios/relacionais, Acumulados mensais ou Leituras brutas.";
            return false;
        }

        private static UgMetricFamily ClassifyUgMetricFamily(MetricaDef metrica)
        {
            var suffix = metrica.Suffix?.Trim().ToLowerInvariant() ?? string.Empty;
            var label = metrica.Label?.Trim().ToLowerInvariant() ?? string.Empty;

            if (suffix is "_kwh_leitura" or "_hmr_leitura" or "_fluxometro_leitura" or "_engine_starts_leitura" or "_horimetro")
                return UgMetricFamily.RawTotalizer;

            if (suffix.Contains("acum") || suffix is "_carter_sloc" or "_carter_completado" or "_tempo_op_acum")
                return UgMetricFamily.MonthlyAccumulated;

            if (label.Contains("acumulado") || label.Contains("mês") || label.Contains("mes"))
                return UgMetricFamily.MonthlyAccumulated;

            return UgMetricFamily.DailyRelational;
        }

        private void ConstruirDataTable(List<AtivoDef> ativos, List<MetricaDef> metricas)
        {
            _matrizDados = new DataTable();
            _matrizDados.Columns.Add(new DataColumn("Data", typeof(string)));
            _columnHeaderMap.Clear();
            _columnHeaderMap["Data"] = ("Data", "Data");

            var registrosFiltrados = _dadosBrutos
                .Where(r =>
                    r.DataOperacional.Date >= _dataInicio.Date &&
                    r.DataOperacional.Date <= _dataFim.Date &&
                    !string.IsNullOrWhiteSpace(r.EquipamentoId) &&
                    (string.Equals(r.TipoHistorico, "RDO_METRICAS", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(r.TipoHistorico, "MIDNIGHT_TAGS", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(r.TipoHistorico, "MIDNIGHT_UG", StringComparison.OrdinalIgnoreCase)))
                .ToList();

            var colunas = new List<(string ColName, string ElementId, bool IsText)>();

            foreach (var ativo in ativos)
            {
                var idsAtivo = registrosFiltrados
                    .Where(r => RegistroPertenceAoAtivo(r, ativo))
                    .Select(r => r.EquipamentoId!.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                // Para tanques, priorizamos somente IDs reais vindos dos históricos para
                // evitar colunas em branco por aliases/canônicos sem valor naquele dia.
                if (!ativo.Categoria.Equals("Tanque", StringComparison.OrdinalIgnoreCase))
                {
                    idsAtivo.AddRange(GetExpectedElementIdsForAtivo(ativo));
                }

                idsAtivo = idsAtivo
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .Where(id => !IsExcludedFixedMetric(id))
                    .Where(id => IsAllowedElementIdForAtivo(ativo, id))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (ativo.Categoria.Equals("Tanque", StringComparison.OrdinalIgnoreCase))
                {
                    idsAtivo = idsAtivo
                        .Where(IsAllowedTankMetricElementId)
                        .ToList();

                    idsAtivo = ConsolidarMetricasDeTanque(idsAtivo, ativo.Id)
                        .ToList();
                }

                if (ativo.Categoria.Equals("UG", StringComparison.OrdinalIgnoreCase))
                {
                    idsAtivo = idsAtivo
                        .Where(IsAllowedUgMetricElementId)
                        .ToList();
                }

                if (metricas.Count > 0)
                {
                    idsAtivo = idsAtivo
                        .Where(id => metricas.Any(m => ElementIdMatchesMetrica(id, m)))
                        .ToList();

                    if (!ativo.Categoria.Equals("Tanque", StringComparison.OrdinalIgnoreCase))
                    {
                        var expectedBySelection = GetExpectedElementIdsForAtivo(ativo)
                            .Where(id => metricas.Any(m => ElementIdMatchesMetrica(id, m)));

                        idsAtivo = idsAtivo
                            .Concat(expectedBySelection)
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .ToList();
                    }

                    var metricIndexByKey = metricas
                        .Select((m, idx) => new { key = GetMetricaKey(m), idx })
                        .ToDictionary(x => x.key, x => x.idx, StringComparer.OrdinalIgnoreCase);

                    idsAtivo = idsAtivo
                        .OrderBy(id =>
                        {
                            int best = int.MaxValue;
                            foreach (var m in metricas)
                            {
                                if (ElementIdMatchesMetrica(id, m) &&
                                    metricIndexByKey.TryGetValue(GetMetricaKey(m), out var idx) &&
                                    idx < best)
                                {
                                    best = idx;
                                }
                            }

                            return best;
                        })
                        .ThenBy(id => id)
                        .ToList();
                }

                foreach (var elementId in idsAtivo)
                {
                    string safeColName = $"{ativo.Id}_{elementId.ToLowerInvariant().Replace(' ', '_').Replace('/', '_').Replace('-', '_').Replace('.', '_')}";
                    if (safeColName.Length > 120)
                    {
                        safeColName = safeColName.Substring(0, 120);
                    }

                    if (_matrizDados.Columns.Contains(safeColName))
                    {
                        continue;
                    }

                    var registrosElemento = registrosFiltrados
                        .Where(r => string.Equals(r.EquipamentoId, elementId, StringComparison.OrdinalIgnoreCase))
                        .ToList();

                    bool isText = registrosElemento.All(r => !r.LeituraFinal.HasValue) &&
                                  registrosElemento.Any(r => !string.IsNullOrWhiteSpace(r.Observacoes));

                    var unidade = registrosElemento
                        .Select(r => r.Unidade)
                        .FirstOrDefault(u => !string.IsNullOrWhiteSpace(u)) ?? string.Empty;

                    var friendly = GetFriendlyMetricLabel(elementId, unidade);
                    var longCaption = BuildMetricCaption(ativo.Label, friendly.LongLabel, false);
                    var shortCaption = BuildMetricCaption(ativo.Label, friendly.ShortLabel, false);

                    var dc = new DataColumn(safeColName, isText ? typeof(string) : typeof(double))
                    {
                        Caption = longCaption
                    };

                    _matrizDados.Columns.Add(dc);
                    _columnHeaderMap[safeColName] = (shortCaption, longCaption);
                    colunas.Add((safeColName, elementId, isText));
                }
            }

            foreach (var cruzada in _metricasCruzadas)
            {
                if (!IsMetricaAplicavelAoAtivo(cruzada.Ativo, cruzada.Metrica))
                {
                    continue;
                }

                var idsCruzados = registrosFiltrados
                    .Where(r => RegistroPertenceAoAtivo(r, cruzada.Ativo) && ElementIdMatchesMetrica(r.EquipamentoId ?? string.Empty, cruzada.Metrica))
                    .Where(r => IsAllowedElementIdForAtivo(cruzada.Ativo, r.EquipamentoId ?? string.Empty))
                    .Select(r => r.EquipamentoId!.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                foreach (var elementId in idsCruzados)
                {
                    if (IsExcludedFixedMetric(elementId))
                        continue;

                    string colName = $"cross_{cruzada.Ativo.Id}_{elementId.ToLowerInvariant().Replace(' ', '_').Replace('/', '_').Replace('-', '_').Replace('.', '_')}";
                    if (colName.Length > 120)
                    {
                        colName = colName.Substring(0, 120);
                    }

                    if (_matrizDados.Columns.Contains(colName))
                        continue;

                    var isText = registrosFiltrados.Any(r =>
                        string.Equals(r.EquipamentoId, elementId, StringComparison.OrdinalIgnoreCase) &&
                        !r.LeituraFinal.HasValue &&
                        !string.IsNullOrWhiteSpace(r.Observacoes));

                    var unidade = registrosFiltrados
                        .Where(r => string.Equals(r.EquipamentoId, elementId, StringComparison.OrdinalIgnoreCase))
                        .Select(r => r.Unidade)
                        .FirstOrDefault(u => !string.IsNullOrWhiteSpace(u)) ?? string.Empty;

                    var friendly = GetFriendlyMetricLabel(elementId, unidade);
                    var longCaption = BuildMetricCaption(cruzada.Ativo.Label, friendly.LongLabel, true);
                    var shortCaption = BuildMetricCaption(cruzada.Ativo.Label, friendly.ShortLabel, true);

                    var dc = new DataColumn(colName, isText ? typeof(string) : typeof(double))
                    {
                        Caption = longCaption
                    };
                    _matrizDados.Columns.Add(dc);
                    _columnHeaderMap[colName] = (shortCaption, longCaption);
                    colunas.Add((colName, elementId, isText));
                }
            }

            // Popula linha a linha
            for (var d = _dataInicio.Date; d <= _dataFim.Date; d = d.AddDays(1))
            {
                var row = _matrizDados.NewRow();
                row["Data"] = d.ToString("dd/MM/yyyy");
                
                var registrosDoDia = registrosFiltrados.Where(x => x.DataOperacional.Date == d).ToList();

                foreach (var col in colunas)
                {
                    var reg = registrosDoDia.FirstOrDefault(r =>
                        string.Equals(r.EquipamentoId, col.ElementId, StringComparison.OrdinalIgnoreCase));

                    if (reg == null)
                    {
                        row[col.ColName] = DBNull.Value;
                        continue;
                    }

                    if (col.IsText)
                    {
                        row[col.ColName] = reg.Observacoes ?? (object)DBNull.Value;
                    }
                    else
                    {
                        if (reg.LeituraFinal.HasValue)
                            row[col.ColName] = (double)reg.LeituraFinal.Value;
                        else
                            row[col.ColName] = DBNull.Value;
                    }
                }
                _matrizDados.Rows.Add(row);
            }
        }

        private void ConstruirDataTableHorarioCsv(List<AtivoDef> ativos, List<MetricaDef> metricas)
        {
            _matrizDados = new DataTable();
            _matrizDados.Columns.Add(new DataColumn("Data", typeof(string)));
            _columnHeaderMap.Clear();
            _columnHeaderMap["Data"] = ("Data/Hora", "Data/Hora");

            var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
            if (dbManager == null)
            {
                return;
            }

            var series = BuildHourlySeriesDefinitions(ativos, metricas);
            foreach (var item in series)
            {
                _matrizDados.Columns.Add(new DataColumn(item.ColName, typeof(double))
                {
                    Caption = item.Caption
                });
                _columnHeaderMap[item.ColName] = (item.Caption, item.Caption);
            }

            var rowByTimestamp = new Dictionary<DateTime, DataRow>();
            for (var date = _dataInicio.Date; date <= _dataFim.Date; date = date.AddDays(1))
            {
                for (int hour = 0; hour < 24; hour++)
                {
                    var stamp = date.AddHours(hour);
                    var row = _matrizDados.NewRow();
                    row["Data"] = stamp.ToString("dd/MM/yyyy HH:mm");
                    _matrizDados.Rows.Add(row);
                    rowByTimestamp[stamp] = row;
                }
            }

            foreach (var serie in series)
            {
                if (serie.Source == HourlySeriesSource.UgTable)
                {
                    string tableName = $"UG{serie.GeneratorNumber:D2}_HourlyLog";
                    string sql = $@"
                        SELECT operational_date, hour, {serie.ValueColumn} AS value
                        FROM {tableName}
                        WHERE DATE(operational_date) >= DATE(@ini)
                          AND DATE(operational_date) <= DATE(@fim)
                        ORDER BY operational_date, hour";

                    var dt = dbManager.ExecuteQuery(sql,
                        ("@ini", _dataInicio.Date),
                        ("@fim", _dataFim.Date));

                    foreach (DataRow srcRow in dt.Rows)
                    {
                        if (srcRow["value"] == DBNull.Value)
                            continue;

                        if (!TryGetHourlyTimestamp(srcRow["operational_date"], srcRow["hour"], out var timestamp))
                            continue;

                        if (!rowByTimestamp.TryGetValue(timestamp, out var targetRow))
                            continue;

                        targetRow[serie.ColName] = Convert.ToDouble(srcRow["value"], CultureInfo.InvariantCulture);
                    }
                }
                else
                {
                    string sql = $@"
                        SELECT operational_date, hour, {serie.ValueColumn} AS value
                        FROM Utility_HourlyLog
                        WHERE tag_name = @tag
                          AND DATE(operational_date) >= DATE(@ini)
                          AND DATE(operational_date) <= DATE(@fim)
                        ORDER BY operational_date, hour";

                    var dt = dbManager.ExecuteQuery(sql,
                        ("@tag", serie.UtilityTag ?? string.Empty),
                        ("@ini", _dataInicio.Date),
                        ("@fim", _dataFim.Date));

                    foreach (DataRow srcRow in dt.Rows)
                    {
                        if (srcRow["value"] == DBNull.Value)
                            continue;

                        if (!TryGetHourlyTimestamp(srcRow["operational_date"], srcRow["hour"], out var timestamp))
                            continue;

                        if (!rowByTimestamp.TryGetValue(timestamp, out var targetRow))
                            continue;

                        targetRow[serie.ColName] = Convert.ToDouble(srcRow["value"], CultureInfo.InvariantCulture);
                    }
                }
            }
        }

        private List<HourlySeriesDef> BuildHourlySeriesDefinitions(List<AtivoDef> ativos, List<MetricaDef> metricas)
        {
            var series = new List<HourlySeriesDef>();
            var usedColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var ativo in ativos)
            {
                if (ativo.Categoria.Equals("UG", StringComparison.OrdinalIgnoreCase))
                {
                    var ugMatch = Regex.Match(ativo.Id, @"ug(?<num>\d{2})", RegexOptions.IgnoreCase);
                    if (!ugMatch.Success)
                        continue;

                    int generatorNumber = int.Parse(ugMatch.Groups["num"].Value, CultureInfo.InvariantCulture);

                    foreach (var metrica in metricas.Where(m => IsMetricaAplicavelAoAtivo(ativo, m) && IsMetricaCompativelModoHorario(ativo, m)))
                    {
                        if (!TryMapUgHourlyColumn(metrica.Suffix, out var ugColumn))
                            continue;

                        string colName = SanitizeColumnName($"hourly_ug{generatorNumber:D2}_{ugColumn}_{metrica.Suffix}");
                        if (!usedColumns.Add(colName))
                            continue;

                        string caption = BuildMetricCaption(ativo.Label, metrica.Label, false);
                        series.Add(new HourlySeriesDef(
                            colName,
                            caption,
                            HourlySeriesSource.UgTable,
                            generatorNumber,
                            ugColumn));
                    }
                }

                if (ativo.Categoria.Equals("Medidor", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryMapUtilityTag(ativo.Id, out var utilityTag))
                        continue;

                    foreach (var metrica in metricas.Where(m => IsMetricaAplicavelAoAtivo(ativo, m) && IsMetricaCompativelModoHorario(ativo, m)))
                    {
                        string valueColumn = ResolveUtilityValueColumn(metrica.Suffix);
                        string colName = SanitizeColumnName($"hourly_{utilityTag}_{valueColumn}_{metrica.Suffix}");
                        if (!usedColumns.Add(colName))
                            continue;

                        string caption = BuildMetricCaption(ativo.Label, metrica.Label, false);
                        series.Add(new HourlySeriesDef(
                            colName,
                            caption,
                            HourlySeriesSource.UtilityTable,
                            0,
                            valueColumn,
                            utilityTag));
                    }
                }
            }

            return series;
        }

        private static bool TryMapUgHourlyColumn(string suffix, out string column)
        {
            column = string.Empty;
            var key = suffix?.Trim().ToLowerInvariant() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(key))
                return false;

            switch (key)
            {
                case "_geracao":
                case "_energia_dia_kwh":
                case "_kwh_leitura":
                    column = "gen_kwh";
                    return true;
                case "_comb_medidor":
                    column = "fluxometro_kg";
                    return true;
                case "_comb_flux_media":
                    // Consumo médio é derivado do WOIS diário e não existe como coluna horária bruta.
                    return false;
                case "_comb_wois":
                    column = "consumo_s01";
                    return true;
                case "_comb_flux_acum":
                case "_fluxometro_leitura":
                    column = "fluxometro_kg";
                    return true;
                case "_partidas":
                case "_engine_starts_leitura":
                    column = "numero_partidas";
                    return true;
                case "_horimetro":
                case "_hmr_leitura":
                case "_tempo_op":
                    column = "hmr_1";
                    return true;
                default:
                    return false;
            }
        }

        private static bool TryMapUtilityTag(string ativoId, out string utilityTag)
        {
            utilityTag = ativoId.Trim().ToLowerInvariant() switch
            {
                "baa_901" => "BAA_901",
                "baa_902" => "BAA_902",
                "baa_903" => "BAA_903",
                "baa_904" => "BAA_904",
                "bao_901" => "BAO_901",
                "bao_902" => "BAO_902",
                "bao_903" => "BAO_903",
                "bao_904" => "BAO_904",
                "bae_901" => "BAE_901",
                "aee_912" => "AEB_901",
                _ => string.Empty
            };

            return !string.IsNullOrWhiteSpace(utilityTag);
        }

        private static string ResolveUtilityValueColumn(string suffix)
        {
            var key = suffix?.Trim().ToLowerInvariant() ?? string.Empty;
            if (key.Contains("acum") || key.Contains("leitura"))
                return "active_accumulated";

            return "active_value";
        }

        private static string SanitizeColumnName(string input)
        {
            var safe = input
                .ToLowerInvariant()
                .Replace(' ', '_')
                .Replace('/', '_')
                .Replace('-', '_')
                .Replace('.', '_');

            return safe.Length > 120 ? safe[..120] : safe;
        }

        private static bool TryGetHourlyTimestamp(object dateValue, object hourValue, out DateTime timestamp)
        {
            timestamp = default;

            if (dateValue == DBNull.Value || hourValue == DBNull.Value)
                return false;

            if (!DateTime.TryParse(dateValue.ToString(), out var date))
                return false;

            int hour;
            try
            {
                hour = Convert.ToInt32(hourValue, CultureInfo.InvariantCulture);
            }
            catch
            {
                return false;
            }

            if (hour < 0 || hour > 23)
                return false;

            timestamp = date.Date.AddHours(hour);
            return true;
        }

        private static bool ElementIdMatchesMetrica(string elementId, MetricaDef metrica)
        {
            if (string.IsNullOrWhiteSpace(elementId)) return false;

            var id = elementId.ToLowerInvariant();
            var suffix = metrica.Suffix?.ToLowerInvariant() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(suffix)) return false;

            // Guard rails for groups with very similar token names to prevent accidental over-match.
            if (suffix == "consumido_caldeira") return id == "lfo_consumido_caldeira_kg";
            if (suffix == "transferido_caldeira") return id == "lfo_transferido_caldeira_kg";
            if (suffix == "_energia_dia_kwh")
            {
                return id.EndsWith("_energia_dia_kwh", StringComparison.OrdinalIgnoreCase)
                    || id.EndsWith("_geracao", StringComparison.OrdinalIgnoreCase);
            }
            if (suffix == "_consumo" && (id.StartsWith("feeder_", StringComparison.OrdinalIgnoreCase) || id.StartsWith("osmose_", StringComparison.OrdinalIgnoreCase) || id.StartsWith("lub_novo_", StringComparison.OrdinalIgnoreCase)))
                return id.EndsWith("_consumo", StringComparison.OrdinalIgnoreCase);
            if (suffix == "_acum_mes" && (id.StartsWith("feeder_", StringComparison.OrdinalIgnoreCase) || id.StartsWith("osmose_", StringComparison.OrdinalIgnoreCase) || id.StartsWith("lub_novo_", StringComparison.OrdinalIgnoreCase)))
                return id.EndsWith("_acum_mes", StringComparison.OrdinalIgnoreCase);
            if (suffix == "_final" && (id.StartsWith("feeder_", StringComparison.OrdinalIgnoreCase) || id.StartsWith("osmose_", StringComparison.OrdinalIgnoreCase) || id.StartsWith("lub_novo_", StringComparison.OrdinalIgnoreCase)))
                return id.EndsWith("_final", StringComparison.OrdinalIgnoreCase) || id.EndsWith("_leitura_24", StringComparison.OrdinalIgnoreCase);

            if (TryGetTankMetricKind(id, out var tankMetricKind))
            {
                if (suffix == "_regua") return tankMetricKind == "regua";
                if (suffix == "_wois") return tankMetricKind == "wois";
                if (suffix == "_temp") return tankMetricKind == "temperatura";
                if (suffix == "_vol") return tankMetricKind == "volume_sem_lastro";
                return false;
            }

            if (id.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return true;

            var normalized = Regex.Escape(suffix.TrimStart('_'));
            return Regex.IsMatch(id, $@"(^|_){normalized}($|_)", RegexOptions.IgnoreCase);
        }

        private static bool IsAllowedTankMetricElementId(string elementId)
        {
            return TryGetTankMetricKind(elementId, out _);
        }

        private static bool IsAllowedElementIdForAtivo(AtivoDef ativo, string elementId)
        {
            if (string.IsNullOrWhiteSpace(elementId))
                return false;

            var id = elementId.Trim().ToLowerInvariant();

            if (ativo.Categoria.Equals("UG", StringComparison.OrdinalIgnoreCase))
                return IsAllowedUgMetricElementId(id);

            if (ativo.Categoria.Equals("Tanque", StringComparison.OrdinalIgnoreCase))
                return IsAllowedTankMetricElementId(id);

            if (ativo.Categoria.Equals("Separadora", StringComparison.OrdinalIgnoreCase))
                return Regex.IsMatch(id, @"^sep\d{2}_(dia|mes|horim)$", RegexOptions.IgnoreCase);

            if (ativo.Categoria.Equals("Feeder", StringComparison.OrdinalIgnoreCase))
                return Regex.IsMatch(id, @"^feeder_(hfo|lfo)_(consumo|acum_mes|final)$", RegexOptions.IgnoreCase);

            if (ativo.Categoria.Equals("Caldeira", StringComparison.OrdinalIgnoreCase))
                return id is "lfo_consumido_caldeira_kg" or "lfo_transferido_caldeira_kg";

            if (ativo.Categoria.Equals("LubOil", StringComparison.OrdinalIgnoreCase))
            {
                return ativo.Id.ToLowerInvariant() switch
                {
                    "lub_novo" => id is "lub_novo_final" or "lub_novo_inicial",
                    "lub_manut1" => id == "lub_manut1_percent",
                    "lub_manut2" => id == "lub_manut2_percent",
                    _ => false
                };
            }

            if (ativo.Categoria.Equals("Residuo", StringComparison.OrdinalIgnoreCase))
            {
                return ativo.Id.ToLowerInvariant() switch
                {
                    "borra" => id is "borra_final" or "borra_inicial",
                    "oleo_usado" => id is "oleo_usado_final" or "oleo_usado_inicial",
                    _ => false
                };
            }

            if (ativo.Categoria.Equals("Agua", StringComparison.OrdinalIgnoreCase))
                return id.EndsWith("_final", StringComparison.OrdinalIgnoreCase) || id.EndsWith("_inicial", StringComparison.OrdinalIgnoreCase);

            if (ativo.Categoria.Equals("Fluxometro", StringComparison.OrdinalIgnoreCase))
            {
                return ativo.Id.ToLowerInvariant() switch
                {
                    "flow_water_treat" => id is "osmose_consumo" or "osmose_acum_mes" or "osmose_final",
                    "flux_lo_novo" => id is "lub_novo_consumo" or "lub_novo_acum_mes" or "lub_novo_leitura_24",
                    _ => false
                };
            }

            if (ativo.Categoria.Equals("Especial", StringComparison.OrdinalIgnoreCase))
                return Regex.IsMatch(id, @"^(black_start|bomba_incendio)_(dia|mes|hrm)$", RegexOptions.IgnoreCase);

            var expectedIds = GetExpectedElementIdsForAtivo(ativo);
            if (expectedIds.Count > 0)
            {
                return expectedIds.Any(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase));
            }

            return true;
        }

        private static List<string> ConsolidarMetricasDeTanque(List<string> idsAtivo, string ativoId)
        {
            if (idsAtivo.Count == 0)
            {
                return idsAtivo;
            }

            var byKind = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in idsAtivo)
            {
                if (!TryGetTankMetricKind(id, out var kind))
                {
                    continue;
                }

                if (!byKind.TryGetValue(kind, out var bucket))
                {
                    bucket = new List<string>();
                    byKind[kind] = bucket;
                }

                bucket.Add(id);
            }

            string PickPreferred(string kind, List<string> candidates)
            {
                var canonical = kind switch
                {
                    "regua" => $"{ativoId}_regua",
                    "wois" => $"{ativoId}_wois",
                    "temperatura" => $"{ativoId}_temp",
                    "volume_sem_lastro" => $"{ativoId}_vol",
                    _ => string.Empty
                };

                if (!string.IsNullOrWhiteSpace(canonical))
                {
                    var exact = candidates.FirstOrDefault(x => string.Equals(x, canonical, StringComparison.OrdinalIgnoreCase));
                    if (!string.IsNullOrWhiteSpace(exact))
                    {
                        return exact;
                    }
                }

                return candidates
                    .OrderBy(x => x.EndsWith("_inicial", StringComparison.OrdinalIgnoreCase) ? 2 : 0)
                    .ThenBy(x => x.EndsWith("_final", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                    .ThenBy(x => x)
                    .First();
            }

            var orderedKinds = new[] { "regua", "wois", "temperatura", "volume_sem_lastro" };
            var result = new List<string>();
            foreach (var kind in orderedKinds)
            {
                if (byKind.TryGetValue(kind, out var candidates) && candidates.Count > 0)
                {
                    result.Add(PickPreferred(kind, candidates));
                }
            }

            return result
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static bool IsAllowedUgMetricElementId(string elementId)
        {
            if (string.IsNullOrWhiteSpace(elementId))
                return false;

            var id = elementId.Trim().ToLowerInvariant();
            if (!Regex.IsMatch(id, @"^ug\d{2}_", RegexOptions.IgnoreCase))
                return false;

            var allowedSuffixes = new[]
            {
                "_geracao",
                "_energia_dia_kwh",
                "_pot_media",
                "_acum_mes",
                "_partidas",
                "_tempo_op",
                "_tempo_op_acum",
                "_horimetro",
                "_comb_wois",
                "_comb_flux_media",
                "_comb_sfoc",
                "_comb_sfoc_acum",
                "_comb_flux_acum",
                "_carter_nivel",
                "_carter_var",
                "_carter_consumo",
                "_carter_relacao",
                "_carter_completado",
                "_carter_sloc",
                "_kwh_leitura",
                "_hmr_leitura",
                "_fluxometro_leitura",
                "_engine_starts_leitura",
                "_lavagem_turbina"
            };

            return allowedSuffixes.Any(s => id.EndsWith(s, StringComparison.OrdinalIgnoreCase));
        }

        private static bool TryGetTankMetricKind(string elementId, out string kind)
        {
            kind = string.Empty;
            if (string.IsNullOrWhiteSpace(elementId))
                return false;

            var id = elementId.Trim().ToLowerInvariant();
            var isTank = id.Contains("hfo_tq", StringComparison.OrdinalIgnoreCase)
                         || id.Contains("hfo_storage_tk", StringComparison.OrdinalIgnoreCase)
                         || id.Contains("hfo_buffer_tk", StringComparison.OrdinalIgnoreCase)
                         || id.Contains("hfo_day_tk", StringComparison.OrdinalIgnoreCase)
                         || id.Contains("lfo_tq", StringComparison.OrdinalIgnoreCase)
                         || id.Contains("lfo_storage_tk", StringComparison.OrdinalIgnoreCase)
                         || id.Contains("hfo_storage_tank", StringComparison.OrdinalIgnoreCase)
                         || id.Contains("hfo_buffer", StringComparison.OrdinalIgnoreCase)
                         || id.Contains("hfo_day", StringComparison.OrdinalIgnoreCase)
                         || id.Contains("lfo_storange_tank", StringComparison.OrdinalIgnoreCase)
                         || id.Contains("lfo_storage_tank", StringComparison.OrdinalIgnoreCase)
                         || id.Contains("lfo_storagetank", StringComparison.OrdinalIgnoreCase);

            if (!isTank)
                return false;

            var isRegua = id.EndsWith("_regua", StringComparison.OrdinalIgnoreCase)
                          || id.EndsWith("_regua_inicial", StringComparison.OrdinalIgnoreCase)
                          || id.EndsWith("_regua_final", StringComparison.OrdinalIgnoreCase)
                          || (id.Contains("level", StringComparison.OrdinalIgnoreCase) && id.Contains("(rule)", StringComparison.OrdinalIgnoreCase));

            if (isRegua)
            {
                kind = "regua";
                return true;
            }

            var isWois = id.EndsWith("_wois", StringComparison.OrdinalIgnoreCase)
                         || id.EndsWith("_wois_inicial", StringComparison.OrdinalIgnoreCase)
                         || id.EndsWith("_wois_final", StringComparison.OrdinalIgnoreCase)
                         || (id.Contains("level", StringComparison.OrdinalIgnoreCase) && !id.Contains("(rule)", StringComparison.OrdinalIgnoreCase));

            if (isWois)
            {
                kind = "wois";
                return true;
            }

            var isVolumeSemLastro = id.EndsWith("_vol", StringComparison.OrdinalIgnoreCase)
                                    || id.Contains("volume_sem_lastro", StringComparison.OrdinalIgnoreCase)
                                    || id.Contains("vol_sem_lastro", StringComparison.OrdinalIgnoreCase);

            if (isVolumeSemLastro)
            {
                kind = "volume_sem_lastro";
                return true;
            }

            var isTemperatura = id.EndsWith("_temp", StringComparison.OrdinalIgnoreCase)
                                || id.EndsWith("_temperatura_inicial_c", StringComparison.OrdinalIgnoreCase)
                                || id.EndsWith("_temperatura_final_c", StringComparison.OrdinalIgnoreCase)
                                || id.Contains("temperature", StringComparison.OrdinalIgnoreCase)
                                || id.Contains("temperatura", StringComparison.OrdinalIgnoreCase);

            if (isTemperatura)
            {
                kind = "temperatura";
                return true;
            }

            return false;
        }

        private static bool RegistroPertenceAoAtivo(HistoricoUnificado registro, AtivoDef ativo)
        {
            if (string.IsNullOrWhiteSpace(registro.EquipamentoId)) return false;

            var elementId = registro.EquipamentoId.ToLowerInvariant();
            foreach (var token in ativo.MatchTokens)
            {
                if (string.IsNullOrWhiteSpace(token)) continue;
                if (elementId.Contains(token.ToLowerInvariant(), StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static List<string> GetExpectedElementIdsForAtivo(AtivoDef ativo)
        {
            if (ativo.Categoria.Equals("UG", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string>
                {
                    $"{ativo.Id}_geracao",
                    $"{ativo.Id}_pot_media",
                    $"{ativo.Id}_acum_mes",
                    $"{ativo.Id}_partidas",
                    $"{ativo.Id}_tempo_op",
                    $"{ativo.Id}_tempo_op_acum",
                    $"{ativo.Id}_horimetro",
                    $"{ativo.Id}_comb_wois",
                    $"{ativo.Id}_comb_flux_media",
                    $"{ativo.Id}_comb_flux_acum",
                    $"{ativo.Id}_comb_sfoc",
                    $"{ativo.Id}_comb_sfoc_acum",
                    $"{ativo.Id}_carter_nivel",
                    $"{ativo.Id}_carter_var",
                    $"{ativo.Id}_carter_consumo",
                    $"{ativo.Id}_carter_relacao",
                    $"{ativo.Id}_carter_completado",
                    $"{ativo.Id}_carter_sloc",
                    $"{ativo.Id}_kwh_leitura",
                    $"{ativo.Id}_hmr_leitura",
                    $"{ativo.Id}_fluxometro_leitura",
                    $"{ativo.Id}_engine_starts_leitura",
                    $"{ativo.Id}_lavagem_turbina"
                };
            }

            if (ativo.Categoria.Equals("Tanque", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string>
                {
                    $"{ativo.Id}_regua",
                    $"{ativo.Id}_wois",
                    $"{ativo.Id}_temp",
                    $"{ativo.Id}_vol"
                };
            }

            if (ativo.Categoria.Equals("Caldeira", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string>
                {
                    "lfo_consumido_caldeira_kg",
                    "lfo_transferido_caldeira_kg"
                };
            }

            if (ativo.Categoria.Equals("Separadora", StringComparison.OrdinalIgnoreCase))
            {
                var idxMatch = Regex.Match(ativo.Id, @"(?<num>\d{2})$", RegexOptions.IgnoreCase);
                if (idxMatch.Success)
                {
                    var idx = idxMatch.Groups["num"].Value;
                    return new List<string>
                    {
                        $"sep{idx}_dia",
                        $"sep{idx}_mes",
                        $"sep{idx}_horim"
                    };
                }
                return new List<string>();
            }

            if (ativo.Categoria.Equals("Compressor", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string>
                {
                    $"{ativo.Id}_dia",
                    $"{ativo.Id}_mes",
                    $"{ativo.Id}_hrm"
                };
            }

            if (ativo.Categoria.Equals("Feeder", StringComparison.OrdinalIgnoreCase))
            {
                if (ativo.Id.Equals("feeder_hfo", StringComparison.OrdinalIgnoreCase))
                {
                    return new List<string> { "feeder_hfo_consumo", "feeder_hfo_acum_mes", "feeder_hfo_final" };
                }

                if (ativo.Id.Equals("feeder_lfo", StringComparison.OrdinalIgnoreCase))
                {
                    return new List<string> { "feeder_lfo_consumo", "feeder_lfo_acum_mes", "feeder_lfo_final" };
                }

                return new List<string>();
            }

            if (ativo.Categoria.Equals("LubOil", StringComparison.OrdinalIgnoreCase))
            {
                return ativo.Id.ToLowerInvariant() switch
                {
                    "lub_novo" => new List<string> { "lub_novo_final", "lub_novo_inicial" },
                    "lub_manut1" => new List<string> { "lub_manut1_percent" },
                    "lub_manut2" => new List<string> { "lub_manut2_percent" },
                    _ => new List<string>()
                };
            }

            if (ativo.Categoria.Equals("Residuo", StringComparison.OrdinalIgnoreCase))
            {
                return ativo.Id.ToLowerInvariant() switch
                {
                    "borra" => new List<string> { "borra_final", "borra_inicial" },
                    "oleo_usado" => new List<string> { "oleo_usado_final", "oleo_usado_inicial" },
                    _ => new List<string>()
                };
            }

            if (ativo.Categoria.Equals("Especial", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string>
                {
                    $"{ativo.Id}_dia",
                    $"{ativo.Id}_mes",
                    $"{ativo.Id}_hrm"
                };
            }

            if (ativo.Categoria.Equals("Agua", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string>
                {
                    $"{ativo.Id}_final",
                    $"{ativo.Id}_inicial"
                };
            }

            if (ativo.Categoria.Equals("Fluxometro", StringComparison.OrdinalIgnoreCase))
            {
                return ativo.Id.ToLowerInvariant() switch
                {
                    "flow_water_treat" => new List<string> { "osmose_consumo", "osmose_acum_mes", "osmose_final" },
                    "flux_lo_novo" => new List<string> { "lub_novo_consumo", "lub_novo_acum_mes", "lub_novo_leitura_24" },
                    _ => new List<string>()
                };
            }

            if (ativo.Categoria.Equals("Recebimento", StringComparison.OrdinalIgnoreCase))
            {
                return ativo.Id.ToLowerInvariant() switch
                {
                    "paa_901_hfo" => new List<string> { "paa_901_hfo_rec", "paa_901_hfo_acum" },
                    "paa_902_hfo" => new List<string> { "paa_902_hfo_rec", "paa_902_hfo_acum" },
                    "paa_903_hfo" => new List<string> { "paa_903_hfo_rec", "paa_903_hfo_acum" },
                    "paa_904_hfo" => new List<string> { "paa_904_hfo_rec", "paa_904_hfo_acum" },
                    "paa_904_lfo" => new List<string> { "paa_904_lfo_rec", "paa_904_lfo_acum" },
                    "rrc_hfo" => new List<string> { "hfo_recebido_dia_kg", "kg_notafiscal", "hfo_caminhoes_qtd", "hfo_caminhoes_qtd_mes" },
                    "rrc_lfo" => new List<string> { "kg_notafiscal_lfo", "lfo_caminhoes_qtd", "lfo_caminhoes_qtd_mes", "paa_904_lfo_rec", "paa_904_lfo_acum" },
                    "rrc_lo" => new List<string> { "lo_recebido_dia_kg", "lo_recebido_dia_kg_nf", "lo_caminhoes_qtd", "lo_caminhoes_qtd_mes" },
                    _ => new List<string>()
                };
            }

            if (ativo.Categoria.Equals("Medidor", StringComparison.OrdinalIgnoreCase))
            {
                var id = ativo.Id.ToLowerInvariant();
                return id switch
                {
                    "baa_901" => new List<string> { "baa901_consumo" },
                    "baa_902" => new List<string> { "baa902_consumo" },
                    "baa_903" => new List<string> { "baa903_consumo" },
                    "baa_904" => new List<string> { "baa904_consumo" },

                    "bao_901" => new List<string> { "bao901_energia_dia_kwh", "bao901_acum_mes_mwh" },
                    "bao_902" => new List<string> { "bao902_energia_dia_kwh", "bao902_acum_mes_mwh" },
                    "bao_903" => new List<string> { "bao903_energia_dia_kwh", "bao903_acum_mes_mwh" },
                    "bao_904" => new List<string> { "bao904_energia_dia_kwh", "bao904_acum_mes_mwh" },

                    "bae_901" => new List<string> { "bae901_consumo_mwh", "bae901_pot_media_mw", "bae901_acum_mes_mwh" },
                    "aee_911" => new List<string> { "aee911_energia_dia_kwh", "aee911_acum_mes_mwh" },
                    "aee_912" => new List<string> { "aee912_energia_dia_kwh", "aee912_acum_mes_mwh", "aeb901_energia_dia_kwh", "aeb901_acum_mes_mwh" },
                    "aee_913" => new List<string> { "aee913_energia_dia_kwh", "aee913_acum_mes_mwh" },
                    _ => new List<string>()
                };
            }

            return new List<string>();
        }

        private static bool IsExcludedFixedMetric(string? elementId)
        {
            if (string.IsNullOrWhiteSpace(elementId))
                return false;

            var id = elementId.Trim().ToLowerInvariant();
            return id.Contains("lastro", StringComparison.OrdinalIgnoreCase)
                   || id.Contains("transferido_incendio", StringComparison.OrdinalIgnoreCase);
        }

        private (object? valor, bool isString) ExtrairValorCruzado(List<HistoricoUnificado> regs, AtivoDef ativo, MetricaDef metrica)
        {
            // O padrão macro do RDO Corp é 'ug01_geracao'
            string elementIdAlvo = $"{ativo.Id}{metrica.Suffix}".ToLower();

            // 1. TENTA NA TABELA RDO_METRICAS (Dados consolidados já pré-calculados)
            var metricaMatch = regs.FirstOrDefault(r => r.TipoHistorico == "RDO_METRICAS" && 
                                                        r.EquipamentoId?.ToLower() == elementIdAlvo);
            
            if (metricaMatch != null)
            {
                if (metrica.IsText) return (metricaMatch.Observacoes, true);
                if (metricaMatch.LeituraFinal.HasValue) return ((double)metricaMatch.LeituraFinal.Value, false);
            }

            // 2. TENTA FALBACK EM MIDNIGHT TAGS EXATAS (Para medidores como BAA_901_ACTIVE...)
            if (ativo.Categoria == "Medidor" && metrica.Suffix == "_leitura")
            {
                var medidorBruto = regs.FirstOrDefault(r => r.TipoHistorico == "MIDNIGHT_TAGS" &&
                                                            r.EquipamentoId != null &&
                                                            r.EquipamentoId.StartsWith(ativo.Id.ToUpper(), StringComparison.OrdinalIgnoreCase) &&
                                                            r.EquipamentoId.Contains("ENERGY", StringComparison.OrdinalIgnoreCase));
                
                if (medidorBruto != null && medidorBruto.LeituraFinal.HasValue)
                    return ((double)medidorBruto.LeituraFinal.Value, false);
            }

            return (null, false);
        }

        private void RenderizarTabela()
        {
            var (principal, cruzada) = SepararMatrizPrincipalECruzada(_matrizDados);

            ConfigurarDataGrid(MatrizGrid, principal, _columnHeaderMap);
            MatrizGrid.ItemsSource = principal.DefaultView;

            bool hasCross = cruzada.Columns.Count > 1;
            CrossTableBorder.Visibility = hasCross ? Visibility.Visible : Visibility.Collapsed;
            ComparisonCrossColumn.Width = hasCross ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            ComparisonPrimaryColumn.Width = hasCross ? new GridLength(1, GridUnitType.Star) : new GridLength(1, GridUnitType.Star);

            if (hasCross)
            {
                ConfigurarDataGrid(MatrizGridCross, cruzada, _columnHeaderMap);
                MatrizGridCross.ItemsSource = cruzada.DefaultView;
            }
            else
            {
                MatrizGridCross.Columns.Clear();
                MatrizGridCross.ItemsSource = null;
            }
        }

        private static (DataTable Principal, DataTable Cruzada) SepararMatrizPrincipalECruzada(DataTable origem)
        {
            var principal = new DataTable();
            var cruzada = new DataTable();

            principal.Columns.Add(new DataColumn("Data", typeof(string)));
            cruzada.Columns.Add(new DataColumn("Data", typeof(string)));

            foreach (DataColumn col in origem.Columns)
            {
                if (col.ColumnName == "Data") continue;

                var target = col.ColumnName.StartsWith("cross_", StringComparison.OrdinalIgnoreCase) ? cruzada : principal;
                var newCol = new DataColumn(col.ColumnName, col.DataType) { Caption = col.Caption };
                target.Columns.Add(newCol);
            }

            foreach (DataRow row in origem.Rows)
            {
                var pRow = principal.NewRow();
                var cRow = cruzada.NewRow();

                pRow["Data"] = row["Data"];
                cRow["Data"] = row["Data"];

                foreach (DataColumn col in principal.Columns)
                {
                    if (col.ColumnName == "Data") continue;
                    pRow[col.ColumnName] = row[col.ColumnName];
                }

                foreach (DataColumn col in cruzada.Columns)
                {
                    if (col.ColumnName == "Data") continue;
                    cRow[col.ColumnName] = row[col.ColumnName];
                }

                principal.Rows.Add(pRow);
                if (cruzada.Columns.Count > 1)
                {
                    cruzada.Rows.Add(cRow);
                }
            }

            return (principal, cruzada);
        }

        private static void ConfigurarDataGrid(DataGrid grid, DataTable tabela, IReadOnlyDictionary<string, (string Short, string Long)>? headerMap = null)
        {
            grid.Columns.Clear();
            grid.CanUserSortColumns = false;

            var assetColorMap = new Dictionary<string, (Brush CellBg, Brush HeaderBg, Brush TextColor, Brush BorderColor)>(StringComparer.OrdinalIgnoreCase);
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "Data",
                Binding = new Binding("Data"),
                FontWeight = System.Windows.FontWeights.Bold,
                IsReadOnly = true,
                CanUserSort = false,
                Width = new DataGridLength(120)
            });

            foreach (DataColumn dc in tabela.Columns)
            {
                if (dc.ColumnName == "Data") continue;

                var binding = new Binding($"[{dc.ColumnName}]");
                if (dc.DataType == typeof(double)) binding.StringFormat = "N2";
                binding.TargetNullValue = "—";

                object header = dc.Caption ?? dc.ColumnName;
                if (headerMap != null && headerMap.TryGetValue(dc.ColumnName, out var labels))
                {
                    header = labels.Long;
                }

                var column = new DataGridTextColumn
                {
                    Header = header,
                    Binding = binding,
                    IsReadOnly = true,
                    CanUserSort = false,
                    Width = new DataGridLength(1, DataGridLengthUnitType.Auto)
                };

                var headerText = header?.ToString() ?? dc.Caption ?? dc.ColumnName;
                var assetKey = TryExtractAssetFromHeader(headerText);
                if (!string.IsNullOrWhiteSpace(assetKey))
                {
                    if (!assetColorMap.TryGetValue(assetKey, out var brushes))
                    {
                        var paletteColor = MatrixAssetSoftPalette[assetColorMap.Count % MatrixAssetSoftPalette.Length];
                        var cellBg = new SolidColorBrush(BlendWithWhite(paletteColor, 0.84));
                        var headerBg = new SolidColorBrush(BlendWithWhite(paletteColor, 0.62));
                        var textColor = new SolidColorBrush(GetContrastTextColor(headerBg.Color));
                        var border = new SolidColorBrush(BlendWithWhite(paletteColor, 0.45));

                        cellBg.Freeze();
                        headerBg.Freeze();
                        textColor.Freeze();
                        border.Freeze();

                        brushes = (cellBg, headerBg, textColor, border);
                        assetColorMap[assetKey] = brushes;
                    }

                    var cellStyle = new Style(typeof(DataGridCell));
                    cellStyle.Setters.Add(new Setter(Control.BackgroundProperty, brushes.CellBg));
                    cellStyle.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.Black));
                    cellStyle.Setters.Add(new Setter(Control.BorderBrushProperty, brushes.BorderColor));
                    cellStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0.5)));
                    column.CellStyle = cellStyle;

                    var headerStyle = new Style(typeof(DataGridColumnHeader));
                    headerStyle.Setters.Add(new Setter(Control.BackgroundProperty, brushes.HeaderBg));
                    headerStyle.Setters.Add(new Setter(Control.ForegroundProperty, brushes.TextColor));
                    headerStyle.Setters.Add(new Setter(Control.BorderBrushProperty, brushes.BorderColor));
                    headerStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0.5)));
                    headerStyle.Setters.Add(new Setter(Control.FontWeightProperty, System.Windows.FontWeights.SemiBold));
                    headerStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 2, 6, 2)));
                    column.HeaderStyle = headerStyle;
                }

                grid.Columns.Add(column);
            }
        }

        private static string? TryExtractAssetFromHeader(string? headerText)
        {
            if (string.IsNullOrWhiteSpace(headerText))
            {
                return null;
            }

            var idx = headerText.IndexOf(" - ", StringComparison.Ordinal);
            if (idx <= 0)
            {
                return null;
            }

            var asset = headerText.Substring(0, idx).Trim();
            return string.IsNullOrWhiteSpace(asset) ? null : asset;
        }

        private static Color BlendWithWhite(Color baseColor, double whiteRatio)
        {
            var ratio = Math.Max(0d, Math.Min(1d, whiteRatio));
            byte Mix(byte channel) => (byte)Math.Round(channel * (1d - ratio) + 255d * ratio);

            return Color.FromRgb(Mix(baseColor.R), Mix(baseColor.G), Mix(baseColor.B));
        }

        private static Color GetContrastTextColor(Color background)
        {
            var luminance = (0.2126 * background.R + 0.7152 * background.G + 0.0722 * background.B) / 255d;
            return luminance >= 0.62 ? Color.FromRgb(17, 24, 39) : Colors.White;
        }

        private readonly record struct FriendlyMetricLabel(string LongLabel, string ShortLabel);

        private static FriendlyMetricLabel GetFriendlyMetricLabel(string elementId, string unidade)
        {
            if (string.IsNullOrWhiteSpace(elementId))
            {
                return AppendUnit(new FriendlyMetricLabel("Métrica", "Métrica"), unidade);
            }

            var lower = elementId.ToLowerInvariant();
            var normalizedUnit = NormalizeFriendlyUnit(lower, unidade);

            if (TryGetTankMetricKind(lower, out var tankKind))
            {
                var tankLabel = tankKind switch
                {
                    "regua" => new FriendlyMetricLabel("Volume RÉGUA", "Volume RÉGUA"),
                    "wois" => new FriendlyMetricLabel("Volume WOIS", "Volume WOIS"),
                    "temperatura" => new FriendlyMetricLabel("Temperatura", "Temperatura"),
                    "volume_sem_lastro" => new FriendlyMetricLabel("Vol. Sem Lastro", "Vol. Sem Lastro"),
                    _ => new FriendlyMetricLabel("Métrica Tanque", "Métrica Tanque")
                };

                return AppendUnit(tankLabel, normalizedUnit);
            }

            var specific = new Dictionary<string, FriendlyMetricLabel>(StringComparer.OrdinalIgnoreCase)
            {
                ["hfo_tq1_regua"] = new FriendlyMetricLabel("Régua Final", "Régua Final"),
                ["hfo_tq2_regua"] = new FriendlyMetricLabel("Régua Final", "Régua Final"),
                ["hfo_tq1_regua_inicial"] = new FriendlyMetricLabel("Régua Inicial", "Régua Inicial"),
                ["hfo_tq2_regua_inicial"] = new FriendlyMetricLabel("Régua Inicial", "Régua Inicial"),
                ["hfo_tq_int_regua_final"] = new FriendlyMetricLabel("Régua Final", "Régua Final"),
                ["hfo_tq_int_regua_inicial"] = new FriendlyMetricLabel("Régua Inicial", "Régua Inicial"),
                ["hfo_tq_dia_regua_final"] = new FriendlyMetricLabel("Régua Final", "Régua Final"),
                ["hfo_tq_dia_regua_inicial"] = new FriendlyMetricLabel("Régua Inicial", "Régua Inicial"),
                ["lfo_tq_regua_final"] = new FriendlyMetricLabel("Régua Final", "Régua Final"),
                ["lfo_tq_regua_inicial"] = new FriendlyMetricLabel("Régua Inicial", "Régua Inicial"),
                ["hfo_storage_tk_1_regua"] = new FriendlyMetricLabel("Régua Final", "Régua Final"),
                ["hfo_storage_tk_2_regua"] = new FriendlyMetricLabel("Régua Final", "Régua Final"),
                ["hfo_storage_tk_1_regua_inicial"] = new FriendlyMetricLabel("Régua Inicial", "Régua Inicial"),
                ["hfo_storage_tk_2_regua_inicial"] = new FriendlyMetricLabel("Régua Inicial", "Régua Inicial"),
                ["hfo_buffer_tk_regua_final"] = new FriendlyMetricLabel("Régua Final", "Régua Final"),
                ["hfo_buffer_tk_regua_inicial"] = new FriendlyMetricLabel("Régua Inicial", "Régua Inicial"),
                ["hfo_day_tk_regua_final"] = new FriendlyMetricLabel("Régua Final", "Régua Final"),
                ["hfo_day_tk_regua_inicial"] = new FriendlyMetricLabel("Régua Inicial", "Régua Inicial"),
                ["lfo_storage_tk_regua_final"] = new FriendlyMetricLabel("Régua Final", "Régua Final"),
                ["lfo_storage_tk_regua_inicial"] = new FriendlyMetricLabel("Régua Inicial", "Régua Inicial"),
                ["hfo_storage_tk_1_temp"] = new FriendlyMetricLabel("Temperatura", "Temperatura"),
                ["hfo_storage_tk_2_temp"] = new FriendlyMetricLabel("Temperatura", "Temperatura"),
                ["hfo_day_tk_temp"] = new FriendlyMetricLabel("Temperatura", "Temperatura"),
                ["hfo_buffer_tk_temp"] = new FriendlyMetricLabel("Temperatura", "Temperatura"),
                ["lfo_storage_tk_temp"] = new FriendlyMetricLabel("Temperatura", "Temperatura"),
                ["hfo_tq1_temp"] = new FriendlyMetricLabel("Temperatura", "Temperatura"),
                ["hfo_tq2_temp"] = new FriendlyMetricLabel("Temperatura", "Temperatura"),
                ["hfo_tq_dia_temp"] = new FriendlyMetricLabel("Temperatura", "Temperatura"),
                ["hfo_tq_int_temp"] = new FriendlyMetricLabel("Temperatura", "Temperatura"),
                ["lfo_tq_temp"] = new FriendlyMetricLabel("Temperatura", "Temperatura"),
                ["feeder_hfo_consumo"] = new FriendlyMetricLabel("Consumo Dia", "Consumo Dia"),
                ["feeder_hfo_acum_mes"] = new FriendlyMetricLabel("Consumo Acumul. mês", "Consumo mês"),
                ["feeder_hfo_final"] = new FriendlyMetricLabel("Fluxômetro total", "Flux total"),
                ["feeder_lfo_consumo"] = new FriendlyMetricLabel("Consumo Dia", "Consumo Dia"),
                ["feeder_lfo_acum_mes"] = new FriendlyMetricLabel("Consumo Acumul. mês", "Consumo mês"),
                ["feeder_lfo_final"] = new FriendlyMetricLabel("Fluxômetro total", "Flux total"),
                ["lfo_consumido_caldeira_kg"] = new FriendlyMetricLabel("LFO Cons.", "LFO Cons."),
                ["lfo_transferido_caldeira_kg"] = new FriendlyMetricLabel("LFO Transf.", "LFO Transf."),
                ["black_start"] = new FriendlyMetricLabel("Horas Black Start", "Hrs Black Start"),
                ["bomba_incendio"] = new FriendlyMetricLabel("Horas Bomba Incêndio", "Hrs Bomb. Inc."),
                ["osmose_consumo"] = new FriendlyMetricLabel("CONSUMO m³ dia", "Consumo dia"),
                ["osmose_acum_mes"] = new FriendlyMetricLabel("Consumo Acumul. mês m³", "Consumo mês"),
                ["osmose_final"] = new FriendlyMetricLabel("Fluxometro total", "Flux total"),
                ["lub_novo_consumo"] = new FriendlyMetricLabel("CONSUMO m³ dia", "Consumo dia"),
                ["lub_novo_acum_mes"] = new FriendlyMetricLabel("Consumo Acumul. mês m³", "Consumo mês"),
                ["lub_novo_leitura_24"] = new FriendlyMetricLabel("Fluxometro total", "Flux total"),
                ["paa_901_hfo_rec"] = new FriendlyMetricLabel("RECEBIDO DIA KG", "Rec. dia"),
                ["paa_902_hfo_rec"] = new FriendlyMetricLabel("RECEBIDO DIA KG", "Rec. dia"),
                ["paa_903_hfo_rec"] = new FriendlyMetricLabel("RECEBIDO DIA KG", "Rec. dia"),
                ["paa_904_hfo_rec"] = new FriendlyMetricLabel("RECEBIDO DIA KG", "Rec. dia"),
                ["paa_904_lfo_rec"] = new FriendlyMetricLabel("RECEBIDO DIA KG", "Rec. dia"),
                ["kg_notafiscal"] = new FriendlyMetricLabel("RECEBIDO DIA KG - NOTA FISCAL", "Rec. NF"),
                ["kg_notafiscal_lfo"] = new FriendlyMetricLabel("RECEBIDO DIA KG - NOTA FISCAL", "Rec. NF"),
                ["hfo_caminhoes_qtd"] = new FriendlyMetricLabel("QUANTIDADE DE CAMINHÕES DIA", "Caminhões dia"),
                ["hfo_caminhoes_qtd_mes"] = new FriendlyMetricLabel("QUANTIDADE DE CAMINHÕES MENSAL", "Caminhões mês"),
                ["lfo_caminhoes_qtd"] = new FriendlyMetricLabel("QUANTIDADE DE CAMINHÕES DIA", "Caminhões dia"),
                ["lfo_caminhoes_qtd_mes"] = new FriendlyMetricLabel("QUANTIDADE DE CAMINHÕES MENSAL", "Caminhões mês"),
                ["lo_caminhoes_qtd"] = new FriendlyMetricLabel("QUANTIDADE DE CAMINHÕES DIA", "Caminhões dia"),
                ["lo_caminhoes_qtd_mes"] = new FriendlyMetricLabel("QUANTIDADE DE CAMINHÕES MENSAL", "Caminhões mês"),
                ["borra_caminhoes_desc_qtd"] = new FriendlyMetricLabel("QUANTIDADE DE CAMINHÕES DESC.", "Caminhões desc."),
                ["borra_desc_dia_vol"] = new FriendlyMetricLabel("VOLUME DESCARREGADO", "Volume desc."),
                ["borra_volume_kg"] = new FriendlyMetricLabel("KG DESCARREGADO", "KG desc."),
                ["borra_caminhoes_qtd_dia"] = new FriendlyMetricLabel("TOTAL DESCARREGADO MENSAL", "Total mensal"),
                ["borra_caminhoes_qtd_mes"] = new FriendlyMetricLabel("QTD. CAMINHÕES DESCARREGADOS MENSAL", "Caminhões mês"),
                ["lub_manut1_percent"] = new FriendlyMetricLabel("Volume %", "Volume %"),
                ["lub_manut2_percent"] = new FriendlyMetricLabel("Volume %", "Volume %"),
                ["ug01_comb_wois"] = new FriendlyMetricLabel("Consumo Comb, WOIS", "Cons. WOIS"),
                ["ug02_comb_wois"] = new FriendlyMetricLabel("Consumo Comb, WOIS", "Cons. WOIS"),
                ["ug01_comb_flux_media"] = new FriendlyMetricLabel("Consumo Medio Comb.", "Cons. Medio"),
                ["ug02_comb_flux_media"] = new FriendlyMetricLabel("Consumo Medio Comb.", "Cons. Medio"),
                ["temp_med_op"] = new FriendlyMetricLabel("Temp. Med. Op.", "Temp. Med. Op."),
                ["temperatura_inicial_c"] = new FriendlyMetricLabel("Temp. Inicial", "Temp. Inicial"),
                ["temperatura_final_c"] = new FriendlyMetricLabel("Temp. Final", "Temp. Final")
            };

            if (specific.TryGetValue(lower, out var exactName))
            {
                return AppendUnit(exactName, normalizedUnit);
            }

            var tankMetricMatch = Regex.Match(lower, @"^(hfo_tq1|hfo_tq2|hfo_tq_int|hfo_tq_dia|hfo_storage_tk_1|hfo_storage_tk_2|hfo_buffer_tk|hfo_day_tk|lfo_tq|lfo_storage_tk|total_hfo|total_lfo)_(?<metric>.+)$", RegexOptions.IgnoreCase);
            if (tankMetricMatch.Success)
            {
                var metric = tankMetricMatch.Groups["metric"].Value.ToLowerInvariant();
                var tankLabel = metric switch
                {
                    "regua" or "regua_final" => new FriendlyMetricLabel("Volume Régua", "Volume Régua"),
                    "regua_inicial" => new FriendlyMetricLabel("Volume Régua", "Volume Régua"),
                    "wois" or "wois_final" => new FriendlyMetricLabel("Volume WOIS", "Volume WOIS"),
                    "wois_inicial" => new FriendlyMetricLabel("Volume WOIS", "Volume WOIS"),
                    "temp" => new FriendlyMetricLabel("Temperatura", "Temperatura"),
                    "vol" => new FriendlyMetricLabel("Volume Sem lastro", "Volume Sem lastro"),
                    "total" => new FriendlyMetricLabel("Leitura Final", "Leit. Final"),
                    "inicial" => new FriendlyMetricLabel("Leitura Inicial", "Leit. Inicial"),
                    "autonomia" or "autonomia_d" => new FriendlyMetricLabel("Autonomia", "Auton."),
                    _ => new FriendlyMetricLabel(FriendlyFromToken(metric), FriendlyFromToken(metric))
                };

                return AppendUnit(tankLabel, normalizedUnit);
            }

            if (TryGetTankMetricKind(lower, out var tankMetricKindLabel))
            {
                var tankLabel = tankMetricKindLabel switch
                {
                    "regua" => new FriendlyMetricLabel("Volume RÉGUA", "Volume RÉGUA"),
                    "wois" => new FriendlyMetricLabel("Volume WOIS", "Volume WOIS"),
                    "temperatura" => new FriendlyMetricLabel("TEMPERATURA", "TEMPERATURA"),
                    "volume_sem_lastro" => new FriendlyMetricLabel("Volume Sem lastro", "Volume Sem lastro"),
                    _ => new FriendlyMetricLabel("Métrica", "Métrica")
                };

                return AppendUnit(tankLabel, normalizedUnit);
            }

            if (lower.Contains("_regua", StringComparison.OrdinalIgnoreCase))
            {
                var isInicial = lower.Contains("inicial", StringComparison.OrdinalIgnoreCase);
                return AppendUnit(new FriendlyMetricLabel(isInicial ? "Régua Inicial" : "Régua Final", isInicial ? "Régua Inicial" : "Régua Final"), normalizedUnit);
            }

            if (lower.Contains("wois", StringComparison.OrdinalIgnoreCase))
            {
                var isInicial = lower.Contains("inicial", StringComparison.OrdinalIgnoreCase);
                return AppendUnit(new FriendlyMetricLabel(isInicial ? "WOIS Inicial" : "WOIS Final", isInicial ? "WOIS Inicial" : "WOIS Final"), normalizedUnit);
            }

            var hasStandaloneTempToken = Regex.IsMatch(lower, @"(^|_)temp($|_)", RegexOptions.IgnoreCase);
            var isUgMetric = lower.StartsWith("ug", StringComparison.OrdinalIgnoreCase);
            if (!isUgMetric &&
                (lower.Contains("temperatura", StringComparison.OrdinalIgnoreCase) ||
                 hasStandaloneTempToken ||
                 lower.StartsWith("temp_", StringComparison.OrdinalIgnoreCase)))
            {
                var tempLabel = lower.Contains("inicial", StringComparison.OrdinalIgnoreCase)
                    ? new FriendlyMetricLabel("Temp. Inicial", "Temp. Inicial")
                    : lower.Contains("final", StringComparison.OrdinalIgnoreCase)
                        ? new FriendlyMetricLabel("Temp. Final", "Temp. Final")
                        : new FriendlyMetricLabel("Temperatura", "Temperatura");

                return AppendUnit(tempLabel, normalizedUnit);
            }

            var ugMatch = Regex.Match(lower, @"^ug(?<num>\d{2})_(?<metric>.+)$", RegexOptions.IgnoreCase);
            if (ugMatch.Success)
            {
                var metricToken = ugMatch.Groups["metric"].Value;
                var labels = MetricLabelsFromToken(metricToken);
                return AppendUnit(labels, normalizedUnit);
            }

            var baaMatch = Regex.Match(lower, @"^baa\d{3}_(?<metric>.+)$", RegexOptions.IgnoreCase);
            if (baaMatch.Success)
            {
                var metric = baaMatch.Groups["metric"].Value.Trim().ToLowerInvariant();
                var labels = metric switch
                {
                    "acum_mes" => new FriendlyMetricLabel("Energia Cons. Mês", "Energia Cons. Mês"),
                    "consumo" => new FriendlyMetricLabel("Energia Cons.", "Energia Cons."),
                    "pot_media" => new FriendlyMetricLabel("Pot. Méd.", "Pot. Méd."),
                    "medidor" => new FriendlyMetricLabel("Leitura Medidor", "Leit. Medidor"),
                    _ => MetricLabelsFromToken(metric)
                };
                return AppendUnit(labels, normalizedUnit);
            }

            var baoAeeMatch = Regex.Match(lower, @"^(bao|aee|aeb)\d{3}_(?<metric>.+)$", RegexOptions.IgnoreCase);
            if (baoAeeMatch.Success)
            {
                var metric = baoAeeMatch.Groups["metric"].Value.Trim().ToLowerInvariant();
                var labels = metric switch
                {
                    "energia_dia_kwh" => new FriendlyMetricLabel("Energia Cons. (MWh)", "Energia Cons."),
                    "acum_mes_mwh" => new FriendlyMetricLabel("Energia Cons. Mês (MWh)", "Energia Cons. Mês"),
                    "pot_media_mw" => new FriendlyMetricLabel("Pot. Méd. (MW)", "Pot. Méd."),
                    _ => MetricLabelsFromToken(metric)
                };
                return AppendUnit(labels, normalizedUnit);
            }

            var baeMatch = Regex.Match(lower, @"^bae\d{3}_(?<metric>.+)$", RegexOptions.IgnoreCase);
            if (baeMatch.Success)
            {
                var metric = baeMatch.Groups["metric"].Value.Trim().ToLowerInvariant();
                var labels = metric switch
                {
                    "consumo" or "consumo_mwh" or "energia_dia_kwh" => new FriendlyMetricLabel("Energia Cons. (MWh)", "Energia Cons."),
                    "pot_media_mw" => new FriendlyMetricLabel("Pot. Méd. (MW)", "Pot. Méd."),
                    "acum_mes_mwh" => new FriendlyMetricLabel("Energia Cons. Mês (MWh)", "Energia Cons. Mês"),
                    _ => MetricLabelsFromToken(metric)
                };
                return AppendUnit(labels, normalizedUnit);
            }

            var separadorMatch = Regex.Match(lower, @"^sep\d{2}_(?<metric>dia|mes|horim)$", RegexOptions.IgnoreCase);
            if (separadorMatch.Success)
            {
                var metric = separadorMatch.Groups["metric"].Value.ToLowerInvariant();
                var labels = metric switch
                {
                    "dia" => new FriendlyMetricLabel("Horas Op. dia", "Horas dia"),
                    "mes" => new FriendlyMetricLabel("Horas Op. Mês", "Horas mês"),
                    "horim" => new FriendlyMetricLabel("Horímetro", "Horímetro"),
                    _ => new FriendlyMetricLabel(FriendlyFromToken(metric), FriendlyFromToken(metric))
                };
                return AppendUnit(labels, normalizedUnit);
            }

            var compressorMatch = Regex.Match(lower, @"^(tsa_\d{3}_d\d{2}|tca_\d{3}|black_start|bomba_incendio)_(?<metric>dia|mes|hrm)$", RegexOptions.IgnoreCase);
            if (compressorMatch.Success)
            {
                var metric = compressorMatch.Groups["metric"].Value.ToLowerInvariant();
                var labels = metric switch
                {
                    "dia" => new FriendlyMetricLabel("Horas Op. dia", "Horas dia"),
                    "mes" => new FriendlyMetricLabel("Horas Op. Mês", "Horas mês"),
                    "hrm" => new FriendlyMetricLabel("Horímetro", "Horímetro"),
                    _ => new FriendlyMetricLabel(FriendlyFromToken(metric), FriendlyFromToken(metric))
                };
                return AppendUnit(labels, normalizedUnit);
            }

            var generic = FriendlyFromToken(elementId);
            return AppendUnit(new FriendlyMetricLabel(generic, generic), normalizedUnit);
        }

        private static string NormalizeFriendlyUnit(string elementIdLower, string unidade)
        {
            if (string.IsNullOrWhiteSpace(unidade))
                return unidade;

            var unit = unidade.Trim();
            bool isTankMetric = elementIdLower.StartsWith("hfo_tq", StringComparison.OrdinalIgnoreCase)
                                || elementIdLower.StartsWith("hfo_storage_tk", StringComparison.OrdinalIgnoreCase)
                                || elementIdLower.StartsWith("hfo_buffer_tk", StringComparison.OrdinalIgnoreCase)
                                || elementIdLower.StartsWith("hfo_day_tk", StringComparison.OrdinalIgnoreCase)
                                || elementIdLower.StartsWith("lfo_tq", StringComparison.OrdinalIgnoreCase)
                                || elementIdLower.StartsWith("lfo_storage_tk", StringComparison.OrdinalIgnoreCase)
                                || elementIdLower.StartsWith("total_hfo", StringComparison.OrdinalIgnoreCase)
                                || elementIdLower.StartsWith("total_lfo", StringComparison.OrdinalIgnoreCase);

            if (isTankMetric && (unit.Equals("L", StringComparison.OrdinalIgnoreCase) || unit.Equals("litros", StringComparison.OrdinalIgnoreCase)))
            {
                return "m³";
            }

            if ((elementIdLower.StartsWith("bao", StringComparison.OrdinalIgnoreCase)
                || elementIdLower.StartsWith("aee", StringComparison.OrdinalIgnoreCase)
                || elementIdLower.StartsWith("aeb", StringComparison.OrdinalIgnoreCase))
                && elementIdLower.Contains("energia_dia_kwh", StringComparison.OrdinalIgnoreCase))
            {
                return "MWh";
            }

            if (elementIdLower.EndsWith("_acum_mes_mwh", StringComparison.OrdinalIgnoreCase))
            {
                return "MWh";
            }

            if (elementIdLower.EndsWith("_pot_media_mw", StringComparison.OrdinalIgnoreCase))
            {
                return "MW";
            }

            return unit;
        }

        private static FriendlyMetricLabel MetricLabelsFromToken(string token)
        {
            var normalized = token?.Trim().ToLowerInvariant() ?? string.Empty;

            return normalized switch
            {
                "geracao" => new FriendlyMetricLabel("Energia Gerada (Dia)", "Energia Dia"),
                "acum_mes" => new FriendlyMetricLabel("Energia Acumulada (Mês)", "Energia Mês"),
                "pot_media" => new FriendlyMetricLabel("Potência Média", "Pot. Média"),
                "tempo_op" => new FriendlyMetricLabel("Hr. Operação", "Hr. Operação"),
                "tempo_op_acum" => new FriendlyMetricLabel("Hr. Operação Mês", "Hr. Operação Mês"),
                "horimetro" => new FriendlyMetricLabel("Horímetro", "Horímetro"),
                "partidas" => new FriendlyMetricLabel("Nº de Partidas dia", "Partidas dia"),
                "comb_wois" => new FriendlyMetricLabel("Consumo Comb, WOIS", "Cons. WOIS"),
                "comb_medidor" => new FriendlyMetricLabel("Acumulado Fluxometro", "Flux Acum"),
                "comb_sfoc" => new FriendlyMetricLabel("SFOC (Dia)", "SFOC Dia"),
                "comb_sfoc_acum" => new FriendlyMetricLabel("SFOC Acumulado (Mês)", "SFOC Mês"),
                "comb_flux_media" => new FriendlyMetricLabel("Consumo Medio Comb.", "Cons. Medio"),
                "comb_flux_acum" => new FriendlyMetricLabel("Acumulado Fluxometro", "Flux Acum"),
                "carter_consumo" => new FriendlyMetricLabel("Consumo Óleo (LO)", "Consumo LO"),
                "carter_var" => new FriendlyMetricLabel("Var. Cárter (variação do cárter cm)", "Var. Cárter"),
                "carter_nivel" => new FriendlyMetricLabel("Nível do Cárter", "Nível Cárter"),
                "carter_completado" => new FriendlyMetricLabel("Completação Mês", "Completação Mês"),
                "carter_relacao" => new FriendlyMetricLabel("Rel. (L/MWh) Diária", "Rel. (L/MWh)"),
                "carter_sloc" => new FriendlyMetricLabel("SLOC (Mês/Acumulado)", "SLOC Mês"),
                "kwh_leitura" => new FriendlyMetricLabel("Total de Geração", "Total Geração"),
                "hmr_leitura" => new FriendlyMetricLabel("Horímetro Total", "HMR Total"),
                "fluxometro_leitura" => new FriendlyMetricLabel("Fluxômetro Engine", "Fluxômetro"),
                "engine_starts_leitura" => new FriendlyMetricLabel("Nº de Partidas Total", "Partidas Tot."),
                "lavagem" => new FriendlyMetricLabel("Hr para lavagem de TC", "Hr para lavagem de TC"),
                "lavagem_turbina" => new FriendlyMetricLabel("Hr para lavagem de TC", "Hr para lavagem de TC"),
                "consumo" => new FriendlyMetricLabel("Energia Cons. dia", "Energia Cons. dia"),
                "energia_dia_kwh" => new FriendlyMetricLabel("Energia Cons. (MWh)", "Energia Cons."),
                "acum_mes_mwh" => new FriendlyMetricLabel("Energia Cons. Mês (MWh)", "Energia Cons. Mês"),
                "pot_media_mw" => new FriendlyMetricLabel("Pot. Méd. (MW)", "Pot. Méd."),
                "medidor" => new FriendlyMetricLabel("Leitura Medidor", "Leit. Medidor"),
                "dia" => new FriendlyMetricLabel("Horas Op. dia", "Horas dia"),
                "mes" => new FriendlyMetricLabel("Horas Op. Mês", "Horas mês"),
                "horim" => new FriendlyMetricLabel("Horímetro", "Horímetro"),
                "hrm" => new FriendlyMetricLabel("Horímetro", "Horímetro"),
                "rec" => new FriendlyMetricLabel("Recebido dia", "Rec. dia"),
                "acum" => new FriendlyMetricLabel("Acumulado mês", "Acum. mês"),
                "qtd" => new FriendlyMetricLabel("Quantidade dia", "Qtd dia"),
                "qtd_mes" => new FriendlyMetricLabel("Quantidade mês", "Qtd mês"),
                "percent" => new FriendlyMetricLabel("Volume %", "Volume %"),
                _ => new FriendlyMetricLabel(FriendlyFromToken(token ?? string.Empty), FriendlyFromToken(token ?? string.Empty))
            };
        }

        private static string FriendlyFromToken(string token)
        {
            var text = token.Replace("_", " ");
            text = Regex.Replace(text, "[^a-zA-Z0-9À-ÿ ]", " ");
            text = Regex.Replace(text, "\\s+", " ").Trim();

            if (string.IsNullOrWhiteSpace(text))
            {
                return "Métrica";
            }

            text = CultureInfo.GetCultureInfo("pt-BR").TextInfo.ToTitleCase(text.ToLowerInvariant());
            text = text.Replace("Sfoc", "SFOC")
                       .Replace("Hfo", "HFO")
                       .Replace("Lfo", "LFO")
                       .Replace("Wois", "WOIS")
                       .Replace("Ug", "UG")
                       .Replace("Paa", "PAA")
                       .Replace("Baa", "BAA")
                       .Replace("Bao", "BAO");

            return text;
        }

        private static FriendlyMetricLabel AppendUnit(FriendlyMetricLabel label, string unidade)
        {
            if (string.IsNullOrWhiteSpace(unidade))
            {
                return label;
            }

            var unit = unidade.Trim();
            var longLabel = label.LongLabel;
            var shortLabel = label.ShortLabel;

            if (!longLabel.Contains($"({unit})", StringComparison.OrdinalIgnoreCase))
            {
                longLabel = $"{longLabel} ({unit})";
            }

            if (!shortLabel.Contains($"({unit})", StringComparison.OrdinalIgnoreCase))
            {
                shortLabel = $"{shortLabel} ({unit})";
            }

            return new FriendlyMetricLabel(longLabel, shortLabel);
        }

        private static string BuildMetricCaption(string ativoLabel, string metricLabel, bool isCross)
        {
            var cleanedMetric = RemoveRedundantMetricPrefix(metricLabel, ativoLabel);
            var caption = $"{ativoLabel} - {cleanedMetric}";

            return isCross ? $"{caption} [Cruzado]" : caption;
        }

        private static string RemoveRedundantMetricPrefix(string metricLabel, string ativoLabel)
        {
            if (string.IsNullOrWhiteSpace(metricLabel)) return "Métrica";
            if (string.IsNullOrWhiteSpace(ativoLabel)) return metricLabel.Trim();

            var result = metricLabel.Trim();
            var aliases = new List<string> { ativoLabel.Trim() };

            if (ativoLabel.Contains(" - ", StringComparison.Ordinal))
            {
                aliases.Add(ativoLabel.Split(new[] { " - " }, StringSplitOptions.RemoveEmptyEntries).Last().Trim());
            }

            foreach (var alias in aliases.Where(a => !string.IsNullOrWhiteSpace(a)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (result.StartsWith(alias, StringComparison.OrdinalIgnoreCase))
                {
                    result = result.Substring(alias.Length).TrimStart(' ', '-', '–', ':');
                }
            }

            return string.IsNullOrWhiteSpace(result) ? metricLabel.Trim() : result;
        }

        // ===== 4. EXPORTAÇÃO E GRÁFICOS =====
        private void Atualizar_Click(object sender, RoutedEventArgs e)
        {
            Page_Loaded(sender, e);
        }

        private void Exportar_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_matrizDados == null || _matrizDados.Rows.Count == 0)
                {
                    MessageBox.Show("Mande gerar a Matriz primeiro!", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var exportChoice = MessageBox.Show(
                    "Deseja exportar no formato normalizado para Power BI?\n\nSim: formato BI normalizado\nNao: formato matriz visual",
                    "Formato de exportacao",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Question);

                if (exportChoice == MessageBoxResult.Cancel)
                {
                    return;
                }

                var defaultFileName = exportChoice == MessageBoxResult.Yes
                    ? $"SADO_BI_Dataset_{DateTime.Now:yyyyMMdd_HHmm}.csv"
                    : $"Matriz_Historicos_{DateTime.Now:yyyyMMdd_HHmm}.csv";

                var sfd = new SaveFileDialog { Filter = "CSV File|*.csv", FileName = defaultFileName };
                if (sfd.ShowDialog() == true)
                {
                    if (exportChoice == MessageBoxResult.Yes)
                    {
                        _csvExportService.ExportBiNormalized(
                            sfd.FileName,
                            _matrizDados,
                            _columnHeaderMap,
                            (columnName, caption, unit) => _metricClassificationService.Classify(columnName, caption, unit));

                        MessageBox.Show("Exportado com sucesso em formato BI!", "Exportacao", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    else
                    {
                        _csvExportService.ExportWide(sfd.FileName, _matrizDados, _columnHeaderMap);
                        MessageBox.Show("Exportado com sucesso!", "Exportacao", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao exportar: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ToolToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_matrizDados != null && _matrizDados.Rows.Count > 0)
            {
                AtualizarMatrizEGráfico();
            }
        }
        private void LimparTela_Click(object sender, RoutedEventArgs e)
        {
            DataInicioPicker.SelectedDate = DateTime.Today.AddMonths(-1);
            DataFimPicker.SelectedDate = DateTime.Today;

            void DesmarcarAtivos(ItemCollection items)
            {
                foreach (var item in items)
                {
                    if (item is TreeViewItem tvi)
                    {
                        DesmarcarAtivos(tvi.Items);
                    }
                    else if (item is CheckBox cb)
                    {
                        cb.IsChecked = false;
                    }
                }
            }

            DesmarcarAtivos(AtivosTree.Items);

            if (TryGetMetricasContainer(out var metricasContainer))
            {
                foreach (var child in metricasContainer.Children)
                {
                    if (child is StackPanel sp)
                    {
                        foreach (var sub in sp.Children)
                        {
                            if (sub is CheckBox cb)
                            {
                                cb.IsChecked = false;
                            }
                        }
                    }
                }
            }

            _metricasCruzadas.Clear();
            _dadosBrutos.Clear();
            _matrizDados = new DataTable();
            _columnHeaderMap.Clear();
            _entidadeEmFoco = null;

            MatrizGrid.Columns.Clear();
            MatrizGrid.ItemsSource = null;
            MatrizGridCross.Columns.Clear();
            MatrizGridCross.ItemsSource = null;
            CrossTableBorder.Visibility = Visibility.Collapsed;
            ComparisonCrossColumn.Width = new GridLength(0);
            ComparisonPrimaryColumn.Width = new GridLength(1, GridUnitType.Star);

            MatrizPlot.Model = null;
            SetPlotVisualState(false, "Gere a matriz para visualizar o grafico.");

            TabelaSummaryText.Text = "Sem dados";
            TabelaStatusText.Text = "Tela limpa.";
            AtualizarTextoEntidadeAtiva();
            AtualizarContador();
            AtualizarVisibilidadeMetricas();
            SaveUiState();
        }

        private void AddCrossMetric_Click(object sender, RoutedEventArgs e)
        {
            var ativosDisponiveis = ObterTodosAtivosDisponiveis();
            var metricasDisponiveis = ObterTodasMetricasDisponiveis();

            var dialog = new CrossAnalysisDialog(ativosDisponiveis, metricasDisponiveis)
            {
                Owner = Window.GetWindow(this)
            };

            if (dialog.ShowDialog() == true && dialog.SelectedAtivo != null && dialog.SelectedMetrica != null)
            {
                bool jaExiste = _metricasCruzadas.Any(x =>
                    x.Ativo.Id.Equals(dialog.SelectedAtivo.Id, StringComparison.OrdinalIgnoreCase) &&
                    x.Metrica.Suffix.Equals(dialog.SelectedMetrica.Suffix, StringComparison.OrdinalIgnoreCase));

                if (jaExiste)
                {
                    MessageBox.Show("Essa combinação de entidade e métrica já foi adicionada no cruzamento.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                if (!CrossMetricHasDataInCurrentPeriod(dialog.SelectedAtivo, dialog.SelectedMetrica))
                {
                    var confirm = MessageBox.Show(
                        "Não há dados para essa combinação no período selecionado. Deseja adicionar mesmo assim?",
                        "Sem dados no período",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);

                    if (confirm != MessageBoxResult.Yes)
                    {
                        TabelaStatusText.Text = "Cruzamento cancelado por ausência de dados no período selecionado.";
                        return;
                    }
                }

                _metricasCruzadas.Add((dialog.SelectedAtivo, dialog.SelectedMetrica));
                AtualizarContador();
                TabelaStatusText.Text = $"Cruzamento adicionado: {dialog.SelectedAtivo.Label} - {dialog.SelectedMetrica.Label}";

                if (_matrizDados.Rows.Count > 0)
                {
                    AplicarMatriz_Click(sender, e);
                }
            }
        }

        private void CrossMetricsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (RemoveCrossMetricBtn != null)
            {
                RemoveCrossMetricBtn.IsEnabled = CrossMetricsList?.SelectedItem is CrossMetricSelectionItem;
            }
        }

        private void RemoveCrossMetricBtn_Click(object sender, RoutedEventArgs e)
        {
            if (CrossMetricsList?.SelectedItem is not CrossMetricSelectionItem selected)
            {
                TabelaStatusText.Text = "Selecione um cruzamento para remover.";
                return;
            }

            int removidos = _metricasCruzadas.RemoveAll(x =>
                x.Ativo.Id.Equals(selected.AtivoId, StringComparison.OrdinalIgnoreCase) &&
                x.Metrica.Suffix.Equals(selected.MetricaSuffix, StringComparison.OrdinalIgnoreCase));

            if (removidos == 0)
            {
                TabelaStatusText.Text = "Cruzamento selecionado não foi encontrado.";
                RefreshCrossMetricsUi();
                return;
            }

            AtualizarContador();
            TabelaStatusText.Text = $"Cruzamento removido: {selected.Label}";

            if (_matrizDados.Rows.Count > 0)
            {
                AplicarMatriz_Click(sender, e);
            }
        }

        private void ClearCrossMetricsBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_metricasCruzadas.Count == 0)
            {
                TabelaStatusText.Text = "Não há cruzamentos ativos para limpar.";
                return;
            }

            _metricasCruzadas.Clear();
            AtualizarContador();
            TabelaStatusText.Text = "Todos os cruzamentos ativos foram removidos.";

            if (_matrizDados.Rows.Count > 0)
            {
                AplicarMatriz_Click(sender, e);
            }
        }

        private void RefreshCrossMetricsUi()
        {
            if (CrossMetricsList == null)
            {
                return;
            }

            var selected = CrossMetricsList.SelectedItem as CrossMetricSelectionItem;

            var items = _metricasCruzadas
                .Select(x => new CrossMetricSelectionItem(
                    x.Ativo.Id,
                    x.Metrica.Suffix,
                    $"{x.Ativo.Label} - {x.Metrica.Label}"))
                .Distinct()
                .OrderBy(x => x.Label)
                .ToList();

            CrossMetricsList.ItemsSource = items;

            if (selected != null)
            {
                CrossMetricsList.SelectedItem = items.FirstOrDefault(x =>
                    x.AtivoId.Equals(selected.AtivoId, StringComparison.OrdinalIgnoreCase) &&
                    x.MetricaSuffix.Equals(selected.MetricaSuffix, StringComparison.OrdinalIgnoreCase));
            }

            if (RemoveCrossMetricBtn != null)
            {
                RemoveCrossMetricBtn.IsEnabled = CrossMetricsList.SelectedItem is CrossMetricSelectionItem;
            }

            if (ClearCrossMetricsBtn != null)
            {
                ClearCrossMetricsBtn.IsEnabled = items.Count > 0;
            }
        }

        private bool CrossMetricHasDataInCurrentPeriod(AtivoDef ativo, MetricaDef metrica)
        {
            if (_dadosBrutos.Count == 0)
            {
                return true;
            }

            var inicio = DataInicioPicker.SelectedDate ?? _dataInicio;
            var fim = DataFimPicker.SelectedDate ?? _dataFim;

            return _dadosBrutos.Any(r =>
                r.DataOperacional.Date >= inicio.Date &&
                r.DataOperacional.Date <= fim.Date &&
                RegistroPertenceAoAtivo(r, ativo) &&
                !string.IsNullOrWhiteSpace(r.EquipamentoId) &&
                ElementIdMatchesMetrica(r.EquipamentoId!, metrica));
        }

        private List<AtivoDef> ObterTodosAtivosDisponiveis()
        {
            var list = new List<AtivoDef>();

            void Scan(ItemCollection items)
            {
                foreach (var item in items)
                {
                    if (item is TreeViewItem tvi)
                    {
                        Scan(tvi.Items);
                    }
                    else if (item is CheckBox cb && cb.Tag is AtivoDef def)
                    {
                        list.Add(def);
                    }
                }
            }

            Scan(AtivosTree.Items);
            return list
                .GroupBy(a => a.Id, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(a => a.Label)
                .ToList();
        }

        private List<MetricaDef> ObterTodasMetricasDisponiveis()
        {
            var list = new List<MetricaDef>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!TryGetMetricasContainer(out var metricasContainer))
                return list;

            foreach (var child in metricasContainer.Children)
            {
                if (child is StackPanel sp)
                {
                    foreach (var spC in sp.Children)
                    {
                        if (spC is CheckBox cb && cb.Tag is MetricaDef def)
                        {
                            var key = GetMetricaKey(def);
                            if (seen.Add(key))
                            {
                                list.Add(def);
                            }
                        }
                    }
                }
            }

            return list
                .OrderBy(m => m.Label)
                .ToList();
        }

        private void EstiloGrafico_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (MatrizPlot?.Model != null)
                RenderizarGrafico(ObterAtivosSelecionados(), ObterMetricasSelecionadas());
        }

        private void EnsurePlotController()
        {
            if (_plotController != null)
            {
                MatrizPlot.Controller = _plotController;
                return;
            }

            var controller = new PlotController();
            controller.UnbindAll();

            // UX supervisoria: arrastar com botao esquerdo para pan apos zoom.
            controller.BindMouseDown(OxyMouseButton.Left, OxyPlot.PlotCommands.PanAt);
            controller.BindMouseWheel(OxyPlot.PlotCommands.ZoomWheel);
            controller.BindMouseDown(OxyMouseButton.Right, OxyPlot.PlotCommands.ZoomRectangle);
            controller.BindMouseDown(OxyMouseButton.Middle, OxyPlot.PlotCommands.ResetAt);

            _plotController = controller;
            MatrizPlot.Controller = _plotController;
        }

        private void SetPlotVisualState(bool hasPlot, string? emptyMessage = null)
        {
            if (MatrizPlot != null)
            {
                MatrizPlot.Visibility = hasPlot ? Visibility.Visible : Visibility.Collapsed;
            }

            if (GraficoVazioText != null)
            {
                if (!string.IsNullOrWhiteSpace(emptyMessage))
                {
                    GraficoVazioText.Text = emptyMessage;
                }

                GraficoVazioText.Visibility = hasPlot ? Visibility.Collapsed : Visibility.Visible;
            }

            if (!hasPlot)
            {
                if (InChartLegendPanel != null)
                {
                    InChartLegendPanel.Children.Clear();
                }

                if (InChartLegendBorder != null)
                {
                    InChartLegendBorder.Visibility = Visibility.Collapsed;
                }
            }
        }

        private void RenderizarGrafico(List<AtivoDef> ativos, List<MetricaDef> metricas)
        {
            if (_matrizDados == null || _matrizDados.Rows.Count == 0)
            {
                SetPlotVisualState(false, "Gere a matriz para visualizar o grafico.");
                return;
            }

            bool scatterMode = IsScatterMode();
            bool indexedMode = !scatterMode && IsIndexedTemporalMode();

            var pm = new PlotModel
            {
                Title = BuildPlotTitle(ativos, metricas),
                TitleFontSize = _isCompactLayout ? 9 : 10,
                TitlePadding = 2,
                Background = OxyColors.White,
                PlotAreaBorderColor = OxyColor.Parse("#D6DEE8"),
                PlotAreaBorderThickness = new OxyThickness(1),
                IsLegendVisible = true
            };

            var dateAxis = new DateTimeAxis
            {
                Position = AxisPosition.Bottom,
                StringFormat = _isHourlyMode ? "dd/MM HH:mm" : "dd/MM",
                Title = _isHourlyMode ? "Data/Hora Operacional" : "Data Operacional",
                IsPanEnabled = true,
                IsZoomEnabled = true,
                MajorGridlineStyle = LineStyle.Solid,
                MinorGridlineStyle = LineStyle.None,
                MajorGridlineColor = OxyColor.Parse("#EDF2F7"),
                TicklineColor = OxyColor.Parse("#CBD5E1"),
                AxislineColor = OxyColor.Parse("#94A3B8"),
                FontSize = 10,
                TitleFontSize = 11
            };
            ConfigureDateAxisForLayout(dateAxis);
            pm.Axes.Add(dateAxis);

            // Mantem area limpa e escolhe o tipo de serie automaticamente por classe de metrica.
            bool asArea = false;

            var yAxes = new Dictionary<string, LinearAxis>(StringComparer.OrdinalIgnoreCase);
            var axisUnitLabelByKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var axisColorByKey = new Dictionary<string, List<OxyColor>>(StringComparer.OrdinalIgnoreCase);
            bool dedicatedAxisMode = ativos.Count == 1 && metricas.Count > 0 && metricas.Count <= 4;
            int maxYAxis = dedicatedAxisMode ? 6 : 3;

            if (indexedMode)
            {
                dedicatedAxisMode = false;
                maxYAxis = 1;
            }

            if (AxisModeCombo?.SelectedIndex == 1) // Unico
            {
                dedicatedAxisMode = false;
                maxYAxis = 1;
            }

            if (AxisModeCombo?.SelectedIndex == 2) // Dual/Multiplo
            {
                dedicatedAxisMode = false;
                maxYAxis = 6;
            }

            int axesKeysCount = 0;

            var numericColumns = _matrizDados.Columns
                .Cast<DataColumn>()
                .Where(c => c.ColumnName != "Data" && c.DataType == typeof(double))
                .ToList();

            var recommendationByColumn = new Dictionary<string, SadoChartRecommendation>(StringComparer.OrdinalIgnoreCase);
            bool hasBarRecommendation = false;
            bool hasNonBarRecommendation = false;

            foreach (var column in numericColumns)
            {
                string unitRawForClassify = "N/A";
                int openUnitIdx = column.Caption.LastIndexOf('(');
                int closeUnitIdx = column.Caption.LastIndexOf(')');
                if (openUnitIdx >= 0 && closeUnitIdx > openUnitIdx)
                {
                    unitRawForClassify = column.Caption.Substring(openUnitIdx + 1, closeUnitIdx - openUnitIdx - 1);
                }

                var normalizedUnitForClassify = NormalizeUnitKey(unitRawForClassify);
                var metricClass = _metricClassificationService.Classify(column.ColumnName, column.Caption, normalizedUnitForClassify);
                var recommendation = _chartRecommendationService.Recommend(metricClass, indexedMode, scatterMode);

                recommendationByColumn[column.ColumnName] = recommendation;
                if (recommendation.ChartKind == SadoChartKind.Barra)
                {
                    hasBarRecommendation = true;
                }
                else
                {
                    hasNonBarRecommendation = true;
                }
            }

            bool forceLineForMixedComparison = !scatterMode
                && !indexedMode
                && numericColumns.Count > 1
                && hasBarRecommendation
                && hasNonBarRecommendation;

            foreach (DataColumn dc in _matrizDados.Columns)
            {
                if (dc.ColumnName == "Data" || dc.DataType != typeof(double)) continue; // Ignora strings e tags texto

                var seriesTitle = dc.Caption;
                if (_columnHeaderMap.TryGetValue(dc.ColumnName, out var labels))
                {
                    seriesTitle = labels.Short;
                }
                
                string unitRaw = "N/A";
                int openIdx = dc.Caption.LastIndexOf('(');
                int closeIdx = dc.Caption.LastIndexOf(')');
                if (openIdx >= 0 && closeIdx > openIdx)
                {
                    unitRaw = dc.Caption.Substring(openIdx + 1, closeIdx - openIdx - 1);
                }

                var unitNormalized = NormalizeUnitKey(unitRaw);
                if (string.Equals(unitNormalized, "N/A", StringComparison.OrdinalIgnoreCase)
                    && IsTankMetricLike(seriesTitle, dc.ColumnName))
                {
                    unitNormalized = "m3";
                }
                var axisBucketKey = indexedMode ? "INDEXED" : SelectAxisBucketKey(unitNormalized, seriesTitle, dc.ColumnName);
                if (dedicatedAxisMode)
                {
                    axisBucketKey = $"{axisBucketKey}::{dc.ColumnName}";
                }

                if (!yAxes.ContainsKey(axisBucketKey) && yAxes.Count >= maxYAxis)
                {
                    axisBucketKey = "OTHER";
                    if (!axisUnitLabelByKey.ContainsKey(axisBucketKey))
                        axisUnitLabelByKey[axisBucketKey] = "Escala Combinada";
                }

                if (!yAxes.ContainsKey(axisBucketKey))
                {
                    if (!axisUnitLabelByKey.ContainsKey(axisBucketKey))
                        axisUnitLabelByKey[axisBucketKey] = indexedMode ? "Indice Base 100" : unitNormalized;

                    var newAxis = new LinearAxis
                    {
                        Position = axesKeysCount % 2 == 0 ? AxisPosition.Left : AxisPosition.Right,
                        PositionTier = axesKeysCount / 2,
                        Title = $"Valores ({FormatUnitForDisplay(axisUnitLabelByKey[axisBucketKey])})",
                        Key = axisBucketKey,
                        // Evita deslocamento vertical isolado por eixo/curva.
                        IsPanEnabled = false,
                        IsZoomEnabled = false,
                        AxisTitleDistance = 8,
                        MinimumPadding = 0.07,
                        MaximumPadding = 0.08,
                        MajorGridlineStyle = axesKeysCount == 0 ? LineStyle.Solid : LineStyle.None,
                        MajorGridlineColor = OxyColor.Parse("#EDF2F7"),
                        MinorGridlineStyle = LineStyle.None,
                        TicklineColor = OxyColor.Parse("#CBD5E1"),
                        AxislineColor = OxyColor.Parse("#94A3B8"),
                        FontSize = 10,
                        TitleFontSize = 11
                    };
                    pm.Axes.Add(newAxis);
                    yAxes[axisBucketKey] = newAxis;
                    axesKeysCount++;
                }

                if (!recommendationByColumn.TryGetValue(dc.ColumnName, out var chartRecommendation))
                {
                    var metricClassFallback = _metricClassificationService.Classify(dc.ColumnName, dc.Caption, unitNormalized);
                    chartRecommendation = _chartRecommendationService.Recommend(metricClassFallback, indexedMode, scatterMode);
                }

                if (forceLineForMixedComparison && chartRecommendation.ChartKind == SadoChartKind.Barra)
                {
                    chartRecommendation = new SadoChartRecommendation
                    {
                        MetricClass = chartRecommendation.MetricClass,
                        ChartKind = SadoChartKind.Linha,
                        SupportsDailyVariationToggle = chartRecommendation.SupportsDailyVariationToggle,
                        Hint = "Comparacao multipla: barras convertidas para linha para leitura consistente."
                    };
                }
                bool isCrossSeries = dc.ColumnName.StartsWith("cross_", StringComparison.OrdinalIgnoreCase);
                var color = ResolveSeriesColor(dc.ColumnName, pm.Series.Count);
                if (!axisColorByKey.ContainsKey(axisBucketKey))
                    axisColorByKey[axisBucketKey] = new List<OxyColor>();
                axisColorByKey[axisBucketKey].Add(color);
                
                var rawPoints = new List<DataPoint>(_matrizDados.Rows.Count);
                foreach (DataRow row in _matrizDados.Rows)
                {
                    if (row["Data"] != DBNull.Value && row[dc] != DBNull.Value)
                    {
                        if (!TryParseOperationalTimestamp(row["Data"].ToString(), out var dt))
                            continue;
                        double val = Convert.ToDouble(row[dc]);
                        rawPoints.Add(new DataPoint(DateTimeAxis.ToDouble(dt), val));
                    }
                }

                if (indexedMode && rawPoints.Count > 0)
                {
                    var baseline = rawPoints.Select(p => p.Y).FirstOrDefault(v => Math.Abs(v) > 0.0000001);
                    if (Math.Abs(baseline) > 0.0000001)
                    {
                        rawPoints = rawPoints
                            .Select(p => new DataPoint(p.X, (p.Y / baseline) * 100.0))
                            .ToList();
                    }
                }

                int pointBudget = GetAdaptivePointBudget();
                var effectivePoints = rawPoints.Count > (int)(pointBudget * DownsampleActivationFactor)
                    ? DownsampleMinMax(rawPoints, pointBudget)
                    : rawPoints;

                if (asArea)
                {
                    var areaSeries = new AreaSeries
                    {
                        Title = seriesTitle,
                        YAxisKey = axisBucketKey,
                        Color = color,
                        Fill = OxyColor.FromAColor(isCrossSeries ? (byte)32 : (byte)48, color),
                        StrokeThickness = isCrossSeries ? 1.1 : 1.25,
                    };
                    var trackerDateFormat = _isHourlyMode ? "dd/MM/yyyy HH:mm" : "dd/MM/yyyy";
                    areaSeries.TrackerFormatString = $"Serie: {{0}}\nData operacional: {{2:{trackerDateFormat}}}\nValor no eixo Y: {{4:N2}} {FormatUnitForDisplay(axisUnitLabelByKey[axisBucketKey])}";
                    foreach (var point in effectivePoints)
                        areaSeries.Points.Add(point);
                    pm.Series.Add(areaSeries);
                }
                else
                {
                    AddRecommendedSeries(
                        pm,
                        effectivePoints,
                        chartRecommendation,
                        seriesTitle,
                        axisBucketKey,
                        color,
                        isCrossSeries,
                        FormatUnitForDisplay(axisUnitLabelByKey[axisBucketKey]));
                }
            }

            ApplyAxisColorBySeries(pm, yAxes, axisColorByKey);

            ConfigureAutoYAxisBehavior(pm, dateAxis);

            if (pm.Series.Count == 0)
            {
                MatrizPlot.Model = null;
                SetPlotVisualState(false, "Sem series numéricas para os filtros selecionados. Verifique se as métricas possuem dados no período.");
                return;
            }

            // --- Inteligência v2.0: Scatter Plot (Etapa 3) ---
            if (scatterMode)
            {
                GerarScatterPlot(pm);
            }

            // --- Guias Visuais e Referências (Etapa 2) ---
            AdicionarLinhasReferenciaSfoc(pm);
            AdicionarLinhasReferenciaDinamicas(pm);

            // Legenda no proprio PlotModel para sair junto no PNG exportado.
            AtualizarLegendaInterna(pm);

            // --- UX v2.0: Crosshair e Régua Delta (Etapa 3) ---
            ConfigurarUxTools(pm);

            // Novo modelo: reseta ponteiros das anotacoes de hover para recriar no plot atual.
            _hoverValueLabel = null;
            _hoverValuePoint = null;

            MatrizPlot.Model = pm;
            EnsurePlotController();
            RefreshReferenceLineOptions();
            SetPlotVisualState(true, "Gere a matriz para visualizar o grafico.");
        }

        private bool TryParseOperationalTimestamp(string? value, out DateTime timestamp)
        {
            timestamp = default;
            if (string.IsNullOrWhiteSpace(value))
                return false;

            if (_isHourlyMode)
            {
                return DateTime.TryParseExact(
                    value,
                    "dd/MM/yyyy HH:mm",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out timestamp);
            }

            return DateTime.TryParseExact(
                value,
                "dd/MM/yyyy",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out timestamp);
        }

        private static string BuildPlotTitle(List<AtivoDef> ativos, List<MetricaDef> metricas)
        {
            var ativosTxt = ativos.Count switch
            {
                0 => "Sem ativo selecionado",
                1 => ativos[0].Label,
                _ => $"{ativos.Count} ativos"
            };

            if (metricas.Count == 0)
                return $"Evolucao historica | {ativosTxt}";

            var topMetricas = metricas
                .Select(m => m.Label)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(2)
                .ToList();

            var metricasTxt = string.Join(" + ", topMetricas);
            if (metricas.Count > topMetricas.Count)
                metricasTxt += $" +{metricas.Count - topMetricas.Count}";

            return $"Evolucao historica | {ativosTxt} | {metricasTxt}";
        }

        private void AtualizarLegendaInterna(PlotModel pm)
        {
            if (InChartLegendPanel != null)
                InChartLegendPanel.Children.Clear();

            var series = pm.Series
                .OfType<Series>()
                .Where(s => !string.IsNullOrWhiteSpace(s.Title))
                .ToList();

            if (InChartLegendPanel != null)
            {
                foreach (var s in series)
                {
                    var legendColor = OxyColors.SteelBlue;
                    if (s is LineSeries lineSeries)
                        legendColor = lineSeries.Color;
                    else if (s is AreaSeries areaSeries)
                        legendColor = areaSeries.Color;
                    else if (s is StemSeries stemSeries)
                        legendColor = stemSeries.Color;
                    else if (s is StairStepSeries stairStepSeries)
                        legendColor = stairStepSeries.Color;
                    else if (s is RectangleBarSeries rectangleBarSeries)
                        legendColor = rectangleBarSeries.FillColor;

                    if (legendColor.A == 0)
                        legendColor = OxyColors.SteelBlue;

                    int maxTitle = _isCompactLayout ? 14 : 16;
                    var title = s.Title.Length > maxTitle ? s.Title.Substring(0, maxTitle) + "..." : s.Title;
                    InChartLegendPanel.Children.Add(new TextBlock
                    {
                        Text = $"___ {title}",
                        FontSize = _isCompactLayout ? 8 : 9,
                        Margin = new Thickness(1, 1, 1, 1),
                        Foreground = new SolidColorBrush(Color.FromArgb(legendColor.A, legendColor.R, legendColor.G, legendColor.B)),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                }

                var referenceLines = pm.Annotations
                    .OfType<OxyPlot.Annotations.LineAnnotation>()
                    .Where(a => a.LineStyle == LineStyle.Dash
                        && a.Tag is string tag
                        && tag.StartsWith("ref:", StringComparison.OrdinalIgnoreCase)
                        && IsReferenceAnnotationEnabled(tag))
                    .ToList();

                foreach (var reference in referenceLines)
                {
                    var label = reference.Text;
                    if (label.Contains("|", StringComparison.Ordinal))
                    {
                        label = label.Split('|').Last().Trim();
                    }

                    InChartLegendPanel.Children.Add(new TextBlock
                    {
                        Text = $"--- {label}",
                        FontSize = _isCompactLayout ? 8 : 9,
                        Foreground = new SolidColorBrush(Color.FromArgb(reference.Color.A, reference.Color.R, reference.Color.G, reference.Color.B)),
                        Margin = new Thickness(1, 1, 1, 1),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                }

                int legendCount = InChartLegendPanel.Children.Count;
                int targetRows = _isCompactLayout ? 4 : 3;
                int dynamicColumns = legendCount <= 0
                    ? 1
                    : Math.Max(1, (int)Math.Ceiling((double)legendCount / targetRows));
                InChartLegendPanel.Columns = dynamicColumns;
            }

            if (InChartLegendBorder != null)
                InChartLegendBorder.Visibility = InChartLegendPanel != null && InChartLegendPanel.Children.Count > 0
                    ? Visibility.Visible
                    : Visibility.Collapsed;
        }

        private bool IsReferenceAnnotationEnabled(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag))
                return false;

            if (tag.StartsWith("ref:sfoc_project", StringComparison.OrdinalIgnoreCase))
                return _referenceLineStates.TryGetValue("sfoc_project", out var sfocProjectOn) && sfocProjectOn;

            if (tag.StartsWith("ref:sfoc_meta", StringComparison.OrdinalIgnoreCase))
                return _referenceLineStates.TryGetValue("sfoc_meta", out var sfocMetaOn) && sfocMetaOn;

            if (tag.StartsWith("ref:tank_avg", StringComparison.OrdinalIgnoreCase))
                return _referenceLineStates.TryGetValue("tank_wois_avg", out var tankAvgOn) && tankAvgOn;

            if (tag.StartsWith("ref:energy_avg", StringComparison.OrdinalIgnoreCase))
                return _referenceLineStates.TryGetValue("energy_avg", out var energyAvgOn) && energyAvgOn;

            return true;
        }

        private static string NormalizeUnitKey(string raw)
        {
            var unit = (raw ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(unit) || unit == "n/a") return "N/A";
            if (unit.Contains("kg/mwh")) return "kg/MWh";
            if (unit is "h" or "hr" or "hora" or "horas") return "h";
            if (unit.Contains("mwh")) return "MWh";
            if (unit.Contains("kwh")) return "kWh";
            if (unit.Contains("kw") && !unit.Contains("kwh")) return "kW";
            if (unit.Contains("mw") && !unit.Contains("mwh")) return "MW";
            if (unit.Contains("m³") || unit.Contains("m3")) return "m3";
            if (unit.Contains("°c") || unit.Contains("c")) return "C";
            if (unit.Contains("kg")) return "kg";
            if (unit.Contains("l/mwh")) return "L/MWh";
            if (unit.Contains("l")) return "L";
            if (unit.Contains("%")) return "%";
            if (unit.Contains("qtd")) return "qtd";
            return raw?.Trim() ?? "N/A";
        }

        private static string SelectAxisBucketKey(string unit, string seriesTitle, string columnName)
        {
            var normalized = unit.ToLowerInvariant();
            var name = (seriesTitle + " " + columnName).ToLowerInvariant();

            if (normalized == "kg/mwh" || name.Contains("sfoc")) return "EFFICIENCY";
            if (normalized is "kwh" or "mwh" or "kw" or "mw") return "ENERGY";
            if (normalized == "h") return "OPERATION";
            if (normalized == "c") return "TEMPERATURE";
            if (normalized is "m3" or "kg" or "l" or "l/mwh") return "FLOW";
            if (normalized is "%" or "qtd") return "COUNT";
            return "OTHER";
        }

        private static string FormatUnitForDisplay(string unit)
        {
            if (string.IsNullOrWhiteSpace(unit))
                return string.Empty;

            return unit.Equals("m3", StringComparison.OrdinalIgnoreCase) ? "m³" : unit;
        }

        private static bool IsTankMetricLike(string seriesTitle, string columnName)
        {
            var text = (seriesTitle + " " + columnName).ToLowerInvariant();
            return text.Contains("tank")
                || text.Contains("tanque")
                || text.Contains("wois")
                || text.Contains("regua")
                || text.Contains("régua")
                || text.Contains("nivel")
                || text.Contains("nível")
                || text.Contains("_vol")
                || text.Contains("carter_nivel");
        }

        private void AddRecommendedSeries(
            PlotModel pm,
            List<DataPoint> points,
            SadoChartRecommendation recommendation,
            string seriesTitle,
            string axisBucketKey,
            OxyColor color,
            bool isCrossSeries,
            string axisUnitLabel)
        {
            var trackerDateFormat = _isHourlyMode ? "dd/MM/yyyy HH:mm" : "dd/MM/yyyy";
            var stroke = isCrossSeries ? 1.0 : 1.45;

            switch (recommendation.ChartKind)
            {
                case SadoChartKind.Barra:
                    var barSeries = new RectangleBarSeries
                    {
                        Title = seriesTitle,
                        YAxisKey = axisBucketKey,
                        FillColor = OxyColor.FromAColor(isCrossSeries ? (byte)120 : (byte)175, color),
                        StrokeThickness = 0.9,
                        StrokeColor = color,
                        TrackerFormatString = $"Serie: {{0}}\nData operacional: {{2:{trackerDateFormat}}}\nValor no eixo Y: {{6:N2}} {axisUnitLabel}"
                    };

                    var halfWidth = _isHourlyMode ? (1.0 / 24.0) * 0.34 : 0.34;
                    foreach (var p in points)
                    {
                        var y0 = p.Y >= 0 ? 0 : p.Y;
                        var y1 = p.Y >= 0 ? p.Y : 0;
                        barSeries.Items.Add(new RectangleBarItem(p.X - halfWidth, y0, p.X + halfWidth, y1));
                    }

                    pm.Series.Add(barSeries);
                    break;

                case SadoChartKind.Evento:
                    var stemSeries = new StemSeries
                    {
                        Title = seriesTitle,
                        YAxisKey = axisBucketKey,
                        Color = color,
                        StrokeThickness = stroke,
                        MarkerType = MarkerType.Circle,
                        MarkerSize = 2,
                        MarkerStroke = color,
                        MarkerFill = OxyColors.White,
                        TrackerFormatString = $"Serie: {{0}}\nData operacional: {{2:{trackerDateFormat}}}\nValor no eixo Y: {{4:N2}} {axisUnitLabel}"
                    };
                    foreach (var p in points)
                        stemSeries.Points.Add(p);
                    pm.Series.Add(stemSeries);
                    break;

                case SadoChartKind.Step:
                    var stepSeries = new StairStepSeries
                    {
                        Title = seriesTitle,
                        YAxisKey = axisBucketKey,
                        Color = color,
                        StrokeThickness = stroke,
                        LineStyle = isCrossSeries ? LineStyle.Dash : LineStyle.Solid,
                        TrackerFormatString = $"Serie: {{0}}\nData operacional: {{2:{trackerDateFormat}}}\nValor no eixo Y: {{4:N2}} {axisUnitLabel}"
                    };
                    foreach (var p in points)
                        stepSeries.Points.Add(p);
                    pm.Series.Add(stepSeries);
                    break;

                default:
                    var lineSeries = new LineSeries
                    {
                        Title = seriesTitle,
                        YAxisKey = axisBucketKey,
                        Color = color,
                        MarkerType = MarkerType.Circle,
                        MarkerSize = 2,
                        MarkerStroke = color,
                        MarkerFill = OxyColors.White,
                        StrokeThickness = stroke,
                        LineStyle = isCrossSeries ? LineStyle.Dash : LineStyle.Solid,
                        CanTrackerInterpolatePoints = true,
                        TrackerFormatString = $"Serie: {{0}}\nData operacional: {{2:{trackerDateFormat}}}\nValor no eixo Y: {{4:N2}} {axisUnitLabel}"
                    };
                    foreach (var p in points)
                        lineSeries.Points.Add(p);
                    pm.Series.Add(lineSeries);
                    break;
            }
        }

        private OxyColor ResolveSeriesColor(string columnName, int seriesIndex)
        {
            if (_seriesColorOverrides.TryGetValue(columnName, out var overridden))
            {
                bool overriddenCross = columnName.StartsWith("cross_", StringComparison.OrdinalIgnoreCase);
                return overriddenCross ? OxyColor.FromAColor(170, overridden) : overridden;
            }

            bool isCross = columnName.StartsWith("cross_", StringComparison.OrdinalIgnoreCase);
            OxyColor[] palette =
            {
                OxyColors.Red,
                OxyColors.Green,
                OxyColors.Cyan,
                OxyColor.Parse("#8B4513"), // marrom
                OxyColors.Orange,
                OxyColors.Yellow,
                OxyColors.Black,
                OxyColor.Parse("#1D4ED8"),
                OxyColor.Parse("#0EA5A6"),
                OxyColor.Parse("#A16207"),
                OxyColor.Parse("#64748B")
            };

            int idx = Math.Abs(seriesIndex) % palette.Length;
            OxyColor color = palette[idx];

            if (isCross)
            {
                return OxyColor.FromAColor(170, color);
            }

            return color;
        }

        private static void ApplyAxisColorBySeries(
            PlotModel pm,
            Dictionary<string, LinearAxis> yAxes,
            Dictionary<string, List<OxyColor>> axisColorByKey)
        {
            foreach (var kvp in yAxes)
            {
                if (!axisColorByKey.TryGetValue(kvp.Key, out var colors) || colors.Count == 0)
                    continue;

                var distinct = colors
                    .Select(c => $"{c.A}-{c.R}-{c.G}-{c.B}")
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();

                if (distinct != 1)
                    continue;

                var color = colors[0];
                kvp.Value.AxislineColor = color;
                kvp.Value.TicklineColor = color;
                kvp.Value.TextColor = color;
            }
        }

        private int GetAdaptivePointBudget()
        {
            var width = MatrizPlot?.ActualWidth ?? 0;
            if (width <= 0)
                width = 1200;

            return Math.Max(MinDownsampleBudget, (int)(width * 1.8));
        }

        private static List<DataPoint> DownsampleMinMax(List<DataPoint> points, int targetCount)
        {
            if (points.Count <= targetCount || targetCount <= 2)
                return points;

            // Min-Max por bucket preserva envelope e picos em horizontes longos.
            int bucketCount = Math.Max(1, targetCount / 2);
            double bucketSize = (double)points.Count / bucketCount;
            var reduced = new List<DataPoint>(targetCount + 4) { points[0] };

            for (int i = 0; i < bucketCount; i++)
            {
                int start = (int)Math.Floor(i * bucketSize);
                int end = (int)Math.Min(points.Count, Math.Floor((i + 1) * bucketSize));
                if (end <= start)
                    continue;

                var minPoint = points[start];
                var maxPoint = points[start];

                for (int j = start + 1; j < end; j++)
                {
                    if (points[j].Y < minPoint.Y) minPoint = points[j];
                    if (points[j].Y > maxPoint.Y) maxPoint = points[j];
                }

                if (minPoint.X <= maxPoint.X)
                {
                    AddIfDistinct(reduced, minPoint);
                    AddIfDistinct(reduced, maxPoint);
                }
                else
                {
                    AddIfDistinct(reduced, maxPoint);
                    AddIfDistinct(reduced, minPoint);
                }
            }

            AddIfDistinct(reduced, points[^1]);

            reduced = reduced
                .OrderBy(p => p.X)
                .ThenBy(p => p.Y)
                .ToList();

            if (reduced.Count <= targetCount)
                return reduced;

            var finalPoints = new List<DataPoint>(targetCount) { reduced[0] };
            double step = (double)(reduced.Count - 2) / (targetCount - 2);
            for (int i = 1; i < targetCount - 1; i++)
            {
                int idx = (int)Math.Round(i * step);
                idx = Math.Clamp(idx, 1, reduced.Count - 2);
                AddIfDistinct(finalPoints, reduced[idx]);
            }
            AddIfDistinct(finalPoints, reduced[^1]);
            return finalPoints;
        }

        private static void AddIfDistinct(List<DataPoint> list, DataPoint point)
        {
            if (list.Count == 0)
            {
                list.Add(point);
                return;
            }

            var last = list[^1];
            if (Math.Abs(last.X - point.X) > 1e-9 || Math.Abs(last.Y - point.Y) > 1e-9)
                list.Add(point);
        }

        private void ResetZoomBtn_Click(object sender, RoutedEventArgs e)
        {
            if (MatrizPlot?.Model == null)
                return;

            MatrizPlot.Model.ResetAllAxes();
            ApplyAutoYAxisFromVisibleWindow(MatrizPlot.Model);
            MatrizPlot.Model.InvalidatePlot(false);
        }

        private void ConfigureAutoYAxisBehavior(PlotModel pm, DateTimeAxis dateAxis)
        {
            dateAxis.AxisChanged -= DateAxis_AxisChanged;
            dateAxis.AxisChanged += DateAxis_AxisChanged;
            ApplyAutoYAxisFromVisibleWindow(pm);
        }

        private void DateAxis_AxisChanged(object? sender, AxisChangedEventArgs e)
        {
            if (_isApplyingAutoYAxis)
                return;

            if (MatrizPlot?.Model == null)
                return;

            ApplyAutoYAxisFromVisibleWindow(MatrizPlot.Model);
            MatrizPlot.Model.InvalidatePlot(false);
        }

        private void ApplyAutoYAxisFromVisibleWindow(PlotModel pm)
        {
            var xAxis = pm.Axes.OfType<DateTimeAxis>().FirstOrDefault(a => a.Position == AxisPosition.Bottom);
            if (xAxis == null)
                return;

            double minX = xAxis.ActualMinimum;
            double maxX = xAxis.ActualMaximum;
            if (double.IsNaN(minX) || double.IsNaN(maxX) || maxX <= minX)
                return;

            _isApplyingAutoYAxis = true;
            try
            {
                var yAxes = pm.Axes.OfType<LinearAxis>().Where(a => a.Position != AxisPosition.Bottom).ToList();
                foreach (var axis in yAxes)
                {
                    var samples = CollectAxisSamplesInRange(pm, axis, minX, maxX);
                    if (samples.Count == 0)
                        continue;

                    double minY = samples.Min();
                    double maxY = samples.Max();
                    if (double.IsNaN(minY) || double.IsNaN(maxY) || double.IsInfinity(minY) || double.IsInfinity(maxY))
                        continue;

                    double span = Math.Max(Math.Abs(maxY - minY), 1e-6);
                    double padding = Math.Max(span * 0.08, 0.0001);

                    axis.Zoom(minY - padding, maxY + padding);
                }
            }
            finally
            {
                _isApplyingAutoYAxis = false;
            }
        }

        private List<double> CollectAxisSamplesInRange(PlotModel pm, LinearAxis axis, double minX, double maxX)
        {
            var values = new List<double>();

            foreach (var series in pm.Series)
            {
                if (series is not Series typedSeries || !typedSeries.IsVisible)
                    continue;

                var seriesAxisKey = GetSeriesYAxisKey(typedSeries);
                bool belongsToAxis = !string.IsNullOrWhiteSpace(axis.Key)
                    ? string.Equals(seriesAxisKey, axis.Key, StringComparison.OrdinalIgnoreCase)
                    : string.IsNullOrWhiteSpace(seriesAxisKey);

                if (!belongsToAxis)
                    continue;

                AddSeriesSamplesInRange(typedSeries, minX, maxX, values);
            }

            return values;
        }

        private void AddSeriesSamplesInRange(Series series, double minX, double maxX, List<double> sink)
        {
            switch (series)
            {
                case StairStepSeries step:
                    AddPointSamplesInRange(step.Points, minX, maxX, sink);
                    break;
                case StemSeries stem:
                    AddPointSamplesInRange(stem.Points, minX, maxX, sink);
                    break;
                case AreaSeries area:
                    AddPointSamplesInRange(area.Points, minX, maxX, sink);
                    break;
                case LineSeries line:
                    AddPointSamplesInRange(line.Points, minX, maxX, sink);
                    if (TrySampleSeriesAtX(line, minX, out var yMin)) sink.Add(yMin);
                    if (TrySampleSeriesAtX(line, maxX, out var yMax)) sink.Add(yMax);
                    break;
                case RectangleBarSeries bars:
                    foreach (var item in bars.Items)
                    {
                        bool overlaps = item.X1 >= minX && item.X0 <= maxX;
                        if (!overlaps)
                            continue;

                        sink.Add(item.Y0);
                        sink.Add(item.Y1);
                    }
                    break;
            }
        }

        private static void AddPointSamplesInRange(IList<DataPoint> points, double minX, double maxX, List<double> sink)
        {
            if (points == null || points.Count == 0)
                return;

            foreach (var point in points)
            {
                if (point.X >= minX && point.X <= maxX)
                {
                    sink.Add(point.Y);
                }
            }
        }

        private void SeriesColorBtn_Click(object sender, RoutedEventArgs e)
        {
            var options = _matrizDados?.Columns.Cast<DataColumn>()
                .Where(c => c.ColumnName != "Data" && c.DataType == typeof(double))
                .Select(c => new { c.ColumnName, Titulo = string.IsNullOrWhiteSpace(c.Caption) ? c.ColumnName : c.Caption })
                .ToList();

            if (options == null || options.Count == 0)
            {
                MessageBox.Show("Gere um gráfico com séries numéricas antes de configurar cores.", "Cores das linhas", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var choices = new List<ColorChoice>
            {
                new("Azul Petróleo", "#0369A1"),
                new("Azul Forte", "#1D4ED8"),
                new("Ciano", "#0891B2"),
                new("Verde", "#059669"),
                new("Turquesa", "#0F766E"),
                new("Laranja", "#EA580C"),
                new("Vermelho", "#DC2626"),
                new("Roxo", "#7C3AED"),
                new("Grafite", "#334155")
            };

            var dialog = new Window
            {
                Title = "Personalizar Cores das Linhas",
                Width = 460,
                Height = 280,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize,
                Owner = Window.GetWindow(this),
                Background = Brushes.White
            };

            var root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var help = new TextBlock
            {
                Text = "Selecione a série e escolha uma cor (ou informe HEX).",
                Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                Margin = new Thickness(0, 0, 0, 10)
            };
            Grid.SetRow(help, 0);
            root.Children.Add(help);

            var seriesCombo = new ComboBox
            {
                DisplayMemberPath = "Titulo",
                SelectedValuePath = "ColumnName",
                ItemsSource = options,
                Margin = new Thickness(0, 0, 0, 8)
            };
            seriesCombo.SelectedIndex = 0;
            Grid.SetRow(seriesCombo, 1);
            root.Children.Add(seriesCombo);

            var colorRow = new Grid();
            colorRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            colorRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            colorRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });

            var paletteCombo = new ComboBox
            {
                DisplayMemberPath = "Nome",
                SelectedValuePath = "Hex",
                ItemsSource = choices,
                Margin = new Thickness(0, 0, 8, 8)
            };
            paletteCombo.SelectedIndex = 0;
            Grid.SetColumn(paletteCombo, 0);
            colorRow.Children.Add(paletteCombo);

            var hexInput = new TextBox
            {
                Text = "#0369A1",
                VerticalContentAlignment = System.Windows.VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 8)
            };
            Grid.SetColumn(hexInput, 1);
            colorRow.Children.Add(hexInput);

            var preview = new Border
            {
                CornerRadius = new CornerRadius(4),
                BorderBrush = Brushes.LightGray,
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromRgb(3, 105, 161)),
                Height = 28,
                Margin = new Thickness(0, 0, 0, 8)
            };
            Grid.SetColumn(preview, 2);
            colorRow.Children.Add(preview);

            paletteCombo.SelectionChanged += (_, __) =>
            {
                if (paletteCombo.SelectedValue is string selectedHex)
                {
                    hexInput.Text = selectedHex;
                    if (TryParseHexColor(selectedHex, out var oxyColor))
                        preview.Background = new SolidColorBrush(Color.FromRgb(oxyColor.R, oxyColor.G, oxyColor.B));
                }
            };

            Grid.SetRow(colorRow, 2);
            root.Children.Add(colorRow);

            var currentInfo = new TextBlock
            {
                Text = "Dica: use 'Limpar Cor' para voltar ao esquema automático.",
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                FontSize = 11
            };
            Grid.SetRow(currentInfo, 3);
            root.Children.Add(currentInfo);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right
            };

            var applyBtn = new Button
            {
                Content = "Aplicar",
                Margin = new Thickness(0, 0, 8, 0),
                Padding = new Thickness(10, 4, 10, 4),
                Background = new SolidColorBrush(Color.FromRgb(14, 116, 144)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0)
            };
            applyBtn.Click += (_, __) =>
            {
                if (seriesCombo.SelectedValue is not string col)
                    return;

                if (!TryParseHexColor(hexInput.Text, out var oxyColor))
                {
                    MessageBox.Show("Cor inválida. Use formato HEX, ex: #1D4ED8", "Cores das linhas", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                _seriesColorOverrides[col] = oxyColor;
                RenderizarGrafico(ObterAtivosSelecionados(), ObterMetricasSelecionadas());
            };

            var clearBtn = new Button
            {
                Content = "Limpar Cor",
                Margin = new Thickness(0, 0, 8, 0),
                Padding = new Thickness(10, 4, 10, 4)
            };
            clearBtn.Click += (_, __) =>
            {
                if (seriesCombo.SelectedValue is string col)
                {
                    _seriesColorOverrides.Remove(col);
                    RenderizarGrafico(ObterAtivosSelecionados(), ObterMetricasSelecionadas());
                }
            };

            var closeBtn = new Button
            {
                Content = "Fechar",
                Padding = new Thickness(10, 4, 10, 4)
            };
            closeBtn.Click += (_, __) => dialog.Close();

            buttons.Children.Add(applyBtn);
            buttons.Children.Add(clearBtn);
            buttons.Children.Add(closeBtn);

            Grid.SetRow(buttons, 4);
            root.Children.Add(buttons);

            dialog.Content = root;
            dialog.ShowDialog();
        }

        private static bool TryParseHexColor(string? text, out OxyColor color)
        {
            color = OxyColors.Automatic;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            try
            {
                color = OxyColor.Parse(text.Trim());
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void ExportarGraficoPng_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (MatrizPlot?.Model == null || MatrizPlot.Visibility != Visibility.Visible)
                {
                    MessageBox.Show("Gere o grafico antes de exportar.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var sfd = new SaveFileDialog
                {
                    Filter = "PNG File|*.png",
                    FileName = $"Grafico_SADO_{DateTime.Now:yyyyMMdd_HHmm}.png"
                };

                if (sfd.ShowDialog() == true)
                {
                    if (GraficoExportRoot == null)
                    {
                        MessageBox.Show("Nao foi possivel acessar a area de exportacao do grafico.", "Exportacao", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }

                    GraficoExportRoot.UpdateLayout();

                    int width = Math.Max(1, (int)Math.Ceiling(GraficoExportRoot.ActualWidth));
                    int height = Math.Max(1, (int)Math.Ceiling(GraficoExportRoot.ActualHeight));

                    var render = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                    render.Render(GraficoExportRoot);

                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(render));

                    using (var fs = new FileStream(sfd.FileName, FileMode.Create, FileAccess.Write))
                    {
                        encoder.Save(fs);
                    }

                    MessageBox.Show("Grafico exportado com sucesso.", "Exportacao", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao exportar grafico: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void RefreshReferenceLineOptions()
        {
            if (ReferenceLinesContainer == null || ReferenceLinesPanel == null)
                return;

            if (!IsGraphModeActive() || IsScatterMode())
            {
                ReferenceLinesPanel.Visibility = Visibility.Collapsed;
                return;
            }

            var options = BuildReferenceLineOptions();
            ReferenceLinesContainer.Children.Clear();

            foreach (var opt in options)
            {
                if (!_referenceLineStates.ContainsKey(opt.Key))
                    _referenceLineStates[opt.Key] = false;

                var cb = new CheckBox
                {
                    Content = opt.Label,
                    IsChecked = _referenceLineStates[opt.Key],
                    Margin = new Thickness(0, 0, 8, 0),
                    FontSize = 10,
                    VerticalAlignment = System.Windows.VerticalAlignment.Center,
                    Tag = opt.Key
                };
                cb.Checked += ReferenceLineOption_Changed;
                cb.Unchecked += ReferenceLineOption_Changed;
                ReferenceLinesContainer.Children.Add(cb);
            }

            ReferenceLinesPanel.Visibility = options.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ReferenceLineOption_Changed(object sender, RoutedEventArgs e)
        {
            if (sender is not CheckBox cb || cb.Tag is not string key)
                return;

            _referenceLineStates[key] = cb.IsChecked == true;

            if (MatrizPlot?.Model is PlotModel currentPlot && _matrizDados.Rows.Count > 0 && !IsScatterMode())
            {
                RefreshReferenceAnnotationsOnCurrentPlot(currentPlot);
                AtualizarLegendaInterna(currentPlot);
                currentPlot.InvalidatePlot(false);
                return;
            }

            if (_matrizDados.Rows.Count > 0)
                RenderizarGrafico(ObterAtivosSelecionados(), ObterMetricasSelecionadas());
        }

        private void RefreshReferenceAnnotationsOnCurrentPlot(PlotModel pm)
        {
            for (int i = pm.Annotations.Count - 1; i >= 0; i--)
            {
                if (pm.Annotations[i] is OxyPlot.Annotations.LineAnnotation la
                    && la.Tag is string tag
                    && tag.StartsWith("ref:", StringComparison.OrdinalIgnoreCase))
                {
                    pm.Annotations.RemoveAt(i);
                }
            }

            AdicionarLinhasReferenciaSfoc(pm);
            AdicionarLinhasReferenciaDinamicas(pm);
        }

        private List<ReferenceLineOption> BuildReferenceLineOptions()
        {
            var options = new List<ReferenceLineOption>();

            if (_matrizDados == null || _matrizDados.Columns.Count == 0)
                return options;

            var availableAxisBuckets = GetAvailableAxisBucketsForCurrentContext();

            bool hasSfocMetric = HasLoadedMetricToken("sfoc");

            bool hasTankLevelMetric = HasLoadedMetricToken("wois", "regua", "régua", "vol", "nivel", "nível", "tank");

            bool hasEnergyMetric = HasLoadedMetricToken("geracao", "geração", "energia", "pot", "consumo", "mwh", "kwh", "mw", "kw");

            if (hasSfocMetric && availableAxisBuckets.Contains("EFFICIENCY"))
            {
                options.Add(new ReferenceLineOption("sfoc_project", "SFOC Projeto"));
                options.Add(new ReferenceLineOption("sfoc_meta", "SFOC Meta"));
            }

            if (hasTankLevelMetric && availableAxisBuckets.Contains("FLOW"))
            {
                options.Add(new ReferenceLineOption("tank_wois_avg", "Media Tanques"));
            }

            if (hasEnergyMetric && availableAxisBuckets.Contains("ENERGY"))
            {
                options.Add(new ReferenceLineOption("energy_avg", "Media Energia"));
            }

            return options;
        }

        private HashSet<string> GetAvailableAxisBucketsForCurrentContext()
        {
            var buckets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (MatrizPlot?.Model != null)
            {
                foreach (var axis in MatrizPlot.Model.Axes.OfType<LinearAxis>())
                {
                    if (string.IsNullOrWhiteSpace(axis.Key))
                        continue;

                    var key = axis.Key.Split(new[] { "::" }, StringSplitOptions.None)[0];
                    if (!string.IsNullOrWhiteSpace(key))
                        buckets.Add(key);
                }
            }

            if (buckets.Count > 0)
                return buckets;

            foreach (DataColumn col in _matrizDados.Columns)
            {
                if (col.ColumnName == "Data" || col.DataType != typeof(double))
                    continue;

                string unitRaw = "N/A";
                int openIdx = col.Caption.LastIndexOf('(');
                int closeIdx = col.Caption.LastIndexOf(')');
                if (openIdx >= 0 && closeIdx > openIdx)
                {
                    unitRaw = col.Caption.Substring(openIdx + 1, closeIdx - openIdx - 1);
                }

                var unit = NormalizeUnitKey(unitRaw);
                var bucket = SelectAxisBucketKey(unit, col.Caption, col.ColumnName);
                buckets.Add(bucket);
            }

            return buckets;
        }

        private bool HasLoadedMetricToken(params string[] tokens)
        {
            if (_matrizDados == null || _matrizDados.Columns.Count == 0)
                return false;

            foreach (DataColumn col in _matrizDados.Columns)
            {
                if (col.ColumnName == "Data")
                    continue;

                var caption = col.Caption?.ToLowerInvariant() ?? string.Empty;
                var name = col.ColumnName?.ToLowerInvariant() ?? string.Empty;

                if (tokens.Any(t => caption.Contains(t, StringComparison.OrdinalIgnoreCase) || name.Contains(t, StringComparison.OrdinalIgnoreCase)))
                    return true;
            }

            return false;
        }

        private void AdicionarLinhasReferenciaSfoc(PlotModel pm)
        {
            if (_settingsRepo == null) return;

            // Verificar se existe eixo Y de SFOC (bucket de eficiência).
            var sfocAxis = pm.Axes.OfType<LinearAxis>().FirstOrDefault(a =>
                !string.IsNullOrWhiteSpace(a.Key)
                && a.Key.StartsWith("EFFICIENCY", StringComparison.OrdinalIgnoreCase));
            if (sfocAxis == null) return;

            // 1. Linha de Projeto SFOC (parâmetros de projeto por UG)
            double potGlobal = _settingsRepo.GetPotenciaNominalGlobal();
            double consGlobal = _settingsRepo.GetConsumoIdealGlobal();
            
            if (potGlobal > 0 && _referenceLineStates.TryGetValue("sfoc_project", out var sfocProjectOn) && sfocProjectOn)
            {
                // SFOC_Projeto (kg/MWh) = (Consumo_Ideal_por_UG [kg/h] * 1000) / Potencia_Nominal_por_UG [kW]
                // Ex: (1700 * 1000) / 8430 = 201.7 kg/MWh
                double sfocProjeto = (consGlobal * 1000.0) / potGlobal;

                pm.Annotations.Add(new OxyPlot.Annotations.LineAnnotation
                {
                    Type = OxyPlot.Annotations.LineAnnotationType.Horizontal,
                    Y = sfocProjeto,
                    Color = OxyColors.Red,
                    LineStyle = LineStyle.Dash,
                    StrokeThickness = 2,
                    Text = $"Y {sfocProjeto:F1} | Projeto",
                    TextColor = OxyColors.Red,
                    TextVerticalAlignment = OxyPlot.VerticalAlignment.Bottom,
                    TextHorizontalAlignment = OxyPlot.HorizontalAlignment.Right,
                    YAxisKey = sfocAxis.Key,
                    Tag = "ref:sfoc_project"
                });
            }

            if (_referenceLineStates.TryGetValue("sfoc_meta", out var sfocMetaOn) && sfocMetaOn)
            {
                var ugIds = ObterAtivosSelecionados()
                    .Where(a => a.Categoria.Equals("UG", StringComparison.OrdinalIgnoreCase))
                    .Select(a =>
                    {
                        if (a.Id.StartsWith("ug", StringComparison.OrdinalIgnoreCase)
                            && int.TryParse(a.Id.Substring(2), out int id))
                            return id;
                        return -1;
                    })
                    .Where(id => id > 0)
                    .Distinct()
                    .ToList();

                if (ugIds.Count == 1)
                {
                    double sfocMeta = _settingsRepo.GetSfocLimitByEngine(ugIds[0]);
                    pm.Annotations.Add(new OxyPlot.Annotations.LineAnnotation
                    {
                        Type = OxyPlot.Annotations.LineAnnotationType.Horizontal,
                        Y = sfocMeta,
                        Color = OxyColors.Blue,
                        LineStyle = LineStyle.Dash,
                        StrokeThickness = 2,
                        Text = $"Y {sfocMeta:F1} | Limite UG {ugIds[0]:00}",
                        TextColor = OxyColors.Blue,
                        TextVerticalAlignment = OxyPlot.VerticalAlignment.Top,
                        TextHorizontalAlignment = OxyPlot.HorizontalAlignment.Right,
                        YAxisKey = sfocAxis.Key,
                        Tag = "ref:sfoc_meta"
                    });
                }
                else if (ugIds.Count > 1)
                {
                    var limits = ugIds.Select(id => _settingsRepo.GetSfocLimitByEngine(id)).Where(v => v > 0).ToList();
                    if (limits.Count > 0)
                    {
                        double minLimit = limits.Min();
                        double maxLimit = limits.Max();

                        pm.Annotations.Add(new OxyPlot.Annotations.LineAnnotation
                        {
                            Type = OxyPlot.Annotations.LineAnnotationType.Horizontal,
                            Y = minLimit,
                            Color = OxyColor.Parse("#1D4ED8"),
                            LineStyle = LineStyle.Dash,
                            StrokeThickness = 1.8,
                            Text = $"Y {minLimit:F1} | Limite Min UGs",
                            TextColor = OxyColor.Parse("#1D4ED8"),
                            TextVerticalAlignment = OxyPlot.VerticalAlignment.Top,
                            TextHorizontalAlignment = OxyPlot.HorizontalAlignment.Right,
                            YAxisKey = sfocAxis.Key,
                            Tag = "ref:sfoc_meta_min"
                        });

                        pm.Annotations.Add(new OxyPlot.Annotations.LineAnnotation
                        {
                            Type = OxyPlot.Annotations.LineAnnotationType.Horizontal,
                            Y = maxLimit,
                            Color = OxyColor.Parse("#1E40AF"),
                            LineStyle = LineStyle.Dash,
                            StrokeThickness = 1.8,
                            Text = $"Y {maxLimit:F1} | Limite Max UGs",
                            TextColor = OxyColor.Parse("#1E40AF"),
                            TextVerticalAlignment = OxyPlot.VerticalAlignment.Bottom,
                            TextHorizontalAlignment = OxyPlot.HorizontalAlignment.Right,
                            YAxisKey = sfocAxis.Key,
                            Tag = "ref:sfoc_meta_max"
                        });
                    }
                }
                else
                {
                    double sfocMeta = _settingsRepo.GetSfocLimitPadrao();
                    pm.Annotations.Add(new OxyPlot.Annotations.LineAnnotation
                    {
                        Type = OxyPlot.Annotations.LineAnnotationType.Horizontal,
                        Y = sfocMeta,
                        Color = OxyColors.Blue,
                        LineStyle = LineStyle.Dash,
                        StrokeThickness = 2,
                        Text = $"Y {sfocMeta:F1} | Limite Padrão",
                        TextColor = OxyColors.Blue,
                        TextVerticalAlignment = OxyPlot.VerticalAlignment.Top,
                        TextHorizontalAlignment = OxyPlot.HorizontalAlignment.Right,
                        YAxisKey = sfocAxis.Key,
                        Tag = "ref:sfoc_meta_default"
                    });
                }
            }
        }

        private void AdicionarLinhasReferenciaDinamicas(PlotModel pm)
        {
            if (_matrizDados == null || _matrizDados.Rows.Count == 0)
                return;

            if (_referenceLineStates.TryGetValue("tank_wois_avg", out var tankAvgOn) && tankAvgOn)
            {
                var woisCols = _matrizDados.Columns.Cast<DataColumn>()
                    .Where(c => c.ColumnName != "Data" && c.DataType == typeof(double))
                    .Where(c => c.Caption.Contains("WOIS", StringComparison.OrdinalIgnoreCase)
                        || c.Caption.Contains("REGUA", StringComparison.OrdinalIgnoreCase)
                        || c.Caption.Contains("RÉGUA", StringComparison.OrdinalIgnoreCase)
                        || c.Caption.Contains("NIVEL", StringComparison.OrdinalIgnoreCase)
                        || c.Caption.Contains("NÍVEL", StringComparison.OrdinalIgnoreCase)
                        || c.Caption.Contains("VOL", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                var vals = new List<double>();
                foreach (var col in woisCols)
                {
                    vals.AddRange(_matrizDados.AsEnumerable()
                        .Where(r => r[col] != DBNull.Value)
                        .Select(r => Convert.ToDouble(r[col])));
                }

                if (vals.Count > 0)
                {
                    var axis = pm.Axes.OfType<LinearAxis>().FirstOrDefault(a =>
                               !string.IsNullOrWhiteSpace(a.Key)
                               && a.Key.StartsWith("FLOW", StringComparison.OrdinalIgnoreCase));
                    if (axis != null)
                    {
                        var woisMedia = vals.Average();
                        pm.Annotations.Add(new OxyPlot.Annotations.LineAnnotation
                        {
                            Type = OxyPlot.Annotations.LineAnnotationType.Horizontal,
                            Y = woisMedia,
                            Color = OxyColor.Parse("#0EA5A6"),
                            LineStyle = LineStyle.Dash,
                            StrokeThickness = 1.3,
                            Text = $"Y {woisMedia:F1} | Media Tanques",
                            TextColor = OxyColor.Parse("#0F766E"),
                            TextVerticalAlignment = OxyPlot.VerticalAlignment.Top,
                            TextHorizontalAlignment = OxyPlot.HorizontalAlignment.Left,
                            YAxisKey = axis.Key,
                            Tag = "ref:tank_avg"
                        });
                    }
                }
            }

            if (_referenceLineStates.TryGetValue("energy_avg", out var energyAvgOn) && energyAvgOn)
            {
                var energyCols = _matrizDados.Columns.Cast<DataColumn>()
                    .Where(c => c.ColumnName != "Data" && c.DataType == typeof(double))
                    .Where(c => c.Caption.Contains("Energia", StringComparison.OrdinalIgnoreCase) || c.Caption.Contains("Geração", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                var vals = new List<double>();
                foreach (var col in energyCols)
                {
                    vals.AddRange(_matrizDados.AsEnumerable()
                        .Where(r => r[col] != DBNull.Value)
                        .Select(r => Convert.ToDouble(r[col])));
                }

                if (vals.Count > 0)
                {
                    var axis = pm.Axes.OfType<LinearAxis>().FirstOrDefault(a =>
                               !string.IsNullOrWhiteSpace(a.Key)
                               && a.Key.StartsWith("ENERGY", StringComparison.OrdinalIgnoreCase));
                    if (axis != null)
                    {
                        var energiaMedia = vals.Average();
                        pm.Annotations.Add(new OxyPlot.Annotations.LineAnnotation
                        {
                            Type = OxyPlot.Annotations.LineAnnotationType.Horizontal,
                            Y = energiaMedia,
                            Color = OxyColor.Parse("#1D4ED8"),
                            LineStyle = LineStyle.Dash,
                            StrokeThickness = 1.2,
                            Text = $"Y {energiaMedia:F1} | Media Energia",
                            TextColor = OxyColor.Parse("#1E3A8A"),
                            TextVerticalAlignment = OxyPlot.VerticalAlignment.Bottom,
                            TextHorizontalAlignment = OxyPlot.HorizontalAlignment.Left,
                            YAxisKey = axis.Key,
                            Tag = "ref:energy_avg"
                        });
                    }
                }
            }
        }

        private void GerarScatterPlot(PlotModel pm)
        {
            // Limpa séries temporais para o modo Scatter
            pm.Series.Clear();
            pm.Axes.Clear();

            var xAxis = new LinearAxis { Position = AxisPosition.Bottom, Title = "X", MajorGridlineStyle = LineStyle.Solid };
            var yAxis = new LinearAxis { Position = AxisPosition.Left, Title = "Y", MajorGridlineStyle = LineStyle.Solid, Key = "Y" };
            pm.Axes.Add(xAxis);
            pm.Axes.Add(yAxis);

            var numericColumns = _matrizDados.Columns.Cast<DataColumn>()
                .Where(c => c.ColumnName != "Data" && c.DataType == typeof(double))
                .ToList();

            var selectedXName = CompareSeriesXCombo?.SelectedValue as string;
            var selectedYName = CompareSeriesYCombo?.SelectedValue as string;

            var xColumn = numericColumns.FirstOrDefault(c => string.Equals(c.ColumnName, selectedXName, StringComparison.OrdinalIgnoreCase))
                ?? numericColumns.FirstOrDefault(c => !c.ColumnName.StartsWith("cross_", StringComparison.OrdinalIgnoreCase));

            var yColumn = numericColumns.FirstOrDefault(c => string.Equals(c.ColumnName, selectedYName, StringComparison.OrdinalIgnoreCase))
                ?? numericColumns.FirstOrDefault(c => c.ColumnName.StartsWith("cross_", StringComparison.OrdinalIgnoreCase));

            if (xColumn == null || yColumn == null)
            {
                pm.Title = "Dispersao: selecione um cruzamento e gere a matriz.";
                return;
            }

            if (string.Equals(xColumn.ColumnName, yColumn.ColumnName, StringComparison.OrdinalIgnoreCase))
            {
                pm.Title = "Dispersao: escolha duas series diferentes para comparar.";
                return;
            }

            xAxis.Title = _columnHeaderMap.TryGetValue(xColumn.ColumnName, out var xLabel) ? xLabel.Short : xColumn.Caption;
            yAxis.Title = _columnHeaderMap.TryGetValue(yColumn.ColumnName, out var yLabel) ? yLabel.Short : yColumn.Caption;

            var scatter = new ScatterSeries
            {
                Title = "Correlacao",
                MarkerType = MarkerType.Circle,
                MarkerSize = 3.8,
                MarkerFill = OxyColor.Parse("#0EA5A6"),
                MarkerStroke = OxyColor.Parse("#0F172A")
            };

            foreach (DataRow row in _matrizDados.Rows)
            {
                if (row[xColumn] != DBNull.Value && row[yColumn] != DBNull.Value)
                {
                    double x = Convert.ToDouble(row[xColumn]);
                    double y = Convert.ToDouble(row[yColumn]);
                    scatter.Points.Add(new ScatterPoint(x, y));
                }
            }

            if (scatter.Points.Count == 0)
            {
                pm.Title = "Dispersao: sem pontos em comum (Inner Join).";
                return;
            }

            pm.Series.Add(scatter);

            if (TryLinearRegression(scatter.Points, out var slope, out var intercept, out var r2, out var minX, out var maxX))
            {
                var trend = new LineSeries
                {
                    Title = $"Tendencia (R2={r2:F3})",
                    Color = OxyColor.Parse("#DC2626"),
                    StrokeThickness = 1.6,
                    LineStyle = LineStyle.Solid
                };
                trend.Points.Add(new DataPoint(minX, slope * minX + intercept));
                trend.Points.Add(new DataPoint(maxX, slope * maxX + intercept));
                pm.Series.Add(trend);
            }

            pm.Title = "Analise de Dispersao e Correlacao";
            TabelaStatusText.Text = "Dispersao usa alinhamento Inner (pontos com X e Y no mesmo timestamp).";
        }

        private bool IsScatterMode()
        {
            return AnalysisModeCombo?.SelectedIndex == 2;
        }

        private bool IsIndexedTemporalMode()
        {
            return AnalysisModeCombo?.SelectedIndex == 1;
        }

        private void UpdateSeriesCompareSelectors()
        {
            if (SeriesComparePanel == null || CompareSeriesXCombo == null || CompareSeriesYCombo == null)
                return;

            bool showCompare = IsGraphModeActive() && IsScatterMode();
            SeriesComparePanel.Visibility = showCompare ? Visibility.Visible : Visibility.Collapsed;

            var items = _matrizDados?.Columns.Cast<DataColumn>()
                .Where(c => c.ColumnName != "Data" && c.DataType == typeof(double))
                .Select(c => new SeriesCompareItem(
                    c.ColumnName,
                    _columnHeaderMap.TryGetValue(c.ColumnName, out var labels) ? labels.Short : c.Caption))
                .OrderBy(x => x.Label)
                .ToList() ?? new List<SeriesCompareItem>();

            var previousX = CompareSeriesXCombo.SelectedValue as string;
            var previousY = CompareSeriesYCombo.SelectedValue as string;

            CompareSeriesXCombo.ItemsSource = items;
            CompareSeriesYCombo.ItemsSource = items;

            if (items.Count == 0)
                return;

            var selectedX = items.FirstOrDefault(x => string.Equals(x.ColumnName, previousX, StringComparison.OrdinalIgnoreCase))
                ?? items.FirstOrDefault(x => !x.ColumnName.StartsWith("cross_", StringComparison.OrdinalIgnoreCase))
                ?? items[0];

            var selectedY = items.FirstOrDefault(x => string.Equals(x.ColumnName, previousY, StringComparison.OrdinalIgnoreCase))
                ?? items.FirstOrDefault(x => !string.Equals(x.ColumnName, selectedX.ColumnName, StringComparison.OrdinalIgnoreCase))
                ?? items[0];

            CompareSeriesXCombo.SelectedValue = selectedX.ColumnName;
            CompareSeriesYCombo.SelectedValue = selectedY.ColumnName;
        }

        private static bool TryLinearRegression(
            IList<ScatterPoint> points,
            out double slope,
            out double intercept,
            out double r2,
            out double minX,
            out double maxX)
        {
            slope = 0;
            intercept = 0;
            r2 = 0;
            minX = 0;
            maxX = 0;

            if (points.Count < 2)
            {
                return false;
            }

            minX = points.Min(p => p.X);
            maxX = points.Max(p => p.X);
            double avgX = points.Average(p => p.X);
            double avgY = points.Average(p => p.Y);

            double sxx = 0;
            double sxy = 0;
            double syy = 0;

            foreach (var p in points)
            {
                var dx = p.X - avgX;
                var dy = p.Y - avgY;
                sxx += dx * dx;
                sxy += dx * dy;
                syy += dy * dy;
            }

            if (Math.Abs(sxx) < 0.0000001)
            {
                return false;
            }

            slope = sxy / sxx;
            intercept = avgY - slope * avgX;

            if (Math.Abs(syy) < 0.0000001)
            {
                r2 = 1;
                return true;
            }

            var corr = sxy / Math.Sqrt(sxx * syy);
            r2 = corr * corr;
            return true;
        }

        private void AtualizarMatrizEGráfico()
        {
            var ativos = ObterAtivosSelecionados();
            var metricas = ObterMetricasSelecionadas();
            RenderizarTabela();
            UpdateSeriesCompareSelectors();
            RenderizarGrafico(ativos, metricas);
        }

        private void ConfigurarUxTools(PlotModel pm)
        {
            // Limpa handlers anteriores para evitar duplicidade ao atualizar gráfico
            MatrizPlot.MouseMove -= MatrizPlot_MouseMove;
            MatrizPlot.MouseDown -= MatrizPlot_MouseDown;

            // O hover de valor deve funcionar sempre no grafico, mesmo sem crosshair.
            MatrizPlot.MouseMove += MatrizPlot_MouseMove;

            if (DeltaRulerToggle?.IsChecked == true)
                MatrizPlot.MouseDown += MatrizPlot_MouseDown;
        }

        private void MatrizPlot_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (MatrizPlot.Model == null) return;
            var pm = MatrizPlot.Model;

            if (CrosshairToggle?.IsChecked == true)
            {
                var points = pm.Annotations.OfType<OxyPlot.Annotations.LineAnnotation>().Where(a => a.Tag?.ToString() == "crosshair").ToList();

                if (points.Count < 2)
                {
                    pm.Annotations.Add(new OxyPlot.Annotations.LineAnnotation { Type = OxyPlot.Annotations.LineAnnotationType.Vertical, Color = OxyColors.LightGray, LineStyle = LineStyle.Dash, Tag = "crosshair" });
                    pm.Annotations.Add(new OxyPlot.Annotations.LineAnnotation { Type = OxyPlot.Annotations.LineAnnotationType.Horizontal, Color = OxyColors.LightGray, LineStyle = LineStyle.Dash, Tag = "crosshair" });
                    points = pm.Annotations.OfType<OxyPlot.Annotations.LineAnnotation>().Where(a => a.Tag?.ToString() == "crosshair").ToList();
                }

                var position = e.GetPosition(MatrizPlot);
                var pos = pm.Axes.FirstOrDefault(a => a.Position == AxisPosition.Bottom)?.InverseTransform(position.X) ?? 0;
                var posY = pm.Axes.FirstOrDefault(a => a.Position == AxisPosition.Left)?.InverseTransform(position.Y) ?? 0;

                points[0].X = pos;
                points[1].Y = posY;
            }
            else
            {
                var crosshair = pm.Annotations.OfType<OxyPlot.Annotations.LineAnnotation>()
                    .Where(a => a.Tag?.ToString() == "crosshair")
                    .ToList();
                foreach (var c in crosshair)
                    pm.Annotations.Remove(c);
            }

            UpdateHoverValueAnnotation(pm, e.GetPosition(MatrizPlot));
            pm.InvalidatePlot(false);
        }

        private void MatrizPlot_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (MatrizPlot.Model == null || DeltaRulerToggle?.IsChecked != true) return;
            if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;

            var pm = MatrizPlot.Model;
            var xAxis = pm.Axes.FirstOrDefault(a => a.Position == AxisPosition.Bottom);
            var yAxis = pm.Axes.FirstOrDefault(a => a.Position == AxisPosition.Left);
            if (xAxis == null || yAxis == null) return;

            var position = e.GetPosition(MatrizPlot);
            var pos = xAxis.InverseTransform(position.X);
            var posY = yAxis.InverseTransform(position.Y);

            if (_rulerStart == null)
            {
                _rulerStart = new OxyPlot.Annotations.PointAnnotation { X = pos, Y = posY, Text = "Início", Fill = OxyColors.Orange, Shape = MarkerType.Cross };
                pm.Annotations.Add(_rulerStart);
            }
            else
            {
                double dx = pos - _rulerStart.X;
                double dy = posY - _rulerStart.Y;
                
                var line = new OxyPlot.Annotations.ArrowAnnotation 
                { 
                    StartPoint = new DataPoint(_rulerStart.X, _rulerStart.Y), 
                    EndPoint = new DataPoint(pos, posY),
                    Text = $"ΔX: {dx:F1} | ΔY: {dy:F2}",
                    Color = OxyColors.Orange,
                    TextColor = OxyColors.DarkOrange,
                    FontSize = 12,
                    FontWeight = OxyPlot.FontWeights.Bold
                };
                pm.Annotations.Remove(_rulerStart);
                pm.Annotations.Add(line);
                _rulerStart = null;
            }
            pm.InvalidatePlot(false);
        }

        private void UpdateHoverValueAnnotation(PlotModel pm, System.Windows.Point mousePosition)
        {
            var xAxis = pm.Axes.FirstOrDefault(a => a.Position == AxisPosition.Bottom);
            if (xAxis == null)
                return;

            if (pm.PlotArea.Width <= 0 || pm.PlotArea.Height <= 0)
                return;

            // Mantem tooltip sempre ativo: o cursor e clampado para dentro da area do plot.
            var clampedMouseX = Math.Clamp(mousePosition.X, pm.PlotArea.Left, pm.PlotArea.Right);
            var clampedMouseY = Math.Clamp(mousePosition.Y, pm.PlotArea.Top, pm.PlotArea.Bottom);
            var clampedMousePosition = new System.Windows.Point(clampedMouseX, clampedMouseY);

            double xAtMouse = xAxis.InverseTransform(clampedMousePosition.X);
            var sampled = new List<(Series Series, DataPoint Point, LinearAxis Axis, double Distance)>();
            double bestDistance = double.MaxValue;
            Series? anchorSeries = null;
            DataPoint anchorPoint = default;
            LinearAxis? anchorAxis = null;

            foreach (var series in pm.Series)
            {
                if (!TrySampleSeriesAtX(series, xAtMouse, out double yAtMouseX))
                    continue;

                var yAxisKey = GetSeriesYAxisKey(series);
                var seriesAxis = pm.Axes.OfType<LinearAxis>()
                    .FirstOrDefault(a => string.Equals(a.Key, yAxisKey, StringComparison.OrdinalIgnoreCase))
                    ?? pm.Axes.OfType<LinearAxis>().FirstOrDefault(a => a.Position == AxisPosition.Left);
                if (seriesAxis == null)
                    continue;

                // A selecao da curva mais proxima fica baseada na distancia vertical do cursor.
                double screenY = seriesAxis.Transform(yAtMouseX);
                double distance = Math.Abs(screenY - clampedMousePosition.Y);

                sampled.Add((series, new DataPoint(xAtMouse, yAtMouseX), seriesAxis, distance));

                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    anchorSeries = series;
                    anchorPoint = new DataPoint(xAtMouse, yAtMouseX);
                    anchorAxis = seriesAxis;
                }
            }

            if (sampled.Count == 0 || anchorSeries == null || anchorAxis == null)
            {
                // Nao esconde automaticamente: preserva tooltip anterior quando nao houver amostragem valida.
                return;
            }

            var xDate = DateTimeAxis.ToDateTime(anchorPoint.X);
            var ptBr = CultureInfo.GetCultureInfo("pt-BR");
            var lines = sampled
                .OrderBy(s => s.Distance)
                .Select(s =>
                {
                    var unit = ExtractAxisUnitLabel(s.Axis.Title);
                    var valueText = s.Point.Y.ToString("N2", ptBr);
                    var name = string.IsNullOrWhiteSpace(s.Series.Title) ? "Serie" : s.Series.Title;
                    return $"{name}: {valueText} {unit}";
                })
                .ToList();

            var dateText = _isHourlyMode ? xDate.ToString("dd/MM/yyyy HH:mm") : xDate.ToString("dd/MM/yyyy");
            var labelText = $"Data: {dateText}\n" + string.Join("\n", lines);

            if (_hoverValuePoint == null)
            {
                _hoverValuePoint = new OxyPlot.Annotations.PointAnnotation
                {
                    Shape = MarkerType.Circle,
                    Fill = GetSeriesColor(anchorSeries),
                    Stroke = OxyColors.White,
                    StrokeThickness = 1.2,
                    Size = 3.2,
                    Layer = OxyPlot.Annotations.AnnotationLayer.AboveSeries,
                    Tag = "hover_value_point"
                };
                pm.Annotations.Add(_hoverValuePoint);
            }

            if (_hoverValueLabel == null)
            {
                _hoverValueLabel = new OxyPlot.Annotations.TextAnnotation
                {
                    Stroke = OxyColor.Parse("#334155"),
                    StrokeThickness = 1,
                    Background = OxyColor.FromAColor(232, OxyColors.White),
                    TextColor = OxyColor.Parse("#0F172A"),
                    FontSize = 11,
                    Padding = new OxyThickness(6, 4, 6, 4),
                    TextHorizontalAlignment = OxyPlot.HorizontalAlignment.Left,
                    TextVerticalAlignment = OxyPlot.VerticalAlignment.Top,
                    Layer = OxyPlot.Annotations.AnnotationLayer.AboveSeries,
                    Tag = "hover_value_label"
                };
                pm.Annotations.Add(_hoverValueLabel);
            }

            _hoverValuePoint.Fill = GetSeriesColor(anchorSeries);
            _hoverValuePoint.X = anchorPoint.X;
            _hoverValuePoint.Y = anchorPoint.Y;

            _hoverValueLabel.Text = labelText;

            // Mantem a anotacao dentro da area util do plot para evitar corte em bordas.
            int lineCount = labelText.Count(c => c == '\n') + 1;
            int maxLineLen = labelText
                .Split('\n')
                .Select(s => s?.Length ?? 0)
                .DefaultIfEmpty(0)
                .Max();

            double estimatedHeight = 10 + (lineCount * 13);
            double estimatedWidth = Math.Clamp(110 + (maxLineLen * 5.6), 180, 420);
            const double edgePadding = 6;

            double xScreen = clampedMousePosition.X + 14;
            var hAlign = OxyPlot.HorizontalAlignment.Left;

            if (xScreen + estimatedWidth > pm.PlotArea.Right - edgePadding)
            {
                xScreen = clampedMousePosition.X - 14;
                hAlign = OxyPlot.HorizontalAlignment.Right;
            }

            if (hAlign == OxyPlot.HorizontalAlignment.Right && xScreen - estimatedWidth < pm.PlotArea.Left + edgePadding)
            {
                xScreen = pm.PlotArea.Left + edgePadding;
                hAlign = OxyPlot.HorizontalAlignment.Left;
            }

            if (hAlign == OxyPlot.HorizontalAlignment.Left)
            {
                xScreen = Math.Min(xScreen, pm.PlotArea.Right - edgePadding - 2);
            }

            double yScreen = clampedMousePosition.Y - 12;
            var vAlign = OxyPlot.VerticalAlignment.Bottom;

            double aboveTop = yScreen - estimatedHeight;
            bool overflowTop = aboveTop < pm.PlotArea.Top + edgePadding;
            if (overflowTop)
            {
                double belowY = clampedMousePosition.Y + 12;
                double belowBottom = belowY + estimatedHeight;
                bool overflowBottom = belowBottom > pm.PlotArea.Bottom - edgePadding;

                if (!overflowBottom)
                {
                    yScreen = belowY;
                    vAlign = OxyPlot.VerticalAlignment.Top;
                }
                else
                {
                    // Se ambas as ancoragens estourarem, prioriza a com menor corte e faz clamp.
                    double topOverflow = (pm.PlotArea.Top + edgePadding) - aboveTop;
                    double bottomOverflow = belowBottom - (pm.PlotArea.Bottom - edgePadding);
                    if (topOverflow <= bottomOverflow)
                    {
                        yScreen = pm.PlotArea.Top + edgePadding + estimatedHeight;
                        vAlign = OxyPlot.VerticalAlignment.Bottom;
                    }
                    else
                    {
                        yScreen = pm.PlotArea.Bottom - edgePadding - estimatedHeight;
                        vAlign = OxyPlot.VerticalAlignment.Top;
                    }
                }
            }

            _hoverValueLabel.TextHorizontalAlignment = hAlign;
            _hoverValueLabel.TextVerticalAlignment = vAlign;
            _hoverValueLabel.TextPosition = new DataPoint(
                xAxis.InverseTransform(xScreen),
                anchorAxis.InverseTransform(yScreen));
        }

        private void ClearHoverAnnotations(PlotModel pm)
        {
            if (_hoverValuePoint != null)
                pm.Annotations.Remove(_hoverValuePoint);
            if (_hoverValueLabel != null)
                pm.Annotations.Remove(_hoverValueLabel);

            _hoverValuePoint = null;
            _hoverValueLabel = null;
        }

        private static bool TryInterpolateSeriesAtX(LineSeries series, double x, out double y)
        {
            y = 0;
            var pts = series.Points;
            if (pts == null || pts.Count < 2)
                return false;

            if (x < pts[0].X || x > pts[pts.Count - 1].X)
                return false;

            for (int i = 0; i < pts.Count - 1; i++)
            {
                var p1 = pts[i];
                var p2 = pts[i + 1];

                if (x < p1.X || x > p2.X)
                    continue;

                double dx = p2.X - p1.X;
                if (Math.Abs(dx) < 1e-9)
                {
                    y = p1.Y;
                    return true;
                }

                double t = (x - p1.X) / dx;
                y = p1.Y + ((p2.Y - p1.Y) * t);
                return true;
            }

            return false;
        }

        private static bool TrySampleSeriesAtX(Series series, double x, out double y)
        {
            y = 0;

            if (series is StairStepSeries stepSeries)
                return TrySamplePointsByNearestX(stepSeries.Points, x, out y);

            if (series is StemSeries stemSeries)
                return TrySamplePointsByNearestX(stemSeries.Points, x, out y);

            if (series is AreaSeries areaSeries)
                return TrySamplePointsByNearestX(areaSeries.Points, x, out y);

            if (series is LineSeries lineSeries)
                return TrySampleSeriesAtX(lineSeries, x, out y);

            if (series is RectangleBarSeries barSeries)
            {
                if (barSeries.Items == null || barSeries.Items.Count == 0)
                    return false;

                RectangleBarItem nearest = barSeries.Items[0];
                double bestDx = double.MaxValue;

                foreach (var item in barSeries.Items)
                {
                    var centerX = (item.X0 + item.X1) / 2.0;
                    var dx = Math.Abs(centerX - x);
                    if (dx < bestDx)
                    {
                        bestDx = dx;
                        nearest = item;
                    }

                    if (x >= item.X0 && x <= item.X1)
                    {
                        y = Math.Max(item.Y0, item.Y1);
                        return true;
                    }
                }

                y = Math.Max(nearest.Y0, nearest.Y1);
                return true;
            }

            return false;
        }

        private static bool TrySamplePointsByNearestX(IList<DataPoint> points, double x, out double y)
        {
            y = 0;
            if (points == null || points.Count == 0)
                return false;

            DataPoint nearest = points[0];
            double bestDx = Math.Abs(points[0].X - x);
            for (int i = 1; i < points.Count; i++)
            {
                double dx = Math.Abs(points[i].X - x);
                if (dx < bestDx)
                {
                    bestDx = dx;
                    nearest = points[i];
                }
            }

            y = nearest.Y;
            return true;
        }

        private static string GetSeriesYAxisKey(Series series)
        {
            return series switch
            {
                StairStepSeries s => s.YAxisKey,
                StemSeries s => s.YAxisKey,
                AreaSeries s => s.YAxisKey,
                LineSeries s => s.YAxisKey,
                RectangleBarSeries s => s.YAxisKey,
                _ => string.Empty
            } ?? string.Empty;
        }

        private static OxyColor GetSeriesColor(Series series)
        {
            return series switch
            {
                StairStepSeries s => s.Color,
                StemSeries s => s.Color,
                AreaSeries s => s.Color,
                LineSeries s => s.Color,
                RectangleBarSeries s => s.FillColor,
                _ => OxyColors.SteelBlue
            };
        }

        private static bool TrySampleSeriesAtX(LineSeries series, double x, out double y)
        {
            y = 0;
            var pts = series.Points;
            if (pts == null || pts.Count == 0)
                return false;

            if (pts.Count == 1)
            {
                y = pts[0].Y;
                return true;
            }

            if (TryInterpolateSeriesAtX(series, x, out y))
                return true;

            // Fallback: usa o ponto mais proximo em X para manter tooltip funcional em series curtas.
            DataPoint nearest = pts[0];
            double bestDx = Math.Abs(pts[0].X - x);
            for (int i = 1; i < pts.Count; i++)
            {
                double dx = Math.Abs(pts[i].X - x);
                if (dx < bestDx)
                {
                    bestDx = dx;
                    nearest = pts[i];
                }
            }

            y = nearest.Y;
            return true;
        }

        private static string ExtractAxisUnitLabel(string? axisTitle)
        {
            if (string.IsNullOrWhiteSpace(axisTitle))
                return string.Empty;

            var start = axisTitle.LastIndexOf('(');
            var end = axisTitle.LastIndexOf(')');
            if (start >= 0 && end > start)
                return axisTitle.Substring(start + 1, end - start - 1).Trim();

            return string.Empty;
        }
    }
}
