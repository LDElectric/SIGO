using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SIGO.Core.Models;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.UI.Views
{
    public partial class ReposicaoOleoGeralPage : Page
    {
        private bool _redirectedToUnified;
        private RepOleoRepository _repository;
        private ObservableCollection<ReposicaoLOGeralRow> _rows = new();
        private DateTime _currentMonth;

        public ReposicaoOleoGeralPage()
        {
            InitializeComponent();

            Loaded += (_, __) =>
            {
                if (_redirectedToUnified) return;
                _redirectedToUnified = true;
                NavigationService?.Navigate(new ReposicaoOleoUnifiedPage());
            };

            var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
            if (dbManager == null) throw new InvalidOperationException("DatabaseManager não inicializado");
            _repository = new RepOleoRepository(dbManager);
            
            _currentMonth = DateTime.Today;
            MonthPicker.SelectedDate = _currentMonth;
            
            GeneralGrid.ItemsSource = _rows;
            LoadMonthData(_currentMonth);
        }

        private void MonthPicker_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (MonthPicker.SelectedDate.HasValue)
            {
                _currentMonth = MonthPicker.SelectedDate.Value;
                LoadMonthData(_currentMonth);
            }
        }

        private void Today_Click(object sender, RoutedEventArgs e)
        {
            _currentMonth = DateTime.Today;
            MonthPicker.SelectedDate = _currentMonth;
            LoadMonthData(_currentMonth);
        }

        private void LoadMonthData(DateTime month)
        {
            StatusText.Text = "Carregando...";
            _rows.Clear();

            var firstDay = new DateTime(month.Year, month.Month, 1);
            var daysInMonth = DateTime.DaysInMonth(month.Year, month.Month);

            // Buscar dados do banco para o mês
            var monthDataTable = _repository.GetByPeriodo(firstDay, firstDay.AddMonths(1).AddDays(-1));
            var monthData = _repository.DataTableToList(monthDataTable);

            // Gerar 31 linhas (algumas ficarão vazias se o mês tiver < 31 dias)
            for (int day = 1; day <= 31; day++)
            {
                var row = new ReposicaoLOGeralRow { Dia = day };

                if (day <= daysInMonth)
                {
                    var currentDate = new DateTime(month.Year, month.Month, day);
                    var dayRecords = monthData.Where(r => r.Data.Date == currentDate.Date).ToList();

                    // Preencher UG1..UG20 com dados do banco
                    for (int ug = 1; ug <= 20; ug++)
                    {
                        var record = dayRecords.FirstOrDefault(r => r.MotorNumero == ug);
                        row.SetUG(ug, (double?)record?.QuantidadeLitros);
                    }
                }

                _rows.Add(row);
            }

            UpdateTotals();
            StatusText.Text = $"✓ {daysInMonth} dias carregados";
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var firstDay = new DateTime(_currentMonth.Year, _currentMonth.Month, 1);
                var daysInMonth = DateTime.DaysInMonth(_currentMonth.Year, _currentMonth.Month);

                foreach (var row in _rows.Where(r => r.Dia <= daysInMonth))
                {
                    var currentDate = new DateTime(_currentMonth.Year, _currentMonth.Month, row.Dia);

                    for (int ug = 1; ug <= 20; ug++)
                    {
                        var quantity = row.GetUG(ug);
                        if (quantity.HasValue)
                        {
                            var record = new RepOleoLubrificante
                            {
                                Data = currentDate,
                                MotorNumero = ug,
                                QuantidadeLitros = (decimal)quantity.Value,
                                // Campos opcionais podem ser preenchidos na tela de detalhes
                                TipoOleo = "LO",
                                Validado = false
                            };

                            _repository.UpdateReposicao(record);
                        }
                    }
                }

                StatusText.Text = "✓ Dados salvos com sucesso!";
                MessageBox.Show("Dados salvos no banco de dados.", "Sucesso", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao salvar: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void GoToDetails_Click(object sender, RoutedEventArgs e)
        {
            // Navegar para a tela de detalhes
            NavigationService?.Navigate(new ReposicaoOleoDetalhePage());
        }

        private void UpdateTotals()
        {
            double total = 0;
            var daysInMonth = DateTime.DaysInMonth(_currentMonth.Year, _currentMonth.Month);

            foreach (var row in _rows.Where(r => r.Dia <= daysInMonth))
            {
                total += row.TotalGeral;
            }

            // Formatar limpo: 1.234,50 → 1.234,5
            string formatted = total.ToString("N1");
            formatted = formatted.TrimEnd('0').TrimEnd(',');
            MonthTotalText.Text = $"{formatted} L";
        }
    }

    // NOTA: Classes de modelo movidas para ReposicaoOleoUnifiedPage.xaml.cs
    // Esta página está deprecated - use ReposicaoOleoUnifiedPage
}
