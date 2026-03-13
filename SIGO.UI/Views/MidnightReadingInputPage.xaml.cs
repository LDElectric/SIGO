
using System;
using System.IO;
using System.Threading.Tasks;
using System.Data;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Globalization;
using System.Windows.Media;
using System.Windows.Threading;
using SIGO.Core.Models;
using Microsoft.Win32;
using SIGO.Data;
using SIGO.Data.Repositories;
using SIGO.Auth.Services;
using SIGO.Core.Helpers;
using SIGO.UI.Helpers;
using SIGO.UI.Services;

namespace SIGO.UI.Views
{
    public partial class MidnightReadingInputPage : Page, INotifyPropertyChanged
    {
        private const string CsvGenerationHeaderFormat = "Gen.{0} kWh(C)";
        private const string CsvFuelHeaderFormat = "Gen.{0} kg(C)";

        private static readonly string OsmoseCanonicalTag = SIGO.Core.Helpers.TagHelper.GetTagName("TRATAMENTO DE AGUA OSMOSE M3");
        private static readonly string OsmoseLegacyTag = SIGO.Core.Helpers.TagHelper.GetTagName("Water treatament container Flowmeter water");

        private ObservableCollection<MidnightReadingValue> _allItems = new();
        private ICollectionView _filteredItemsView;
        private MidnightReadingRepository _repository;
        private ReadingsGateway _readingsGateway;
        private GeneratorReadingRepository _generatorReadingRepository;
        private GeneratorHistoryRepository _historyRepository;
        private RepOleoRepository _repOleoRepository;
        private AbastecimentoDieselRepository _abastecimentoDieselRepository;
        private DieselControleRepository _dieselControleRepository;
        private ReposicaoOilQamRepository _reposicaoOilQamRepository;
        private ReposicaoOleoLubDiaRepository _reposicaoOleoLubDiaRepository;
        private ReposicaoOilQamDiaRepository _reposicaoOilQamDiaRepository;
        private AppSettingsRepository _appSettingsRepository;
        private SessionManager _sessionManager;
        private UserPreferences _userPreferences;
        private UnitsPreferences _unitsPreferences;
        private bool _suppressChangeTracking;
        private bool _hasPendingChanges;
        private bool _isSavingDraft;
        private bool _isFinalizationInProgress;
        private bool _requiresExplicitOperationalStart;
        private bool _showStartOperationButton;
        private readonly DispatcherTimer _searchDebounceTimer;
        private string _searchTerm = string.Empty;
        private static readonly HashSet<string> BalancaViewTags = new(StringComparer.OrdinalIgnoreCase)
        {
            SIGO.Core.Helpers.TagHelper.GetTagName("HFO_RECEBIDO_DIA_KG_BALANCA"),
            SIGO.Core.Helpers.TagHelper.GetTagName("HFO_RECEBIDO_DIA_KG_NF"),
            SIGO.Core.Helpers.TagHelper.GetTagName("HFO_QUANTIDADE_CAMINHOES_DIA"),
            SIGO.Core.Helpers.TagHelper.GetTagName("LFO_RECEBIDO_DIA_KG_BALANCA"),
            SIGO.Core.Helpers.TagHelper.GetTagName("LFO_RECEBIDO_DIA_KG_NF"),
            SIGO.Core.Helpers.TagHelper.GetTagName("LFO_QUANTIDADE_CAMINHOES_DIA"),
            SIGO.Core.Helpers.TagHelper.GetTagName("LO_RECEBIDO_DIA_KG_BALANCA"),
            SIGO.Core.Helpers.TagHelper.GetTagName("LO_RECEBIDO_DIA_KG_NF"),
            SIGO.Core.Helpers.TagHelper.GetTagName("LO_QUANTIDADE_CAMINHOES_DIA"),
            SIGO.Core.Helpers.TagHelper.GetTagName("BORRA,_QUANTIDADES_DE_CAMINHÕES_DESC."),
            SIGO.Core.Helpers.TagHelper.GetTagName("BORRA_VOLUME_M3"),
            SIGO.Core.Helpers.TagHelper.GetTagName("BORRA,_VOLUME_DESCARREGADO_(KG)"),
            SIGO.Core.Helpers.TagHelper.GetTagName("LUBE_OIL_USED,_QUANTIDADES_DE_CAMINHÕES_DESC."),
            SIGO.Core.Helpers.TagHelper.GetTagName("LUBE_OIL_USED_VOLUME_M3"),
            SIGO.Core.Helpers.TagHelper.GetTagName("LUBE_OIL_USED,_VOLUME_DESCARREGADO_(KG)")
        };

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        public ICollectionView FilteredItems => _filteredItemsView;

        private bool _isLocked;
        public bool IsLocked
        {
            get => _isLocked;
            set
            {
                if (_isLocked != value)
                {
                    _isLocked = value;
                    OnPropertyChanged(nameof(IsLocked));
                    OnPropertyChanged(nameof(IsNotLocked));
                    OnPropertyChanged(nameof(StartOperationButtonVisibility));
                    OnPropertyChanged(nameof(UnlockActionButtonVisibility));
                }
            }
        }
        public bool IsNotLocked => !IsLocked;

        public Visibility StartOperationButtonVisibility => (_showStartOperationButton && IsLocked)
            ? Visibility.Visible
            : Visibility.Collapsed;

        public Visibility UnlockActionButtonVisibility => (!_showStartOperationButton && IsLocked)
            ? Visibility.Visible
            : Visibility.Collapsed;

        private bool ShowStartOperationButton
        {
            get => _showStartOperationButton;
            set
            {
                if (_showStartOperationButton != value)
                {
                    _showStartOperationButton = value;
                    OnPropertyChanged(nameof(StartOperationButtonVisibility));
                    OnPropertyChanged(nameof(UnlockActionButtonVisibility));
                }
            }
        }

        private string _unlockButtonLabel = "🔓 REABRIR EDIÇÃO";
        public string UnlockButtonLabel
        {
            get => _unlockButtonLabel;
            set
            {
                if (_unlockButtonLabel != value)
                {
                    _unlockButtonLabel = value;
                    OnPropertyChanged(nameof(UnlockButtonLabel));
                }
            }
        }

        private bool _showPreviousDay = false;
        public bool ShowPreviousDay
        {
            get => _showPreviousDay;
            set
            {
                if (_showPreviousDay != value)
                {
                    System.Diagnostics.Debug.WriteLine($"[MidnightReading] ShowPreviousDay mudando de {_showPreviousDay} para {value}");
                    _showPreviousDay = value;
                    OnPropertyChanged(nameof(ShowPreviousDay));
                    
                    // Controlar visibilidade da coluna diretamente
                    if (PreviousDayColumn != null)
                    {
                        PreviousDayColumn.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                        System.Diagnostics.Debug.WriteLine($"[MidnightReading] PreviousDayColumn.Visibility = {PreviousDayColumn.Visibility}");
                    }
                    
                    // Salvar preferência
                    if (_userPreferences != null)
                    {
                        _userPreferences.ShowPreviousDayColumn = value;
                        _userPreferences.Save();
                        System.Diagnostics.Debug.WriteLine($"[MidnightReading] Preferências salvas: ShowPreviousDayColumn={value}");
                    }
                }
            }
        }

        private bool _showMonthReference = false;
        public bool ShowMonthReference
        {
            get => _showMonthReference;
            set
            {
                if (_showMonthReference != value)
                {
                    System.Diagnostics.Debug.WriteLine($"[MidnightReading] ShowMonthReference mudando de {_showMonthReference} para {value}");
                    _showMonthReference = value;
                    OnPropertyChanged(nameof(ShowMonthReference));
                    
                    // Controlar visibilidade da coluna diretamente
                    if (MonthReferenceColumn != null)
                    {
                        MonthReferenceColumn.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                        System.Diagnostics.Debug.WriteLine($"[MidnightReading] MonthReferenceColumn.Visibility = {MonthReferenceColumn.Visibility}");
                    }
                    
                    // Salvar preferência
                    if (_userPreferences != null)
                    {
                        _userPreferences.ShowMonthReferenceColumn = value;
                        _userPreferences.Save();
                        System.Diagnostics.Debug.WriteLine($"[MidnightReading] Preferências salvas: ShowMonthReferenceColumn={value}");
                    }
                }
            }
        }

        public MidnightReadingInputPage()
        {
            InitializeComponent();
            
            // Adicionar handler para navegação por teclado
            MainSpreadsheetGrid.PreviewKeyDown += MainSpreadsheetGrid_PreviewKeyDown;
            
            var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager 
                ?? throw new InvalidOperationException("DatabaseManager não inicializado");
            _repository = new MidnightReadingRepository(dbManager);
            _reposicaoOleoLubDiaRepository = new ReposicaoOleoLubDiaRepository(dbManager);
            _readingsGateway = new ReadingsGateway(
                _repository,
                new ReposicaoOleoLubRepository(dbManager),
                _reposicaoOleoLubDiaRepository);
            _generatorReadingRepository = new GeneratorReadingRepository(dbManager);
            _historyRepository = new GeneratorHistoryRepository(dbManager);
            _repOleoRepository = new RepOleoRepository(dbManager);
            _abastecimentoDieselRepository = new AbastecimentoDieselRepository(dbManager);
            _dieselControleRepository = new DieselControleRepository(dbManager);
            _reposicaoOilQamRepository = new ReposicaoOilQamRepository(dbManager);
            _reposicaoOilQamDiaRepository = new ReposicaoOilQamDiaRepository(dbManager);
            _appSettingsRepository = new AppSettingsRepository(dbManager);
            _sessionManager = Application.Current.Properties["SessionManager"] as SessionManager ?? new SessionManager();
            
            _filteredItemsView = CollectionViewSource.GetDefaultView(_allItems);
            _filteredItemsView.GroupDescriptions.Add(new PropertyGroupDescription("Group"));
            _filteredItemsView.Filter = FilterLogic;

            _searchDebounceTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(180)
            };
            _searchDebounceTimer.Tick += SearchDebounceTimer_Tick;

            this.Unloaded += Page_Unloaded;

            this.DataContext = this;
            
