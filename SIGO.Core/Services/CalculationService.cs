using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SIGO.Core.Models.Dtos;

namespace SIGO.Core.Services
{
    /// <summary>
    /// CalculationService: converte dados brutos (RdoDto) em valores calculados
    /// usando regras mapeadas a partir das fórmulas Excel.
    /// Separação de responsabilidade: lógica de cálculo isolada, fácil de testar contra Excel.
    /// </summary>
    public class CalculationService
    {
        // Cultura pt-BR para parsing de números formatados como "1.933.949,60"
        private static readonly CultureInfo _ptBr = CultureInfo.GetCultureInfo("pt-BR");

        // Limite SFOC padrão para todas as UGs (300 kg/MWh agora padronizado)
        // Pode ser sobrescrito por configuração do repositório se disponível
        private double _defaultSfocLimit = 300.0;

        // Limite SFOC acumulado padrão para todas as UGs
        private double _defaultSfocAccumulatedLimit = 220.0;
        
        // Dicionário de limites SFOC por motor
        // Será carregado do repositório se disponível, senão usa valores padrão
        private Dictionary<int, double> _sfocLimitsByEngine;

        /// <summary>
        /// Construtor com suporte a injeção de dependência (opcional)
        /// </summary>
        public CalculationService()
        {
            InitializeSfocLimits(null, null);
        }

        /// <summary>
        /// Construtor com dicionário de limites SFOC configuráveis
        /// Permite usar limites diferentes do padrão (300 para todos)
        /// </summary>
        public CalculationService(Dictionary<int, double> sfocLimitsByEngine)
            : this(sfocLimitsByEngine, null)
        {
        }

        /// <summary>
        /// Construtor com limites SFOC por motor e limite SFOC acumulado padrão.
        /// </summary>
        public CalculationService(Dictionary<int, double> sfocLimitsByEngine, double? sfocAccumulatedLimit)
        {
            InitializeSfocLimits(sfocLimitsByEngine, sfocAccumulatedLimit);
        }

        private void InitializeSfocLimits(Dictionary<int, double>? sfocLimits, double? sfocAccumulatedLimit)
        {
            _defaultSfocAccumulatedLimit = sfocAccumulatedLimit.HasValue && sfocAccumulatedLimit.Value > 0
                ? sfocAccumulatedLimit.Value
                : 220.0;

            if (sfocLimits != null && sfocLimits.Count > 0)
            {
                try
                {
                    // Carrega limites fornecidos
                    _sfocLimitsByEngine = new Dictionary<int, double>(sfocLimits);
                    _defaultSfocLimit = sfocLimits.Values.FirstOrDefault();
                    System.Diagnostics.Debug.WriteLine($"[CalculationService] Limites SFOC carregados: padrão={_defaultSfocLimit} kg/MWh");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[CalculationService] AVISO: Erro ao carregar limites SFOC fornecidos: {ex.Message}. Usando valores padrão.");
                    InitializeDefaultLimits();
                }
            }
            else
            {
                InitializeDefaultLimits();
            }
        }

        private void InitializeDefaultLimits()
        {
            // Valores padrão: todas as UGs com limite de 300 kg/MWh
            _defaultSfocLimit = 300.0;
            _defaultSfocAccumulatedLimit = 220.0;
            _sfocLimitsByEngine = new Dictionary<int, double>();
            for (int i = 1; i <= 20; i++)
            {
                _sfocLimitsByEngine[i] = 300.0;
            }
        }

        /// <summary>
        /// Helper: parse string numérica no formato pt-BR ("1.933.949,60") para double.
        /// Retorna true se o parse teve sucesso.
        /// </summary>
        private static bool TryParsePtBr(string s, out double result)
        {
            if (string.IsNullOrWhiteSpace(s) || s == "-")
            {
                result = 0;
                return false;
            }
            return double.TryParse(s, NumberStyles.Any, _ptBr, out result);
        }

