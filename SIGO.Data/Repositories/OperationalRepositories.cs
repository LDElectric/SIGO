using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using SIGO.Core.Models;

namespace SIGO.Data.Repositories
{
    /// <summary>
    /// Repositório para tabelas de Leituras
    /// Leitura de Meia Noite, Controle de Leituras, Preenchimento de Leituras
    /// </summary>
    public class ReadingsRepository : GenericOperationalRepository
    {
        public ReadingsRepository(DatabaseManager dbManager, string tableName) 
            : base(dbManager, tableName) { }
    }

    /// <summary>
    /// Repositório específico para Leitura de Meia Noite
    /// </summary>
    public class LeituraMeianoiteRepository : GenericOperationalRepository
    {
        public LeituraMeianoiteRepository(DatabaseManager dbManager) 
            : base(dbManager, "leituras_meia_noite") { }

        public int CreateLeitura(LeituraMeianoite leitura)
        {
            string sql = @"
                INSERT INTO leituras_meia_noite (
                    data_operacional, timestamp_sistema, usuario_id, is_locked,
                    numero_leitura, valor_leitura, unidade_medida, instrumento,
                    observacoes, validado
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(sql,
                ("data_operacional", leitura.DataOperacional),
                ("timestamp_sistema", leitura.TimestampSistema),
                ("usuario_id", leitura.UsuarioId ?? (object)DBNull.Value),
                ("is_locked", leitura.IsLocked ? 1 : 0),
                ("numero_leitura", leitura.NumeroLeitura ?? (object)DBNull.Value),
                ("valor_leitura", leitura.ValorLeitura ?? (object)DBNull.Value),
                ("unidade_medida", leitura.UnidadeMedida),
                ("instrumento", leitura.Instrumento),
                ("observacoes", leitura.Observacoes),
                ("validado", leitura.Validado ? 1 : 0)
            );

            return Convert.ToInt32(_dbManager.ExecuteScalar("SELECT last_insert_rowid()"));
        }

        public List<LeituraMeianoite> GetLeiturasByDate(DateTime dataOperacional)
        {
            DataTable dt = GetByDate(dataOperacional);
            return dt.Rows.Cast<DataRow>()
                .Select(r => new LeituraMeianoite
                {
                    Id = Convert.ToInt32(r["id"]),
                    DataOperacional = Convert.ToDateTime(r["data_operacional"]),
                    TimestampSistema = Convert.ToDateTime(r["timestamp_sistema"]),
                    UsuarioId = r["usuario_id"] != DBNull.Value ? Convert.ToInt32(r["usuario_id"]) : null,
                    IsLocked = r["is_locked"] != DBNull.Value && Convert.ToInt32(r["is_locked"]) == 1,
                    NumeroLeitura = r["numero_leitura"] != DBNull.Value ? Convert.ToInt32(r["numero_leitura"]) : null,
                    ValorLeitura = r["valor_leitura"] != DBNull.Value ? Convert.ToDecimal(r["valor_leitura"]) : null,
                    UnidadeMedida = r["unidade_medida"]?.ToString() ?? string.Empty,
                    Instrumento = r["instrumento"]?.ToString() ?? string.Empty,
                    Observacoes = r["observacoes"]?.ToString() ?? string.Empty,
                    Validado = r["validado"] != DBNull.Value && Convert.ToInt32(r["validado"]) == 1
                })
                .ToList();
        }
    }

    /// <summary>
    /// Repositório para Controle de Leituras
    /// </summary>
    public class ControleLeituraRepository : GenericOperationalRepository
    {
        public ControleLeituraRepository(DatabaseManager dbManager) 
            : base(dbManager, "controle_leituras") { }

        public int CreateControle(ControleLeitura controle)
        {
            string sql = @"
                INSERT INTO controle_leituras (
                    data_operacional, timestamp_sistema, usuario_id, is_locked,
                    numero_sequencial, tipo_leitura, valor_esperado, valor_obtido,
                    variacao, status_validacao, observacoes
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(sql,
                ("data_operacional", controle.DataOperacional),
                ("timestamp_sistema", controle.TimestampSistema),
                ("usuario_id", controle.UsuarioId ?? (object)DBNull.Value),
                ("is_locked", controle.IsLocked ? 1 : 0),
                ("numero_sequencial", controle.NumeroSequencial ?? (object)DBNull.Value),
                ("tipo_leitura", controle.TipoLeitura),
                ("valor_esperado", controle.ValorEsperado ?? (object)DBNull.Value),
                ("valor_obtido", controle.ValorObtido ?? (object)DBNull.Value),
                ("variacao", controle.Variacao ?? (object)DBNull.Value),
                ("status_validacao", controle.StatusValidacao),
                ("observacoes", controle.Observacoes)
            );

            return Convert.ToInt32(_dbManager.ExecuteScalar("SELECT last_insert_rowid()"));
        }
    }

    /// <summary>
    /// Repositório para Disponibilidade Operacional
    /// </summary>
    public class DisponibilidadeRepository : GenericOperationalRepository
    {
        public DisponibilidadeRepository(DatabaseManager dbManager) 
            : base(dbManager, "disponibilidade_diaria") { }

        public int CreateDisponibilidade(DisponibilidadeOperacional disponibilidade)
        {
            string sql = @"
                INSERT INTO disponibilidade_diaria (
                    data_operacional, timestamp_sistema, usuario_id, is_locked,
                    disponibilidade_percentual, confiabilidade_percentual,
                    horas_disponiveis, horas_total, motivos_indisponibilidade,
                    observacoes
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(sql,
                ("data_operacional", disponibilidade.DataOperacional),
                ("timestamp_sistema", disponibilidade.TimestampSistema),
                ("usuario_id", disponibilidade.UsuarioId ?? (object)DBNull.Value),
                ("is_locked", disponibilidade.IsLocked ? 1 : 0),
                ("disponibilidade_percentual", disponibilidade.DisponibilidadePercentual ?? (object)DBNull.Value),
                ("confiabilidade_percentual", disponibilidade.ConfiabilidadePercentual ?? (object)DBNull.Value),
                ("horas_disponiveis", disponibilidade.HorasDisponiveis ?? (object)DBNull.Value),
                ("horas_total", disponibilidade.HorasTotal),
                ("motivos_indisponibilidade", disponibilidade.MotivosIndisponibilidade),
                ("observacoes", disponibilidade.Observacoes)
            );

            return Convert.ToInt32(_dbManager.ExecuteScalar("SELECT last_insert_rowid()"));
        }
    }

    /// <summary>
    /// Repositório para Preenchimento de Leituras
    /// Tabela com 2.061 colunas - dados armazenados em JSON
    /// </summary>
    public class PreenchimentoLeiturasRepository : GenericOperationalRepository
    {
        public PreenchimentoLeiturasRepository(DatabaseManager dbManager) 
            : base(dbManager, "preenchimento_leituras") { }

        public int CreatePreenchimento(PreenchimentoLeituras preenchimento)
        {
            string sql = @"
                INSERT INTO preenchimento_leituras (
                    data_operacional, timestamp_sistema, usuario_id, is_locked,
                    turno, dados_leituras_json, status_preenchimento, observacoes
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(sql,
                ("data_operacional", preenchimento.DataOperacional),
                ("timestamp_sistema", preenchimento.TimestampSistema),
                ("usuario_id", preenchimento.UsuarioId ?? (object)DBNull.Value),
                ("is_locked", preenchimento.IsLocked ? 1 : 0),
                ("turno", preenchimento.Turno),
                ("dados_leituras_json", preenchimento.DadosLeituras),
                ("status_preenchimento", preenchimento.StatusPreenchimento),
                ("observacoes", preenchimento.Observacoes)
            );

            return Convert.ToInt32(_dbManager.ExecuteScalar("SELECT last_insert_rowid()"));
        }
    }

    /// <summary>
    /// Repositório para tabelas de Manutenção e Consumo
    /// </summary>
    public class MaintenanceRepository : GenericOperationalRepository
    {
        public MaintenanceRepository(DatabaseManager dbManager, string tableName) 
            : base(dbManager, tableName) { }
    }

    /// <summary>
    /// Repositório específico para Reposição de Óleo
    /// </summary>
    public class RepOleoRepository : GenericOperationalRepository
    {
        public RepOleoRepository(DatabaseManager dbManager) 
            : base(dbManager, "reposicao_oleo_lubrificante") { }

