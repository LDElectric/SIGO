using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Text.Json.Serialization;
using System.Globalization;
using SIGO.Core.Models.Dtos;
using SIGO.Core.Models.Enums;

namespace SIGO.Core.Services
{
    /// <summary>
    /// Configurações operacionais para substituição dinâmica no RDO
    /// </summary>
    public class OperationalSettings
    {
        public double DensidadeLFOKgDm3 { get; set; } = 0.85;
        public double NivelMaxCarterCm { get; set; } = 18.0;
        public double NivelMinCarterCm { get; set; } = 15.0;
        public double FatorCmParaLitrosLO { get; set; } = 66.0;
        
        /// <summary>
        /// Limite SFOC padrão para todas as UGs (kg/MWh)
        /// Pode ser sobrescrito por motor se necessário
        /// </summary>
        public double SfocLimitPadrao { get; set; } = 300.0;
        
        /// <summary>
        /// Limites SFOC por motor (motor_id -> limite em kg/MWh)
        /// Se um motor não estiver aqui, usa o limite padrão
        /// </summary>
        public Dictionary<int, double> SfocLimitsByEngine { get; set; } = new();

        /// <summary>
        /// Potência Nominal de Projeto por UG em kW
        /// </summary>
        public double PotenciaNominalGlobal { get; set; } = 100.0;

        /// <summary>
        /// Consumo Idel das UGs em kg/h por UG
        /// </summary>
        public double ConsumoIdealGlobal { get; set; } = 180.0;
    }

    /// <summary>
    /// Intelligently injects RdoDto data into HTML by mapping fields to ID patterns.
    /// Supports patterns like: id="ug01_geracao", id="total_geracao", id="baa901_consumo", etc.
    /// </summary>
    public class DataInjectionService
    {
        /// <summary>
        /// Inject RdoDto values into HTML by matching element IDs with RdoDto property names.
        /// Pode receber configurações operacionais opcionais para substituição dinâmica.
        /// </summary>
        public string InjectDataIntoHtml(string html, RdoDto data, OperationalSettings? settings = null, ReportType type = ReportType.StandardRDO)
        {
            if (string.IsNullOrWhiteSpace(html) || data == null)
            {
                System.Diagnostics.Debug.WriteLine("[InjectDataIntoHtml] AVISO: html ou data é null");
                return html;
            }

            // Build a dictionary of all properties from RdoDto
            var propertyMap = BuildPropertyMap(data);
            var htmlIds = ExtractHtmlIds(html);

            System.Diagnostics.Debug.WriteLine($"[InjectDataIntoHtml] ===== INJEÇÃO INICIADA =====");
            System.Diagnostics.Debug.WriteLine($"[InjectDataIntoHtml] Data: {data.DataCurta} | Propriedades mapeadas: {propertyMap.Count}");
            System.Diagnostics.Debug.WriteLine($"[InjectDataIntoHtml] UGs a injetar: {data.Ugs?.Count ?? 0}");
            if (data.Ugs != null && data.Ugs.Count > 0)
            {
                var firstUg = data.Ugs.First();
                System.Diagnostics.Debug.WriteLine($"  - Amostra UG: {firstUg.Nome} | Geracao={firstUg.Geracao} | PotMedia={firstUg.PotMedia}");
            }
            System.Diagnostics.Debug.WriteLine($"[InjectDataIntoHtml] Totais: Geracao={data.TotalGeracao} | PotMedia={data.TotalPotMedia}");
            System.Diagnostics.Debug.WriteLine($"[InjectDataIntoHtml] EnergiaLiq: TotalGeracaoLiq={data.TotalGeracaoLiq} | TotalAcumMes={data.TotalAcumMes} | TotalConsumoAcumMes={data.TotalConsumoAcumMes} | total_acum_mes_liq={data.TotalAcumMesLiq}");

            // Replace somente IDs reais existentes no HTML para eliminar ambiguidades
            // e evitar tentativas em IDs que não pertencem ao template atual.
            var result = html;
            int totalReplacements = 0;
            int totalIdsWithoutMapping = 0;

            foreach (var id in htmlIds)
            {
                bool hasMapping = propertyMap.ContainsKey(id);

                // Não sobrescrever elementos do template que não representam campos do DTO.
                // Isso evita injetar '-' em containers/sections (ex.: section-safety-table).
                if (!hasMapping)
                {
                    if (IsIdExpectedForReportType(id, type))
                    {
                        totalIdsWithoutMapping++;
                        System.Diagnostics.Debug.WriteLine($"[DataInjectionService] ID no HTML sem mapeamento no DTO: id={id} | Tipo={type}");
                    }
                    continue;
                }

                string value = propertyMap.TryGetValue(id, out var mapped) ? (mapped ?? "-") : "-";

                // LOG DIAGNÓSTICO DE CAMADA 4 (DADOS NO INJETOR) - TODOS OS ITENS
                // Logar apenas se não for "-" para reduzir ruído, OU logar amostras específicas sempre
                if (value != "-" || id.StartsWith("total_") || id.Contains("consumo") || id.Contains("estoque"))
                {
                     System.Diagnostics.Debug.WriteLine($"[DataInjectionService] Mapeado para Injeção: {id} = '{value}'");
                }

                // Replace pattern: id="{id}">{anything}</td> with id="{id}">{value}</td>
                // Regex robusto sugerido pelo usuário: (<[^>]*id=\"{id}\"[^>]*>)(.*?)(<\/)
                // Usa Singleline para pegar quebras de linha e .*? (lazy) para conteúdo
                string pattern = $@"(<[^>]*id=\""{Regex.Escape(id)}\""[^>]*>)(.*?)(<\/)";
                string prevResult = result;
                
                result = Regex.Replace(result, pattern, match => 
                {
                    return match.Groups[1].Value + value + match.Groups[3].Value;
                }, RegexOptions.IgnoreCase | RegexOptions.Singleline);
                
                if (result != prevResult)
                {
                    totalReplacements++;
                    // LOG DIAGNÓSTICO DE CAMADA 1 (INJEÇÃO REALIZADA)
                    System.Diagnostics.Debug.WriteLine($"[DataInjectionService] SUCESSO INJEÇÃO: id={id} -> '{value}'");
                }
                else
                {
                    // Nada a fazer: mapeado, mas padrão/regex não encontrou alvo no HTML.
                }
            }

