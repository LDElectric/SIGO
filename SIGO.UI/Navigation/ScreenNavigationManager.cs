using System;
using System.Collections.Generic;
using System.Windows.Controls;
using SIGO.UI.Views;
using SIGO.Data;
using SIGO.Core.Models.Enums;

namespace SIGO.UI.Navigation
{
    /// <summary>
    /// Gerenciador de navegação para as telas do sistema
    /// Mapeia cada tela/aba a uma página XAML
    /// </summary>
    public class ScreenNavigationManager
    {
        private readonly DatabaseManager _db;

        public ScreenNavigationManager(DatabaseManager db)
        {
            _db = db;
        }

        /// <summary>
        /// Define todas as telas com suas informações
        /// </summary>
        public static readonly List<ScreenDefinition> ScreenDefinitions = new()
        {
            // LEITURAS - Formulários de Input
            new ScreenDefinition
            {
                Id = "midnight_readings",
                SheetName = "PREENCHIMENTO DE LEITURAS",
                MenuName = "📝 Preenchimento de Leituras",
                Category = "LEITURAS",
                Priority = 1,
                IsReportFormat = false,
                Description = "Formulário de preenchimento de leituras de meia noite (265 campos)"
            },
            new ScreenDefinition
            {
                Id = "midnight_readings_import",
                SheetName = "IMPORTAR HISTÓRICO",
                MenuName = "📥 Importar Histórico (Excel)",
                Category = "LEITURAS",
                Priority = 3,
                IsReportFormat = false,
                Description = "Módulo dedicado para importação de dados históricos em lote"
            },
            new ScreenDefinition
            {
                Id = "field_readings_collection",
                SheetName = "COLETA DE LEITURAS DE CAMPO",
                MenuName = "🧾 Coleta de Leituras de Campo",
                Category = "LEITURAS",
                Priority = 4,
                IsReportFormat = false,
                Description = "Formulário estático para impressão de coleta de leituras de meia-noite em campo"
            },

            // CONTROLES - Formulários de controle manual
            new ScreenDefinition
            {
                Id = "controle_reposicao_lo",
                SheetName = "reposição LO",
                MenuName = "🛢️ Reposição de LO",
                Category = "CONTROLES",
                Priority = 5,
                IsReportFormat = false,
                Description = "Controle completo: visão geral mensal + detalhes por UG"
            },
            new ScreenDefinition
            {
                Id = "controle_abastecimento_diesel",
                SheetName = "abastecimento de diesel",
                MenuName = "⛽ Abastecimento de Diesel",
                Category = "CONTROLES",
                Priority = 7,
                IsReportFormat = false,
                Description = "Registro de abastecimento de diesel"
            },
            new ScreenDefinition
            {
                Id = "controle_balanca",
                SheetName = "controles de balanca",
                MenuName = "⚖️ Controles de Balança",
                Category = "CONTROLES",
                Priority = 8,
                IsReportFormat = false,
                Description = "Controle de recebimento por balança e descarregamento de resíduos"
            },
            new ScreenDefinition
            {
                Id = "controle_residuos_oleosos",
                SheetName = "controle de resíduos oleosos",
                MenuName = "🛢️ Controle de Resíduos Oleosos",
                Category = "CONTROLES",
                Priority = 9,
                IsReportFormat = false,
                Description = "Controle de borra e óleo usado"
            },

            // PERTURBACOES - Painel operacional dedicado
            new ScreenDefinition
            {
                Id = "painel_perturbacoes",
                SheetName = "painel de perturbacoes",
                MenuName = "⚡ Painel de Perturbacoes",
                Category = "PERTURBACOES",
                Priority = 10,
                IsReportFormat = false,
                Description = "Dashboard, registro e historico de perturbacoes por grupo"
            },
            
            // Relatórios Operacionais - Formato A4 para impressão
            new ScreenDefinition
            {
                Id = "rdo",
                SheetName = "RDO",
                MenuName = "📄 RDO - Relatório Diário",
                Category = "Relatórios Operacionais",
                Priority = 11,
                IsReportFormat = true,
                Description = "Relatório Diário de Operação - Formato A4 para impressão"
            },
            new ScreenDefinition
            {
                Id = "rdo_corporativo",
                SheetName = "RDO CORPORATIVO",
                MenuName = "📄 RDO CORPORATIVO",
                Category = "Relatórios Operacionais",
                Priority = 12,
                IsReportFormat = true,
                Description = "Relatório Consolidado Corporativo"
            },
            // LOGBOOK - Relatório diário de turno (RDT)
            new ScreenDefinition
            {
                Id = "logbook",
                SheetName = "LOGBOOK",
                MenuName = "📘 LOGBOOK - RDT",
                Category = "LOGBOOK",
                Priority = 13,
                IsReportFormat = true,
                Description = "Logbook de Operação (Relatório Diário de Turno)"
            }
        };