        public int CreateReposicao(RepOleoLubrificante reposicao)
        {
            string sql = @"
                INSERT INTO reposicao_oleo_lubrificante (
                    data_operacional, timestamp_sistema, usuario_id, is_locked,
                    mes, dia, motor_numero, tipo_oleo, quantidade_litros,
                    densidade_kg_l, fornecedor, lote_tank_id, validado,
                    observacoes, assinatura_autorizado
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(sql,
                ("data_operacional", reposicao.DataOperacional),
                ("timestamp_sistema", reposicao.TimestampSistema),
                ("usuario_id", reposicao.UsuarioId ?? (object)DBNull.Value),
                ("is_locked", reposicao.IsLocked ? 1 : 0),
                ("mes", reposicao.Mes),
                ("dia", reposicao.Dia ?? (object)DBNull.Value),
                ("motor_numero", reposicao.MotorNumero ?? (object)DBNull.Value),
                ("tipo_oleo", reposicao.TipoOleo),
                ("quantidade_litros", reposicao.QuantidadeLitros ?? (object)DBNull.Value),
                ("densidade_kg_l", reposicao.DensidadeKgL ?? (object)DBNull.Value),
                ("fornecedor", reposicao.Fornecedor),
                ("lote_tank_id", reposicao.LoteTankId),
                ("validado", reposicao.Validado ? 1 : 0),
                ("observacoes", reposicao.Observacoes),
                ("assinatura_autorizado", reposicao.AssinaturaAutorizado)
            );

            return Convert.ToInt32(_dbManager.ExecuteScalar("SELECT last_insert_rowid()"));
        }

        public void UpdateReposicao(RepOleoLubrificante reposicao)
        {
            // Verificar se o registro existe
            string checkSql = "SELECT COUNT(*) FROM reposicao_oleo_lubrificante WHERE id = ?";
            var count = Convert.ToInt32(_dbManager.ExecuteScalar(checkSql, ("id", reposicao.Id)));

            if (count == 0)
            {
                // Inserir novo registro
                CreateReposicao(reposicao);
                return;
            }

            // Atualizar registro existente
            string sql = @"
                UPDATE reposicao_oleo_lubrificante SET
                    data_operacional = ?,
                    timestamp_sistema = ?,
                    usuario_id = ?,
                    is_locked = ?,
                    mes = ?,
                    dia = ?,
                    motor_numero = ?,
                    tipo_oleo = ?,
                    quantidade_litros = ?,
                    densidade_kg_l = ?,
                    fornecedor = ?,
                    lote_tank_id = ?,
                    validado = ?,
                    observacoes = ?,
                    assinatura_autorizado = ?,
                    status_ug = ?,
                    sondagem_turnos = ?,
                    nivel_max_cm = ?,
                    nivel_atual_cm = ?,
                    fluxometro_inicial_m3 = ?,
                    fluxometro_final_m3 = ?,
                    justificativas = ?,
                    problemas = ?
                WHERE id = ?";

            _dbManager.ExecuteCommand(sql,
                ("data_operacional", reposicao.DataOperacional),
                ("timestamp_sistema", reposicao.TimestampSistema),
                ("usuario_id", reposicao.UsuarioId ?? (object)DBNull.Value),
                ("is_locked", reposicao.IsLocked ? 1 : 0),
                ("mes", reposicao.Mes),
                ("dia", reposicao.Dia ?? (object)DBNull.Value),
                ("motor_numero", reposicao.MotorNumero ?? (object)DBNull.Value),
                ("tipo_oleo", reposicao.TipoOleo),
                ("quantidade_litros", reposicao.QuantidadeLitros ?? (object)DBNull.Value),
                ("densidade_kg_l", reposicao.DensidadeKgL ?? (object)DBNull.Value),
                ("fornecedor", reposicao.Fornecedor),
                ("lote_tank_id", reposicao.LoteTankId),
                ("validado", reposicao.Validado ? 1 : 0),
                ("observacoes", reposicao.Observacoes),
                ("assinatura_autorizado", reposicao.AssinaturaAutorizado),
                ("status_ug", reposicao.StatusUG),
                ("sondagem_turnos", reposicao.SondagemTurnos),
                ("nivel_max_cm", reposicao.NivelMaxCm ?? (object)DBNull.Value),
                ("nivel_atual_cm", reposicao.NivelAtualCm ?? (object)DBNull.Value),
                ("fluxometro_inicial_m3", reposicao.FluxometroInicialM3 ?? (object)DBNull.Value),
                ("fluxometro_final_m3", reposicao.FluxometroFinalM3 ?? (object)DBNull.Value),
                ("justificativas", reposicao.Justificativas),
                ("problemas", reposicao.Problemas),
                ("id", reposicao.Id)
            );
        }

        public DataTable GetByPeriodo(DateTime inicio, DateTime fim)
        {
            return GetByDateRange(inicio, fim);
        }

        public DataTable GetByMotor(int motorNumero)
        {
            string sql = @"
                SELECT * FROM reposicao_oleo_lubrificante
                WHERE motor_numero = ?
                ORDER BY data_operacional DESC, id DESC";

            return _dbManager.ExecuteQuery(sql, ("motor_numero", motorNumero));
        }

        public DataTable GetByMotorEPeriodo(int motorNumero, DateTime inicio, DateTime fim)
        {
            string sql = @"
                SELECT * FROM reposicao_oleo_lubrificante
                WHERE motor_numero = ?
                  AND DATE(data_operacional) >= DATE(?)
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC, id DESC";

            return _dbManager.ExecuteQuery(sql, ("motor_numero", motorNumero), ("inicio", inicio), ("fim", fim));
        }

        public void ArchiveByDate(DateTime dataOperacional)
        {
            string sql = @"
                INSERT OR IGNORE INTO reposicao_oleo_lubrificante_historico (
                    origem_id, data_operacional, timestamp_sistema, usuario_id, mes, dia,
                    motor_numero, tipo_oleo, quantidade_litros, densidade_kg_l, fornecedor,
                    lote_tank_id, validado, observacoes, assinatura_autorizado, arquivado_em
                )
                SELECT
                    id, data_operacional, timestamp_sistema, usuario_id, mes, dia,
                    motor_numero, tipo_oleo, quantidade_litros, densidade_kg_l, fornecedor,
                    lote_tank_id, validado, observacoes, assinatura_autorizado, CURRENT_TIMESTAMP
                FROM reposicao_oleo_lubrificante
                WHERE DATE(data_operacional) = DATE(?)";

            _dbManager.ExecuteCommand(sql, ("data_operacional", dataOperacional));
        }

        public DataTable GetHistoricoByMotor(int motorNumero)
        {
            string sql = @"
                SELECT * FROM reposicao_oleo_lubrificante_historico
                WHERE motor_numero = ?
                ORDER BY data_operacional DESC, id DESC";

            return _dbManager.ExecuteQuery(sql, ("motor_numero", motorNumero));
        }

        public DataTable GetHistoricoByPeriodo(DateTime inicio, DateTime fim)
        {
            string sql = @"
                SELECT * FROM reposicao_oleo_lubrificante_historico
                WHERE DATE(data_operacional) >= DATE(?) AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC, id DESC";

            return _dbManager.ExecuteQuery(sql, ("inicio", inicio), ("fim", fim));
        }

        public DataTable GetHistoricoByMotorEPeriodo(int motorNumero, DateTime inicio, DateTime fim)
        {
            string sql = @"
                SELECT * FROM reposicao_oleo_lubrificante_historico
                WHERE motor_numero = ?
                  AND DATE(data_operacional) >= DATE(?)
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC, id DESC";

            return _dbManager.ExecuteQuery(sql, ("motor_numero", motorNumero), ("inicio", inicio), ("fim", fim));
        }

        // Métodos helper para converter DataTable em List<RepOleoLubrificante>
        private RepOleoLubrificante DataRowToModel(DataRow row)
        {
            return new RepOleoLubrificante
            {
                Id = Convert.ToInt32(row["id"]),
                DataOperacional = Convert.ToDateTime(row["data_operacional"]),
                TimestampSistema = Convert.ToDateTime(row["timestamp_sistema"]),
                UsuarioId = row["usuario_id"] != DBNull.Value ? Convert.ToInt32(row["usuario_id"]) : null,
                IsLocked = Convert.ToBoolean(row["is_locked"]),
                Mes = row["mes"]?.ToString() ?? "",
                Dia = row["dia"] != DBNull.Value ? Convert.ToInt32(row["dia"]) : null,
                MotorNumero = row["motor_numero"] != DBNull.Value ? Convert.ToInt32(row["motor_numero"]) : null,
                TipoOleo = row["tipo_oleo"]?.ToString() ?? "",
                QuantidadeLitros = row["quantidade_litros"] != DBNull.Value ? Convert.ToDecimal(row["quantidade_litros"]) : null,
                DensidadeKgL = row["densidade_kg_l"] != DBNull.Value ? Convert.ToDecimal(row["densidade_kg_l"]) : null,
                Fornecedor = row["fornecedor"]?.ToString() ?? "",
                LoteTankId = row["lote_tank_id"]?.ToString() ?? "",
                Validado = Convert.ToBoolean(row["validado"]),
                Observacoes = row["observacoes"]?.ToString() ?? "",
                AssinaturaAutorizado = row["assinatura_autorizado"]?.ToString() ?? "",
                StatusUG = row.Table.Columns.Contains("status_ug") ? row["status_ug"]?.ToString() ?? "" : "",
                SondagemTurnos = row.Table.Columns.Contains("sondagem_turnos") ? row["sondagem_turnos"]?.ToString() ?? "" : "",
                NivelMaxCm = row.Table.Columns.Contains("nivel_max_cm") && row["nivel_max_cm"] != DBNull.Value ? Convert.ToDouble(row["nivel_max_cm"]) : null,
                NivelAtualCm = row.Table.Columns.Contains("nivel_atual_cm") && row["nivel_atual_cm"] != DBNull.Value ? Convert.ToDouble(row["nivel_atual_cm"]) : null,
                FluxometroInicialM3 = row.Table.Columns.Contains("fluxometro_inicial_m3") && row["fluxometro_inicial_m3"] != DBNull.Value ? Convert.ToDouble(row["fluxometro_inicial_m3"]) : null,
                FluxometroFinalM3 = row.Table.Columns.Contains("fluxometro_final_m3") && row["fluxometro_final_m3"] != DBNull.Value ? Convert.ToDouble(row["fluxometro_final_m3"]) : null,
                Justificativas = row.Table.Columns.Contains("justificativas") ? row["justificativas"]?.ToString() ?? "" : "",
                Problemas = row.Table.Columns.Contains("problemas") ? row["problemas"]?.ToString() ?? "" : "",
                OrigemOleo = row.Table.Columns.Contains("origem_oleo") ? row["origem_oleo"]?.ToString() ?? "NEW_LUBE_OIL" : "NEW_LUBE_OIL"
            };
        }

        public DataTable GetHistoricoByPeriodoEOrigem(DateTime inicio, DateTime fim, string origem)
        {
            string sql = @"
                SELECT * FROM reposicao_oleo_lubrificante_historico
                WHERE DATE(data_operacional) >= DATE(?) 
                  AND DATE(data_operacional) <= DATE(?)
                  AND COALESCE(origem_oleo, 'NEW_LUBE_OIL') = ?
                ORDER BY data_operacional DESC, id DESC";

            try
            {
                return _dbManager.ExecuteQuery(sql, ("inicio", inicio), ("fim", fim), ("origem", origem));
            }
            catch (Exception ex) when (ex.Message.Contains("no such column: origem_oleo", StringComparison.OrdinalIgnoreCase) 
                                    || ex.Message.Contains("SQL logic error", StringComparison.OrdinalIgnoreCase))
            {
                System.Diagnostics.Debug.WriteLine($"[RepOleoRepository] Coluna origem_oleo ausente. Aplicando fallback sem filtro de origem. Erro: {ex.Message}");

                try
                {
                    string fallbackSql = @"
                        SELECT * FROM reposicao_oleo_lubrificante_historico
                        WHERE DATE(data_operacional) >= DATE(?) 
                          AND DATE(data_operacional) <= DATE(?)
                        ORDER BY data_operacional DESC, id DESC";

                    return _dbManager.ExecuteQuery(fallbackSql, ("inicio", inicio), ("fim", fim));
                }
                catch (Exception fallbackEx)
                {
                    System.Diagnostics.Debug.WriteLine($"[RepOleoRepository] Erro no fallback também: {fallbackEx.Message}. Retornando DataTable vazia.");
                    return new DataTable(); // Retorna tabela vazia em caso de erro persistente
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RepOleoRepository] Erro inesperado em GetHistoricoByPeriodoEOrigem: {ex.Message}");
                return new DataTable(); // Retorna tabela vazia para exceções inesperadas
            }
        }

        public List<RepOleoLubrificante> DataTableToList(DataTable dt)
        {
            var list = new List<RepOleoLubrificante>();
            foreach (DataRow row in dt.Rows)
            {
                list.Add(DataRowToModel(row));
            }
            return list;
        }

        public void DeleteReposicao(int id)
        {
            string sql = "DELETE FROM reposicao_oleo_lubrificante WHERE id = ?";
            _dbManager.ExecuteCommand(sql, ("id", id));
        }
    }

    /// <summary>
    /// Repositorio para Abastecimento de Diesel
    /// </summary>
    public class AbastecimentoDieselRepository : GenericOperationalRepository
    {
        public AbastecimentoDieselRepository(DatabaseManager dbManager)
            : base(dbManager, "abastecimento_diesel") { }

        public int CreateAbastecimento(AbastecimentoDiesel abastecimento)
        {
            string sql = @"
                INSERT INTO abastecimento_diesel (
                    data_operacional, timestamp_sistema, usuario_id, is_locked,
                    mes, dia, motor_numero, leitura_anterior, leitura_atual,
                    quantidade_abastecida, unidade, preco_unitario, custo_total,
                    numero_nfe, fornecedor, tanque_destino, motorista, placa_caminhao,
                    observacoes
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(sql,
                ("data_operacional", abastecimento.DataOperacional),
                ("timestamp_sistema", abastecimento.TimestampSistema),
                ("usuario_id", abastecimento.UsuarioId ?? (object)DBNull.Value),
                ("is_locked", abastecimento.IsLocked ? 1 : 0),
                ("mes", abastecimento.Mes),
                ("dia", abastecimento.Dia ?? (object)DBNull.Value),
                ("motor_numero", abastecimento.MotorNumero ?? (object)DBNull.Value),
                ("leitura_anterior", abastecimento.LeituraAnterior ?? (object)DBNull.Value),
                ("leitura_atual", abastecimento.LeituraAtual ?? (object)DBNull.Value),
                ("quantidade_abastecida", abastecimento.QuantidadeAbastecida ?? (object)DBNull.Value),
                ("unidade", abastecimento.Unidade),
                ("preco_unitario", abastecimento.PrecoUnitario ?? (object)DBNull.Value),
                ("custo_total", abastecimento.CustoTotal ?? (object)DBNull.Value),
                ("numero_nfe", abastecimento.NumeroNFe),
                ("fornecedor", abastecimento.Fornecedor),
                ("tanque_destino", abastecimento.TanqueDestino),
                ("motorista", abastecimento.Motorista),
                ("placa_caminhao", abastecimento.PlacaCaminhao),
                ("observacoes", abastecimento.Observacoes)
            );

            return Convert.ToInt32(_dbManager.ExecuteScalar("SELECT last_insert_rowid()"));
        }

        public void ArchiveByDate(DateTime dataOperacional)
        {
            string sql = @"
                INSERT OR IGNORE INTO abastecimento_diesel_historico (
                    origem_id, data_operacional, timestamp_sistema, usuario_id, mes, dia,
                    motor_numero, leitura_anterior, leitura_atual, quantidade_abastecida,
                    unidade, preco_unitario, custo_total, numero_nfe, fornecedor,
                    tanque_destino, motorista, placa_caminhao, observacoes, arquivado_em
                )
                SELECT
                    id, data_operacional, timestamp_sistema, usuario_id, mes, dia,
                    motor_numero, leitura_anterior, leitura_atual, quantidade_abastecida,
                    unidade, preco_unitario, custo_total, numero_nfe, fornecedor,
                    tanque_destino, motorista, placa_caminhao, observacoes, CURRENT_TIMESTAMP
                FROM abastecimento_diesel
                WHERE DATE(data_operacional) = DATE(?)";

            _dbManager.ExecuteCommand(sql, ("data_operacional", dataOperacional));
        }

        public DataTable GetHistoricoByMotor(int motorNumero)
        {
            string sql = @"
                SELECT * FROM abastecimento_diesel_historico
                WHERE motor_numero = ?
                ORDER BY data_operacional DESC, id DESC";

            return _dbManager.ExecuteQuery(sql, ("motor_numero", motorNumero));
        }

        public DataTable GetHistoricoByPeriodo(DateTime inicio, DateTime fim)
        {
            string sql = @"
                SELECT * FROM abastecimento_diesel_historico
                WHERE DATE(data_operacional) >= DATE(?) AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC, id DESC";

            return _dbManager.ExecuteQuery(sql, ("inicio", inicio), ("fim", fim));
        }

        public DataTable GetHistoricoByMotorEPeriodo(int motorNumero, DateTime inicio, DateTime fim)
        {
            string sql = @"
                SELECT * FROM abastecimento_diesel_historico
                WHERE motor_numero = ?
                  AND DATE(data_operacional) >= DATE(?)
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC, id DESC";

            return _dbManager.ExecuteQuery(sql, ("motor_numero", motorNumero), ("inicio", inicio), ("fim", fim));
        }
    }

