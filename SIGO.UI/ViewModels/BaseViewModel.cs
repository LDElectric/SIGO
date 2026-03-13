using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace SIGO.UI.ViewModels
{
    /// <summary>
    /// Base ViewModel com suporte a async/await e integração com LoadingService
    /// Todas os ViewModels specialisados devem herdar desta classe
    /// </summary>
    public abstract class BaseViewModel : INotifyPropertyChanged
    {
        private bool _isLoading;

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

        protected Services.LoadingService LoadingService => Services.LoadingService.Instance;
        protected Services.CacheService CacheService => Services.CacheService.Instance;

        /// <summary>
        /// Executa uma operação assíncrona com gerenciamento automático de loading state
        /// </summary>
        protected async Task ExecuteAsync(
            Func<Task> operation,
            string loadingMessage = "Carregando...",
            bool showProgress = false)
        {
            try
            {
                IsLoading = true;
                LoadingService.StartLoading(loadingMessage, showProgress);
                await operation();
            }
            catch (Exception ex)
            {
                OnAsyncError(ex);
            }
            finally
            {
                IsLoading = false;
                LoadingService.StopLoading();
            }
        }

        /// <summary>
        /// Executa uma operação assíncrona com gerenciamento automático de loading state e retorna resultado
        /// </summary>
        protected async Task<T> ExecuteAsync<T>(
            Func<Task<T>> operation,
            string loadingMessage = "Carregando...",
            bool showProgress = false)
        {
            try
            {
                IsLoading = true;
                LoadingService.StartLoading(loadingMessage, showProgress);
                return await operation();
            }
            catch (Exception ex)
            {
                OnAsyncError(ex);
                return default!;
            }
            finally
            {
                IsLoading = false;
                LoadingService.StopLoading();
            }
        }

        /// <summary>
        /// Chamado quando ocorre uma exceção durante operação assíncrona
        /// Override para implementar tratamento customizado de erros
        /// </summary>
        protected virtual void OnAsyncError(Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[{GetType().Name}] Async error: {ex.Message}");
            // Log para arquivo ou sistema de tracking
        }

        /// <summary>
        /// Valida antes de executar operação assíncrona
        /// Override para adicionar validações pré-execução
        /// </summary>
        protected virtual bool ValidateBeforeAsync()
        {
            return true;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        protected void SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
        {
            if (!Equals(field, value))
            {
                field = value;
                OnPropertyChanged(propertyName);
            }
        }
    }
}
