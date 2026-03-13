using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SIGO.Auth.Services;
using SIGO.Core.Models;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.UI.Views
{
    public partial class PerturbationPanelPage : Page
    {
        private readonly DatabaseManager? _dbManager;
        private readonly SessionManager _sessionManager;
        private readonly PerturbationRepository? _repository;
        private readonly OperationalSettingsRepository? _operationalSettingsRepository;
        private readonly CompanyLogoRepository? _logoRepository;
        private readonly AppSettingsRepository? _appSettingsRepository;
        private readonly ObservableCollection<PerturbationEvent> _records = new();
        private readonly ObservableCollection<PerturbationEvent> _openRecords = new();
        private readonly ObservableCollection<GroupSummaryViewModel> _groupSummary = new();
        private List<PerturbationEvent> _filteredRecords = new();
        private bool _isCreatingNewPerturbation;
        private static readonly Encoding Utf8BomEncoding = new UTF8Encoding(true);

        private static readonly IReadOnlyDictionary<int, string> UgToGroupMap = new Dictionary<int, string>
        {
            { 1, "01G1-A" }, { 2, "01G1-A" }, { 3, "01G1-A" }, { 4, "01G1-A" }, { 5, "01G1-A" },
            { 6, "01G1-B" }, { 7, "01G1-B" }, { 8, "01G1-B" }, { 9, "01G1-B" }, { 10, "01G1-B" },
            { 11, "01G2-A" }, { 12, "01G2-A" }, { 13, "01G2-A" }, { 14, "01G2-A" }, { 15, "01G2-A" },
            { 16, "01G2-B" }, { 17, "01G2-B" }, { 18, "01G2-B" }, { 19, "01G2-B" }, { 20, "01G2-B" }
        };

        public PerturbationPanelPage()
        {
            InitializeComponent();

            _dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
            _sessionManager = Application.Current.Properties["SessionManager"] as SessionManager ?? new SessionManager();
            _repository = _dbManager != null ? new PerturbationRepository(_dbManager) : null;
            _operationalSettingsRepository = _dbManager != null ? new OperationalSettingsRepository(_dbManager) : null;
            _logoRepository = _dbManager != null ? new CompanyLogoRepository(_dbManager) : null;
            _appSettingsRepository = _dbManager != null ? new AppSettingsRepository(_dbManager) : null;

            InitializeFilters();
            InitializeCollections();
            LoadExistingRecords();
            PrepareNewRecord();
            RefreshDashboard();
        }

        private void LoadExistingRecords()
        {
            _records.Clear();
            if (_repository == null)
            {
                return;
            }

            foreach (var item in _repository.GetAll())
            {
                _records.Add(item);
            }

            RefreshOpenRecords();
        }

        private void InitializeFilters()
        {
            for (int ug = 1; ug <= 20; ug++)
            {
                UgNumeroComboBox.Items.Add(ug);
                FiltroUgIndividualComboBox.Items.Add(ug);
            }

            FiltroGrupoComboBox.Items.Add(string.Empty);
            FiltroGrupoComboBox.Items.Add("01G1-A");
            FiltroGrupoComboBox.Items.Add("01G1-B");
            FiltroGrupoComboBox.Items.Add("01G2-A");
            FiltroGrupoComboBox.Items.Add("01G2-B");

            UgNumeroComboBox.SelectedIndex = 0;
            FiltroGrupoComboBox.SelectedIndex = 0;
        }

        private void InitializeCollections()
        {
            RegistroGrid.ItemsSource = _openRecords;
            HistoricoGrid.ItemsSource = null;
            GroupSummaryItemsControl.ItemsSource = _groupSummary;
            _filteredRecords = _records.ToList();
            RefreshOpenRecords();
        }

        private void PrepareNewRecord()
        {
            DataHoraInicioPicker.SelectedDate = DateTime.Now;
            HoraInicioTextBox.Text = DateTime.Now.ToString("HH:mm");
            DataHoraFimPicker.SelectedDate = null;
            HoraFimTextBox.Text = string.Empty;
            DescricaoTextBox.Text = string.Empty;
            CausaTextBox.Text = string.Empty;
            AcoesTextBox.Text = string.Empty;
            ObservacoesTextBox.Text = string.Empty;
            _isCreatingNewPerturbation = true;
            SetFormMode(isNew: true);

            if (UgNumeroComboBox.SelectedItem is int ug)
            {
                GrupoTextBox.Text = ResolveGroupByUg(ug);
            }
        }

        private void RefreshOpenRecords()
        {
            _openRecords.Clear();
            foreach (var item in _records
                .Where(x => !x.DataHoraFim.HasValue)
                .OrderByDescending(x => x.DataHoraInicio))
            {
                _openRecords.Add(item);
            }

            if (!_isCreatingNewPerturbation)
            {
                var selectedId = (RegistroGrid.SelectedItem as PerturbationEvent)?.Id;
                var reselection = _openRecords.FirstOrDefault(x => x.Id == selectedId) ?? _openRecords.FirstOrDefault();
                if (reselection != null)
                {
                    RegistroGrid.SelectedItem = reselection;
                    FillFormFromRecord(reselection);
                    SetFormMode(isNew: false);
                    return;
                }
            }

            if (!_isCreatingNewPerturbation && _openRecords.Count == 0)
            {
                PrepareNewRecord();
            }
        }

        private void SetFormMode(bool isNew)
        {
            // Em edição de evento aberto, UG/Grupo/Início são ancorados ao registro selecionado.
            UgNumeroComboBox.IsEnabled = isNew;
            DataHoraInicioPicker.IsEnabled = isNew;
            HoraInicioTextBox.IsEnabled = isNew;
            GrupoTextBox.IsEnabled = false;
        }

        private void FillFormFromRecord(PerturbationEvent selected)
        {
            UgNumeroComboBox.SelectedItem = selected.UgNumero;
            GrupoTextBox.Text = selected.Grupo;
            DataHoraInicioPicker.SelectedDate = selected.DataHoraInicio.Date;
            HoraInicioTextBox.Text = selected.DataHoraInicio.ToString("HH:mm");
            DataHoraFimPicker.SelectedDate = selected.DataHoraFim?.Date;
            HoraFimTextBox.Text = selected.DataHoraFim.HasValue ? selected.DataHoraFim.Value.ToString("HH:mm") : string.Empty;
            DescricaoTextBox.Text = selected.DescricaoPerturbacao;
            CausaTextBox.Text = selected.CausaProvavel;
            AcoesTextBox.Text = selected.AcoesTomadas;
            ObservacoesTextBox.Text = selected.Observacoes;
        }

        private static (DateTime Start, DateTime EndExclusive) GetMonthWindow(DateTime reference)
        {
            var start = new DateTime(reference.Year, reference.Month, 1, 0, 0, 0, DateTimeKind.Local);
            var endExclusive = start.AddMonths(1);
            return (start, endExclusive);
        }

        private static double CalculateDowntimeHoursInWindow(PerturbationEvent evt, DateTime windowStart, DateTime windowEndExclusive)
        {
            var eventStart = evt.DataHoraInicio;
            var rawEventEnd = evt.DataHoraFim ?? DateTime.Now;
            var eventEnd = rawEventEnd < DateTime.Now ? rawEventEnd : DateTime.Now;

            var overlapStart = eventStart > windowStart ? eventStart : windowStart;
            var overlapEnd = eventEnd < windowEndExclusive ? eventEnd : windowEndExclusive;
            if (overlapEnd <= overlapStart)
            {
                return 0;
            }

            return (overlapEnd - overlapStart).TotalHours;
        }

        private static List<PerturbationEvent> ClipRecordsToWindow(IEnumerable<PerturbationEvent> records, DateTime windowStart, DateTime windowEndExclusive)
        {
            var clipped = new List<PerturbationEvent>();
            foreach (var evt in records)
            {
                var eventStart = evt.DataHoraInicio;
                var rawEnd = evt.DataHoraFim ?? DateTime.Now;
                var eventEnd = rawEnd < DateTime.Now ? rawEnd : DateTime.Now;

                var overlapStart = eventStart > windowStart ? eventStart : windowStart;
                var overlapEnd = eventEnd < windowEndExclusive ? eventEnd : windowEndExclusive;
                if (overlapEnd <= overlapStart)
                {
                    continue;
                }

                clipped.Add(new PerturbationEvent
                {
                    Id = evt.Id,
                    DataOperacional = overlapStart.Date,
                    TimestampSistema = evt.TimestampSistema,
                    UsuarioId = evt.UsuarioId,
                    SupervisorNome = evt.SupervisorNome,
                    UgNumero = evt.UgNumero,
                    Grupo = evt.Grupo,
                    BaoCodigo = evt.BaoCodigo,
                    DataHoraInicio = overlapStart,
                    DataHoraFim = overlapEnd,
                    DescricaoPerturbacao = evt.DescricaoPerturbacao,
                    CausaProvavel = evt.CausaProvavel,
                    AcoesTomadas = evt.AcoesTomadas,
                    Observacoes = evt.Observacoes
                });
            }

            return clipped;
        }

        private static string ResolveGroupByUg(int ug)
        {
            if (UgToGroupMap.TryGetValue(ug, out var group))
            {
                return group;
            }

            return "--";
        }

        private static string ResolveBaoByGroup(string group)
        {
            return group switch
            {
                "01G1-A" => "BAO901",
                "01G1-B" => "BAO902",
                "01G2-A" => "BAO903",
                "01G2-B" => "BAO904",
                _ => string.Empty
            };
        }

        private void RefreshDashboard()
        {
            RefreshOpenRecords();
            KpiTotalEventosText.Text = _records.Count.ToString();

            var monthWindow = GetMonthWindow(DateTime.Now);
            var monthlyRecordsClipped = ClipRecordsToWindow(_records, monthWindow.Start, monthWindow.EndExclusive);
            var monthHours = monthlyRecordsClipped.Sum(r => r.DuracaoHoras);
            KpiIndisponibilidadeText.Text = monthHours.ToString("N2");
            KpiMttrText.Text = monthlyRecordsClipped.Any() ? (monthHours / monthlyRecordsClipped.Count).ToString("N2") : "--";
            KpiMtbfText.Text = ComputeMtbf(monthlyRecordsClipped);

            var potenciaUgKw = _operationalSettingsRepository?.GetPotenciaNominalGlobal() ?? 8430.0;
            var potenciaUgMw = potenciaUgKw / 1000.0;
            var indisponiveisAgora = GetUnavailableUgsNow(_records, DateTime.Now);
            var potenciaIndisponivelMw = indisponiveisAgora.Count * potenciaUgMw;
            var potenciaDisponivelMw = Math.Max(0, (potenciaUgMw * 20.0) - potenciaIndisponivelMw);
            KpiPotenciaDisponivelText.Text = potenciaDisponivelMw.ToString("N2");
            KpiPotenciaIndisponivelText.Text = potenciaIndisponivelMw.ToString("N2");

            _groupSummary.Clear();
            var allGroups = UgToGroupMap.Values.Distinct().OrderBy(x => x).ToList();
            var byGroup = allGroups
                .Select(groupName =>
                {
                    var evts = _records.Where(r => r.Grupo == groupName).ToList();
                    var evtsMonthlyClipped = ClipRecordsToWindow(evts, monthWindow.Start, monthWindow.EndExclusive);
                    var total = evtsMonthlyClipped.Sum(x => x.DuracaoHoras);
                    var count = evtsMonthlyClipped.Count;
                    var mttr = count > 0 ? (total / count).ToString("N2") : "--";
                    var mtbf = ComputeMtbf(evtsMonthlyClipped);
                    var ugsDoGrupo = UgToGroupMap.Where(x => x.Value == groupName).Select(x => x.Key).ToHashSet();
                    var potenciaNominalGrupoMw = ugsDoGrupo.Count * potenciaUgMw;
                    var indisponiveisGrupo = indisponiveisAgora.Count(ugsDoGrupo.Contains);
                    var potenciaIndisponivelGrupoMw = indisponiveisGrupo * potenciaUgMw;
                    var potenciaDisponivelGrupoMw = Math.Max(0, potenciaNominalGrupoMw - potenciaIndisponivelGrupoMw);
                    var disponibilidadePercent = potenciaNominalGrupoMw <= 0
                        ? 0
                        : (potenciaDisponivelGrupoMw / potenciaNominalGrupoMw) * 100.0;
                    return new GroupSummaryViewModel
                    {
                        Grupo = groupName,
                        TotalEventos = evts.Count,
                        TotalHoras = total,
                        Mttr = mttr,
                        Mtbf = mtbf,
                        PotenciaNominalMw = potenciaNominalGrupoMw.ToString("N2"),
                        PotenciaDisponivelMw = potenciaDisponivelGrupoMw.ToString("N2"),
                        PotenciaIndisponivelMw = potenciaIndisponivelGrupoMw.ToString("N2"),
                        DisponibilidadePercent = disponibilidadePercent,
                        DisponibilidadeLabel = $"Disponibilidade: {disponibilidadePercent:N1}%"
                    };
                })
                .ToList();

            if (!byGroup.Any())
            {
                _groupSummary.Add(new GroupSummaryViewModel
                {
                    Grupo = "Sem eventos",
                    TotalEventos = 0,
                    TotalHoras = 0,
                    DisponibilidadePercent = 0,
                    DisponibilidadeLabel = "Disponibilidade: --"
                });
            }
            else
            {
                foreach (var item in byGroup)
                {
                    _groupSummary.Add(item);
                }
            }
        }

        private void UgNumeroComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (UgNumeroComboBox.SelectedItem is int ug)
            {
                GrupoTextBox.Text = ResolveGroupByUg(ug);
            }
        }

        private void NovoButton_Click(object sender, RoutedEventArgs e)
        {
            _isCreatingNewPerturbation = true;
            RegistroGrid.UnselectAll();
            PrepareNewRecord();
        }

        private void SalvarButton_Click(object sender, RoutedEventArgs e)
        {
            if (UgNumeroComboBox.SelectedItem is not int ug)
            {
                MessageBox.Show("Selecione uma UG valida.", "Validacao", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!DataHoraInicioPicker.SelectedDate.HasValue)
            {
                MessageBox.Show("Data/Hora Inicio e obrigatoria.", "Validacao", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrWhiteSpace(DescricaoTextBox.Text))
            {
                MessageBox.Show("Descricao da perturbacao e obrigatoria.", "Validacao", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var inicioDate = DataHoraInicioPicker.SelectedDate!.Value.Date;
            if (string.IsNullOrWhiteSpace(HoraInicioTextBox.Text) ||
                !TimeSpan.TryParseExact(HoraInicioTextBox.Text.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out var horaInicioSpan))
            {
                MessageBox.Show("Hora de início obrigatória e no formato HH:mm (ex: 14:30).", "Validação", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var inicio = inicioDate.Add(horaInicioSpan);

            DateTime? fim = null;
            if (DataHoraFimPicker.SelectedDate.HasValue)
            {
                var fimDate = DataHoraFimPicker.SelectedDate.Value.Date;
                if (string.IsNullOrWhiteSpace(HoraFimTextBox.Text) ||
                    !TimeSpan.TryParseExact(HoraFimTextBox.Text.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out var horaFimSpan))
                {
                    MessageBox.Show("Ao informar data de fim, a hora de fim é obrigatória no formato HH:mm (ex: 16:45).", "Validação", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                fim = fimDate.Add(horaFimSpan);
            }

            if (fim.HasValue && fim.Value < inicio)
            {
                MessageBox.Show("Data/Hora Fim não pode ser menor que Data/Hora Início.", "Validação", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var session = _sessionManager.CurrentSession;
            var supervisor = (session?.FullName ?? session?.Username ?? string.Empty).Trim();
            var group = ResolveGroupByUg(ug);

            var record = new PerturbationEvent
            {
                DataOperacional = DateTime.Today,
                TimestampSistema = DateTime.Now,
                UsuarioId = session?.UserId,
                SupervisorNome = supervisor,
                UgNumero = ug,
                Grupo = group,
                BaoCodigo = ResolveBaoByGroup(group),
                DataHoraInicio = inicio,
                DataHoraFim = fim,
                DescricaoPerturbacao = DescricaoTextBox.Text.Trim(),
                CausaProvavel = CausaTextBox.Text.Trim(),
                AcoesTomadas = AcoesTextBox.Text.Trim(),
                Observacoes = ObservacoesTextBox.Text.Trim()
            };

            var selected = RegistroGrid.SelectedItem as PerturbationEvent;

            if (!_isCreatingNewPerturbation && selected == null)
            {
                MessageBox.Show("Selecione um evento aberto para editar/fechar ou clique em Novo para abrir uma nova perturbação.", "Validação", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (selected == null && !fim.HasValue)
            {
                var ugHasOpenEvent = _records.Any(x => x.UgNumero == ug && !x.DataHoraFim.HasValue);
                if (ugHasOpenEvent)
                {
                    MessageBox.Show("Esta UG já possui uma perturbação em aberto. Conclua o evento aberto antes de lançar outro.", "Validação", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            if (selected == null)
            {
                if (_repository != null)
                {
                    record.Id = _repository.Create(record);
                }

                _records.Add(record);
                _isCreatingNewPerturbation = false;
            }
            else
            {
                record.Id = selected.Id;

                selected.DataOperacional = record.DataOperacional;
                selected.TimestampSistema = record.TimestampSistema;
                selected.UsuarioId = record.UsuarioId;
                selected.SupervisorNome = record.SupervisorNome;
                selected.UgNumero = record.UgNumero;
                selected.Grupo = record.Grupo;
                selected.BaoCodigo = record.BaoCodigo;
                selected.DataHoraInicio = record.DataHoraInicio;
                selected.DataHoraFim = record.DataHoraFim;
                selected.DescricaoPerturbacao = record.DescricaoPerturbacao;
                selected.CausaProvavel = record.CausaProvavel;
                selected.AcoesTomadas = record.AcoesTomadas;
                selected.Observacoes = record.Observacoes;

                if (_repository != null)
                {
                    _repository.Update(selected);
                }

                var index = _records.IndexOf(selected);
                if (index >= 0)
                {
                    _records[index] = selected;
                }

                if (selected.DataHoraFim.HasValue)
                {
                    _isCreatingNewPerturbation = true;
                }
            }

            RefreshOpenRecords();
            RefreshDashboard();
            PrepareNewRecord();
        }

        private void ExcluirButton_Click(object sender, RoutedEventArgs e)
        {
            var selected2 = RegistroGrid.SelectedItem as PerturbationEvent;
            if (selected2 == null)
            {
                MessageBox.Show("Selecione um registro para excluir.", "Informacao", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (selected2.Id > 0 && _repository != null)
            {
                _repository.Delete(selected2.Id);
            }

            _records.Remove(selected2);
            RefreshOpenRecords();
            RefreshDashboard();
            PrepareNewRecord();
        }

        private void RegistroGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var selected = RegistroGrid.SelectedItem as PerturbationEvent;
            if (selected == null)
            {
                return;
            }

            _isCreatingNewPerturbation = false;
            SetFormMode(isNew: false);
            FillFormFromRecord(selected);
        }

        private void FiltroGrupoComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var selectedGroup = FiltroGrupoComboBox.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(selectedGroup))
            {
                FiltroUgIndividualComboBox.IsEnabled = true;
                return;
            }

            FiltroUgIndividualComboBox.SelectedItem = null;
            FiltroUgIndividualComboBox.IsEnabled = false;
        }

        private void AplicarFiltrosButton_Click(object sender, RoutedEventArgs e)
        {
            _filteredRecords = QueryFilteredRecords();
            HistoricoGrid.ItemsSource = _filteredRecords;
        }

        private List<PerturbationEvent> QueryFilteredRecords()
        {
            var dateIni = FiltroDataInicialPicker.SelectedDate;
            var dateEnd = FiltroDataFinalPicker.SelectedDate;
            var group = FiltroGrupoComboBox.SelectedItem as string;
            int? ug = FiltroUgIndividualComboBox.SelectedItem as int?;

            if (!string.IsNullOrWhiteSpace(group))
            {
                ug = null;
            }

            var texto = FiltroTextoBusca?.Text?.Trim() ?? string.Empty;
            DateTime? filterStart = dateIni?.Date;
            DateTime? filterEndExclusive = dateEnd?.Date.AddDays(1);

            IEnumerable<PerturbationEvent> query;

            if (_repository != null)
            {
                query = _repository.GetByFilter(dateIni, dateEnd, group, ug);
            }
            else
            {
                query = _records;
                if (filterStart.HasValue)
                    query = query.Where(x => (x.DataHoraFim ?? DateTime.Now) >= filterStart.Value);
                if (filterEndExclusive.HasValue)
                    query = query.Where(x => x.DataHoraInicio < filterEndExclusive.Value);
                if (!string.IsNullOrWhiteSpace(group))
                    query = query.Where(x => x.Grupo == group);
                else if (ug.HasValue)
                    query = query.Where(x => x.UgNumero == ug.Value);
            }

            if (!string.IsNullOrWhiteSpace(texto))
            {
                query = query.Where(x =>
                    (x.DescricaoPerturbacao ?? string.Empty).Contains(texto, StringComparison.OrdinalIgnoreCase) ||
                    (x.CausaProvavel ?? string.Empty).Contains(texto, StringComparison.OrdinalIgnoreCase) ||
                    (x.AcoesTomadas ?? string.Empty).Contains(texto, StringComparison.OrdinalIgnoreCase));
            }

            if (filterStart.HasValue || filterEndExclusive.HasValue)
            {
                var start = filterStart ?? DateTime.MinValue;
                var endExclusive = filterEndExclusive ?? DateTime.Now.AddDays(1);
                query = ClipRecordsToWindow(query, start, endExclusive);
            }

            return query
                .OrderByDescending(x => x.DataHoraInicio)
                .ToList();
        }

        private void RelatorioUgButton_Click(object sender, RoutedEventArgs e)
        {
            var data = QueryFilteredRecords();
            var ugDistinct = data.Select(x => x.UgNumero).Distinct().ToList();

            if (ugDistinct.Count != 1)
            {
                MessageBox.Show("Para relatorio individual, filtre exatamente 1 UG.", "Relatorio UG", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var html = BuildIndividualReportHtml(data, ugDistinct[0]);
            _filteredRecords = data;
            var title = $"UG {ugDistinct[0]:00} — Relatório de Perturbações";
            new PerturbationReportWindow(html, data, "individual", title) { Owner = Window.GetWindow(this) }.Show();
        }

        private void RelatorioConsolidadoButton_Click(object sender, RoutedEventArgs e)
        {
            var data = QueryFilteredRecords();
            var html = BuildConsolidatedReportHtml(data);
            _filteredRecords = data;
            var title = "Relatório Consolidado de Perturbações";
            new PerturbationReportWindow(html, data, "consolidated", title) { Owner = Window.GetWindow(this) }.Show();
        }

        private void ExportarCsvButton_Click(object sender, RoutedEventArgs e)
        {
            var data = QueryFilteredRecords();
            if (!data.Any())
            {
                MessageBox.Show("Nenhum evento no filtro atual.", "CSV", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var sfd = new SaveFileDialog
            {
                Filter = "CSV (*.csv)|*.csv",
                FileName = $"Perturbacoes_{DateTime.Now:yyyyMMdd_HHmm}.csv"
            };

            if (sfd.ShowDialog() != true)
            {
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine("sep=;");
            sb.AppendLine("DataOperacional;UgNumero;Grupo;BaoCodigo;DataHoraInicio;DataHoraFim;DuracaoHoras;DescricaoPerturbacao;CausaProvavel;AcoesTomadas;Observacoes");

            foreach (var item in data)
            {
                sb.AppendLine(string.Join(";", new[]
                {
                    item.DataOperacional.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                    item.UgNumero.ToString(CultureInfo.InvariantCulture),
                    EscapeCsv(item.Grupo),
                    EscapeCsv(item.BaoCodigo),
                    item.DataHoraInicio.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
                    item.DataHoraFim?.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) ?? string.Empty,
                    item.DuracaoHoras.ToString("N2", CultureInfo.InvariantCulture),
                    EscapeCsv(item.DescricaoPerturbacao),
                    EscapeCsv(item.CausaProvavel),
                    EscapeCsv(item.AcoesTomadas),
                    EscapeCsv(item.Observacoes)
                }));
            }

            File.WriteAllText(sfd.FileName, sb.ToString(), Utf8BomEncoding);
        }

        private void ExportarDashboardCsvButton_Click(object sender, RoutedEventArgs e)
        {
            var sfd = new SaveFileDialog
            {
                Filter = "CSV (*.csv)|*.csv",
                FileName = $"Dashboard_Perturbacoes_{DateTime.Now:yyyyMMdd_HHmm}.csv"
            };

            if (sfd.ShowDialog() != true)
            {
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine("sep=;");
            sb.AppendLine("Indicador;Valor");
            sb.AppendLine($"Total de Eventos;{KpiTotalEventosText.Text}");
            sb.AppendLine($"Indisponibilidade (h);{KpiIndisponibilidadeText.Text}");
            sb.AppendLine($"MTTR (h);{KpiMttrText.Text}");
            sb.AppendLine($"MTBF (h);{KpiMtbfText.Text}");
            sb.AppendLine($"MW Disponível;{KpiPotenciaDisponivelText.Text}");
            sb.AppendLine($"MW Indisponível;{KpiPotenciaIndisponivelText.Text}");
            sb.AppendLine();
            sb.AppendLine("Grupo;Eventos;Indisp. (h);MTTR (h);MTBF (h);Nominal (MW);Disp. (MW);Indisp. (MW);Disponibilidade (%)");

            foreach (var group in _groupSummary)
            {
                sb.AppendLine(string.Join(";", new[]
                {
                    EscapeCsv(group.Grupo),
                    group.TotalEventos.ToString(CultureInfo.InvariantCulture),
                    group.TotalHoras.ToString("N2", CultureInfo.InvariantCulture),
                    group.Mttr,
                    group.Mtbf,
                    group.PotenciaNominalMw,
                    group.PotenciaDisponivelMw,
                    group.PotenciaIndisponivelMw,
                    group.DisponibilidadePercent.ToString("N2", CultureInfo.InvariantCulture)
                }));
            }

            File.WriteAllText(sfd.FileName, sb.ToString(), Utf8BomEncoding);
            MessageBox.Show("Dashboard exportado com sucesso.", "Exportação", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private static string EscapeCsv(string? value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Replace(';', ',').Replace('\r', ' ').Replace('\n', ' ');
        }

        private void EyeButton_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as System.Windows.Controls.Button)?.Tag is not PerturbationEvent record) return;
            var data = new List<PerturbationEvent> { record };
            var html = BuildIndividualReportHtml(data, record.UgNumero);
            var title = $"UG {record.UgNumero:00} — {record.DataOperacional:dd/MM/yyyy} — Relatório";
            new PerturbationReportWindow(html, data, "individual", title) { Owner = Window.GetWindow(this) }.Show();
        }

        private string BuildIndividualReportHtml(List<PerturbationEvent> records, int ug)
        {
            var template = LoadTemplateHtml("PERTURBACOES_UG.html");
            var ordered = records.OrderBy(x => x.DataHoraInicio).ToList();
            var totalHours = ordered.Sum(x => x.DuracaoHoras);
            var mttr = ordered.Count == 0 ? "--" : (totalHours / ordered.Count).ToString("N2", CultureInfo.InvariantCulture);
            var mtbf = ComputeMtbf(ordered);
            var groupName = ordered.FirstOrDefault()?.Grupo ?? ResolveGroupByUg(ug);
            var periodStart = ordered.Any() ? ordered.Min(x => x.DataOperacional).ToString("dd/MM/yyyy") : "--";
            var periodEnd = ordered.Any() ? ordered.Max(x => x.DataOperacional).ToString("dd/MM/yyyy") : "--";

            var summaryRows = ordered
                .GroupBy(x => string.IsNullOrWhiteSpace(x.CausaProvavel) ? "Não informado" : x.CausaProvavel)
                .OrderByDescending(g => g.Count())
                .Select(g => $"<tr><td>{HtmlEncode(g.Key)}</td><td>{g.Count()}</td><td>{g.Sum(x => x.DuracaoHoras).ToString("N2", CultureInfo.InvariantCulture)}</td></tr>")
                .ToList();

            var eventRows = ordered
                .Select(x =>
                    $"<tr><td>{x.DataHoraInicio:dd/MM/yyyy HH:mm}</td><td>{(x.DataHoraFim.HasValue ? x.DataHoraFim.Value.ToString("dd/MM/yyyy HH:mm") : "--")}</td><td>{x.DuracaoHoras.ToString("N2", CultureInfo.InvariantCulture)}</td><td>{HtmlEncode(x.DescricaoPerturbacao)}</td><td>{HtmlEncode(x.CausaProvavel)}</td><td>{HtmlEncode(ConcatActionsAndNotes(x))}</td></tr>")
                .ToList();

            return template
                .Replace("{{LogoHtml}}", BuildLogoHtml())
                .Replace("{{UnitName}}", ug.ToString("00", CultureInfo.InvariantCulture))
                .Replace("{{GroupName}}", HtmlEncode(groupName))
                .Replace("{{PeriodStart}}", periodStart)
                .Replace("{{PeriodEnd}}", periodEnd)
                .Replace("{{EmissionDate}}", DateTime.Now.ToString("dd/MM/yyyy HH:mm"))
                .Replace("{{TotalEvents}}", ordered.Count.ToString(CultureInfo.InvariantCulture))
                .Replace("{{MTTR}}", mttr)
                .Replace("{{MTBF}}", mtbf)
                .Replace("{{TotalDowntime}}", totalHours.ToString("N2", CultureInfo.InvariantCulture))
                .Replace("{{SummaryBody}}", summaryRows.Any() ? string.Join(Environment.NewLine, summaryRows) : "<tr><td colspan=\"3\">Sem dados no recorte.</td></tr>")
                .Replace("{{EventsBody}}", eventRows.Any() ? string.Join(Environment.NewLine, eventRows) : "<tr><td colspan=\"6\">Sem eventos no recorte.</td></tr>");
        }

        private string BuildConsolidatedReportHtml(List<PerturbationEvent> records)
        {
            var template = LoadTemplateHtml("PERTURBACOES_CONSOLIDADO.html");
            var ordered = records.OrderBy(x => x.DataHoraInicio).ToList();
            var totalHours = ordered.Sum(x => x.DuracaoHoras);
            var mttr = ordered.Count == 0 ? "--" : (totalHours / ordered.Count).ToString("N2", CultureInfo.InvariantCulture);
            var mtbf = ComputeMtbf(ordered);
            var periodStart = ordered.Any() ? ordered.Min(x => x.DataOperacional).ToString("dd/MM/yyyy") : "--";
            var periodEnd = ordered.Any() ? ordered.Max(x => x.DataOperacional).ToString("dd/MM/yyyy") : "--";

            var selectedGroup = FiltroGrupoComboBox.SelectedItem as string;
            var filterLabel = !string.IsNullOrWhiteSpace(selectedGroup)
                ? $"Grupo {selectedGroup}"
                : "Múltiplas UGs / Todas as UGs";

            var topFrequency = ordered
                .GroupBy(x => x.UgNumero)
                .OrderByDescending(g => g.Count())
                .Take(5)
                .Select(g => $"<li>UG {g.Key:00} ({g.First().Grupo}) - {g.Count()} evento(s)</li>")
                .ToList();

            var topDowntime = ordered
                .GroupBy(x => x.UgNumero)
                .Select(g => new { Ug = g.Key, Grupo = g.First().Grupo, Hours = g.Sum(x => x.DuracaoHoras) })
                .OrderByDescending(x => x.Hours)
                .Take(5)
                .Select(x => $"<li>UG {x.Ug:00} ({x.Grupo}) - {x.Hours.ToString("N2", CultureInfo.InvariantCulture)} h</li>")
                .ToList();

            var eventRows = ordered
                .Select(x =>
                    $"<tr><td>{x.DataOperacional:dd/MM/yyyy}</td><td>{x.UgNumero:00}</td><td>{HtmlEncode(x.Grupo)}</td><td>{x.DuracaoHoras.ToString("N2", CultureInfo.InvariantCulture)}</td><td>{HtmlEncode(x.DescricaoPerturbacao)}</td><td>{HtmlEncode(x.CausaProvavel)}</td><td>{HtmlEncode(ConcatActionsAndNotes(x))}</td></tr>")
                .ToList();

            return template
                .Replace("{{LogoHtml}}", BuildLogoHtml())
                .Replace("{{FilterLabel}}", HtmlEncode(filterLabel))
                .Replace("{{PeriodStart}}", periodStart)
                .Replace("{{PeriodEnd}}", periodEnd)
                .Replace("{{EmissionDate}}", DateTime.Now.ToString("dd/MM/yyyy HH:mm"))
                .Replace("{{TotalEvents}}", ordered.Count.ToString(CultureInfo.InvariantCulture))
                .Replace("{{MTTR}}", mttr)
                .Replace("{{MTBF}}", mtbf)
                .Replace("{{TotalDowntime}}", totalHours.ToString("N2", CultureInfo.InvariantCulture))
                .Replace("{{TopFrequencyList}}", topFrequency.Any() ? string.Join(Environment.NewLine, topFrequency) : "<li>Sem dados</li>")
                .Replace("{{TopDowntimeList}}", topDowntime.Any() ? string.Join(Environment.NewLine, topDowntime) : "<li>Sem dados</li>")
                .Replace("{{EventsBody}}", eventRows.Any() ? string.Join(Environment.NewLine, eventRows) : "<tr><td colspan=\"7\">Sem eventos no recorte.</td></tr>");
        }

        private static string ConcatActionsAndNotes(PerturbationEvent item)
        {
            var acoes = item.AcoesTomadas?.Trim() ?? string.Empty;
            var obs = item.Observacoes?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(acoes))
            {
                return obs;
            }

            if (string.IsNullOrWhiteSpace(obs))
            {
                return acoes;
            }

            return $"{acoes} | {obs}";
        }

        private static string HtmlEncode(string? value)
        {
            return WebUtility.HtmlEncode(value ?? string.Empty);
        }

        private static string ComputeMtbf(List<PerturbationEvent> ordered)
        {
            if (ordered == null || ordered.Count == 0)
            {
                return "--";
            }

            var diffs = new List<double>();
            var grouped = ordered
                .Where(x => x.DataHoraFim.HasValue)
                .GroupBy(x => x.UgNumero);

            foreach (var ugGroup in grouped)
            {
                var seq = ugGroup.OrderBy(x => x.DataHoraInicio).ToList();
                for (int i = 1; i < seq.Count; i++)
                {
                    var prevFim = seq[i - 1].DataHoraFim;
                    var currentInicio = seq[i].DataHoraInicio;
                    if (!prevFim.HasValue || currentInicio <= prevFim.Value)
                    {
                        continue;
                    }

                    diffs.Add((currentInicio - prevFim.Value).TotalHours);
                }
            }

            if (!diffs.Any())
            {
                // Fallback: estima MTBF por UG com base em janela observada,
                // para evitar ficar zerado quando não houver pares consecutivos fim->início.
                var fallbackValues = new List<double>();
                var now = DateTime.Now;
                var groupedAll = ordered.GroupBy(x => x.UgNumero);

                foreach (var ugGroup in groupedAll)
                {
                    var seq = ugGroup.OrderBy(x => x.DataHoraInicio).ToList();
                    if (!seq.Any())
                    {
                        continue;
                    }

                    var start = seq.Min(x => x.DataHoraInicio);
                    var end = seq.Max(x => x.DataHoraFim ?? now);
                    if (end <= start)
                    {
                        continue;
                    }

                    var observationHours = (end - start).TotalHours;
                    var downtimeHours = seq
                        .Where(x => x.DataHoraFim.HasValue && x.DataHoraFim.Value > x.DataHoraInicio)
                        .Sum(x => (x.DataHoraFim!.Value - x.DataHoraInicio).TotalHours);
                    var failures = seq.Count;
                    if (failures <= 0)
                    {
                        continue;
                    }

                    var uptimeHours = Math.Max(0, observationHours - downtimeHours);
                    var mtbfFallback = uptimeHours / failures;
                    if (mtbfFallback > 0)
                    {
                        fallbackValues.Add(mtbfFallback);
                    }
                }

                if (!fallbackValues.Any())
                {
                    return "--";
                }

                return fallbackValues.Average().ToString("N2", CultureInfo.InvariantCulture);
            }

            return diffs.Average().ToString("N2", CultureInfo.InvariantCulture);
        }

        private static HashSet<int> GetUnavailableUgsNow(IEnumerable<PerturbationEvent> records, DateTime now)
        {
            return records
                .Where(x => x.DataHoraInicio <= now && (!x.DataHoraFim.HasValue || x.DataHoraFim.Value > now))
                .Select(x => x.UgNumero)
                .ToHashSet();
        }

        private string BuildLogoHtml()
        {
            try
            {
                byte[]? logoData = null;

                if (_logoRepository != null && _logoRepository.HasActiveLogo())
                {
                    logoData = _logoRepository.GetActiveLogo();
                }

                if ((logoData == null || logoData.Length == 0) && _appSettingsRepository != null)
                {
                    var logoPath = _appSettingsRepository.GetCompanyLogoPath();
                    if (!string.IsNullOrWhiteSpace(logoPath) && File.Exists(logoPath))
                    {
                        try { logoData = File.ReadAllBytes(logoPath); }
                        catch { logoData = null; }
                    }
                }

                if (logoData == null || logoData.Length == 0)
                    return string.Empty;

                var base64 = ProcessLogoImageData(logoData);
                if (string.IsNullOrWhiteSpace(base64))
                    return string.Empty;

                return $"<img src=\"data:image/png;base64,{base64}\" alt=\"Logo\"/>";
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string? ProcessLogoImageData(byte[] logoData)
        {
            try
            {
                using var stream = new MemoryStream(logoData);
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var frame = decoder.Frames[0];
                BitmapSource normalizedFrame = frame;

                try
                {
                    var converted = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
                    var width = converted.PixelWidth;
                    var height = converted.PixelHeight;
                    var stride = width * 4;
                    var pixels = new byte[stride * height];
                    converted.CopyPixels(pixels, stride, 0);

                    int minX = width, minY = height, maxX = -1, maxY = -1;
                    for (var y = 0; y < height; y++)
                    {
                        var rowOffset = y * stride;
                        for (var x = 0; x < width; x++)
                        {
                            if (pixels[rowOffset + (x * 4) + 3] <= 10) continue;
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }

                    if (maxX >= minX && maxY >= minY)
                    {
                        var cW = maxX - minX + 1;
                        var cH = maxY - minY + 1;
                        if (cW > 0 && cH > 0 && (cW < width || cH < height))
                        {
                            var pX = Math.Max(2, (int)Math.Round(cW * 0.04));
                            var pY = Math.Max(2, (int)Math.Round(cH * 0.06));
                            var cropX = Math.Max(0, minX - pX);
                            var cropY = Math.Max(0, minY - pY);
                            var cropW = Math.Min(width - cropX, cW + (pX * 2));
                            var cropH = Math.Min(height - cropY, cH + (pY * 2));
                            if (cropW > 0 && cropH > 0)
                                normalizedFrame = new CroppedBitmap(frame, new Int32Rect(cropX, cropY, cropW, cropH));
                        }
                    }
                }
                catch { normalizedFrame = frame; }

                const int targetWidth = 420;
                const int targetHeight = 140;
                BitmapSource outputSource = normalizedFrame;
                var scaleX = (double)targetWidth / outputSource.PixelWidth;
                var scaleY = (double)targetHeight / outputSource.PixelHeight;
                var scale = Math.Min(scaleX, scaleY);
                if (scale < 1.0)
                    outputSource = new TransformedBitmap(outputSource, new ScaleTransform(scale, scale));

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(outputSource));
                using var ms = new MemoryStream();
                encoder.Save(ms);
                return Convert.ToBase64String(ms.ToArray());
            }
            catch { return null; }
        }

        private static string LoadTemplateHtml(string templateFileName)
        {
            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "html", templateFileName);
            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"Template nao encontrado: {path}");
            }

            return File.ReadAllText(path);
        }

        private sealed class GroupSummaryViewModel
        {
            public string Grupo { get; set; } = string.Empty;
            public int TotalEventos { get; set; }
            public double TotalHoras { get; set; }
            public string Mttr { get; set; } = "--";
            public string Mtbf { get; set; } = "--";
            public string PotenciaNominalMw { get; set; } = "--";
            public string PotenciaDisponivelMw { get; set; } = "--";
            public string PotenciaIndisponivelMw { get; set; } = "--";
            public double DisponibilidadePercent { get; set; }
            public string DisponibilidadeLabel { get; set; } = "Disponibilidade: --";


            public override string ToString()
            {
                return $"{Grupo}: {TotalEventos} evento(s), {TotalHoras:N2} h";
            }
        }

    }
}