    /// <summary>
    /// Repositório para Controle de Abastecimento de Diesel
    /// </summary>
    public class DieselControleRepository
    {
        private readonly DatabaseManager _dbManager;
        private readonly OperationalSettingsRepository _settingsRepository;

        public DieselControleRepository(DatabaseManager dbManager)
        {
            _dbManager = dbManager ?? throw new ArgumentNullException(nameof(dbManager));
            _settingsRepository = new OperationalSettingsRepository(dbManager);
        }

        #region === CALDEIRA AUXILIAR ===

        public List<DieselCaldeira> GetCaldeiraByMonth(DateTime anyDateInMonth)
        {
            var inicio = new DateTime(anyDateInMonth.Year, anyDateInMonth.Month, 1);
            var fim = inicio.AddMonths(1).AddDays(-1);

            var dt = _dbManager.ExecuteQuery(
                @"SELECT * FROM diesel_caldeira
                  WHERE DATE(data_operacional) >= DATE(?)
                    AND DATE(data_operacional) <= DATE(?)
                    AND is_archived = 0
                  ORDER BY data_operacional, hora",
                ("inicio", inicio),
                ("fim", fim));

            var lista = new List<DieselCaldeira>();
            foreach (DataRow row in dt.Rows)
            {
                lista.Add(MapCaldeira(row));
            }
            return lista;
        }

        public void SaveCaldeira(DieselCaldeira caldeira)
        {
            if (caldeira.Id == 0)
            {
                _dbManager.ExecuteCommand(
                    @"INSERT INTO diesel_caldeira 
                      (data_operacional, hora, fluxometro_inicial, fluxometro_final, regua_inicial, regua_final, usuario_id, timestamp_sistema, is_locked, is_archived)
                      VALUES (?, ?, ?, ?, ?, ?, ?, CURRENT_TIMESTAMP, 0, 0)",
                    ("data", caldeira.DataOperacional.Date),
                    ("hora", caldeira.Hora.ToString()),
                    ("flux_ini", caldeira.FluxometroInicial ?? (object)DBNull.Value),
                    ("flux_fim", caldeira.FluxometroFinal ?? (object)DBNull.Value),
                    ("regua_ini", caldeira.ReguaInicial ?? (object)DBNull.Value),
                    ("regua_fim", caldeira.ReguaFinal ?? (object)DBNull.Value),
                    ("user", caldeira.UsuarioId ?? (object)DBNull.Value));
            }
            else
            {
                _dbManager.ExecuteCommand(
                    @"UPDATE diesel_caldeira
                      SET data_operacional = ?, hora = ?, fluxometro_inicial = ?, fluxometro_final = ?,
                          regua_inicial = ?, regua_final = ?, usuario_id = ?, timestamp_sistema = CURRENT_TIMESTAMP
                      WHERE id = ?",
                    ("data", caldeira.DataOperacional.Date),
                    ("hora", caldeira.Hora.ToString()),
                    ("flux_ini", caldeira.FluxometroInicial ?? (object)DBNull.Value),
                    ("flux_fim", caldeira.FluxometroFinal ?? (object)DBNull.Value),
                    ("regua_ini", caldeira.ReguaInicial ?? (object)DBNull.Value),
                    ("regua_fim", caldeira.ReguaFinal ?? (object)DBNull.Value),
                    ("user", caldeira.UsuarioId ?? (object)DBNull.Value),
                    ("id", caldeira.Id));
            }
        }

        public void DeleteCaldeira(int id)        {
            _dbManager.ExecuteCommand("DELETE FROM diesel_caldeira WHERE id = ?", ("id", id));
        }

        #endregion

        #region === BLACK START ===

        public List<DieselBlackStart> GetBlackStartByMonth(DateTime anyDateInMonth)
        {
            var inicio = new DateTime(anyDateInMonth.Year, anyDateInMonth.Month, 1);
            var fim = inicio.AddMonths(1).AddDays(-1);

            var dt = _dbManager.ExecuteQuery(
                @"SELECT * FROM diesel_black_start
                  WHERE DATE(data_operacional) >= DATE(?)
                    AND DATE(data_operacional) <= DATE(?)
                    AND is_archived = 0
                  ORDER BY data_operacional, hora",
                ("inicio", inicio),
                ("fim", fim));

            var lista = new List<DieselBlackStart>();
            foreach (DataRow row in dt.Rows)
            {
                lista.Add(MapBlackStart(row));
            }
            return lista;
        }

        public void SaveBlackStart(DieselBlackStart black)
        {
            if (black.Id == 0)
            {
                _dbManager.ExecuteCommand(
                    @"INSERT INTO diesel_black_start 
                      (data_operacional, hora, fluxometro_inicial, fluxometro_final, usuario_id, timestamp_sistema, is_locked, is_archived)
                      VALUES (?, ?, ?, ?, ?, CURRENT_TIMESTAMP, 0, 0)",
                    ("data", black.DataOperacional.Date),
                    ("hora", black.Hora.ToString()),
                    ("flux_ini", black.FluxometroInicial ?? (object)DBNull.Value),
                    ("flux_fim", black.FluxometroFinal ?? (object)DBNull.Value),
                    ("user", black.UsuarioId ?? (object)DBNull.Value));
            }
            else
            {
                _dbManager.ExecuteCommand(
                    @"UPDATE diesel_black_start
                      SET data_operacional = ?, hora = ?, fluxometro_inicial = ?, fluxometro_final = ?,
                          usuario_id = ?, timestamp_sistema = CURRENT_TIMESTAMP
                      WHERE id = ?",
                    ("data", black.DataOperacional.Date),
                    ("hora", black.Hora.ToString()),
                    ("flux_ini", black.FluxometroInicial ?? (object)DBNull.Value),
                    ("flux_fim", black.FluxometroFinal ?? (object)DBNull.Value),
                    ("user", black.UsuarioId ?? (object)DBNull.Value),
                    ("id", black.Id));
            }
        }

        public void DeleteBlackStart(int id)
        {
            _dbManager.ExecuteCommand("DELETE FROM diesel_black_start WHERE id = ?", ("id", id));
        }

        #endregion

        #region === INCêNDIO ===

        public List<DieselIncendio> GetIncendioByMonth(DateTime anyDateInMonth)
        {
            var inicio = new DateTime(anyDateInMonth.Year, anyDateInMonth.Month, 1);
            var fim = inicio.AddMonths(1).AddDays(-1);

            var dt = _dbManager.ExecuteQuery(
                @"SELECT * FROM diesel_incendio
                  WHERE DATE(data_operacional) >= DATE(?)
                    AND DATE(data_operacional) <= DATE(?)
                    AND is_archived = 0
                  ORDER BY data_operacional, hora",
                ("inicio", inicio),
                ("fim", fim));

            var lista = new List<DieselIncendio>();
            foreach (DataRow row in dt.Rows)
            {
                lista.Add(MapIncendio(row));
            }
            return lista;
        }

        public void SaveIncendio(DieselIncendio incendio)
        {
            if (incendio.Id == 0)
            {
                _dbManager.ExecuteCommand(
                    @"INSERT INTO diesel_incendio 
                      (data_operacional, hora, consumido, usuario_id, timestamp_sistema, is_locked, is_archived)
                      VALUES (?, ?, ?, ?, CURRENT_TIMESTAMP, 0, 0)",
                    ("data", incendio.DataOperacional.Date),
                    ("hora", incendio.Hora.ToString()),
                    ("consumido", incendio.Consumido ?? (object)DBNull.Value),
                    ("user", incendio.UsuarioId ?? (object)DBNull.Value));
            }
            else
            {
                _dbManager.ExecuteCommand(
                    @"UPDATE diesel_incendio
                      SET data_operacional = ?, hora = ?, consumido = ?,
                          usuario_id = ?, timestamp_sistema = CURRENT_TIMESTAMP
                      WHERE id = ?",
                    ("data", incendio.DataOperacional.Date),
                    ("hora", incendio.Hora.ToString()),
                    ("consumido", incendio.Consumido ?? (object)DBNull.Value),
                    ("user", incendio.UsuarioId ?? (object)DBNull.Value),
                    ("id", incendio.Id));
            }
        }

        public void DeleteIncendio(int id)
        {
            _dbManager.ExecuteCommand("DELETE FROM diesel_incendio WHERE id = ?", ("id", id));
        }

        #endregion

        #region === LIMPEZA ===

        public List<DieselLimpeza> GetLimpezaByMonth(DateTime anyDateInMonth)
        {
            var inicio = new DateTime(anyDateInMonth.Year, anyDateInMonth.Month, 1);
            var fim = inicio.AddMonths(1).AddDays(-1);

            var dt = _dbManager.ExecuteQuery(
                @"SELECT * FROM diesel_limpeza
                  WHERE DATE(data_operacional) >= DATE(?)
                    AND DATE(data_operacional) <= DATE(?)
                    AND is_archived = 0
                  ORDER BY data_operacional, hora",
                ("inicio", inicio),
                ("fim", fim));

            var lista = new List<DieselLimpeza>();
            foreach (DataRow row in dt.Rows)
            {
                lista.Add(MapLimpeza(row));
            }
            return lista;
        }

        public void SaveLimpeza(DieselLimpeza limpeza)
        {
            if (limpeza.Id == 0)
            {
                _dbManager.ExecuteCommand(
                    @"INSERT INTO diesel_limpeza 
                      (data_operacional, hora, consumido, observacoes, usuario_id, timestamp_sistema, is_locked, is_archived)
                      VALUES (?, ?, ?, ?, ?, CURRENT_TIMESTAMP, 0, 0)",
                    ("data", limpeza.DataOperacional.Date),
                    ("hora", limpeza.Hora.ToString()),
                    ("consumido", limpeza.Consumido ?? (object)DBNull.Value),
                    ("obs", limpeza.Observacoes),
                    ("user", limpeza.UsuarioId ?? (object)DBNull.Value));
            }
            else
            {
                _dbManager.ExecuteCommand(
                    @"UPDATE diesel_limpeza
                      SET data_operacional = ?, hora = ?, consumido = ?, observacoes = ?,
                          usuario_id = ?, timestamp_sistema = CURRENT_TIMESTAMP
                      WHERE id = ?",
                    ("data", limpeza.DataOperacional.Date),
                    ("hora", limpeza.Hora.ToString()),
                    ("consumido", limpeza.Consumido ?? (object)DBNull.Value),
                    ("obs", limpeza.Observacoes),
                    ("user", limpeza.UsuarioId ?? (object)DBNull.Value),
                    ("id", limpeza.Id));
            }
        }

        public void DeleteLimpeza(int id)
        {
            _dbManager.ExecuteCommand("DELETE FROM diesel_limpeza WHERE id = ?", ("id", id));
        }

        #endregion

        #region === VISÃO GERAL / CÁLCULOS ===

        public Dictionary<string, object> GetVisaoGeralDia(DateTime operationalDate)
        {
            decimal densidade = Convert.ToDecimal(_settingsRepository.GetDensidadeLFOKgDm3());

            decimal caldeiraLitros = GetCaldeiraConsumoLitros(operationalDate.Date, operationalDate.Date);
            decimal blackLitros = GetBlackStartConsumoLitros(operationalDate.Date, operationalDate.Date);
            decimal incendioLitros = GetIncendioConsumoLitros(operationalDate.Date, operationalDate.Date);
            decimal limpezaLitros = GetLimpezaConsumoLitros(operationalDate.Date, operationalDate.Date);

            decimal caldeiraKg = caldeiraLitros * densidade;
            decimal blackKg = blackLitros * densidade;
            decimal incendioKg = incendioLitros * densidade;
            decimal limpezaKg = limpezaLitros * densidade;

            decimal totalLitros = caldeiraLitros + blackLitros + incendioLitros + limpezaLitros;
            decimal totalKg = caldeiraKg + blackKg + incendioKg + limpezaKg;

            return new Dictionary<string, object>
            {
                ["CaldeiraConsumoLitros"] = caldeiraLitros,
                ["CaldeiraConsumoKg"] = caldeiraKg,
                ["BlackStartConsumoLitros"] = blackLitros,
                ["BlackStartConsumoKg"] = blackKg,
                ["IncendioConsumoLitros"] = incendioLitros,
                ["IncendioConsumoKg"] = incendioKg,
                ["LimpezaConsumoLitros"] = limpezaLitros,
                ["LimpezaConsumoKg"] = limpezaKg,
                ["TotalConsumoLitros"] = totalLitros,
                ["TotalConsumoKg"] = totalKg
            };
        }

