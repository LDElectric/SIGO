using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.UI.Views
{
    public partial class HistoricosUnificadosPage : Page
    {
        private HistoricoKwhRepository? _kwhRepo;
        private HistoricoHorimetroRepository? _horimetroRepo;
        private HistoricoFluxometroRepository? _fluxometroRepo;
        private HistoricoTanquesRepository? _tanquesRepo;
        private HistoricoBaaRepository? _baaRepo;
        private HistoricoBaoRepository? _baoRepo;
        private HistoricoAebRepository? _aebRepo;
        private HistoricoSeparadorasRepository? _separadorasRepo;
        
        private string _currentTipoHistorico = "";
        private DateTime _dataInicio;
        private DateTime _dataFim;

        public HistoricosUnificadosPage()
        {
            InitializeComponent();
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
            if (dbManager == null) 
                throw new InvalidOperationException("DatabaseManager não inicializado");

            _kwhRepo = new HistoricoKwhRepository(dbManager);
            _horimetroRepo = new HistoricoHorimetroRepository(dbManager);
            _fluxometroRepo = new HistoricoFluxometroRepository(dbManager);
            _tanquesRepo = new HistoricoTanquesRepository(dbManager);
            _baaRepo = new HistoricoBaaRepository(dbManager);
            _baoRepo = new HistoricoBaoRepository(dbManager);
            _aebRepo = new HistoricoAebRepository(dbManager);
            _separadorasRepo = new HistoricoSeparadorasRepository(dbManager);

            _dataInicio = DateTime.Today.AddMonths(-1);
            _dataFim = DateTime.Today;

            DataInicioPicker.SelectedDate = _dataInicio;
            DataFimPicker.SelectedDate = _dataFim;
        }

        #region === SELEÇÃO DE TIPO ===

        private void TipoKWH_Click(object sender, RoutedEventArgs e)
        {
            _currentTipoHistorico = "KWH";
            CarregarKWH();
        }

        private void TipoHorimetro_Click(object sender, RoutedEventArgs e)
        {
            _currentTipoHistorico = "HORIMETRO";
            CarregarHorimetro();
        }

        private void TipoFluxometro_Click(object sender, RoutedEventArgs e)
        {
            _currentTipoHistorico = "FLUXOMETRO";
            CarregarFluxometro();
        }

        private void TipoTanques_Click(object sender, RoutedEventArgs e)
        {
            _currentTipoHistorico = "TANQUES";
            CarregarTanques();
        }

        private void TipoBAA_Click(object sender, RoutedEventArgs e)
        {
            _currentTipoHistorico = "BAA";
            CarregarBAA();
        }

        private void TipoBAO_Click(object sender, RoutedEventArgs e)
        {
            _currentTipoHistorico = "BAO";
            CarregarBAO();
        }

        private void TipoAEB_Click(object sender, RoutedEventArgs e)
        {
            _currentTipoHistorico = "AEB";
            CarregarAEB();
        }

        private void TipoSeparadoras_Click(object sender, RoutedEventArgs e)
        {
            _currentTipoHistorico = "SEPARADORAS";
            CarregarSeparadoras();
        }

        #endregion

        #region === CARREGAMENTO POR TIPO ===

        private void CarregarKWH()
        {
            try
            {
                StatusText.Text = "Carregando KWH...";
                LimparColunas();
                MontarFiltrosKWH();

                var dataTable = _kwhRepo!.GetAllByPeriod(_dataInicio, _dataFim);
                HistoricoGrid.ItemsSource = dataTable.DefaultView;

                if (HistoricoGrid.Columns.Count == 0)
                {
                    AdicionarColuna("data_operacional", "DATA", 100);
                    AdicionarColuna("ug_numero", "UG", 50);
                    AdicionarColuna("leitura_inicial_kwh", "INIC. (kwh)", 120, "N2");
                    AdicionarColuna("leitura_final_kwh", "FINAL (kwh)", 120, "N2");
                    AdicionarColuna("kwh_gerado", "KWH GER.", 120, "N2");
                    AdicionarColuna("periodo_minutos", "PERIODO (min)", 120);
                    AdicionarColuna("status", "STATUS", 100);
                    AdicionarColuna("observacoes", "OBS.", 200);
                }

                StatusText.Text = $"✓ {dataTable.Rows.Count} registros carregados";
            }
            catch (Exception ex)
            {
                StatusText.Text = $"❌ Erro: {ex.Message}";
            }
        }

        private void CarregarHorimetro()
        {
            try
            {
                StatusText.Text = "Carregando Horimetro...";
                LimparColunas();
                MontarFiltrosHorimetro();

                var dataTable = _horimetroRepo!.GetAllByPeriod(_dataInicio, _dataFim);
                HistoricoGrid.ItemsSource = dataTable.DefaultView;

                if (HistoricoGrid.Columns.Count == 0)
                {
                    AdicionarColuna("data_operacional", "DATA", 100);
                    AdicionarColuna("ug_numero", "UG", 50);
                    AdicionarColuna("leitura_inicial_horas", "INIC. (horas)", 130, "N2");
                    AdicionarColuna("leitura_final_horas", "FINAL (horas)", 130, "N2");
                    AdicionarColuna("horas_operacao", "HORAS OP.", 120, "N2");
                    AdicionarColuna("status", "STATUS", 100);
                    AdicionarColuna("observacoes", "OBS.", 200);
                }

                StatusText.Text = $"✓ {dataTable.Rows.Count} registros carregados";
            }
            catch (Exception ex)
            {
                StatusText.Text = $"❌ Erro: {ex.Message}";
            }
        }

        private void CarregarFluxometro()
        {
            try
            {
                StatusText.Text = "Carregando Fluxometro...";
                LimparColunas();
                MontarFiltrosFluxometro();

                var dataTable = _fluxometroRepo!.GetByUGAndPeriod(null, "Óleo", _dataInicio, _dataFim);
                HistoricoGrid.ItemsSource = dataTable.DefaultView;

                if (HistoricoGrid.Columns.Count == 0)
                {
                    AdicionarColuna("data_operacional", "DATA", 100);
                    AdicionarColuna("ug_numero", "UG", 50);
                    AdicionarColuna("tipo_fluxometro", "TIPO", 80);
                    AdicionarColuna("leitura_inicial_m3", "INIC. (m³)", 120, "N3");
                    AdicionarColuna("leitura_final_m3", "FINAL (m³)", 120, "N3");
                    AdicionarColuna("volume_fornecido_m3", "VOL. (m³)", 120, "N3");
                    AdicionarColuna("volume_fornecido_l", "VOL. (L)", 120, "N2");
                    AdicionarColuna("status", "STATUS", 100);
                }

                StatusText.Text = $"✓ {dataTable.Rows.Count} registros carregados";
            }
            catch (Exception ex)
            {
                StatusText.Text = $"❌ Erro: {ex.Message}";
            }
        }

        private void CarregarTanques()
        {
            try
            {
                StatusText.Text = "Carregando Tanques...";
                LimparColunas();
                MontarFiltrosTanques();

                var dataTable = _tanquesRepo!.GetByTipoAndPeriod("Óleo", _dataInicio, _dataFim);
                HistoricoGrid.ItemsSource = dataTable.DefaultView;

                if (HistoricoGrid.Columns.Count == 0)
                {
                    AdicionarColuna("data_operacional", "DATA", 100);
                    AdicionarColuna("tanque_id", "TANQUE", 150);
                    AdicionarColuna("tanque_tipo", "TIPO", 100);
                    AdicionarColuna("leitura_anterior_l", "ANTERIOR (L)", 130, "N2");
                    AdicionarColuna("leitura_atual_l", "ATUAL (L)", 130, "N2");
                    AdicionarColuna("quantidade_consumida_l", "CONSUMIDA (L)", 140, "N2");
                    AdicionarColuna("nivel_percentual", "NÍVEL (%)", 100);
                    AdicionarColuna("status", "STATUS", 100);
                }

                StatusText.Text = $"✓ {dataTable.Rows.Count} registros carregados";
            }
            catch (Exception ex)
            {
                StatusText.Text = $"❌ Erro: {ex.Message}";
            }
        }

        private void CarregarBAA()
        {
            try
            {
                StatusText.Text = "Carregando BAA...";
                LimparColunas();

                var dataTable = _baaRepo!.GetByPeriod(_dataInicio, _dataFim);
                HistoricoGrid.ItemsSource = dataTable.DefaultView;

                if (HistoricoGrid.Columns.Count == 0)
                {
                    AdicionarColuna("data_operacional", "DATA", 100);
                    AdicionarColuna("equipamento_id", "EQUIPAMENTO", 120);
                    AdicionarColuna("leitura_inicial_m3", "INIC. (m³)", 120, "N3");
                    AdicionarColuna("leitura_final_m3", "FINAL (m³)", 120, "N3");
                    AdicionarColuna("volume_bombeado_m3", "BOMBEADO (m³)", 140, "N3");
                    AdicionarColuna("pressao_inicial_bar", "PRESS. IN. (bar)", 140, "N2");
                    AdicionarColuna("pressao_final_bar", "PRESS. FIN. (bar)", 140, "N2");
                    AdicionarColuna("tempo_funcionamento_minutos", "TEMPO (min)", 120);
                    AdicionarColuna("status", "STATUS", 100);
                }

                StatusText.Text = $"✓ {dataTable.Rows.Count} registros carregados";
            }
            catch (Exception ex)
            {
                StatusText.Text = $"❌ Erro: {ex.Message}";
            }
        }

        private void CarregarBAO()
        {
            try
            {
                StatusText.Text = "Carregando BAO...";
                LimparColunas();

                var dataTable = _baoRepo!.GetByPeriod(_dataInicio, _dataFim);
                HistoricoGrid.ItemsSource = dataTable.DefaultView;

                if (HistoricoGrid.Columns.Count == 0)
                {
                    AdicionarColuna("data_operacional", "DATA", 100);
                    AdicionarColuna("equipamento_id", "EQUIPAMENTO", 120);
                    AdicionarColuna("leitura_inicial_m3", "INIC. (m³)", 120, "N3");
                    AdicionarColuna("leitura_final_m3", "FINAL (m³)", 120, "N3");
                    AdicionarColuna("volume_bombeado_m3", "BOMBEADO (m³)", 140, "N3");
                    AdicionarColuna("pressao_inicial_bar", "PRESS. IN. (bar)", 140, "N2");
                    AdicionarColuna("pressao_final_bar", "PRESS. FIN. (bar)", 140, "N2");
                    AdicionarColuna("tempo_funcionamento_minutos", "TEMPO (min)", 120);
                    AdicionarColuna("status", "STATUS", 100);
                }

                StatusText.Text = $"✓ {dataTable.Rows.Count} registros carregados";
            }
            catch (Exception ex)
            {
                StatusText.Text = $"❌ Erro: {ex.Message}";
            }
        }

        private void CarregarAEB()
        {
            try
            {
                StatusText.Text = "Carregando AEB...";
                LimparColunas();

                var dataTable = _aebRepo!.GetByPeriod(_dataInicio, _dataFim);
                HistoricoGrid.ItemsSource = dataTable.DefaultView;

                if (HistoricoGrid.Columns.Count == 0)
                {
                    AdicionarColuna("data_operacional", "DATA", 100);
                    AdicionarColuna("equipamento_id", "EQUIPAMENTO", 120);
                    AdicionarColuna("leitura_inicial_m3", "INIC. (m³)", 120, "N3");
                    AdicionarColuna("leitura_final_m3", "FINAL (m³)", 120, "N3");
                    AdicionarColuna("volume_ar_m3", "VOLUME (m³)", 120, "N3");
                    AdicionarColuna("pressao_inicial_bar", "PRESS. IN. (bar)", 140, "N2");
                    AdicionarColuna("pressao_final_bar", "PRESS. FIN. (bar)", 140, "N2");
                    AdicionarColuna("tempo_funcionamento_minutos", "TEMPO (min)", 120);
                    AdicionarColuna("status", "STATUS", 100);
                }

                StatusText.Text = $"✓ {dataTable.Rows.Count} registros carregados";
            }
            catch (Exception ex)
            {
                StatusText.Text = $"❌ Erro: {ex.Message}";
            }
        }

        private void CarregarSeparadoras()
        {
            try
            {
                StatusText.Text = "Carregando Separadoras...";
                LimparColunas();

                var dataTable = _separadorasRepo!.GetAllByPeriod(_dataInicio, _dataFim);
                HistoricoGrid.ItemsSource = dataTable.DefaultView;

                if (HistoricoGrid.Columns.Count == 0)
                {
                    AdicionarColuna("data_operacional", "DATA", 100);
                    AdicionarColuna("separadora_id", "SEPARADORA", 100);
                    AdicionarColuna("tipo_separadora", "TIPO", 100);
                    AdicionarColuna("tempo_operacao_minutos", "TEMPO (min)", 120);
                    AdicionarColuna("volume_processado_l", "PROCES. (L)", 120, "N2");
                    AdicionarColuna("volume_descarte_l", "DESCARTE (L)", 120, "N2");
                    AdicionarColuna("temperatura_inicial_c", "TEMP. IN. (°C)", 140, "N1");
                    AdicionarColuna("temperatura_final_c", "TEMP. FIN. (°C)", 140, "N1");
                    AdicionarColuna("status_limpeza", "LIMPEZA", 120);
                    AdicionarColuna("status", "STATUS", 100);
                }

                StatusText.Text = $"✓ {dataTable.Rows.Count} registros carregados";
            }
            catch (Exception ex)
            {
                StatusText.Text = $"❌ Erro: {ex.Message}";
            }
        }

        #endregion

        #region === FILTROS ESPECÍFICOS ===

        private void MontarFiltrosKWH()
        {
            FilterPanel.Children.Clear();
            var label = new TextBlock { Text = "Filtro por UG:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            var combo = new ComboBox { Width = 100, Height = 28 };
            for (int i = 1; i <= 20; i++) combo.Items.Add($"UG {i}");
            combo.SelectedIndex = 0;
            FilterPanel.Children.Add(label);
            FilterPanel.Children.Add(combo);
        }

        private void MontarFiltrosHorimetro()
        {
            FilterPanel.Children.Clear();
            var label = new TextBlock { Text = "Filtro por UG:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            var combo = new ComboBox { Width = 100, Height = 28 };
            for (int i = 1; i <= 20; i++) combo.Items.Add($"UG {i}");
            combo.SelectedIndex = 0;
            FilterPanel.Children.Add(label);
            FilterPanel.Children.Add(combo);
        }

        private void MontarFiltrosFluxometro()
        {
            FilterPanel.Children.Clear();
            var label1 = new TextBlock { Text = "Tipo:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            var combo1 = new ComboBox { Width = 100, Height = 28 };
            combo1.Items.Add("Óleo");
            combo1.Items.Add("Água");
            combo1.Items.Add("Combustível");
            combo1.SelectedIndex = 0;
            FilterPanel.Children.Add(label1);
            FilterPanel.Children.Add(combo1);
        }

        private void MontarFiltrosTanques()
        {
            FilterPanel.Children.Clear();
            var label1 = new TextBlock { Text = "Tipo:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            var combo1 = new ComboBox { Width = 120, Height = 28 };
            combo1.Items.Add("Óleo");
            combo1.Items.Add("Água");
            combo1.Items.Add("Combustível");
            combo1.SelectedIndex = 0;
            FilterPanel.Children.Add(label1);
            FilterPanel.Children.Add(combo1);
        }

        #endregion

        #region === UTILIDADES ===

        private void FiltrarButton_Click(object sender, RoutedEventArgs e)
        {
            if (DataInicioPicker.SelectedDate.HasValue)
                _dataInicio = DataInicioPicker.SelectedDate.Value;
            if (DataFimPicker.SelectedDate.HasValue)
                _dataFim = DataFimPicker.SelectedDate.Value;

            switch (_currentTipoHistorico)
            {
                case "KWH": CarregarKWH(); break;
                case "HORIMETRO": CarregarHorimetro(); break;
                case "FLUXOMETRO": CarregarFluxometro(); break;
                case "TANQUES": CarregarTanques(); break;
                case "BAA": CarregarBAA(); break;
                case "BAO": CarregarBAO(); break;
                case "AEB": CarregarAEB(); break;
                case "SEPARADORAS": CarregarSeparadoras(); break;
            }
        }

        private void LimparColunas()
        {
            HistoricoGrid.Columns.Clear();
        }

        private void AdicionarColuna(string binding, string header, double largura, string format = "")
        {
            var coluna = new DataGridTextColumn
            {
                Header = header,
                Binding = new System.Windows.Data.Binding(binding),
                Width = new DataGridLength(largura),
                IsReadOnly = true
            };

            if (!string.IsNullOrEmpty(format))
            {
                coluna.Binding.StringFormat = $"{{0:{format}}}";
            }

            HistoricoGrid.Columns.Add(coluna);
        }

        #endregion

        #region Métodos de Gráficos (Em Desenvolvimento)

        private void GraficoTendenciaKWH_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Gráfico de Tendência KWH - Em desenvolvimento", "EM DESENVOLVIMENTO", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void GraficoConsumoHorimetro_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Gráfico de Consumo Horimetro - Em desenvolvimento", "EM DESENVOLVIMENTO", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void GraficoFluxometroTempo_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Gráfico de Fluxometro X Tempo - Em desenvolvimento", "EM DESENVOLVIMENTO", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void GraficoNivelTanques_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Gráfico de Nível Tanques - Em desenvolvimento", "EM DESENVOLVIMENTO", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void GraficoPressaoBaaBAO_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Gráfico de Pressão BAA/BAO - Em desenvolvimento", "EM DESENVOLVIMENTO", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        #endregion
    }
}
