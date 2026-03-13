using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SIGO.UI.Views
{
    public partial class CrossAnalysisDialog : Window
    {
        private readonly List<HistoricosAnalisisPage.AtivoDef> _ativos;
        private readonly List<HistoricosAnalisisPage.MetricaDef> _metricas;
        private readonly bool _allowMultiSelection;
        private readonly Dictionary<string, MetricOption> _metricOptionsByKey = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, HistoricosAnalisisPage.AtivoDef> _selectedAtivosById = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, CheckBox> _ativoCheckBoxById = new(StringComparer.OrdinalIgnoreCase);

        public HistoricosAnalisisPage.AtivoDef? SelectedAtivo { get; private set; }
        public HistoricosAnalisisPage.MetricaDef? SelectedMetrica { get; private set; }
        public List<(HistoricosAnalisisPage.AtivoDef Ativo, HistoricosAnalisisPage.MetricaDef Metrica)> SelectedPairs { get; } = new();

        public CrossAnalysisDialog(
            List<HistoricosAnalisisPage.AtivoDef> ativos,
            List<HistoricosAnalisisPage.MetricaDef> metricas,
            bool allowMultiSelection = false)
        {
            InitializeComponent();

            _ativos = ativos;
            _metricas = metricas;
            _allowMultiSelection = allowMultiSelection;

            if (_allowMultiSelection)
            {
                DialogSubtitleText.Text = "Selecione um ou mais ativos e marque uma ou mais métricas compatíveis para adicionar ao gráfico.";
                DialogTitleText.Text = "Adicionar Séries ao Gráfico";
            }
            else
            {
                DialogSubtitleText.Text = "Selecione um ativo e uma métrica para cruzamento de dados.";
            }

            MetricSearchBox.Text = string.Empty;
            BuildAtivoTree();
            ApplyMetricFilter();
        }

        private void BuildAtivoTree()
        {
            AtivosTree.Items.Clear();

            var byCategory = _ativos
                .GroupBy(a => a.Categoria)
                .OrderBy(g => GetCategorySortOrder(g.Key))
                .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var category in byCategory)
            {
                var node = new TreeViewItem
                {
                    Header = category.Key,
                    IsExpanded = false,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85))
                };

                foreach (var ativo in category.OrderBy(a => a.Label))
                {
                    var ativoCheck = new CheckBox
                    {
                        Content = ativo.Label,
                        Tag = ativo,
                        FontWeight = FontWeights.Normal,
                        Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                        Margin = new Thickness(0, 2, 0, 2)
                    };
                    ativoCheck.Checked += AtivoCheckBox_Changed;
                    ativoCheck.Unchecked += AtivoCheckBox_Changed;
                    _ativoCheckBoxById[ativo.Id] = ativoCheck;

                    node.Items.Add(new TreeViewItem
                    {
                        Header = ativoCheck,
                        Tag = ativo,
                        FontWeight = FontWeights.Normal,
                        Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85))
                    });
                }

                AtivosTree.Items.Add(node);
            }
        }

        private static int GetCategorySortOrder(string? category)
        {
            if (!string.IsNullOrWhiteSpace(category)
                && category.StartsWith("UG", StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            return 1;
        }

        private void AtivoCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (sender is not CheckBox cb || cb.Tag is not HistoricosAnalisisPage.AtivoDef ativo)
            {
                return;
            }

            bool isChecked = cb.IsChecked == true;

            if (!_allowMultiSelection && isChecked)
            {
                foreach (var pair in _ativoCheckBoxById)
                {
                    if (pair.Key.Equals(ativo.Id, StringComparison.OrdinalIgnoreCase))
                        continue;
                    pair.Value.IsChecked = false;
                }
            }

            if (isChecked)
            {
                _selectedAtivosById[ativo.Id] = ativo;
            }
            else
            {
                _selectedAtivosById.Remove(ativo.Id);
            }

            LoadMetricOptionsForSelectedAtivos();
        }

        private void LoadMetricOptionsForSelectedAtivos()
        {
            var selectedMetricKeys = _metricOptionsByKey.Values
                .Where(m => m.IsChecked)
                .Select(m => GetMetricKey(m.Metrica))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            _metricOptionsByKey.Clear();

            var selectedAtivos = _selectedAtivosById.Values.ToList();
            if (selectedAtivos.Count == 0)
            {
                ApplyMetricFilter();
                return;
            }

            var options = _metricas
                .Where(m => selectedAtivos.Any(a => IsMetricaAplicavelAoAtivo(a, m)))
                .Select(m => new MetricOption
                {
                    Metrica = m,
                    Texto = $"{m.Label} {m.Unidade}".Trim(),
                    IsChecked = selectedMetricKeys.Contains(GetMetricKey(m))
                })
                .OrderBy(m => m.Texto)
                .ToList();

            foreach (var option in options)
            {
                _metricOptionsByKey[GetMetricKey(option.Metrica)] = option;
            }

            ApplyMetricFilter();
        }

        private static bool IsMetricaAplicavelAoAtivo(HistoricosAnalisisPage.AtivoDef ativo, HistoricosAnalisisPage.MetricaDef metrica)
        {
            return metrica.ApplicableTo.Any(a => a.Equals(ativo.Categoria, StringComparison.OrdinalIgnoreCase))
                || metrica.ApplicableTo.Any(a => a.Equals("Global", StringComparison.OrdinalIgnoreCase));
        }

        private void MetricSearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            ApplyMetricFilter();
        }

        private void ApplyMetricFilter()
        {
            if (MetricListPanel == null)
                return;

            MetricListPanel.Children.Clear();
            var filter = (MetricSearchBox?.Text ?? string.Empty).Trim();

            var options = _metricOptionsByKey.Values
                .Where(o => string.IsNullOrWhiteSpace(filter)
                    || o.Texto.Contains(filter, StringComparison.OrdinalIgnoreCase)
                    || (o.Metrica.Suffix?.Contains(filter, StringComparison.OrdinalIgnoreCase) ?? false))
                .OrderBy(o => o.Texto)
                .ToList();

            if (options.Count == 0)
            {
                MetricListPanel.Children.Add(new TextBlock
                {
                    Text = _selectedAtivosById.Count == 0
                        ? "Selecione pelo menos um ativo para listar as métricas."
                        : "Nenhuma métrica encontrada para este filtro.",
                    FontSize = 11,
                    Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                    Margin = new Thickness(2, 4, 2, 0)
                });
                return;
            }

            foreach (var option in options)
            {
                var cb = new CheckBox
                {
                    Content = option.Texto,
                    Tag = option,
                    IsChecked = option.IsChecked,
                    FontSize = 11,
                    Margin = new Thickness(0, 2, 0, 2),
                    Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85))
                };
                cb.Checked += MetricCheckBox_Changed;
                cb.Unchecked += MetricCheckBox_Changed;
                MetricListPanel.Children.Add(cb);
            }
        }

        private void MetricCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (sender is not CheckBox cb || cb.Tag is not MetricOption option)
                return;

            option.IsChecked = cb.IsChecked == true;

            if (!_allowMultiSelection && option.IsChecked)
            {
                // Modo single: garante uma única métrica marcada.
                foreach (var other in _metricOptionsByKey.Values)
                {
                    if (ReferenceEquals(other, option))
                        continue;
                    other.IsChecked = false;
                }

                ApplyMetricFilter();
            }
        }

        private void Adicionar_Click(object sender, RoutedEventArgs e)
        {
            var ativosSelecionados = _selectedAtivosById.Values.ToList();
            if (ativosSelecionados.Count == 0)
            {
                MessageBox.Show("Selecione pelo menos um ativo para continuar.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var selecionadas = _metricOptionsByKey.Values
                .Where(m => m.IsChecked)
                .ToList();

            if (_allowMultiSelection)
            {
                if (selecionadas.Count == 0)
                {
                    MessageBox.Show("Selecione ao menos uma métrica para adicionar.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                SelectedPairs.Clear();
                foreach (var ativo in ativosSelecionados)
                {
                    foreach (var item in selecionadas)
                    {
                        if (IsMetricaAplicavelAoAtivo(ativo, item.Metrica))
                        {
                            SelectedPairs.Add((ativo, item.Metrica));
                        }
                    }
                }

                if (SelectedPairs.Count == 0)
                {
                    MessageBox.Show("As métricas selecionadas não são compatíveis com os ativos marcados.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                SelectedAtivo = SelectedPairs[0].Ativo;
                SelectedMetrica = selecionadas[0].Metrica;
                DialogResult = true;
                Close();
                return;
            }

            if (selecionadas.Count == 0)
            {
                MessageBox.Show("Selecione uma métrica para cruzar.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var metrica = selecionadas[0];
            var ativoSingle = ativosSelecionados[0];

            SelectedAtivo = ativoSingle;
            SelectedMetrica = metrica.Metrica;
            SelectedPairs.Clear();
            SelectedPairs.Add((ativoSingle, metrica.Metrica));
            DialogResult = true;
            Close();
        }

        private void Cancelar_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private static string GetMetricKey(HistoricosAnalisisPage.MetricaDef metrica)
            => $"{metrica.Suffix}|{metrica.Label}|{metrica.Unidade}";

        private sealed class MetricOption
        {
            public required HistoricosAnalisisPage.MetricaDef Metrica { get; init; }
            public required string Texto { get; init; }
            public bool IsChecked { get; set; }
        }
    }
}