        public Dictionary<string, object> GetVisaoGeralMes(DateTime anyDateInMonth)
        {
            var inicio = new DateTime(anyDateInMonth.Year, anyDateInMonth.Month, 1);
            var fim = inicio.AddMonths(1).AddDays(-1);
            decimal densidade = Convert.ToDecimal(_settingsRepository.GetDensidadeLFOKgDm3());

            // Caldeira
            decimal caldeiraLitros = GetCaldeiraConsumoLitros(inicio, fim);
            decimal caldeiraKg = caldeiraLitros * densidade;

            // Black Start
            decimal blackLitros = GetBlackStartConsumoLitros(inicio, fim);
            decimal blackKg = blackLitros * densidade;

            // Incêndio
            decimal incendioLitros = GetIncendioConsumoLitros(inicio, fim);
            decimal incendioKg = incendioLitros * densidade;

            // Limpeza
            decimal limpezaLitros = GetLimpezaConsumoLitros(inicio, fim);
            decimal limpezaKg = limpezaLitros * densidade;

            // Totais
            decimal totalLitros = caldeiraLitros + blackLitros + incendioLitros + limpezaLitros;
            decimal totalKg = caldeiraKg + blackKg + incendioKg + limpezaKg;

            // Dias no mês para média
            int diasNoMes = DateTime.DaysInMonth(anyDateInMonth.Year, anyDateInMonth.Month);

            var resultado = new Dictionary<string, object>
            {
                // Caldeira
                ["CaldeiraConsumoLitros"] = caldeiraLitros,
                ["CaldeiraConsumoKg"] = caldeiraKg,
                ["CaldeiraMediaDiariaLitros"] = diasNoMes > 0 ? caldeiraLitros / diasNoMes : 0m,
                ["CaldeiraMediaDiariaKg"] = diasNoMes > 0 ? caldeiraKg / diasNoMes : 0m,

                // Black Start
                ["BlackStartConsumoLitros"] = blackLitros,
                ["BlackStartConsumoKg"] = blackKg,
                ["BlackStartMediaDiariaLitros"] = diasNoMes > 0 ? blackLitros / diasNoMes : 0m,
                ["BlackStartMediaDiariaKg"] = diasNoMes > 0 ? blackKg / diasNoMes : 0m,

                // Incêndio
                ["IncendioConsumoLitros"] = incendioLitros,
                ["IncendioConsumoKg"] = incendioKg,                ["IncendioMediaDiariaLitros"] = diasNoMes > 0 ? incendioLitros / diasNoMes : 0m,
                ["IncendioMediaDiariaKg"] = diasNoMes > 0 ? incendioKg / diasNoMes : 0m,

                // Limpeza
                ["LimpezaConsumoLitros"] = limpezaLitros,
                ["LimpezaConsumoKg"] = limpezaKg,
                ["LimpezaMediaDiariaLitros"] = diasNoMes > 0 ? limpezaLitros / diasNoMes : 0m,
                ["LimpezaMediaDiariaKg"] = diasNoMes > 0 ? limpezaKg / diasNoMes : 0m,

                // Total
                ["TotalConsumoLitros"] = totalLitros,
                ["TotalConsumoKg"] = totalKg,
            
            // Estoque Tanque Diesel (PBF 901)
            ["EstoqueTanqueInicial"] = GetEstoqueTanqueInicial(anyDateInMonth),
            ["EstoqueTanqueAtual"] = GetEstoqueTanqueAtual(anyDateInMonth),
        };

        return resultado;
    }

    /// <summary>
    /// Obtém estoque inicial do tanque de diesel (leitura de meia-noite do primeiro dia do mês ou dia anterior)
    /// </summary>
    public decimal GetEstoqueTanqueInicial(DateTime date)
    {
        try
        {
            // Buscar leitura de meia-noite do tanque PBF 901 do dia anterior ao início do mês
            var primeiroDiaMes = new DateTime(date.Year, date.Month, 1);
            var diaAnterior = primeiroDiaMes.AddDays(-1);
            
            string sql = @"
                SELECT valor_leitura
                FROM leituras_meia_noite
                WHERE DATE(data_operacional) = DATE(?)
                  AND CAST(numero_leitura AS TEXT) = 'TANQUE_DIESEL_PBF901'
                ORDER BY id DESC
                LIMIT 1";
                
            var result = _dbManager.ExecuteScalar(sql, ("data", diaAnterior));
            
            if (result != null && result != DBNull.Value)
            {
                return Convert.ToDecimal(result);
            }

            // Fallback para nova estrutura de leituras
            string sqlFallback = @"
                SELECT reading_value
                FROM MidnightReadingValues v
                JOIN MidnightReadingSessions s ON s.id = v.session_id
                WHERE DATE(s.reading_date) = DATE(?)
                  AND v.tag_name = 'TANQUE_DIESEL_PBF901'
                ORDER BY v.id DESC
                LIMIT 1";

            var fallback = _dbManager.ExecuteScalar(sqlFallback, ("data", diaAnterior));
            if (fallback != null && fallback != DBNull.Value)
            {
                return Convert.ToDecimal(fallback);
            }
            
            return 0m;
        }
        catch
        {
            return 0m;
        }
    }

    /// <summary>
    /// Calcula estoque atual teórico: Estoque Inicial + Abastecimentos - Consumos
    /// </summary>
    public decimal GetEstoqueTanqueAtual(DateTime date)
    {
        try
        {
            decimal estoqueInicial = GetEstoqueTanqueInicial(date);
            
            var inicio = new DateTime(date.Year, date.Month, 1);
            var fim = date.Date;
            
            // Somar abastecimentos do mês (se houver tabela de abastecimento)
            decimal abastecimentos = 0m;
            try
            {
                string sqlAbast = @"
                    SELECT COALESCE(SUM(quantidade_abastecida), 0)
                    FROM abastecimento_diesel
                    WHERE DATE(data_operacional) >= DATE(?)
                      AND DATE(data_operacional) <= DATE(?)";
                      
                var resultAbast = _dbManager.ExecuteScalar(sqlAbast, ("inicio", inicio), ("fim", fim));
                if (resultAbast != null && resultAbast != DBNull.Value)
                {
                    abastecimentos = Convert.ToDecimal(resultAbast);
                }
            }
            catch { }
            
            // Subtrair consumos totais
            decimal consumos = 0m;
            
            // Caldeira (fluxômetro)
            string sqlCaldeira = @"
                SELECT COALESCE(SUM(fluxometro_final - fluxometro_inicial), 0)
                FROM diesel_caldeira
                WHERE DATE(data_operacional) >= DATE(?)
                  AND DATE(data_operacional) <= DATE(?)
                  AND fluxometro_inicial IS NOT NULL 
                  AND fluxometro_final IS NOT NULL";
                  
            var resCaldeira = _dbManager.ExecuteScalar(sqlCaldeira, ("inicio", inicio), ("fim", fim));
            consumos += (resCaldeira != null && resCaldeira != DBNull.Value) ? Convert.ToDecimal(resCaldeira) : 0m;
            
            // Black Start (fluxômetro)
            string sqlBlack = @"
                SELECT COALESCE(SUM(fluxometro_final - fluxometro_inicial), 0)
                FROM diesel_black_start
                WHERE DATE(data_operacional) >= DATE(?)
                  AND DATE(data_operacional) <= DATE(?)
                  AND fluxometro_inicial IS NOT NULL
                  AND fluxometro_final IS NOT NULL";
                  
            var resBlack = _dbManager.ExecuteScalar(sqlBlack, ("inicio", inicio), ("fim", fim));
            consumos += (resBlack != null && resBlack != DBNull.Value) ? Convert.ToDecimal(resBlack) : 0m;
            
            // Incêndio (consumido direto)
            string sqlIncendio = @"
                SELECT COALESCE(SUM(consumido), 0)
                FROM diesel_incendio
                WHERE DATE(data_operacional) >= DATE(?)
                  AND DATE(data_operacional) <= DATE(?)";
                  
            var resIncendio = _dbManager.ExecuteScalar(sqlIncendio, ("inicio", inicio), ("fim", fim));
            consumos += (resIncendio != null && resIncendio != DBNull.Value) ? Convert.ToDecimal(resIncendio) : 0m;
            
            // Limpeza (consumido direto)
            string sqlLimpeza = @"
                SELECT COALESCE(SUM(consumido), 0)
                FROM diesel_limpeza
                WHERE DATE(data_operacional) >= DATE(?)
                  AND DATE(data_operacional) <= DATE(?)";
                  
            var resLimpeza = _dbManager.ExecuteScalar(sqlLimpeza, ("inicio", inicio), ("fim", fim));
            consumos += (resLimpeza != null && resLimpeza != DBNull.Value) ? Convert.ToDecimal(resLimpeza) : 0m;
            
            return estoqueInicial + abastecimentos - consumos;
        }
        catch
        {
            return 0m;
        }
    }

    #endregion

    #region === LOCK E ARCHIVE ===

    private decimal GetCaldeiraConsumoLitros(DateTime inicio, DateTime fim)
    {
        var dt = _dbManager.ExecuteQuery(
            @"SELECT COALESCE(SUM(fluxometro_final - fluxometro_inicial), 0) AS consumo_litros
              FROM diesel_caldeira
              WHERE DATE(data_operacional) >= DATE(?) AND DATE(data_operacional) <= DATE(?)
                                AND fluxometro_inicial IS NOT NULL AND fluxometro_final IS NOT NULL",
            ("inicio", inicio),
            ("fim", fim));

        return ToDecimal(dt.Rows[0], "consumo_litros") ?? 0m;
    }

    private decimal GetBlackStartConsumoLitros(DateTime inicio, DateTime fim)
    {
        var dt = _dbManager.ExecuteQuery(
            @"SELECT COALESCE(SUM(fluxometro_final - fluxometro_inicial), 0) AS consumo_litros
              FROM diesel_black_start
              WHERE DATE(data_operacional) >= DATE(?) AND DATE(data_operacional) <= DATE(?)
                                AND fluxometro_inicial IS NOT NULL AND fluxometro_final IS NOT NULL",
            ("inicio", inicio),
            ("fim", fim));

        return ToDecimal(dt.Rows[0], "consumo_litros") ?? 0m;
    }

    private decimal GetIncendioConsumoLitros(DateTime inicio, DateTime fim)
    {
        var dt = _dbManager.ExecuteQuery(
            @"SELECT COALESCE(SUM(consumido), 0) AS consumo_litros
              FROM diesel_incendio
                            WHERE DATE(data_operacional) >= DATE(?) AND DATE(data_operacional) <= DATE(?)",
            ("inicio", inicio),
            ("fim", fim));

        return ToDecimal(dt.Rows[0], "consumo_litros") ?? 0m;
    }

    private decimal GetLimpezaConsumoLitros(DateTime inicio, DateTime fim)
    {
        var dt = _dbManager.ExecuteQuery(
            @"SELECT COALESCE(SUM(consumido), 0) AS consumo_litros
              FROM diesel_limpeza
                            WHERE DATE(data_operacional) >= DATE(?) AND DATE(data_operacional) <= DATE(?)",
            ("inicio", inicio),
            ("fim", fim));

        return ToDecimal(dt.Rows[0], "consumo_litros") ?? 0m;
    }

