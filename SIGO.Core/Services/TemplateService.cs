using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading.Tasks;
using RazorLight;
using SIGO.Core.Models.Dtos;
using SIGO.Core.Models.Enums;

namespace SIGO.Core.Services
{
    /// <summary>
    /// Interface para obter configurações operacionais
    /// Permite injeção sem dependência circular
    /// </summary>
    public interface IOperationalSettingsProvider
    {
        OperationalSettings GetSettings();
    }

    /// <summary>
    /// Interface para serviço de população de RDO
    /// Permite diferentes implementações desacopladas
    /// </summary>
    public interface IRdoPopulationService
    {
        Task<RdoDto> PopulateFromDatabaseAsync(DateTime operationalDate, Action<double, string>? onProgress = null);
    }

    /// <summary>
    /// TemplateService: renderiza templates HTML (RazorLight) para gerar relatórios.
    /// Suporta reutilização de templates entre múltiplos relatórios.
    /// 
    /// Pipeline Completo:
    /// 1. RdoPopulationService busca dados do BD
    /// 2. CalculationService calcula derivados
    /// 3. DataInjectionService injeta valores no HTML
    /// 4. Template é renderizado
    /// </summary>
    public class TemplateService
    {
        private const bool UsePreCalculatedOnly = true;
        private readonly RazorLightEngine _engine;
        private readonly string _templateRoot;
        private readonly DataInjectionService _injectionService;
        private readonly CalculationService _calculationService;
        private IRdoPopulationService? _populationService;
        private IOperationalSettingsProvider? _settingsProvider;
        private static readonly ConcurrentDictionary<string, (RdoDto Model, DateTime CachedAtUtc)> _rdoCache = new();

        // Construtor sem parâmetros para compatibilidade
        public TemplateService() : this(null)
        {
        }

        public TemplateService(IOperationalSettingsProvider? settingsProvider)
        {
            _settingsProvider = settingsProvider;
            _injectionService = new DataInjectionService();
            _calculationService = new CalculationService();

            // Inicializa RazorLight com templates do filesystem
            // IMPORTANTE: 'html - pages/' contém HTML com {{handlebars}} estáticos
            // que funcionam com DataInjectionService (substituição de texto).
            // 'SIGO.UI/html/' contém HTML com JavaScript document.write() loops
            // que NÃO funcionam com injeção server-side (IDs ficam dentro de strings JS).
            // Ordem de prioridade:
            // 1. html - pages/ (handlebars estáticos - compatível com injeção)
            // 2. html/ no diretório base (se contiver RDO.html)
            string templatePath = "";
            try
            {
                // 1. Prioridade: Pasta 'html' no diretório do executável (onde os arquivos são copiados no build)
                string localHtml = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "html");
                if (System.IO.Directory.Exists(localHtml))
                {
                    templatePath = localHtml;
                }
                else
                {
                    // 2. Fallback para desenvolvimento: buscar na estrutura de pastas do projeto
                    var dir = new System.IO.DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
                    bool found = false;
                    while (dir != null && dir.Exists)
                    {
                        // Tentar SIGO.UI/html
                        var candidate1 = System.IO.Path.Combine(dir.FullName, "SIGO.UI", "html");
                        if (System.IO.Directory.Exists(candidate1))
                        {
                            templatePath = candidate1;
                            found = true;
                            break;
                        }
                        
                        // Tentar html - pages na raiz
                        var candidate2 = System.IO.Path.Combine(dir.FullName, "html - pages");
                        if (System.IO.Directory.Exists(candidate2))
                        {
                            templatePath = candidate2;
                            found = true;
                            break;
                        }
                        dir = dir.Parent!;
                    }

                    if (!found)
                    {
                        // Se não encontrou nada na subida de diretórios, mantém o padrão local mesmo que não exista
                        templatePath = localHtml;
                    }
                }
            }
            catch
            {
                templatePath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "html");
            }

            _templateRoot = templatePath;
            System.Diagnostics.Debug.WriteLine($"[TemplateService] Root definido como: {_templateRoot}");

            // Se o diretório não existir, vamos criar um placeholder para evitar crash do RazorLight na inicialização,
            // mas o erro real virá no File.Exists mais tarde se o template não estiver lá.
            if (!System.IO.Directory.Exists(templatePath))
            {
                try { System.IO.Directory.CreateDirectory(templatePath); } catch { }
            }

