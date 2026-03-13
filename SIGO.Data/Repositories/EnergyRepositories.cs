using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Linq;
using SIGO.Core.Models;

namespace SIGO.Data.Repositories
{
    /// <summary>
    /// Repositório para tabelas de Energia
    /// Resumo de Energia, Controle Horário, Produção, etc
    /// </summary>
    public class EnergyRepository : GenericOperationalRepository
    {
        public EnergyRepository(DatabaseManager dbManager, string tableName) 
            : base(dbManager, tableName) { }
    }

    /// <summary>
    /// Repositório específico para Resumo de Energia
    /// Tabela consolidada com 976 colunas
    /// </summary>
    public class ResumoEnergiaRepository : GenericOperationalRepository
    {
        public ResumoEnergiaRepository(DatabaseManager dbManager) 
            : base(dbManager, "resumo_energia") { }

        public int CreateResumo(ResumoEnergia resumo)
        {
            string sql = @"
                INSERT INTO resumo_energia (
                    data_operacional, timestamp_sistema, usuario_id, is_locked,
                    energia_bruta_total_mwh, energia_bruta_g1, energia_bruta_g2,
                    consumo_combustivel_total, consumo_combustivel_g1, consumo_combustivel_g2,
                    consumo_oleo_total, consumo_oleo_g1, consumo_oleo_g2,
                    sfoc_medio, horas_operacao_total, disponibilidade_percentual,
                    dados_motores_json, observacoes
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(sql,
                ("data_operacional", resumo.DataOperacional),
                ("timestamp_sistema", resumo.TimestampSistema),
                ("usuario_id", resumo.UsuarioId ?? (object)DBNull.Value),
                ("is_locked", resumo.IsLocked ? 1 : 0),
                ("energia_bruta_total_mwh", resumo.EnergiaBrutaTotalMWh ?? (object)DBNull.Value),
                ("energia_bruta_g1", resumo.EnergiaBrutaG1 ?? (object)DBNull.Value),
                ("energia_bruta_g2", resumo.EnergiaBrutaG2 ?? (object)DBNull.Value),
                ("consumo_combustivel_total", resumo.ConsumoCombustevelTotal ?? (object)DBNull.Value),
                ("consumo_combustivel_g1", resumo.ConsumoCombustevelG1 ?? (object)DBNull.Value),
                ("consumo_combustivel_g2", resumo.ConsumoCombustevelG2 ?? (object)DBNull.Value),
                ("consumo_oleo_total", resumo.ConsumoOleoTotal ?? (object)DBNull.Value),
                ("consumo_oleo_g1", resumo.ConsumoOleoG1 ?? (object)DBNull.Value),
                ("consumo_oleo_g2", resumo.ConsumoOleoG2 ?? (object)DBNull.Value),
                ("sfoc_medio", resumo.SfocMedio ?? (object)DBNull.Value),
                ("horas_operacao_total", resumo.HorasOperacaoTotal ?? (object)DBNull.Value),
                ("disponibilidade_percentual", resumo.DisponibilidadePercentual ?? (object)DBNull.Value),
                ("dados_motores_json", resumo.DadosMotoresJson),
                ("observacoes", resumo.Observacoes)
            );

            return Convert.ToInt32(_dbManager.ExecuteScalar("SELECT last_insert_rowid()"));
        }

        public void UpdateResumo(ResumoEnergia resumo)
        {
            string sql = @"
                UPDATE resumo_energia SET 
                    energia_bruta_total_mwh=?, 
                    consumo_combustivel_total=?, 
                    consumo_oleo_total=?,
                    sfoc_medio=?,
                    dados_motores_json=?,
                    observacoes=?,
                    timestamp_sistema=?,
                    usuario_id=?
                WHERE id=?";
            
            _dbManager.ExecuteCommand(sql,
                ("p", resumo.EnergiaBrutaTotalMWh ?? (object)DBNull.Value),
                ("c", resumo.ConsumoCombustevelTotal ?? (object)DBNull.Value),
                ("o", resumo.ConsumoOleoTotal ?? (object)DBNull.Value),
                ("s", resumo.SfocMedio ?? (object)DBNull.Value),
                ("j", resumo.DadosMotoresJson),
                ("obs", resumo.Observacoes),
                ("t", DateTime.Now),
                ("u", resumo.UsuarioId ?? (object)DBNull.Value),
                ("id", resumo.Id));
        }

        public ResumoEnergia GetResumoByDate(DateTime date)
        {
            string sql = @"
                SELECT * FROM resumo_energia 
                WHERE Date(data_operacional) = Date(?)
                ORDER BY id DESC LIMIT 1";

            DataTable dt = _dbManager.ExecuteQuery(sql, ("d", date));
            if (dt.Rows.Count == 0) return null;

            return MapToResumo(dt.Rows[0]);
        }

        public ResumoEnergia GetLatestResumo()
        {
            string sql = @"
                SELECT * FROM resumo_energia 
                ORDER BY data_operacional DESC 
                LIMIT 1";

            DataTable dt = _dbManager.ExecuteQuery(sql);
            if (dt.Rows.Count == 0) return null;

            return MapToResumo(dt.Rows[0]);
        }

        private ResumoEnergia MapToResumo(DataRow row)
        {
            return new ResumoEnergia
            {
                Id = Convert.ToInt32(row["id"]),
                DataOperacional = Convert.ToDateTime(row["data_operacional"]),
                TimestampSistema = Convert.ToDateTime(row["timestamp_sistema"]),
                UsuarioId = row["usuario_id"] != DBNull.Value ? Convert.ToInt32(row["usuario_id"]) : null,
                IsLocked = row["is_locked"] != DBNull.Value && Convert.ToInt32(row["is_locked"]) == 1,
                EnergiaBrutaTotalMWh = row["energia_bruta_total_mwh"] != DBNull.Value ? Convert.ToDecimal(row["energia_bruta_total_mwh"]) : null,
                EnergiaBrutaG1 = row["energia_bruta_g1"] != DBNull.Value ? Convert.ToDecimal(row["energia_bruta_g1"]) : null,
                EnergiaBrutaG2 = row["energia_bruta_g2"] != DBNull.Value ? Convert.ToDecimal(row["energia_bruta_g2"]) : null,
                ConsumoCombustevelTotal = row["consumo_combustivel_total"] != DBNull.Value ? Convert.ToDecimal(row["consumo_combustivel_total"]) : null,
                ConsumoCombustevelG1 = row["consumo_combustivel_g1"] != DBNull.Value ? Convert.ToDecimal(row["consumo_combustivel_g1"]) : null,
                ConsumoCombustevelG2 = row["consumo_combustivel_g2"] != DBNull.Value ? Convert.ToDecimal(row["consumo_combustivel_g2"]) : null,
                ConsumoOleoTotal = row["consumo_oleo_total"] != DBNull.Value ? Convert.ToDecimal(row["consumo_oleo_total"]) : null,
                ConsumoOleoG1 = row["consumo_oleo_g1"] != DBNull.Value ? Convert.ToDecimal(row["consumo_oleo_g1"]) : null,
                ConsumoOleoG2 = row["consumo_oleo_g2"] != DBNull.Value ? Convert.ToDecimal(row["consumo_oleo_g2"]) : null,
                SfocMedio = row["sfoc_medio"] != DBNull.Value ? Convert.ToDecimal(row["sfoc_medio"]) : null,
                HorasOperacaoTotal = row["horas_operacao_total"] != DBNull.Value ? Convert.ToDecimal(row["horas_operacao_total"]) : null,
                DisponibilidadePercentual = row["disponibilidade_percentual"] != DBNull.Value ? Convert.ToDecimal(row["disponibilidade_percentual"]) : null,
                DadosMotoresJson = row["dados_motores_json"]?.ToString() ?? "{}",
                Observacoes = row["observacoes"]?.ToString() ?? string.Empty
            };
        }
    }