        /// <summary>
        /// Calcula todos os campos derivados para um relatório RDO.
        /// Modifica RdoDto in-place com totais, médias, SFOC, autonomia, etc.
        /// </summary>
        public void CalculateAllFields(RdoDto rdo)
        {
            if (rdo?.Ugs == null || rdo.Ugs.Count == 0)
                return;

            // 1. ENERGIA - Totais e médias de 20 UGs
            CalculateEnergyTotals(rdo);

            // 2. COMBUSTÍVEL - SFOC, totais, autonomia
            CalculateFuelMetrics(rdo);

            // 3. ÓLEO LUBRIFICANTE - consumo, SLOC, totals
            CalculateLubricantMetrics(rdo);

            // 3.1 ÓLEO: Recalcular Rel. (L/MWh) e SLOC usando geração real (PopulateEnergySection já calculou ug.Geracao)
            CalculateOilRatios(rdo);

            // 4. OUTRAS - consumo acumulado
            CalculateOtherMetrics(rdo);
        }

        /// <summary>
        /// 1.1 ENERGIA BRUTA: sum gerações, média partidas, pot média, acumulado mês
        /// 1.2 ENERGIA LÍQUIDA: subtema da bruta
        /// 1.3 ENERGIA CONSUMIDA: soma BAAs
        /// </summary>
        /// <summary>
        /// 1.1 ENERGIA BRUTA: sum gerações, média partidas, pot média, acumulado mês
        /// 1.2 ENERGIA LÍQUIDA: Bruta - Consumida
        /// 1.3 ENERGIA CONSUMIDA: soma BAAs
        /// </summary>
        private void CalculateEnergyTotals(RdoDto rdo)
        {
            // 1.1 ENERGIA BRUTA PRODUZIDA
            double totalGeracaoKwh = 0;
            double totalPotMediaKw = 0;
            double totalPartidas = 0;
            double totalAcumMesKwh = 0;
            int countUgsAtivos = 0; // Contagem de UGs com geração > 0

            foreach (var ug in rdo.Ugs)
            {
                if (TryParsePtBr(ug.Geracao, out var gen))
                {
                    totalGeracaoKwh += gen;
                    if (gen > 0) countUgsAtivos++;
                }
                if (TryParsePtBr(ug.PotMedia, out var potMedia))
                    totalPotMediaKw += potMedia;
                if (TryParsePtBr(ug.Partidas, out var part))
                    totalPartidas += part;
                if (TryParsePtBr(ug.AcumMes, out var acum))
                    totalAcumMesKwh += acum;
            }

            rdo.TotalGeracao = totalGeracaoKwh.ToString("N2", _ptBr);
            rdo.TotalPotMedia = totalPotMediaKw.ToString("N2", _ptBr);
            rdo.TotalPartidas = totalPartidas.ToString("N0", _ptBr);
            rdo.TotalAcumMes = totalAcumMesKwh.ToString("N2", _ptBr);
            rdo.MediaPartidas = (countUgsAtivos > 0) ? (totalPartidas / countUgsAtivos).ToString("N1", _ptBr) : 0d.ToString("N1", _ptBr);

            System.Diagnostics.Debug.WriteLine($"[CalculationService] Totais: Geracao={rdo.TotalGeracao}, PotMedia={rdo.TotalPotMedia}, Partidas={rdo.TotalPartidas}");

            // 1.3 ENERGIA CONSUMIDA - soma dos 4 BAAs (Calculada ANTES da líquida)
            double totalConsumoMwh = 0;
            foreach (var field in new[] { rdo.Baa901Consumo, rdo.Baa902Consumo, rdo.Baa903Consumo, rdo.Baa904Consumo })
            {
                if (TryParsePtBr(field, out var val))
                    totalConsumoMwh += val;
            }
            rdo.TotalConsumoMwh = totalConsumoMwh.ToString("N2", _ptBr);

            // 1.2 ENERGIA LÍQUIDA (Bruta - Consumida)
            // TotalGeracao é kWh. TotalConsumoMwh é MWh.
            // Convertendo Consumo para kWh:
            double totalConsumoKwh = totalConsumoMwh * 1000;
            
            double totalLiqKwh = totalGeracaoKwh - totalConsumoKwh;
            
            // Se der negativo (erro de leitura), zera.
            if (totalLiqKwh < 0) totalLiqKwh = 0;

            // RDO Excel: "GERAÇÃO LÍQ. (kWh/dia)".
            rdo.TotalGeracaoLiq = totalLiqKwh.ToString("N2", _ptBr);
            
            // Potencia Liquida Media (kW)
            double potLiq = totalLiqKwh / 24;
            rdo.TotalPotLiqMedia = potLiq.ToString("N2", _ptBr);
            
            // Acumulado Liquido: preserva valor previamente populado; se vazio, assume baseline 0.
            if (string.IsNullOrWhiteSpace(rdo.TotalAcumMesLiq) || rdo.TotalAcumMesLiq == "-")
            {
                rdo.TotalAcumMesLiq = 0d.ToString("N2", _ptBr);
            }
        }