    public void ArchiveAndLockByDate(DateTime dataOperacional)
        {
            // Caldeira
            _dbManager.ExecuteCommand(
                @"INSERT INTO diesel_caldeira_historico 
                  (origem_id, data_operacional, hora, fluxometro_inicial, fluxometro_final, regua_inicial, regua_final, usuario_id, timestamp_sistema, is_locked, is_archived, arquivado_em)
                  SELECT id, data_operacional, hora, fluxometro_inicial, fluxometro_final, regua_inicial, regua_final, usuario_id, timestamp_sistema, is_locked, is_archived, CURRENT_TIMESTAMP
                  FROM diesel_caldeira
                  WHERE DATE(data_operacional) = DATE(?)",
                ("data", dataOperacional.Date));

            _dbManager.ExecuteCommand(
                "UPDATE diesel_caldeira SET is_locked = 1, is_archived = 1 WHERE DATE(data_operacional) = DATE(?)",
                ("data", dataOperacional.Date));

            // Black Start
            _dbManager.ExecuteCommand(
                @"INSERT INTO diesel_black_start_historico 
                  (origem_id, data_operacional, hora, fluxometro_inicial, fluxometro_final, usuario_id, timestamp_sistema, is_locked, is_archived, arquivado_em)
                  SELECT id, data_operacional, hora, fluxometro_inicial, fluxometro_final, usuario_id, timestamp_sistema, is_locked, is_archived, CURRENT_TIMESTAMP
                  FROM diesel_black_start
                  WHERE DATE(data_operacional) = DATE(?)",
                ("data", dataOperacional.Date));

            _dbManager.ExecuteCommand(
                "UPDATE diesel_black_start SET is_locked = 1, is_archived = 1 WHERE DATE(data_operacional) = DATE(?)",
                ("data", dataOperacional.Date));

            // Incêndio
            _dbManager.ExecuteCommand(
                @"INSERT INTO diesel_incendio_historico 
                  (origem_id, data_operacional, hora, consumido, usuario_id, timestamp_sistema, is_locked, is_archived, arquivado_em)
                  SELECT id, data_operacional, hora, consumido, usuario_id, timestamp_sistema, is_locked, is_archived, CURRENT_TIMESTAMP
                  FROM diesel_incendio
                  WHERE DATE(data_operacional) = DATE(?)",
                ("data", dataOperacional.Date));

            _dbManager.ExecuteCommand(
                "UPDATE diesel_incendio SET is_locked = 1, is_archived = 1 WHERE DATE(data_operacional) = DATE(?)",
                ("data", dataOperacional.Date));

            // Limpeza
            _dbManager.ExecuteCommand(
                @"INSERT INTO diesel_limpeza_historico 
                  (origem_id, data_operacional, hora, consumido, observacoes, usuario_id, timestamp_sistema, is_locked, is_archived, arquivado_em)
                  SELECT id, data_operacional, hora, consumido, observacoes, usuario_id, timestamp_sistema, is_locked, is_archived, CURRENT_TIMESTAMP
                  FROM diesel_limpeza
                  WHERE DATE(data_operacional) = DATE(?)",
                ("data", dataOperacional.Date));

            _dbManager.ExecuteCommand(
                "UPDATE diesel_limpeza SET is_locked = 1, is_archived = 1 WHERE DATE(data_operacional) = DATE(?)",
                ("data", dataOperacional.Date));
        }

        #endregion

        #region === MAPPERS ===

        private DieselCaldeira MapCaldeira(DataRow row)
        {
            return new DieselCaldeira
            {
                Id = Convert.ToInt32(row["id"]),
                DataOperacional = Convert.ToDateTime(row["data_operacional"]),
                Hora = TimeSpan.Parse(row["hora"].ToString() ?? "00:00"),
                FluxometroInicial = ToDecimal(row, "fluxometro_inicial"),
                FluxometroFinal = ToDecimal(row, "fluxometro_final"),
                ReguaInicial = ToDecimal(row, "regua_inicial"),
                ReguaFinal = ToDecimal(row, "regua_final"),
                UsuarioId = row["usuario_id"] != DBNull.Value ? Convert.ToInt32(row["usuario_id"]) : null,
                TimestampSistema = Convert.ToDateTime(row["timestamp_sistema"]),
                IsLocked = Convert.ToInt32(row["is_locked"]) == 1,
                IsArchived = Convert.ToInt32(row["is_archived"]) == 1
            };
        }

        private DieselBlackStart MapBlackStart(DataRow row)
        {
            return new DieselBlackStart
            {
                Id = Convert.ToInt32(row["id"]),
                DataOperacional = Convert.ToDateTime(row["data_operacional"]),
                Hora = TimeSpan.Parse(row["hora"].ToString() ?? "00:00"),
                FluxometroInicial = ToDecimal(row, "fluxometro_inicial"),
                FluxometroFinal = ToDecimal(row, "fluxometro_final"),
                UsuarioId = row["usuario_id"] != DBNull.Value ? Convert.ToInt32(row["usuario_id"]) : null,
                TimestampSistema = Convert.ToDateTime(row["timestamp_sistema"]),
                IsLocked = Convert.ToInt32(row["is_locked"]) == 1,
                IsArchived = Convert.ToInt32(row["is_archived"]) == 1
            };
        }

        private DieselIncendio MapIncendio(DataRow row)
        {
            return new DieselIncendio
            {
                Id = Convert.ToInt32(row["id"]),
                DataOperacional = Convert.ToDateTime(row["data_operacional"]),
                Hora = TimeSpan.Parse(row["hora"].ToString() ?? "00:00"),
                Consumido = ToDecimal(row, "consumido"),
                UsuarioId = row["usuario_id"] != DBNull.Value ? Convert.ToInt32(row["usuario_id"]) : null,
                TimestampSistema = Convert.ToDateTime(row["timestamp_sistema"]),
                IsLocked = Convert.ToInt32(row["is_locked"]) == 1,
                IsArchived = Convert.ToInt32(row["is_archived"]) == 1
            };
        }

        private DieselLimpeza MapLimpeza(DataRow row)
        {
            return new DieselLimpeza
            {
                Id = Convert.ToInt32(row["id"]),
                DataOperacional = Convert.ToDateTime(row["data_operacional"]),
                Hora = TimeSpan.Parse(row["hora"].ToString() ?? "00:00"),
                Consumido = ToDecimal(row, "consumido"),
                Observacoes = row["observacoes"]?.ToString() ?? string.Empty,
                UsuarioId = row["usuario_id"] != DBNull.Value ? Convert.ToInt32(row["usuario_id"]) : null,
                TimestampSistema = Convert.ToDateTime(row["timestamp_sistema"]),
                IsLocked = Convert.ToInt32(row["is_locked"]) == 1,
                IsArchived = Convert.ToInt32(row["is_archived"]) == 1
            };
        }

        private decimal? ToDecimal(DataRow row, string column)
        {
            if (!row.Table.Columns.Contains(column) || row[column] == DBNull.Value)
                return null;
            return Convert.ToDecimal(row[column]);
        }

        #endregion
    }

    /// <summary>
    /// Repositorio para Reposicao de Lub Oil QAM
    /// </summary>
    public class ReposicaoOilQamRepository : GenericOperationalRepository
    {
        public ReposicaoOilQamRepository(DatabaseManager dbManager)
            : base(dbManager, "reposicao_oil_qam") { }

        public int CreateReposicao(ReposicaoOilQam reposicao)
        {
            string sql = @"
                INSERT INTO reposicao_oil_qam (
                    data_operacional, timestamp_sistema, usuario_id, is_locked,
                    numero_sequencial, motor_numero, dia, regua_inicial_cm, regua_final_cm,
                    equipamento_qam, status, observacoes
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(sql,
                ("data_operacional", reposicao.DataOperacional),
                ("timestamp_sistema", reposicao.TimestampSistema),
                ("usuario_id", reposicao.UsuarioId ?? (object)DBNull.Value),
                ("is_locked", reposicao.IsLocked ? 1 : 0),
                ("numero_sequencial", reposicao.NumeroSequencial ?? (object)DBNull.Value),
                ("motor_numero", reposicao.MotorNumero ?? (object)DBNull.Value),
                ("dia", reposicao.Dia ?? (object)DBNull.Value),
                ("regua_inicial_cm", reposicao.ReguaInicialCm ?? (object)DBNull.Value),
                ("regua_final_cm", reposicao.ReguaFinalCm ?? (object)DBNull.Value),
                ("equipamento_qam", reposicao.EquipamentoQam),
                ("status", reposicao.Status),
                ("observacoes", reposicao.Observacoes)
            );

            return Convert.ToInt32(_dbManager.ExecuteScalar("SELECT last_insert_rowid()"));
        }

        public int Create(ReposicaoOilQam reposicao)
        {
            return CreateReposicao(reposicao);
        }

        public DataTable GetByMotorEPeriodo(int motorNumero, DateTime inicio, DateTime fim)
        {
            string sql = @"
                SELECT * FROM reposicao_oil_qam
                WHERE motor_numero = ?
                  AND DATE(data_operacional) >= DATE(?)
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC, id DESC";

            return _dbManager.ExecuteQuery(sql,
                ("motor_numero", motorNumero),
                ("inicio", inicio),
                ("fim", fim));
        }

        public void Update(ReposicaoOilQam reposicao)
        {
            string sql = @"
                UPDATE reposicao_oil_qam 
                SET data_operacional = ?, timestamp_sistema = ?, usuario_id = ?, is_locked = ?,
                    numero_sequencial = ?, motor_numero = ?, dia = ?, regua_inicial_cm = ?,
                    regua_final_cm = ?, equipamento_qam = ?, status = ?, observacoes = ?
                WHERE id = ?";

            _dbManager.ExecuteCommand(sql,
                ("data_operacional", reposicao.DataOperacional),
                ("timestamp_sistema", reposicao.TimestampSistema),
                ("usuario_id", reposicao.UsuarioId ?? (object)DBNull.Value),
                ("is_locked", reposicao.IsLocked ? 1 : 0),
                ("numero_sequencial", reposicao.NumeroSequencial ?? (object)DBNull.Value),
                ("motor_numero", reposicao.MotorNumero ?? (object)DBNull.Value),
                ("dia", reposicao.Dia ?? (object)DBNull.Value),
                ("regua_inicial_cm", reposicao.ReguaInicialCm ?? (object)DBNull.Value),
                ("regua_final_cm", reposicao.ReguaFinalCm ?? (object)DBNull.Value),
                ("equipamento_qam", reposicao.EquipamentoQam),
                ("status", reposicao.Status),
                ("observacoes", reposicao.Observacoes),
                ("id", reposicao.Id)
            );
        }

        public void ArchiveByDate(DateTime dataOperacional)
        {
            string sql = @"
                INSERT OR IGNORE INTO reposicao_oil_qam_historico (
                    origem_id, data_operacional, timestamp_sistema, usuario_id,
                    numero_sequencial, motor_numero, dia, equipamento_qam,
                    quantidade_litros, viscosidade, data_reposicao, status,
                    observacoes, arquivado_em
                )
                SELECT
                    id, data_operacional, timestamp_sistema, usuario_id,
                    numero_sequencial, motor_numero, dia, equipamento_qam,
                    quantidade_litros, viscosidade, data_reposicao, status,
                    observacoes, CURRENT_TIMESTAMP
                FROM reposicao_oil_qam
                WHERE DATE(data_operacional) = DATE(?)";

            _dbManager.ExecuteCommand(sql, ("data_operacional", dataOperacional));
        }

        public DataTable GetHistoricoByMotor(int motorNumero)
        {
            string sql = @"
                SELECT * FROM reposicao_oil_qam_historico
                WHERE motor_numero = ?
                ORDER BY data_operacional DESC, id DESC";

            return _dbManager.ExecuteQuery(sql, ("motor_numero", motorNumero));
        }

        public DataTable GetHistoricoByPeriodo(DateTime inicio, DateTime fim)
        {
            string sql = @"
                SELECT * FROM reposicao_oil_qam_historico
                WHERE DATE(data_operacional) >= DATE(?) AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC, id DESC";

            return _dbManager.ExecuteQuery(sql, ("inicio", inicio), ("fim", fim));
        }

        public DataTable GetHistoricoByMotorEPeriodo(int motorNumero, DateTime inicio, DateTime fim)
        {
            string sql = @"
                SELECT * FROM reposicao_oil_qam_historico
                WHERE motor_numero = ?
                  AND DATE(data_operacional) >= DATE(?)
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC, id DESC";

            return _dbManager.ExecuteQuery(sql, ("motor_numero", motorNumero), ("inicio", inicio), ("fim", fim));
        }
    }

    /// <summary>
    /// Repositório para Lavagem de Turbina
    /// </summary>
    public class LavagemTurbinaRepository : GenericOperationalRepository
    {
        public LavagemTurbinaRepository(DatabaseManager dbManager) 
            : base(dbManager, "lavagem_turbina") { }

