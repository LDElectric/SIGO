using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace SIGO.UI.Views
{
    /// <summary>
    /// SADO (Sistema de Análise de Dados Operacionais)
    /// Janela Master independente não-modal focada em processamento e visualização OLAP
    /// e Logbooks de texto extensos (RDT)
    /// </summary>
    public partial class SadoWindow : Window
    {
        private const int WM_SETICON = 0x0080;
        private const int ICON_SMALL = 0;
        private const int ICON_BIG = 1;

        private System.Drawing.Icon? _taskbarSmallIcon;
        private System.Drawing.Icon? _taskbarBigIcon;

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public SadoWindow()
        {
            InitializeComponent();

            ShowInTaskbar = true;
            if (Icon == null)
            {
                Icon = new BitmapImage(new Uri("pack://application:,,,/SIGO.UI;component/Assets/SADO.BLUE.ico", UriKind.Absolute));
            }
            
            // Registra eventos do ciclo de vida
            this.Loaded += SadoWindow_Loaded;
            this.Closed += SadoWindow_Closed;
            SourceInitialized += SadoWindow_SourceInitialized;
        }

        private void SadoWindow_SourceInitialized(object? sender, EventArgs e)
        {
            ApplyNativeTaskbarIcon("pack://application:,,,/SIGO.UI;component/Assets/SADO.BLUE.ico");
        }

        private void ApplyNativeTaskbarIcon(string packIconUri)
        {
            try
            {
                var streamInfo = Application.GetResourceStream(new Uri(packIconUri, UriKind.Absolute));
                if (streamInfo?.Stream == null)
                    return;

                using var iconBytes = new MemoryStream();
                streamInfo.Stream.CopyTo(iconBytes);
                var bytes = iconBytes.ToArray();

                using (var smallStream = new MemoryStream(bytes))
                using (var smallIcon = new System.Drawing.Icon(smallStream, new System.Drawing.Size(16, 16)))
                {
                    _taskbarSmallIcon = (System.Drawing.Icon)smallIcon.Clone();
                }

                using (var bigStream = new MemoryStream(bytes))
                using (var bigIcon = new System.Drawing.Icon(bigStream, new System.Drawing.Size(32, 32)))
                {
                    _taskbarBigIcon = (System.Drawing.Icon)bigIcon.Clone();
                }

                var hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero)
                    return;

                if (_taskbarSmallIcon != null)
                    SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_SMALL, _taskbarSmallIcon.Handle);

                if (_taskbarBigIcon != null)
                    SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_BIG, _taskbarBigIcon.Handle);
            }
            catch
            {
            }
        }

        private void SadoWindow_Loaded(object sender, RoutedEventArgs e)
        {
            // Inicializa componentes do Módulo 1 (OLAP) e 2 (RDT)
            // Aqui instanciaremos os Páginas/Controls transferidos da Dashboard principal
            CarregarModulos();
        }

        private void CarregarModulos()
        {
            // Instanciar a Página HistóricosAnalisis
            var olapPage = new HistoricosAnalisisPage();
            
            // Instanciar a Página HistóricoRDT 
            var rdtPage = new HistoricoRdtPage();

            // Adicionar como Children dos Containers Grid da TabItem
            ContainerMatrizOlap.Children.Clear();
            var frameOlap = new System.Windows.Controls.Frame { NavigationUIVisibility = System.Windows.Navigation.NavigationUIVisibility.Hidden };
            frameOlap.Navigate(olapPage);
            ContainerMatrizOlap.Children.Add(frameOlap);

            ContainerLogbookRdt.Children.Clear();
            var frameRdt = new System.Windows.Controls.Frame { NavigationUIVisibility = System.Windows.Navigation.NavigationUIVisibility.Hidden };
            frameRdt.Navigate(rdtPage);
            ContainerLogbookRdt.Children.Add(frameRdt);
        }

        private void GuideButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var guideWindow = new GuideWindow(
                    "GUIA_SADO.html",
                    "📘 Guia do SADO",
                    "Guia do SADO",
                    "Uso, métricas e origem dos dados analíticos");

                guideWindow.Owner = this;
                guideWindow.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao abrir guia do SADO:\n{ex.Message}",
                    "Guia SADO",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private void SadoWindow_Closed(object? sender, EventArgs e)
        {
            // Limpa recursos pesados se Window for fechada manualmente pelo usuário
            ContainerMatrizOlap.Children.Clear();
            ContainerLogbookRdt.Children.Clear();

            _taskbarSmallIcon?.Dispose();
            _taskbarSmallIcon = null;
            _taskbarBigIcon?.Dispose();
            _taskbarBigIcon = null;

            System.Diagnostics.Debug.WriteLine("[SADO] Sessão de Análise de Dados encerrada.");
        }
    }
}