        /// <summary>
        /// 2.1 COMBUSTÍVEL: calcula SFOC (Specific Fuel Oil Consumption) por UG com validação de limite
        /// 2.2 AUTONOMIA: estoque / consumo diário
        /// 2.3 ESTOQUE HFO: conversão volume em m³ × densidade 0.85
        /// </summary>
        private void CalculateFuelMetrics(RdoDto rdo)
        {
            // 2.1: Para cada UG, SFOC = combustível consumido (kg) / geração (kWh)
            // Com validação: se SFOC > limite do motor → "n/a"
            int activeEngines = 0;
            
            if (rdo.CombustiveisUg != null)
            {
                double totalCombKg = 0;
                foreach (var comb in rdo.CombustiveisUg)
                {
                    var ugIdx = comb.Id - 1;
                    bool isActive = false;
                    
                    if (ugIdx >= 0 && ugIdx < rdo.Ugs.Count)
                    {
                        if (TryParsePtBr(rdo.Ugs[ugIdx].Geracao, out var genKwh) && genKwh > 0)
                        {
                            isActive = true;
                        }
                    }

                    if (isActive) activeEngines++;

                    // Calcular SFOC usando a nova fórmula com validação de limite
                    if (TryParsePtBr(comb.WoisSum, out var wois) && wois > 0)
                    {
                        totalCombKg += wois;
                        
                        if (ugIdx >= 0 && ugIdx < rdo.Ugs.Count)
                        {
                            if (TryParsePtBr(rdo.Ugs[ugIdx].Geracao, out var genKwh) && genKwh > 0)
                            {
                                // Usar nova função com validação de limite
                                comb.Sfoc = CalculateSfocWithValidation(comb.Id, wois, genKwh);
                                
                                System.Diagnostics.Debug.WriteLine(
                                    $"[CalculationService] SFOC Motor {comb.Id}: {wois}kg / {genKwh}kWh = {comb.Sfoc}");
                            }
                            else
                            {
                                comb.Sfoc = "-";
                            }
                        }
                    }
                    else
                    {
                        comb.Sfoc = "-";
                    }
                }
                rdo.TotalCombMedidor = totalCombKg > 0 ? totalCombKg.ToString("N2", _ptBr) : "-";
                
                System.Diagnostics.Debug.WriteLine(
                    $"[CalculationService] Combustível Total: {rdo.TotalCombMedidor}, Motores Ativos: {activeEngines}");
            }

            // 2.2 AUTONOMIA: calculo movido para o preenchimento do RDO.
            // Evita sobrescrever a autonomia calculada pela regra de Vol s/ lastro.
            if (string.IsNullOrWhiteSpace(rdo.TotalHfoAutonomia) || rdo.TotalHfoAutonomia == "-")
            {
                double totalHfoM3 = 0;
                if (TryParsePtBr(rdo.HfoTq1Vol, out var tq1)) totalHfoM3 += tq1;
                if (TryParsePtBr(rdo.HfoTq2Vol, out var tq2)) totalHfoM3 += tq2;
                if (TryParsePtBr(rdo.HfoTqIntVol, out var tqInt)) totalHfoM3 += tqInt;
                if (TryParsePtBr(rdo.HfoTqDiaVol, out var tqDia)) totalHfoM3 += tqDia;

                double consumoDiario_kg = 0;
                if (TryParsePtBr(rdo.FeederHfoConsumo, out var hfoConsumo))
                    consumoDiario_kg += hfoConsumo;
                if (TryParsePtBr(rdo.TotalHfoConsumido, out var totalHfoConsumido))
                    consumoDiario_kg += totalHfoConsumido;

                if (consumoDiario_kg <= 0 && activeEngines > 0)
                    consumoDiario_kg = activeEngines * 42.0;

                rdo.TotalHfoAutonomia = CalculateFuelAutonomy(totalHfoM3, 0, consumoDiario_kg);
                rdo.TotalHfoAutonomiaDisplay = rdo.TotalHfoAutonomia;

                if (TryParsePtBr(rdo.TotalHfoAutonomia, out var autonomiaHoras) && autonomiaHoras >= 0)
                {
                    rdo.TotalHfoAutonomiaDias = (autonomiaHoras / 24.0).ToString("N2", _ptBr);
                }
                else
                {
                    rdo.TotalHfoAutonomiaDias = "-";
                }

                System.Diagnostics.Debug.WriteLine(
                    $"[CalculationService] Autonomia HFO (fallback): Estoque={totalHfoM3}m³, Consumo={consumoDiario_kg}kg/dia → {rdo.TotalHfoAutonomia}");
            }
        }

