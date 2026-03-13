using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using SIGO.Data.Repositories;
using SIGO.Data;
using SIGO.Core.Models.Enums;

namespace SIGO.UI.Views
{
    public partial class ReportsPage : Page
    {
        public ReportsPage()
        {
            InitializeComponent();
            
            // Buscar última data consolidada para facilitar navegação
            var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
            if (dbManager != null)
            {
                var repo = new MidnightReadingRepository(dbManager);
                DateTime? lastDate = repo.GetLatestCompletedSessionDate();
                ReportDate.SelectedDate = lastDate ?? DateTime.Today;
            }
            else
            {
                ReportDate.SelectedDate = DateTime.Today;
            }
        }

        private void ExportPdfButton_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Funcionalidade de exportação em PDF será implementada", "Info");
        }

        private void GenerateButton_Click(object sender, RoutedEventArgs e)
        {
            if (ReportDate.SelectedDate == null)
            {
                MessageBox.Show("Por favor, selecione uma data.", "Aviso");
                return;
            }

            DateTime date = ReportDate.SelectedDate.Value;
            var selectedItem = ReportType.SelectedItem as ComboBoxItem;
            string typeStr = selectedItem?.Content?.ToString() ?? "";
            
            string htmlFile = "RDO.html";
            var reportType = SIGO.Core.Models.Enums.ReportType.StandardRDO;

            // Mapeamento explícito para evitar confusão de "estado preso"
            if (typeStr == "Operações Consolidadas")
            {
                htmlFile = "RDO_CORPORATIVO.html";
                reportType = SIGO.Core.Models.Enums.ReportType.CorporateRDO;
            }
            else if (typeStr == "Lavagem de Turbinas")
            {
                htmlFile = "RDO.html";
                reportType = SIGO.Core.Models.Enums.ReportType.TurbineWash;
            }
            else if (typeStr == "Consumos (Óleo e Combustível)")
            {
                htmlFile = "RDO.html";
                reportType = SIGO.Core.Models.Enums.ReportType.Consumption;
            }
            else if (typeStr == "Log Operacional")
            {
                htmlFile = "LOG-RDT.html";
                reportType = SIGO.Core.Models.Enums.ReportType.OperationalLog;
            }
            else 
            {
                // Default: RDO Diário
                htmlFile = "RDO.html";
                reportType = SIGO.Core.Models.Enums.ReportType.StandardRDO;
            }

            // Navegar passando a data e o tipo para a próxima página
            var viewPage = new RDOViewPage(htmlFile, date, reportType);
            NavigationService?.Navigate(viewPage);
        }

        private void PrintButton_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Funcionalidade de impressão será implementada", "Info");
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            NavigationService?.GoBack();
        }
    }
}
