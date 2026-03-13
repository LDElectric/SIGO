using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Printing;
using System.Linq;

namespace SIGO.UI.Services
{
    public static class PrintService
    {
        // Constantes A4 (em 1/96-th inch, i.e., DIPs)
        private const double A4WidthDips = 794;   // 210mm @ 96dpi
        private const double A4HeightDips = 1123; // 297mm @ 96dpi

        public static void PrintVisual(Visual visual, string description)
        {
            try
            {
                PrintDialog printDialog = new PrintDialog();
                
                // Configurar para A4 se disponível
                if (printDialog.PrintQueue != null && 
                    printDialog.PrintQueue.GetPrintCapabilities() is PrintCapabilities caps)
                {
                    // Usar tamanho de página A4
                    var pageMediaSizes = caps.PageMediaSizeCapability;
                    if (pageMediaSizes != null && pageMediaSizes.Count > 0)
                    {
                        var a4Format = pageMediaSizes.FirstOrDefault(pms => 
                            pms.PageMediaSizeName == PageMediaSizeName.ISOA4) 
                            ?? pageMediaSizes.First();
                        
                        printDialog.PrintQueue.DefaultPrintTicket.PageMediaSize = a4Format;
                        printDialog.PrintQueue.DefaultPrintTicket.PageScalingFactor = 100; // 100% scale
                    }
                }

                if (printDialog.ShowDialog() == true)
                {
                    // Usar PrintVisual para controlar tamanho de página
                    if (visual is Border border)
                    {
                        // Se é um Border (container), imprimir com dimensões A4
                        ScaleAndPrintVisual(printDialog, border, description);
                    }
                    else
                    {
                        printDialog.PrintVisual(visual, description);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro na impressão: {ex.Message}", "Erro ao Imprimir");
            }
        }

        private static void ScaleAndPrintVisual(PrintDialog printDialog, Border visual, string description)
        {
            try
            {
                // Obter informações de página
                Size pageSize = new Size(
                    printDialog.PrintableAreaWidth,
                    printDialog.PrintableAreaHeight
                );

                // A4 = 210mm x 297mm
                // Em DIPs a 96dpi = 794 x 1123
                // Calcular escala para caber na página mantendo proporção
                double scaleX = pageSize.Width / A4WidthDips;
                double scaleY = pageSize.Height / A4HeightDips;
                double scale = Math.Min(scaleX, scaleY); // Escala uniforme

                // Arrange o visual com tamanho A4
                visual.Measure(new Size(A4WidthDips, A4HeightDips));
                visual.Arrange(new Rect(0, 0, A4WidthDips, A4HeightDips));

                // Criar um DrawingVisual com o layout escalonado
                DrawingVisual drawingVisual = new DrawingVisual();
                using (DrawingContext dc = drawingVisual.RenderOpen())
                {
                    VisualBrush brush = new VisualBrush(visual)
                    {
                        Stretch = Stretch.Uniform,
                        AlignmentX = AlignmentX.Left,
                        AlignmentY = AlignmentY.Top
                    };

                    dc.DrawRectangle(brush, null, new Rect(0, 0, pageSize.Width, pageSize.Height));
                }

                printDialog.PrintVisual(drawingVisual, description);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro na formatação para impressão: {ex.Message}", "Erro");
            }
        }

        public static void ExportToPdf(Visual visual, string filename)
        {
            try
            {
                // Nota: Para PDF completo sem iTextSharp, usar Windows XPS Export
                // ou integrar biblioteca de PDF como iTextSharp, PdfSharpCore, etc.
                MessageBox.Show(
                    "Exportação para PDF requer integração com biblioteca PDF.\n" +
                    "Use a impressão para PDF via Print Dialog (Imprimir > Microsoft Print to PDF)",
                    "Exportar PDF");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao exportar PDF: {ex.Message}", "Erro");
            }
        }
    }
}
