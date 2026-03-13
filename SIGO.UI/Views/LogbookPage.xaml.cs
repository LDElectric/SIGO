using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using SIGO.Auth.Services;
using SIGO.Core.Models;
using SIGO.Core.Services;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.UI.Views
{
    public partial class LogbookPage : Page
    {
        private readonly DatabaseManager _db;
        private readonly LogbookRepository _repository;
        private readonly MidnightReadingRepository _midnightRepository;
        private readonly TurnoRepository _turnoRepository;
        private readonly TurmaRepository _turmaRepository;
        private readonly SessionManager? _sessionManager;
        private readonly AuthenticationService? _authService;

        private readonly ObservableCollection<LogbookEventRow> _rows = new();
        private readonly Stack<List<LogbookEvent>> _undoStack = new();
        private readonly Stack<List<LogbookEvent>> _redoStack = new();

        private DateTime _currentDate;
        private bool _isLoading;
        private bool _isAdminBypass;
        private bool _operationalStartPending;
        private int _currentUserId;
        private string _currentUsername = string.Empty;
        private string _currentTurno = "A";
        private string _currentTurma = "ADM";

        public LogbookPage()
        {
            InitializeComponent();

            _db = (Application.Current.Properties["DatabaseManager"] as DatabaseManager)
                ?? throw new InvalidOperationException("DatabaseManager não encontrado na aplicação.");

            _repository = new LogbookRepository(_db);
            _midnightRepository = new MidnightReadingRepository(_db);
            _turnoRepository = new TurnoRepository(_db);
            _turmaRepository = new TurmaRepository(_db);
            _sessionManager = Application.Current.Properties["SessionManager"] as SessionManager;
            _authService = Application.Current.Properties["AuthenticationService"] as AuthenticationService;

            LogbookGrid.ItemsSource = _rows;

            _operationalStartPending = _midnightRepository.RequiresExplicitOperationalStart();
            var initialDate = _operationalStartPending
                ? DateTime.Today
                : _midnightRepository.GetCurrentOperationalDate().Date;
            OperationalDatePicker.SelectedDate = initialDate;
            LoadDate(initialDate, resetHistory: true);
        }

        private void LoadDate(DateTime date, bool resetHistory)
        {
            _isLoading = true;
            try
            {
                _operationalStartPending = _midnightRepository.RequiresExplicitOperationalStart();
                _currentDate = date.Date;
                ResolveSessionContext();

                _rows.Clear();
                foreach (var item in _repository.GetByOperationalDate(_currentDate))
                {
                    _rows.Add(LogbookEventRow.FromModel(item));
                }

                ApplyPermissions();

                if (resetHistory)
                {
                    _undoStack.Clear();
                    _redoStack.Clear();
                }

                SessionInfoText.Text =
                    $"Usuário: {_currentUsername} | Turno: {_currentTurno} | Turma: {_currentTurma}";

                LockInfoText.Text = _operationalStartPending
                    ? "Operação não iniciada (somente leitura)"
                    : (IsOperationalDayFinalized(_currentDate)
                        ? "Dia operacional finalizado (somente leitura)"
                        : string.Empty);

                StatusText.Text =
                    $"{_rows.Count} registro(s) carregados para {_currentDate:dd/MM/yyyy}.";
            }
            finally
            {
                _isLoading = false;
            }
        }

        private void ResolveSessionContext()
        {
            var session = _sessionManager?.CurrentSession;
            _currentUserId = session?.UserId ?? 1;
            _currentUsername = string.IsNullOrWhiteSpace(session?.FullName)
                ? (session?.Username ?? "admin")
                : session!.FullName;

            _isAdminBypass = session?.IsAdmin ?? (_currentUserId == 1);

            _currentTurno = session?.TurnoCodigo ?? string.Empty;
            if (string.IsNullOrWhiteSpace(_currentTurno))
            {
                _currentTurno = _turnoRepository.GetActiveAtTime(DateTime.Now)?.Codigo ?? string.Empty;
            }

            if (string.IsNullOrWhiteSpace(_currentTurno))
            {
                _currentTurno = new OperationalDateService().ObterTurnoAtual(DateTime.Now.TimeOfDay);
            }

            _currentTurma = session?.TurmaCodigo ?? string.Empty;
            if (string.IsNullOrWhiteSpace(_currentTurma) && session?.TurmaId != null)
            {
                _currentTurma = _turmaRepository.GetById(session.TurmaId.Value)?.Codigo ?? string.Empty;
            }

            if (string.IsNullOrWhiteSpace(_currentTurma))
            {
                _currentTurma = _isAdminBypass ? "ADM" : "N/A";
            }
        }

        private bool IsOperationalDayFinalized(DateTime date)
        {
            var (_, isCompleted) = _midnightRepository.GetSession(date.Date);
            return isCompleted;
        }

        private void ApplyPermissions()
        {
            bool isFinalized = IsOperationalDayFinalized(_currentDate);
            bool blockByStart = _operationalStartPending;

            foreach (var row in _rows)
            {
                bool sameShift = string.Equals(row.TurnoCodigo, _currentTurno, StringComparison.OrdinalIgnoreCase);
                bool editable = !blockByStart && !isFinalized && (_isAdminBypass || sameShift);

                row.IsReadOnlyRow = !editable;
                row.IsPreviousShiftRow = !sameShift;
            }
        }

        private bool EnsureOperationalEditingEnabled()
        {
            if (!_operationalStartPending)
            {
                return true;
            }

            StatusText.Text = "⚠️ Operação não iniciada. Edição do RDT bloqueada.";
            MessageBox.Show(
                "A operação ainda não foi iniciada em 'Preenchimento de Leituras'.\n\n" +
                "Enquanto isso, o RDT permanece em modo visualização.",
                "RDT bloqueado",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            return false;
        }

        private void AddRow_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalEditingEnabled())
                return;

            if (IsOperationalDayFinalized(_currentDate) && !_isAdminBypass)
            {
                MessageBox.Show("Dia operacional já foi finalizado. Não é possível adicionar registros.",
                    "LOGBOOK", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            PushUndoSnapshot();

            var row = new LogbookEventRow
            {
                DataOperacional = _currentDate,
                TurnoCodigo = _currentTurno,
                TurmaCodigo = _currentTurma,
                TipoEvento = LogbookEventTypes.Rotina,
                HoraEvento = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture),
                NumeroOrdemServico = string.Empty,
                Supervisor = _currentUsername,
                Executantes = string.Empty,
                Descricao = string.Empty,
                CreatedByUserId = _currentUserId,
                CreatedByUsername = _currentUsername,
                UpdatedByUserId = _currentUserId
            };

            SaveRow(row);
            _rows.Add(row);
            SortRows();
            ApplyPermissions();

            LogbookGrid.SelectedItem = row;
            LogbookGrid.ScrollIntoView(row);
            StatusText.Text = "Linha adicionada.";
        }

        private void DeleteRow_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalEditingEnabled())
                return;

            if (LogbookGrid.SelectedItem is not LogbookEventRow row)
            {
                MessageBox.Show("Selecione uma linha para excluir.", "LOGBOOK", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (row.IsReadOnlyRow && !_isAdminBypass)
            {
                MessageBox.Show("Você não tem permissão para excluir este registro.", "LOGBOOK", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var confirm = MessageBox.Show("Confirma a exclusão da linha selecionada?", "Confirmar exclusão",
                MessageBoxButton.YesNo, MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes)
                return;

            PushUndoSnapshot();

            if (row.Id > 0)
            {
                _repository.Delete(row.Id);
            }

            _rows.Remove(row);
            StatusText.Text = "Linha excluída.";
        }

        private void Undo_Click(object sender, RoutedEventArgs e)
        {
            Undo();
        }

        private void Redo_Click(object sender, RoutedEventArgs e)
        {
            Redo();
        }

        private void Undo()
        {
            if (_undoStack.Count == 0)
                return;

            _redoStack.Push(CaptureSnapshot());
            var snapshot = _undoStack.Pop();
            RestoreSnapshot(snapshot);
            StatusText.Text = "Desfazer aplicado.";
        }

        private void Redo()
        {
            if (_redoStack.Count == 0)
                return;

            _undoStack.Push(CaptureSnapshot());
            var snapshot = _redoStack.Pop();
            RestoreSnapshot(snapshot);
            StatusText.Text = "Refazer aplicado.";
        }

        private void SaveDraft_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalEditingEnabled())
                return;

            SaveAllRows();
            StatusText.Text = $"Rascunho salvo às {DateTime.Now:HH:mm:ss}.";
        }

        private void EndShift_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureOperationalEditingEnabled())
                return;

            SaveAllRows();

            var confirm = MessageBox.Show(
                "Encerrar turno agora?\n\nOs dados serão salvos como rascunho do turno atual e você será deslogado.",
                "Encerrar Turno",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes)
                return;

            if (_sessionManager != null && _authService != null)
            {
                CloseAllSadoWindows();
                _sessionManager.EndSession();

                var hostWindow = Window.GetWindow(this);
                var navigateToLogin = hostWindow?.GetType().GetMethod("NavigateToLogin");
                if (navigateToLogin != null)
                {
                    navigateToLogin.Invoke(hostWindow, null);
                    return;
                }

                NavigationService?.Navigate(new LoginPage(_authService, _sessionManager));
                return;
            }

            MessageBox.Show("Turno encerrado e rascunho salvo.", "LOGBOOK", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private static void CloseAllSadoWindows()
        {
            var sadoWindows = Application.Current.Windows
                .OfType<Window>()
                .Where(w => w is SadoWindow)
                .ToList();

            foreach (var sado in sadoWindows)
            {
                if (sado.IsVisible)
                    sado.Close();
            }
        }

        private void OperationalDatePicker_SelectedDateChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoading)
                return;

            if (OperationalDatePicker.SelectedDate.HasValue)
            {
                LoadDate(OperationalDatePicker.SelectedDate.Value.Date, resetHistory: true);
            }
        }

        private void LogbookGrid_BeginningEdit(object sender, DataGridBeginningEditEventArgs e)
        {
            if (e.Row.Item is LogbookEventRow row && row.IsReadOnlyRow && !_isAdminBypass)
            {
                e.Cancel = true;
            }
        }

        private void LogbookGrid_RowEditEnding(object sender, DataGridRowEditEndingEventArgs e)
        {
            if (_operationalStartPending)
                return;

            if (_isLoading || e.EditAction != DataGridEditAction.Commit)
                return;

            if (e.Row.Item is not LogbookEventRow row)
                return;

            if (row.IsReadOnlyRow && !_isAdminBypass)
                return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                PushUndoSnapshot();
                SaveRow(row);
                SortRows();
                ApplyPermissions();
                StatusText.Text = "Alterações salvas.";
            }), DispatcherPriority.Background);
        }

        private void LogbookGrid_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Z)
            {
                Undo();
                e.Handled = true;
                return;
            }

            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Y)
            {
                Redo();
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None)
            {
                DeleteRow_Click(sender, new RoutedEventArgs());
                e.Handled = true;
            }
        }

        private void SaveAllRows()
        {
            if (_rows.Count == 0)
                return;

            foreach (var row in _rows)
            {
                if (!row.IsReadOnlyRow || _isAdminBypass)
                {
                    SaveRow(row);
                }
            }

            SortRows();
            ApplyPermissions();
        }

        private void SaveRow(LogbookEventRow row)
        {
            var isNew = row.Id <= 0;

            if (isNew)
            {
                row.CreatedByUserId = _currentUserId;
                row.CreatedByUsername = _currentUsername;
                row.DataOperacional = _currentDate;
                if (string.IsNullOrWhiteSpace(row.TurnoCodigo))
                    row.TurnoCodigo = _currentTurno;
            }

            NormalizeRow(row, isNew);

            row.UpdatedByUserId = _currentUserId;
            row.Id = _repository.Upsert(row.ToModel());
        }

        private void NormalizeRow(LogbookEventRow row, bool isNew)
        {
            row.DataOperacional = _currentDate;
            row.TurnoCodigo = string.IsNullOrWhiteSpace(row.TurnoCodigo) ? _currentTurno : row.TurnoCodigo.Trim().ToUpperInvariant();
            row.TurmaCodigo = string.IsNullOrWhiteSpace(row.TurmaCodigo) ? _currentTurma : row.TurmaCodigo.Trim().ToUpperInvariant();
            row.TipoEvento = LogbookEventTypes.All.Contains(row.TipoEvento) ? row.TipoEvento : LogbookEventTypes.Rotina;
            row.HoraEvento = NormalizeHour(row.HoraEvento);

            if (isNew)
            {
                row.Supervisor = _currentUsername;
            }
            else if (!string.IsNullOrWhiteSpace(row.CreatedByUsername))
            {
                row.Supervisor = row.CreatedByUsername.Trim();
            }
            else
            {
                row.Supervisor = string.IsNullOrWhiteSpace(row.Supervisor) ? _currentUsername : row.Supervisor.Trim();
            }

            row.NumeroOrdemServico = (row.NumeroOrdemServico ?? string.Empty).Trim();
            row.Executantes = (row.Executantes ?? string.Empty).Trim();
            row.Descricao = (row.Descricao ?? string.Empty).Trim();
        }

        private static string NormalizeHour(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);

            if (TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out var ts))
                return $"{(int)ts.TotalHours:D2}:{ts.Minutes:D2}";

            if (DateTime.TryParse(value, CultureInfo.GetCultureInfo("pt-BR"), DateTimeStyles.None, out var dt))
                return dt.ToString("HH:mm", CultureInfo.InvariantCulture);

            return DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        private void SortRows()
        {
            var ordered = _rows
                .OrderBy(r => ParseTimeSafe(r.HoraEvento))
                .ThenBy(r => r.Id)
                .ToList();

            _rows.Clear();
            foreach (var row in ordered)
            {
                _rows.Add(row);
            }
        }

        private static TimeSpan ParseTimeSafe(string? value)
        {
            if (TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out var ts))
                return ts;

            if (DateTime.TryParse(value, CultureInfo.GetCultureInfo("pt-BR"), DateTimeStyles.None, out var dt))
                return dt.TimeOfDay;

            return TimeSpan.Zero;
        }

        private void PushUndoSnapshot()
        {
            if (_isLoading)
                return;

            _undoStack.Push(CaptureSnapshot());
            _redoStack.Clear();
        }

        private List<LogbookEvent> CaptureSnapshot()
        {
            return _rows.Select(r => r.ToModel()).ToList();
        }

        private void RestoreSnapshot(List<LogbookEvent> snapshot)
        {
            _repository.ReplaceForDate(_currentDate, snapshot);
            LoadDate(_currentDate, resetHistory: false);
        }
    }

    public class LogbookEventRow : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        private int _id;
        private DateTime _dataOperacional;
        private string _turnoCodigo = string.Empty;
        private string _turmaCodigo = string.Empty;
        private string _tipoEvento = LogbookEventTypes.Rotina;
        private string _horaEvento = "00:00";
        private string _numeroOrdemServico = string.Empty;
        private string _supervisor = string.Empty;
        private string _executantes = string.Empty;
        private string _descricao = string.Empty;
        private bool _isReadOnlyRow;
        private bool _isPreviousShiftRow;

        public int Id
        {
            get => _id;
            set { _id = value; OnPropertyChanged(nameof(Id)); }
        }

        public DateTime DataOperacional
        {
            get => _dataOperacional;
            set { _dataOperacional = value; OnPropertyChanged(nameof(DataOperacional)); }
        }

        public string TurnoCodigo
        {
            get => _turnoCodigo;
            set { _turnoCodigo = value; OnPropertyChanged(nameof(TurnoCodigo)); }
        }

        public string TurmaCodigo
        {
            get => _turmaCodigo;
            set { _turmaCodigo = value; OnPropertyChanged(nameof(TurmaCodigo)); }
        }

        public string TipoEvento
        {
            get => _tipoEvento;
            set { _tipoEvento = value; OnPropertyChanged(nameof(TipoEvento)); }
        }

        public string HoraEvento
        {
            get => _horaEvento;
            set { _horaEvento = value; OnPropertyChanged(nameof(HoraEvento)); }
        }

        public string NumeroOrdemServico
        {
            get => _numeroOrdemServico;
            set { _numeroOrdemServico = value; OnPropertyChanged(nameof(NumeroOrdemServico)); }
        }

        public string Supervisor
        {
            get => _supervisor;
            set { _supervisor = value; OnPropertyChanged(nameof(Supervisor)); }
        }

        public string Executantes
        {
            get => _executantes;
            set { _executantes = value; OnPropertyChanged(nameof(Executantes)); }
        }

        public string Descricao
        {
            get => _descricao;
            set { _descricao = value; OnPropertyChanged(nameof(Descricao)); }
        }

        public int? CreatedByUserId { get; set; }
        public string CreatedByUsername { get; set; } = string.Empty;
        public int? UpdatedByUserId { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }

        public bool IsReadOnlyRow
        {
            get => _isReadOnlyRow;
            set { _isReadOnlyRow = value; OnPropertyChanged(nameof(IsReadOnlyRow)); }
        }

        public bool IsPreviousShiftRow
        {
            get => _isPreviousShiftRow;
            set { _isPreviousShiftRow = value; OnPropertyChanged(nameof(IsPreviousShiftRow)); }
        }

        public LogbookEvent ToModel()
        {
            return new LogbookEvent
            {
                Id = Id,
                DataOperacional = DataOperacional,
                TurnoCodigo = TurnoCodigo,
                TurmaCodigo = TurmaCodigo,
                TipoEvento = TipoEvento,
                HoraEvento = HoraEvento,
                NumeroOrdemServico = NumeroOrdemServico,
                Supervisor = Supervisor,
                Executantes = Executantes,
                Descricao = Descricao,
                CreatedByUserId = CreatedByUserId,
                CreatedByUsername = CreatedByUsername,
                UpdatedByUserId = UpdatedByUserId,
                CreatedAt = CreatedAt,
                UpdatedAt = UpdatedAt
            };
        }

        public static LogbookEventRow FromModel(LogbookEvent item)
        {
            return new LogbookEventRow
            {
                Id = item.Id,
                DataOperacional = item.DataOperacional,
                TurnoCodigo = item.TurnoCodigo,
                TurmaCodigo = item.TurmaCodigo,
                TipoEvento = item.TipoEvento,
                HoraEvento = item.HoraEvento,
                NumeroOrdemServico = item.NumeroOrdemServico,
                Supervisor = item.Supervisor,
                Executantes = item.Executantes,
                Descricao = item.Descricao,
                CreatedByUserId = item.CreatedByUserId,
                CreatedByUsername = item.CreatedByUsername,
                UpdatedByUserId = item.UpdatedByUserId,
                CreatedAt = item.CreatedAt,
                UpdatedAt = item.UpdatedAt
            };
        }

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