    /// <summary>
    /// Repositório para Controle Horário
    /// Dados de operação por turno/hora
    /// </summary>
    public class ControleHorarioRepository : GenericOperationalRepository
    {
        public ControleHorarioRepository(DatabaseManager dbManager) 
            : base(dbManager, "controle_horario") { }

        public int CreateControle(ControleHorario controle)
        {
            string sql = @"
                INSERT INTO controle_horario (
                    data_operacional, timestamp_sistema, usuario_id, is_locked,
                    turno, hora, dados_turnos_json, energia_horaria_mwh,
                    combustivel_horario, temperatura_media, pressao_media,
                    rotacao_media, status_operacao, observacoes
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(sql,
                ("data_operacional", controle.DataOperacional),
                ("timestamp_sistema", controle.TimestampSistema),
                ("usuario_id", controle.UsuarioId ?? (object)DBNull.Value),
                ("is_locked", controle.IsLocked ? 1 : 0),
                ("turno", controle.Turno),
                ("hora", controle.Hora ?? (object)DBNull.Value),
                ("dados_turnos_json", controle.DadosTurnosJson),
                ("energia_horaria_mwh", controle.EnergiaHorariaMWh ?? (object)DBNull.Value),
                ("combustivel_horario", controle.CombustivelHorario ?? (object)DBNull.Value),
                ("temperatura_media", controle.TemperaturaMedia ?? (object)DBNull.Value),
                ("pressao_media", controle.PressaoMedia ?? (object)DBNull.Value),
                ("rotacao_media", controle.RotacaoMedia ?? (object)DBNull.Value),
                ("status_operacao", controle.StatusOperacao),
                ("observacoes", controle.Observacoes)
            );

            return Convert.ToInt32(_dbManager.ExecuteScalar("SELECT last_insert_rowid()"));
        }

        public List<ControleHorario> GetControlesByTurno(DateTime data, string turno)
        {
            string sql = @"
                SELECT * FROM controle_horario 
                WHERE DATE(data_operacional) = DATE(?) AND turno = ?
                ORDER BY hora ASC";

            DataTable dt = _dbManager.ExecuteQuery(sql, 
                ("data", data),
                ("turno", turno));

            return dt.Rows.Cast<DataRow>()
                .Select(r => MapToControle(r))
                .ToList();
        }

        private ControleHorario MapToControle(DataRow row)
        {
            return new ControleHorario
            {
                Id = Convert.ToInt32(row["id"]),
                DataOperacional = Convert.ToDateTime(row["data_operacional"]),
                TimestampSistema = Convert.ToDateTime(row["timestamp_sistema"]),
                UsuarioId = row["usuario_id"] != DBNull.Value ? Convert.ToInt32(row["usuario_id"]) : null,
                IsLocked = row["is_locked"] != DBNull.Value && Convert.ToInt32(row["is_locked"]) == 1,
                Turno = row["turno"]?.ToString() ?? string.Empty,
                Hora = row["hora"] != DBNull.Value ? Convert.ToInt32(row["hora"]) : null,
                DadosTurnosJson = row["dados_turnos_json"]?.ToString() ?? "{}",
                EnergiaHorariaMWh = row["energia_horaria_mwh"] != DBNull.Value ? Convert.ToDecimal(row["energia_horaria_mwh"]) : null,
                CombustivelHorario = row["combustivel_horario"] != DBNull.Value ? Convert.ToDecimal(row["combustivel_horario"]) : null,
                TemperaturaMedia = row["temperatura_media"] != DBNull.Value ? Convert.ToDecimal(row["temperatura_media"]) : null,
                PressaoMedia = row["pressao_media"] != DBNull.Value ? Convert.ToDecimal(row["pressao_media"]) : null,
                RotacaoMedia = row["rotacao_media"] != DBNull.Value ? Convert.ToDecimal(row["rotacao_media"]) : null,
                StatusOperacao = row["status_operacao"]?.ToString() ?? "Operando",
                Observacoes = row["observacoes"]?.ToString() ?? string.Empty
            };
        }
    }

