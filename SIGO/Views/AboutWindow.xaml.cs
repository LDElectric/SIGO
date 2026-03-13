using System.Windows;
using System.Reflection;

namespace SIGO.Views
{
    /// <summary>
    /// Lógica interna para AboutWindow.xaml
    /// </summary>
    public partial class AboutWindow : Window
    {
        public AboutWindow()
        {
            InitializeComponent();

            var informational = Assembly.GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                .InformationalVersion;

            var version = string.IsNullOrWhiteSpace(informational)
                ? "1.9"
                : informational;

            VersionText.Text = $"Versão {version} — Corporate Edition";
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
    }
}
