using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SIGO.Core.Models;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.UI.Views
{
    public partial class DieselSupplyPage : Page
    {
        private readonly DatabaseManager _dbManager;
        private readonly DieselControleRepository _repository;
        private readonly MidnightReadingRepository _midnightReadingRepository;
        private readonly OperationalSettingsRepository _settingsRepository;
        private DateTime _operationalDate;
        private decimal _densidade;
        private bool _operationalStartPending;

        // ObservableCollections com ViewModels
        public ObservableCollection<CaldeiraViewModel> CaldeiraItems { get; set; }
        public ObservableCollection<BlackStartViewModel> BlackStartItems { get; set; }
        public ObservableCollection<IncendioViewModel> IncendioItems { get; set; }
        public ObservableCollection<LimpezaViewModel> LimpezaItems { get; set; }

        public DieselSupplyPage()
        {
            InitializeComponent();

            var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
            if (dbManager == null) throw new InvalidOperationException("DatabaseManager nao inicializado");
            _dbManager = dbManager;

            _repository = new DieselControleRepository(_dbManager);
            _midnightReadingRepository = new MidnightReadingRepository(_dbManager);
            _settingsRepository = new OperationalSettingsRepository(_dbManager);
            
            CaldeiraItems = new ObservableCollection<CaldeiraViewModel>();
            BlackStartItems = new ObservableCollection<BlackStartViewModel>();
            IncendioItems = new ObservableCollection<IncendioViewModel>();
            LimpezaItems = new ObservableCollection<LimpezaViewModel>();

            CaldeiraGrid.ItemsSource = CaldeiraItems;
            BlackStartGrid.ItemsSource = BlackStartItems;
            IncendioGrid.ItemsSource = IncendioItems;
            LimpezaGrid.ItemsSource = LimpezaItems;

            SyncToOperationalDate();
            LoadDensidade();
            LoadAllData();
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
                    StatusText.Text = "Operacao nao iniciada. Modo visualizacao.";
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
                StatusText.Text = $"Erro ao sincronizar: {ex.Message}";
                _operationalDate = DateTime.MinValue;
                _operationalStartPending = true;
                ApplyOperationalEditMode();
            }
        }

        private void ApplyOperationalEditMode()
        {
            bool canEdit = !_operationalStartPending;

            if (CaldeiraGrid != null) CaldeiraGrid.IsReadOnly = !canEdit;
            if (BlackStartGrid != null) BlackStartGrid.IsReadOnly = !canEdit;
            if (IncendioGrid != null) IncendioGrid.IsReadOnly = !canEdit;
            if (LimpezaGrid != null) LimpezaGrid.IsReadOnly = !canEdit;

            if (AddCaldeiraBtn != null) AddCaldeiraBtn.IsEnabled = canEdit;
            if (SaveCaldeiraBtn != null) SaveCaldeiraBtn.IsEnabled = canEdit;
            if (DeleteCaldeiraBtn != null) DeleteCaldeiraBtn.IsEnabled = canEdit;

            if (AddBlackStartBtn != null) AddBlackStartBtn.IsEnabled = canEdit;
            if (SaveBlackStartBtn != null) SaveBlackStartBtn.IsEnabled = canEdit;
            if (DeleteBlackStartBtn != null) DeleteBlackStartBtn.IsEnabled = canEdit;

            if (AddIncendioBtn != null) AddIncendioBtn.IsEnabled = canEdit;
            if (SaveIncendioBtn != null) SaveIncendioBtn.IsEnabled = canEdit;
            if (DeleteIncendioBtn != null) DeleteIncendioBtn.IsEnabled = canEdit;

            if (AddLimpezaBtn != null) AddLimpezaBtn.IsEnabled = canEdit;
            if (SaveLimpezaBtn != null) SaveLimpezaBtn.IsEnabled = canEdit;
            if (DeleteLimpezaBtn != null) DeleteLimpezaBtn.IsEnabled = canEdit;
        }

        private void LoadDensidade()
        {
            try
            {
                _densidade = Convert.ToDecimal(_settingsRepository.GetDensidadeLFOKgDm3());
            }
            catch
            {
                _densidade = 0.85m;
            }
        }

        private bool EnsureOperationalDateAvailable()
        {
            if (_operationalDate == DateTime.MinValue)
            {
                MessageBox.Show(
                    "Nao ha data operacional ativa para vincular os dados de diesel.\n\n" +
                    "Abra/Inicie a sessao em 'Leituras de Meia-Noite' e tente novamente.",
                    "Data Operacional Indisponivel",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return false;
            }

            return true;
        }

        private void LoadAllData()
        {
            LoadCaldeiraData();
            LoadBlackStartData();
            LoadIncendioData();
            LoadLimpezaData();
            LoadVisaoGeral();
        }

        private void LoadCaldeiraData()
        {
            try
            {
                CaldeiraItems.Clear();
                var data = _repository.GetCaldeiraByMonth(_operationalDate);
                
                decimal consumoAcumulado = 0m;
                
                foreach (var item in data.OrderBy(x => x.DataOperacional).ThenBy(x => x.Hora))
                {
                    var qtdFlux = (item.FluxometroFinal ?? 0) - (item.FluxometroInicial ?? 0);
                    var qtdRegua = (item.ReguaFinal ?? 0) - (item.ReguaInicial ?? 0);
                    
                    consumoAcumulado += qtdFlux;
                    
                    CaldeiraItems.Add(new CaldeiraViewModel
                    {
                        Model = item,
                        QuantidadeFluxometro = qtdFlux,
                        QuantidadeRegua = qtdRegua,
                        ConsumoAcumuladoLitros = consumoAcumulado,
                        ConsumoAcumuladoKg = consumoAcumulado * _densidade
                    });
                }
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Erro ao carregar caldeira: {ex.Message}";
            }
        }

        private void LoadBlackStartData()
        {
            try
            {
                BlackStartItems.Clear();
                var data = _repository.GetBlackStartByMonth(_operationalDate);
                
                decimal consumoAcumulado = 0m;
                
                var groupedByDate = data.GroupBy(x => x.DataOperacional.Date);
                
                foreach (var group in groupedByDate.OrderBy(g => g.Key))
                {
                    decimal consumoDia = 0m;
                    
                    foreach (var item in group.OrderBy(x => x.Hora))
                    {
                        var consumo = (item.FluxometroFinal ?? 0) - (item.FluxometroInicial ?? 0);
                        consumoDia += consumo;
                        consumoAcumulado += consumo;
                        
                        BlackStartItems.Add(new BlackStartViewModel
                        {
                            Model = item,
                            ConsumoTotalDiarioLitros = consumoDia,
                            ConsumoTotalDiarioKg = consumoDia * _densidade,
                            ConsumoAcumuladoLitros = consumoAcumulado,
                            ConsumoAcumuladoKg = consumoAcumulado * _densidade
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Erro ao carregar black start: {ex.Message}";
            }
        }

        private void LoadIncendioData()
        {
            try
            {
                IncendioItems.Clear();
                var data = _repository.GetIncendioByMonth(_operationalDate);
                
                decimal consumoAcumulado = 0m;
                
                var groupedByDate = data.GroupBy(x => x.DataOperacional.Date);
                
                foreach (var group in groupedByDate.OrderBy(g => g.Key))
                {
                    decimal consumoDia = 0m;
                    
                    foreach (var item in group.OrderBy(x => x.Hora))
                    {
                        var consumo = item.Consumido ?? 0;
                        consumoDia += consumo;
                        consumoAcumulado += consumo;
                        
                        IncendioItems.Add(new IncendioViewModel
                        {
                            Model = item,
                            ConsumoTotalDiarioLitros = consumoDia,
                            ConsumoTotalDiarioKg = consumoDia * _densidade,
                            ConsumoAcumuladoLitros = consumoAcumulado,
                            ConsumoAcumuladoKg = consumoAcumulado * _densidade
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Erro ao carregar incendio: {ex.Message}";
            }
        }

        private void LoadLimpezaData()
        {
            try
            {
                LimpezaItems.Clear();
                var data = _repository.GetLimpezaByMonth(_operationalDate);
                
                decimal consumoAcumulado = 0m;
                
                var groupedByDate = data.GroupBy(x => x.DataOperacional.Date);
                
                foreach (var group in groupedByDate.OrderBy(g => g.Key))
                {
                    decimal consumoDia = 0m;
                    
                    foreach (var item in group.OrderBy(x => x.Hora))
                    {
                        var consumo = item.Consumido ?? 0;
                        consumoDia += consumo;
                        consumoAcumulado += consumo;
                        
                        LimpezaItems.Add(new LimpezaViewModel
                        {
                            Model = item,
                            ConsumoTotalDiarioLitros = consumoDia,
                            ConsumoTotalDiarioKg = consumoDia * _densidade,
                            ConsumoAcumuladoLitros = consumoAcumulado,
                            ConsumoAcumuladoKg = consumoAcumulado * _densidade
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Erro ao carregar limpeza: {ex.Message}";
            }
        }

        private void LoadVisaoGeral()
        {
            try
            {
                var visao = _repository.GetVisaoGeralMes(_operationalDate);
                var culture = new CultureInfo("pt-BR");

                // Caldeira
                CaldeiraMediaL.Text = ((decimal)visao["CaldeiraMediaDiariaLitros"]).ToString("N2", culture);
                CaldeiraMediaKg.Text = ((decimal)visao["CaldeiraMediaDiariaKg"]).ToString("N2", culture);
                CaldeiraTotalL.Text = ((decimal)visao["CaldeiraConsumoLitros"]).ToString("N2", culture);
                CaldeiraTotalKg.Text = ((decimal)visao["CaldeiraConsumoKg"]).ToString("N2", culture);

                // Incendio
                IncendioMediaL.Text = ((decimal)visao["IncendioMediaDiariaLitros"]).ToString("N2", culture);
                IncendioMediaKg.Text = ((decimal)visao["IncendioMediaDiariaKg"]).ToString("N2", culture);
                IncendioTotalL.Text = ((decimal)visao["IncendioConsumoLitros"]).ToString("N2", culture);
                IncendioTotalKg.Text = ((decimal)visao["IncendioConsumoKg"]).ToString("N2", culture);

                // Black Start
                BlackStartMediaL.Text = ((decimal)visao["BlackStartMediaDiariaLitros"]).ToString("N2", culture);
                BlackStartMediaKg.Text = ((decimal)visao["BlackStartMediaDiariaKg"]).ToString("N2", culture);
                BlackStartTotalL.Text = ((decimal)visao["BlackStartConsumoLitros"]).ToString("N2", culture);
                BlackStartTotalKg.Text = ((decimal)visao["BlackStartConsumoKg"]).ToString("N2", culture);

                // Limpeza
                LimpezaMediaL.Text = ((decimal)visao["LimpezaMediaDiariaLitros"]).ToString("N2", culture);
                LimpezaMediaKg.Text = ((decimal)visao["LimpezaMediaDiariaKg"]).ToString("N2", culture);
                LimpezaTotalL.Text = ((decimal)visao["LimpezaConsumoLitros"]).ToString("N2", culture);
                LimpezaTotalKg.Text = ((decimal)visao["LimpezaConsumoKg"]).ToString("N2", culture);

                // Total Geral
                TotalGeralL.Text = ((decimal)visao["TotalConsumoLitros"]).ToString("N2", culture);
                TotalGeralKg.Text = ((decimal)visao["TotalConsumoKg"]).ToString("N2", culture);
                
                // Estoque Tanque
                EstoqueInicialDisplay.Text = ((decimal)visao["EstoqueTanqueInicial"]).ToString("N2", culture);
                EstoqueAtualDisplay.Text = ((decimal)visao["EstoqueTanqueAtual"]).ToString("N2", culture);
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Erro na visao geral: {ex.Message}";
            }
        }

        // Event Handlers - Caldeira
        private void AddCaldeira_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalDateAvailable()) return;

            CaldeiraItems.Add(new CaldeiraViewModel
            {
                Model = new DieselCaldeira
                {
                    DataOperacional = _operationalDate,
                    Hora = TimeSpan.Zero,
                    TimestampSistema = DateTime.Now,
                    IsLocked = false,
                    IsArchived = false
                }
            });
        }

        private void SaveCaldeira_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalDateAvailable()) return;

            try
            {
                foreach (var vm in CaldeiraItems)
                {
                    _repository.SaveCaldeira(vm.Model);
                }
                LoadAllData();
                StatusText.Text = "Caldeira salva com sucesso";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao salvar: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DeleteCaldeira_Click(object sender, RoutedEventArgs e)
        {
            var selected = CaldeiraGrid.SelectedItem as CaldeiraViewModel;
            if (selected != null && selected.Model.Id > 0)
            {
                var result = MessageBox.Show("Confirma exclusao?", "Confirmacao", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result == MessageBoxResult.Yes)
                {
                    try
                    {
                        _repository.DeleteCaldeira(selected.Model.Id);
                        LoadAllData();
                        StatusText.Text = "Registro excluido";
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Erro: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
        }

        // Event Handlers - Black Start
        private void AddBlackStart_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalDateAvailable()) return;

            BlackStartItems.Add(new BlackStartViewModel
            {
                Model = new DieselBlackStart
                {
                    DataOperacional = _operationalDate,
                    Hora = TimeSpan.Zero,
                    TimestampSistema = DateTime.Now,
                    IsLocked = false,
                    IsArchived = false
                }
            });
        }

        private void SaveBlackStart_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalDateAvailable()) return;

            try
            {
                foreach (var vm in BlackStartItems)
                {
                    _repository.SaveBlackStart(vm.Model);
                }
                LoadAllData();
                StatusText.Text = "Black Start salvo com sucesso";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DeleteBlackStart_Click(object sender, RoutedEventArgs e)
        {
            var selected = BlackStartGrid.SelectedItem as BlackStartViewModel;
            if (selected != null && selected.Model.Id > 0)
            {
                var result = MessageBox.Show("Confirma exclusao?", "Confirmacao", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result == MessageBoxResult.Yes)
                {
                    try
                    {
                        _repository.DeleteBlackStart(selected.Model.Id);
                        LoadAllData();
                        StatusText.Text = "Registro excluido";
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Erro: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
        }

        // Event Handlers - Incendio
        private void AddIncendio_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalDateAvailable()) return;

            IncendioItems.Add(new IncendioViewModel
            {
                Model = new DieselIncendio
                {
                    DataOperacional = _operationalDate,
                    Hora = TimeSpan.Zero,
                    TimestampSistema = DateTime.Now,
                    IsLocked = false,
                    IsArchived = false
                }
            });
        }

        private void SaveIncendio_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalDateAvailable()) return;

            try
            {
                foreach (var vm in IncendioItems)
                {
                    _repository.SaveIncendio(vm.Model);
                }
                LoadAllData();
                StatusText.Text = "Incendio salvo com sucesso";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DeleteIncendio_Click(object sender, RoutedEventArgs e)
        {
            var selected = IncendioGrid.SelectedItem as IncendioViewModel;
            if (selected != null && selected.Model.Id > 0)
            {
                var result = MessageBox.Show("Confirma exclusao?", "Confirmacao", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result == MessageBoxResult.Yes)
                {
                    try
                    {
                        _repository.DeleteIncendio(selected.Model.Id);
                        LoadAllData();
                        StatusText.Text = "Registro excluido";
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Erro: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
        }

        // Event Handlers - Limpeza
        private void AddLimpeza_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalDateAvailable()) return;

            LimpezaItems.Add(new LimpezaViewModel
            {
                Model = new DieselLimpeza
                {
                    DataOperacional = _operationalDate,
                    Hora = TimeSpan.Zero,
                    TimestampSistema = DateTime.Now,
                    IsLocked = false,
                    IsArchived = false
                }
            });
        }

        private void SaveLimpeza_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalDateAvailable()) return;

            try
            {
                foreach (var vm in LimpezaItems)
                {
                    _repository.SaveLimpeza(vm.Model);
                }
                LoadAllData();
                StatusText.Text = "Limpeza salva com sucesso";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DeleteLimpeza_Click(object sender, RoutedEventArgs e)
        {
            var selected = LimpezaGrid.SelectedItem as LimpezaViewModel;
            if (selected != null && selected.Model.Id > 0)
            {
                var result = MessageBox.Show("Confirma exclusao?", "Confirmacao", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result == MessageBoxResult.Yes)
                {
                    try
                    {
                        _repository.DeleteLimpeza(selected.Model.Id);
                        LoadAllData();
                        StatusText.Text = "Registro excluido";
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Erro: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
        }
    }

    // ViewModels
    public class CaldeiraViewModel : INotifyPropertyChanged
    {
        public DieselCaldeira Model { get; set; } = new DieselCaldeira();
        
        public DateTime DataOperacional
        {
            get => Model.DataOperacional;
            set { Model.DataOperacional = value; OnPropertyChanged(nameof(DataOperacional)); }
        }
        
        public TimeSpan Hora
        {
            get => Model.Hora;
            set { Model.Hora = value; OnPropertyChanged(nameof(Hora)); RecalculateFlux(); }
        }
        
        public decimal? FluxometroInicial
        {
            get => Model.FluxometroInicial;
            set { Model.FluxometroInicial = value; OnPropertyChanged(nameof(FluxometroInicial)); RecalculateFlux(); }
        }
        
        public decimal? FluxometroFinal
        {
            get => Model.FluxometroFinal;
            set { Model.FluxometroFinal = value; OnPropertyChanged(nameof(FluxometroFinal)); RecalculateFlux(); }
        }
        
        public decimal? ReguaInicial
        {
            get => Model.ReguaInicial;
            set { Model.ReguaInicial = value; OnPropertyChanged(nameof(ReguaInicial)); RecalculateRegua(); }
        }
        
        public decimal? ReguaFinal
        {
            get => Model.ReguaFinal;
            set { Model.ReguaFinal = value; OnPropertyChanged(nameof(ReguaFinal)); RecalculateRegua(); }
        }
        
        private decimal _quantidadeFluxometro;
        public decimal QuantidadeFluxometro
        {
            get => _quantidadeFluxometro;
            set { _quantidadeFluxometro = value; OnPropertyChanged(nameof(QuantidadeFluxometro)); }
        }
        
        private decimal _quantidadeRegua;
        public decimal QuantidadeRegua
        {
            get => _quantidadeRegua;
            set { _quantidadeRegua = value; OnPropertyChanged(nameof(QuantidadeRegua)); }
        }
        
        private decimal _consumoAcumuladoLitros;
        public decimal ConsumoAcumuladoLitros
        {
            get => _consumoAcumuladoLitros;
            set { _consumoAcumuladoLitros = value; OnPropertyChanged(nameof(ConsumoAcumuladoLitros)); }
        }
        
        private decimal _consumoAcumuladoKg;
        public decimal ConsumoAcumuladoKg
        {
            get => _consumoAcumuladoKg;
            set { _consumoAcumuladoKg = value; OnPropertyChanged(nameof(ConsumoAcumuladoKg)); }
        }
        
        private void RecalculateFlux()
        {
            QuantidadeFluxometro = (FluxometroFinal ?? 0) - (FluxometroInicial ?? 0);
        }
        
        private void RecalculateRegua()
        {
            QuantidadeRegua = (ReguaFinal ?? 0) - (ReguaInicial ?? 0);
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged(string name)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public class BlackStartViewModel : INotifyPropertyChanged
    {
        public DieselBlackStart Model { get; set; } = new DieselBlackStart();
        
        public DateTime DataOperacional
        {
            get => Model.DataOperacional;
            set { Model.DataOperacional = value; OnPropertyChanged(nameof(DataOperacional)); }
        }
        
        public TimeSpan Hora
        {
            get => Model.Hora;
            set { Model.Hora = value; OnPropertyChanged(nameof(Hora)); }
        }
        
        public decimal? FluxometroInicial
        {
            get => Model.FluxometroInicial;
            set { Model.FluxometroInicial = value; OnPropertyChanged(nameof(FluxometroInicial)); }
        }
        
        public decimal? FluxometroFinal
        {
            get => Model.FluxometroFinal;
            set { Model.FluxometroFinal = value; OnPropertyChanged(nameof(FluxometroFinal)); }
        }
        
        private decimal _consumoTotalDiarioLitros;
        public decimal ConsumoTotalDiarioLitros
        {
            get => _consumoTotalDiarioLitros;
            set { _consumoTotalDiarioLitros = value; OnPropertyChanged(nameof(ConsumoTotalDiarioLitros)); }
        }
        
        private decimal _consumoTotalDiarioKg;
        public decimal ConsumoTotalDiarioKg
        {
            get => _consumoTotalDiarioKg;
            set { _consumoTotalDiarioKg = value; OnPropertyChanged(nameof(ConsumoTotalDiarioKg)); }
        }
        
        private decimal _consumoAcumuladoLitros;
        public decimal ConsumoAcumuladoLitros
        {
            get => _consumoAcumuladoLitros;
            set { _consumoAcumuladoLitros = value; OnPropertyChanged(nameof(ConsumoAcumuladoLitros)); }
        }
        
        private decimal _consumoAcumuladoKg;
        public decimal ConsumoAcumuladoKg
        {
            get => _consumoAcumuladoKg;
            set { _consumoAcumuladoKg = value; OnPropertyChanged(nameof(ConsumoAcumuladoKg)); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged(string name)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public class IncendioViewModel : INotifyPropertyChanged
    {
        public DieselIncendio Model { get; set; } = new DieselIncendio();
        
        public DateTime DataOperacional
        {
            get => Model.DataOperacional;
            set { Model.DataOperacional = value; OnPropertyChanged(nameof(DataOperacional)); }
        }
        
        public TimeSpan Hora
        {
            get => Model.Hora;
            set { Model.Hora = value; OnPropertyChanged(nameof(Hora)); }
        }
        
        public decimal? Consumido
        {
            get => Model.Consumido;
            set { Model.Consumido = value; OnPropertyChanged(nameof(Consumido)); }
        }
        
        private decimal _consumoTotalDiarioLitros;
        public decimal ConsumoTotalDiarioLitros
        {
            get => _consumoTotalDiarioLitros;
            set { _consumoTotalDiarioLitros = value; OnPropertyChanged(nameof(ConsumoTotalDiarioLitros)); }
        }
        
        private decimal _consumoTotalDiarioKg;
        public decimal ConsumoTotalDiarioKg
        {
            get => _consumoTotalDiarioKg;
            set { _consumoTotalDiarioKg = value; OnPropertyChanged(nameof(ConsumoTotalDiarioKg)); }
        }
        
        private decimal _consumoAcumuladoLitros;
        public decimal ConsumoAcumuladoLitros
        {
            get => _consumoAcumuladoLitros;
            set { _consumoAcumuladoLitros = value; OnPropertyChanged(nameof(ConsumoAcumuladoLitros)); }
        }
        
        private decimal _consumoAcumuladoKg;
        public decimal ConsumoAcumuladoKg
        {
            get => _consumoAcumuladoKg;
            set { _consumoAcumuladoKg = value; OnPropertyChanged(nameof(ConsumoAcumuladoKg)); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged(string name)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public class LimpezaViewModel : INotifyPropertyChanged
    {
        public DieselLimpeza Model { get; set; } = new DieselLimpeza();
        
        public DateTime DataOperacional
        {
            get => Model.DataOperacional;
            set { Model.DataOperacional = value; OnPropertyChanged(nameof(DataOperacional)); }
        }
        
        public TimeSpan Hora
        {
            get => Model.Hora;
            set { Model.Hora = value; OnPropertyChanged(nameof(Hora)); }
        }
        
        public decimal? Consumido
        {
            get => Model.Consumido;
            set { Model.Consumido = value; OnPropertyChanged(nameof(Consumido)); }
        }
        
        public string Observacoes
        {
            get => Model.Observacoes;
            set { Model.Observacoes = value; OnPropertyChanged(nameof(Observacoes)); }
        }
        
        private decimal _consumoTotalDiarioLitros;
        public decimal ConsumoTotalDiarioLitros
        {
            get => _consumoTotalDiarioLitros;
            set { _consumoTotalDiarioLitros = value; OnPropertyChanged(nameof(ConsumoTotalDiarioLitros)); }
        }
        
        private decimal _consumoTotalDiarioKg;
        public decimal ConsumoTotalDiarioKg
        {
            get => _consumoTotalDiarioKg;
            set { _consumoTotalDiarioKg = value; OnPropertyChanged(nameof(ConsumoTotalDiarioKg)); }
        }
        
        private decimal _consumoAcumuladoLitros;
        public decimal ConsumoAcumuladoLitros
        {
            get => _consumoAcumuladoLitros;
            set { _consumoAcumuladoLitros = value; OnPropertyChanged(nameof(ConsumoAcumuladoLitros)); }
        }
        
        private decimal _consumoAcumuladoKg;
        public decimal ConsumoAcumuladoKg
        {
            get => _consumoAcumuladoKg;
            set { _consumoAcumuladoKg = value; OnPropertyChanged(nameof(ConsumoAcumuladoKg)); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged(string name)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
