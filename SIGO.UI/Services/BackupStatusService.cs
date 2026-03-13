using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using SIGO.Data;
using SIGO.Data.Repositories;

namespace SIGO.UI.Services
{
    public class BackupStatusService : INotifyPropertyChanged
    {
        private DatabaseManager? _dbManager;
        private DateTime? _lastBackupAt;
        private DateTime? _lastRequestedOperationalDate;
        private bool _isInProgress;
        private bool _isFailed;

        public static BackupStatusService Instance { get; } = new BackupStatusService();

        public bool IsInProgress
        {
            get => _isInProgress;
            private set
            {
                if (_isInProgress == value) return;
                _isInProgress = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(FooterText));
                OnPropertyChanged(nameof(ShowRetry));
                OnPropertyChanged(nameof(FooterForeground));
            }
        }

        public bool IsFailed
        {
            get => _isFailed;
            private set
            {
                if (_isFailed == value) return;
                _isFailed = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(FooterText));
                OnPropertyChanged(nameof(ShowRetry));
                OnPropertyChanged(nameof(FooterForeground));
            }
        }

        public bool ShowRetry => !IsInProgress && IsFailed;

        public string FooterText
        {
            get
            {
                if (IsInProgress)
                    return "Backup em andamento...";

                if (IsFailed)
                    return BuildLastBackupText(prefix: "Falha no backup. ");

                return BuildLastBackupText(prefix: string.Empty);
            }
        }

        public Brush FooterForeground
        {
            get
            {
                if (IsInProgress)
                    return Brushes.LightYellow;

                if (IsFailed)
                    return Brushes.MistyRose;

                return Brushes.White;
            }
        }

        private BackupStatusService() { }

        public void Initialize(DatabaseManager dbManager)
        {
            _dbManager = dbManager;
            try
            {
                var repo = new DatabaseMaintenanceRepository(dbManager);
                _lastBackupAt = repo.GetLastBackupAt();
            }
            catch
            {
                _lastBackupAt = null;
            }

            NotifyFooterStateChanged();
        }

        public void QueueBackup(DatabaseManager dbManager, DateTime operationalDate)
        {
            _dbManager = dbManager;
            _lastRequestedOperationalDate = operationalDate.Date;

            if (IsInProgress)
                return;

            _ = RunBackupAsync(operationalDate.Date);
        }

        public async Task RetryAsync()
        {
            if (IsInProgress || !_lastRequestedOperationalDate.HasValue || _dbManager == null)
                return;

            await RunBackupAsync(_lastRequestedOperationalDate.Value);
        }

        private async Task RunBackupAsync(DateTime operationalDate)
        {
            SetState(inProgress: true, failed: false);

            try
            {
                if (_dbManager == null)
                    throw new InvalidOperationException("DatabaseManager não inicializado para backup.");

                await Task.Run(() =>
                {
                    var repo = new DatabaseMaintenanceRepository(_dbManager);
                    repo.CreateOperationalDayBackup(operationalDate);
                    repo.SetLastBackupAt(DateTime.Now);
                });

                _lastBackupAt = DateTime.Now;
                SetState(inProgress: false, failed: false);
            }
            catch
            {
                SetState(inProgress: false, failed: true);
            }
        }

        private string BuildLastBackupText(string prefix)
        {
            if (_lastBackupAt.HasValue)
                return $"{prefix}Último backup: {_lastBackupAt:dd/MM/yyyy HH:mm}";

            return $"{prefix}Último backup: nunca";
        }

        private void SetState(bool inProgress, bool failed)
        {
            if (Application.Current?.Dispatcher != null)
            {
                Application.Current.Dispatcher.Invoke(() =>
                {
                    IsInProgress = inProgress;
                    IsFailed = failed;
                    NotifyFooterStateChanged();
                });
                return;
            }

            IsInProgress = inProgress;
            IsFailed = failed;
            NotifyFooterStateChanged();
        }

        private void NotifyFooterStateChanged()
        {
            OnPropertyChanged(nameof(FooterText));
            OnPropertyChanged(nameof(ShowRetry));
            OnPropertyChanged(nameof(FooterForeground));
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