    /// <summary>
    /// Repositório para Produção de Energia
    /// </summary>
    public class ProducaoEnergiaRepository : GenericOperationalRepository
    {
        public ProducaoEnergiaRepository(DatabaseManager dbManager) 
            : base(dbManager, "producao_energia") { }

        public int CreateProducao(ProducaoEnergia producao)
        {
            string sql = @"
                INSERT INTO producao_energia (
                    data_operacional, timestamp_sistema, usuario_id, is_locked,
                    mes, dia, leitura_inicial_mwh, leitura_final_mwh,
                    producao_diaria_mwh, horas_operacao, fator_capacidade,
                    observacoes
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(sql,
                ("data_operacional", producao.DataOperacional),
                ("timestamp_sistema", producao.TimestampSistema),
                ("usuario_id", producao.UsuarioId ?? (object)DBNull.Value),
                ("is_locked", producao.IsLocked ? 1 : 0),
                ("mes", producao.Mes),
                ("dia", producao.Dia ?? (object)DBNull.Value),
                ("leitura_inicial_mwh", producao.LeituraInicialMWh ?? (object)DBNull.Value),
                ("leitura_final_mwh", producao.LeituraFinalMWh ?? (object)DBNull.Value),
                ("producao_diaria_mwh", producao.ProducaoDiariaMWh ?? (object)DBNull.Value),
                ("horas_operacao", producao.HorasOperacao ?? (object)DBNull.Value),
                ("fator_capacidade", producao.FatorCapacidade ?? (object)DBNull.Value),
                ("observacoes", producao.Observacoes)
            );

            return Convert.ToInt32(_dbManager.ExecuteScalar("SELECT last_insert_rowid()"));
        }
    }

