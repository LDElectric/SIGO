using System;
using System.Configuration;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Wpf;
using SIGO.Data;
using SIGO.Data.Repositories;
using SIGO.Auth.Services;
using SIGO.UI;
using SIGO.UI.Services;
using SIGO.UI.Views;

namespace SIGO
{
    /// <summary>
    /// Aplicação principal
    /// </summary>
    public partial class App : Application
    {
        private IServiceProvider? _serviceProvider;

        protected override void OnStartup(StartupEventArgs e)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, args) => {
                Console.WriteLine("ERRO FATAL (AppDomain): " + args.ExceptionObject);
            };

            DispatcherUnhandledException += (s, args) => {
                Console.WriteLine("ERRO DE UI (Dispatcher): " + args.Exception);
                MessageBox.Show("Erro de interface:\n" + args.Exception.Message, "Erro da Interface", MessageBoxButton.OK, MessageBoxImage.Error);
                args.Handled = true;
            };

            try 
            {
                base.OnStartup(e);

                // Configurar injeção de dependência
                var services = new ServiceCollection();
                ConfigureServices(services);
                _serviceProvider = services.BuildServiceProvider();

                // Inicializar banco de dados
                var dbManager = _serviceProvider.GetRequiredService<DatabaseManager>();
                dbManager.InitializeDatabase();
                
                // Armazenar para acesso global simplificado se necessário
                Properties["DatabaseManager"] = dbManager;
                Properties["SessionManager"] = _serviceProvider.GetRequiredService<SessionManager>();
                Properties["AuthenticationService"] = _serviceProvider.GetRequiredService<AuthenticationService>();

                // ✅ NOVO: Garantir snapshots no BOOT
                var snapshotService = new RdoSnapshotService(dbManager);
                snapshotService.EnsureSnapshotsForOpenDates();

                // Mostrar janela de login
                var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
                mainWindow.Show();
            }
            catch (Exception ex)
            {
                Console.WriteLine("ERRO DURANTE INICIALIZAÇÃO:");
                Console.WriteLine(ex.ToString());
                MessageBox.Show("Erro ao iniciar aplicação:\n" + ex.Message, "Erro Fatal", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
            }
        }



    // NOTA: Método removido - o admin é criado automaticamente pelo DatabaseManager.EnsureUserManagementTables()

        private static void ConfigureServices(IServiceCollection services)
        {
            // Banco de dados
            services.AddSingleton<DatabaseManager>();
            
            // Repositories
            services.AddSingleton<MidnightReadingRepository>();
            services.AddSingleton<SIGO.Data.Repositories.GeneratorHistoryRepository>();

            // Autenticação
            services.AddSingleton<AuthenticationService>();
            services.AddSingleton<SessionManager>();
            services.AddSingleton<PermissionService>();

            // Serviços
            services.AddSingleton<SIGO.Core.Services.ReportGeneratorService>();

            // Janela principal
            services.AddSingleton<MainWindow>();

            // Views
            services.AddTransient<LoginPage>();
            services.AddTransient<DashboardPage>();
            services.AddTransient<HomeScreenPage>();
            services.AddTransient<ReportsPage>();
            services.AddTransient<RDOViewPage>();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            base.OnExit(e);
        }
    }
}