        /// <summary>
        /// 3.3 ÓLEO LUBRIFICANTE: calcula consumo por carter (cm→L), SLOC (L / MWh)
        /// Conversão: 66 litros/cm de variação
        /// SLOC = Consumo Total (L) / Geração Total (MWh)
        /// </summary>
        private void CalculateLubricantMetrics(RdoDto rdo)
        {
            double totalLubConsumed_L = 0;

            // Calcular consumo de todos os UGs com carter data
            if (rdo.Ugs != null)
            {
                foreach (var ug in rdo.Ugs)
                {
                    // IMPORTANTE: Não sobrescrever CarterConsumo se já foi calculado por PopulateOilSection
                    // PopulateOilSection calcula baseado em reposição (método mais preciso)
                    // CalculationService só deveria calcular como fallback se não houver dados de reposição
                    if (ug.CarterConsumo == "-")
                    {
                        // Recuperar variação de carter (cm) - apenas se não há consumo calculado
                        if (TryParsePtBr(ug.CarterVar, out var carterVar_cm))
                        {
                            // Converter cm → litros usando fórmula Excel (fallback)
                            var consumoL_str = CalculateOilConsumptionFromCarter(carterVar_cm);
                            
                            // Salvar resultado no UG apenas como fallback
                            ug.CarterConsumo = consumoL_str;
                            
                            // Log para debug
                            System.Diagnostics.Debug.WriteLine(
                                $"[CalculationService] UG{ug.Id}: Carter={carterVar_cm}cm → {consumoL_str}L (FALLBACK)");
                        }
                    }
                    else
                    {
                        // CarterConsumo já foi calculado por PopulateOilSection - respeitar esse valor
                        System.Diagnostics.Debug.WriteLine(
                            $"[CalculationService] UG{ug.Id}: CarterConsumo={ug.CarterConsumo} (PRESERVADO de PopulateOilSection)");
                    }
                    
                    // Acumular total para SLOC
                    if (TryParsePtBr(ug.CarterConsumo, out var consumoL))
                        totalLubConsumed_L += consumoL;
                }
            }

            // Calcular SLOC: Consumo Total (L) / Geração Total (MWh)
            if (TryParsePtBr(rdo.TotalGeracao, out var gen_kwh) && gen_kwh > 0)
            {
                double totalGen_mwh = gen_kwh / 1000.0;
                double sloc = totalLubConsumed_L / totalGen_mwh;  // L/MWh
                rdo.TotalLubSloc = sloc > 0 ? sloc.ToString("N4", _ptBr) : "-";
                
                System.Diagnostics.Debug.WriteLine(
                    $"[CalculationService] SLOC: {totalLubConsumed_L}L / {totalGen_mwh}MWh = {rdo.TotalLubSloc} L/MWh");
            }
            else
            {
                rdo.TotalLubSloc = "-";
            }

            rdo.TotalLubConsumido = totalLubConsumed_L > 0 ? totalLubConsumed_L.ToString("N2", _ptBr) : "-";
        }

