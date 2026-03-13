using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using SIGO.Core.Models;

namespace SIGO.Data.Repositories
{
    /// <summary>
    /// Repositório Genérico para tabelas operacionais
    /// Oferece operações CRUD básicas reutilizáveis
    /// </summary>
    public class GenericOperationalRepository
    {
        protected readonly DatabaseManager _dbManager;
        protected readonly string _tableName;

        public GenericOperationalRepository(DatabaseManager dbManager, string tableName)
        {
            _dbManager = dbManager;
            _tableName = tableName;
        }

        /// <summary>
        /// Obtém todos os registros de uma data específica
        /// </summary>
        public DataTable GetByDate(DateTime dataOperacional)
        {
            string sql = $@"
                SELECT * FROM {_tableName} 
                WHERE DATE(data_operacional) = DATE(?)
                ORDER BY timestamp_sistema DESC";

            return _dbManager.ExecuteQuery(sql, ("data_operacional", dataOperacional));
        }

        /// <summary>
        /// Obtém registros em um intervalo de datas
        /// </summary>
        public DataTable GetByDateRange(DateTime dataInicio, DateTime dataFim)
        {
            string sql = $@"
                SELECT * FROM {_tableName} 
                WHERE DATE(data_operacional) >= DATE(?) AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC";

            return _dbManager.ExecuteQuery(sql, 
                ("data_inicio", dataInicio),
                ("data_fim", dataFim));
        }

        /// <summary>
        /// Obtém um registro por ID
        /// </summary>
        public DataTable GetById(int id)
        {
            string sql = $"SELECT * FROM {_tableName} WHERE id = ?";
            return _dbManager.ExecuteQuery(sql, ("id", id));
        }

        /// <summary>
        /// Bloqueia registros de uma data (is_locked = true)
        /// </summary>
        public void LockByDate(DateTime dataOperacional)
        {
            string sql = $@"
                UPDATE {_tableName} 
                SET is_locked = 1 
                WHERE DATE(data_operacional) = DATE(?)";

            _dbManager.ExecuteCommand(sql, ("data_operacional", dataOperacional));
        }

        /// <summary>
        /// Desbloqueia registros de uma data
        /// </summary>
        public void UnlockByDate(DateTime dataOperacional)
        {
            string sql = $@"
                UPDATE {_tableName} 
                SET is_locked = 0 
                WHERE DATE(data_operacional) = DATE(?)";

            _dbManager.ExecuteCommand(sql, ("data_operacional", dataOperacional));
        }

        /// <summary>
        /// Verifica se data está bloqueada
        /// </summary>
        public bool IsDateLocked(DateTime dataOperacional)
        {
            string sql = $@"
                SELECT COUNT(*) FROM {_tableName} 
                WHERE DATE(data_operacional) = DATE(?) AND is_locked = 1
                LIMIT 1";

            var result = _dbManager.ExecuteScalar(sql, ("data_operacional", dataOperacional));
            return result != null && Convert.ToInt32(result) > 0;
        }

        /// <summary>
        /// Conta registros para uma data
        /// </summary>
        public int CountByDate(DateTime dataOperacional)
        {
            string sql = $@"
                SELECT COUNT(*) FROM {_tableName} 
                WHERE DATE(data_operacional) = DATE(?)";

            var result = _dbManager.ExecuteScalar(sql, ("data_operacional", dataOperacional));
            return result != null ? Convert.ToInt32(result) : 0;
        }

        /// <summary>
        /// Exclui registros de uma data
        /// </summary>
        public void DeleteByDate(DateTime dataOperacional)
        {
            string sql = $@"
                DELETE FROM {_tableName} 
                WHERE DATE(data_operacional) = DATE(?)";

            _dbManager.ExecuteCommand(sql, ("data_operacional", dataOperacional));
        }

        /// <summary>
        /// Exclui um registro por ID
        /// </summary>
        public void DeleteById(int id)
        {
            string sql = $"DELETE FROM {_tableName} WHERE id = ?";
            _dbManager.ExecuteCommand(sql, ("id", id));
        }