            // Also replace simple placeholder pattern: {{FieldName}} style
            foreach (var kvp in propertyMap)
            {
                result = result.Replace($"{{{{{kvp.Key}}}}}", kvp.Value ?? "-");
            }

            // Replace date placeholders once, outside the loop for efficiency
            result = result.Replace($"{{data_extenso}}", data.DataExtenso);
            result = result.Replace($"{{data_curta}}", data.DataCurta);
            result = result.Replace($"{{data_anterior_curta}}", data.DataAnteriorCurta);

            // Fallback final: qualquer placeholder handlebars remanescente no HTML
            // não deve ser exibido ao usuário final.
            result = Regex.Replace(result, @"\{\{\s*[^{}]+\s*\}\}", "-");

            System.Diagnostics.Debug.WriteLine($"[InjectDataIntoHtml] ===== INJEÇÃO CONCLUÍDA =====");
            System.Diagnostics.Debug.WriteLine($"[InjectDataIntoHtml] Total de {totalReplacements} elementos substituídos no HTML");
            System.Diagnostics.Debug.WriteLine($"[InjectDataIntoHtml] IDs do HTML sem mapeamento explícito: {totalIdsWithoutMapping}");

            // Aplicar configurações operacionais dinâmicas
            if (settings != null)
            {
                result = ApplyOperationalSettings(result, settings);
            }

            // DEBUG: Save rendered HTML to file
            try
            {
                string debugPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SIGO", "debug_rendered.html");
                File.WriteAllText(debugPath, result, new System.Text.UTF8Encoding(true));
                Console.WriteLine($"[InjectDataIntoHtml] HTML salvo em: {debugPath}");
            }
            catch { }

            return result;
        }