        /// <summary>
        /// NOVO: Recalcula Rel. (L/MWh) e SLOC por UG usando geração real
        /// Depois que PopulateEnergySection já calculou ug.Geracao e ug.AcumMes
        /// Rel. (L/MWh) = Consumo Óleo dia (L) / Geração dia (MWh)
        /// SLOC L/MWh = Consumo Acumulado mês (L) / Geração Acumulada mês (MWh)
        /// </summary>
        private void CalculateOilRatios(RdoDto rdo)
        {
            if (rdo?.Ugs == null) return;

            foreach (var ug in rdo.Ugs)
            {
                // REL. (L/MWh) = Consumo do dia / Geração do dia em MWh
                if (TryParsePtBr(ug.CarterConsumo, out var consumo_L) && TryParsePtBr(ug.Geracao, out var geracao_kWh))
                {
                    if (consumo_L > 0 && geracao_kWh > 0)
                    {
                        double geracao_MWh = geracao_kWh / 1000.0;
                        double rel = consumo_L / geracao_MWh;
                        ug.CarterRelacao = rel.ToString("F4", _ptBr);
                        System.Diagnostics.Debug.WriteLine(
                            $"[CalculationService] UG{ug.Id}: Rel=(L/MWh) = {consumo_L}L / {geracao_MWh}MWh = {ug.CarterRelacao}");
                    }
                    else
                    {
                        ug.CarterRelacao = "0,0000";
                    }
                }
                else
                {
                    ug.CarterRelacao = "0,0000";
                }

                // SLOC L/MWh ACUMULADO = Consumo Acumulado mês (L) / Geração Acumulada mês (MWh)
                if (TryParsePtBr(ug.CarterCompletado, out var consumo_acum_L) && TryParsePtBr(ug.AcumMes, out var geracao_acum_kWh))
                {
                    if (consumo_acum_L > 0 && geracao_acum_kWh > 0)
                    {
                        double geracao_acum_MWh = geracao_acum_kWh / 1000.0;
                        double sloc = consumo_acum_L / geracao_acum_MWh;
                        ug.CarterSloc = sloc.ToString("F4", _ptBr);
                        System.Diagnostics.Debug.WriteLine(
                            $"[CalculationService] UG{ug.Id}: SLOC=(L/MWh) = {consumo_acum_L}L / {geracao_acum_MWh}MWh = {ug.CarterSloc}");
                    }
                    else
                    {
                        ug.CarterSloc = "0,0000";
                    }
                }
                else
                {
                    ug.CarterSloc = "0,0000";
                }
            }
        }

        /// <summary>
        /// 4. OUTRAS INFORMAÇÕES: consumo acumulado de osmose, borra, óleo usado
        /// </summary>
        private void CalculateOtherMetrics(RdoDto rdo)
        {
            if (TryParsePtBr(rdo.OsmoseFinal, out var osmFinal) && TryParsePtBr(rdo.OsmoseInicial, out var osmInicial))
                rdo.OsmoseConsumo = (osmFinal - osmInicial).ToString("N3", _ptBr);

            if (TryParsePtBr(rdo.BorraFinal, out var borraFinal) && TryParsePtBr(rdo.BorraInicial, out var borraInicial))
                rdo.BorraConsumo = (borraFinal - borraInicial).ToString("N3", _ptBr);

            if (TryParsePtBr(rdo.OleoUsadoFinal, out var oleoFinal) && TryParsePtBr(rdo.OleoUsadoInicial, out var oleoInicial))
                rdo.OleoUsadoConsumo = (oleoFinal - oleoInicial).ToString("N3", _ptBr);
        }

