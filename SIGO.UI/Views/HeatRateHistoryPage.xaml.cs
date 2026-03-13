using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SIGO.Data;
using SIGO.UI.Services;

namespace SIGO.UI.Views
{
    public partial class HeatRateHistoryPage : Page
    {
        private readonly DatabaseManager? _dbManager;
        private readonly HeatRateService? _heatRateService;

        public HeatRateHistoryPage()
        {
            InitializeComponent();
            _dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
            if (_dbManager != null)
            {
                _heatRateService = new HeatRateService(_dbManager);
            }
            
            // Set default dates
            DpEndDate.SelectedDate = DateTime.Today;
            DpStartDate.SelectedDate = DateTime.Today.AddDays(-7);
        }

        private void BtnSearch_Click(object sender, RoutedEventArgs e)
        {
            if (_heatRateService == null) return;

            DateTime? start = DpStartDate.SelectedDate;
            DateTime? end = DpEndDate.SelectedDate;

            if (!start.HasValue || !end.HasValue)
            {
                MessageBox.Show("Por favor, selecione um período válido.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (start > end)
            {
                MessageBox.Show("A data inicial não pode ser maior que a data final.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Get selected engines
            var selectedEngines = new List<string>();
            foreach (ListBoxItem item in LstEngines.SelectedItems)
            {
                var content = item.Content?.ToString();
                if (string.IsNullOrWhiteSpace(content))
                {
                    continue;
                }

                if (content == "Todos")
                {
                    selectedEngines.Clear();
                    selectedEngines.AddRange(new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", 
                                                     "UG1", "UG2", "UG3", "UG4", "UG5", "UG6", "UG7", "UG8", "UG9", "UG10" });
                    break;
                }
                selectedEngines.Add(content);
            }

            if (selectedEngines.Count == 0)
            {
                MessageBox.Show("Selecione pelo menos um motor.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                var history = _heatRateService.GetMotorHeatRateHistory(start.Value, end.Value, selectedEngines);
                DgHistory.ItemsSource = history;
                
                if (history.Count == 0)
                {
                    MessageBox.Show("Nenhum dado encontrado para o período e motores selecionados.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao buscar histórico: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
