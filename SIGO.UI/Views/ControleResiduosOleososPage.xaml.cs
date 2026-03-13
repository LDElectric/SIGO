using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SIGO.Core.Models;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.UI.Views
{
    public partial class ControleResiduosOleososPage : Page
    {
        private readonly DatabaseManager _dbManager;
        private readonly MidnightReadingRepository _midnightReadingRepository;
        private readonly ControleResiduosOleososRepository _repository;
        private DateTime _operationalDate;
        private bool _operationalStartPending;
        private List<ControleResiduoBorra> _borraMonthData = new();
        private List<ControleResiduoOleoUsado> _oleoMonthData = new();

        public ObservableCollection<BorraResiduoViewModel> BorraItems { get; set; }
        public ObservableCollection<OleoUsadoResiduoViewModel> OleoItems { get; set; }

        public ControleResiduosOleososPage()
        {
            InitializeComponent();

            var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
            if (dbManager == null) throw new InvalidOperationException("DatabaseManager não inicializado");
            _dbManager = dbManager;

            _midnightReadingRepository = new MidnightReadingRepository(_dbManager);
            _repository = new ControleResiduosOleososRepository(_dbManager);

            BorraItems = new ObservableCollection<BorraResiduoViewModel>();
            OleoItems = new ObservableCollection<OleoUsadoResiduoViewModel>();

            BorraGrid.ItemsSource = BorraItems;
            OleoGrid.ItemsSource = OleoItems;

            SyncToOperationalDate();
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
                StatusText.Text = $"Erro ao sincronizar: {ex.Message}";
                _operationalDate = DateTime.MinValue;
                _operationalStartPending = true;
                ApplyOperationalEditMode();
            }
        }

        private void ApplyOperationalEditMode()
        {
            bool canEdit = !_operationalStartPending;

            if (BorraGrid != null) BorraGrid.IsReadOnly = !canEdit;
            if (OleoGrid != null) OleoGrid.IsReadOnly = !canEdit;

            if (AddBorraBtn != null) AddBorraBtn.IsEnabled = canEdit;
            if (SaveBorraBtn != null) SaveBorraBtn.IsEnabled = canEdit;
            if (DeleteBorraBtn != null) DeleteBorraBtn.IsEnabled = canEdit;

            if (AddOleoBtn != null) AddOleoBtn.IsEnabled = canEdit;
            if (SaveOleoBtn != null) SaveOleoBtn.IsEnabled = canEdit;
            if (DeleteOleoBtn != null) DeleteOleoBtn.IsEnabled = canEdit;
        }

        private bool EnsureOperationalDateAvailable()
        {
            if (_operationalDate == DateTime.MinValue)
            {
                MessageBox.Show(
                    "Não há data operacional ativa para vincular os dados.\n\n" +
                    "Abra/Inicie a sessão em 'Leituras de Meia-Noite' e tente novamente.",
                    "Data Operacional Indisponível",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return false;
            }

            return true;
        }

        private void LoadAllData()
        {
            LoadBorraData();
            LoadOleoData();
            LoadVisaoGeral();
        }

        private void LoadBorraData()
        {
            try
            {
                BorraItems.Clear();
                var data = _repository.GetBorraByMonth(_operationalDate);
                _borraMonthData = data;

                foreach (var item in data.OrderBy(x => x.DataOperacional).ThenBy(x => x.Hora))
                {
                    BorraItems.Add(new BorraResiduoViewModel { Model = item });
                }
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Erro ao carregar borra: {ex.Message}";
            }
        }

        private void LoadOleoData()
        {
            try
            {
                OleoItems.Clear();
                var data = _repository.GetOleoUsadoByMonth(_operationalDate);
                _oleoMonthData = data;

                foreach (var item in data.OrderBy(x => x.DataOperacional).ThenBy(x => x.Hora))
                {
                    OleoItems.Add(new OleoUsadoResiduoViewModel { Model = item });
                }
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Erro ao carregar óleo usado: {ex.Message}";
            }
        }

        private void LoadVisaoGeral()
        {
            try
            {
                var resumo = _repository.GetResumo(_operationalDate);
                var culture = new CultureInfo("pt-BR");

                BorraDiaText.Text = resumo["BorraDia"].ToString("N2", culture);
                BorraMesText.Text = resumo["BorraMes"].ToString("N2", culture);
                OleoDiaText.Text = resumo["OleoUsadoDia"].ToString("N2", culture);
                OleoMesText.Text = resumo["OleoUsadoMes"].ToString("N2", culture);

                RenderMonthlyMovementLines(BorraMovementsPanel, _borraMonthData.Select(x => (x.DataOperacional.Date, x.VolumeDescarregado ?? 0m)).ToList());
                RenderMonthlyMovementLines(OleoMovementsPanel, _oleoMonthData.Select(x => (x.DataOperacional.Date, x.VolumeDescarregado ?? 0m)).ToList());
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Erro na visão geral: {ex.Message}";
            }
        }

        private void RenderMonthlyMovementLines(StackPanel panel, List<(DateTime Data, decimal Volume)> entries)
        {
            panel.Children.Clear();
            var ptBr = new CultureInfo("pt-BR");

            var grouped = entries
                .GroupBy(x => x.Data)
                .Select(g => new { Data = g.Key, Volume = g.Sum(x => x.Volume) })
                .Where(x => x.Volume > 0m)
                .OrderBy(x => x.Data)
                .ToList();

            if (!grouped.Any())
            {
                panel.Children.Add(new TextBlock
                {
                    Text = "Sem descarregamento no mês.",
                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6B7280")),
                    FontSize = 11
                });
                return;
            }

            foreach (var item in grouped)
            {
                panel.Children.Add(new TextBlock
                {
                    Text = $"{item.Data:dd/MM/yyyy}   {item.Volume.ToString("N2", ptBr)} m³",
                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#111827")),
                    FontSize = 11,
                    Margin = new Thickness(0, 0, 0, 4)
                });
            }
        }

        private void AddBorra_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalDateAvailable()) return;

            BorraItems.Add(new BorraResiduoViewModel
            {
                Model = new ControleResiduoBorra
                {
                    DataOperacional = _operationalDate,
                    Hora = TimeSpan.Zero,
                    TimestampSistema = DateTime.Now,
                    IsLocked = false,
                    IsArchived = false
                }
            });
        }

        private void SaveBorra_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalDateAvailable()) return;

            try
            {
                foreach (var vm in BorraItems)
                {
                    _repository.SaveBorra(vm.Model);
                }

                LoadAllData();
                StatusText.Text = "Controle de borra salvo com sucesso";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao salvar borra: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DeleteBorra_Click(object sender, RoutedEventArgs e)
        {
            var selected = BorraGrid.SelectedItem as BorraResiduoViewModel;
            if (selected == null) return;

            if (selected.Model.Id <= 0)
            {
                BorraItems.Remove(selected);
                StatusText.Text = "Registro removido";
                return;
            }

            var result = MessageBox.Show("Confirma exclusão?", "Confirmação", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;

            try
            {
                _repository.DeleteBorra(selected.Model.Id);
                LoadAllData();
                StatusText.Text = "Registro excluído";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao excluir borra: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void AddOleo_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalDateAvailable()) return;

            OleoItems.Add(new OleoUsadoResiduoViewModel
            {
                Model = new ControleResiduoOleoUsado
                {
                    DataOperacional = _operationalDate,
                    Hora = TimeSpan.Zero,
                    TimestampSistema = DateTime.Now,
                    IsLocked = false,
                    IsArchived = false
                }
            });
        }

        private void SaveOleo_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalDateAvailable()) return;

            try
            {
                foreach (var vm in OleoItems)
                {
                    _repository.SaveOleoUsado(vm.Model);
                }

                LoadAllData();
                StatusText.Text = "Controle de óleo usado salvo com sucesso";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao salvar óleo usado: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DeleteOleo_Click(object sender, RoutedEventArgs e)
        {
            var selected = OleoGrid.SelectedItem as OleoUsadoResiduoViewModel;
            if (selected == null) return;

            if (selected.Model.Id <= 0)
            {
                OleoItems.Remove(selected);
                StatusText.Text = "Registro removido";
                return;
            }

            var result = MessageBox.Show("Confirma exclusão?", "Confirmação", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;

            try
            {
                _repository.DeleteOleoUsado(selected.Model.Id);
                LoadAllData();
                StatusText.Text = "Registro excluído";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao excluir óleo usado: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    public class BorraResiduoViewModel : INotifyPropertyChanged
    {
        public ControleResiduoBorra Model { get; set; } = new ControleResiduoBorra();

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

        public decimal? ReguaInicial
        {
            get => Model.ReguaInicial;
            set
            {
                Model.ReguaInicial = value;
                RecalculateVolume();
                OnPropertyChanged(nameof(ReguaInicial));
            }
        }

        public decimal? ReguaFinal
        {
            get => Model.ReguaFinal;
            set
            {
                Model.ReguaFinal = value;
                RecalculateVolume();
                OnPropertyChanged(nameof(ReguaFinal));
            }
        }

        public decimal? VolumeDescarregado
        {
            get => Model.VolumeDescarregado;
            set
            {
                Model.VolumeDescarregado = value;
                OnPropertyChanged(nameof(VolumeDescarregado));
            }
        }

        private void RecalculateVolume()
        {
            var volume = Math.Abs((ReguaFinal ?? 0m) - (ReguaInicial ?? 0m));
            VolumeDescarregado = volume;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public class OleoUsadoResiduoViewModel : INotifyPropertyChanged
    {
        public ControleResiduoOleoUsado Model { get; set; } = new ControleResiduoOleoUsado();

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

        public decimal? ReguaInicial
        {
            get => Model.ReguaInicial;
            set
            {
                Model.ReguaInicial = value;
                RecalculateVolume();
                OnPropertyChanged(nameof(ReguaInicial));
            }
        }

        public decimal? ReguaFinal
        {
            get => Model.ReguaFinal;
            set
            {
                Model.ReguaFinal = value;
                RecalculateVolume();
                OnPropertyChanged(nameof(ReguaFinal));
            }
        }

        public decimal? VolumeDescarregado
        {
            get => Model.VolumeDescarregado;
            set
            {
                Model.VolumeDescarregado = value;
                OnPropertyChanged(nameof(VolumeDescarregado));
            }
        }

        private void RecalculateVolume()
        {
            var volume = Math.Abs((ReguaFinal ?? 0m) - (ReguaInicial ?? 0m));
            VolumeDescarregado = volume;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