        public int CreateLavagem(LavagemTurbina lavagem)
        {
            string sql = @"
                INSERT INTO lavagem_turbina (
                    data_operacional, timestamp_sistema, usuario_id, is_locked,
                    numero_turbina, data_lavagem, tipo_lavagem, resultado,
                    tempo_duracao_minutos, observacoes
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(sql,
                ("data_operacional", lavagem.DataOperacional),
                ("timestamp_sistema", lavagem.TimestampSistema),
                ("usuario_id", lavagem.UsuarioId ?? (object)DBNull.Value),
                ("is_locked", lavagem.IsLocked ? 1 : 0),
                ("numero_turbina", lavagem.NumeroTurbina ?? (object)DBNull.Value),
                ("data_lavagem", lavagem.DataLavagem ?? (object)DBNull.Value),
                ("tipo_lavagem", lavagem.TipoLavagem),
                ("resultado", lavagem.Resultado),
                ("tempo_duracao_minutos", lavagem.TempoDuracaoMinutos ?? (object)DBNull.Value),
                ("observacoes", lavagem.Observacoes)
            );

            return Convert.ToInt32(_dbManager.ExecuteScalar("SELECT last_insert_rowid()"));
        }
    }

    /// <summary>
    /// Repositório para HMR Componentes (Manutenção Preventiva)
    /// </summary>
    public class HMRComponentesRepository : GenericOperationalRepository
    {
        public HMRComponentesRepository(DatabaseManager dbManager) 
            : base(dbManager, "hmr_componentes") { }

        public int CreateComponente(HMRComponentes componente)
        {
            string sql = @"
                INSERT INTO hmr_componentes (
                    data_operacional, timestamp_sistema, usuario_id, is_locked,
                    numero_componente, nome_componente, hmr_total, hmr_utilizado,
                    hmr_restante, status_manutencao, ultima_manutencao,
                    proxima_manutencao, observacoes
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(sql,
                ("data_operacional", componente.DataOperacional),
                ("timestamp_sistema", componente.TimestampSistema),
                ("usuario_id", componente.UsuarioId ?? (object)DBNull.Value),
                ("is_locked", componente.IsLocked ? 1 : 0),
                ("numero_componente", componente.NumeroComponente),
                ("nome_componente", componente.NomeComponente),
                ("hmr_total", componente.HmrTotal ?? (object)DBNull.Value),
                ("hmr_utilizado", componente.HmrUtilizado ?? (object)DBNull.Value),
                ("hmr_restante", componente.HmrRestante ?? (object)DBNull.Value),
                ("status_manutencao", componente.StatusManutencao),
                ("ultima_manutencao", componente.UltimaManutencao ?? (object)DBNull.Value),
                ("proxima_manutencao", componente.ProximaManutencao ?? (object)DBNull.Value),
                ("observacoes", componente.Observacoes)
            );

            return Convert.ToInt32(_dbManager.ExecuteScalar("SELECT last_insert_rowid()"));
        }

        public List<HMRComponentes> GetComponentesCriticos()
        {
            string sql = @"
                SELECT * FROM hmr_componentes 
                WHERE status_manutencao IN ('Aviso', 'Crítico')
                ORDER BY data_operacional DESC";

            DataTable dt = _dbManager.ExecuteQuery(sql);
            return dt.Rows.Cast<DataRow>()
                .Select(r => MapToComponente(r))
                .ToList();
        }

        private HMRComponentes MapToComponente(DataRow row)
        {
            return new HMRComponentes
            {
                Id = Convert.ToInt32(row["id"]),
                DataOperacional = Convert.ToDateTime(row["data_operacional"]),
                TimestampSistema = Convert.ToDateTime(row["timestamp_sistema"]),
                UsuarioId = row["usuario_id"] != DBNull.Value ? Convert.ToInt32(row["usuario_id"]) : null,
                IsLocked = row["is_locked"] != DBNull.Value && Convert.ToInt32(row["is_locked"]) == 1,
                NumeroComponente = row["numero_componente"]?.ToString() ?? string.Empty,
                NomeComponente = row["nome_componente"]?.ToString() ?? string.Empty,
                HmrTotal = row["hmr_total"] != DBNull.Value ? Convert.ToInt32(row["hmr_total"]) : null,
                HmrUtilizado = row["hmr_utilizado"] != DBNull.Value ? Convert.ToInt32(row["hmr_utilizado"]) : null,
                HmrRestante = row["hmr_restante"] != DBNull.Value ? Convert.ToInt32(row["hmr_restante"]) : null,
                StatusManutencao = row["status_manutencao"]?.ToString() ?? "OK",
                UltimaManutencao = row["ultima_manutencao"] != DBNull.Value ? Convert.ToDateTime(row["ultima_manutencao"]) : null,
                ProximaManutencao = row["proxima_manutencao"] != DBNull.Value ? Convert.ToDateTime(row["proxima_manutencao"]) : null,
                Observacoes = row["observacoes"]?.ToString() ?? string.Empty
            };
        }
    }

    /// <summary>
    /// Repositório para Histórico de KWH por UG
    /// </summary>
    public class HistoricoKwhRepository : GenericOperationalRepository
    {
        public HistoricoKwhRepository(DatabaseManager dbManager) 
            : base(dbManager, "historico_kwh") { }

        public DataTable GetByUGAndPeriod(int ugNumero, DateTime dataInicio, DateTime dataFim)
        {
            string sql = @"
                SELECT * FROM historico_kwh 
                WHERE ug_numero = ? 
                  AND DATE(data_operacional) >= DATE(?) 
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC";

            return _dbManager.ExecuteQuery(sql, 
                ("ug_numero", ugNumero), 
                ("data_inicio", dataInicio), 
                ("data_fim", dataFim));
        }

        public DataTable GetAllByPeriod(DateTime dataInicio, DateTime dataFim)
        {
            string sql = @"
                SELECT * FROM historico_kwh 
                WHERE DATE(data_operacional) >= DATE(?) 
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC, ug_numero";

            return _dbManager.ExecuteQuery(sql, 
                ("data_inicio", dataInicio), 
                ("data_fim", dataFim));
        }
    }

    /// <summary>
    /// Repositório para Histórico de Horimetro por UG
    /// </summary>
    public class HistoricoHorimetroRepository : GenericOperationalRepository
    {
        public HistoricoHorimetroRepository(DatabaseManager dbManager) 
            : base(dbManager, "historico_horimetro") { }

        public DataTable GetByUGAndPeriod(int ugNumero, DateTime dataInicio, DateTime dataFim)
        {
            string sql = @"
                SELECT * FROM historico_horimetro 
                WHERE ug_numero = ? 
                  AND DATE(data_operacional) >= DATE(?) 
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC";

            return _dbManager.ExecuteQuery(sql, 
                ("ug_numero", ugNumero), 
                ("data_inicio", dataInicio), 
                ("data_fim", dataFim));
        }

        public DataTable GetAllByPeriod(DateTime dataInicio, DateTime dataFim)
        {
            string sql = @"
                SELECT * FROM historico_horimetro 
                WHERE DATE(data_operacional) >= DATE(?) 
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC, ug_numero";

            return _dbManager.ExecuteQuery(sql, 
                ("data_inicio", dataInicio), 
                ("data_fim", dataFim));
        }
    }

    /// <summary>
    /// Repositório para Histórico de Fluxometro
    /// </summary>
    public class HistoricoFluxometroRepository : GenericOperationalRepository
    {
        public HistoricoFluxometroRepository(DatabaseManager dbManager) 
            : base(dbManager, "historico_fluxometro") { }

        public DataTable GetByUGAndPeriod(int? ugNumero, string tipoFluxometro, DateTime dataInicio, DateTime dataFim)
        {
            string sql = @"
                SELECT * FROM historico_fluxometro 
                WHERE tipo_fluxometro = ?";

            var Params = new List<(string, object?)>
            {
                ("tipo_fluxometro", tipoFluxometro)
            };

            if (ugNumero.HasValue)
            {
                sql += " AND ug_numero = ?";
                Params.Add(("ug_numero", ugNumero.Value));
            }

            sql += @" AND DATE(data_operacional) >= DATE(?) 
                     AND DATE(data_operacional) <= DATE(?)
                     ORDER BY data_operacional DESC";

            Params.Add(("data_inicio", dataInicio));
            Params.Add(("data_fim", dataFim));

            return _dbManager.ExecuteQuery(sql, Params.ToArray());
        }
    }

    /// <summary>
    /// Repositório para Histórico de Tanques
    /// </summary>
    public class HistoricoTanquesRepository : GenericOperationalRepository
    {
        public HistoricoTanquesRepository(DatabaseManager dbManager) 
            : base(dbManager, "historico_tanques") { }

        public DataTable GetByTanqueAndPeriod(string tanqueId, DateTime dataInicio, DateTime dataFim)
        {
            string sql = @"
                SELECT * FROM historico_tanques 
                WHERE tanque_id = ? 
                  AND DATE(data_operacional) >= DATE(?) 
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC";

            return _dbManager.ExecuteQuery(sql, 
                ("tanque_id", tanqueId), 
                ("data_inicio", dataInicio), 
                ("data_fim", dataFim));
        }

        public DataTable GetByTipoAndPeriod(string tanqueTipo, DateTime dataInicio, DateTime dataFim)
        {
            string sql = @"
                SELECT * FROM historico_tanques 
                WHERE tanque_tipo = ? 
                  AND DATE(data_operacional) >= DATE(?) 
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC, tanque_id";

            return _dbManager.ExecuteQuery(sql, 
                ("tanque_tipo", tanqueTipo), 
                ("data_inicio", dataInicio), 
                ("data_fim", dataFim));
        }
    }

    /// <summary>
    /// Repositório para Histórico BAA (Bombeamento de Água de Alimentação)
    /// </summary>
    public class HistoricoBaaRepository : GenericOperationalRepository
    {
        public HistoricoBaaRepository(DatabaseManager dbManager) 
            : base(dbManager, "historico_baa") { }

        public DataTable GetByPeriod(DateTime dataInicio, DateTime dataFim)
        {
            string sql = @"
                SELECT * FROM historico_baa 
                WHERE DATE(data_operacional) >= DATE(?) 
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC";

            return _dbManager.ExecuteQuery(sql, 
                ("data_inicio", dataInicio), 
                ("data_fim", dataFim));
        }
    }

    /// <summary>
    /// Repositório para Histórico BAO (Bombeamento de Água de Óleo)
    /// </summary>
    public class HistoricoBaoRepository : GenericOperationalRepository
    {
        public HistoricoBaoRepository(DatabaseManager dbManager) 
            : base(dbManager, "historico_bao") { }

        public DataTable GetByPeriod(DateTime dataInicio, DateTime dataFim)
        {
            string sql = @"
                SELECT * FROM historico_bao 
                WHERE DATE(data_operacional) >= DATE(?) 
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC";

            return _dbManager.ExecuteQuery(sql, 
                ("data_inicio", dataInicio), 
                ("data_fim", dataFim));
        }
    }

    /// <summary>
    /// Repositório para Histórico AEB
    /// </summary>
    public class HistoricoAebRepository : GenericOperationalRepository
    {
        public HistoricoAebRepository(DatabaseManager dbManager) 
            : base(dbManager, "historico_aeb") { }

        public DataTable GetByPeriod(DateTime dataInicio, DateTime dataFim)
        {
            string sql = @"
                SELECT * FROM historico_aeb 
                WHERE DATE(data_operacional) >= DATE(?) 
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC";

            return _dbManager.ExecuteQuery(sql, 
                ("data_inicio", dataInicio), 
                ("data_fim", dataFim));
        }
    }

    /// <summary>
    /// Repositório para Histórico de Separadoras
    /// </summary>
    public class HistoricoSeparadorasRepository : GenericOperationalRepository
    {
        public HistoricoSeparadorasRepository(DatabaseManager dbManager) 
            : base(dbManager, "historico_separadoras") { }

        public DataTable GetBySeparadoraAndPeriod(string separadoraId, DateTime dataInicio, DateTime dataFim)
        {
            string sql = @"
                SELECT * FROM historico_separadoras 
                WHERE separadora_id = ? 
                  AND DATE(data_operacional) >= DATE(?) 
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC";

            return _dbManager.ExecuteQuery(sql, 
                ("separadora_id", separadoraId), 
                ("data_inicio", dataInicio), 
                ("data_fim", dataFim));
        }

        public DataTable GetAllByPeriod(DateTime dataInicio, DateTime dataFim)
        {
            string sql = @"
                SELECT * FROM historico_separadoras 
                WHERE DATE(data_operacional) >= DATE(?) 
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC, separadora_id";

            return _dbManager.ExecuteQuery(sql, 
                ("data_inicio", dataInicio), 
                ("data_fim", dataFim));
        }
    }

    /// <summary>
    /// Repositório para Óleo Lubrificante (Tabela Operacional)
    /// Trabalha diretamente com entradas de reposição de óleo lubrificante
    /// </summary>
    public class ReposicaoOleoLubRepository
    {
        private readonly DatabaseManager _dbManager;