        /// <summary>
        /// NOVO: Calcula SFOC com validação de limite por motor (FÓRMULA EXCEL)
        /// SFOC = (Fluxômetro_Consumo × 1000) / Geração_kWh
        /// Se SFOC > Limite do Motor → retorna "n/a"
        /// Se há erro (divisão por zero) → retorna "n/a"
        /// <summary>
        /// Calcula SFOC (Specific Fuel Oil Consumption) com validação de limite.
        /// 
        /// Modos:
        /// - isAccumulated = false: usa limite diário configurável (padrão 300 kg/MWh)
        /// - isAccumulated = true: usa limite acumulado configurável (padrão 300 kg/MWh - agora padronizado)
        /// </summary>
        public string CalculateSfocWithValidation(int engineId, double fluxometroConsumoKg, double geracaoKwh, bool isAccumulated = false)
        {
            // Validações de entrada
            if (!_sfocLimitsByEngine.ContainsKey(engineId))
                return "n/a";

            if (geracaoKwh <= 0 || fluxometroConsumoKg < 0)
                return "n/a";

            try
            {
                // SFOC = (Consumo em kg × 1000) / Geração em kWh
                // = Consumo em g/kWh = Consumo em kg/MWh
                double sfoc_kg_per_mwh = (fluxometroConsumoKg * 1000.0) / geracaoKwh;

                // Obter limite específico conforme tipo de cálculo
                double limit = isAccumulated
                    ? _defaultSfocAccumulatedLimit
                    : _sfocLimitsByEngine[engineId];

                if (sfoc_kg_per_mwh > limit)
                    return "n/a";

                return sfoc_kg_per_mwh.ToString("N3", _ptBr);
            }
            catch
            {
                return "n/a";
            }
        }

        /// <summary>
        /// Calcula Consumo de Óleo Lubrificante (Litros) a partir da variação em cm.
        /// Retorna string formatada.
        /// </summary>
        public string CalculateOilConsumptionFromCarter(double carterVarCm)
        {
            const double litersPerCm = 66.0; // Padrão Excel: 66 L/cm

            // Se variação é positiva (enchimento) ou zero, consumo = "-"
            if (carterVarCm >= 0)
                return "-";

            // Se variação é negativa (consumo), multiply por 66
            // Consumo é positivo, então tomamos valor absoluto da variação negativa
            double consumoL = Math.Abs(carterVarCm) * litersPerCm;
            return consumoL > 0 ? consumoL.ToString("N2", _ptBr) : "-";
        }

        /// <summary>
        /// Calcula SLOC (Specific Lubricant Oil Consumption) = Consumo (L) / Geração (MWh)
        /// </summary>
        public string CalculateSLOC(double oilConsumedLitres, double energyGeneratedKwh)
        {
             if (energyGeneratedKwh <= 0) return "-";
             
             double energyMwh = energyGeneratedKwh / 1000.0;
             if (energyMwh <= 0) return "-";

             double sloc = oilConsumedLitres / energyMwh;
             return sloc.ToString("N4", _ptBr);
        }

        /// <summary>
        /// Calcula Autonomia de Combustível (Dias ou Horas)
        /// Autonomia (Horas) = Estoque (kg) / Consumo Médio (kg/h)
        /// </summary>
        public string CalculateFuelAutonomy(double estoqueTotalM3, double densidadeKgM3, double consumoDiarioKg)
        {
            if (consumoDiarioKg <= 0) return "-";
            if (estoqueTotalM3 <= 0) return "0,0";

            try
            {
                // Estoque em KG
                double estoqueKg = estoqueTotalM3 * densidadeHfo; // 850 kg/m3

                // Consumo Hora
                double consumoHora = consumoDiarioKg / 24.0;
                
                if (consumoHora <= 0) return "-";

                double autonomiaHoras = estoqueKg / consumoHora;
                return autonomiaHoras.ToString("N1", _ptBr) + " h";
            }
            catch
            {
                return "-";
            }
        }
        
        // Densidade padrão HFO
        private const double densidadeHfo = 850.0;


        /// <summary>
        /// Valida se todos os campos críticos estão preenchidos.
        /// Retorna lista de campos faltantes para logging/alertas.
        /// </summary>
        public List<string> ValidateRdo(RdoDto rdo)
        {
            var missing = new List<string>();

            if (rdo == null)
                return new List<string> { "RdoDto is null" };

            if (rdo.Ugs == null || rdo.Ugs.Count < 20)
                missing.Add($"UGs: esperado 20, tem {rdo.Ugs?.Count ?? 0}");

            if (rdo.Separadores == null || rdo.Separadores.Count < 20)
                missing.Add($"Separadores: esperado 20, tem {rdo.Separadores?.Count ?? 0}");

            if (string.IsNullOrEmpty(rdo.TotalGeracao) || rdo.TotalGeracao == "-")
                missing.Add("TotalGeracao não calculado");

            return missing;
        }
    }
}
