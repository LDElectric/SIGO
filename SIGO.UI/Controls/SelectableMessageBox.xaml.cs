using System.Windows;

namespace SIGO.UI.Controls
{
    public partial class SelectableMessageBox : Window
    {
        public SelectableMessageBox(string message, string title = "Atenção")
        {
            InitializeComponent();
            this.Title = title;
            this.MessageContent.Text = message;
        }

        public static void Show(string message, string title = "Atenção")
        {
            var win = new SelectableMessageBox(message, title);
            win.ShowDialog();
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
    }
}