        public ReposicaoOleoLubRepository(DatabaseManager dbManager)
        {
            _dbManager = dbManager ?? throw new ArgumentNullException(nameof(dbManager));
        }

        /// <summary>
        /// Obtém agregação de óleo lubrificante para uma data específica
        /// Soma todos os registros da tabela operacional para essa data
        /// </summary>
        public DataTable GetAggregatedByDate(DateTime date)
        {
            string sql = @"
                SELECT 
                    motor_numero AS ug_numero,
                    SUM(CAST(quantidade_litros AS DECIMAL(15,2))) as quantidade_litros,
                    COUNT(*) as num_registros,
                    MIN(data_operacional) as primeira_entrada,
                    MAX(data_operacional) as ultima_entrada
                FROM reposicao_oleo_lubrificante
                WHERE DATE(data_operacional) = DATE(?)
                GROUP BY motor_numero
                ORDER BY motor_numero ASC";

            return _dbManager.ExecuteQuery(sql, ("data", date));
        }

        /// <summary>
        /// Obtém registros brutos de óleo lubrificante para uma data
        /// </summary>
        public DataTable GetByDate(DateTime date)
        {
            string sql = @"
                SELECT *
                FROM reposicao_oleo_lubrificante
                WHERE DATE(data_operacional) = DATE(?)
                ORDER BY motor_numero, data_operacional";

            return _dbManager.ExecuteQuery(sql, ("data", date));
        }

        /// <summary>
        /// Obtém registros agregados para um intervalo de datas
        /// </summary>
        public DataTable GetAggregatedByDateRange(DateTime startDate, DateTime endDate)
        {
            string sql = @"
                SELECT 
                    DATE(data_operacional) as data,
                    motor_numero AS ug_numero,
                    SUM(CAST(quantidade_litros AS DECIMAL(15,2))) as quantidade_litros,
                    COUNT(*) as num_registros
                FROM reposicao_oleo_lubrificante
                WHERE DATE(data_operacional) >= DATE(?) 
                  AND DATE(data_operacional) <= DATE(?)
                GROUP BY DATE(data_operacional), motor_numero
                ORDER BY data, motor_numero";

            return _dbManager.ExecuteQuery(sql, 
                ("startDate", startDate),
                ("endDate", endDate));
        }

        /// <summary>
        /// Obtém snapshot operacional por UG para uma data:
        /// - quantidade_litros total do dia
        /// - última sondagem registrada (nivel_atual_cm, nivel_max_cm)
        /// </summary>
        public DataTable GetDailyOperationalSnapshotByDate(DateTime date)
        {
            string sql = @"
                SELECT
                    t.motor_numero AS ug_numero,
                    t.quantidade_litros,
                    s.nivel_max_cm,
                    s.nivel_atual_cm
                FROM (
                    SELECT
                        motor_numero,
                        COALESCE(SUM(CAST(quantidade_litros AS DECIMAL(15,2))), 0) AS quantidade_litros
                    FROM reposicao_oleo_lubrificante
                    WHERE DATE(data_operacional) = DATE(?)
                    GROUP BY motor_numero
                ) t
                LEFT JOIN (
                    SELECT r.motor_numero, r.nivel_max_cm, r.nivel_atual_cm
                    FROM reposicao_oleo_lubrificante r
                    INNER JOIN (
                        SELECT motor_numero, MAX(id) AS max_id
                        FROM reposicao_oleo_lubrificante
                        WHERE DATE(data_operacional) = DATE(?)
                        GROUP BY motor_numero
                    ) m ON r.id = m.max_id
                ) s ON s.motor_numero = t.motor_numero
                ORDER BY t.motor_numero ASC";

            return _dbManager.ExecuteQuery(sql, ("data", date), ("data2", date));
        }
    }

    /// <summary>
    /// Repositório para Óleo Lubrificante Daily Facts (Tabela de Fatos Diários)
    /// Garante 1 linha por UG por dia, mesmo com quantidade = 0
    /// </summary>
    public class ReposicaoOleoLubDiaRepository
    {
        private readonly DatabaseManager _dbManager;

        public ReposicaoOleoLubDiaRepository(DatabaseManager dbManager)
        {
            _dbManager = dbManager ?? throw new ArgumentNullException(nameof(dbManager));
        }

        public void EnsureDailyFactsForDate(DateTime data)
        {
            try
            {
                // Para cada UG 1-20, calcula total do dia e insere em daily facts
                for (int ug = 1; ug <= 20; ug++)
                {
                    // SUM de quantidade_litros do dia para esta UG
                    string sumSql = @"
                        SELECT COALESCE(SUM(quantidade_litros), 0)
                        FROM reposicao_oleo_lubrificante
                        WHERE DATE(data_operacional) = DATE(?)
                          AND motor_numero = ?";

                    var result = _dbManager.ExecuteScalar(sumSql, ("data", data), ("ug", ug));
                    decimal total = result != null && result != DBNull.Value ? Convert.ToDecimal(result) : 0m;

                    // Filtrar origem_oleo (assumir NEW_LUBE_OIL como padrão se não especificado)
                    string origem = "NEW_LUBE_OIL";

                    // INSERT OR REPLACE em daily facts
                    string upsertSql = @"
                        INSERT OR REPLACE INTO reposicao_oleo_lub_dia 
                        (data_operacional, ug_numero, quantidade_litros, origem_oleo, timestamp_criacao)
                        VALUES (?, ?, ?, ?, CURRENT_TIMESTAMP)";

                    _dbManager.ExecuteCommand(upsertSql, 
                        ("data", data), 
                        ("ug", ug), 
                        ("quantidade", total),
                        ("origem", origem));

                    System.Diagnostics.Debug.WriteLine($"[ReposicaoOleoLubDiaRepository] Daily fact UG-{ug:D2}: {total} L em {data:yyyy-MM-dd}");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ReposicaoOleoLubDiaRepository] Erro ao garantir daily facts: {ex.Message}");
                throw;
            }
        }

        public DataTable GetByDate(DateTime data)
        {
            string sql = @"
                SELECT * FROM reposicao_oleo_lub_dia
                WHERE DATE(data_operacional) = DATE(?)
                ORDER BY ug_numero ASC";

            return _dbManager.ExecuteQuery(sql, ("data", data));
        }

        public decimal GetTotalByDate(DateTime data)
        {
            string sql = @"
                SELECT COALESCE(SUM(quantidade_litros), 0)
                FROM reposicao_oleo_lub_dia
                WHERE DATE(data_operacional) = DATE(?)";

            var result = _dbManager.ExecuteScalar(sql, ("data", data));
            return result != null && result != DBNull.Value ? Convert.ToDecimal(result) : 0m;
        }

        public decimal GetTotalByDateRange(DateTime inicio, DateTime fim)
        {
            string sql = @"
                SELECT COALESCE(SUM(quantidade_litros), 0)
                FROM reposicao_oleo_lub_dia
                WHERE DATE(data_operacional) >= DATE(?)
                  AND DATE(data_operacional) <= DATE(?)";

            var result = _dbManager.ExecuteScalar(sql, ("inicio", inicio), ("fim", fim));
            return result != null && result != DBNull.Value ? Convert.ToDecimal(result) : 0m;
        }

        public DataTable GetByDateRange(DateTime inicio, DateTime fim)
        {
            string sql = @"
                SELECT * FROM reposicao_oleo_lub_dia
                WHERE DATE(data_operacional) >= DATE(?)
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC, ug_numero ASC";

            return _dbManager.ExecuteQuery(sql, ("inicio", inicio), ("fim", fim));
        }

        public void ArchiveByDate(DateTime data)
        {
            string sql = @"
                INSERT OR REPLACE INTO historico_reposicao_oleo_lub 
                (data_operacional, ug_numero, quantidade_litros, origem_oleo, timestamp_arquivado)
                SELECT data_operacional, ug_numero, quantidade_litros, origem_oleo, CURRENT_TIMESTAMP
                FROM reposicao_oleo_lub_dia
                WHERE DATE(data_operacional) = DATE(?)";

            _dbManager.ExecuteCommand(sql, ("data", data));
            System.Diagnostics.Debug.WriteLine($"[ReposicaoOleoLubDiaRepository] Daily facts arquivados para {data:yyyy-MM-dd}");
        }

        public DataTable GetHistoricoByDate(DateTime data)
        {
            string sql = @"
                SELECT * FROM historico_reposicao_oleo_lub
                WHERE DATE(data_operacional) = DATE(?)
                ORDER BY ug_numero ASC";

            return _dbManager.ExecuteQuery(sql, ("data", data));
        }

        public DataTable GetHistoricoByDateRange(DateTime inicio, DateTime fim)
        {
            string sql = @"
                SELECT * FROM historico_reposicao_oleo_lub
                WHERE DATE(data_operacional) >= DATE(?)
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC, ug_numero ASC";

            return _dbManager.ExecuteQuery(sql, ("inicio", inicio), ("fim", fim));
        }

        public void DeleteByDate(DateTime data)
        {
            string sql = "DELETE FROM reposicao_oleo_lub_dia WHERE DATE(data_operacional) = DATE(?)";
            _dbManager.ExecuteCommand(sql, ("data", data));
        }
    }

    /// <summary>
    /// Repositório para QAM Daily Facts (Tabela de Fatos Diários)
    /// </summary>
    public class ReposicaoOilQamDiaRepository
    {
        private readonly DatabaseManager _dbManager;

        public ReposicaoOilQamDiaRepository(DatabaseManager dbManager)
        {
            _dbManager = dbManager ?? throw new ArgumentNullException(nameof(dbManager));
        }

        public void EnsureDailyFactsForDate(DateTime data)
        {
            try
            {
                // Listar todos os equipamentos_qam únicos do dia
                string listSql = @"
                    SELECT DISTINCT equipamento_qam
                    FROM reposicao_oil_qam
                    WHERE DATE(data_operacional) = DATE(?)
                      AND equipamento_qam IS NOT NULL";

                var equipamentos = _dbManager.ExecuteQuery(listSql, ("data", data));

                // Agregar quantidade por equipamento
                if (equipamentos.Rows.Count > 0)
                {
                    foreach (DataRow row in equipamentos.Rows)
                    {
                        var equipamento = row["equipamento_qam"]?.ToString();
                        if (string.IsNullOrWhiteSpace(equipamento))
                        {
                            continue;
                        }

                        string sumSql = @"
                            SELECT COALESCE(SUM(quantidade_litros), 0)
                            FROM reposicao_oil_qam
                            WHERE DATE(data_operacional) = DATE(?)
                              AND equipamento_qam = ?";

                        var result = _dbManager.ExecuteScalar(sumSql, ("data", data), ("eq", equipamento));
                        decimal total = result != null && result != DBNull.Value ? Convert.ToDecimal(result) : 0m;

                        string upsertSql = @"
                            INSERT OR REPLACE INTO reposicao_oil_qam_dia 
                            (data_operacional, equipamento_qam, quantidade_litros, timestamp_criacao)
                            VALUES (?, ?, ?, CURRENT_TIMESTAMP)";

                        _dbManager.ExecuteCommand(upsertSql, ("data", data), ("eq", equipamento), ("quantidade", total));
                    }
                }
                else
                {
                    // Nenhum equipamento QAM no dia - inserir zeros para equipamentos conhecidos
                    // (opcional: apenas se necessário para histórico completo)
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ReposicaoOilQamDiaRepository] Erro ao garantir daily facts: {ex.Message}");
                throw;
            }
        }

        public DataTable GetByDate(DateTime data)
        {
            string sql = @"
                SELECT * FROM reposicao_oil_qam_dia
                WHERE DATE(data_operacional) = DATE(?)
                ORDER BY equipamento_qam ASC";

            return _dbManager.ExecuteQuery(sql, ("data", data));
        }

        public decimal GetTotalByDate(DateTime data)
        {
            string sql = @"
                SELECT COALESCE(SUM(quantidade_litros), 0)
                FROM reposicao_oil_qam_dia
                WHERE DATE(data_operacional) = DATE(?)";

            var result = _dbManager.ExecuteScalar(sql, ("data", data));
            return result != null && result != DBNull.Value ? Convert.ToDecimal(result) : 0m;
        }

        public DataTable GetByDateRange(DateTime inicio, DateTime fim)
        {
            string sql = @"
                SELECT * FROM reposicao_oil_qam_dia
                WHERE DATE(data_operacional) >= DATE(?)
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC, equipamento_qam ASC";

            return _dbManager.ExecuteQuery(sql, ("inicio", inicio), ("fim", fim));
        }

