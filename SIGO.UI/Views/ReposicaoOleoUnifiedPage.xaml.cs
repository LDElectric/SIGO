using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using SIGO.Core.Models;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.UI.Views
{
    public partial class ReposicaoOleoUnifiedPage : Page
    {
        private RepOleoRepository _repository;
        private ReposicaoOilQamRepository _qamRepository;
        private MidnightReadingRepository _midnightReadingRepository;
        private OperationalSettingsRepository _opSettingsRepo;
        private DatabaseManager _dbManager;
        private DateTime _geralMonth;
        private DateTime _ugMonth;
        private DateTime _qamMonth;
        private bool _operationalStartPending;
        private int _currentUG = 1;
        private int _currentQamUG = 1;
        private ObservableCollection<ReposicaoLOGeralRow> _geralRows = new();
        private Dictionary<int, ObservableCollection<ReposicaoQamRow>> _qamRowsByUg = new();
        private Dictionary<int, DataGrid> _qamDataGrids = new();
        private static readonly string[] StatusUGOptions =
        {
            "Em operação",
            "Stand by",
            "Manutenção"
        };

        public ReposicaoOleoUnifiedPage()
        {
            InitializeComponent();

            var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
            if (dbManager == null) throw new InvalidOperationException("DatabaseManager não inicializado");
            _dbManager = dbManager;
            _repository = new RepOleoRepository(_dbManager);
            _qamRepository = new ReposicaoOilQamRepository(_dbManager);
            _midnightReadingRepository = new MidnightReadingRepository(_dbManager);
            _opSettingsRepo = new OperationalSettingsRepository(_dbManager);
            
            // Inicializar configurações operacionais no modelo
            ReposicaoLODetalheRow.InitializeSettings(_opSettingsRepo);
            
            var operationalDate = GetCurrentOperationalDate();
            _geralMonth = operationalDate;
            _ugMonth = operationalDate;
            _qamMonth = operationalDate;
            
            GeralMonthPicker.SelectedDate = _geralMonth;
            UGMonthPicker.SelectedDate = _ugMonth;
            QamMonthPicker.SelectedDate = _qamMonth;
            
            GeralGrid.ItemsSource = _geralRows;
            
            CreateUGTabs();
            CreateQamTabs();
            LoadGeralData(_geralMonth);
            LoadQamData(_qamMonth);
            
            // Atualizar títulos com o mês vigente
            UpdateGeralMonthHeader();
            UpdateUGMonthHeader();
            UpdateQamMonthHeader();
        }

        private void UpdateGeralMonthHeader()
        {
            var monthName = _geralMonth.ToString("MMMM/yyyy", new System.Globalization.CultureInfo("pt-BR")).ToUpper();
            if (this.FindName("GeralMonthHeaderText") is TextBlock headerText)
            {
                headerText.Text = $"📊 REPOSIÇÃO LO - {monthName}";
            }
        }

        private DateTime GetCurrentOperationalDate()
        {
            _operationalStartPending = _midnightReadingRepository.RequiresExplicitOperationalStart();
            if (_operationalStartPending)
            {
                return DateTime.Today.Date;
            }

            var operationalDate = _midnightReadingRepository.GetCurrentOperationalDate().Date;
            _midnightReadingRepository.EnsureSession(operationalDate);
            return operationalDate;
        }

        private string GetOperationalDayStatusLabel(DateTime date)
        {
            if (_operationalStartPending)
            {
                return "Prévia";
            }

            var session = _midnightReadingRepository.GetSession(date);
            return (!session.sessionId.HasValue || !session.isCompleted) ? "Prévia" : "Consolidado";
        }

        private bool EnsureOperationalEditingEnabled()
        {
            if (!_operationalStartPending)
            {
                return true;
            }

            var msg = "Operação ainda não iniciada. Esta aba está em modo visualização.";
            UGStatusText.Text = msg;
            QamStatusText.Text = msg;
            MessageBox.Show(msg, "Edição bloqueada", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }

        private DateTime SyncOperationalDateAcrossTabs(bool reloadData = false)
        {
            var operationalDate = GetCurrentOperationalDate();

            _geralMonth = operationalDate;
            _ugMonth = operationalDate;
            _qamMonth = operationalDate;

            if (GeralMonthPicker.SelectedDate != operationalDate)
                GeralMonthPicker.SelectedDate = operationalDate;

            if (UGMonthPicker.SelectedDate != operationalDate)
                UGMonthPicker.SelectedDate = operationalDate;

            if (QamMonthPicker.SelectedDate != operationalDate)
                QamMonthPicker.SelectedDate = operationalDate;

            UpdateGeralMonthHeader();
            UpdateUGMonthHeader();
            UpdateQamMonthHeader();

            if (reloadData)
            {
                LoadGeralData(_geralMonth);
                LoadUGData(_currentUG);
                LoadQamData(_qamMonth);
            }

            return operationalDate;
        }

        #region === ABA GERAL ===

        private void GeralMonthPicker_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (GeralMonthPicker.SelectedDate.HasValue)
            {
                var operationalDate = SyncOperationalDateAcrossTabs();
                var selected = GeralMonthPicker.SelectedDate.Value;
                if (selected.Date != operationalDate.Date)
                {
                    _geralMonth = operationalDate;
                    GeralMonthPicker.SelectedDate = _geralMonth;
                    GeralStatusText.Text = $"Sincronizado com dia operacional: {operationalDate:dd/MM/yyyy}";
                }
                else
                {
                    _geralMonth = selected;
                }
                UpdateGeralMonthHeader();
                LoadGeralData(_geralMonth);
            }
        }

        private void GeralToday_Click(object sender, RoutedEventArgs e)
        {
            SyncOperationalDateAcrossTabs(reloadData: true);
        }

        private void LoadGeralData(DateTime month)

        {
            GeralStatusText.Text = "Carregando...";
            _geralRows.Clear();

            var operationalDate = GetCurrentOperationalDate();
            _geralMonth = new DateTime(operationalDate.Year, operationalDate.Month, 1);

            var firstDay = new DateTime(_geralMonth.Year, _geralMonth.Month, 1);

            // Atualizar cabeçalho com mês/ano
            var monthName = _geralMonth.ToString("MMMM/yyyy", new System.Globalization.CultureInfo("pt-BR")).ToUpper();
            if (this.FindName("GeralMonthHeaderText") is TextBlock headerText)
            {
                headerText.Text = $"📊 REPOSIÇÃO LO - {monthName}";
            }

            var monthDataTable = _repository.GetByPeriodo(firstDay, firstDay.AddMonths(1).AddDays(-1));
            var monthData = _repository.DataTableToList(monthDataTable);

            var groupedByDay = monthData
                .Where(r => r.Data.Date.Year == _geralMonth.Year && r.Data.Date.Month == _geralMonth.Month)
                .GroupBy(r => r.Data.Date)
                .OrderBy(g => g.Key)
                .ToList();

            foreach (var dayGroup in groupedByDay)
            {
                var currentDate = dayGroup.Key;
                var row = new ReposicaoLOGeralRow 
                { 
                    Dia = currentDate.Day,
                    Ano = currentDate.Year,
                    Mes = currentDate.Month,
                    StatusDia = GetOperationalDayStatusLabel(currentDate)
                };

                for (int ug = 1; ug <= 20; ug++)
                {
                    var totalUgDia = dayGroup
                        .Where(r => r.MotorNumero == ug)
                        .Sum(r => (double?)r.QuantidadeLitros ?? 0d);

                    row.SetUG(ug, totalUgDia > 0 ? totalUgDia : null);
                }

                _geralRows.Add(row);
            }

            UpdateGeralTotals();
            if (_geralRows.Count == 0)
            {
                GeralStatusText.Text = $"Sem dados consolidados para {_geralMonth:MM/yyyy}";
            }
            else
            {
                GeralStatusText.Text = $"✓ {_geralRows.Count} dia(s) exibido(s) · op: {operationalDate:dd/MM/yyyy}";
            }
        }

        private void GeralSave_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show(
                "A Visão Geral é somente leitura.\n\n" +
                "Para registrar dados, utilize a aba Detalhes por UG.",
                "Visão Geral",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private void UpdateGeralTotals()
        {
            double total = 0;

            foreach (var row in _geralRows)
            {
                total += row.TotalGeral;
            }

            // Formatar limpo: 1.234,50 → 1.234,5
            string formatted = total.ToString("N1");
            formatted = formatted.TrimEnd('0').TrimEnd(',');
            GeralMonthTotalText.Text = $"{formatted} L";
        }

        private void SwitchToUGTab_Click(object sender, RoutedEventArgs e)
        {
            MainTabControl.SelectedIndex = 1; // Muda para aba "Detalhes por UG"
        }

        #endregion

        #region === ABA POR UG ===

        private Dictionary<int, DataGrid> _ugDataGrids = new();

        private void CreateUGTabs()
        {
            _ugDataGrids.Clear();
            var row1 = this.FindName("UGButtonsRow1") as StackPanel;
            var row2 = this.FindName("UGButtonsRow2") as StackPanel;

            if (row1 == null || row2 == null) return;

            row1.Children.Clear();
            row2.Children.Clear();

            // Criar 20 botões em duas linhas
            for (int ug = 1; ug <= 20; ug++)
            {
                int currentUG = ug; // Captura por valor
                var button = new Button
                {
                    Content = $"🔧 UG-{ug:D2}",
                    Tag = ug,
                    FontSize = 11,
                    FontWeight = FontWeights.Normal,
                    Padding = new Thickness(10, 6, 10, 6),
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E5E7EB")),
                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#374151")),
                    BorderThickness = new Thickness(0),
                    Margin = new Thickness(0, 0, 1, 0)
                };

                button.Click += (s, e) => UGButton_Click(currentUG);

                // Adicionar à linha apropriada
                if (ug <= 10)
                    row1.Children.Add(button);
                else
                    row2.Children.Add(button);

                // Criar e armazenar DataGrid
                var grid = CreateDetailGrid();
                _ugDataGrids[ug] = grid;
            }

            // Mostrar primeira UG (UG-01)
            SelectUGButton(1);
        }

        private void CreateQamTabs()
        {
            _qamDataGrids.Clear();
            _qamRowsByUg.Clear();

            var row1 = this.FindName("QamButtonsRow1") as StackPanel;
            var row2 = this.FindName("QamButtonsRow2") as StackPanel;
            if (row1 == null || row2 == null) return;

            row1.Children.Clear();
            row2.Children.Clear();

            for (int ug = 1; ug <= 20; ug++)
            {
                int currentUG = ug;
                var button = new Button
                {
                    Content = $"⚙ UG-{ug:D2}",
                    Tag = ug,
                    FontSize = 11,
                    FontWeight = FontWeights.Normal,
                    Padding = new Thickness(10, 6, 10, 6),
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E5E7EB")),
                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#374151")),
                    BorderThickness = new Thickness(0),
                    Margin = new Thickness(0, 0, 1, 0)
                };

                button.Click += (s, e) => QamButton_Click(currentUG);

                if (ug <= 10)
                    row1.Children.Add(button);
                else
                    row2.Children.Add(button);

                _qamRowsByUg[ug] = new ObservableCollection<ReposicaoQamRow>();
                _qamDataGrids[ug] = CreateQamDetailGrid();
            }

            SelectQamButton(1);
        }

        private void QamButton_Click(int ugNumber)
        {
            SelectQamButton(ugNumber);
        }

        private void SelectQamButton(int ugNumber)
        {
            _currentQamUG = ugNumber;

            var row1 = this.FindName("QamButtonsRow1") as StackPanel;
            var row2 = this.FindName("QamButtonsRow2") as StackPanel;
            if (row1 != null && row2 != null)
            {
                foreach (var button in row1.Children.OfType<Button>().Concat(row2.Children.OfType<Button>()))
                {
                    int btnUG = (int)button.Tag;
                    if (btnUG == ugNumber)
                    {
                        button.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF8C00"));
                        button.Foreground = Brushes.White;
                        button.FontWeight = FontWeights.Bold;
                        button.FontSize = 12;
                    }
                    else
                    {
                        button.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E5E7EB"));
                        button.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#374151"));
                        button.FontWeight = FontWeights.Normal;
                        button.FontSize = 11;
                    }
                }
            }

            if (_qamDataGrids.TryGetValue(ugNumber, out var grid))
            {
                var presenter = this.FindName("QamContentPresenter") as ContentPresenter;
                if (presenter != null)
                    presenter.Content = grid;
            }

            LoadQamData(_qamMonth);
        }

        private DataGrid CreateQamDetailGrid()
        {
            var grid = new DataGrid
            {
                AutoGenerateColumns = false,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                IsReadOnly = _operationalStartPending,
                GridLinesVisibility = DataGridGridLinesVisibility.All,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                RowHeight = 34,
                FontSize = 11,
                AlternatingRowBackground = Brushes.WhiteSmoke,
                Background = Brushes.White
            };

            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "DATA",
                Binding = new System.Windows.Data.Binding("DataFormatada"),
                IsReadOnly = true,
                Width = 120
            });

            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "HORA",
                Binding = new System.Windows.Data.Binding("HoraEvento") { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.LostFocus },
                Width = 80
            });

            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "RÉGUA INICIAL (cm)",
                Binding = new System.Windows.Data.Binding("ReguaInicialCm") { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged, StringFormat = "N2" },
                Width = 160
            });

            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "RÉGUA FINAL (cm)",
                Binding = new System.Windows.Data.Binding("ReguaFinalCm") { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged, StringFormat = "N2" },
                Width = 160
            });

            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "COMPLETAR (cm)",
                Binding = new System.Windows.Data.Binding("CompletarCm") { StringFormat = "N2" },
                IsReadOnly = true,
                Width = 140
            });

            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "QTDE ADIC. (L)",
                Binding = new System.Windows.Data.Binding("QtdeAdicionarL") { StringFormat = "N2" },
                IsReadOnly = true,
                Width = 140
            });

            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "OBSERVAÇÕES",
                Binding = new System.Windows.Data.Binding("Observacoes") { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged },
                Width = 220
            });

            var actionsColumn = new DataGridTemplateColumn
            {
                Header = "Ações",
                Width = 60
            };

            var actionsTemplate = new DataTemplate();
            var buttonFactory = new FrameworkElementFactory(typeof(Button));
            buttonFactory.SetValue(Button.ContentProperty, "🗑️");
            buttonFactory.SetValue(Button.WidthProperty, 30.0);
            buttonFactory.SetValue(Button.HeightProperty, 24.0);
            buttonFactory.SetValue(Button.FontSizeProperty, 11.0);
            buttonFactory.SetValue(Button.BackgroundProperty, Brushes.Transparent);
            buttonFactory.SetValue(Button.BorderBrushProperty, Brushes.Transparent);
            buttonFactory.SetValue(Button.CursorProperty, Cursors.Hand);
            buttonFactory.SetValue(Button.ToolTipProperty, "Deletar registro QAM");
            buttonFactory.AddHandler(Button.ClickEvent, new RoutedEventHandler(DeleteQamRow_Click));

            var isEnabledBinding = new System.Windows.Data.Binding("IsLocked")
            {
                Converter = new InverseBooleanConverter()
            };
            buttonFactory.SetBinding(Button.IsEnabledProperty, isEnabledBinding);

            actionsTemplate.VisualTree = buttonFactory;
            actionsColumn.CellTemplate = actionsTemplate;
            grid.Columns.Add(actionsColumn);

            return grid;
        }

        private void UGButton_Click(int ugNumber)
        {
            SelectUGButton(ugNumber);
        }

        private void SelectUGButton(int ugNumber)
        {
            _currentUG = ugNumber;

            // Atualizar estilos dos botões
            var row1 = this.FindName("UGButtonsRow1") as StackPanel;
            var row2 = this.FindName("UGButtonsRow2") as StackPanel;

            if (row1 != null && row2 != null)
            {
                foreach (var button in row1.Children.OfType<Button>().Concat(row2.Children.OfType<Button>()))
                {
                    int btnUG = (int)button.Tag;
                    if (btnUG == ugNumber)
                    {
                        button.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF8C00"));
                        button.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("White"));
                        button.FontWeight = FontWeights.Bold;
                        button.FontSize = 12;
                    }
                    else
                    {
                        button.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E5E7EB"));
                        button.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#374151"));
                        button.FontWeight = FontWeights.Normal;
                        button.FontSize = 11;
                    }
                }
            }

            // Exibir conteúdo da UG
            if (_ugDataGrids.ContainsKey(ugNumber))
            {
                var presenter = this.FindName("UGContentPresenter") as ContentPresenter;
                if (presenter != null)
                {
                    presenter.Content = _ugDataGrids[ugNumber];
                }
            }

            // Atualizar header e carregar dados
            if (this.FindName("CurrentUGInfoText") is TextBlock infoText)
            {
                infoText.Text = $"UG-{ugNumber:D2}";
            }

            LoadUGData(ugNumber);
            UpdateUGMonthHeader();
        }

        private DataGrid CreateDetailGrid()
        {
            var grid = new DataGrid
            {
                AutoGenerateColumns = false,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                IsReadOnly = _operationalStartPending,
                CanUserResizeColumns = false,
                CanUserReorderColumns = false,
                GridLinesVisibility = DataGridGridLinesVisibility.All,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                RowHeight = 40,
                FontSize = 12,
                AlternatingRowBackground = Brushes.WhiteSmoke,
                Background = Brushes.White
            };

            grid.PreviewKeyDown += DetailGrid_PreviewKeyDown;
            grid.CellEditEnding += DetailGrid_CellEditEnding;

            var rowStyle = new Style(typeof(DataGridRow));
            rowStyle.Setters.Add(new Setter(DataGridRow.BackgroundProperty, Brushes.White));
            rowStyle.Setters.Add(new Setter(DataGridRow.ForegroundProperty, Brushes.Black));

            var readOnlyTrigger = new DataTrigger
            {
                Binding = new System.Windows.Data.Binding("IsReadOnlyRow"),
                Value = true
            };
            readOnlyTrigger.Setters.Add(new Setter(DataGridRow.BackgroundProperty, new SolidColorBrush(Color.FromRgb(243, 244, 246))));
            readOnlyTrigger.Setters.Add(new Setter(DataGridRow.ForegroundProperty, Brushes.Gray));
            readOnlyTrigger.Setters.Add(new Setter(DataGridRow.IsEnabledProperty, false));
            rowStyle.Triggers.Add(readOnlyTrigger);
            grid.RowStyle = rowStyle;

            // Buscar o estilo CenteredCellStyle do Page Resources
            Style? centeredStyle = null;
            try
            {
                centeredStyle = (Style)this.FindResource("CenteredCellStyle");
            }
            catch (System.Windows.ResourceReferenceKeyNotFoundException ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Aviso: CenteredCellStyle não foi encontrado. Detalhes: {ex.Message}");
                // Continua sem estilo - os dados ainda serão exibidos
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Erro ao carregar CenteredCellStyle: {ex.GetType().Name} - {ex.Message}");
            }

            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "DATA",
                Binding = new System.Windows.Data.Binding("DataFormatada"),
                IsReadOnly = true,
                Width = 110,
                ElementStyle = centeredStyle
            });

            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "HORA",
                Binding = new System.Windows.Data.Binding("HoraEvento") { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.LostFocus },
                Width = 60,
                ElementStyle = centeredStyle
            });

            grid.Columns.Add(new DataGridComboBoxColumn
            {
                Header = "Status UG",
                ItemsSource = StatusUGOptions,
                SelectedItemBinding = new System.Windows.Data.Binding("StatusUG")
                {
                    UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged
                },
                Width = 140
            });

            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "Sondagem",
                Binding = new System.Windows.Data.Binding("NivelAtualCm") { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged },
                Width = 95
            });

            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "Nível Máx. (cm)",
                Binding = new System.Windows.Data.Binding("NivelMaxCm") { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged },
                Width = 115
            });

            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "Completar cm",
                Binding = new System.Windows.Data.Binding("CompletarCm") { Mode = System.Windows.Data.BindingMode.OneWay, StringFormat = "N1" },
                IsReadOnly = true,
                Width = 110
            });

            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "Adicionar L",
                Binding = new System.Windows.Data.Binding("QtdeAdicionarL") { Mode = System.Windows.Data.BindingMode.OneWay, StringFormat = "N1" },
                IsReadOnly = true,
                Width = 110
            });

            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "Fluxômetro Inicial",
                Binding = new System.Windows.Data.Binding("FluxometroInicialM3") { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged },
                Width = 140
            });

            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "Fluxômetro Final",
                Binding = new System.Windows.Data.Binding("FluxometroFinalM3") { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged },
                Width = 140
            });

            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "Volume abastecido Medido",
                Binding = new System.Windows.Data.Binding("VolumeFornecidoL") { Mode = System.Windows.Data.BindingMode.OneWay, StringFormat = "N1" },
                IsReadOnly = true,
                Width = 175
            });

            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "Consumo Mensal",
                Binding = new System.Windows.Data.Binding("TotalMensalUG") { Mode = System.Windows.Data.BindingMode.OneWay, StringFormat = "N1" },
                IsReadOnly = true,
                Width = 125
            });

            // Coluna de Ações (Deletar)
            var actionsColumn = new DataGridTemplateColumn
            {
                Header = "Ações",
                Width = 60
            };
            
            var actionsTemplate = new DataTemplate();
            var buttonFactory = new FrameworkElementFactory(typeof(Button));
            buttonFactory.SetValue(Button.ContentProperty, "🗑️");
            buttonFactory.SetValue(Button.WidthProperty, 30.0);
            buttonFactory.SetValue(Button.HeightProperty, 24.0);
            buttonFactory.SetValue(Button.FontSizeProperty, 11.0);
            buttonFactory.SetValue(Button.BackgroundProperty, Brushes.Transparent);
            buttonFactory.SetValue(Button.BorderBrushProperty, Brushes.Transparent);
            buttonFactory.SetValue(Button.CursorProperty, Cursors.Hand);
            buttonFactory.SetValue(Button.ToolTipProperty, "Deletar abastecimento");
            buttonFactory.AddHandler(Button.ClickEvent, new RoutedEventHandler(DeleteRow_Click));
            
            // Binding para IsEnabled baseado em IsLocked
            var isEnabledBinding = new System.Windows.Data.Binding("IsLocked")
            {
                Converter = new InverseBooleanConverter()
            };
            buttonFactory.SetBinding(Button.IsEnabledProperty, isEnabledBinding);
            
            actionsTemplate.VisualTree = buttonFactory;
            actionsColumn.CellTemplate = actionsTemplate;
            grid.Columns.Add(actionsColumn);

            var obsColumn = new DataGridTextColumn
            {
                Header = "Observações",
                Binding = new System.Windows.Data.Binding("Observacoes"),
                Width = 260
            };
            
            var obsStyle = new Style(typeof(TextBlock));
            obsStyle.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
            obsStyle.Setters.Add(new Setter(TextBlock.MaxHeightProperty, 36.0));
            obsStyle.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Top));
            obsColumn.ElementStyle = obsStyle;
            
            grid.Columns.Add(obsColumn);

            return grid;
        }

        private void UGMonthPicker_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (UGMonthPicker.SelectedDate.HasValue)
            {
                var operationalDate = SyncOperationalDateAcrossTabs();
                var selected = UGMonthPicker.SelectedDate.Value;
                if (selected.Date != operationalDate.Date)
                {
                    _ugMonth = operationalDate;
                    UGMonthPicker.SelectedDate = _ugMonth;
                    UGStatusText.Text = $"Sincronizado com dia operacional: {operationalDate:dd/MM/yyyy}";
                }
                else
                {
                    _ugMonth = selected;
                }
                UpdateUGMonthHeader();
                LoadUGData(_currentUG);
            }
        }

        private void UpdateUGMonthHeader()
        {
            var monthName = _ugMonth.ToString("MMMM/yyyy", new System.Globalization.CultureInfo("pt-BR")).ToUpper();
            if (this.FindName("UGMonthHeaderText") is TextBlock headerText)
            {
                headerText.Text = $"⚡ UG-{_currentUG:D2} - REPOSIÇÃO LO - {monthName}";
            }
        }

        // UGTabControl_SelectionChanged removido - agora usa UGButton_Click

        private void LoadUGData(int ugNumber)
        {
            if (!_ugDataGrids.ContainsKey(ugNumber)) return;
            
            var grid = _ugDataGrids[ugNumber];
            var rows = new ObservableCollection<ReposicaoLODetalheRow>();

            var operationalDate = GetCurrentOperationalDate();
            var monthStart = new DateTime(_ugMonth.Year, _ugMonth.Month, 1);
            var operationalMonthStart = new DateTime(operationalDate.Year, operationalDate.Month, 1);
            if (monthStart != operationalMonthStart)
            {
                grid.ItemsSource = rows;
                UGStatusText.Text = $"Sincronizado com dia operacional: {operationalDate:dd/MM/yyyy}";
                return;
            }

            var dayDataTable = _repository.GetByMotorEPeriodo(ugNumber, operationalDate, operationalDate);
            var dayData = _repository.DataTableToList(dayDataTable)
                .Where(r => r.DataOperacional.Date == operationalDate)
                .OrderBy(r => r.TimestampSistema)
                .ToList();

            if (dayData.Count > 0)
            {
                foreach (var record in dayData)
                {
                    rows.Add(new ReposicaoLODetalheRow
                    {
                        Id = record.Id,
                        Dia = operationalDate.Day,
                        Mes = operationalDate.Month,
                        Ano = operationalDate.Year,
                        TimestampSistema = record.TimestampSistema,
                        IsLocked = record.IsLocked,
                        IsReadOnlyRow = record.IsLocked,
                        StatusUG = record.StatusUG ?? "",
                        SondagemTurnos = record.SondagemTurnos ?? "",
                        NivelMaxCm = record.NivelMaxCm ?? _opSettingsRepo.GetNivelMaxCarterCm(),
                        NivelAtualCm = record.NivelAtualCm ?? (record.NivelMaxCm ?? _opSettingsRepo.GetNivelMaxCarterCm()),
                        FluxometroInicialM3 = record.FluxometroInicialM3,
                        FluxometroFinalM3 = record.FluxometroFinalM3,
                        Observacoes = record.Observacoes ?? ""
                    });
                }
            }
            else
            {
                var nivelMax = _opSettingsRepo.GetNivelMaxCarterCm();
                rows.Add(new ReposicaoLODetalheRow
                {
                    Id = null,
                    Dia = operationalDate.Day,
                    Mes = operationalDate.Month,
                    Ano = operationalDate.Year,
                    TimestampSistema = null,
                    IsLocked = false,
                    IsReadOnlyRow = false,
                    StatusUG = "",
                    SondagemTurnos = "",
                    NivelMaxCm = nivelMax,
                    NivelAtualCm = nivelMax,
                    FluxometroInicialM3 = null,
                    FluxometroFinalM3 = null,
                    Observacoes = ""
                });
            }

            RecalculateUGTotals(rows);

            grid.ItemsSource = rows;
            UGStatusText.Text = $"UG-{ugNumber:D2} · {operationalDate:dd/MM/yyyy}";
        }

        private void DetailGrid_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
        {
            if (sender is not DataGrid grid) return;
            if (grid.ItemsSource is not ObservableCollection<ReposicaoLODetalheRow> rows) return;

            grid.Dispatcher.BeginInvoke(new Action(() => RecalculateUGTotals(rows)),
                System.Windows.Threading.DispatcherPriority.Background);
        }

        private void DetailGrid_PreviewKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key != Key.Delete || sender is not DataGrid grid) return;
            if (grid.CurrentItem is not ReposicaoLODetalheRow row || row.IsReadOnlyRow) return;

            if (grid.CurrentColumn is DataGridComboBoxColumn comboColumn)
            {
                if (comboColumn.IsReadOnly) return;
                if (comboColumn.SelectedItemBinding is System.Windows.Data.Binding comboBinding)
                {
                    ClearCellValue(row, comboBinding.Path?.Path);
                    if (grid.ItemsSource is ObservableCollection<ReposicaoLODetalheRow> rows)
                        RecalculateUGTotals(rows);
                    e.Handled = true;
                }
                return;
            }

            if (grid.CurrentColumn is DataGridBoundColumn boundColumn)
            {
                if (boundColumn.IsReadOnly) return;
                if (boundColumn.Binding is System.Windows.Data.Binding binding)
                {
                    ClearCellValue(row, binding.Path?.Path);
                    if (grid.ItemsSource is ObservableCollection<ReposicaoLODetalheRow> rows)
                        RecalculateUGTotals(rows);
                    e.Handled = true;
                }
            }
        }

        private void ClearCellValue(ReposicaoLODetalheRow row, string? propertyPath)
        {
            if (string.IsNullOrWhiteSpace(propertyPath)) return;

            var prop = row.GetType().GetProperty(propertyPath);
            if (prop == null || !prop.CanWrite) return;

            var targetType = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
            object? value = targetType switch
            {
                var t when t == typeof(string) => "",
                var t when t == typeof(double) => 0.0,
                var t when t == typeof(int) => 0,
                _ => null
            };

            prop.SetValue(row, value);
        }

        private void RecalculateUGTotals(ObservableCollection<ReposicaoLODetalheRow> rows)
        {
            double totalAcumulado = 0;
            foreach (var row in rows)
            {
                totalAcumulado += row.QtdeAdicionarL;
                row.TotalMensalUG = totalAcumulado;
            }
        }

        private bool IsUnusedDefaultRow(ReposicaoLODetalheRow row)
        {
            if (row.Id.HasValue) return false;

            bool hasText = !string.IsNullOrWhiteSpace(row.StatusUG)
                           || !string.IsNullOrWhiteSpace(row.SondagemTurnos)
                           || !string.IsNullOrWhiteSpace(row.Observacoes);

            bool hasFluxo = row.FluxometroInicialM3.HasValue || row.FluxometroFinalM3.HasValue;
            bool hasVolume = row.QtdeAdicionarL > 0.0001;

            return !hasText && !hasFluxo && !hasVolume;
        }

        private void AddAbastecimento_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalEditingEnabled())
                return;

            var operationalDate = SyncOperationalDateAcrossTabs();
            if (_ugMonth.Date != operationalDate.Date)
            {
                MessageBox.Show("Só é possível adicionar abastecimentos no mês atual.",
                    "Adicionar Abastecimento", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (!_ugDataGrids.TryGetValue(_currentUG, out var grid)) return;
            if (grid.ItemsSource is not ObservableCollection<ReposicaoLODetalheRow> rows) return;

            var nivelMax = _opSettingsRepo.GetNivelMaxCarterCm();

            var newRow = new ReposicaoLODetalheRow
            {
                Dia = operationalDate.Day,
                Mes = operationalDate.Month,
                Ano = operationalDate.Year,
                TimestampSistema = DateTime.Now,
                IsLocked = false,
                IsReadOnlyRow = false,
                StatusUG = "",
                SondagemTurnos = "",
                NivelMaxCm = nivelMax,
                NivelAtualCm = nivelMax,
                FluxometroInicialM3 = null,
                FluxometroFinalM3 = null,
                Observacoes = ""
            };

            int insertIndex = rows.Count;
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                if (rows[i].Dia == operationalDate.Day)
                {
                    insertIndex = i + 1;
                    break;
                }

                if (rows[i].Dia < operationalDate.Day)
                {
                    insertIndex = i + 1;
                    break;
                }
            }

            rows.Insert(insertIndex, newRow);
            RecalculateUGTotals(rows);
        }

        private void ReopenDay_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalEditingEnabled())
                return;

            var result = MessageBox.Show(
                "Tem certeza que deseja reabrir a edição dos registros bloqueados da UG atual?\n\n" +
                "Esta ação permitirá editar registros já finalizados.",
                "Confirmar Reabertura",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes) return;

            if (!_ugDataGrids.TryGetValue(_currentUG, out var grid)) return;
            if (grid.ItemsSource is not ObservableCollection<ReposicaoLODetalheRow> rows) return;

            int unlockedCount = 0;
            foreach (var row in rows)
            {
                if (row.IsLocked)
                {
                    row.IsLocked = false;
                    unlockedCount++;
                }
            }

            if (unlockedCount > 0)
            {
                grid.Items.Refresh();
                MessageBox.Show($"{unlockedCount} registro(s) desbloqueado(s) para edição.",
                    "Reabertura Concluída", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show("Nenhum registro bloqueado encontrado.",
                    "Reabertura", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void DeleteRow_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button) return;
            if (button.DataContext is not ReposicaoLODetalheRow row) return;

            if (row.IsLocked)
            {
                MessageBox.Show("Não é possível excluir um registro bloqueado.",
                    "Exclusão Bloqueada", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var result = MessageBox.Show(
                $"Excluir o abastecimento de {row.DataFormatada}?\n\nEsta ação não pode ser desfeita.",
                "Confirmar Exclusão",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes) return;

            if (!_ugDataGrids.TryGetValue(_currentUG, out var grid)) return;
            if (grid.ItemsSource is not ObservableCollection<ReposicaoLODetalheRow> rows) return;

            rows.Remove(row);
            RecalculateUGTotals(rows);

            // Se tem Id (já foi salvo no banco), marcar para exclusão
            if (row.Id.HasValue)
            {
                _repository.DeleteReposicao(row.Id.Value);
            }

            UGStatusText.Text = $"Abastecimento excluído: {row.DataFormatada}";
        }

        private void ClearCurrentUGDay_Click(object sender, RoutedEventArgs e)
        {
            var operationalDate = GetCurrentOperationalDate();
            if (_ugMonth.Year != operationalDate.Year || _ugMonth.Month != operationalDate.Month)
            {
                MessageBox.Show("A limpeza so pode ser feita no dia operacional atual.",
                    "Limpar dia atual", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (!_ugDataGrids.TryGetValue(_currentUG, out var grid)) return;
            if (grid.ItemsSource is not ObservableCollection<ReposicaoLODetalheRow> rows) return;

            var dayRows = rows.Where(r => r.Dia == operationalDate.Day).ToList();
            if (dayRows.Count == 0) return;

            var result = MessageBox.Show(
                $"Limpar os dados do dia {operationalDate:dd/MM/yyyy} da UG-{_currentUG:D2}?",
                "Confirmar limpeza",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes) return;

            foreach (var row in dayRows)
            {
                if (row.IsLocked) continue;
                row.StatusUG = "";
                row.NivelAtualCm = row.NivelMaxCm;
                row.FluxometroInicialM3 = null;
                row.FluxometroFinalM3 = null;
                row.Observacoes = "";
            }

            RecalculateUGTotals(rows);
        }

        private void UGSave_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalEditingEnabled())
                return;

            try
            {
                var operationalDate = SyncOperationalDateAcrossTabs();
                int savedCount = 0;

                foreach (var kvp in _ugDataGrids)
                {
                    int ugNumber = kvp.Key;
                    DataGrid grid = kvp.Value;

                    if (grid.ItemsSource is ObservableCollection<ReposicaoLODetalheRow> rows)
                    {
                        foreach (var row in rows)
                        {
                            if (IsUnusedDefaultRow(row))
                                continue;

                            var currentDate = operationalDate;

                            var record = new RepOleoLubrificante
                            {
                                Id = row.Id ?? 0,
                                DataOperacional = currentDate,
                                TimestampSistema = row.TimestampSistema ?? DateTime.Now,
                                IsLocked = row.IsLocked,
                                Mes = operationalDate.ToString("MMMM/yyyy"),
                                Dia = operationalDate.Day,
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

                            if (row.Id.HasValue)
                            {
                                // Atualizar registro existente
                                _repository.UpdateReposicao(record);
                            }
                            else
                            {
                                // Criar novo registro e capturar o Id
                                int newId = _repository.CreateReposicao(record);
                                row.Id = newId;
                            }
                            
                            savedCount++;
                        }
                    }
                }

                UGFooterText.Text = $"✓ {savedCount} registros salvos!";
                MessageBox.Show($"Dados detalhados salvos: {savedCount} registros", "Sucesso", 
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao salvar: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SwitchToGeralTab_Click(object sender, RoutedEventArgs e)
        {
            MainTabControl.SelectedIndex = 0; // Volta para aba "Visão Geral"
        }

        #endregion

        #region === ABA REPOSIÇÃO DE ÓLEO QAM ===

        private void UpdateQamMonthHeader()
        {
            var monthName = _qamMonth.ToString("MMMM/yyyy", new System.Globalization.CultureInfo("pt-BR")).ToUpper();
            if (this.FindName("QamMonthHeaderText") is TextBlock headerText)
            {
                headerText.Text = $"REPOSIÇÃO DE ÓLEO QAM - {monthName}";
            }
        }

        private void QamMonthPicker_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (QamMonthPicker.SelectedDate.HasValue)
            {
                var operationalDate = SyncOperationalDateAcrossTabs();
                var selected = QamMonthPicker.SelectedDate.Value;
                if (selected.Date != operationalDate.Date)
                {
                    _qamMonth = operationalDate;
                    QamMonthPicker.SelectedDate = _qamMonth;
                    QamStatusText.Text = $"Sincronizado com dia operacional: {operationalDate:dd/MM/yyyy}";
                }
                else
                {
                    _qamMonth = selected;
                }
                UpdateQamMonthHeader();
                LoadQamData(_qamMonth);
            }
        }

        private void QamToday_Click(object sender, RoutedEventArgs e)
        {
            SyncOperationalDateAcrossTabs(reloadData: true);
        }

        private void LoadQamData(DateTime month)
        {
            try
            {
                QamStatusText.Text = "Carregando...";
                var operationalDate = GetCurrentOperationalDate();
                _qamMonth = operationalDate;

                if (_qamRowsByUg.TryGetValue(_currentQamUG, out var rows) && _qamDataGrids.TryGetValue(_currentQamUG, out var grid))
                {
                    rows.Clear();

                    var qamDataTable = _qamRepository.GetByMotorEPeriodo(_currentQamUG, operationalDate, operationalDate);
                    var qamData = qamDataTable.Rows.Cast<System.Data.DataRow>()
                        .Select(row => new ReposicaoQamRow
                        {
                            Id = Convert.ToInt32(row["id"]),
                            DataOperacional = Convert.ToDateTime(row["data_operacional"]),
                            TimestampSistema = Convert.ToDateTime(row["timestamp_sistema"]),
                            UsuarioId = row["usuario_id"] != System.DBNull.Value ? Convert.ToInt32(row["usuario_id"]) : null,
                            IsLocked = Convert.ToBoolean(row["is_locked"]),
                            Dia = row["dia"] != System.DBNull.Value ? Convert.ToInt32(row["dia"]) : null,
                            MotorNumero = row["motor_numero"] != System.DBNull.Value ? Convert.ToInt32(row["motor_numero"]) : null,
                            ReguaInicialCm = row["regua_inicial_cm"] != System.DBNull.Value ? Convert.ToDouble(row["regua_inicial_cm"]) : null,
                            ReguaFinalCm = row["regua_final_cm"] != System.DBNull.Value ? Convert.ToDouble(row["regua_final_cm"]) : null,
                            EquipamentoQam = row["equipamento_qam"]?.ToString() ?? "",
                            Status = row["status"]?.ToString() ?? "",
                            Observacoes = row["observacoes"]?.ToString() ?? ""
                        })
                        .OrderByDescending(x => x.TimestampSistema)
                        .ToList();

                    if (qamData.Count > 0)
                    {
                        rows.Add(qamData.First());
                    }
                    else
                    {
                        rows.Add(new ReposicaoQamRow
                        {
                            DataOperacional = operationalDate,
                            Dia = operationalDate.Day,
                            MotorNumero = _currentQamUG,
                            TimestampSistema = DateTime.Now
                        });
                    }

                    grid.ItemsSource = rows;
                    QamStatusText.Text = $"UG-{_currentQamUG:D2} · {operationalDate:dd/MM/yyyy}";
                }
            }
            catch (Exception ex)
            {
                QamStatusText.Text = $"❌ Erro: {ex.Message}";
                MessageBox.Show($"Erro ao carregar dados QAM: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void QamSave_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalEditingEnabled())
                return;

            try
            {
                var operationalDate = SyncOperationalDateAcrossTabs();
                QamStatusText.Text = "Salvando...";
                int savedCount = 0;

                foreach (var kvp in _qamRowsByUg)
                {
                    int ugNumber = kvp.Key;
                    var rows = kvp.Value;
                    if (rows.Count == 0) continue;

                    var row = rows[0];

                    // Linha vazia = sem abastecimento no dia
                    if (row.Id == 0 && !row.ReguaInicialCm.HasValue && !row.ReguaFinalCm.HasValue)
                    {
                        continue;
                    }

                    if (row.Id == 0)
                    {
                        var qamRecord = new ReposicaoOilQam
                        {
                            DataOperacional = operationalDate,
                            TimestampSistema = DateTime.Now,
                            MotorNumero = ugNumber,
                            Dia = operationalDate.Day,
                            ReguaInicialCm = row.ReguaInicialCm,
                            ReguaFinalCm = row.ReguaFinalCm,
                            EquipamentoQam = row.EquipamentoQam,
                            Status = row.Status,
                            Observacoes = row.Observacoes,
                            IsLocked = false
                        };
                        _qamRepository.Create(qamRecord);
                        row.Id = Convert.ToInt32(_dbManager.ExecuteScalar("SELECT last_insert_rowid()"));
                        savedCount++;
                    }
                    else if (row.Id > 0)
                    {
                        var qamRecord = new ReposicaoOilQam
                        {
                            Id = row.Id,
                            DataOperacional = operationalDate,
                            TimestampSistema = row.TimestampSistema,
                            UsuarioId = row.UsuarioId,
                            IsLocked = row.IsLocked,
                            MotorNumero = ugNumber,
                            Dia = operationalDate.Day,
                            ReguaInicialCm = row.ReguaInicialCm,
                            ReguaFinalCm = row.ReguaFinalCm,
                            EquipamentoQam = row.EquipamentoQam,
                            Status = row.Status,
                            Observacoes = row.Observacoes
                        };
                        _qamRepository.Update(qamRecord);
                        savedCount++;
                    }
                }

                QamStatusText.Text = $"✓ {savedCount} registros salvos!";
                MessageBox.Show($"Reposição QAM salva: {savedCount} registros", "Sucesso", 
                    MessageBoxButton.OK, MessageBoxImage.Information);
                LoadQamData(_qamMonth); // Recarregar dados
            }
            catch (Exception ex)
            {
                QamStatusText.Text = $"❌ Erro ao salvar";
                MessageBox.Show($"Erro ao salvar QAM: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DeleteQamRow_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button) return;
            if (button.DataContext is not ReposicaoQamRow row) return;

            if (row.IsLocked)
            {
                MessageBox.Show("Não é possível excluir um registro QAM bloqueado.",
                    "Exclusão Bloqueada", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var result = MessageBox.Show(
                $"Excluir o registro QAM de {row.DataFormatada} da UG-{_currentQamUG:D2}?\n\nEsta ação não pode ser desfeita.",
                "Confirmar Exclusão",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes) return;

            if (!_qamRowsByUg.TryGetValue(_currentQamUG, out var rows)) return;

            if (row.Id > 0)
            {
                _qamRepository.DeleteById(row.Id);
            }

            rows.Remove(row);

            if (rows.Count == 0)
            {
                var operationalDate = SyncOperationalDateAcrossTabs();
                rows.Add(new ReposicaoQamRow
                {
                    Id = 0,
                    DataOperacional = operationalDate,
                    Dia = operationalDate.Day,
                    MotorNumero = _currentQamUG,
                    TimestampSistema = DateTime.Now,
                    IsLocked = false
                });
            }

            QamStatusText.Text = $"Registro QAM excluído na UG-{_currentQamUG:D2}";
        }

        #endregion

        #region === NAVEGAÇÃO ENTRE ABAS ===

        private void MainTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (e.Source is not TabControl)
                return;

            SyncOperationalDateAcrossTabs();

            if (MainTabControl.SelectedIndex == 0)
            {
                LoadGeralData(_geralMonth);
                ApplyOperationalPreviewFromUGInputs();
                UpdateGeralTotals();
            }
        }

        private void ApplyOperationalPreviewFromUGInputs()
        {
            var operationalDate = GetCurrentOperationalDate();

            var previewByUg = new Dictionary<int, double>();
            foreach (var kvp in _ugDataGrids)
            {
                int ugNumber = kvp.Key;
                if (kvp.Value.ItemsSource is not ObservableCollection<ReposicaoLODetalheRow> rows)
                    continue;

                var totalUgDia = rows
                    .Where(r => r.Dia == operationalDate.Day && r.Mes == operationalDate.Month && r.Ano == operationalDate.Year)
                    .Where(r => !IsUnusedDefaultRow(r))
                    .Sum(r => Math.Max(0, r.QtdeAdicionarL));

                if (totalUgDia > 0)
                {
                    previewByUg[ugNumber] = totalUgDia;
                }
            }

            if (previewByUg.Count == 0)
                return;

            var row = _geralRows.FirstOrDefault(r =>
                r.Ano == operationalDate.Year &&
                r.Mes == operationalDate.Month &&
                r.Dia == operationalDate.Day);

            if (row == null)
            {
                row = new ReposicaoLOGeralRow
                {
                    Dia = operationalDate.Day,
                    Mes = operationalDate.Month,
                    Ano = operationalDate.Year,
                    StatusDia = "Prévia"
                };
                _geralRows.Add(row);

                var ordered = _geralRows.OrderBy(r => new DateTime(r.Ano, r.Mes, r.Dia)).ToList();
                _geralRows.Clear();
                foreach (var orderedRow in ordered)
                    _geralRows.Add(orderedRow);
            }

            row.StatusDia = "Prévia";
            for (int ug = 1; ug <= 20; ug++)
            {
                if (previewByUg.TryGetValue(ug, out var previewValue))
                    row.SetUG(ug, previewValue);
            }

            GeralStatusText.Text = $"✓ Prévia atualizada · op: {operationalDate:dd/MM/yyyy}";
        }

        #endregion
    }

    #region === MODELOS DE DADOS ===

    public class ReposicaoLOGeralRow : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        public int Dia { get; set; }
        public int Mes { get; set; }
        public int Ano { get; set; }
        public string StatusDia { get; set; } = "Prévia";

        public string DataFormatada => $"{Dia:D2}/{Mes:D2}/{Ano}";

        private double? _ug01, _ug02, _ug03, _ug04, _ug05, _ug06, _ug07, _ug08, _ug09, _ug10;
        private double? _ug11, _ug12, _ug13, _ug14, _ug15, _ug16, _ug17, _ug18, _ug19, _ug20;

        public double? UG01 { get => _ug01; set { _ug01 = value; OnPropertyChanged(nameof(UG01)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG02 { get => _ug02; set { _ug02 = value; OnPropertyChanged(nameof(UG02)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG03 { get => _ug03; set { _ug03 = value; OnPropertyChanged(nameof(UG03)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG04 { get => _ug04; set { _ug04 = value; OnPropertyChanged(nameof(UG04)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG05 { get => _ug05; set { _ug05 = value; OnPropertyChanged(nameof(UG05)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG06 { get => _ug06; set { _ug06 = value; OnPropertyChanged(nameof(UG06)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG07 { get => _ug07; set { _ug07 = value; OnPropertyChanged(nameof(UG07)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG08 { get => _ug08; set { _ug08 = value; OnPropertyChanged(nameof(UG08)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG09 { get => _ug09; set { _ug09 = value; OnPropertyChanged(nameof(UG09)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG10 { get => _ug10; set { _ug10 = value; OnPropertyChanged(nameof(UG10)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG11 { get => _ug11; set { _ug11 = value; OnPropertyChanged(nameof(UG11)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG12 { get => _ug12; set { _ug12 = value; OnPropertyChanged(nameof(UG12)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG13 { get => _ug13; set { _ug13 = value; OnPropertyChanged(nameof(UG13)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG14 { get => _ug14; set { _ug14 = value; OnPropertyChanged(nameof(UG14)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG15 { get => _ug15; set { _ug15 = value; OnPropertyChanged(nameof(UG15)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG16 { get => _ug16; set { _ug16 = value; OnPropertyChanged(nameof(UG16)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG17 { get => _ug17; set { _ug17 = value; OnPropertyChanged(nameof(UG17)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG18 { get => _ug18; set { _ug18 = value; OnPropertyChanged(nameof(UG18)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG19 { get => _ug19; set { _ug19 = value; OnPropertyChanged(nameof(UG19)); OnPropertyChanged(nameof(TotalGeral)); } }
        public double? UG20 { get => _ug20; set { _ug20 = value; OnPropertyChanged(nameof(UG20)); OnPropertyChanged(nameof(TotalGeral)); } }

        public double TotalGeral => (_ug01 ?? 0) + (_ug02 ?? 0) + (_ug03 ?? 0) + (_ug04 ?? 0) + (_ug05 ?? 0) +
                                     (_ug06 ?? 0) + (_ug07 ?? 0) + (_ug08 ?? 0) + (_ug09 ?? 0) + (_ug10 ?? 0) +
                                     (_ug11 ?? 0) + (_ug12 ?? 0) + (_ug13 ?? 0) + (_ug14 ?? 0) + (_ug15 ?? 0) +
                                     (_ug16 ?? 0) + (_ug17 ?? 0) + (_ug18 ?? 0) + (_ug19 ?? 0) + (_ug20 ?? 0);

        public void SetUG(int ugNumber, double? value)
        {
            switch (ugNumber)
            {
                case 1: UG01 = value; break;
                case 2: UG02 = value; break;
                case 3: UG03 = value; break;
                case 4: UG04 = value; break;
                case 5: UG05 = value; break;
                case 6: UG06 = value; break;
                case 7: UG07 = value; break;
                case 8: UG08 = value; break;
                case 9: UG09 = value; break;
                case 10: UG10 = value; break;
                case 11: UG11 = value; break;
                case 12: UG12 = value; break;
                case 13: UG13 = value; break;
                case 14: UG14 = value; break;
                case 15: UG15 = value; break;
                case 16: UG16 = value; break;
                case 17: UG17 = value; break;
                case 18: UG18 = value; break;
                case 19: UG19 = value; break;
                case 20: UG20 = value; break;
            }
        }

        public double? GetUG(int ugNumber)
        {
            return ugNumber switch
            {
                1 => UG01, 2 => UG02, 3 => UG03, 4 => UG04, 5 => UG05,
                6 => UG06, 7 => UG07, 8 => UG08, 9 => UG09, 10 => UG10,
                11 => UG11, 12 => UG12, 13 => UG13, 14 => UG14, 15 => UG15,
                16 => UG16, 17 => UG17, 18 => UG18, 19 => UG19, 20 => UG20,
                _ => null
            };
        }
    }

    public class ReposicaoLODetalheRow : INotifyPropertyChanged
    {
        private static OperationalSettingsRepository? _settingsRepo;

        public static void InitializeSettings(OperationalSettingsRepository repo)
        {
            _settingsRepo = repo;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        public int? Id { get; set; } // ID do registro no banco (null = novo registro)
        public int Dia { get; set; }
        public int Mes { get; set; }
        public int Ano { get; set; }
        public DateTime? TimestampSistema { get; set; } // Hora do evento de abastecimento

        private bool _isLocked;
        public bool IsLocked
        {
            get => _isLocked;
            set { _isLocked = value; OnPropertyChanged(nameof(IsLocked)); OnPropertyChanged(nameof(IsReadOnlyRow)); }
        }

        private bool _isReadOnlyRow;
        public bool IsReadOnlyRow
        {
            get => _isReadOnlyRow || _isLocked; // Bloqueado se for dia futuro OU se estiver locked
            set { _isReadOnlyRow = value; OnPropertyChanged(nameof(IsReadOnlyRow)); }
        }

        public string DataFormatada
        {
            get
            {
                if (Ano > 0 && Mes > 0 && Dia > 0)
                {
                    var data = new DateTime(Ano, Mes, Dia);
                    return data.ToString("dd/MM/yyyy");
                }
                return "";
            }
        }

        public string HoraEvento
        {
            get
            {
                if (!TimestampSistema.HasValue) return "";

                if (Ano > 0 && Mes > 0 && Dia > 0)
                {
                    var baseDate = new DateTime(Ano, Mes, Dia);
                    if (TimestampSistema.Value == baseDate.AddDays(1))
                        return "24:00";
                }

                return TimestampSistema.Value.ToString("HH:mm");
            }
            set
            {
                var baseDate = (Ano > 0 && Mes > 0 && Dia > 0)
                    ? new DateTime(Ano, Mes, Dia)
                    : DateTime.Today;

                if (string.IsNullOrWhiteSpace(value))
                {
                    TimestampSistema = baseDate;
                    OnPropertyChanged(nameof(HoraEvento));
                    return;
                }

                var parts = value.Trim().Split(':');
                if (parts.Length != 2) return;
                if (!int.TryParse(parts[0], out int hour)) return;
                if (!int.TryParse(parts[1], out int minute)) return;

                bool isValid = (hour >= 0 && hour <= 23 && minute >= 0 && minute <= 59)
                               || (hour == 24 && minute == 0);
                if (!isValid) return;

                if (hour == 24)
                {
                    TimestampSistema = baseDate.AddDays(1);
                }
                else
                {
                    TimestampSistema = new DateTime(baseDate.Year, baseDate.Month, baseDate.Day, hour, minute, 0);
                }

                OnPropertyChanged(nameof(HoraEvento));
            }
        }

        private string _statusUG = "";
        public string StatusUG
        {
            get => _statusUG;
            set { _statusUG = value; OnPropertyChanged(nameof(StatusUG)); }
        }

        private string _sondagemTurnos = "";
        public string SondagemTurnos
        {
            get => _sondagemTurnos;
            set { _sondagemTurnos = value; OnPropertyChanged(nameof(SondagemTurnos)); }
        }

        private double _nivelMaxCm;
        public double NivelMaxCm
        {
            get => _nivelMaxCm == 0 && _settingsRepo != null ? _settingsRepo.GetNivelMaxCarterCm() : _nivelMaxCm;
            set
            {
                _nivelMaxCm = value;
                OnPropertyChanged(nameof(NivelMaxCm));
                OnPropertyChanged(nameof(CompletarCm));
                OnPropertyChanged(nameof(QtdeAdicionarL));
            }
        }

        private double _nivelAtualCm;
        public double NivelAtualCm
        {
            get => _nivelAtualCm;
            set
            {
                _nivelAtualCm = value;
                OnPropertyChanged(nameof(NivelAtualCm));
                OnPropertyChanged(nameof(CompletarCm));
                OnPropertyChanged(nameof(QtdeAdicionarL));
            }
        }

        public double CompletarCm => Math.Max(0, NivelMaxCm - NivelAtualCm);
        public double QtdeAdicionarL
        {
            get
            {
                double fatorConversao = _settingsRepo?.GetFatorCmParaLitrosLO() ?? 66.0;
                return CompletarCm * fatorConversao;
            }
        }

        private double? _fluxometroInicialM3;
        public double? FluxometroInicialM3
        {
            get => _fluxometroInicialM3;
            set
            {
                _fluxometroInicialM3 = value;
                OnPropertyChanged(nameof(FluxometroInicialM3));
                OnPropertyChanged(nameof(VolumeFornecidoL));
            }
        }

        private double? _fluxometroFinalM3;
        public double? FluxometroFinalM3
        {
            get => _fluxometroFinalM3;
            set
            {
                _fluxometroFinalM3 = value;
                OnPropertyChanged(nameof(FluxometroFinalM3));
                OnPropertyChanged(nameof(VolumeFornecidoL));
            }
        }

        public double VolumeFornecidoL
        {
            get
            {
                if (FluxometroFinalM3.HasValue && FluxometroInicialM3.HasValue)
                    return (FluxometroFinalM3.Value - FluxometroInicialM3.Value) * 1000.0;
                return 0;
            }
        }

        private double _totalMensalUG;
        public double TotalMensalUG
        {
            get => _totalMensalUG;
            set { _totalMensalUG = value; OnPropertyChanged(nameof(TotalMensalUG)); }
        }

        private string _observacoes = "";
        public string Observacoes
        {
            get => _observacoes;
            set { _observacoes = value; OnPropertyChanged(nameof(Observacoes)); }
        }
    }

    #endregion

    #region === REPOSIÇÃO QAM ROW ===

    public class ReposicaoQamRow : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        public int Id { get; set; } = 0;
        public DateTime DataOperacional { get; set; }
        public DateTime TimestampSistema { get; set; } = DateTime.Now;
        public int? UsuarioId { get; set; }
        public bool IsLocked { get; set; } = false;
        public int? Dia { get; set; }
        public int? MotorNumero { get; set; }

        public string DataFormatada
        {
            get
            {
                if (DataOperacional != DateTime.MinValue)
                    return DataOperacional.ToString("dd/MM/yyyy");
                return "";
            }
        }

        public string HoraEvento
        {
            get
            {
                var baseDate = DataOperacional == DateTime.MinValue ? DateTime.Today : DataOperacional.Date;
                if (TimestampSistema == baseDate.AddDays(1))
                    return "24:00";

                return TimestampSistema.ToString("HH:mm");
            }
            set
            {
                var baseDate = DataOperacional == DateTime.MinValue ? DateTime.Today : DataOperacional.Date;

                if (string.IsNullOrWhiteSpace(value))
                {
                    TimestampSistema = baseDate;
                    OnPropertyChanged(nameof(HoraEvento));
                    return;
                }

                var parts = value.Trim().Split(':');
                if (parts.Length != 2) return;
                if (!int.TryParse(parts[0], out int hour)) return;
                if (!int.TryParse(parts[1], out int minute)) return;

                bool isValid = (hour >= 0 && hour <= 23 && minute >= 0 && minute <= 59)
                               || (hour == 24 && minute == 0);
                if (!isValid) return;

                if (hour == 24)
                {
                    TimestampSistema = baseDate.AddDays(1);
                }
                else
                {
                    TimestampSistema = new DateTime(baseDate.Year, baseDate.Month, baseDate.Day, hour, minute, 0);
                }

                OnPropertyChanged(nameof(HoraEvento));
            }
        }

        private double? _reguaInicialCm;
        public double? ReguaInicialCm
        {
            get => _reguaInicialCm;
            set
            {
                _reguaInicialCm = value;
                OnPropertyChanged(nameof(ReguaInicialCm));
                OnPropertyChanged(nameof(CompletarCm));
                OnPropertyChanged(nameof(QtdeAdicionarL));
            }
        }

        private double? _reguaFinalCm;
        public double? ReguaFinalCm
        {
            get => _reguaFinalCm;
            set
            {
                _reguaFinalCm = value;
                OnPropertyChanged(nameof(ReguaFinalCm));
                OnPropertyChanged(nameof(CompletarCm));
                OnPropertyChanged(nameof(QtdeAdicionarL));
            }
        }

        public double CompletarCm
        {
            get
            {
                if (ReguaFinalCm.HasValue && ReguaInicialCm.HasValue)
                    return Math.Max(0, ReguaFinalCm.Value - ReguaInicialCm.Value);
                return 0;
            }
        }

        public double QtdeAdicionarL
        {
            get => CompletarCm * 66.0; // Fator padrão 66 L/cm
        }

        private string _equipamentoQam = "";
        public string EquipamentoQam
        {
            get => _equipamentoQam;
            set { _equipamentoQam = value; OnPropertyChanged(nameof(EquipamentoQam)); }
        }

        private string _status = "";
        public string Status
        {
            get => _status;
            set { _status = value; OnPropertyChanged(nameof(Status)); }
        }

        private string _observacoes = "";
        public string Observacoes
        {
            get => _observacoes;
            set { _observacoes = value; OnPropertyChanged(nameof(Observacoes)); }
        }
    }

    #endregion

    #region Converters e Helpers

    /// <summary>
    /// Converte booleano para o inverso (para IsEnabled quando IsLocked = true)
    /// </summary>
    public class InverseBooleanConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            return value is bool b ? !b : true;
        }

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            return value is bool b ? !b : false;
        }
    }

    #endregion
}