        /// <summary>
        /// Virifica se data existe na tabela
        /// </summary>
        public bool DateExists(DateTime dataOperacional)
        {
            return CountByDate(dataOperacional) > 0;
        }
    }

    /// <summary>
    /// Repositório específico para RDO
    /// </summary>
    public class RdoRepository : GenericOperationalRepository
    {
        public RdoRepository(DatabaseManager dbManager) 
            : base(dbManager, "rdo_report") { }

        /// <summary>
        /// Cria novo RDO
        /// </summary>
        public int CreateRDO(RdoModel rdo)
        {
            string sql = @"
                INSERT INTO rdo_report (
                    data_operacional, usuario_id, timestamp_sistema, numero_rdo, usina_codigo,
                    energia_gerada_total_mwh, energia_liquida_mwh, energia_exportada_mwh,
                    horas_operacao_total, disponibilidade_percentual, confiabilidade_percentual,
                    consumo_combustivel_total_litros, consumo_oleo_lubrificante_litros,
                    sfoc_medio_gkwh, consumo_especifico_oleo, temperatura_media, pressao_media,
                    lavagens_realizadas, manutencoes_realizadas, status_fechamento,
                    data_fechamento, usuario_fechamento_id, observacoes_gerais,
                    assinatura_operador, assinatura_supervisor, email_responsavel,
                    dados_detalhados_json, versao_impressao, is_locked
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?,
                         ?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(sql,
                ("data_operacional", rdo.DataOperacional),
                ("usuario_id", rdo.UsuarioId ?? (object)DBNull.Value),
                ("timestamp_sistema", rdo.TimestampSistema),
                ("numero_rdo", rdo.NumeroRdo),
                ("usina_codigo", rdo.UsinaCodigio),
                ("energia_gerada_total_mwh", rdo.EnergiaGeradaTotalMWh ?? (object)DBNull.Value),
                ("energia_liquida_mwh", rdo.EnergiaLiquidaMWh ?? (object)DBNull.Value),
                ("energia_exportada_mwh", rdo.EnergiaExportadaMWh ?? (object)DBNull.Value),
                ("horas_operacao_total", rdo.HorasOperacaoTotal ?? (object)DBNull.Value),
                ("disponibilidade_percentual", rdo.DisponibilidadePercentual ?? (object)DBNull.Value),
                ("confiabilidade_percentual", rdo.ConfiabilidadePercentual ?? (object)DBNull.Value),
                ("consumo_combustivel_total_litros", rdo.ConsumoCombustivelTotalLitros ?? (object)DBNull.Value),
                ("consumo_oleo_lubrificante_litros", rdo.ConsumoOleoLubrificanteLitros ?? (object)DBNull.Value),
                ("sfoc_medio_gkwh", rdo.SfocMedioGkWh ?? (object)DBNull.Value),
                ("consumo_especifico_oleo", rdo.ConsumoEspecificoOleo ?? (object)DBNull.Value),
                ("temperatura_media", rdo.TemperaturaMedia ?? (object)DBNull.Value),
                ("pressao_media", rdo.PressaoMedia ?? (object)DBNull.Value),
                ("lavagens_realizadas", rdo.LavagensRealizadas ?? (object)DBNull.Value),
                ("manutencoes_realizadas", rdo.ManutencoesRealizadas ?? (object)DBNull.Value),
                ("status_fechamento", rdo.StatusFechamento),
                ("data_fechamento", rdo.DataFechamento ?? (object)DBNull.Value),
                ("usuario_fechamento_id", rdo.UsuarioFechamentoId ?? (object)DBNull.Value),
                ("observacoes_gerais", rdo.ObservacoesGerais),
                ("assinatura_operador", rdo.AssinaturaOperador),
                ("assinatura_supervisor", rdo.AssinaturaSupervisor),
                ("email_responsavel", rdo.EmailResponsavel),
                ("dados_detalhados_json", rdo.DadosDetalhados),
                ("versao_impressao", rdo.VersaoImpressao),
                ("is_locked", rdo.IsLocked ? 1 : 0)
            );

            return Convert.ToInt32(_dbManager.ExecuteScalar("SELECT last_insert_rowid()"));
        }

        /// <summary>
        /// Atualiza RDO existente
        /// </summary>
        public void UpdateRDO(RdoModel rdo)
        {
            string sql = @"
                UPDATE rdo_report SET
                    usuario_id = ?, energia_gerada_total_mwh = ?, energia_liquida_mwh = ?,
                    energia_exportada_mwh = ?, horas_operacao_total = ?,
                    disponibilidade_percentual = ?, confiabilidade_percentual = ?,
                    consumo_combustivel_total_litros = ?, consumo_oleo_lubrificante_litros = ?,
                    sfoc_medio_gkwh = ?, consumo_especifico_oleo = ?, temperatura_media = ?,
                    pressao_media = ?, lavagens_realizadas = ?, manutencoes_realizadas = ?,
                    status_fechamento = ?, data_fechamento = ?, usuario_fechamento_id = ?,
                    observacoes_gerais = ?, assinatura_operador = ?, assinatura_supervisor = ?,
                    email_responsavel = ?, dados_detalhados_json = ?, is_locked = ?
                WHERE id = ?";

            _dbManager.ExecuteCommand(sql,
                ("usuario_id", rdo.UsuarioId ?? (object)DBNull.Value),
                ("energia_gerada_total_mwh", rdo.EnergiaGeradaTotalMWh ?? (object)DBNull.Value),
                ("energia_liquida_mwh", rdo.EnergiaLiquidaMWh ?? (object)DBNull.Value),
                ("energia_exportada_mwh", rdo.EnergiaExportadaMWh ?? (object)DBNull.Value),
                ("horas_operacao_total", rdo.HorasOperacaoTotal ?? (object)DBNull.Value),
                ("disponibilidade_percentual", rdo.DisponibilidadePercentual ?? (object)DBNull.Value),
                ("confiabilidade_percentual", rdo.ConfiabilidadePercentual ?? (object)DBNull.Value),
                ("consumo_combustivel_total_litros", rdo.ConsumoCombustivelTotalLitros ?? (object)DBNull.Value),
                ("consumo_oleo_lubrificante_litros", rdo.ConsumoOleoLubrificanteLitros ?? (object)DBNull.Value),
                ("sfoc_medio_gkwh", rdo.SfocMedioGkWh ?? (object)DBNull.Value),
                ("consumo_especifico_oleo", rdo.ConsumoEspecificoOleo ?? (object)DBNull.Value),
                ("temperatura_media", rdo.TemperaturaMedia ?? (object)DBNull.Value),
                ("pressao_media", rdo.PressaoMedia ?? (object)DBNull.Value),
                ("lavagens_realizadas", rdo.LavagensRealizadas ?? (object)DBNull.Value),
                ("manutencoes_realizadas", rdo.ManutencoesRealizadas ?? (object)DBNull.Value),
                ("status_fechamento", rdo.StatusFechamento),
                ("data_fechamento", rdo.DataFechamento ?? (object)DBNull.Value),
                ("usuario_fechamento_id", rdo.UsuarioFechamentoId ?? (object)DBNull.Value),
                ("observacoes_gerais", rdo.ObservacoesGerais),
                ("assinatura_operador", rdo.AssinaturaOperador),
                ("assinatura_supervisor", rdo.AssinaturaSupervisor),
                ("email_responsavel", rdo.EmailResponsavel),
                ("dados_detalhados_json", rdo.DadosDetalhados),
                ("is_locked", rdo.IsLocked ? 1 : 0),
                ("id", rdo.Id)
            );
        }

        /// <summary>
        /// Converte DataRow em modelo RDO
        /// </summary>
        public RdoModel MapToRDO(DataRow row)
        {
            return new RdoModel
            {
                Id = Convert.ToInt32(row["id"]),
                DataOperacional = Convert.ToDateTime(row["data_operacional"]),
                UsuarioId = row["usuario_id"] != DBNull.Value ? Convert.ToInt32(row["usuario_id"]) : null,
                TimestampSistema = Convert.ToDateTime(row["timestamp_sistema"]),
                NumeroRdo = row["numero_rdo"]?.ToString() ?? string.Empty,
                UsinaCodigio = row["usina_codigo"]?.ToString() ?? "Standard Power Unit",
                EnergiaGeradaTotalMWh = row["energia_gerada_total_mwh"] != DBNull.Value ? Convert.ToDecimal(row["energia_gerada_total_mwh"]) : null,
                EnergiaLiquidaMWh = row["energia_liquida_mwh"] != DBNull.Value ? Convert.ToDecimal(row["energia_liquida_mwh"]) : null,
                EnergiaExportadaMWh = row["energia_exportada_mwh"] != DBNull.Value ? Convert.ToDecimal(row["energia_exportada_mwh"]) : null,
                HorasOperacaoTotal = row["horas_operacao_total"] != DBNull.Value ? Convert.ToDecimal(row["horas_operacao_total"]) : null,
                DisponibilidadePercentual = row["disponibilidade_percentual"] != DBNull.Value ? Convert.ToDecimal(row["disponibilidade_percentual"]) : null,
                ConfiabilidadePercentual = row["confiabilidade_percentual"] != DBNull.Value ? Convert.ToDecimal(row["confiabilidade_percentual"]) : null,
                ConsumoCombustivelTotalLitros = row["consumo_combustivel_total_litros"] != DBNull.Value ? Convert.ToDecimal(row["consumo_combustivel_total_litros"]) : null,
                ConsumoOleoLubrificanteLitros = row["consumo_oleo_lubrificante_litros"] != DBNull.Value ? Convert.ToDecimal(row["consumo_oleo_lubrificante_litros"]) : null,
                SfocMedioGkWh = row["sfoc_medio_gkwh"] != DBNull.Value ? Convert.ToDecimal(row["sfoc_medio_gkwh"]) : null,
                ConsumoEspecificoOleo = row["consumo_especifico_oleo"] != DBNull.Value ? Convert.ToDecimal(row["consumo_especifico_oleo"]) : null,
                TemperaturaMedia = row["temperatura_media"] != DBNull.Value ? Convert.ToDecimal(row["temperatura_media"]) : null,
                PressaoMedia = row["pressao_media"] != DBNull.Value ? Convert.ToDecimal(row["pressao_media"]) : null,
                LavagensRealizadas = row["lavagens_realizadas"] != DBNull.Value ? Convert.ToInt32(row["lavagens_realizadas"]) : null,
                ManutencoesRealizadas = row["manutencoes_realizadas"] != DBNull.Value ? Convert.ToInt32(row["manutencoes_realizadas"]) : null,
                StatusFechamento = row["status_fechamento"]?.ToString() ?? "Aberto",
                DataFechamento = row["data_fechamento"] != DBNull.Value ? Convert.ToDateTime(row["data_fechamento"]) : null,
                UsuarioFechamentoId = row["usuario_fechamento_id"] != DBNull.Value ? Convert.ToInt32(row["usuario_fechamento_id"]) : null,
                ObservacoesGerais = row["observacoes_gerais"]?.ToString() ?? string.Empty,
                AssinaturaOperador = row["assinatura_operador"]?.ToString() ?? string.Empty,
                AssinaturaSupervisor = row["assinatura_supervisor"]?.ToString() ?? string.Empty,
                EmailResponsavel = row["email_responsavel"]?.ToString() ?? string.Empty,
                DadosDetalhados = row["dados_detalhados_json"]?.ToString() ?? "{}",
                VersaoImpressao = row["versao_impressao"] != DBNull.Value ? Convert.ToInt32(row["versao_impressao"]) : 1,
                IsLocked = row["is_locked"] != DBNull.Value && Convert.ToInt32(row["is_locked"]) == 1
            };
        }

        /// <summary>
        /// Obtém lista de RDOs por intervalo de datas
        /// </summary>
        public List<RdoModel> GetRDOsByDateRange(DateTime dataInicio, DateTime dataFim)
        {
            DataTable dt = GetByDateRange(dataInicio, dataFim);
            return dt.Rows.Cast<DataRow>().Select(r => MapToRDO(r)).ToList();
        }
    }