        /// <summary>
        /// Aplica as configurações operacionais nos textos dinâmicos do RDO
        /// </summary>
        private string ApplyOperationalSettings(string html, OperationalSettings settings)
        {
            try
            {
                // 1. Substituir densidade do LFO/Diesel
                double densidadeLFO = settings.DensidadeLFOKgDm3;
                string densidadeTexto = densidadeLFO.ToString("F2", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
                
                // Padrão antigo: "* Adotado densidade do óleo diesel 0.85 kg/dm³" ou "0,85"
                html = Regex.Replace(html, 
                    @"\* Adotado\s+densidade do óleo diesel\s+[\d,\.]+\s+kg/dm³", 
                    $"* Adotado densidade do óleo diesel {densidadeTexto} kg/dm³",
                    RegexOptions.IgnoreCase);

                // 2. Substituir níveis do carter
                double nivelMax = settings.NivelMaxCarterCm;
                double nivelMin = settings.NivelMinCarterCm;
                double fatorCmLitros = settings.FatorCmParaLitrosLO;
                
                string nivelMaxTexto = nivelMax.ToString("F0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
                string nivelMinTexto = nivelMin.ToString("F0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
                string fatorTexto = fatorCmLitros.ToString("F0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));

                // Padrão antigo: "* Nível operacional de 18 cm (máximo) e Nível mínimo de 15 cm"
                html = Regex.Replace(html,
                    @"\* Nível operacional de \d+ cm \(máximo\) e Nível mínimo de \d+ cm",
                    $"* Nível operacional de {nivelMaxTexto} cm (máximo) e Nível mínimo de {nivelMinTexto} cm",
                    RegexOptions.IgnoreCase);

                // Padrão antigo: "* consumo estimado em 66 litros/cm de variação na régua"
                html = Regex.Replace(html,
                    @"\* consumo estimado em \d+ litros/cm de variação na régua",
                    $"* consumo estimado em {fatorTexto} litros/cm de variação na régua",
                    RegexOptions.IgnoreCase);

                System.Diagnostics.Debug.WriteLine($"[DataInjectionService] Configurações operacionais aplicadas: Densidade={densidadeTexto}, Max={nivelMaxTexto}cm, Min={nivelMinTexto}cm, Fator={fatorTexto}L/cm");
                
                return html;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DataInjectionService] Erro ao aplicar configurações operacionais: {ex.Message}");
                return html; // Retorna HTML original em caso de erro
            }
        }

        /// <summary>
        /// Build a dictionary mapping HTML IDs to RdoDto property values.
        /// Automatically discovers properties and formats values for display.
        /// </summary>
        private Dictionary<string, string> BuildPropertyMap(RdoDto data)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (data == null)
            {
                System.Diagnostics.Debug.WriteLine("[DataInjectionService] ERRO: data é NULL!");
                return map;
            }

            System.Diagnostics.Debug.WriteLine($"[DataInjectionService] BuildPropertyMap iniciado. Data: {data.DataCurta}");

            // Get all properties from RdoDto
            var properties = typeof(RdoDto).GetProperties();

            foreach (var prop in properties)
            {
                try
                {
                    var value = prop.GetValue(data);
                    
                    // Get the JSON property name if it exists
                    var jsonAttr = Attribute.GetCustomAttribute(prop, 
                        typeof(System.Text.Json.Serialization.JsonPropertyNameAttribute)) 
                        as System.Text.Json.Serialization.JsonPropertyNameAttribute;

                    string key = jsonAttr?.Name ?? prop.Name;
                    string displayValue = FormatValue(value);

                    // Add both the JSON name and the property name
                    if (!map.ContainsKey(key))
                        map[key] = displayValue;

                    if (jsonAttr == null && !map.ContainsKey(prop.Name))
                        map[prop.Name] = displayValue;
                }
                catch
                {
                    // Ignore properties that can't be accessed
                }
            }

            // Handle array properties (Ugs/UgDataDto)
            var sfocDiaByUgFromUgs = new Dictionary<int, string>();
            var sfocAcumByUgFromUgs = new Dictionary<int, string>();

            if (data.Ugs != null && data.Ugs.Count > 0)
            {
                System.Diagnostics.Debug.WriteLine($"[DataInjectionService] Mapeando {data.Ugs.Count} UGs...");
                var ptBr = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
                var temposOp = data.Ugs
                    .Select(ug =>
                    {
                        if (string.IsNullOrWhiteSpace(ug.TempoOp) || ug.TempoOp == "-") return (double?)null;
                        return double.TryParse(ug.TempoOp, System.Globalization.NumberStyles.Any, ptBr, out var parsed)
                            ? parsed
                            : (double?)null;
                    })
                    .Where(v => v.HasValue && v.Value > 0d)
                    .Select(v => v!.Value)
                    .ToList();

                if (temposOp.Count > 0)
                    map["temp_med_op"] = temposOp.Average().ToString("N2", ptBr);
                
                for (int i = 0; i < data.Ugs.Count; i++)
                {
                    var ug = data.Ugs[i];
                    int ugNumber = (ug.Id > 0 && ug.Id <= 99) ? ug.Id : (i + 1);
                    string ugZeroPad = ugNumber.ToString("D2");

                    // Map UgDataDto properties to our expected IDs
                    map[$"ug{ugZeroPad}_geracao"] = FormatValue(ug.Geracao);
                    map[$"ug{ugZeroPad}_pot_media"] = FormatValue(ug.PotMedia);
                    map[$"ug{ugZeroPad}_acum_mes"] = FormatValue(ug.AcumMes);
                    map[$"ug{ugZeroPad}_partidas"] = FormatValue(ug.Partidas);
                    map[$"ug{ugZeroPad}_tempo_op"] = FormatValue(ug.TempoOp);
                    map[$"ug{ugZeroPad}_tempo_op_acum"] = FormatValue(ug.TempoOpAcum);
                    map[$"ug{ugZeroPad}_horimetro"] = FormatValue(ug.Horimetro);
                    map[$"ug{ugZeroPad}_lavagem"] = FormatValue(ug.Lavagem);
                    map[$"ug{ugZeroPad}_lavagem_cor"] = ug.LavagemCor; // Don't format color strings
                    map[$"ug{ugZeroPad}_lavagem_status_class"] = ug.LavagemCor.ToLower(); // For CSS classes if needed
                    map[$"ug{ugZeroPad}_nome"] = FormatValue(ug.Nome);
                    map[$"ug{ugZeroPad}_status"] = FormatValue(ug.StatusTexto);
                    map[$"ug{ugZeroPad}_status_texto"] = FormatValue(ug.StatusTexto); // Alias for RDO_CORPORATIVO
                    map[$"ug{ugZeroPad}_status_motivo"] = FormatValue(ug.Motivo);
                    map[$"ug{ugZeroPad}_status_retorno"] = FormatValue(ug.PrevisaoRetorno);
                    map[$"ug{ugZeroPad}_motivo"] = FormatValue(ug.Motivo); // Alias for RDO_CORPORATIVO
                    map[$"ug{ugZeroPad}_previsao_retorno"] = FormatValue(ug.PrevisaoRetorno); // Alias for RDO_CORPORATIVO
                    map[$"ug{ugZeroPad}_motivo_comb"] = FormatValue(ug.Motivo);
                    map[$"ug{ugZeroPad}_previsao_comb"] = FormatValue(ug.PrevisaoRetorno);

                    // Oil / Carter fields
                    map[$"ug{ugZeroPad}_carter_nivel"] = FormatValue(ug.CarterNivel);
                    map[$"ug{ugZeroPad}_carter_consumo"] = FormatValue(ug.CarterConsumo);
                    map[$"ug{ugZeroPad}_carter_relacao"] = FormatValue(ug.CarterRelacao);
                    map[$"ug{ugZeroPad}_carter_completado"] = FormatValue(ug.CarterCompletado);
                    map[$"ug{ugZeroPad}_carter_sloc"] = FormatValue(ug.CarterSloc);
                    map[$"ug{ugZeroPad}_carter_var"] = FormatValue(ug.CarterVar);

                    // Fallback de SFOC por UG (caso CombustiveisUg não venha populado neste fluxo)
                    sfocDiaByUgFromUgs[ugNumber] = FormatValue(ug.CombSfoc);
                    sfocAcumByUgFromUgs[ugNumber] = FormatValue(ug.CombSfocAcum);

                    if (!map.ContainsKey($"ug{ugZeroPad}_comb_sfoc") || map[$"ug{ugZeroPad}_comb_sfoc"] == "-")
                        map[$"ug{ugZeroPad}_comb_sfoc"] = sfocDiaByUgFromUgs[ugNumber];
                    if (!map.ContainsKey($"ug{ugZeroPad}_comb_sfoc_acum") || map[$"ug{ugZeroPad}_comb_sfoc_acum"] == "-")
                        map[$"ug{ugZeroPad}_comb_sfoc_acum"] = sfocAcumByUgFromUgs[ugNumber];

                    // Alias corporativo
                    if (!map.ContainsKey($"ug{ugZeroPad}_sfoc") || map[$"ug{ugZeroPad}_sfoc"] == "-")
                        map[$"ug{ugZeroPad}_sfoc"] = sfocDiaByUgFromUgs[ugNumber];
                    
                    if (i < 3) 
                        System.Diagnostics.Debug.WriteLine($"[DataInjectionService]   UG{ugZeroPad}: geracao={ug.Geracao}, carter_consumo={ug.CarterConsumo}");
                }
            }

            // Handle Separadores (20 separadoras)
            if (data.Separadores != null && data.Separadores.Count > 0)
            {
                System.Diagnostics.Debug.WriteLine($"[DataInjectionService] Mapeando {data.Separadores.Count} Separadores...");
                for (int i = 0; i < data.Separadores.Count; i++)
                {
                    var sep = data.Separadores[i];
                    int sepNumber = (sep.Id > 0 && sep.Id <= 99) ? sep.Id : (i + 1);
                    string sepZeroPad = sepNumber.ToString("D2");

                    map[$"sep{sepZeroPad}_horim"] = FormatValue(sep.Horimetro);
                    map[$"sep{sepZeroPad}_dia"] = FormatValue(sep.HorasDia);
                    map[$"sep{sepZeroPad}_mes"] = FormatValue(sep.HorasMes);
                    map[$"sep{sepZeroPad}_nome"] = FormatValue(sep.Nome);

                    // LOG: Amostragem de Separador
                    if (i < 3)
                        System.Diagnostics.Debug.WriteLine($"[DataInjectionService] SEP{sepZeroPad} Map: Horim={sep.Horimetro}, Dia={sep.HorasDia}");
                }
            }
            else
            {
                 System.Diagnostics.Debug.WriteLine($"[DataInjectionService] ALERTA: Lista Separadores VAZIA/NULA!");
            }

            // Handle Combustíveis por UG (20 UGs)
            var ptBrComb = CultureInfo.GetCultureInfo("pt-BR");
            decimal ParseCombValue(string? raw)
            {
                if (string.IsNullOrWhiteSpace(raw) || raw == "-") return 0m;
                return decimal.TryParse(raw, NumberStyles.Any, ptBrComb, out var parsed) ? parsed : 0m;
            }

            if (data.CombustiveisUg != null && data.CombustiveisUg.Count > 0)
            {
                System.Diagnostics.Debug.WriteLine($"[DataInjectionService] Mapeando {data.CombustiveisUg.Count} Combustíveis por UGs...");
                for (int i = 0; i < data.CombustiveisUg.Count; i++)
                {
                    var comb = data.CombustiveisUg[i];
                    int ugNumber = (comb.Id > 0 && comb.Id <= 99) ? comb.Id : (i + 1);
                    string ugZeroPad = ugNumber.ToString("D2");

                    var sfocDia = FormatValue(comb.Sfoc);
                    var sfocAcum = FormatValue(comb.SfocAcum);
                    if (sfocDia == "-" && sfocDiaByUgFromUgs.TryGetValue(ugNumber, out var sfocDiaUg) && !string.IsNullOrWhiteSpace(sfocDiaUg))
                        sfocDia = sfocDiaUg;
                    if (sfocAcum == "-" && sfocAcumByUgFromUgs.TryGetValue(ugNumber, out var sfocAcumUg) && !string.IsNullOrWhiteSpace(sfocAcumUg))
                        sfocAcum = sfocAcumUg;

                    map[$"ug{ugZeroPad}_comb_wois"] = FormatValue(comb.WoisSum);
                    map[$"ug{ugZeroPad}_comb_sfoc"] = sfocDia;
                    map[$"ug{ugZeroPad}_comb_medidor"] = FormatValue(comb.Medidor);
                    map[$"ug{ugZeroPad}_comb_sfoc_acum"] = sfocAcum;
                    map[$"ug{ugZeroPad}_comb_flux_acum"] = FormatValue(comb.Medidor);
                    map[$"ug{ugZeroPad}_comb_flux_media"] = FormatValue(comb.FluxAcum);

                    // Alias para template RDO_CORPORATIVO (seção 3.1)
                    map[$"ug{ugZeroPad}_medidor"] = FormatValue(comb.Medidor);
                    map[$"ug{ugZeroPad}_sfoc"] = sfocDia;
                    map[$"ug{ugZeroPad}_acum_medidor"] = FormatValue(comb.Medidor);
                    map[$"ug{ugZeroPad}_flux_media"] = FormatValue(comb.FluxAcum);

                    // LOG: Amostragem de Combustível
                    if (i < 3)
                        System.Diagnostics.Debug.WriteLine($"[DataInjectionService] UG{ugZeroPad} Comb: Wois={comb.WoisSum}, Sfoc={comb.Sfoc}");
                }

                                var totalCombWois = data.CombustiveisUg.Sum(c => ParseCombValue(c.WoisSum));
                                var totalCombMedidor = data.CombustiveisUg.Sum(c => ParseCombValue(c.Medidor));
                                var totalCombAcumMedidor = data.CombustiveisUg.Sum(c => ParseCombValue(c.FluxAcum));

                                var sfocValues = data.CombustiveisUg
                                    .Select(c => ParseCombValue(c.Sfoc))
                                    .Where(v => v > 0m)
                                    .ToList();

                                var sfocAcumValues = data.CombustiveisUg
                                    .Select(c => ParseCombValue(c.SfocAcum))
                                    .Where(v => v > 0m)
                                    .ToList();

                                var mediaSfoc = sfocValues.Count > 0 ? sfocValues.Average() : 0m;
                                var mediaSfocAcum = sfocAcumValues.Count > 0 ? sfocAcumValues.Average() : 0m;

                                map["total_comb_wois"] = totalCombWois.ToString("N2", ptBrComb);
                                map["total_comb_medidor"] = totalCombMedidor.ToString("N2", ptBrComb);
                                map["total_comb_acum_medidor"] = totalCombAcumMedidor.ToString("N2", ptBrComb);
                                map["total_comb_flux_acum"] = totalCombMedidor.ToString("N2", ptBrComb);
                                map["total_comb_flux_media"] = totalCombAcumMedidor.ToString("N2", ptBrComb);
                                map["total_sfoc"] = mediaSfoc > 0m ? mediaSfoc.ToString("N3", ptBrComb) : "-";
                                map["total_sfoc_acum"] = mediaSfocAcum > 0m ? mediaSfocAcum.ToString("N3", ptBrComb) : "-";
            }
            else
            {
                 System.Diagnostics.Debug.WriteLine($"[DataInjectionService] ALERTA: Lista CombustiveisUg VAZIA/NULA!");

                                 map["total_comb_wois"] = FormatValue(data.TotalCombWois);
                                 map["total_comb_medidor"] = FormatValue(data.TotalCombMedidor);
                                 map["total_comb_acum_medidor"] = "-";
                                 map["total_comb_flux_acum"] = FormatValue(data.TotalCombMedidor);
                                 map["total_comb_flux_media"] = "-";
                                 map["total_sfoc"] = "-";
                                 map["total_sfoc_acum"] = "-";
            }

            // Fallback robusto para total SFOC e SFOC acumulado quando CombustiveisUg estiver parcial/vazia.
            decimal ParseSfocString(string? raw)
            {
                if (string.IsNullOrWhiteSpace(raw) || raw == "-") return 0m;
                return decimal.TryParse(raw, NumberStyles.Any, ptBrComb, out var parsed) ? parsed : 0m;
            }

            if (!map.TryGetValue("total_sfoc", out var totalSfocValue) || string.IsNullOrWhiteSpace(totalSfocValue) || totalSfocValue == "-")
            {
                var sfocValores = sfocDiaByUgFromUgs.Values
                    .Select(ParseSfocString)
                    .Where(v => v > 0m)
                    .ToList();
                if (sfocValores.Count > 0)
                {
                    map["total_sfoc"] = sfocValores.Average().ToString("N3", ptBrComb);
                }
            }

            if (!map.TryGetValue("total_sfoc_acum", out var totalSfocAcumValue) || string.IsNullOrWhiteSpace(totalSfocAcumValue) || totalSfocAcumValue == "-")
            {
                var sfocAcumValores = sfocAcumByUgFromUgs.Values
                    .Select(ParseSfocString)
                    .Where(v => v > 0m)
                    .ToList();
                if (sfocAcumValores.Count > 0)
                {
                    map["total_sfoc_acum"] = sfocAcumValores.Average().ToString("N3", ptBrComb);
                }
            }

            // Último fallback para total_sfoc: usar indicador global quando disponível.
            if ((!map.TryGetValue("total_sfoc", out totalSfocValue) || string.IsNullOrWhiteSpace(totalSfocValue) || totalSfocValue == "-")
                && !string.IsNullOrWhiteSpace(data.FeederHfoSfoc) && data.FeederHfoSfoc != "-")
            {
                map["total_sfoc"] = FormatValue(data.FeederHfoSfoc);
            }

              // Alias de total para template RDO_CORPORATIVO (3.1)
              map["total_comb_consumido"] = FormatValue(data.TotalCombMedidor);

              // Alias para template RDO_CORPORATIVO (3.2 - FLUXÔMETRO GERAL)
              // OCB1 = HFO (Óleo Combustível Pesado tipo 1)
              map["ocb1_consumo"] = FormatValue(data.FeederHfoConsumo);
              map["ocb1_acum_mes"] = FormatValue(data.FeederHfoAcumMes);
              map["total_comb_hfo_consumido"] = FormatValue(data.TotalHfoConsumido);
              map["total_comb_lfo_diferenca"] = FormatValue(data.TotalLfoDiferenca);

              // Alias para total de energia líquida (resumo corporativo)
              map["total_energia_liquida_produzida"] = FormatValue(data.TotalGeracaoLiq);
              map["total_geracao_liq"] = FormatValue(data.TotalGeracaoLiq);

              // Alias para template RDO_CORPORATIVO (3.3 - ESTOQUE DE COMBUSTÍVEL)
              // HFO Tanque 1
              map["hfo_tq1_volume"] = FormatValue(data.HfoTq1Vol);
              map["hfo_tq1_final"] = FormatValue(data.HfoTq1WoisFinal);
              map["hfo_tq1_inicial"] = FormatValue(data.HfoTq1WoisInicial);
              
              // HFO Tanque 2
              map["hfo_tq2_volume"] = FormatValue(data.HfoTq2Vol);
              map["hfo_tq2_final"] = FormatValue(data.HfoTq2WoisFinal);
              map["hfo_tq2_inicial"] = FormatValue(data.HfoTq2WoisInicial);
              
              // HFO Tanque Intermediário
              map["hfo_tq_inter_lastro"] = FormatValue(data.HfoTqIntLastro);
              map["hfo_tq_inter_volume"] = FormatValue(data.HfoTqIntVol);
              map["hfo_tq_inter_final"] = FormatValue(data.HfoTqIntTotal);
              map["hfo_tq_inter_inicial"] = FormatValue(data.HfoTqIntInicial);
              
              // HFO Tanque Diário
              map["hfo_tq_diario_lastro"] = FormatValue(data.HfoTqDiaLastro);
              map["hfo_tq_diario_volume"] = FormatValue(data.HfoTqDiaVol);
              map["hfo_tq_diario_final"] = FormatValue(data.HfoTqDiaTotal);
              map["hfo_tq_diario_inicial"] = FormatValue(data.HfoTqDiaInicial);

              // HFO Tanques Principais (Lastro)
              map["hfo_tq1_lastro"] = FormatValue(data.HfoTq1Lastro);
              map["hfo_tq2_lastro"] = FormatValue(data.HfoTq2Lastro);
              
              // HFO Autonomia e Totais
              map["hfo_autonomia"] = FormatValue(data.TotalHfoAutonomiaDias);
              map["hfo_estoque_total_lastro"] = FormatValue(data.TotalHfoLastro);
              map["hfo_estoque_total_m3"] = FormatValue(data.TotalHfoVol);
              map["hfo_estoque_total_final"] = FormatValue(data.TotalHfoWoisFinal);
              map["hfo_estoque_total_inicial"] = FormatValue(data.TotalHfoWoisInicial);
              const double densidadeHfoTonPorM3 = 0.85;
              var ptBrTon = CultureInfo.GetCultureInfo("pt-BR");
              double ParseM3(string value)
              {
                  if (string.IsNullOrWhiteSpace(value) || value == "-") return 0d;
                  return double.TryParse(value, NumberStyles.Any, ptBrTon, out var parsed) ? parsed : 0d;
              }

              var totalHfoLastroM3 = ParseM3(data.TotalHfoLastro);
              double hfoEstoqueM3 = 0;
              if (!string.IsNullOrWhiteSpace(data.TotalHfoVol) && data.TotalHfoVol != "-")
              {
                  double.TryParse(data.TotalHfoVol, NumberStyles.Any, ptBrTon, out hfoEstoqueM3);
              }
              if (hfoEstoqueM3 <= 0 && !string.IsNullOrWhiteSpace(data.TotalHfoWoisFinal) && data.TotalHfoWoisFinal != "-")
              {
                  double.TryParse(data.TotalHfoWoisFinal, NumberStyles.Any, ptBrTon, out hfoEstoqueM3);
              }
              var totalHfoFinalM3 = ParseM3(data.TotalHfoWoisFinal);
              var totalHfoInicialM3 = ParseM3(data.TotalHfoWoisInicial);
              var totalHfoReguaM3 = ParseM3(data.TotalHfoRegua);
              var totalHfoReguaInicialM3 = ParseM3(data.TotalHfoReguaInicial);

              map["hfo_estoque_total_lastro_ton"] = totalHfoLastroM3 > 0
                  ? (totalHfoLastroM3 * densidadeHfoTonPorM3).ToString("N2", ptBrTon)
                  : "-";
              map["hfo_estoque_total_ton"] = hfoEstoqueM3 > 0
                  ? (hfoEstoqueM3 * densidadeHfoTonPorM3).ToString("N2", ptBrTon)
                  : "-";
              map["hfo_estoque_total_final_ton"] = totalHfoFinalM3 > 0
                  ? (totalHfoFinalM3 * densidadeHfoTonPorM3).ToString("N2", ptBrTon)
                  : "-";
              map["hfo_estoque_total_inicial_ton"] = totalHfoInicialM3 > 0
                  ? (totalHfoInicialM3 * densidadeHfoTonPorM3).ToString("N2", ptBrTon)
                  : "-";
              map["hfo_estoque_total_regua_ton"] = totalHfoReguaM3 > 0
                  ? (totalHfoReguaM3 * densidadeHfoTonPorM3).ToString("N2", ptBrTon)
                  : "-";
              map["hfo_estoque_total_regua_inicial_ton"] = totalHfoReguaInicialM3 > 0
                  ? (totalHfoReguaInicialM3 * densidadeHfoTonPorM3).ToString("N2", ptBrTon)
                  : "-";

              // Alias para novo template corporativo (autonomia e totais em ton)
              map["total_hfo_autonomia_d"] = FormatValue(data.TotalHfoAutonomiaDias);
              map["total_hfo_autonomia_display"] = FormatValue(data.TotalHfoAutonomiaDisplay);
              map["total_hfo_lastro_ton"] = map["hfo_estoque_total_lastro_ton"];
              map["total_hfo_vol_ton"] = map["hfo_estoque_total_ton"];
              map["total_hfo_wois_final_ton"] = map["hfo_estoque_total_final_ton"];
              map["total_hfo_wois_inicial_ton"] = map["hfo_estoque_total_inicial_ton"];
              map["total_hfo_regua_ton"] = map["hfo_estoque_total_regua_ton"];
              map["total_hfo_regua_inicial_ton"] = map["hfo_estoque_total_regua_inicial_ton"];

              // Alias semântico de IDs de tanques (compatibilidade durante migração hfo_tq* -> hfo_*_tk*)
              map["hfo_storage_tk_1_lastro"] = FormatValue(data.HfoTq1Lastro);
              map["hfo_storage_tk_1_vol"] = FormatValue(data.HfoTq1Vol);
              map["hfo_storage_tk_1_wois_final"] = FormatValue(data.HfoTq1WoisFinal);
              map["hfo_storage_tk_1_wois_inicial"] = FormatValue(data.HfoTq1WoisInicial);
              map["hfo_storage_tk_1_regua"] = FormatValue(data.HfoTq1Regua);
              map["hfo_storage_tk_1_regua_inicial"] = FormatValue(data.HfoTq1ReguaInicial);

              map["hfo_storage_tk_2_lastro"] = FormatValue(data.HfoTq2Lastro);
              map["hfo_storage_tk_2_vol"] = FormatValue(data.HfoTq2Vol);
              map["hfo_storage_tk_2_wois_final"] = FormatValue(data.HfoTq2WoisFinal);
              map["hfo_storage_tk_2_wois_inicial"] = FormatValue(data.HfoTq2WoisInicial);
              map["hfo_storage_tk_2_regua"] = FormatValue(data.HfoTq2Regua);
              map["hfo_storage_tk_2_regua_inicial"] = FormatValue(data.HfoTq2ReguaInicial);

              map["hfo_buffer_tk_lastro"] = FormatValue(data.HfoTqIntLastro);
              map["hfo_buffer_tk_vol"] = FormatValue(data.HfoTqIntVol);
              map["hfo_buffer_tk_total"] = FormatValue(data.HfoTqIntTotal);
              map["hfo_buffer_tk_inicial"] = FormatValue(data.HfoTqIntInicial);
              map["hfo_buffer_tk_regua_final"] = FormatValue(data.HfoTqIntReguaFinal);
              map["hfo_buffer_tk_regua_inicial"] = FormatValue(data.HfoTqIntReguaInicial);

              map["hfo_day_tk_lastro"] = FormatValue(data.HfoTqDiaLastro);
              map["hfo_day_tk_vol"] = FormatValue(data.HfoTqDiaVol);
              map["hfo_day_tk_total"] = FormatValue(data.HfoTqDiaTotal);
              map["hfo_day_tk_inicial"] = FormatValue(data.HfoTqDiaInicial);
              map["hfo_day_tk_regua_final"] = FormatValue(data.HfoTqDiaReguaFinal);
              map["hfo_day_tk_regua_inicial"] = FormatValue(data.HfoTqDiaReguaInicial);

              map["lfo_storage_tk_lastro"] = FormatValue(data.LfoTqLastro);
              map["lfo_storage_tk_vol"] = FormatValue(data.LfoTqVol);
              map["lfo_storage_tk_wois_final"] = FormatValue(data.LfoTqWoisFinal);
              map["lfo_storage_tk_wois_inicial"] = FormatValue(data.LfoTqWoisInicial);
              map["lfo_storage_tk_regua_final"] = FormatValue(data.LfoTqReguaFinal);
              map["lfo_storage_tk_regua_inicial"] = FormatValue(data.LfoTqReguaInicial);
              
              // Totais de Recebimento
              map["total_hfo_rec"] = FormatValue(data.TotalHfoRec);
              map["total_lfo_rec"] = FormatValue(data.Paa904LfoRec); // No RDO simplificado o total LFO é o item 904
              map["total_hfo_rec_nf"] = FormatValue(data.TotalHfoRecebimentoNf);
              map["total_hfo_recebimento_nf"] = FormatValue(data.TotalHfoRecebimentoNf); // Alias

              // Alias para novo template corporativo (recebimento por combustível)
              decimal ParseDec(string raw)
              {
                  if (string.IsNullOrWhiteSpace(raw) || raw == "-") return 0m;
                  return decimal.TryParse(raw, NumberStyles.Any, ptBrTon, out var parsed) ? parsed : 0m;
              }

              var hfoAcumMes = ParseDec(data.RecAcumulMesKgBalanca);
              if (hfoAcumMes <= 0m)
              {
                  hfoAcumMes = ParseDec(data.Paa901Acum) + ParseDec(data.Paa902Acum) + ParseDec(data.Paa903Acum) + ParseDec(data.Paa904Acum);
              }
              map["rec_acumul_mes_kg_balanca"] = hfoAcumMes > 0m ? hfoAcumMes.ToString("N2", ptBrTon) : "-";
              map["hfo_caminhoes_qtd_mes"] = FormatValue(data.HfoCaminhoesQtdMes == "-" ? data.HfoCaminhoesQtd : data.HfoCaminhoesQtdMes);
              map["lfo_caminhoes_qtd_mes"] = FormatValue(data.LfoCaminhoesQtdMes == "-" ? data.LfoCaminhoesQtd : data.LfoCaminhoesQtdMes);
              map["lo_caminhoes_qtd_mes"] = FormatValue(data.LoCaminhoesQtdMes == "-" ? data.LoCaminhoesQtd : data.LoCaminhoesQtdMes);
              map["lo_rec_dia_kg_balanca"] = FormatValue(data.LoRecDiaKgBalanca);
              map["lo_acumul_mes_kg_balanca"] = FormatValue(data.LoAcumulMesKgBalanca);
              map["borra_desc_dia_vol"] = FormatValue(data.BorraConsumo);
              map["borra_caminhoes_desc_qtd"] = FormatValue(data.BorraCaminhoesQtd);
              map["borra_caminhoes_qtd_dia"] = FormatValue(data.BorraTotalDescarregadoMes);
              map["borra_caminhoes_qtd_mes"] = FormatValue(data.BorraCaminhoesQtdMes == "-" ? data.BorraCaminhoesQtd : data.BorraCaminhoesQtdMes);
              map["lo_used_caminhoes_desc_qtd"] = FormatValue(data.LoUsedCaminhoesQtd);
              map["lo_used_caminhoes_qtd_dia"] = FormatValue(data.LoUsedTotalDescarregadoMes);
              map["lo_used_caminhoes_qtd_mes"] = FormatValue(data.LoUsedCaminhoesQtdMes == "-" ? data.LoUsedCaminhoesQtd : data.LoUsedCaminhoesQtdMes);

                            // Alias para template RDO_CORPORATIVO (4.1 ESTOQUE DE OLEO LUBRIFICANTE)
                            if (!map.TryGetValue("lub_novo_leitura_24", out var lub24Atual) || string.IsNullOrWhiteSpace(lub24Atual) || lub24Atual == "-")
                                map["lub_novo_leitura_24"] = FormatValue(data.LubNovoFinal);
                            if (!map.TryGetValue("lub_novo_leitura_00", out var lub00Atual) || string.IsNullOrWhiteSpace(lub00Atual) || lub00Atual == "-")
                                map["lub_novo_leitura_00"] = FormatValue(data.LubNovoInicial);

            // Add date fields (underscore format for {{}} replacement)
            map["data_extenso"] = data.DataExtenso;
            map["data_curta"] = data.DataCurta;
            map["data_anterior_curta"] = data.DataAnteriorCurta;
            map["DataExtenso"] = data.DataExtenso;
            map["DataCurta"] = data.DataCurta;
            map["DataAnteriorCurta"] = data.DataAnteriorCurta;
            
            // Add date fields (hyphenated format for id="..." regex injection)
            map["data-por-extenso"] = data.DataExtenso;
            map["data-atual"] = data.DataCurta;
            map["data-anterior"] = data.DataAnteriorCurta;

            // Add date fields (underscore format for {{data_por_extenso}} placeholders)
            map["data_por_extenso"] = data.DataExtenso;
            map["data_atual"] = data.DataCurta;
            map["data_anterior"] = data.DataAnteriorCurta;

            return map;
        }

        private HashSet<string> ExtractHtmlIds(string html)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(html))
                return ids;

            var matches = Regex.Matches(html, "id\\s*=\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
            foreach (Match m in matches)
            {
                if (m.Groups.Count < 2) continue;
                var id = m.Groups[1].Value?.Trim();
                if (!string.IsNullOrWhiteSpace(id))
                    ids.Add(id);
            }

            return ids;
        }

        /// <summary>
        /// Format a value for display in HTML (handle nulls, numbers, etc.)
        /// </summary>
        private string FormatValue(object value)
        {
            if (value == null)
                return "-";

            if (value is string raw)
            {
                string text = raw.Trim();
                if (string.IsNullOrEmpty(text) || text == "-")
                    return "-";

                return text;
            }

            if (double.TryParse(value.ToString(), out double numVal))
            {
                var ptBr = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
                bool isInteger = Math.Abs(numVal % 1) < 0.0001;
                return numVal.ToString(isInteger ? "N0" : "N2", ptBr);
            }

        string s = value.ToString();
            return s ?? "-";
        }

        /// <summary>
        /// Verifica se um determinado ID de HTML é esperado para o tipo de relatório selecionado.
        /// Isso ajuda a reduzir logs de erro falsos para campos que só existem em certos templates.
        /// </summary>
        private bool IsIdExpectedForReportType(string id, ReportType type)
        {
            // IDs de data são sempre esperados ou irrelevantes para logar erro
            if (id.Contains("data")) return false;

            switch (type)
            {
                case ReportType.StandardRDO:
                    // RDO Padrão foca em detalhes técnicos de cada UG (Ex: carter, separadoras)
                    if (id.Contains("carter") || id.StartsWith("sep")) return true;
                    // Detalhes técnicos de Ug
                    if (id.Contains("_comb_")) return true;
                    break;

                case ReportType.CorporateRDO:
                    // RDO Corporativo foca em resumo e status
                    if (id.EndsWith("_status") || id.EndsWith("_status_texto") || 
                        id.EndsWith("_motivo") || id.Contains("_previsao_")) return true;
                    if (id == "operacao_resumo" || id == "observacoes" || id.StartsWith("seg_")) return true;
                    break;
            }

            // Campos comuns a quase todos
            if (id.Contains("_geracao") || id.Contains("_pot_media") || id.StartsWith("total_")) return true;
            if (id.Contains("_medidor") || id.Contains("_consumo")) return true;

            return false;
        }

        /// <summary>
        /// Generate sample rendered HTML with test data for verification.
        /// Saves to file for inspection.
        /// </summary>
        public string GenerateSampleRenderForVerification(string templateHtml, RdoDto sampleData)
        {
            string injected = InjectDataIntoHtml(templateHtml, sampleData);
            
            // Add a debug header
            string debugHeader = $@"
<!-- DEBUG: Sample RDO Render for Verification -->
<!-- Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss} -->
<!-- Data Date: {sampleData.DataExtenso} -->
<!-- UGs Populated: {sampleData.Ugs.Count} -->
";
            
            // Insert debug header after <body> tag
            injected = injected.Replace("<body>", $"<body>{Environment.NewLine}{debugHeader}");
            
            return injected;
        }
    }
}
