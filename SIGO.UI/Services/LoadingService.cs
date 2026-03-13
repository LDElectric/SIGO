using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace SIGO.UI.Services
{
    /// <summary>
    /// Serviço global de carregamento para sincronização entre ViewModels e UI
    /// Fornece indicadores visuais dinâmicos durante operações assíncronas
    /// 
    /// FEATURES:
    /// - Animações de spinner em múltiplas camadas (3 círculos rotativos)
    /// - Barra de progresso com atualização dinâmica
    /// - Percentual de progresso e mensagens personalizadas
    /// - Suporte a progresso indeterminado (sem porcentagem)
    /// - Animação automática de sub-tarefas
    /// </summary>
    public class LoadingService : INotifyPropertyChanged
    {
        private bool _isLoading;
        private string _loadingMessage = "Carregando...";
        private int _loadingProgress;
        private bool _showProgressBar;
        private int _currentSubTask;
        private string[]? _subTasks;

        public static LoadingService Instance { get; } = new LoadingService();

        public bool IsLoading
        {
            get => _isLoading;
            set
            {
                if (_isLoading != value)
                {
                    _isLoading = value;
                    OnPropertyChanged();
                }
            }
        }

        public string LoadingMessage
        {
            get => _loadingMessage ?? "Carregando...";
            set
            {
                if (_loadingMessage != value)
                {
                    _loadingMessage = value;
                    OnPropertyChanged();
                }
            }
        }

        public int LoadingProgress
        {
            get => _loadingProgress;
            set
            {
                if (_loadingProgress != value && value >= 0 && value <= 100)
                {
                    _loadingProgress = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool ShowProgressBar
        {
            get => _showProgressBar;
            set
            {
                if (_showProgressBar != value)
                {
                    _showProgressBar = value;
                    OnPropertyChanged();
                }
            }
        }

        private LoadingService() { }

        /// <summary>
        /// Inicia uma operação de carregamento com mensagem e progresso opcional
        /// </summary>
        public void StartLoading(string message, bool showProgress = false)
        {
            LoadingMessage = message;
            ShowProgressBar = showProgress;
            LoadingProgress = 0;
            IsLoading = true;
            
            System.Diagnostics.Debug.WriteLine($"[LoadingService] ▶ INICIANDO: {message}");
        }

        /// <summary>
        /// Inicia carregamento com tarefas sub-rotuladas que animam automaticamente
        /// Ex: "Carregando" → "Carregando." → "Carregando.." → "Carregando..."
        /// </summary>
        public void StartLoadingWithAnimatedSubtasks(string baseMessage, bool showProgress = false)
        {
            _subTasks = new[] { 
                $"{baseMessage}", 
                $"{baseMessage}.", 
                $"{baseMessage}..", 
                $"{baseMessage}..." 
            };
            _currentSubTask = 0;
            LoadingMessage = _subTasks[0];
            ShowProgressBar = showProgress;
            LoadingProgress = 0;
            IsLoading = true;
            
            // Animar tarefas sub-rotuladas a cada 500ms
            _ = Task.Run(async () =>
            {
                while (IsLoading && _subTasks != null)
                {
                    await Task.Delay(500);
                    if (IsLoading)
                    {
                        _currentSubTask = (_currentSubTask + 1) % _subTasks.Length;
                        LoadingMessage = _subTasks[_currentSubTask];
                    }
                }
            });
            
            System.Diagnostics.Debug.WriteLine($"[LoadingService] ▶ INICIANDO COM ANIMAÇÃO: {baseMessage}");
        }

        /// <summary>
        /// Atualiza o progresso da operação em andamento (0-100)
        /// </summary>
        public void UpdateProgress(int percentage, string? newMessage = null)
        {
            if (newMessage != null)
                LoadingMessage = newMessage;
            LoadingProgress = Math.Clamp(percentage, 0, 100);
            
            System.Diagnostics.Debug.WriteLine($"[LoadingService] ⏳ {percentage}% - {(newMessage ?? LoadingMessage)}");
        }

        /// <summary>
        /// Finaliza a operação de carregamento com sucesso
        /// </summary>
        public void StopLoading()
        {
            IsLoading = false;
            LoadingProgress = 0;
            ShowProgressBar = false;
            LoadingMessage = "Carregando...";
            _subTasks = null;
            
            System.Diagnostics.Debug.WriteLine($"[LoadingService] ✓ CONCLUÍDO");
        }

        /// <summary>
        /// Finaliza com mensagem de sucesso (exibe brevemente e depois fecha)
        /// </summary>
        public async Task StopLoadingWithSuccessAsync(string successMessage = "Concluído!")
        {
            LoadingMessage = successMessage;
            LoadingProgress = 100;
            
            System.Diagnostics.Debug.WriteLine($"[LoadingService] ✓ {successMessage}");
            
            // Mostrar sucesso por 1 segundo antes de fechar
            await Task.Delay(1000);
            StopLoading();
        }

        /// <summary>
        /// Finaliza com mensagem de erro (exibe brevemente)
        /// </summary>
        public async Task StopLoadingWithErrorAsync(string errorMessage = "Erro ao carregar!")
        {
            LoadingMessage = $"❌ {errorMessage}";
            
            System.Diagnostics.Debug.WriteLine($"[LoadingService] ❌ {errorMessage}");
            
            // Mostrar erro por 2 segundos antes de fechar
            await Task.Delay(2000);
            StopLoading();
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
