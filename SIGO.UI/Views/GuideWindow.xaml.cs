using System;
using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace SIGO.UI.Views
{
    public partial class GuideWindow : Window
    {
        private readonly string _guideHtmlFileName;

        public GuideWindow()
            : this("GUIA_RDO.html", "📘 Guia do SIGO", "Guia do SIGO", "Cálculos, Configurações e Referências")
        {
        }

        public GuideWindow(string guideHtmlFileName, string windowTitle, string headerTitle, string headerSubtitle)
        {
            InitializeComponent();
            _guideHtmlFileName = string.IsNullOrWhiteSpace(guideHtmlFileName) ? "GUIA_RDO.html" : guideHtmlFileName;
            Title = windowTitle;
            GuideHeaderTitleText.Text = headerTitle;
            GuideHeaderSubtitleText.Text = headerSubtitle;
            Loaded += GuideWindow_Loaded;
        }

        private async void GuideWindow_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                var env = await SIGO.UI.Services.WebViewManagerService.CreateDefaultEnvironmentAsync();
                await GuideWebView.EnsureCoreWebView2Async(env);
                GuideWebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
                LoadGuideContent();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao carregar o guia:\n{ex.Message}", 
                    "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LoadGuideContent()
        {
            try
            {
                string basePath = AppDomain.CurrentDomain.BaseDirectory;
                string htmlPath = Path.Combine(basePath, "html", _guideHtmlFileName);

                if (!File.Exists(htmlPath))
                {
                    GuideWebView.NavigateToString(GetGuideHtmlContent());
                    return;
                }

                GuideWebView.CoreWebView2.Navigate(htmlPath);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao carregar conteudo do guia:\n{ex.Message}", 
                    "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private string GetGuideHtmlContent()
        {
            if (_guideHtmlFileName.Equals("GUIA_SADO.html", StringComparison.OrdinalIgnoreCase))
            {
                return GetSadoGuideFallbackHtmlContent();
            }

            return GenerateComprehensiveGuideHtml();
        }

        private static string GetSadoGuideFallbackHtmlContent()
        {
            return "<!DOCTYPE html><html><head><meta charset='UTF-8'><title>Guia do SADO</title></head>"
                 + "<body style='font-family:Segoe UI,Arial,sans-serif;padding:24px;background:#f8fafc;'>"
                 + "<h1 style='color:#0f172a;margin-bottom:8px;'>Guia do SADO</h1>"
                 + "<p style='color:#334155;'>Arquivo GUIA_SADO.html não encontrado na pasta html da aplicação.</p>"
                 + "<p style='color:#334155;'>Publique o arquivo para disponibilizar o guia completo com métricas, fontes e interpretações.</p>"
                 + "</body></html>";
        }

        private string GenerateComprehensiveGuideHtml()
        {
            string html = "<!DOCTYPE html><html><head><meta charset='UTF-8'>";
            html += "<title>SIGO v2.0 - Guia</title>";
            html += "<style>";
            html += "body { font-family: Arial; background: #f5f5f5; margin: 0; padding: 20px; }";
            html += ".container { max-width: 900px; margin: 0 auto; background: white; padding: 30px; border-radius: 8px; box-shadow: 0 2px 10px rgba(0,0,0,0.1); }";
            html += "header { background: linear-gradient(135deg, #FF8C00, #FF6B00); color: white; padding: 20px; border-radius: 5px; margin-bottom: 30px; }";
            html += "h1 { margin: 0 0 10px 0; font-size: 2em; }";
            html += "h2 { color: #FF8C00; border-bottom: 2px solid #FF8C00; padding-bottom: 10px; margin-top: 30px; }";
            html += "h3 { color: #666; margin-top: 20px; }";
            html += "table { width: 100%; border-collapse: collapse; margin: 15px 0; }";
            html += "thead { background: #FF8C00; color: white; }";
            html += "th, td { padding: 10px; text-align: left; border-bottom: 1px solid #ddd; }";
            html += ".formula { background: #fffbeb; padding: 12px; margin: 10px 0; border-left: 4px solid #FF8C00; font-family: monospace; border-radius: 4px; }";
            html += ".example { background: #e8f4f8; padding: 12px; margin: 10px 0; border-left: 4px solid #0288d1; border-radius: 4px; }";
            html += "code { background: #f0f0f0; padding: 2px 6px; border-radius: 3px; font-family: monospace; }";
            html += ".alert { padding: 12px; margin: 10px 0; border-radius: 4px; border-left: 4px solid #2196f3; background: #e3f2fd; }";
            html += "ul, ol { margin: 15px 0; padding-left: 30px; }";
            html += "li { margin: 8px 0; }";
            html += "</style>";
            html += "</head>";
            html += "<body>";
            html += "<div class='container'>";
            html += "<header><h1>SIGO v2.0 - Guia Completo</h1>";
            html += "<p>Calculos, Estrutura e Tecnicas de Populacao</p></header>";
            
            html += "<h2>1. Introducao</h2>";
            html += "<p>Sistema de gerenciamento de Relatorios Diarios de Operacao (RDO) para usinas termeletricas. ";
            html += "Suporta RDO Padrao (por UG-01 a UG-20) e RDO Corporativo (consolidacao de dados).</p>";

            html += "<h2>2. Blocos do RDO: Calculos Detalhados</h2>";
            
            html += "<h3>BLOCO 1: ENERGIA</h3>";
            html += "<p><strong>Geracao (kWh):</strong> Leitura Final - Leitura Inicial</p>";
            html += "<p><strong>Potencia Media (kW):</strong> Geracao / 24 horas</p>";
            html += "<p><strong>Energia Consumida (BAA 901-904):</strong> SUM(BAA 901 ate BAA 904)</p>";

            html += "<h3>BLOCO 2: COMBUSTIVEIS</h3>";
            html += "<p><strong>SFOC (kg/MWh):</strong> (Consumo kg x 1000) / Geracao kWh</p>";
            html += "<p><strong>Estoque WOIS (m3):</strong> Volume tanque combustivel</p>";
            html += "<p><strong>Autonomia (horas):</strong> Volume / Consumo Medio</p>";

            html += "<h3>BLOCO 3: OLEO LUBRIFICANTE</h3>";
            html += "<p><strong>Consumo Carter (L/dia) - Metodo A:</strong> Litros Hoje - Litros Ontem</p>";
            html += "<p><strong>Consumo Carter (L/dia) - Metodo B:</strong> Variacao Carter (cm) x 66 L/cm</p>";
            html += "<p><strong>Rel. (L/MWh):</strong> Consumo dia (L) / Geracao dia (MWh)</p>";
            html += "<p><strong>SLOC Acumulado (L/MWh) - v2.0:</strong> Consumo acum mes (L) / Geracao acum mes (MWh)</p>";

            html += "<h2>3. RDO Corporativo - Secoes Especiais</h2>";

            html += "<h3>SECAO 1: STATUS DAS UGs</h3>";
            html += "<table>";
            html += "<thead><tr><th>Campo</th><th>Tipo</th><th>Descricao</th></tr></thead>";
            html += "<tbody>";
            html += "<tr><td>STATUS</td><td>Dropdown</td><td>OPERACIONAL | INDISPONIVEL | MANUTENCAO | FAILURE | STANDBY</td></tr>";
            html += "<tr><td>Descricao Indisponibilidade</td><td>Texto</td><td>Motivo da nao-operacao (manual)</td></tr>";
            html += "<tr><td>Data Prevista Retorno</td><td>Data</td><td>Formato: DD/MM/YYYY HH:MM</td></tr>";
            html += "</tbody>";
            html += "</table>";

            html += "<h3>SECAO 2: ENERGIA CORPORATIVA</h3>";
            html += "<table>";
            html += "<thead><tr><th>Campo</th><th>Formula</th></tr></thead>";
            html += "<tbody>";
            html += "<tr><td>Total Geracao</td><td>SUM(Ug01...Ug20Geracao)</td></tr>";
            html += "<tr><td>Potencia Media</td><td>Total / 24</td></tr>";
            html += "<tr><td>Acumulado Mes</td><td>SUM(todos acumulados)</td></tr>";
            html += "</tbody>";
            html += "</table>";

            html += "<h3>SECAO 3: COMBUSTIVEL CORPORATIVO</h3>";
            html += "<table>";
            html += "<thead><tr><th>Campo</th><th>Formula</th></tr></thead>";
            html += "<tbody>";
            html += "<tr><td>Total Consumo</td><td>SUM(todas UGs)</td></tr>";
            html += "<tr><td>SFOC Medio</td><td>Total Consumo x 1000 / Total Geracao</td></tr>";
            html += "<tr><td>Estoque Total</td><td>SUM(todos tanques)</td></tr>";
            html += "</tbody>";
            html += "</table>";

            html += "<h3>SECAO 4: OLEO LUBRIFICANTE CORPORATIVO</h3>";
            html += "<table>";
            html += "<thead><tr><th>Campo</th><th>Formula</th></tr></thead>";
            html += "<tbody>";
            html += "<tr><td>Consumo Total L/Dia</td><td>SUM(todas UGs)</td></tr>";
            html += "<tr><td>SLOC Consolidado</td><td>Total Acum (L) / Geracao Acum (MWh)</td></tr>";
            html += "</tbody>";
            html += "</table>";

            html += "<h3>SECAO 5: OUTRAS INFORMACOES</h3>";
            html += "<table>";
            html += "<thead><tr><th>Sistema</th><th>Campos</th><th>Unidade</th></tr></thead>";
            html += "<tbody>";
            html += "<tr><td>Osmose</td><td>Leitura, Consumo, Acumulado</td><td>m3</td></tr>";
            html += "<tr><td>Borra</td><td>Leitura, Descarte, Acumulado</td><td>m3</td></tr>";
            html += "<tr><td>Oleo Usado</td><td>Leitura, Coleta, Acumulado</td><td>m3</td></tr>";
            html += "</tbody>";
            html += "</table>";

            html += "<h2>4. Arquitetura</h2>";
            html += "<table>";
            html += "<thead><tr><th>Camada</th><th>Componente</th><th>Responsabilidade</th></tr></thead>";
            html += "<tbody>";
            html += "<tr><td>Apresentacao</td><td>RDOViewPage</td><td>Interface WPF/HTML</td></tr>";
            html += "<tr><td>Negocio</td><td>CalculationService</td><td>Calculos</td></tr>";
            html += "<tr><td>Dados</td><td>DatabaseManager</td><td>Acesso SQLite</td></tr>";
            html += "</tbody>";
            html += "</table>";

            html += "<h2>5. Banco de Dados</h2>";
            html += "<p><strong>Tabelas Principais:</strong></p>";
            html += "<ul>";
            html += "<li>new_rdo_report - RDOs consolidados com 20+ campos</li>";
            html += "<li>rdo_sloc_historico - Historico SLOC por UG por data (NEW v2.0)</li>";
            html += "<li>generator_readings - Leituras kWh inicial/final por motor</li>";
            html += "<li>reposicao_oleo_lubrificante - Registros reposicao oleo novo</li>";
            html += "</ul>";

            html += "<h2>6. Populacao de Dados</h2>";
            html += "<p><strong>Processo em 4 Etapas:</strong></p>";
            html += "<ol>";
            html += "<li>RdoDataPopulationService le dados do banco</li>";
            html += "<li>PopulateEnergySection + PopulateFuelSection + PopulateOilSection</li>";
            html += "<li>CalculationService executa calculos sequenciais</li>";
            html += "<li>DataInjectionService injeta valores em HTML</li>";
            html += "</ol>";

            html += "<h2>7. Calculos Especiais</h2>";
            html += "<p><strong>CalculateOilRatios():</strong> Calcula Rel. (L/MWh) e SLOC para oleo lubrificante apos consolidacao.</p>";
            html += "<p><strong>Formatacao:</strong> Todos numeros em cultura pt-BR (virgula decimal, ponto milhares).</p>";

            html += "<div class='alert'>";
            html += "Versao: 2.0 | Atualizado: 20 de fevereiro de 2026";
            html += "</div>";

            html += "</div>";
            html += "</body>";
            html += "</html>";

            return html;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private async void PrintButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (GuideWebView?.CoreWebView2 == null)
                    return;

                await GuideWebView.CoreWebView2.ExecuteScriptAsync("window.focus(); window.print();");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao imprimir o guia:\n{ex.Message}",
                    "Impressão",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }
    }
}