        private readonly Dictionary<string, Page> _pageCache = new();

        /// <summary>
        /// Cria a página apropriada para uma tela (ou retorna do cache)
        /// </summary>
        public Page? GetPageForScreen(ScreenDefinition screen)
        {
            if (_pageCache.TryGetValue(screen.Id, out var cachedPage))
            {
                System.Diagnostics.Debug.WriteLine($"[ScreenNavigationManager] Retornando página do cache para {screen.Id}");
                return cachedPage;
            }

            Page? newPage = null;

            // LEITURAS - Formulários de Input
            if (screen.Id == "midnight_readings")
                newPage = new Views.MidnightReadingInputPage();
            else if (screen.Id == "midnight_readings_import")
                newPage = new Views.MidnightReadingImportPage();
            else if (screen.Id == "field_readings_collection")
                newPage = new Views.FieldReadingsCollectionPage();

            // CONTROLES - Formulários de controle manual
            else if (screen.Id == "controle_reposicao_lo")
                newPage = new Views.ReposicaoOleoUnifiedPage();
            else if (screen.Id == "controle_abastecimento_diesel")
                newPage = new Views.DieselSupplyPage();
            else if (screen.Id == "controle_balanca")
                newPage = new Views.ControleBalancaPage();
            else if (screen.Id == "controle_residuos_oleosos")
                newPage = new Views.ControleResiduosOleososPage();
            else if (screen.Id == "painel_perturbacoes")
                newPage = new Views.PerturbationPanelPage();
            
            // Relatórios Operacionais
            else if (screen.Id == "rdo")
                newPage = new Views.RDOViewPage("RDO.html", null, ReportType.StandardRDO);
            else if (screen.Id == "rdo_corporativo")
                newPage = new Views.RDOViewPage("RDO_CORPORATIVO.html", null, ReportType.CorporateRDO);
            else if (screen.Id == "logbook")
                newPage = new Views.LogbookPage();
            else if (screen.Id == "reports")
                newPage = new Views.ReportsPage();

            if (newPage != null)
            {
                _pageCache[screen.Id] = newPage;
                System.Diagnostics.Debug.WriteLine($"[ScreenNavigationManager] Página instanciada e em cache para {screen.Id}");
            }

            return newPage;
        }
    }

    /// <summary>
    /// Define uma tela/aba a ser exibida no programa
    /// </summary>
    public class ScreenDefinition
    {
        /// <summary>ID único da tela para identificação interna</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Nome da aba/origem de dados (ex: Excel ou DB)</summary>
        public string SheetName { get; set; } = string.Empty;

        /// <summary>Nome exibido no menu</summary>
        public string MenuName { get; set; } = string.Empty;

        /// <summary>Categoria para agrupar no menu</summary>
        public string Category { get; set; } = string.Empty;

        /// <summary>Prioridade de exibição no menu</summary>
        public int Priority { get; set; }

        /// <summary>Se é um relatório (formato A4 para impressão) ou tabela regular</summary>
        public bool IsReportFormat { get; set; } = false;

        /// <summary>Descrição para tooltip ou ajuda</summary>
        public string Description { get; set; } = string.Empty;
    }
}