            // Carregar preferências do usuário APÓS DataContext estar configurado
            _userPreferences = UserPreferences.Load();
            _unitsPreferences = UnitsPreferences.Load();
            System.Diagnostics.Debug.WriteLine($"[MidnightReading] Preferências carregadas: ShowPreviousDay={_userPreferences.ShowPreviousDayColumn}, ShowMonthReference={_userPreferences.ShowMonthReferenceColumn}");
            System.Diagnostics.Debug.WriteLine($"[MidnightReading] Unidades carregadas: Energy={_unitsPreferences.EnergyUnitPreference}, Fuel={_unitsPreferences.FuelUnitPreference}");
            
            // Definir valores sem disparar setters (para evitar salvar novamente)
            _showPreviousDay = _userPreferences.ShowPreviousDayColumn;
            _showMonthReference = _userPreferences.ShowMonthReferenceColumn;
            
            // Aplicar visibilidade inicial às colunas diretamente
            PreviousDayColumn.Visibility = _showPreviousDay ? Visibility.Visible : Visibility.Collapsed;
            MonthReferenceColumn.Visibility = _showMonthReference ? Visibility.Visible : Visibility.Collapsed;
            
            // Notificar mudança para atualizar checkboxes
            OnPropertyChanged(nameof(ShowPreviousDay));
            OnPropertyChanged(nameof(ShowMonthReference));

            InitializeData();
        }

        private void Page_Unloaded(object sender, RoutedEventArgs e)
        {
            // Auto-save silencioso ao sair da tela
            if (IsNotLocked && _hasPendingChanges)
            {
                DateTime date = ReadingDatePicker.SelectedDate ?? DateTime.Today;
                var (sessionId, _) = _repository.EnsureSession(date);
                _repository.SaveReadings(sessionId, _allItems);
                SaveGeneratorReadingsForPreview(date, sessionId);
                SaveGeneratorHistory(date);
                _hasPendingChanges = false;
            }
        }

        private bool _isInternalChange = false;

        private void InitializeData()
        {
            // 1. CONSOLIDAÇÃO DE LEGADO (Dados importados de 2023)
            // Marca apenas sessões muito antigas como finalizadas para não travar a data operacional no passado,
            // sem afetar pendências recentes (ex.: dia anterior ainda em rascunho).
            DateTime legacyCutoffDate = new DateTime(2025, 1, 1);
            _repository.ConsolidateHistoricalSessions(legacyCutoffDate);

            _requiresExplicitOperationalStart = _repository.RequiresExplicitOperationalStart();

            // 2. BUSCA DATA OPERACIONAL ATIVA
            // Regra: pendência aberta válida OU próxima data após a última concluída.
            DateTime operationalDate = _requiresExplicitOperationalStart
                ? DateTime.Today
                : _repository.GetCurrentOperationalDate();
            
            _isInternalChange = true;
            ReadingDatePicker.SelectedDate = operationalDate;
            _isInternalChange = false;
            
            // Carregar dados iniciais explicitamente
            LoadDateData(ReadingDatePicker.SelectedDate.Value);
        }