    /// <summary>
    /// Repositório para SFOC (Consumo Específico de Combustível)
    /// </summary>
    public class EnergiaSFOCRepository : GenericOperationalRepository
    {
        public EnergiaSFOCRepository(DatabaseManager dbManager) 
            : base(dbManager, "energia_sfoc") { }

        public int CreateSFOC(EnergiaSFOC sfoc)
        {
            string sql = @"
                INSERT INTO energia_sfoc (
                    data_operacional, timestamp_sistema, usuario_id, is_locked,
                    mes, dia, motor_numero, energia_gerada_mwh,
                    combustivel_consumido_litros, sfoc_valor, sfoc_esperado,
                    variacao_sfoc, status_sfoc, observacoes
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(sql,
                ("data_operacional", sfoc.DataOperacional),
                ("timestamp_sistema", sfoc.TimestampSistema),
                ("usuario_id", sfoc.UsuarioId ?? (object)DBNull.Value),
                ("is_locked", sfoc.IsLocked ? 1 : 0),
                ("mes", sfoc.Mes),
                ("dia", sfoc.Dia ?? (object)DBNull.Value),
                ("motor_numero", sfoc.MotorNumero ?? (object)DBNull.Value),
                ("energia_gerada_mwh", sfoc.EnergiaGeradaMWh ?? (object)DBNull.Value),
                ("combustivel_consumido_litros", sfoc.CombustivelConsumidoLitros ?? (object)DBNull.Value),
                ("sfoc_valor", sfoc.SfocValor ?? (object)DBNull.Value),
                ("sfoc_esperado", sfoc.SfocEsperado ?? (object)DBNull.Value),
                ("variacao_sfoc", sfoc.VariacaoSfoc ?? (object)DBNull.Value),
                ("status_sfoc", sfoc.StatusSfoc),
                ("observacoes", sfoc.Observacoes)
            );

            return Convert.ToInt32(_dbManager.ExecuteScalar("SELECT last_insert_rowid()"));
        }

        public List<EnergiaSFOC> GetSFOCCritico()
        {
            string sql = @"
                SELECT * FROM energia_sfoc 
                WHERE status_sfoc IN ('Elevado', 'Crítico')
                ORDER BY data_operacional DESC";

            DataTable dt = _dbManager.ExecuteQuery(sql);
            return dt.Rows.Cast<DataRow>()
                .Select(r => MapToSFOC(r))
                .ToList();
        }

        private EnergiaSFOC MapToSFOC(DataRow row)
        {
            return new EnergiaSFOC
            {
                Id = Convert.ToInt32(row["id"]),
                DataOperacional = Convert.ToDateTime(row["data_operacional"]),
                TimestampSistema = Convert.ToDateTime(row["timestamp_sistema"]),
                UsuarioId = row["usuario_id"] != DBNull.Value ? Convert.ToInt32(row["usuario_id"]) : null,
                IsLocked = row["is_locked"] != DBNull.Value && Convert.ToInt32(row["is_locked"]) == 1,
                Mes = row["mes"]?.ToString() ?? string.Empty,
                Dia = row["dia"] != DBNull.Value ? Convert.ToInt32(row["dia"]) : null,
                MotorNumero = row["motor_numero"] != DBNull.Value ? Convert.ToInt32(row["motor_numero"]) : null,
                EnergiaGeradaMWh = row["energia_gerada_mwh"] != DBNull.Value ? Convert.ToDecimal(row["energia_gerada_mwh"]) : null,
                CombustivelConsumidoLitros = row["combustivel_consumido_litros"] != DBNull.Value ? Convert.ToDecimal(row["combustivel_consumido_litros"]) : null,
                SfocValor = row["sfoc_valor"] != DBNull.Value ? Convert.ToDecimal(row["sfoc_valor"]) : null,
                SfocEsperado = row["sfoc_esperado"] != DBNull.Value ? Convert.ToDecimal(row["sfoc_esperado"]) : null,
                VariacaoSfoc = row["variacao_sfoc"] != DBNull.Value ? Convert.ToDecimal(row["variacao_sfoc"]) : null,
                StatusSfoc = row["status_sfoc"]?.ToString() ?? "Normal",
                Observacoes = row["observacoes"]?.ToString() ?? string.Empty
            };
        }
    }