    /// <summary>
    /// Repositório específico para New RDO
    /// </summary>
    public class NewRdoRepository : GenericOperationalRepository
    {
        public NewRdoRepository(DatabaseManager dbManager) 
            : base(dbManager, "new_rdo_report") { }

        /// <summary>
        /// Cria novo New RDO
        /// </summary>
        public int CreateNewRDO(NewRdoModel newRdo)
        {
            string sql = @"
                INSERT INTO new_rdo_report (
                    data_operacional, usuario_id, timestamp_sistema, numero_rdo, usina_codigo,
                    usina_nome_completo, dia, mes, ano, geracao_bruta_mwh, geracao_liquida_mwh,
                    exportacao_mwh, consumo_proprio_mwh, consumo_combustivel_total_litros,
                    sfoc_g_kwh, consumo_oleo_lubrificante_litros, horas_operacao,
                    disponibilidade_percentual, confiabilidade_percentual, manutencoes_previstas,
                    manutencoes_realizadas, lavagens_turbina, eventos_operacionais,
                    observacoes, operador_turno, supervisor, email_responsavel,
                    assinatura_operador, assinatura_supervisor, status_fechamento,
                    data_fechamento, usuario_fechamento_id, versao_impressao,
                    dados_adicionais_json, is_locked
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?,
                         ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(sql,
                ("data_operacional", newRdo.DataOperacional),
                ("usuario_id", newRdo.UsuarioId ?? (object)DBNull.Value),
                ("timestamp_sistema", newRdo.TimestampSistema),
                ("numero_rdo", newRdo.NumeroRdo),
                ("usina_codigo", newRdo.UsinaCodigio),
                ("usina_nome_completo", newRdo.UsinaNomeCompleto),
                ("dia", newRdo.Dia ?? (object)DBNull.Value),
                ("mes", newRdo.Mes),
                ("ano", newRdo.Ano ?? (object)DBNull.Value),
                ("geracao_bruta_mwh", newRdo.GeracaoBrutaMWh ?? (object)DBNull.Value),
                ("geracao_liquida_mwh", newRdo.GeracaoLiquidaMWh ?? (object)DBNull.Value),
                ("exportacao_mwh", newRdo.ExportacaoMWh ?? (object)DBNull.Value),
                ("consumo_proprio_mwh", newRdo.ConsumoProprioMWh ?? (object)DBNull.Value),
                ("consumo_combustivel_total_litros", newRdo.ConsumoCombustivelTotalLitros ?? (object)DBNull.Value),
                ("sfoc_g_kwh", newRdo.SfocGKwh ?? (object)DBNull.Value),
                ("consumo_oleo_lubrificante_litros", newRdo.ConsumoOleoLubrificanteLitros ?? (object)DBNull.Value),
                ("horas_operacao", newRdo.HorasOperacao ?? (object)DBNull.Value),
                ("disponibilidade_percentual", newRdo.DisponibilidadePercentual ?? (object)DBNull.Value),
                ("confiabilidade_percentual", newRdo.ConfiabilidadePercentual ?? (object)DBNull.Value),
                ("manutencoes_previstas", newRdo.ManutencoesPrevistas ?? (object)DBNull.Value),
                ("manutencoes_realizadas", newRdo.ManutencoesRealizadas ?? (object)DBNull.Value),
                ("lavagens_turbina", newRdo.LavagensturbIna ?? (object)DBNull.Value),
                ("eventos_operacionais", newRdo.EventosOperacionais),
                ("observacoes", newRdo.Observacoes),
                ("operador_turno", newRdo.OperadorTurno),
                ("supervisor", newRdo.Supervisor),
                ("email_responsavel", newRdo.EmailResponsavel),
                ("assinatura_operador", newRdo.AssinaturaOperador),
                ("assinatura_supervisor", newRdo.AssinaturaSuperVisor),
                ("status_fechamento", newRdo.StatusFechamento),
                ("data_fechamento", newRdo.DataFechamento ?? (object)DBNull.Value),
                ("usuario_fechamento_id", newRdo.UsuarioFechamentoId ?? (object)DBNull.Value),
                ("versao_impressao", newRdo.VersaoImpressao),
                ("dados_adicionais_json", newRdo.DadosAdicionais),
                ("is_locked", newRdo.IsLocked ? 1 : 0)
            );

            return Convert.ToInt32(_dbManager.ExecuteScalar("SELECT last_insert_rowid()"));
        }

        /// <summary>
        /// Atualiza New RDO existente
        /// </summary>
        public void UpdateNewRDO(NewRdoModel newRdo)
        {
            string sql = @"
                UPDATE new_rdo_report SET
                    usuario_id = ?, numero_rdo = ?, geracao_bruta_mwh = ?,
                    geracao_liquida_mwh = ?, exportacao_mwh = ?, consumo_proprio_mwh = ?,
                    consumo_combustivel_total_litros = ?, sfoc_g_kwh = ?,
                    consumo_oleo_lubrificante_litros = ?, horas_operacao = ?,
                    disponibilidade_percentual = ?, confiabilidade_percentual = ?,
                    manutencoes_previstas = ?, manutencoes_realizadas = ?, lavagens_turbina = ?,
                    eventos_operacionais = ?, observacoes = ?, operador_turno = ?,
                    supervisor = ?, email_responsavel = ?, assinatura_operador = ?,
                    assinatura_supervisor = ?, status_fechamento = ?, data_fechamento = ?,
                    usuario_fechamento_id = ?, dados_adicionais_json = ?, is_locked = ?
                WHERE id = ?";

            _dbManager.ExecuteCommand(sql,
                ("usuario_id", newRdo.UsuarioId ?? (object)DBNull.Value),
                ("numero_rdo", newRdo.NumeroRdo),
                ("geracao_bruta_mwh", newRdo.GeracaoBrutaMWh ?? (object)DBNull.Value),
                ("geracao_liquida_mwh", newRdo.GeracaoLiquidaMWh ?? (object)DBNull.Value),
                ("exportacao_mwh", newRdo.ExportacaoMWh ?? (object)DBNull.Value),
                ("consumo_proprio_mwh", newRdo.ConsumoProprioMWh ?? (object)DBNull.Value),
                ("consumo_combustivel_total_litros", newRdo.ConsumoCombustivelTotalLitros ?? (object)DBNull.Value),
                ("sfoc_g_kwh", newRdo.SfocGKwh ?? (object)DBNull.Value),
                ("consumo_oleo_lubrificante_litros", newRdo.ConsumoOleoLubrificanteLitros ?? (object)DBNull.Value),
                ("horas_operacao", newRdo.HorasOperacao ?? (object)DBNull.Value),
                ("disponibilidade_percentual", newRdo.DisponibilidadePercentual ?? (object)DBNull.Value),
                ("confiabilidade_percentual", newRdo.ConfiabilidadePercentual ?? (object)DBNull.Value),
                ("manutencoes_previstas", newRdo.ManutencoesPrevistas ?? (object)DBNull.Value),
                ("manutencoes_realizadas", newRdo.ManutencoesRealizadas ?? (object)DBNull.Value),
                ("lavagens_turbina", newRdo.LavagensturbIna ?? (object)DBNull.Value),
                ("eventos_operacionais", newRdo.EventosOperacionais),
                ("observacoes", newRdo.Observacoes),
                ("operador_turno", newRdo.OperadorTurno),
                ("supervisor", newRdo.Supervisor),
                ("email_responsavel", newRdo.EmailResponsavel),
                ("assinatura_operador", newRdo.AssinaturaOperador),
                ("assinatura_supervisor", newRdo.AssinaturaSuperVisor),
                ("status_fechamento", newRdo.StatusFechamento),
                ("data_fechamento", newRdo.DataFechamento ?? (object)DBNull.Value),
                ("usuario_fechamento_id", newRdo.UsuarioFechamentoId ?? (object)DBNull.Value),
                ("dados_adicionais_json", newRdo.DadosAdicionais),
                ("is_locked", newRdo.IsLocked ? 1 : 0),
                ("id", newRdo.Id)
            );
        }
    }
}