        public void ArchiveByDate(DateTime data)
        {
            string sql = @"
                INSERT OR REPLACE INTO historico_reposicao_oil_qam_dia 
                (data_operacional, equipamento_qam, quantidade_litros, timestamp_arquivado)
                SELECT data_operacional, equipamento_qam, quantidade_litros, CURRENT_TIMESTAMP
                FROM reposicao_oil_qam_dia
                WHERE DATE(data_operacional) = DATE(?)";

            _dbManager.ExecuteCommand(sql, ("data", data));
        }

        public DataTable GetHistoricoByDateRange(DateTime inicio, DateTime fim)
        {
            string sql = @"
                SELECT * FROM historico_reposicao_oil_qam_dia
                WHERE DATE(data_operacional) >= DATE(?)
                  AND DATE(data_operacional) <= DATE(?)
                ORDER BY data_operacional DESC, equipamento_qam ASC";

            return _dbManager.ExecuteQuery(sql, ("inicio", inicio), ("fim", fim));
        }

        public void DeleteByDate(DateTime data)
        {
            string sql = "DELETE FROM reposicao_oil_qam_dia WHERE DATE(data_operacional) = DATE(?)";
            _dbManager.ExecuteCommand(sql, ("data", data));
        }
    }

    public class ControleResiduosOleososRepository
    {
        private readonly DatabaseManager _dbManager;

        public ControleResiduosOleososRepository(DatabaseManager dbManager)
        {
            _dbManager = dbManager ?? throw new ArgumentNullException(nameof(dbManager));
        }

        public List<ControleResiduoBorra> GetBorraByMonth(DateTime referenceDate)
        {
            var monthStart = new DateTime(referenceDate.Year, referenceDate.Month, 1);
            var monthEnd = monthStart.AddMonths(1).AddDays(-1);

            string sql = @"
                SELECT * FROM controle_residuo_borra
                WHERE DATE(data_operacional) >= DATE(?)
                  AND DATE(data_operacional) <= DATE(?)
                  AND COALESCE(is_archived, 0) = 0
                ORDER BY DATE(data_operacional) ASC, hora ASC, id ASC";

            var dt = _dbManager.ExecuteQuery(sql, ("inicio", monthStart), ("fim", monthEnd));
            return dt.Rows.Cast<DataRow>().Select(MapBorra).ToList();
        }

        public List<ControleResiduoOleoUsado> GetOleoUsadoByMonth(DateTime referenceDate)
        {
            var monthStart = new DateTime(referenceDate.Year, referenceDate.Month, 1);
            var monthEnd = monthStart.AddMonths(1).AddDays(-1);

            string sql = @"
                SELECT * FROM controle_residuo_oleo_usado
                WHERE DATE(data_operacional) >= DATE(?)
                  AND DATE(data_operacional) <= DATE(?)
                  AND COALESCE(is_archived, 0) = 0
                ORDER BY DATE(data_operacional) ASC, hora ASC, id ASC";

            var dt = _dbManager.ExecuteQuery(sql, ("inicio", monthStart), ("fim", monthEnd));
            return dt.Rows.Cast<DataRow>().Select(MapOleoUsado).ToList();
        }

        public void SaveBorra(ControleResiduoBorra item)
        {
            var volume = CalculateVolume(item.ReguaInicial, item.ReguaFinal);

            if (item.Id > 0)
            {
                string updateSql = @"
                    UPDATE controle_residuo_borra
                    SET data_operacional = ?,
                        hora = ?,
                        regua_inicial = ?,
                        regua_final = ?,
                        volume_descarregado = ?,
                        timestamp_sistema = ?,
                        usuario_id = ?,
                        is_locked = ?
                    WHERE id = ?";

                _dbManager.ExecuteCommand(updateSql,
                    ("data_operacional", item.DataOperacional),
                    ("hora", item.Hora.ToString(@"hh\:mm")),
                    ("regua_inicial", item.ReguaInicial ?? (object)DBNull.Value),
                    ("regua_final", item.ReguaFinal ?? (object)DBNull.Value),
                    ("volume_descarregado", volume),
                    ("timestamp_sistema", item.TimestampSistema),
                    ("usuario_id", item.UsuarioId ?? (object)DBNull.Value),
                    ("is_locked", item.IsLocked ? 1 : 0),
                    ("id", item.Id));

                return;
            }

            string insertSql = @"
                INSERT INTO controle_residuo_borra (
                    data_operacional, hora, regua_inicial, regua_final,
                    volume_descarregado, timestamp_sistema, usuario_id,
                    is_locked, is_archived
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(insertSql,
                ("data_operacional", item.DataOperacional),
                ("hora", item.Hora.ToString(@"hh\:mm")),
                ("regua_inicial", item.ReguaInicial ?? (object)DBNull.Value),
                ("regua_final", item.ReguaFinal ?? (object)DBNull.Value),
                ("volume_descarregado", volume),
                ("timestamp_sistema", item.TimestampSistema),
                ("usuario_id", item.UsuarioId ?? (object)DBNull.Value),
                ("is_locked", item.IsLocked ? 1 : 0),
                ("is_archived", item.IsArchived ? 1 : 0));
        }

        public void SaveOleoUsado(ControleResiduoOleoUsado item)
        {
            var volume = CalculateVolume(item.ReguaInicial, item.ReguaFinal);

            if (item.Id > 0)
            {
                string updateSql = @"
                    UPDATE controle_residuo_oleo_usado
                    SET data_operacional = ?,
                        hora = ?,
                        regua_inicial = ?,
                        regua_final = ?,
                        volume_descarregado = ?,
                        timestamp_sistema = ?,
                        usuario_id = ?,
                        is_locked = ?
                    WHERE id = ?";

                _dbManager.ExecuteCommand(updateSql,
                    ("data_operacional", item.DataOperacional),
                    ("hora", item.Hora.ToString(@"hh\:mm")),
                    ("regua_inicial", item.ReguaInicial ?? (object)DBNull.Value),
                    ("regua_final", item.ReguaFinal ?? (object)DBNull.Value),
                    ("volume_descarregado", volume),
                    ("timestamp_sistema", item.TimestampSistema),
                    ("usuario_id", item.UsuarioId ?? (object)DBNull.Value),
                    ("is_locked", item.IsLocked ? 1 : 0),
                    ("id", item.Id));

                return;
            }

            string insertSql = @"
                INSERT INTO controle_residuo_oleo_usado (
                    data_operacional, hora, regua_inicial, regua_final,
                    volume_descarregado, timestamp_sistema, usuario_id,
                    is_locked, is_archived
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(insertSql,
                ("data_operacional", item.DataOperacional),
                ("hora", item.Hora.ToString(@"hh\:mm")),
                ("regua_inicial", item.ReguaInicial ?? (object)DBNull.Value),
                ("regua_final", item.ReguaFinal ?? (object)DBNull.Value),
                ("volume_descarregado", volume),
                ("timestamp_sistema", item.TimestampSistema),
                ("usuario_id", item.UsuarioId ?? (object)DBNull.Value),
                ("is_locked", item.IsLocked ? 1 : 0),
                ("is_archived", item.IsArchived ? 1 : 0));
        }

        public void DeleteBorra(int id)
        {
            _dbManager.ExecuteCommand("DELETE FROM controle_residuo_borra WHERE id = ?", ("id", id));
        }

        public void DeleteOleoUsado(int id)
        {
            _dbManager.ExecuteCommand("DELETE FROM controle_residuo_oleo_usado WHERE id = ?", ("id", id));
        }

        public Dictionary<string, decimal> GetResumo(DateTime operationalDate)
        {
            var monthStart = new DateTime(operationalDate.Year, operationalDate.Month, 1);
            var monthEnd = monthStart.AddMonths(1).AddDays(-1);

            return new Dictionary<string, decimal>
            {
                ["BorraDia"] = ToDecimal(_dbManager.ExecuteScalar(@"
                                        SELECT COALESCE(SUM(ABS(COALESCE(regua_final, 0) - COALESCE(regua_inicial, 0))), 0)
                    FROM controle_residuo_borra
                    WHERE DATE(data_operacional) = DATE(?)
                      AND COALESCE(is_archived, 0) = 0", ("data", operationalDate))),

                ["BorraMes"] = ToDecimal(_dbManager.ExecuteScalar(@"
                                        SELECT COALESCE(SUM(ABS(COALESCE(regua_final, 0) - COALESCE(regua_inicial, 0))), 0)
                    FROM controle_residuo_borra
                    WHERE DATE(data_operacional) >= DATE(?)
                      AND DATE(data_operacional) <= DATE(?)
                      AND COALESCE(is_archived, 0) = 0", ("inicio", monthStart), ("fim", monthEnd))),

                ["OleoUsadoDia"] = ToDecimal(_dbManager.ExecuteScalar(@"
                                        SELECT COALESCE(SUM(ABS(COALESCE(regua_final, 0) - COALESCE(regua_inicial, 0))), 0)
                    FROM controle_residuo_oleo_usado
                    WHERE DATE(data_operacional) = DATE(?)
                      AND COALESCE(is_archived, 0) = 0", ("data", operationalDate))),

                ["OleoUsadoMes"] = ToDecimal(_dbManager.ExecuteScalar(@"
                                        SELECT COALESCE(SUM(ABS(COALESCE(regua_final, 0) - COALESCE(regua_inicial, 0))), 0)
                    FROM controle_residuo_oleo_usado
                    WHERE DATE(data_operacional) >= DATE(?)
                      AND DATE(data_operacional) <= DATE(?)
                      AND COALESCE(is_archived, 0) = 0", ("inicio", monthStart), ("fim", monthEnd)))
            };
        }

        private static ControleResiduoBorra MapBorra(DataRow row)
        {
            var reguaInicial = ToNullableDecimal(row, "regua_inicial");
            var reguaFinal = ToNullableDecimal(row, "regua_final");

            return new ControleResiduoBorra
            {
                Id = Convert.ToInt32(row["id"]),
                DataOperacional = Convert.ToDateTime(row["data_operacional"]),
                Hora = TimeSpan.TryParse(row["hora"]?.ToString(), out var hora) ? hora : TimeSpan.Zero,
                ReguaInicial = reguaInicial,
                ReguaFinal = reguaFinal,
                VolumeDescarregado = CalculateVolume(reguaInicial, reguaFinal),
                TimestampSistema = Convert.ToDateTime(row["timestamp_sistema"]),
                UsuarioId = row["usuario_id"] != DBNull.Value ? Convert.ToInt32(row["usuario_id"]) : null,
                IsLocked = row["is_locked"] != DBNull.Value && Convert.ToInt32(row["is_locked"]) == 1,
                IsArchived = row.Table.Columns.Contains("is_archived") && row["is_archived"] != DBNull.Value && Convert.ToInt32(row["is_archived"]) == 1
            };
        }

        private static ControleResiduoOleoUsado MapOleoUsado(DataRow row)
        {
            var reguaInicial = ToNullableDecimal(row, "regua_inicial");
            var reguaFinal = ToNullableDecimal(row, "regua_final");

            return new ControleResiduoOleoUsado
            {
                Id = Convert.ToInt32(row["id"]),
                DataOperacional = Convert.ToDateTime(row["data_operacional"]),
                Hora = TimeSpan.TryParse(row["hora"]?.ToString(), out var hora) ? hora : TimeSpan.Zero,
                ReguaInicial = reguaInicial,
                ReguaFinal = reguaFinal,
                VolumeDescarregado = CalculateVolume(reguaInicial, reguaFinal),
                TimestampSistema = Convert.ToDateTime(row["timestamp_sistema"]),
                UsuarioId = row["usuario_id"] != DBNull.Value ? Convert.ToInt32(row["usuario_id"]) : null,
                IsLocked = row["is_locked"] != DBNull.Value && Convert.ToInt32(row["is_locked"]) == 1,
                IsArchived = row.Table.Columns.Contains("is_archived") && row["is_archived"] != DBNull.Value && Convert.ToInt32(row["is_archived"]) == 1
            };
        }

        private static decimal? ToNullableDecimal(DataRow row, string columnName)
        {
            if (!row.Table.Columns.Contains(columnName) || row[columnName] == DBNull.Value)
                return null;

            return Convert.ToDecimal(row[columnName]);
        }

        private static decimal ToDecimal(object? value)
        {
            if (value == null || value == DBNull.Value)
                return 0m;

            return Convert.ToDecimal(value);
        }

        private static decimal CalculateVolume(decimal? reguaInicial, decimal? reguaFinal)
        {
            return Math.Abs((reguaFinal ?? 0m) - (reguaInicial ?? 0m));
        }
    }
}