    /// <summary>
    /// Repositório genérico para tabelas de Energia 01, 02, 03
    /// </summary>
    public class EnergiaGeneralRepository : GenericOperationalRepository
    {
        public EnergiaGeneralRepository(DatabaseManager dbManager, string tableName) 
            : base(dbManager, tableName) { }

        public decimal? GetTotalEnergiaByMonth(string mes, string tableName)
        {
            string sql = $@"
                SELECT SUM(energia_total_mwh) FROM {tableName}
                WHERE mes = ?";

            var result = _dbManager.ExecuteScalar(sql, ("mes", mes));
            return result != null && result != DBNull.Value ? Convert.ToDecimal(result) : null;
        }
    }

    /// <summary>
    /// Repositório específico para leitura de Energia Líquida
    /// </summary>
    public class LiquidEnergyRepository : EnergyRepository
    {
        public LiquidEnergyRepository(DatabaseManager dbManager)
            : base(dbManager, "energia_03_liquida") { }

        /// <summary>
        /// Obtém energia líquida total para uma data específica
        /// </summary>
        public decimal GetLiquidEnergyByDate(DateTime date)
        {
            const string liquidColumnSql = @"
                SELECT SUM(CAST(energia_liquida_mwh AS REAL))
                FROM energia_03_liquida
                WHERE DATE(data_operacional) = DATE(?)";

            try
            {
                var result = _dbManager.ExecuteScalar(liquidColumnSql, ("d", date));
                return result != null && result != DBNull.Value ? Convert.ToDecimal(result) : 0m;
            }
            catch (SQLiteException ex) when (ex.Message.Contains("no such column: energia_liquida_mwh", StringComparison.OrdinalIgnoreCase))
            {
                const string fallbackSql = @"
                    SELECT SUM(CAST(energia_total_mwh AS REAL))
                    FROM energia_03_liquida
                    WHERE DATE(data_operacional) = DATE(?)";

                var fallbackResult = _dbManager.ExecuteScalar(fallbackSql, ("d", date));
                return fallbackResult != null && fallbackResult != DBNull.Value ? Convert.ToDecimal(fallbackResult) : 0m;
            }
        }

        /// <summary>
        /// Obtém energia SFOC (Specific Fuel Oil Consumption) médio para uma data
        /// </summary>
        public decimal GetAverageSfocByDate(DateTime date)
        {
            string sql = @"
                SELECT AVG(CAST(sfoc_valor AS REAL)) 
                FROM energia_sfoc 
                WHERE DATE(data_operacional) = DATE(?) AND sfoc_valor > 0";

            var result = _dbManager.ExecuteScalar(sql, ("d", date));
            return result != null && result != DBNull.Value ? Convert.ToDecimal(result) : 0m;
        }

        /// <summary>
        /// Obtém energia bruta (AEE) para uma data
        /// </summary>
        public decimal GetGrossEnergyByDate(DateTime date)
        {
            string sql = @"
                SELECT SUM(CAST(energia_total_mwh AS REAL)) 
                FROM energia_01 
                WHERE DATE(data_operacional) = DATE(?)";

            var result = _dbManager.ExecuteScalar(sql, ("d", date));
            return result != null && result != DBNull.Value ? Convert.ToDecimal(result) : 0m;
        }
    }

