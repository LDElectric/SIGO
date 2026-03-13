using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using SIGO.Auth.Services;
using SIGO.UI.Views;
using System.Linq;

namespace SIGO
{
    /// <summary>
    /// Janela principal da aplicaÃ§Ã£o
    /// </summary>
    public partial class MainWindow : Window
    {
        private const int WM_SETICON = 0x0080;
        private const int ICON_SMALL = 0;
        private const int ICON_BIG = 1;

        private readonly SessionManager _sessionManager;
        private readonly AuthenticationService _authService;
        private System.Drawing.Icon? _taskbarSmallIcon;
        private System.Drawing.Icon? _taskbarBigIcon;

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public MainWindow(SessionManager sessionManager, AuthenticationService authService)
        {
            InitializeComponent();

            ShowInTaskbar = true;
            if (Icon == null)
            {
                // Icon = new BitmapImage(new Uri("pack://application:,,,/Assets/StandardPowerUnit_Logo_4.ico", UriKind.Absolute));
            }

            _sessionManager = sessionManager;
            _authService = authService;

            Closing += MainWindow_Closing;
            SourceInitialized += MainWindow_SourceInitialized;
            Closed += MainWindow_Closed;

            // Navegar para tela de login
            MainFrame.Navigate(new LoginPage(authService, sessionManager));
        }

        private void MainWindow_SourceInitialized(object? sender, EventArgs e)
        {
            // ApplyNativeTaskbarIcon("pack://application:,,,/Assets/StandardPowerUnit_Logo_4.ico");
        }

        private void MainWindow_Closed(object? sender, EventArgs e)
        {
            _taskbarSmallIcon?.Dispose();
            _taskbarSmallIcon = null;

            _taskbarBigIcon?.Dispose();
            _taskbarBigIcon = null;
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

        private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            try
            {
                var sadoWindows = Application.Current.Windows
                    .OfType<Window>()
                    .Where(w => w is SadoWindow)
                    .ToList();

                foreach (var sado in sadoWindows)
                {
                    if (!ReferenceEquals(sado, this))
                        sado.Close();
                }
            }
            catch
            {
            }
        }

        public void NavigateToLogin()
        {
            MainFrame.Navigate(new LoginPage(_authService, _sessionManager));
        }

        private void Undo_CanExecute(object sender, CanExecuteRoutedEventArgs e)
        {
            if (Keyboard.FocusedElement is IInputElement target)
            {
                e.CanExecute = ApplicationCommands.Undo.CanExecute(null, target);
            }
            else
            {
                e.CanExecute = false;
            }

            e.Handled = true;
        }

        private void Undo_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            if (Keyboard.FocusedElement is IInputElement target &&
                ApplicationCommands.Undo.CanExecute(null, target))
            {
                ApplicationCommands.Undo.Execute(null, target);
            }

            e.Handled = true;
        }

        private void Redo_CanExecute(object sender, CanExecuteRoutedEventArgs e)
        {
            if (Keyboard.FocusedElement is IInputElement target)
            {
                e.CanExecute = ApplicationCommands.Redo.CanExecute(null, target);
            }
            else
            {
                e.CanExecute = false;
            }

            e.Handled = true;
        }

        private void Redo_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            if (Keyboard.FocusedElement is IInputElement target &&
                ApplicationCommands.Redo.CanExecute(null, target))
            {
                ApplicationCommands.Redo.Execute(null, target);
            }

            e.Handled = true;
        }
    }
}
