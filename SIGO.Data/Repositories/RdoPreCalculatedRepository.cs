// ================================================================
// RdoPreCalculatedRepository.cs
// ================================================================
// Repositório que encapsula acesso às tabelas pré-calculadas
// Permite que o RdoDataPopulationService busque dados já prontos

using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace SIGO.Data.Repositories
{
    /// <summary>
    /// RdoPreCalculatedRepository: Acessa dados pré-calculados do banco
    /// Substitui queries complexas por SELECT simples
    /// 
    /// Padrão: Se tabela existe e tem dados, usa ela
    /// Se não existe (fallback), retorna null para código legado
    /// </summary>
    public class RdoPreCalculatedRepository
    {
        private readonly DatabaseManager _dbManager;

        public RdoPreCalculatedRepository(DatabaseManager dbManager)
        {
            _dbManager = dbManager;
        }

        /// <summary>
        /// Busca dados pré-calculados para uma data específica
        /// Retorna lista de UGs com deltas, acumulados, SFOC, etc já calculados
        /// </summary>
        public List<RdoPreCalculatedDto> GetForDate(DateTime date, bool isPreview = false)
        {
            try
            {
                var sql = @"
                    SELECT 
                        data_operacional,
                        ug_numero,
                        kwh_leitura,
                        kwh_anterior,
                        kwh_mes_inicio,
                        kwh_delta_dia,
                        kwh_acum_mes,
                        hmr_leitura,
                        hmr_anterior,
                        hmr_mes_inicio,
                        hmr_delta_dia,
                        hmr_acum_mes,
                        engine_starts_leitura,
                        engine_starts_anterior,
                        engine_starts_delta,
                        combustivel_delta_dia,
                        combustivel_acum_mes,
                        fluxometro_leitura,
                        oleo_delta_dia,
                        oleo_acum_mes,
                        lavagem_turbina,
                        is_preview,
                        is_from_import,
                        timestamp_atualizacao
                    FROM rdo_pre_calculated_daily
                    WHERE data_operacional = @date
                    AND is_preview = @preview
                    ORDER BY ug_numero";

                var dt = _dbManager.ExecuteQuery(sql, 
                    ("@date", date.Date.ToString("yyyy-MM-dd")),
                    ("@preview", isPreview ? 1 : 0)
                );

                var result = MapDataTableToList<RdoPreCalculatedDto>(dt);

                System.Diagnostics.Debug.WriteLine(
                    $"[RdoPreCalculatedRepository] Carregados {result.Count} registros " +
                    $"para {date:dd/MM/yyyy} (preview={isPreview})");

                return result;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[RdoPreCalculatedRepository] ERRO ao buscar dados: {ex.Message}");
                return new List<RdoPreCalculatedDto>();
            }
        }


        /// <summary>
        /// Busca resumo de combustíveis para uma data
        /// </summary>
        public RdoFuelSummaryDto? GetFuelSummaryForDate(DateTime date, bool isPreview = false)
        {
            try
            {
                if (!TableExists("rdo_fuel_daily_summary"))
                {
                    return null;
                }

                var sql = @"
                    SELECT 
                        data_operacional,
                        hfo_total_dia,
                        hfo_acum_mes,
                        hfo_wois_final,
                        hfo_wois_inicial,
                        hfo_regua_final,
                        hfo_regua_inicial,
                        lfo_total_dia,
                        lfo_acum_mes,
                        lfo_wois_final,
                        lfo_wois_inicial,
                        lfo_regua_final,
                        lfo_regua_inicial,
                        is_preview,
                        is_from_import
                    FROM rdo_fuel_daily_summary
                    WHERE data_operacional = @date
                    AND is_preview = @preview";

                var dt = _dbManager.ExecuteQuery(sql,
                    ("@date", date.Date.ToString("yyyy-MM-dd")),
                    ("@preview", isPreview ? 1 : 0)
                );

                if (dt.Rows.Count == 0) return null;

                var row = dt.Rows[0];
                var dateStr = row["data_operacional"]?.ToString();
                if (!DateTime.TryParse(dateStr ?? "", out var parsedDate))
                    return null;

                return new RdoFuelSummaryDto
                {
                    DataOperacional = parsedDate,
                    HfoTotalDia = GetDecimalFromRow(row, "hfo_total_dia"),
                    HfoAcumMes = GetDecimalFromRow(row, "hfo_acum_mes"),
                    HfoWoisFinal = GetDecimalFromRow(row, "hfo_wois_final"),
                    HfoWoisInicial = GetDecimalFromRow(row, "hfo_wois_inicial"),
                    HfoReguaFinal = GetDecimalFromRow(row, "hfo_regua_final"),
                    HfoReguaInicial = GetDecimalFromRow(row, "hfo_regua_inicial"),
                    LfoTotalDia = GetDecimalFromRow(row, "lfo_total_dia"),
                    LfoAcumMes = GetDecimalFromRow(row, "lfo_acum_mes"),
                    LfoWoisFinal = GetDecimalFromRow(row, "lfo_wois_final"),
                    LfoWoisInicial = GetDecimalFromRow(row, "lfo_wois_inicial"),
                    LfoReguaFinal = GetDecimalFromRow(row, "lfo_regua_final"),
                    LfoReguaInicial = GetDecimalFromRow(row, "lfo_regua_inicial"),
                    IsPreview = GetBoolFromRow(row, "is_preview"),
                    IsFromImport = GetBoolFromRow(row, "is_from_import")
                };
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[RdoPreCalculatedRepository] ERRO ao buscar combustível: {ex.Message}");
                return null!;
            }
        }

        /// <summary>
        /// Busca dados de óleo por UG para uma data
        /// </summary>
        public List<RdoOilSummaryDto> GetOilSummaryForDate(DateTime date, bool isPreview = false)
        {
            try
            {
                if (!TableExists("rdo_oil_daily_summary"))
                {
                    return new List<RdoOilSummaryDto>();
                }

                var sql = @"
                    SELECT 
                        data_operacional,
                        ug_numero,
                        quantidade_litros,
                        origem_oleo,
                        leitura_final,
                        leitura_anterior,
                        delta_leitura,
                        volume_visivel_final,
                        volume_visivel_anterior,
                        is_preview,
                        is_from_import
                    FROM rdo_oil_daily_summary
                    WHERE data_operacional = @date
                    AND is_preview = @preview
                    ORDER BY ug_numero";

                var dt = _dbManager.ExecuteQuery(sql,
                    ("@date", date.Date.ToString("yyyy-MM-dd")),
                    ("@preview", isPreview ? 1 : 0)
                );

                return MapDataTableToList<RdoOilSummaryDto>(dt);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[RdoPreCalculatedRepository] ERRO ao buscar óleo: {ex.Message}");
                return new List<RdoOilSummaryDto>();
            }
        }

        /// <summary>
        /// Busca SFOC e indicadores de eficiência
        /// </summary>
        public List<RdoSfocSummaryDto> GetSfocSummaryForDate(DateTime date, bool isPreview = false)
        {
            try
            {
                if (!TableExists("rdo_sfoc_daily_summary"))
                {
                    return new List<RdoSfocSummaryDto>();
                }

                var sql = @"
                    SELECT 
                        data_operacional,
                        ug_numero,
                        sfoc_dia,
                        sfoc_mes,
                        pci_combustivel,
                        pot_media_dia,
                        fator_capacidade_dia,
                        disponibilidade_dia,
                        is_preview,
                        is_from_import
                    FROM rdo_sfoc_daily_summary
                    WHERE data_operacional = @date
                    AND is_preview = @preview
                    ORDER BY ug_numero";

                var dt = _dbManager.ExecuteQuery(sql,
                    ("@date", date.Date.ToString("yyyy-MM-dd")),
                    ("@preview", isPreview ? 1 : 0)
                );

                return MapDataTableToList<RdoSfocSummaryDto>(dt);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[RdoPreCalculatedRepository] ERRO ao buscar SFOC: {ex.Message}");
                return new List<RdoSfocSummaryDto>();
            }
        }

        private decimal? TryParseDecimal(object? value)
        {
            if (value == null || value == DBNull.Value) return null;
            return decimal.TryParse(value.ToString(), out var result) ? result : (decimal?)null;
        }

        /// <summary>
        /// Insere ou atualiza dados pré-calculados para uma UG/data
        /// Chamado por triggers do BD ou pelo RdoDataPopulationService
        /// </summary>
        public void UpsertDaily(RdoPreCalculatedDto data)
        {
            try
            {
                var sql = @"
                    INSERT OR REPLACE INTO rdo_pre_calculated_daily
                    (data_operacional, ug_numero, is_preview,
                     kwh_leitura, kwh_anterior, kwh_mes_inicio,
                     kwh_delta_dia, kwh_acum_mes,
                     hmr_leitura, hmr_anterior, hmr_mes_inicio,
                     hmr_delta_dia, hmr_acum_mes,
                     engine_starts_leitura, engine_starts_anterior, engine_starts_delta,
                     combustivel_delta_dia, combustivel_acum_mes,
                     fluxometro_leitura,
                     oleo_delta_dia, oleo_acum_mes,
                     lavagem_turbina, is_from_import,
                     timestamp_criacao, timestamp_atualizacao)
                    VALUES
                    (@data, @ug, @preview,
                     @kwh_leitura, @kwh_anterior, @kwh_mes_inicio,
                     @kwh_delta_dia, @kwh_acum_mes,
                     @hmr_leitura, @hmr_anterior, @hmr_mes_inicio,
                     @hmr_delta_dia, @hmr_acum_mes,
                     @engine_starts_leitura, @engine_starts_anterior, @engine_starts_delta,
                     @combustivel_delta_dia, @combustivel_acum_mes,
                     @fluxometro_leitura,
                     @oleo_delta_dia, @oleo_acum_mes,
                     @lavagem_turbina, @is_from_import,
                     CURRENT_TIMESTAMP, CURRENT_TIMESTAMP)";

                _dbManager.ExecuteCommand(sql,
                    ("@data", data.DataOperacional.ToString("yyyy-MM-dd")),
                    ("@ug", data.UgNumero),
                    ("@preview", data.IsPreview ? 1 : 0),
                    ("@kwh_leitura", N(data.KwhLeitura)),
                    ("@kwh_anterior", N(data.KwhAnterior)),
                    ("@kwh_mes_inicio", N(data.KwhMesInicio)),
                    ("@kwh_delta_dia", N(data.KwhDeltaDia)),
                    ("@kwh_acum_mes", N(data.KwhAcumMes)),
                    ("@hmr_leitura", N(data.HmrLeitura)),
                    ("@hmr_anterior", N(data.HmrAnterior)),
                    ("@hmr_mes_inicio", N(data.HmrMesInicio)),
                    ("@hmr_delta_dia", N(data.HmrDeltaDia)),
                    ("@hmr_acum_mes", N(data.HmrAcumMes)),
                    ("@engine_starts_leitura", data.EngineStartsLeitura ?? (object)DBNull.Value),
                    ("@engine_starts_anterior", data.EngineStartsAnterior ?? (object)DBNull.Value),
                    ("@engine_starts_delta", data.EngineStartsDelta ?? (object)DBNull.Value),
                    ("@combustivel_delta_dia", N(data.CombustivelDeltaDia)),
                    ("@combustivel_acum_mes", N(data.CombustivelAcumMes)),
                    ("@fluxometro_leitura", N(data.FluxometroLeitura)),
                    ("@oleo_delta_dia", N(data.OleoDeltaDia)),
                    ("@oleo_acum_mes", N(data.OleoAcumMes)),
                    ("@lavagem_turbina", data.LavagemTurbina ?? (object)DBNull.Value),
                    ("@is_from_import", data.IsFromImport ? 1 : 0)
                );

                System.Diagnostics.Debug.WriteLine(
                    $"[RdoPreCalculatedRepository] Upsert sucesso: " +
                    $"UG-{data.UgNumero:D2} de {data.DataOperacional:dd/MM/yyyy}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[RdoPreCalculatedRepository] ERRO ao fazer upsert: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Verifica se tabela pré-calculada existe e tem dados para a data
        /// Usado para fallback: se não existir, usa modo legacy
        /// </summary>
        public bool HasCalculatedDataForDate(DateTime date)
        {
            try
            {
                var sql = "SELECT COUNT(*) FROM rdo_pre_calculated_daily WHERE data_operacional = @date";
                var result = _dbManager.ExecuteScalar(sql, ("@date", date.Date.ToString("yyyy-MM-dd")));
                return Convert.ToInt32(result ?? 0) > 0;
            }
            catch
            {
                return false;  // Se tabela não existe, retorna false
            }
        }

        public bool HasPreCalculatedTable()
        {
            try
            {
                var result = _dbManager.ExecuteScalar(
                    "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='rdo_pre_calculated_daily'");
                return Convert.ToInt32(result ?? 0) > 0;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Lista histórico mensal de uma UG
        /// Útil para visualizar comparativos
        /// </summary>
        public List<RdoMonthlySummaryDto> GetMonthlySummaryForUg(int ug, string month)
        {
            try
            {
                var sql = @"
                    SELECT 
                        data_operacional,
                        ug_numero,
                        kwh_acum_mes,
                        hmr_acum_mes,
                        combustivel_acum_mes,
                        oleo_acum_mes
                    FROM rdo_pre_calculated_daily
                    WHERE ug_numero = @ug
                    AND strftime('%Y-%m', data_operacional) = @month
                    AND is_preview = 0
                    ORDER BY data_operacional DESC";

                var dt = _dbManager.ExecuteQuery(sql,
                    ("@ug", ug),
                    ("@month", month)  // Formato: 2026-02
                );

                return MapDataTableToList<RdoMonthlySummaryDto>(dt);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[RdoPreCalculatedRepository] ERRO ao buscar histórico: {ex.Message}");
                return new List<RdoMonthlySummaryDto>();
            }
        }

        /// <summary>
        /// Assistente: Mapeia DataTable para List<T>
        /// </summary>
        private List<T> MapDataTableToList<T>(DataTable dt) where T : new()
        {
            var list = new List<T>();

            foreach (DataRow row in dt.Rows)
            {
                var obj = new T();
                var properties = typeof(T).GetProperties();

                foreach (var prop in properties)
                {
                    try
                    {
                        var columnName = ResolveColumnName(dt, prop.Name);
                        if (dt.Columns.Contains(columnName))
                        {
                            var value = row[columnName];
                            if (value != DBNull.Value)
                            {
                                // Conversões especiais
                                if (prop.PropertyType == typeof(bool) || prop.PropertyType == typeof(bool?))
                                {
                                    var boolValue = value is int intVal ? intVal != 0 : Convert.ToBoolean(value);
                                    prop.SetValue(obj, boolValue);
                                }
                                else if (prop.PropertyType == typeof(DateTime))
                                {
                                    var dtStr = value?.ToString() ?? "";
                                    if (DateTime.TryParse(dtStr, out var dt3))
                                        prop.SetValue(obj, dt3);
                                }
                                else if (prop.PropertyType == typeof(DateTime?))
                                {
                                    prop.SetValue(obj, DateTime.TryParse(value?.ToString() ?? "", out var dt2) ? dt2 : (DateTime?)null);
                                }
                                else if (prop.PropertyType == typeof(int?))
                                {
                                    prop.SetValue(obj, int.TryParse(value?.ToString() ?? "", out var intVal2) ? intVal2 : (int?)null);
                                }
                                else if (prop.PropertyType == typeof(decimal?))
                                {
                                    prop.SetValue(obj, decimal.TryParse(value?.ToString() ?? "", out var decVal) ? decVal : (decimal?)null);
                                }
                                else
                                {
                                    prop.SetValue(obj, Convert.ChangeType(value, prop.PropertyType));
                                }
                            }
                        }
                    }
                    catch { }
                }

                list.Add(obj);
            }

            return list;
        }

        private string ResolveColumnName(DataTable dt, string propertyName)
        {
            if (dt.Columns.Contains(propertyName))
                return propertyName;

            var snakeCase = string.Concat(
                propertyName.Select((ch, i) => i > 0 && char.IsUpper(ch) ? "_" + char.ToLowerInvariant(ch) : char.ToLowerInvariant(ch).ToString()));

            if (dt.Columns.Contains(snakeCase))
                return snakeCase;

            var normalizedProperty = propertyName.Replace("_", "", StringComparison.OrdinalIgnoreCase).ToLowerInvariant();
            foreach (DataColumn column in dt.Columns)
            {
                var normalizedColumn = column.ColumnName.Replace("_", "", StringComparison.OrdinalIgnoreCase).ToLowerInvariant();
                if (normalizedColumn == normalizedProperty)
                    return column.ColumnName;
            }

            return propertyName;
        }

        /// <summary>
        /// Assistente: Lê decimal nullable de DataRow
        /// </summary>
        private decimal? GetDecimalFromRow(DataRow row, string columnName)
        {
            try
            {
                if (row.Table.Columns.Contains(columnName) && row[columnName] != DBNull.Value)
                {
                    var val = row[columnName]?.ToString() ?? "";
                    return decimal.TryParse(val, out var result) ? result : (decimal?)null;
                }
            }
            catch { }
            return null;
        }

        private bool TableExists(string tableName)
        {
            try
            {
                var result = _dbManager.ExecuteScalar(
                    "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=@tableName",
                    ("@tableName", tableName));
                return Convert.ToInt32(result ?? 0) > 0;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Assistente: Lê bool de DataRow
        /// </summary>
        private bool GetBoolFromRow(DataRow row, string columnName)
        {
            try
            {
                if (row.Table.Columns.Contains(columnName) && row[columnName] != DBNull.Value)
                {
                    var val = row[columnName];
                    return val is int intVal ? intVal != 0 : Convert.ToBoolean(val);
                }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// Busca combustível/SFOC por UG para uma data
        /// </summary>
        public List<RdoFuelFluxPerGeneratorDto> GetFuelFluxPerGeneratorForDate(DateTime date, bool isPreview = false)
        {
            try
            {
                if (!TableExists("rdo_fuel_flux_per_generator"))
                {
                    return new List<RdoFuelFluxPerGeneratorDto>();
                }

                var sql = @"
                    SELECT 
                        data_operacional,
                        ug_numero,
                        wois_sum_dia,
                        sfoc_dia,
                        fluxometro_leitura_kg,
                        sfoc_acum_mes,
                        combustivel_acum_mes_kg,
                        is_preview,
                        is_from_import
                    FROM rdo_fuel_flux_per_generator
                    WHERE data_operacional = @date
                    AND is_preview = @preview
                    ORDER BY ug_numero";

                var dt = _dbManager.ExecuteQuery(sql,
                    ("@date", date.Date.ToString("yyyy-MM-dd")),
                    ("@preview", isPreview ? 1 : 0)
                );

                return MapDataTableToList<RdoFuelFluxPerGeneratorDto>(dt);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[RdoPreCalculatedRepository] ERRO ao buscar combustível por UG: {ex.Message}");
                return new List<RdoFuelFluxPerGeneratorDto>();
            }
        }

        /// <summary>
        /// Busca óleo/SLOC por UG para uma data
        /// </summary>
        public List<RdoOilConsumptionPerGeneratorDto> GetOilConsumptionPerGeneratorForDate(DateTime date, bool isPreview = false)
        {
            try
            {
                if (!TableExists("rdo_oil_consumption_per_generator"))
                {
                    return new List<RdoOilConsumptionPerGeneratorDto>();
                }

                var sql = @"
                    SELECT 
                        data_operacional,
                        ug_numero,
                        nivel_carter_cm,
                        var_carter_cm,
                        consumo_litros_dia,
                        relacao_l_kw,
                        completado_litros,
                        completado_litros_mes,
                        sloc_dia,
                        is_preview,
                        is_from_import
                    FROM rdo_oil_consumption_per_generator
                    WHERE data_operacional = @date
                    AND is_preview = @preview
                    ORDER BY ug_numero";

                var dt = _dbManager.ExecuteQuery(sql,
                    ("@date", date.Date.ToString("yyyy-MM-dd")),
                    ("@preview", isPreview ? 1 : 0)
                );

                return MapDataTableToList<RdoOilConsumptionPerGeneratorDto>(dt);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[RdoPreCalculatedRepository] ERRO ao buscar óleo por UG: {ex.Message}");
                return new List<RdoOilConsumptionPerGeneratorDto>();
            }
        }
        private static object N(decimal? v) => v.HasValue ? (object)(double)v.Value : DBNull.Value;
    }

    // ================================================================
    // DTOS (Data Transfer Objects)
    // ================================================================

    public class RdoFuelFluxPerGeneratorDto
    {
        public DateTime DataOperacional { get; set; }
        public int UgNumero { get; set; }
        public decimal? WoisSumDia { get; set; }
        public decimal? SfocDia { get; set; }
        public decimal? FluxometroLeituraKg { get; set; }
        public decimal? SfocAcumMes { get; set; }
        public decimal? CombustivelAcumMesKg { get; set; }
        public bool IsPreview { get; set; }
        public bool IsFromImport { get; set; }
    }

    public class RdoOilConsumptionPerGeneratorDto
    {
        public DateTime DataOperacional { get; set; }
        public int UgNumero { get; set; }
        public decimal? NivelCarterCm { get; set; }
        public decimal? VarCarterCm { get; set; }
        public decimal? ConsumoLitrosDia { get; set; }
        public decimal? RelacaoLKw { get; set; }
        public decimal? CompletadoLitros { get; set; }
        public decimal? CompletadoLitrosMes { get; set; }
        public decimal? SlocDia { get; set; }
        public bool IsPreview { get; set; }
        public bool IsFromImport { get; set; }
    }

    // ================================================================
    // DTOS (Data Transfer Objects)
    // ================================================================

    public class RdoPreCalculatedDto
    {
        public DateTime DataOperacional { get; set; }
        public int UgNumero { get; set; }

        // Leituras brutas
        public decimal? KwhLeitura { get; set; }
        public decimal? KwhAnterior { get; set; }
        public decimal? KwhMesInicio { get; set; }

        // Deltas
        public decimal? KwhDeltaDia { get; set; }
        public decimal? KwhAcumMes { get; set; }

        // Horímetro
        public decimal? HmrLeitura { get; set; }
        public decimal? HmrAnterior { get; set; }
        public decimal? HmrMesInicio { get; set; }
        public decimal? HmrDeltaDia { get; set; }
        public decimal? HmrAcumMes { get; set; }

        // Partidas
        public int? EngineStartsLeitura { get; set; }
        public int? EngineStartsAnterior { get; set; }
        public int? EngineStartsDelta { get; set; }

        // Combustível
        public decimal? CombustivelDeltaDia { get; set; }
        public decimal? CombustivelAcumMes { get; set; }
        public decimal? FluxometroLeitura { get; set; }

        // Óleo
        public decimal? OleoDeltaDia { get; set; }
        public decimal? OleoAcumMes { get; set; }

        // Lavagem
        public int? LavagemTurbina { get; set; }

        // Metadados
        public bool IsPreview { get; set; }
        public bool IsFromImport { get; set; }
        public DateTime TimestampAtualizacao { get; set; }
    }

    public class RdoFuelSummaryDto
    {
        public DateTime DataOperacional { get; set; }
        public decimal? HfoTotalDia { get; set; }
        public decimal? HfoAcumMes { get; set; }
        public decimal? HfoWoisFinal { get; set; }
        public decimal? HfoWoisInicial { get; set; }
        public decimal? HfoReguaFinal { get; set; }
        public decimal? HfoReguaInicial { get; set; }
        public decimal? LfoTotalDia { get; set; }
        public decimal? LfoAcumMes { get; set; }
        public decimal? LfoWoisFinal { get; set; }
        public decimal? LfoWoisInicial { get; set; }
        public decimal? LfoReguaFinal { get; set; }
        public decimal? LfoReguaInicial { get; set; }
        public bool IsPreview { get; set; }
        public bool IsFromImport { get; set; }
    }

    public class RdoOilSummaryDto
    {
        public DateTime DataOperacional { get; set; }
        public int UgNumero { get; set; }
        public decimal? QuantidadeLitros { get; set; }
        public string? OrigemOleo { get; set; }
        public decimal? LeituraFinal { get; set; }
        public decimal? LeituraAnterior { get; set; }
        public decimal? DeltaLeitura { get; set; }
        public decimal? VolumeVisivelFinal { get; set; }
        public decimal? VolumeVisivelAnterior { get; set; }
        public bool IsPreview { get; set; }
        public bool IsFromImport { get; set; }
    }

    public class RdoSfocSummaryDto
    {
        public DateTime DataOperacional { get; set; }
        public int UgNumero { get; set; }
        public decimal? SfocDia { get; set; }
        public decimal? SfocMes { get; set; }
        public decimal? PciCombustivel { get; set; }
        public decimal? PotMediaDia { get; set; }
        public decimal? FatorCapacidadeDia { get; set; }
        public decimal? DisponibilidadeDia { get; set; }
        public bool IsPreview { get; set; }
        public bool IsFromImport { get; set; }
    }

    public class RdoMonthlySummaryDto
    {
        public DateTime DataOperacional { get; set; }
        public int UgNumero { get; set; }
        public decimal? KwhAcumMes { get; set; }
        public decimal? HmrAcumMes { get; set; }
        public decimal? CombustivelAcumMes { get; set; }
        public decimal? OleoAcumMes { get; set; }
    }
}