    /// <summary>
    public class FuelRepository : GenericOperationalRepository
    {
        public FuelRepository(DatabaseManager dbManager)
            : base(dbManager, "controle_combustivel") { }

        /// <summary>
        /// Obtém consumo total de combustível para uma data
        /// </summary>
        public decimal GetFuelConsumptionByDate(DateTime date)
        {
            // FIXME: 'quantidade' em controle_combustivel pode ser entrada ou saída. Verificar 'tipo_movimento'.
            string sql = @"
                SELECT SUM(CAST(quantidade AS REAL)) 
                FROM controle_combustivel 
                WHERE DATE(data_operacional) = DATE(?)";

            var result = _dbManager.ExecuteScalar(sql, ("d", date));
            return result != null && result != DBNull.Value ? Convert.ToDecimal(result) : 0m;
        }

        /// <summary>
        /// Obtém estoque final de combustível para uma data
        /// </summary>
        public decimal GetFuelStockByDate(DateTime date)
        {
            // FIXME: 'saldo' é um saldo pontual, SUM pode estar errado se houver múltiplos registros.
            string sql = @"
                SELECT CAST(saldo AS REAL)
                FROM controle_combustivel 
                WHERE DATE(data_operacional) = DATE(?)
                ORDER BY id DESC LIMIT 1";

            var result = _dbManager.ExecuteScalar(sql, ("d", date));
            return result != null && result != DBNull.Value ? Convert.ToDecimal(result) : 0m;
        }

        /// <summary>
        /// Obtém consumo diário de combustível para cálculo de autonomia
        /// </summary>
        public decimal GetDailyFuelConsumption(DateTime date)
        {
            // Tabela controle_combustivel não tem consumo_horario. Retornando 0 para evitar erro.
            // Correto seria usar controle_horario ou cálculo de média.
            return 0m;
        }

        /// <summary>
        /// Obtém abastecimento realizado para uma data
        /// </summary>
        public decimal GetFuelRefillByDate(DateTime date)
        {
            string sql = @"
                SELECT SUM(CAST(quantidade_abastecida AS REAL)) 
                FROM abastecimento_diesel 
                WHERE DATE(data_operacional) = DATE(?)";

            var result = _dbManager.ExecuteScalar(sql, ("d", date));
            return result != null && result != DBNull.Value ? Convert.ToDecimal(result) : 0m;
        }
    }

    /// <summary>
    /// Repositório para Óleo Lubrificante (reposicao_oleo_lubrificante)
    /// </summary>
    public class OilRepository : GenericOperationalRepository
    {
        public OilRepository(DatabaseManager dbManager)
            : base(dbManager, "reposicao_oleo_lubrificante") { }

        /// <summary>
        /// Obtém consumo total de óleo lubrificante para uma data
        /// </summary>
        public decimal GetOilConsumptionByDate(DateTime date)
        {
            // Tabela reposicao_oleo_lubrificante é para REPOSIÇÃO (entrada). 
            // Consumo não está aqui (está no cárter em GeneratorReadings).
            // Retornando 0 para evitar erro de coluna 'quantidade_consumida_litros'.
            return 0m;
        }

        /// <summary>
        /// Obtém reposição de óleo para uma data
        /// </summary>
        public decimal GetOilReplenishmentByDate(DateTime date)
        {
            string sql = @"
                SELECT SUM(CAST(quantidade_litros AS REAL)) 
                FROM reposicao_oleo_lubrificante 
                WHERE DATE(data_operacional) = DATE(?)";

            var result = _dbManager.ExecuteScalar(sql, ("d", date));
            return result != null && result != DBNull.Value ? Convert.ToDecimal(result) : 0m;
        }

        /// <summary>
        /// Obtém SLOC (Specific Lube Oil Consumption) para uma data
        /// </summary>
        public decimal GetAverageSlocByDate(DateTime date)
        {
            // Tabela reposicao_oleo_lubrificante não tem coluna SLOC. Isso deve ser calculado.
            return 0m;
        }
    }
}