        private void ReadingDatePicker_SelectedDateChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInternalChange) return;

            if (!ReadingDatePicker.SelectedDate.HasValue)
            {
                return;
            }

            DateTime selected = ReadingDatePicker.SelectedDate.Value;

            // VALIDAR LACUNAS: Só bloqueia se houver uma DATA ANTERIOR que JÁ TENHA SIDO INICIADA e não finalizada.
            // Navegar por dias "vazios" (sem sessão no banco) não deve criar bloqueios.
            if (_repository.HasOpenSessionBefore(selected))
            {
                DateTime? oldest = _repository.GetOldestUncompletedSessionDate();
                MessageBox.Show($"Existem pendências anteriores ({oldest:dd/MM/yyyy}) que precisam ser finalizadas antes de iniciar este período.",
                    "Data Bloqueada", MessageBoxButton.OK, MessageBoxImage.Warning);

                _isInternalChange = true;
                ReadingDatePicker.SelectedDate = oldest;
                _isInternalChange = false;

                if (oldest.HasValue)
                {
                    LoadDateData(oldest.Value);
                }

                return;
            }

            LoadDateData(selected);
        }

        private void Today_Click(object sender, RoutedEventArgs e)
        {
            DateTime operationalDate = _repository.GetCurrentOperationalDate();
            _isInternalChange = true;
            ReadingDatePicker.SelectedDate = operationalDate;
            _isInternalChange = false;
            LoadDateData(operationalDate);
        }

        private void LoadDateData(DateTime date)
        {
            _suppressChangeTracking = true;
            try
            {

            // Atualizar cabeçalhos com datas dinâmicas
            var ptBr = new CultureInfo("pt-BR");
            
            if (CurrentDayColumn != null)
                CurrentDayColumn.Header = date.ToString("d-MMM-yyyy", ptBr).ToLower();

            if (PreviousDayColumn != null)
            {
                DateTime previousDay = date.AddDays(-1);
                PreviousDayColumn.Header = previousDay.ToString("d-MMM-yyyy", ptBr).ToLower();
            }

            if (MonthReferenceColumn != null)
            {
                // Último dia do mês anterior
                DateTime firstDayThisMonth = new DateTime(date.Year, date.Month, 1);
                DateTime lastDayPreviousMonth = firstDayThisMonth.AddDays(-1);
                MonthReferenceColumn.Header = lastDayPreviousMonth.ToString("d-MMM-yyyy", ptBr).ToLower();
            }

            _allItems.Clear();
            LoadDataFromExcelStructure();

            // 1. BUSCA PURA (Consulta sem criar no banco)
            var session = _readingsGateway.GetSession(date);
            int? currentSessionId = session.sessionId;
            bool isCompleted = session.isCompleted;

            DateTime currentOperationalDate = _repository.GetCurrentOperationalDate();
            bool isCurrentOperationalDate = currentOperationalDate.Date == date.Date;

            // Regra operacional: a data operacional atual deve abrir pronta para trabalho.
            // Se ainda não existir sessão, cria automaticamente. Se vier como concluída, reabre.
            if (!_requiresExplicitOperationalStart && isCurrentOperationalDate)
            {
                if (!currentSessionId.HasValue)
                {
                    var ensured = _repository.EnsureSession(date, 1);
                    currentSessionId = ensured.sessionId;
                    isCompleted = ensured.isCompleted;
                }

                if (isCompleted)
                {
                    _repository.SetSessionCompleted(date, false);
                    isCompleted = false;
                }
            }

            if (_requiresExplicitOperationalStart)
            {
                ShowStartOperationButton = true;
                IsLocked = true;
                UnlockButtonLabel = "🔓 REABRIR EDIÇÃO";
            }
            else
            {
                ShowStartOperationButton = false;
                // Define se a tela está bloqueada
                // Se a sessão não existe (null), fica bloqueado por padrão até o usuário clicar em "Iniciar/Reabrir"
                IsLocked = currentSessionId == null || isCompleted;
                UnlockButtonLabel = isCurrentOperationalDate ? "🔓 INICIAR OPERAÇÃO" : "🔓 REABRIR EDIÇÃO";
            }
            
            List<MidnightReadingValue> currentReadings;
            if (currentSessionId.HasValue)
            {
                currentReadings = _readingsGateway.GetReadingsForSession(currentSessionId.Value);
            }
            else
            {
                currentReadings = new List<MidnightReadingValue>();
            }

            var currentByTag = currentReadings
                .GroupBy(r => r.TagName)
                .ToDictionary(g => g.Key, g => g.First());

            EnsureOsmoseAliasInReadings(currentByTag);

            // CADA DATA COMEÇA DO ZERO
            // Carregar apenas valores salvos especificamente para esta data
            // Não herda valores de datas anteriores ou referência de fim de mês
            
            // BUSCAR VALORES DO DIA ANTERIOR (para cálculo de delta)
            var previousDayReadings = _readingsGateway.GetPreviousDayReadings(date);
            var oilThreePeriods = _readingsGateway.GetOilThreePeriods(date);
            var oleoTodayValues = oilThreePeriods.TodayByUg;
            var oleoPreviousDayValues = oilThreePeriods.PreviousDayByUg;
            var oleoMonthEndValues = oilThreePeriods.MonthEndByUg;
            
            // BUSCAR REFERÊNCIA DO FIM DO MÊS ANTERIOR (para cálculo de acumulado)
            var monthReferenceReadings = _readingsGateway.GetMonthReferenceReadings(date);
            EnsureOsmoseAliasInTupleReadings(previousDayReadings);
            EnsureOsmoseAliasInNumericReadings(monthReferenceReadings);
            var dieselAutoValues = GetAutoDieselCalculatedValues(date);
            var safetyAutoValues = GetAutoSafetyCalculatedValues();
            
            foreach (var item in _allItems)
            {
                bool isOilReadOnlyField = item.TagName.Contains("COMPLETADO_OLEO_UG_");
                bool isBalancaViewField = BalancaViewTags.Contains(item.TagName);
                bool isDieselAutoField = dieselAutoValues.TryGetValue(item.TagName, out var dieselAutoValue);
                bool isSafetyAutoField = safetyAutoValues.TryGetValue(item.TagName, out var safetyAutoValue);
                currentByTag.TryGetValue(item.TagName, out var savedForDate);

                if (isOilReadOnlyField || isBalancaViewField || isDieselAutoField || isSafetyAutoField)
                {
                    item.CurrentDayText = null;
                    item.PreviousDayText = null;
                    item.IsReadOnly = true;

                    if (isOilReadOnlyField)
                    {
                        var oilSourceText = string.IsNullOrWhiteSpace(item.Item) ? item.TagName : item.Item;
                        var matchOil = System.Text.RegularExpressions.Regex.Match(oilSourceText, @"UG[\s_#]*(\d+)");
                        if (matchOil.Success && int.TryParse(matchOil.Groups[1].Value, out int ugOil))
                        {
                            item.CurrentDayValue = oleoTodayValues.TryGetValue(ugOil, out var todayQty) ? (double?)todayQty : null;
                            item.PreviousDayValue = oleoPreviousDayValues.TryGetValue(ugOil, out var prevQty) ? (double?)prevQty : null;
                            item.ReferenceMonthEnd = oleoMonthEndValues.TryGetValue(ugOil, out var monthQty) ? (double?)monthQty : 0;
                        }
                        else
                        {
                            item.CurrentDayValue = null;
                            item.PreviousDayValue = null;
                            item.ReferenceMonthEnd = 0;
                        }

                        RecalculateDifferenceForItem(item);
                    }
                    else if (isBalancaViewField)
                    {
                        if (savedForDate != null)
                        {
                            item.CurrentDayValue = savedForDate.CurrentDayValue;
                            item.PreviousDayValue = savedForDate.PreviousDayValue;
                            item.Difference = savedForDate.Difference;
                        }
                        else
                        {
                            item.CurrentDayValue = null;
                            item.Difference = null;

                            if (previousDayReadings.TryGetValue(item.TagName, out var prevBalancaReading))
                            {
                                item.PreviousDayValue = prevBalancaReading.num;
                                item.PreviousDayText = prevBalancaReading.txt;
                            }
                            else
                            {
                                item.PreviousDayValue = null;
                            }
                        }

                        if (monthReferenceReadings.TryGetValue(item.TagName, out var monthBalancaRef))
                        {
                            item.ReferenceMonthEnd = monthBalancaRef ?? 0;
                        }
                        else
                        {
                            item.ReferenceMonthEnd = 0;
                        }

                        RecalculateDifferenceForItem(item);
                    }
                    else
                    {
                        item.CurrentDayValue = isDieselAutoField ? dieselAutoValue : safetyAutoValue;

                        if (savedForDate != null)
                        {
                            item.PreviousDayValue = savedForDate.PreviousDayValue;
                            item.Difference = savedForDate.Difference;
                        }
                        else if (previousDayReadings.TryGetValue(item.TagName, out var prevAutoReading))
                        {
                            item.PreviousDayValue = prevAutoReading.num;
                            item.PreviousDayText = prevAutoReading.txt;
                            item.Difference = null;
                        }
                        else
                        {
                            item.PreviousDayValue = null;
                            item.PreviousDayText = null;
                            item.Difference = null;
                        }

                        if (monthReferenceReadings.TryGetValue(item.TagName, out var monthAutoRef))
                        {
                            item.ReferenceMonthEnd = monthAutoRef ?? 0;
                        }
                        else
                        {
                            item.ReferenceMonthEnd = 0;
                        }

                        RecalculateDifferenceForItem(item);
                    }

                    continue;
                }

                item.IsReadOnly = false;

                // Carregar valores salvos para esta data específica
                if (savedForDate != null)
                {
                    item.CurrentDayValue = savedForDate.CurrentDayValue;
                    item.CurrentDayText = savedForDate.CurrentDayText;
                    item.PreviousDayValue = savedForDate.PreviousDayValue;
                    item.Difference = savedForDate.Difference;
                }
                else
                {
                    // Se nenhum valor foi salvo, começa vazio (ZERO)
                    item.CurrentDayValue = null;
                    item.CurrentDayText = null;
                    item.Difference = null;
                }
                
                // Preencher valores do dia anterior (para cálculo de diferença)
                if (!isOilReadOnlyField && savedForDate == null && previousDayReadings.TryGetValue(item.TagName, out var prevReading))
                {
                    item.PreviousDayValue = prevReading.num;
                    item.PreviousDayText = prevReading.txt;
                }
                else if (!isOilReadOnlyField && savedForDate == null)
                {
                    item.PreviousDayValue = null;
                    item.PreviousDayText = null;
                }
                
                // Referência do fim do mês anterior (último dia do mês passado)
                // Se não houver dados, exibe 0 (zerado)
                if (!isOilReadOnlyField && monthReferenceReadings.TryGetValue(item.TagName, out var monthRef))
                {
                    item.ReferenceMonthEnd = monthRef ?? 0;
                }
                else if (!isOilReadOnlyField)
                {
                    item.ReferenceMonthEnd = 0;
                }

                RecalculateDifferenceForItem(item);
            }

            ApplyResponsaveisDefaults();

            UpdateProgress();
            _filteredItemsView.Refresh();

            _hasPendingChanges = false;
            }
            finally
            {
                _suppressChangeTracking = false;
            }
        }

        private void LoadDataFromExcelStructure()
        {
            string M(string macro, string subgrupo) => $"{macro} • {subgrupo}";

            // ENERGIA
            AddGroup(M("ENERGIA", "ENERGIA ATIVA"), new[] { "AEE 911 active energy (04T2), MWh", "AEE 913 active energy (04T1), MWh" });
            AddGroup(M("ENERGIA", "MEDIDORES DE SAÍDA (MWh)"), new[] {
                "BAO 901 active energy, 01G1-A exported MWh",
                "BAO 902 active energy, 01G1-B exported MWh",
                "BAO 903 active energy, 01G2-A exported MWh",
                "BAO 904 active energy, 01G2-B exported MWh"
            }, isCSV: true);
            AddItemWithTagSource(M("ENERGIA", "MEDIDORES DE CONSUMO (KWh)"), "BAA 901 Active energy, exported KWh", "BAA 901 Active energy, exported MWh", isCSV: true);
            AddItemWithTagSource(M("ENERGIA", "MEDIDORES DE CONSUMO (KWh)"), "BAA 902 Active energy, exported KWh", "BAA 902 Active energy, exported MWh", isCSV: true);
            AddItemWithTagSource(M("ENERGIA", "MEDIDORES DE CONSUMO (KWh)"), "BAA 903 Active energy, exported KWh", "BAA 903 Active energy, exported MWh", isCSV: true);
            AddItemWithTagSource(M("ENERGIA", "MEDIDORES DE CONSUMO (KWh)"), "BAA 904 Active energy, exported KWh", "BAA 904 Active energy, exported MWh", isCSV: true);
            AddGroup(M("ENERGIA", "AEE ACTIVE ENERGY (TELA WISE)"), new[] {
                "AEE 912 active energy, MWh AEB901 TELA WISE"
            });
            AddGroup(M("ENERGIA", "Alimentador Concessionaria"), new[] {
                "BAE 901 active energy (Alimentador Concessionaria), MWh"
            }, isCSV: true);

            // UNIDADES GERADORAS
            for (int i = 1; i <= 20; i++) AddItemWithTagSource(M("UNIDADES GERADORAS", "HORIMETROS"), GetUgHorimetroLabel(i), $"HMR {i}");
            for (int i = 1; i <= 20; i++) AddItemWithTagSource(M("UNIDADES GERADORAS", "NUMERO DE PARTIDAS"), GetUgPartidasLabel(i), $"Engine {i}");
            for (int i = 1; i <= 20; i++) AddItemWithTagSource(M("UNIDADES GERADORAS", "GERAÇÃO DOS MOTORES (VIA CSV)"), GetUgCsvGenerationLabel(i), $"KWH {i}", isCSV: true);
            for (int i = 1; i <= 20; i++) AddItemWithTagSource(M("UNIDADES GERADORAS", "CONSUMO DE COMBUSTIVEL (VIA CSV)"), GetUgCsvFuelLabel(i), $"S01 {i}", isCSV: true);
            for (int i = 1; i <= 20; i++) AddItem(M("UNIDADES GERADORAS", "CONSUMO DE COMBUSTIVEL (LEITURA LOCAL)"), $"Fluxômetro Engine {i}");
            for (int i = 1; i <= 20; i++) AddItem(M("UNIDADES GERADORAS", "NIVEL DO CARTER CM"), $"Nivel Carter DG {i}");
            for (int i = 1; i <= 20; i++) AddItemWithTagSource(M("UNIDADES GERADORAS", "LAVAGEM DE TURBINAS"), GetUgLavagemLabel(i), $"MOTOR {i}");
            for (int i = 1; i <= 20; i++) AddItem(M("UNIDADES GERADORAS", "ABASTECIMENTO DE OLEO LUBRIFICANTE"), $"COMPLETADO OLEO UG {i:D2}, LITROS");
            AddItem(M("SERVIÇOS AUXILIARES", "BOMBA DE INCÊNDIO"), "Hours Bomba de Incêndio, h");
            AddItem(M("SERVIÇOS AUXILIARES", "BLACK START"), "Hours Black Start");

            // INFORMAÇÕES SOBRE AS UNIDADES GERADORAS
            for (int i = 1; i <= 20; i++) AddItem(M("INFORMAÇÕES SOBRE AS UNIDADES GERADORAS", "STATUS DAS UNIDADES GERADORAS"), $"STATUS UG # {i:D2}", false);
            for (int i = 1; i <= 20; i++) AddItem(M("INFORMAÇÕES SOBRE AS UNIDADES GERADORAS", "DESCRIÇÃO DE INDISPONIBILIDADE"), $"DESCRIÇÃO DA INDISPONIBILIDADE UG # {i:D2}", false);
            for (int i = 1; i <= 20; i++) AddItem(M("INFORMAÇÕES SOBRE AS UNIDADES GERADORAS", "PREVISÃO DE RETORNO"), $"PREVISÃO DE RETORNO UG # {i:D2}", false);

            // TANCAGEM
            AddGroup(M("TANCAGEM", "TANQUES DE AGUA"), new[] {
                "Fire Water & Raw Water Tank Level m ³",
                "Treated water storage tank level, m³"
            });
            AddItemWithTagSource(M("TANCAGEM", "TANQUES DE AGUA"), "Water treatament container Flowmeter water", "TRATAMENTO DE AGUA OSMOSE M3");
            AddGroup(M("TANCAGEM", "TANQUES DE HFO (WOIS)"), new[] {
                "HFO storage tank 1 level, m³",
                "HFO storage tank 2 level, m³",
                "HFO buffer  tank level, m³",
                "HFO day  tank level, m³"
            });
            AddGroup(M("TANCAGEM", "TANQUE DE LFO (WOIS)"), new[] {
                "LFO STORANGE TANK LEVEL, M³"
            });
            AddGroup(M("TANCAGEM", "TANQUES DE HFO (LEITURA DE CAMPO)"), new[] {
                "HFO storage tank 1 level, (Rule) m³",
                "HFO storage tank 1 temperature, ºC",
                "HFO storage tank 2 level, (Rule) m³",
                "HFO storage tank 2 temperature, ºC",
                "HFO day tank level, (Rule) m³",
                "HFO day tank temperature, ºC",
                "HFO buffer tank level, (Rule) m³",
                "HFO buffer tank temperature, ºC"
            });
            AddGroup(M("TANCAGEM", "TANQUE DE LFO (LEITURA DE CAMPO)"), new[] {
                "LFO storage tank level, (Rule) m³",
                "LFO storage tank temp, ºC"
            });
            AddItemWithTagSource(M("TANCAGEM", "TANQUES DE OLEO"), "Fluxometro de LO Novo, m³", "CONSUMO OLEO NOVO, M3");
            AddItem(M("TANCAGEM", "TANQUES DE OLEO"), "NIVEL TANQUE OLEO NOVO, M3");
            AddItemWithTagSource(M("TANCAGEM", "TANQUES DE OLEO"), "Tanque de manutenção oleo Lub. 1 (%)", "TANQUE MANUTENCAO OLEO 1, M3");
            AddItemWithTagSource(M("TANCAGEM", "TANQUES DE OLEO"), "Tanque de manutenção oleo Lub. 2 (%)", "TANQUE MANUTENCAO OLEO 2, M3");
            AddGroup(M("TANCAGEM", "RESIDUOS GERADOS"), new[] {
                "TANQUE DE BORRA M3",
                "TANQUE DE OLEO USADO M3"
            });
            for (int i = 1; i <= 20; i++) AddItem("HORIMETROS SEPARADORAS DE OLEO LUBRIFICANTE", $"Separador Lub {i}");
            for (int i = 1; i <= 6; i++) AddItem("HORIMETROS SEPARADORAS DE OLEO PESADO - HFO", $"Separador {i}");
            AddGroup("HORIMETROS DOS COMPRESORES • COMPRESSORES DE PARTIDA", new[] {
                "TSA 901 D01  Comp. Start Air HRM, h",
                "TSA 901 D02  Comp. Start Air HRM, h",
                "TSA 902 D01  Comp. Start Air HRM, h",
                "TSA 902 D02  Comp. Start Air HRM, h"
            });
            AddGroup("HORIMETROS DOS COMPRESORES • COMPRESSORES DE INSTRUMENTAÇÃO", new[] {
                "TCA 901 Comp. Control Air HRM,  h",
                "TCA 902 Comp. Control Air HRM,  h",
                "TCA 903 Comp. Control Air HRM,  h"
            });

            // CONSUMO DE COMBUSTIVEL GERAL
            AddGroup("CONSUMO DE COMBUSTIVEL GERAL", new[] {
                "FEEDER HFO CUMUL., KG",
                "Feeder LFO cumul., kg",
                "TOTAL COMB. LFO (PELO FLUXÔMETRO), KG",
                "LFO TRANSFERIDO PARA CALDEIRA, KG*",
                "LFO TRANSFERIDO PARA COMBATE A INCÊNDIO, KG*",
                "LFO CONSUMIDO PELA CALDEIRA, KG*"
            });

            // RECEBIMENTO DE COMBUSTIVEL GERAL (PAAs) oculto temporariamente por regra operacional.

            // VISUALIZAÇÃO - CONTROLES DE BALANÇA (dados digitados na tela dedicada)
            AddItemWithTagSource("VIEW • CONTROLES DE BALANÇA • HFO", "RECEBIDO DIA KG - BALANÇA", "HFO_RECEBIDO_DIA_KG_BALANCA");
            AddItemWithTagSource("VIEW • CONTROLES DE BALANÇA • HFO", "RECEBIDO DIA KG - NOTA FISCAL", "HFO_RECEBIDO_DIA_KG_NF");
            AddItemWithTagSource("VIEW • CONTROLES DE BALANÇA • HFO", "QUANTIDADE DE CAMINHÕES DIA", "HFO_QUANTIDADE_CAMINHOES_DIA");

            AddItemWithTagSource("VIEW • CONTROLES DE BALANÇA • LFO", "RECEBIDO DIA KG - BALANÇA", "LFO_RECEBIDO_DIA_KG_BALANCA");
            AddItemWithTagSource("VIEW • CONTROLES DE BALANÇA • LFO", "RECEBIDO DIA KG - NOTA FISCAL", "LFO_RECEBIDO_DIA_KG_NF");
            AddItemWithTagSource("VIEW • CONTROLES DE BALANÇA • LFO", "QUANTIDADE DE CAMINHÕES DIA", "LFO_QUANTIDADE_CAMINHOES_DIA");

            AddItemWithTagSource("VIEW • CONTROLES DE BALANÇA • OLEO LUBRIFICANTE", "RECEBIDO DIA KG - BALANÇA", "LO_RECEBIDO_DIA_KG_BALANCA");
            AddItemWithTagSource("VIEW • CONTROLES DE BALANÇA • OLEO LUBRIFICANTE", "RECEBIDO DIA KG - NOTA FISCAL", "LO_RECEBIDO_DIA_KG_NF");
            AddItemWithTagSource("VIEW • CONTROLES DE BALANÇA • OLEO LUBRIFICANTE", "QUANTIDADE DE CAMINHÕES DIA", "LO_QUANTIDADE_CAMINHOES_DIA");

            AddItemWithTagSource("VIEW • CONTROLES DE BALANÇA • BORRA", "QUANTIDADE DE CAMINHÕES CARREGADOS", "BORRA,_QUANTIDADES_DE_CAMINHÕES_DESC.");
            AddItemWithTagSource("VIEW • CONTROLES DE BALANÇA • BORRA", "VOLUME CARREGADO", "BORRA_VOLUME_M3");
            AddItemWithTagSource("VIEW • CONTROLES DE BALANÇA • BORRA", "KG CARREGADO", "BORRA,_VOLUME_DESCARREGADO_(KG)");

            AddItemWithTagSource("VIEW • CONTROLES DE BALANÇA • OLEO USADO", "QUANTIDADE DE CAMINHÕES CARREGADOS", "LUBE_OIL_USED,_QUANTIDADES_DE_CAMINHÕES_DESC.");
            AddItemWithTagSource("VIEW • CONTROLES DE BALANÇA • OLEO USADO", "VOLUME CARREGADO", "LUBE_OIL_USED_VOLUME_M3");
            AddItemWithTagSource("VIEW • CONTROLES DE BALANÇA • OLEO USADO", "KG CARREGADO", "LUBE_OIL_USED,_VOLUME_DESCARREGADO_(KG)");

            // OUTRAS INFORMAÇÕES
            AddGroup("OUTRAS INFORMAÇÕES", new[] {
                "ACIDENTES SEM AFASTAMENTO",
                "ACIDENTES COM AFASTAMENTO",
                "DIAS SEM ACIDENTES AMBIENTAIS",
                "DIAS SEM ACIDENTES COM AFASTAMENTO"
            });

            // RESPONSÁVEIS
            AddItem("RESPONSAVEIS PELOS DADOS COLETADOS", "Supervisor", false);
            AddItem("RESPONSAVEIS PELOS DADOS COLETADOS", "Operador", false);

            foreach (var item in _allItems)
            {
                item.PropertyChanged += (s, e) =>
                {
                    if (e.PropertyName == nameof(MidnightReadingValue.IsFilled))
                    {
                        UpdateProgress();
                    }

                    if (_suppressChangeTracking)
                        return;

                    if (e.PropertyName == nameof(MidnightReadingValue.CurrentDayValue) ||
                        e.PropertyName == nameof(MidnightReadingValue.CurrentDayText))
                    {
                        if (s is MidnightReadingValue changedItem &&
                            e.PropertyName == nameof(MidnightReadingValue.CurrentDayValue))
                        {
                            RecalculateDifferenceForItem(changedItem);
                        }

                        _hasPendingChanges = true;
                    }
                };
            }
        }

        private static void RecalculateDifferenceForItem(MidnightReadingValue item)
        {
            if (!item.IsNumeric)
            {
                item.Difference = null;
                return;
            }

            item.Difference = MidnightRolloverHelper.CalculateDifference(
                item.CurrentDayValue,
                item.PreviousDayValue,
                item.Group,
                item.TagName);
        }

        private void AddItem(string group, string item, bool isNumeric = true, bool isCSV = false)
        {
            string tagName = SIGO.Core.Helpers.TagHelper.GetTagName(item);
            var newItem = new MidnightReadingValue 
            { 
                Group = group, 
                Item = item, 
                TagName = tagName,
                IsNumeric = isNumeric,
                IsCSV = isCSV
            };
            _allItems.Add(newItem);
        }

        private void AddItemWithTagSource(string group, string item, string tagSource, bool isNumeric = true, bool isCSV = false)
        {
            string tagName = SIGO.Core.Helpers.TagHelper.GetTagName(tagSource);
            var newItem = new MidnightReadingValue
            {
                Group = group,
                Item = item,
                TagName = tagName,
                IsNumeric = isNumeric,
                IsCSV = isCSV
            };
            _allItems.Add(newItem);
        }

        private void AddGroup(string group, string[] items, bool isCSV = false)
        {
            foreach (var i in items) AddItem(group, i, isCSV: isCSV);
        }

        private bool FilterLogic(object obj)
        {
            if (obj is MidnightReadingValue item)
            {
                if (string.IsNullOrWhiteSpace(_searchTerm))
                    return true;

                return item.Item?.IndexOf(_searchTerm, StringComparison.OrdinalIgnoreCase) >= 0
                    || item.Group?.IndexOf(_searchTerm, StringComparison.OrdinalIgnoreCase) >= 0;
            }

            return false;
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            _searchTerm = SearchBox.Text?.Trim() ?? string.Empty;
            _searchDebounceTimer.Stop();
            _searchDebounceTimer.Start();
        }

        private void SearchDebounceTimer_Tick(object? sender, EventArgs e)
        {
            _searchDebounceTimer.Stop();
            _filteredItemsView.Refresh();
        }

        private void UpdateProgress()
        {
            if (_allItems == null || ProgressBar == null || ProgressText == null) return;

            var manualItems = _allItems.Where(i => !i.IsReadOnly).ToList();
            int total = manualItems.Count;
            int filled = manualItems.Count(i => i.IsFilled);
            ProgressBar.Maximum = total;
            ProgressBar.Value = filled;
            ProgressText.Text = $"{filled} / {total} itens preenchidos";
        }



        private void ImportCSVButton_Click(object sender, RoutedEventArgs e)
        {
            var openFileDialog = new OpenFileDialog { Multiselect = true, Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*" };
            if (openFileDialog.ShowDialog() == true)
            {
                int count = 0;
                var db = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
                using (var trans = db?.BeginTransaction())
                {
                    try
                    {
                        foreach (string file in openFileDialog.FileNames)
                        {
                            ProcessOperationalCsv(file);
                            count++;
                        }
                        trans?.Commit();
                        UpdateProgress();
                        StatusMessage.Text = $"✓ {count} CSVs importados com sucesso!";
                    }
                    catch (Exception ex)
                    {
                        trans?.Rollback();
                        MessageBox.Show($"Erro durante a importação em lote: {ex.Message}");
                    }
                }
            }
        }

        private void ProcessOperationalCsv(string filePath)
        {
            string fileName = Path.GetFileName(filePath);
            var lines = File.ReadAllLines(filePath);
            if (lines.Length < 25) return;

            var midnightRow = lines.FirstOrDefault(l => l.Trim().StartsWith("23-24"));
            if (midnightRow == null) return;

            var parts = midnightRow.Split(',');
            if (parts.Length < 7) return;

            // Genset files logic
            var gensetMatch = System.Text.RegularExpressions.Regex.Match(fileName, @"Genset (\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (gensetMatch.Success)
            {
                int motorId = int.Parse(gensetMatch.Groups[1].Value);
                
                // DATA OPERACIONAL: Tenta extrair do nome do arquivo (ex: 02062026)
                DateTime operationalDate = ReadingDatePicker.SelectedDate ?? DateTime.Today; // Fallback
                var dateMatch = System.Text.RegularExpressions.Regex.Match(fileName, @"(\d{8})");
                if (dateMatch.Success && DateTime.TryParseExact(dateMatch.Value, "ddMMyyyy", null, DateTimeStyles.None, out DateTime dtName))
                {
                    operationalDate = dtName;
                }

                // Processar todas as 24 linhas horárias para o HISTÓRICO
                for (int h = 0; h < 24; h++)
                {
                    string hourRange = $"{h:D2}-{(h + 1):D2}";
                    var row = lines.FirstOrDefault(l => l.Trim().StartsWith(hourRange));
                    if (row != null)
                    {
                        var rowParts = row.Split(',');
                        if (rowParts.Length >= 7)
                        {
                            _historyRepository.SaveHourlyData(motorId, operationalDate, h,
                                TryParsePart(rowParts, 1), // Active kWh (Col 1)
                                TryParsePart(rowParts, 3), // Reactive kVArh (Col 3)
                                TryParsePart(rowParts, 5), // Fuel kg (Col 5 - S01)
                                null, null, null, null, null, // HMRs (não estão no CSV)
                                null, // Partidas (não estão no CSV)
                                TryParsePart(rowParts, 5), // Fluxômetro kg (Col 5)
                                null, null, // Nivel Carter, Lavagem
                                null, null, null, null // Status, Desc, Retorno, Lub
                            );
                        }
                    }
                }

                // Para o preenchimento da UI: Usar a última linha (23-24) acumulado (C)
                var lastRow = lines.FirstOrDefault(l => l.Trim().StartsWith("23-24"));
                if (lastRow != null)
                {
                    var lp = lastRow.Split(',');
                    if (lp.Length >= 7)
                    {
                        UpdateItemByTagCandidates(TryParsePart(lp, 2), GetUgCsvGenerationLabel(motorId), $"KWH {motorId}");
                        double? kgAcc = TryParsePart(lp, 6);
                        UpdateItemByTagCandidates(kgAcc, GetUgCsvFuelLabel(motorId), $"S01 {motorId}");
                        // Fluxômetro Engine removido da atualização automática (manual)
                    }
                }
                return;
            }

            // Common files logic
            var commonMatch = System.Text.RegularExpressions.Regex.Match(fileName, @"Common (\d)_5", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (commonMatch.Success)
            {
                int commonId = int.Parse(commonMatch.Groups[1].Value);
                DateTime operationalDate = ReadingDatePicker.SelectedDate ?? DateTime.Today;
                var dateMatch = System.Text.RegularExpressions.Regex.Match(fileName, @"(\d{8})");
                if (dateMatch.Success && DateTime.TryParseExact(dateMatch.Value, "ddMMyyyy", null, DateTimeStyles.None, out DateTime dtName))
                    operationalDate = dtName;

                // Mapeamento de Tags por arquivo Common
                var tagMappings = new Dictionary<string, (int act, int actAcc, int rea, int reaAcc)>();
                switch (commonId)
                {
                    case 1:
                        tagMappings.Add("BAA_901", (2, 3, 4, 5)); // kWh, kWh(C), kVArh, kVArh(C)
                        tagMappings.Add("BAO_901", (6, 7, 8, 9)); // MWh, MWh(C), MVArh, MVArh(C)
                        break;
                    case 2:
                        tagMappings.Add("BAA_902", (2, 3, 4, 5));
                        tagMappings.Add("BAO_902", (6, 7, 8, 9));
                        break;
                    case 3:
                        tagMappings.Add("BAA_903", (2, 3, 4, 5));
                        tagMappings.Add("BAO_903", (6, 7, 8, 9));
                        break;
                    case 4:
                        tagMappings.Add("BAA_904", (2, 3, 4, 5));
                        tagMappings.Add("BAO_904", (6, 7, 8, 9));
                        break;
                    case 5:
                        tagMappings.Add("BAE_901", (2, 3, 4, 5));
                        tagMappings.Add("AEB_901", (6, 7, 8, 9));
                        tagMappings.Add("PCA_901", (10, 11, -1, -1));
                        break;
                }

                // Salvar HISTÓRICO HORÁRIO (24 linhas)
                for (int h = 0; h < 24; h++)
                {
                    string hourRange = $"{h:D2}-{(h + 1):D2}";
                    var row = lines.FirstOrDefault(l => l.Trim().StartsWith(hourRange));
                    if (row == null) continue;
                    var rowParts = row.Split(',');

                    foreach (var mapping in tagMappings)
                    {
                        double? act = TryParsePart(rowParts, mapping.Value.act);
                        double? actAcc = TryParsePart(rowParts, mapping.Value.actAcc);
                        double? rea = mapping.Value.rea != -1 ? TryParsePart(rowParts, mapping.Value.rea) : null;
                        double? reaAcc = mapping.Value.reaAcc != -1 ? TryParsePart(rowParts, mapping.Value.reaAcc) : null;

                        // Se for kWh (BAA ou BAE no Common 5), converter para MWh para consistência se necessário? 
                        // O usuário disse: "Common CSVs (e.g., BAA 901... kWh). Incluído lógica para lidar com kWh dividindo por 1000".
                        // Farei a conversão nos logs horários também.
                        if (mapping.Key.StartsWith("BAA") || mapping.Key.StartsWith("BAE"))
                        {
                            act /= 1000;
                            actAcc /= 1000;
                        }

                        _historyRepository.SaveUtilityHourlyData(operationalDate, h, mapping.Key, act, actAcc, rea, reaAcc);
                    }
                }

                // Atualizar UI com o último acumulado (23-24)
                var lastRow = lines.FirstOrDefault(l => l.Trim().StartsWith("23-24"));
                if (lastRow != null)
                {
                    var lp = lastRow.Split(',');
                    switch (commonId)
                    {
                        case 1:
                            // BAA901: CSV coluna 3 traz kWh(C), campo pede MWh → dividir por 1000
                            UpdateItemByTagName(SIGO.Core.Helpers.TagHelper.GetTagName("BAA 901 Active energy, exported MWh"), TryParsePart(lp, 3) / 1000);
                            UpdateItemByTagName(SIGO.Core.Helpers.TagHelper.GetTagName("BAA 901 react.energy kVArh"), TryParsePart(lp, 5));
                            // BAO901: CSV coluna 7 já traz MWh(C) → usar direto
                            UpdateItemByTagName(SIGO.Core.Helpers.TagHelper.GetTagName("BAO 901 active energy, 01G1-A exported MWh"), TryParsePart(lp, 7));
                            UpdateItemByTagName(SIGO.Core.Helpers.TagHelper.GetTagName("BAO 901 react.energy MVArh"), TryParsePart(lp, 9));
                            break;
                        case 2:
                            // BAA902: kWh → MWh
                            UpdateItemByTagName(SIGO.Core.Helpers.TagHelper.GetTagName("BAA 902 Active energy, exported MWh"), TryParsePart(lp, 3) / 1000);
                            UpdateItemByTagName(SIGO.Core.Helpers.TagHelper.GetTagName("BAA 902 react.energy kVArh"), TryParsePart(lp, 5));
                            // BAO902: já em MWh
                            UpdateItemByTagName(SIGO.Core.Helpers.TagHelper.GetTagName("BAO 902 active energy, 01G1-B exported MWh"), TryParsePart(lp, 7));
                            UpdateItemByTagName(SIGO.Core.Helpers.TagHelper.GetTagName("BAO 902 react.energy MVArh"), TryParsePart(lp, 9));
                            break;
                        case 3:
                            // BAA903: kWh → MWh
                            UpdateItemByTagName(SIGO.Core.Helpers.TagHelper.GetTagName("BAA 903 Active energy, exported MWh"), TryParsePart(lp, 3) / 1000);
                            UpdateItemByTagName(SIGO.Core.Helpers.TagHelper.GetTagName("BAA 903 react.energy kVArh"), TryParsePart(lp, 5));
                            // BAO903: já em MWh
                            UpdateItemByTagName(SIGO.Core.Helpers.TagHelper.GetTagName("BAO 903 active energy, 01G2-A exported MWh"), TryParsePart(lp, 7));
                            UpdateItemByTagName(SIGO.Core.Helpers.TagHelper.GetTagName("BAO 903 react.energy MVArh"), TryParsePart(lp, 9));
                            break;
                        case 4:
                            // BAA904: kWh → MWh
                            UpdateItemByTagName(SIGO.Core.Helpers.TagHelper.GetTagName("BAA 904 Active energy, exported MWh"), TryParsePart(lp, 3) / 1000);
                            UpdateItemByTagName(SIGO.Core.Helpers.TagHelper.GetTagName("BAA 904 react.energy kVArh"), TryParsePart(lp, 5));
                            // BAO904: já em MWh
                            UpdateItemByTagName(SIGO.Core.Helpers.TagHelper.GetTagName("BAO 904 active energy, 01G2-B exported MWh"), TryParsePart(lp, 7));
                            UpdateItemByTagName(SIGO.Core.Helpers.TagHelper.GetTagName("BAO 904 react.energy MVArh"), TryParsePart(lp, 9));
                            break;
                        case 5:
                            // BAE901 (Alimentador Concessionaria): kWh → MWh
                            UpdateItemByTagName(SIGO.Core.Helpers.TagHelper.GetTagName("BAE 901 active energy (Alimentador Concessionaria), MWh"), TryParsePart(lp, 3) / 1000);
                            // AEE912 (AEB901): Common 5 já traz MWh(C) na coluna 7.
                            UpdateItemByTagName(SIGO.Core.Helpers.TagHelper.GetTagName("AEE 912 active energy, MWh AEB901 TELA WISE"), TryParsePart(lp, 7));
                            break;
                    }
                }
            }
        }

        private double? TryParsePart(string[] parts, int index)
        {
            if (index < parts.Length && double.TryParse(parts[index], NumberStyles.Any, CultureInfo.InvariantCulture, out double val))
                return val;
            return null;
        }


        private void UpdateItemByTagName(string tagName, double? value)
        {
            if (!value.HasValue) return;
            var item = _allItems.FirstOrDefault(i => i.TagName == tagName);
            if (item != null) item.CurrentDayValue = value;
        }

        private void UpdateItemByTagCandidates(double? value, params string[] tagSources)
        {
            if (!value.HasValue || tagSources == null || tagSources.Length == 0) return;

            foreach (var source in tagSources)
            {
                string tagName = SIGO.Core.Helpers.TagHelper.GetTagName(source);
                var item = _allItems.FirstOrDefault(i => i.TagName == tagName);
                if (item != null)
                {
                    item.CurrentDayValue = value;
                    return;
                }
            }
        }

        private static void EnsureOsmoseAliasInReadings(Dictionary<string, MidnightReadingValue> readings)
        {
            if (!readings.ContainsKey(OsmoseCanonicalTag) && readings.TryGetValue(OsmoseLegacyTag, out var legacy))
            {
                readings[OsmoseCanonicalTag] = legacy;
            }
        }

        private static void EnsureOsmoseAliasInTupleReadings(Dictionary<string, (double? num, string txt)> readings)
        {
            if (!readings.ContainsKey(OsmoseCanonicalTag) && readings.TryGetValue(OsmoseLegacyTag, out var legacy))
            {
                readings[OsmoseCanonicalTag] = legacy;
            }
        }

        private static void EnsureOsmoseAliasInNumericReadings(Dictionary<string, double?> readings)
        {
            if (!readings.ContainsKey(OsmoseCanonicalTag) && readings.TryGetValue(OsmoseLegacyTag, out var legacy))
            {
                readings[OsmoseCanonicalTag] = legacy;
            }
        }

        private async void SaveDraft_Click(object sender, RoutedEventArgs e)
        {
            if (_isSavingDraft || _isFinalizationInProgress)
            {
                return;
            }

            _isSavingDraft = true;
            SetActionButtonsEnabled(false);

            try
            {
                DateTime date = ReadingDatePicker.SelectedDate ?? DateTime.Today;
                await SaveDraftInternalAsync(date, triggerPreviewHydration: true, showUserFeedback: true);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao salvar rascunho: {ex.Message}");
            }
            finally
            {
                _isSavingDraft = false;
                SetActionButtonsEnabled(true);
            }
        }

        private Task SaveDraftInternalAsync(DateTime date, bool triggerPreviewHydration, bool showUserFeedback)
        {
            var operadorAtual = GetResponsibleItem("Operador")?.CurrentDayText?.Trim();
            if (!string.IsNullOrWhiteSpace(operadorAtual))
            {
                _appSettingsRepository.SaveFieldCollectionOperators(operadorAtual);
            }

            var (sessionId, _) = _repository.EnsureSession(date);
            _repository.SaveReadings(sessionId, _allItems);

            SaveGeneratorReadingsForPreview(date, sessionId);
            SaveGeneratorHistory(date);
            _hasPendingChanges = false;

            if (showUserFeedback)
            {
                StatusMessage.Text = "✓ Rascunho salvo com sucesso!";
                LastSaveTime.Text = $"Último salvamento: {DateTime.Now:HH:mm:ss}";
            }

            // Evita hidratação preview redundante quando estamos finalizando.
            if (triggerPreviewHydration)
            {
                _ = HydrateSnapshotInBackgroundAsync(date, isPreview: true);
            }

            return Task.CompletedTask;
        }

        private bool ConfirmarFinalizacao(bool hasBlankFields)
        {
            string mensagem = hasBlankFields
                ? "Existem campos em branco.\n\nDeseja confirmar a FINALIZAÇÃO E REGISTRO mesmo assim?"
                : "Confirma a FINALIZAÇÃO E REGISTRO do dia operacional?\n\nApós confirmar, os dados serão consolidados e a edição ficará bloqueada.";

            var resultado = MessageBox.Show(
                mensagem,
                "Confirmar Finalização",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No);

            return resultado == MessageBoxResult.Yes;
        }

        private void SetActionButtonsEnabled(bool enabled)
        {
            if (SaveDraftButton != null)
            {
                SaveDraftButton.IsEnabled = enabled;
            }

            if (FinalizeAndRegisterButton != null)
            {
                FinalizeAndRegisterButton.IsEnabled = enabled;
            }
        }

        /// <summary>
        /// Dispara a hidratação do Tabelão RDO em background.
        /// Não bloqueia a UI. Captura e loga quaisquer erros.
        /// </summary>
        private async Task HydrateSnapshotInBackgroundAsync(DateTime date, bool isPreview)
        {
            try
            {
                // Obtém DatabaseManager da mesma forma que o construtor da página
                var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
                if (dbManager == null) return;

                var snapshotService = new RdoSnapshotService(dbManager);
                await snapshotService.HydrateAllAsync(date, isPreview);

                System.Diagnostics.Debug.WriteLine(
                    $"[MidnightReading] Snapshot {date:dd/MM/yyyy} preview={isPreview} concluído.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[MidnightReading] Snapshot background error: {ex.Message}");
            }
        }



        private void ClearAll_Click(object sender, RoutedEventArgs e)
        {
            var result = MessageBox.Show("Deseja apagar também os dados já salvos no banco para este dia (Reset Total)?", 
                "Confirmar Limpeza", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);

            if (result == MessageBoxResult.Cancel) return;

            DateTime date = ReadingDatePicker.SelectedDate ?? DateTime.Today;

            if (result == MessageBoxResult.Yes)
            {
                // Limpa do Banco de Dados
                _repository.DeleteSession(date);
                _repository.EnsureSession(date); // Recria a sessão vazia
            }

            // Limpa da Interface UI
            foreach (var item in _allItems)
            {
                item.CurrentDayValue = null;
                item.CurrentDayText = null;
            }
            UpdateProgress();
            StatusMessage.Text = "✓ Dados limpos com sucesso.";
        }

        private void SaveGeneratorHistory(DateTime date)
        {
            for (int i = 1; i <= 20; i++)
            {
                // Coleta todos os campos de uma UG específica da coleção _allItems
                double? kwh = GetValueByAliases(GetUgCsvGenerationLabel(i), $"KWH {i}");
                double? kvarh = GetValue($"KVARH {i}");
                double? s01 = GetValueByAliases(GetUgCsvFuelLabel(i), $"S01 {i}");
                double? hmr = GetValueByAliases(GetUgHorimetroLabel(i), $"HMR {i}");
                double? engine = GetValueByAliases(GetUgPartidasLabel(i), $"Engine {i}");
                double? fluxKg = GetValue($"Fluxômetro Engine {i}");
                double? nivel = GetValue($"Nivel Carter DG {i}");
                double? motor = GetValueByAliases(GetUgLavagemLabel(i), $"MOTOR {i}");
                string? status = GetTextValue($"STATUS UG # {i:D2}");
                string? desc = GetTextValue($"DESCRIÇÃO DA INDISPONIBILIDADE UG # {i:D2}");
                string? retorno = GetTextValue($"PREVISÃO DE RETORNO UG # {i:D2}");
                double? lub = GetValue($"UG # {i:D2}");

                // Salva como "Hora 23" (representando o dado final do dia operacional)
                _historyRepository.SaveHourlyData(i, date, 23, 
                    kwh, kvarh, s01, 
                    hmr, null, null, null, null, // Mapeia HMR principal para hmr_1
                    (int?)engine, fluxKg, nivel, motor, 
                    status, desc, retorno, lub);
            }
        }

        private void SaveGeneratorReadingsForPreview(DateTime date, int sessionId)
        {
            var readings = new List<GeneratorReading>(20);

            decimal? ToDecimal(double? value)
            {
                return value.HasValue ? Convert.ToDecimal(value.Value) : null;
            }

            for (int i = 1; i <= 20; i++)
            {
                var reading = new GeneratorReading
                {
                    SessionId = sessionId,
                    GeneratorNumber = i,
                    Gen_kWh = ToDecimal(GetValueByAliases(GetUgCsvGenerationLabel(i), $"KWH {i}")),
                    Gen_kVArh = null,
                    HMR_1 = ToDecimal(GetValueByAliases(GetUgHorimetroLabel(i), $"HMR {i}")),
                    NumeroPartidas = (int?)GetValueByAliases(GetUgPartidasLabel(i), $"Engine {i}"),
                    Fluxometro_KG = ToDecimal(GetValue($"Fluxômetro Engine {i}")),
                    ConsumoCombustivel_S01 = ToDecimal(GetValueByAliases(GetUgCsvFuelLabel(i), $"S01 {i}")),
                    NivelCarter_CM = ToDecimal(GetValue($"Nivel Carter DG {i}")),
                    LavagemTurbina = ToDecimal(GetValueByAliases(GetUgLavagemLabel(i), $"MOTOR {i}")),
                    Status = GetTextValue($"STATUS UG # {i:D2}") ?? string.Empty,
                    DescricaoIndisponibilidade = GetTextValue($"DESCRIÇÃO DA INDISPONIBILIDADE UG # {i:D2}") ?? string.Empty,
                    PrevisaoRetorno = GetTextValue($"PREVISÃO DE RETORNO UG # {i:D2}") ?? string.Empty,
                    AbastecimentoLubOil_Litros = ToDecimal(GetValue($"COMPLETADO OLEO UG {i:D2}, LITROS"))
                        ?? ToDecimal(GetValue($"UG # {i:D2}"))
                };

                readings.Add(reading);
            }

            _generatorReadingRepository.SaveReadings(readings);
            int filled = readings.Count(r => r.Gen_kWh.HasValue || r.HMR_1.HasValue || r.ConsumoCombustivel_S01.HasValue || r.Fluxometro_KG.HasValue);
            System.Diagnostics.Debug.WriteLine($"[MidnightReading][SaveGeneratorReadingsForPreview] Data={date:dd/MM/yyyy} Session={sessionId} UGs={readings.Count} preenchidas={filled}");
        }

        private double? GetValue(string itemName)
        {
            string tag = SIGO.Core.Helpers.TagHelper.GetTagName(itemName);
            var value = _allItems.FirstOrDefault(i => i.TagName == tag)?.CurrentDayValue;

            if (value.HasValue)
            {
                return value;
            }

            if (tag == OsmoseLegacyTag)
            {
                return _allItems.FirstOrDefault(i => i.TagName == OsmoseCanonicalTag)?.CurrentDayValue;
            }

            return value;
        }

        private double? GetValueByAliases(params string[] itemNames)
        {
            if (itemNames == null || itemNames.Length == 0)
            {
                return null;
            }

            foreach (var itemName in itemNames)
            {
                var value = GetValue(itemName);
                if (value.HasValue)
                {
                    return value;
                }
            }

            return null;
        }

        private static string GetUgHorimetroLabel(int ugNumber) => $"Horimetro UG {ugNumber:D2}";
        private static string GetUgPartidasLabel(int ugNumber) => $"Nº de partidas UG {ugNumber:D2}";
        private static string GetUgLavagemLabel(int ugNumber) => $"horas para lavagem de TC UG{ugNumber:D2}";
        private static string GetUgCsvGenerationLabel(int ugNumber) => string.Format(CultureInfo.InvariantCulture, CsvGenerationHeaderFormat, ugNumber);
        private static string GetUgCsvFuelLabel(int ugNumber) => string.Format(CultureInfo.InvariantCulture, CsvFuelHeaderFormat, ugNumber);

        private string? GetTextValue(string itemName)
        {
            string tag = SIGO.Core.Helpers.TagHelper.GetTagName(itemName);
            var text = _allItems.FirstOrDefault(i => i.TagName == tag)?.CurrentDayText;

            if (!string.IsNullOrWhiteSpace(text))
            {
                return text;
            }

            if (tag == OsmoseLegacyTag)
            {
                return _allItems.FirstOrDefault(i => i.TagName == OsmoseCanonicalTag)?.CurrentDayText;
            }

            return text;
        }

        private Dictionary<string, double?> GetAutoDieselCalculatedValues(DateTime date)
        {
            var values = new Dictionary<string, double?>();

            try
            {
                var visaoDia = _dieselControleRepository.GetVisaoGeralDia(date);

                values[SIGO.Core.Helpers.TagHelper.GetTagName("TOTAL COMB. LFO (PELO FLUXÔMETRO), KG")] = GetDoubleFromDictionary(visaoDia, "TotalConsumoKg");
                values[SIGO.Core.Helpers.TagHelper.GetTagName("LFO TRANSFERIDO PARA CALDEIRA, KG*")] = GetDoubleFromDictionary(visaoDia, "CaldeiraConsumoKg");
                values[SIGO.Core.Helpers.TagHelper.GetTagName("LFO TRANSFERIDO PARA COMBATE A INCÊNDIO, KG*")] = GetDoubleFromDictionary(visaoDia, "IncendioConsumoKg");
                values[SIGO.Core.Helpers.TagHelper.GetTagName("LFO CONSUMIDO PELA CALDEIRA, KG*")] = GetDoubleFromDictionary(visaoDia, "CaldeiraConsumoKg");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MidnightReading] Erro ao calcular campos diesel automáticos: {ex.Message}");
            }

            return values;
        }

        private Dictionary<string, double?> GetAutoSafetyCalculatedValues()
        {
            var values = new Dictionary<string, double?>();

            try
            {
                var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
                if (dbManager == null) return values;

                var counters = new SafetyService(dbManager).GetCurrentCounters();

                values[SIGO.Core.Helpers.TagHelper.GetTagName("ACIDENTES SEM AFASTAMENTO")] = GetDoubleFromCounters(counters, "seg_acid_sem");
                values[SIGO.Core.Helpers.TagHelper.GetTagName("ACIDENTES COM AFASTAMENTO")] = GetDoubleFromCounters(counters, "seg_acid_com");
                values[SIGO.Core.Helpers.TagHelper.GetTagName("DIAS SEM ACIDENTES AMBIENTAIS")] = GetDoubleFromCounters(counters, "seg_dias_amb");
                values[SIGO.Core.Helpers.TagHelper.GetTagName("DIAS SEM ACIDENTES COM AFASTAMENTO")] = GetDoubleFromCounters(counters, "seg_dias_com");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MidnightReading] Erro ao carregar campos SSMA automáticos: {ex.Message}");
            }

            return values;
        }

        private static double? GetDoubleFromDictionary(Dictionary<string, object> source, string key)
        {
            if (!source.TryGetValue(key, out var raw) || raw == null || raw == DBNull.Value)
            {
                return 0d;
            }

            if (raw is decimal dec)
            {
                return Convert.ToDouble(dec);
            }

            if (raw is double dbl)
            {
                return dbl;
            }

            if (raw is float flt)
            {
                return flt;
            }

            return double.TryParse(raw.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : 0d;
        }

        private static double GetDoubleFromCounters(Dictionary<string, int> counters, string key)
        {
            return counters.TryGetValue(key, out var value) ? value : 0;
        }

        private void ApplyResponsaveisDefaults()
        {
            var supervisor = (_sessionManager.CurrentSession?.FullName ?? _sessionManager.CurrentSession?.Username ?? string.Empty).Trim();
            var operador = (_appSettingsRepository.GetFieldCollectionOperators() ?? string.Empty).Trim();

            var supervisorItem = GetResponsibleItem("Supervisor");
            if (supervisorItem != null && !string.IsNullOrWhiteSpace(supervisor))
            {
                supervisorItem.CurrentDayText = supervisor;
            }

            var operadorItem = GetResponsibleItem("Operador");
            if (operadorItem != null && !string.IsNullOrWhiteSpace(operador))
            {
                operadorItem.CurrentDayText = operador;
            }
        }

        private MidnightReadingValue? GetResponsibleItem(string label)
        {
            var tag = SIGO.Core.Helpers.TagHelper.GetTagName(label);
            return _allItems.FirstOrDefault(i => i.TagName == tag);
        }

        private void StartOperation_Click(object sender, RoutedEventArgs e)
        {
            if (!_requiresExplicitOperationalStart)
            {
                return;
            }

            var startDate = DateTime.Today;
            var confirmation = MessageBox.Show(
                $"Iniciar operação em {startDate:dd/MM/yyyy}?\n\n" +
                "Os módulos operacionais serão liberados para edição a partir desta data.",
                "Iniciar Operação",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirmation != MessageBoxResult.Yes)
            {
                return;
            }

            _repository.EnsureSession(startDate, 1);
            _repository.MarkOperationalStartCompleted(startDate);

            _requiresExplicitOperationalStart = false;
            ShowStartOperationButton = false;

            _isInternalChange = true;
            ReadingDatePicker.SelectedDate = startDate;
            _isInternalChange = false;

            LoadDateData(startDate);
            StatusMessage.Text = "✓ Operação iniciada. Edição liberada.";
        }

        private void Unlock_Click(object sender, RoutedEventArgs e)
        {
            DateTime date = ReadingDatePicker.SelectedDate ?? DateTime.Today;
            var session = _readingsGateway.GetSession(date);
            DateTime currentOperationalDate = _repository.GetCurrentOperationalDate();
            bool isCurrentOperationalDate = currentOperationalDate.Date == date.Date;

            if (session.sessionId == null)
            {
                // CASO 1: Sessão não existe (Data nova ou sem dados) -> Abrir Iniciação
                if (MessageBox.Show($"Deseja iniciar o preenchimento para a data {date:dd/MM/yyyy}?\n\nIsso criará um novo registro operacional.", 
                    "Iniciar Operação", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    _repository.EnsureSession(date, 1); // Cria a sessão
                    IsLocked = false;
                    LoadDateData(date); // Recarrega para obter o novo ID
                }
            }
            else
            {
                if (isCurrentOperationalDate)
                {
                    if (session.isCompleted)
                    {
                        _repository.SetSessionCompleted(date, false);
                    }

                    IsLocked = false;
                    UnlockButtonLabel = "🔓 INICIAR OPERAÇÃO";
                    return;
                }

                // CASO 2: Sessão existe e está finalizada -> Abrir Reabertura
                if (MessageBox.Show("Esta leitura já foi finalizada. Alterações podem impactar relatórios históricos.\n\nDeseja realmente reabrir para edição?", 
                    "Confirmar Desbloqueio", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    IsLocked = false;
                }
            }
        }

        private async void SaveAndComplete_Click(object sender, RoutedEventArgs e)
        {
            if (_isFinalizationInProgress)
            {
                StatusMessage.Text = "⏳ Finalização já está em andamento...";
                return;
            }

            bool hasBlankFields = _allItems.Any(i => !i.IsFilled);
            if (!ConfirmarFinalizacao(hasBlankFields))
            {
                return;
            }

            _isFinalizationInProgress = true;
            SetActionButtonsEnabled(false);
            StatusMessage.Text = "⏳ Finalizando e consolidando dados...";

            DateTime date = ReadingDatePicker.SelectedDate ?? DateTime.Today;

            try
            {
                // Evita retrabalho: só salva rascunho se houve alteração pendente.
                if (_hasPendingChanges)
                {
                    await SaveDraftInternalAsync(date, triggerPreviewHydration: false, showUserFeedback: false);
                }

                try
                {
                    // ETAPA 1: Garantir daily facts (snapshot das entradas operacionais)
                    _reposicaoOleoLubDiaRepository.EnsureDailyFactsForDate(date);
                    _reposicaoOilQamDiaRepository.EnsureDailyFactsForDate(date);
                    System.Diagnostics.Debug.WriteLine($"[MidnightReading] Daily facts garantidos para {date:yyyy-MM-dd}");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[MidnightReading] Erro ao garantir daily facts: {ex.Message}");
                    MessageBox.Show($"Erro ao garantir daily facts:\n{ex.Message}",
                        "Erro na Finalização", MessageBoxButton.OK, MessageBoxImage.Error);
                    return; // Interromper se falhar no snapshot
                }

                try
                {
                    // ETAPA 2: Arquivar para históricos consolidados
                    ArchiveControlTables(date);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[MidnightReading] Erro ao arquivar tabelas de controle: {ex.Message}");
                    MessageBox.Show($"Erro ao arquivar tabelas de controle:\n{ex.Message}",
                        "Erro na Finalização", MessageBoxButton.OK, MessageBoxImage.Error);
                }

                try
                {
                    // ETAPA 3: Injetar e Consolidar RDO (Background pre-processing)
                    // Usando a instância do DatabaseManager injetada
                    var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
                    if (dbManager == null)
                    {
                        throw new InvalidOperationException("DatabaseManager não inicializado para finalizar o dia operacional.");
                    }

                    // ETAPA 3a: Automação Segurança (SSMA)
                    try
                    {
                        var safetyService = new SafetyService(dbManager);
                        safetyService.IncrementDays(); // +1 dia sem acidentes
                        safetyService.PersistDailySnapshot(date); // Salva snapshot para o RDO
                        System.Diagnostics.Debug.WriteLine($"[MidnightReading] Automação SSMA executada para {date:yyyy-MM-dd}");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[MidnightReading] Erro na automação SSMA: {ex.Message}");
                    }

                    var migrator = new RdoPreCalculatedDataMigrator(dbManager);
                    await migrator.MigrateDateAsync(date);
                    System.Diagnostics.Debug.WriteLine($"[MidnightReading] Pré-cálculo diário do RDO executado com sucesso.");

                    // ETAPA 3b: Snapshot geral consolidado (Fases 3+4) — isPreview=false
                    await HydrateSnapshotInBackgroundAsync(date, isPreview: false);

                    // ETAPA 3c: Materializar artefatos consolidados (espelho HTML + facts por ID)
                    var materializationService = new RdoConsolidatedMaterializationService(dbManager);
                    await materializationService.MaterializeAsync(date);
                    System.Diagnostics.Debug.WriteLine($"[MidnightReading] Artefatos consolidados materializados com sucesso.");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[MidnightReading] Erro ao gerar pré-cálculos do RDO de background: {ex.Message}");
                    MessageBox.Show($"Falha ao consolidar dados para RDO/SADO:\n{ex.Message}\n\nA sessão permanecerá em preview para nova tentativa.",
                        "Erro na Finalização", MessageBoxButton.OK, MessageBoxImage.Error);
                    _repository.SetSessionCompleted(date, false);
                    IsLocked = false;
                    return;
                }

                // Marca a sessão como FINALIZADA no banco apenas após as etapas críticas concluírem
                _repository.SetSessionCompleted(date, true);
                IsLocked = true; // Bloqueia a tela após finalizar

                // Backup roda em background para não bloquear o operador no fechamento do dia.
                try
                {
                    var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
                    if (dbManager != null)
                    {
                        BackupStatusService.Instance.QueueBackup(dbManager, date);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[MidnightReading] Falha ao enfileirar backup em background: {ex.Message}");
                }

                StatusMessage.Text = "✓ Dados finalizados e registrados!";
                MessageBox.Show("Leituras registradas com sucesso e sessão finalizada.");


                // Virada de Data Operacional Automática
                DateTime? nextOperationalDate = _repository.GetOldestUncompletedSessionDate();
                DateTime nextDate = nextOperationalDate?.Date ?? date.AddDays(1);

                _isInternalChange = true;
                ReadingDatePicker.SelectedDate = nextDate;
                _isInternalChange = false;
                LoadDateData(nextDate);
            }
            finally
            {
                _isFinalizationInProgress = false;
                SetActionButtonsEnabled(true);
            }
        }

        private void EnergyUnitCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ComboBox energyUnitCombo && energyUnitCombo.SelectedIndex >= 0 && _unitsPreferences != null)
            {
                UnitsPreferences.EnergyUnit newUnit = energyUnitCombo.SelectedIndex == 0 
                    ? UnitsPreferences.EnergyUnit.MW 
                    : UnitsPreferences.EnergyUnit.kW;

                _unitsPreferences.EnergyUnitPreference = newUnit;
                _unitsPreferences.Save();

                System.Diagnostics.Debug.WriteLine($"[MidnightReading] Unidade de energia mudada para: {newUnit}");

                // Atualizar exibição dos valores na grid
                _filteredItemsView.Refresh();
            }
        }

        private void FuelUnitCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ComboBox fuelUnitCombo && fuelUnitCombo.SelectedIndex >= 0 && _unitsPreferences != null)
            {
                UnitsPreferences.FuelConsumptionUnit newUnit = fuelUnitCombo.SelectedIndex == 0
                    ? UnitsPreferences.FuelConsumptionUnit.kgMW
                    : UnitsPreferences.FuelConsumptionUnit.gkW;

                _unitsPreferences.FuelUnitPreference = newUnit;
                _unitsPreferences.Save();

                System.Diagnostics.Debug.WriteLine($"[MidnightReading] Unidade de combustível mudada para: {newUnit}");

                // Atualizar exibição dos valores na grid
                _filteredItemsView.Refresh();
            }
        }

        private void ArchiveControlTables(DateTime date)
        {
            try
            {
                _repOleoRepository.ArchiveByDate(date);
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Óleo lubrificante arquivado com sucesso");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Erro ao arquivar óleo lubrificante: {ex.Message}");
                // Continua mesmo se falhar - não bloqueia o processo
            }

            try
            {
                _abastecimentoDieselRepository.ArchiveByDate(date);
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Abastecimento diesel arquivado com sucesso");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Erro ao arquivar abastecimento diesel: {ex.Message}");
            }

            try
            {
                _dieselControleRepository.ArchiveAndLockByDate(date);
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Controle diesel tabular arquivado e bloqueado com sucesso");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Erro ao arquivar controle diesel tabular: {ex.Message}");
            }

            try
            {
                _reposicaoOilQamRepository.ArchiveByDate(date);
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Óleo QAM arquivado com sucesso");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Erro ao arquivar óleo QAM: {ex.Message}");
            }

            // Arquivar daily facts para históricos consolidados
            try
            {
                _reposicaoOleoLubDiaRepository.ArchiveByDate(date);
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Daily facts óleo lubrificante arquivados com sucesso");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Erro ao arquivar daily facts óleo: {ex.Message}");
            }

            try
            {
                _reposicaoOilQamDiaRepository.ArchiveByDate(date);
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Daily facts QAM arquivados com sucesso");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Erro ao arquivar daily facts QAM: {ex.Message}");
            }

            try
            {
                _repOleoRepository.LockByDate(date);
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Óleo lubrificante bloqueado com sucesso");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Erro ao bloquear óleo lubrificante: {ex.Message}");
            }

            try
            {
                _abastecimentoDieselRepository.LockByDate(date);
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Abastecimento diesel bloqueado com sucesso");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Erro ao bloquear abastecimento diesel: {ex.Message}");
            }

            try
            {
                _dieselControleRepository.ArchiveAndLockByDate(date);
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Controle diesel tabular bloqueado com sucesso");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Erro ao bloquear controle diesel tabular: {ex.Message}");
            }

            try
            {
                _reposicaoOilQamRepository.LockByDate(date);
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Óleo QAM bloqueado com sucesso");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ArchiveControlTables] Erro ao bloquear óleo QAM: {ex.Message}");
            }
        }

        private void MainSpreadsheetGrid_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Delete)
            {
                // Limpar campo ao pressionar Del
                if (MainSpreadsheetGrid.SelectedItem is MidnightReadingValue selectedItem)
                {
                    if (selectedItem.IsNumeric)
                    {
                        selectedItem.CurrentDayValue = null;
                    }
                    else
                    {
                        selectedItem.CurrentDayText = null;
                    }
                    e.Handled = true;
                }
            }
            else if (e.Key == System.Windows.Input.Key.Enter)
            {
                if (MoveToEditableInput(1))
                {
                    e.Handled = true;
                }
            }
            else if (e.Key == System.Windows.Input.Key.Up || e.Key == System.Windows.Input.Key.Down)
            {
                int direction = e.Key == System.Windows.Input.Key.Down ? 1 : -1;
                if (MoveToEditableInput(direction))
                {
                    e.Handled = true;
                }
            }
        }

        private bool MoveToEditableInput(int direction)
        {
            if (direction == 0 || _filteredItemsView == null)
            {
                return false;
            }

            var items = _filteredItemsView.Cast<MidnightReadingValue>().ToList();
            if (items.Count == 0)
            {
                return false;
            }

            var currentItem = MainSpreadsheetGrid.SelectedItem as MidnightReadingValue;
            int currentIndex = currentItem != null ? items.IndexOf(currentItem) : -1;

            for (int i = currentIndex + direction; i >= 0 && i < items.Count; i += direction)
            {
                var candidate = items[i];
                if (candidate.IsReadOnly || IsLocked)
                {
                    continue;
                }

                FocusCurrentDayInput(candidate);
                return true;
            }

            return false;
        }

        private void FocusCurrentDayInput(MidnightReadingValue item)
        {
            MainSpreadsheetGrid.SelectedItem = item;
            MainSpreadsheetGrid.CurrentCell = new DataGridCellInfo(item, CurrentDayColumn);
            MainSpreadsheetGrid.ScrollIntoView(item, CurrentDayColumn);
            MainSpreadsheetGrid.UpdateLayout();

            var row = MainSpreadsheetGrid.ItemContainerGenerator.ContainerFromItem(item) as DataGridRow;
            if (row == null)
            {
                return;
            }

            var textBox = FindVisualChild<TextBox>(row);
            if (textBox == null || textBox.IsReadOnly || !textBox.IsEnabled || textBox.Visibility != Visibility.Visible)
            {
                return;
            }

            textBox.Focus();
            textBox.SelectAll();

            Dispatcher.BeginInvoke(new Action(() =>
            {
                textBox.Focus();
                textBox.SelectAll();
            }), System.Windows.Threading.DispatcherPriority.Input);
        }

        private static TChild? FindVisualChild<TChild>(DependencyObject parent) where TChild : DependencyObject
        {
            if (parent == null)
            {
                return null;
            }

            int childrenCount = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < childrenCount; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is TChild typed)
                {
                    return typed;
                }

                var descendant = FindVisualChild<TChild>(child);
                if (descendant != null)
                {
                    return descendant;
                }
            }

            return null;
        }
    }
}