            _engine = new RazorLightEngineBuilder()
                .UseFileSystemProject(templatePath)
                .UseMemoryCachingProvider()
                .Build();
        }

        /// <summary>
        /// Injeta o serviço de população de RDO (dependency injection)
        /// </summary>
        public void SetPopulationService(IRdoPopulationService populationService)
        {
            _populationService = populationService;
        }

        /// <summary>
        /// Renderiza RDO para uma data operacional BUSCANDO DADOS DO BANCO DE DADOS.
        /// Pipeline completo: BD → População → Cálculos → Injeção → HTML
        /// </summary>
        public async Task<string> RenderRdoFromDatabaseAsync(DateTime operationalDate, string templateName = "RDO.html", Action<double, string>? onProgress = null, ReportType? type = null)
        {
            try
            {
                if (_populationService == null)
                    throw new InvalidOperationException("TemplateService não foi inicializado com DatabaseManager. Use construtor com parâmetro DbManager.");

                onProgress?.Invoke(0.05, "Validando sessão...");

                bool isPreview = true;
                
                // Se não informado, tenta inferir do template
                var reportType = type ?? (templateName.Contains("CORPORATIVO") ? SIGO.Core.Models.Enums.ReportType.CorporateRDO : SIGO.Core.Models.Enums.ReportType.StandardRDO);

                var previewMethod = _populationService.GetType().GetMethod("IsPreviewDate");
                if (previewMethod != null && previewMethod.ReturnType == typeof(bool))
                {
                    isPreview = (bool)(previewMethod.Invoke(_populationService, new object[] { operationalDate }) ?? true);
                }

                var cacheKey = $"{operationalDate:yyyy-MM-dd}|preview:{isPreview}|type:{(int)reportType}";
                System.Diagnostics.Debug.WriteLine($"[TemplateService] CacheKey={cacheKey}");

                if (TryGetCachedRdo(cacheKey, isPreview, out var cachedRdo))
                {
                    onProgress?.Invoke(0.3, "Aplicando cache de RDO...");
                    if (!UsePreCalculatedOnly)
                    {
                        _calculationService.CalculateAllFields(cachedRdo);
                    }
                    onProgress?.Invoke(0.7, "Aplicando cache de template...");

                    string cachedTemplateFile = System.IO.Path.Combine(_templateRoot, templateName);
                    if (!System.IO.File.Exists(cachedTemplateFile))
                        throw new FileNotFoundException($"Template {templateName} não encontrado em {cachedTemplateFile}");

                    string cachedHtmlContent = System.IO.File.ReadAllText(cachedTemplateFile);
                    OperationalSettings? cachedSettings = _settingsProvider?.GetSettings();
                    string cachedRenderedHtml = _injectionService.InjectDataIntoHtml(cachedHtmlContent, cachedRdo, cachedSettings, reportType);
                    onProgress?.Invoke(0.95, "Preparando visualização (cache)...");
                    return cachedRenderedHtml;
                }

                // ETAPA 1: Buscar e popular RdoDto do banco de dados
                System.Diagnostics.Debug.WriteLine($"[TemplateService] Populando RdoDto do BD para data {operationalDate:dd/MM/yyyy}...");
                onProgress?.Invoke(0.0, "Populando dados do RDO...");
                
                // Create a sub-callback that maps population progress (0-1) to overall (0-0.6)
                Action<double, string>? populationCallback = (progress, message) =>
                {
                    double mappedProgress = progress * 0.6; // Map 0-1 to 0-0.6
                    onProgress?.Invoke(mappedProgress, message);
                };
                
                var rdo = await _populationService.PopulateFromDatabaseAsync(operationalDate, populationCallback);
                CacheRdo(cacheKey, rdo);

                // ETAPA 2: Calcular campos derivados
                if (!UsePreCalculatedOnly)
                {
                    System.Diagnostics.Debug.WriteLine($"[TemplateService] Calculando campos derivados...");
                    onProgress?.Invoke(0.6, "Calculando campos derivados...");
                    _calculationService.CalculateAllFields(rdo);

                    var validationErrors = _calculationService.ValidateRdo(rdo);
                    if (validationErrors.Count > 0)
                    {
                        System.Diagnostics.Debug.WriteLine($"[TemplateService] Validação: {string.Join(", ", validationErrors)}");
                    }
                }
                else
                {
                    onProgress?.Invoke(0.6, "Usando dados pré-calculados (sem cálculos em render)...");
                    System.Diagnostics.Debug.WriteLine("[TemplateService] PRECALC_MODE ativo: cálculo/validação em renderização desabilitados.");
                }

                // ETAPA 4: Renderizar HTML com dados injetados
                System.Diagnostics.Debug.WriteLine($"[TemplateService] Injetando dados no HTML usando template: {templateName}...");
                onProgress?.Invoke(0.7, "Renderizando template HTML...");
                string templateFile = System.IO.Path.Combine(_templateRoot, templateName);
                System.Diagnostics.Debug.WriteLine($"[TemplateService] TENTANDO LER TEMPLATE: {templateFile}");
                if (!System.IO.File.Exists(templateFile))
                    throw new FileNotFoundException($"Template {templateName} não encontrado em {templateFile}");

                string htmlContent = System.IO.File.ReadAllText(templateFile);
                
                // Obter configurações operacionais se disponível
                OperationalSettings? settings = _settingsProvider?.GetSettings();
                
                string renderedHtml = _injectionService.InjectDataIntoHtml(htmlContent, rdo, settings, reportType);

                onProgress?.Invoke(0.95, "Preparando visualização...");

                System.Diagnostics.Debug.WriteLine($"[TemplateService] RDO renderizado com sucesso usando {templateName}!");
                return renderedHtml;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TemplateService] ERRO ao renderizar RDO: {ex.Message}");
                throw;
            }
        }

        private static bool TryGetCachedRdo(string cacheKey, bool isPreviewMode, out RdoDto model)
        {
            model = null!;

            if (!_rdoCache.TryGetValue(cacheKey, out var entry))
            {
                return false;
            }

            var maxAge = isPreviewMode ? TimeSpan.FromSeconds(20) : TimeSpan.FromMinutes(8);
            if (DateTime.UtcNow - entry.CachedAtUtc > maxAge)
            {
                _rdoCache.TryRemove(cacheKey, out _);
                return false;
            }

            model = entry.Model;
            return true;
        }

        private static void CacheRdo(string cacheKey, RdoDto model)
        {
            _rdoCache[cacheKey] = (model, DateTime.UtcNow);
        }

        /// <summary>
        /// Renderiza template RDO.Razor.html com modelo RdoDto (modo compatibilidade).
        /// </summary>
        public async Task<string> RenderRdoAsync(RdoDto model)
        {
            try
            {
                // Prefer using server-side Razor template if present
                try
                {
                    string html = await _engine.CompileRenderAsync("RDO.Razor.html", model);
                    return html;
                }
                catch
                {
                    // Fallback: serve raw RDO.html from the source folder (html - pages)
                    // with intelligent data injection
                    string templateFile = System.IO.Path.Combine(_templateRoot, "RDO.html");
                    if (System.IO.File.Exists(templateFile))
                    {
                        string content = System.IO.File.ReadAllText(templateFile);
                        // Use DataInjectionService for intelligent data injection
                        if (model != null)
                        {
                            OperationalSettings settings = _settingsProvider?.GetSettings();
                            content = _injectionService.InjectDataIntoHtml(content, model, settings);
                        }
                        return content;
                    }
                    throw new InvalidOperationException("Template RDO.Razor.html não encontrado e fallback RDO.html ausente.");
                }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Erro ao renderizar RDO.Razor.html: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Renderiza template RDO_CORPORATIVO.Razor.html com modelo RdoDto.
        /// </summary>
        public async Task<string> RenderRdoCorporativoAsync(RdoDto model)
        {
            try
            {
                string html = await _engine.CompileRenderAsync("RDO_CORPORATIVO.Razor.html", model);
                return html;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Erro ao renderizar RDO_CORPORATIVO.Razor.html: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Renderiza template customizado se necessário.
        /// </summary>
        public async Task<string> RenderAsync(string templateName, object model)
        {
            try
            {
                string html = await _engine.CompileRenderAsync(templateName, model);
                return html;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Erro ao renderizar {templateName}: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Valida que templates existem antes de renderizar.
        /// Retorna true se template foi encontrado.
        /// </summary>
        public bool TemplateExists(string templateName)
        {
            try
            {
                string templatePath = System.IO.Path.Combine(
                       AppDomain.CurrentDomain.BaseDirectory,
                       "html", templateName
                );
                return System.IO.File.Exists(templatePath);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Gera um HTML renderizado de exemplo com dados mock para verificação visual.
        /// Salva em arquivo para inspeção do usuário.
        /// </summary>
        public string GenerateSampleRdoHtmlForVerification(RdoDto sampleData)
        {
            try
            {
                string templateFile = System.IO.Path.Combine(_templateRoot, "RDO.html");
                if (!System.IO.File.Exists(templateFile))
                    throw new FileNotFoundException("Template RDO.html não encontrado");

                string templateContent = System.IO.File.ReadAllText(templateFile);
                string rendered = _injectionService.GenerateSampleRenderForVerification(templateContent, sampleData);
                
                return rendered;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Erro ao gerar RDO de exemplo: {ex.Message}", ex);
            }
        }
    }
}
