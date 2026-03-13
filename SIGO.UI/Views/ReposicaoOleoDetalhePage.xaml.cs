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
    public partial class ReposicaoOleoDetalhePage : Page
    {
        private bool _redirectedToUnified;
        private RepOleoRepository _repository;
        private DateTime _currentMonth;
        private int _currentUG = 1;

        public ReposicaoOleoDetalhePage()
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

            CreateUGTabs();
            
            // Inicializar o indicador visual
            Loaded += (s, e) =>
            {
                if (this.FindName("CurrentUGText") is TextBlock ugText)
                {
                    ugText.Text = "UG-01";
                }
            };
        }

        private void CreateUGTabs()
        {
            UGTabControl.Items.Clear();

            for (int ug = 1; ug <= 20; ug++)
            {
                var headerPanel = new System.Windows.Controls.StackPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Horizontal
                };

                // Ícone do motor
                var icon = new System.Windows.Controls.TextBlock
                {
                    Text = "🔧",
                    FontSize = 14,
                    Margin = new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };

                // Texto da UG
                var text = new System.Windows.Controls.TextBlock
                {
                    Text = $"UG-{ug:D2}",
                    VerticalAlignment = VerticalAlignment.Center
                };

                headerPanel.Children.Add(icon);
                headerPanel.Children.Add(text);

                var tab = new TabItem
                {
                    Header = headerPanel,
                    Tag = ug
                };

                // DataGrid para esta UG
                var grid = CreateDetailGrid();
                grid.Tag = ug;
                tab.Content = grid;

                UGTabControl.Items.Add(tab);
            }

            // Carregar dados da primeira UG
            LoadUGData(1);
        }

        private DataGrid CreateDetailGrid()
        {
            var grid = new DataGrid
            {
                AutoGenerateColumns = false,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                CanUserResizeColumns = false,  // Bloquear redimensionamento
                CanUserReorderColumns = false, // Bloquear reordenação
                GridLinesVisibility = DataGridGridLinesVisibility.All,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                RowHeight = 40, // Aumentado para permitir quebra de linha
                FontSize = 12,
                AlternatingRowBackground = System.Windows.Media.Brushes.WhiteSmoke
            };

            // Colunas com larguras fixas proporcionais
            
            // Col A: DIA (50px)
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "DIA",
                Binding = new System.Windows.Data.Binding("Dia"),
                IsReadOnly = true,
                Width = 50
            });

            // Col B: STATUS UG (120px)
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "STATUS UG",
                Binding = new System.Windows.Data.Binding("StatusUG"),
                Width = 120
            });

            // Col C: SONDAGEM (cm) - NÍVEL ATUAL MEDIDO (100px) - EDITÁVEL
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "SONDAGEM (cm)",
                Binding = new System.Windows.Data.Binding("NivelAtualCm") { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged, StringFormat = "N1" },
                Width = 100
            });

            // Col D: NÍVEL MÁX (cm) - EDITÁVEL
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "NÍVEL MÁX (cm)",
                Binding = new System.Windows.Data.Binding("NivelMaxCm") { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged, StringFormat = "N1" },
                Width = 95
            });

            // Col E: COMPLETAR (calculado, 90px)
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "COMPLETAR (cm)",
                Binding = new System.Windows.Data.Binding("CompletarCm") { Mode = System.Windows.Data.BindingMode.OneWay, StringFormat = "N1" },
                IsReadOnly = true,
                Width = 90
            });

            // Col F: QTDE ADICIONAR (calculado, 110px)
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "QTDE ADIC. (L)",
                Binding = new System.Windows.Data.Binding("QtdeAdicionarL") { Mode = System.Windows.Data.BindingMode.OneWay, StringFormat = "N1" },
                IsReadOnly = true,
                Width = 110
            });

            // Col G: FLUXÔMETRO INICIAL (130px) - EDITÁVEL
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "FLUX. INICIAL (m³)",
                Binding = new System.Windows.Data.Binding("FluxometroInicialM3") { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged },
                Width = 130
            });

            // Col H: FLUXÔMETRO FINAL (130px) - EDITÁVEL
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "FLUX. FINAL (m³)",
                Binding = new System.Windows.Data.Binding("FluxometroFinalM3") { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged },
                Width = 130
            });

            // Col I: VOLUME FORNECIDO (calculado, 120px)
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "VOL. FORN. (L)",
                Binding = new System.Windows.Data.Binding("VolumeFornecidoL") { Mode = System.Windows.Data.BindingMode.OneWay, StringFormat = "N1" },
                IsReadOnly = true,
                Width = 120
            });

            // Col J: TOTAL MENSAL (120px)
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "TOTAL MENSAL",
                Binding = new System.Windows.Data.Binding("TotalMensalUG") { Mode = System.Windows.Data.BindingMode.OneWay, StringFormat = "N1" },
                IsReadOnly = true,
                Width = 120
            });

            // Col K: NOTA (SONDAGEM TURNOS) - Documentação (150px) - EDITÁVEL
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "NOTA (Manhã/Tarde/Noite)",
                Binding = new System.Windows.Data.Binding("SondagemTurnos"),
                Width = 150
            });

            // Col L: OBSERVAÇÕES (250px com quebra de linha limitada a 2 linhas)
            var obsColumn = new DataGridTextColumn
            {
                Header = "OBSERVAÇÕES",
                Binding = new System.Windows.Data.Binding("Observacoes"),
                Width = 250
            };
            
            // Estilo para quebra de linha
            var obsStyle = new Style(typeof(TextBlock));
            obsStyle.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
            obsStyle.Setters.Add(new Setter(TextBlock.MaxHeightProperty, 36.0)); // ~2 linhas
            obsStyle.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Top));
            obsColumn.ElementStyle = obsStyle;
            
            grid.Columns.Add(obsColumn);

            return grid;
        }

        private void MonthPicker_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (MonthPicker.SelectedDate.HasValue)
            {
                _currentMonth = MonthPicker.SelectedDate.Value;
                LoadUGData(_currentUG);
            }
        }

        private void UGTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (UGTabControl.SelectedItem is TabItem tab && tab.Tag is int ugNumber)
            {
                _currentUG = ugNumber;
                
                // Atualizar indicador visual da UG atual
                if (this.FindName("CurrentUGText") is TextBlock ugText)
                {
                    ugText.Text = $"UG-{ugNumber:D2}";
                }
                
                LoadUGData(ugNumber);
            }
        }

        private void LoadUGData(int ugNumber)
        {
            var tab = UGTabControl.Items.Cast<TabItem>().FirstOrDefault(t => (int)t.Tag == ugNumber);
            if (tab?.Content is DataGrid grid)
            {
                var rows = new ObservableCollection<ReposicaoLODetalheRow>();
                var firstDay = new DateTime(_currentMonth.Year, _currentMonth.Month, 1);
                var daysInMonth = DateTime.DaysInMonth(_currentMonth.Year, _currentMonth.Month);

                // Buscar dados do banco para esta UG no mês
                var monthDataTable = _repository.GetByMotorEPeriodo(ugNumber, firstDay, firstDay.AddMonths(1).AddDays(-1));
                var monthData = _repository.DataTableToList(monthDataTable);

                for (int day = 1; day <= daysInMonth; day++)
                {
                    var currentDate = new DateTime(_currentMonth.Year, _currentMonth.Month, day);
                    var record = monthData.FirstOrDefault(r => r.Data.Date == currentDate.Date);

                    var row = new ReposicaoLODetalheRow
                    {
                        Dia = day,
                        StatusUG = record?.StatusUG ?? "",
                        SondagemTurnos = record?.SondagemTurnos ?? "",
                        NivelMaxCm = record?.NivelMaxCm ?? 22.0, // Padrão: 22cm
                        NivelAtualCm = record?.NivelAtualCm ?? 0,
                        FluxometroInicialM3 = record?.FluxometroInicialM3,
                        FluxometroFinalM3 = record?.FluxometroFinalM3,
                        Observacoes = record?.Observacoes ?? ""
                    };

                    rows.Add(row);
                }

                // Calcular total mensal acumulado
                double totalAcumulado = 0;
                foreach (var row in rows)
                {
                    totalAcumulado += row.QtdeAdicionarL;
                    row.TotalMensalUG = totalAcumulado;
                }

                grid.ItemsSource = rows;
                StatusText.Text = $"✓ UG-{ugNumber:D2} carregada ({daysInMonth} dias)";
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                int savedCount = 0;
                var firstDay = new DateTime(_currentMonth.Year, _currentMonth.Month, 1);

                // Salvar todas as 20 UGs
                foreach (TabItem tab in UGTabControl.Items)
                {
                    if (tab.Content is DataGrid grid && grid.ItemsSource is ObservableCollection<ReposicaoLODetalheRow> rows && tab.Tag is int ugNumber)
                    {
                        foreach (var row in rows)
                        {
                            var currentDate = new DateTime(_currentMonth.Year, _currentMonth.Month, row.Dia);

                            var record = new RepOleoLubrificante
                            {
                                Data = currentDate,
                                MotorNumero = ugNumber,
                                QuantidadeLitros = (decimal)row.QtdeAdicionarL,
                                TipoOleo = "LO",
                                StatusUG = row.StatusUG,
                                SondagemTurnos = row.SondagemTurnos,
                                NivelMaxCm = row.NivelMaxCm,
                                NivelAtualCm = row.NivelAtualCm,
                                FluxometroInicialM3 = row.FluxometroInicialM3,
                                FluxometroFinalM3 = row.FluxometroFinalM3,
                                Observacoes = row.Observacoes,
                                Validado = false
                            };

                            _repository.UpdateReposicao(record);
                            savedCount++;
                        }
                    }
                }

                FooterText.Text = $"✓ {savedCount} registros salvos com sucesso!";
                MessageBox.Show($"Dados salvos: {savedCount} registros", "Sucesso", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao salvar: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void GoBackToGeneral_Click(object sender, RoutedEventArgs e)
        {
            NavigationService?.Navigate(new ReposicaoOleoUnifiedPage());
        }
    }

    // NOTA: Classes de modelo movidas para ReposicaoOleoUnifiedPage.xaml.cs
    // Esta página está deprecated - use ReposicaoOleoUnifiedPage
}
