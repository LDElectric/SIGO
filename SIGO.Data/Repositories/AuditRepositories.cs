using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using SIGO.Core.Models;

namespace SIGO.Data.Repositories
{
    /// <summary>
    /// Repositório para Log Operacional
    /// Auditoria completa de operações
    /// </summary>
    public class LogOperacionalRepository
    {
        protected readonly DatabaseManager _dbManager;
        const string TABLE_NAME = "log_operacional";

        public LogOperacionalRepository(DatabaseManager dbManager)
        {
            _dbManager = dbManager;
        }

        public int CreateLog(LogOperacionalDetalhado log)
        {
            string sql = @"
                INSERT INTO log_operacional (
                    usuario_id, data_operacional, timestamp_sistema, tipo_acao,
                    tabela_afetada, registro_id, descricao_acao, dados_antigos_json,
                    dados_novos_json, endereco_ip, nome_maquina, status_operacao,
                    mensagem_erro, is_critico
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(sql,
                ("usuario_id", log.UsuarioId ?? (object)DBNull.Value),
                ("data_operacional", log.DataOperacional),
                ("timestamp_sistema", log.TimestampSistema),
                ("tipo_acao", log.TipoAcao),
                ("tabela_afetada", log.TabelaAfetada),
                ("registro_id", log.RegistroId ?? (object)DBNull.Value),
                ("descricao_acao", log.DescricaoAcao),
                ("dados_antigos_json", log.DadosAntigos),
                ("dados_novos_json", log.DadosNovos),
                ("endereco_ip", log.EnderecoIP),
                ("nome_maquina", log.NomeMaquina),
                ("status_operacao", log.StatusOperacao),
                ("mensagem_erro", log.MensagemErro),
                ("is_critico", log.IsCritico ? 1 : 0)
            );

            return Convert.ToInt32(_dbManager.ExecuteScalar("SELECT last_insert_rowid()"));
        }

        public List<LogOperacionalDetalhado> GetLogsByDate(DateTime data)
        {
            string sql = $@"
                SELECT * FROM {TABLE_NAME}
                WHERE DATE(timestamp_sistema) = DATE(?)
                ORDER BY timestamp_sistema DESC";

            DataTable dt = _dbManager.ExecuteQuery(sql, ("data", data));
            return dt.Rows.Cast<DataRow>()
                .Select(r => MapToLog(r))
                .ToList();
        }

        public List<LogOperacionalDetalhado> GetLogsByUser(int usuarioId, DateTime dataInicio, DateTime dataFim)
        {
            string sql = $@"
                SELECT * FROM {TABLE_NAME}
                WHERE usuario_id = ? AND timestamp_sistema >= ? AND timestamp_sistema <= ?
                ORDER BY timestamp_sistema DESC";

            DataTable dt = _dbManager.ExecuteQuery(sql,
                ("usuario_id", usuarioId),
                ("dataInicio", dataInicio),
                ("dataFim", dataFim));

            return dt.Rows.Cast<DataRow>()
                .Select(r => MapToLog(r))
                .ToList();
        }

        public List<LogOperacionalDetalhado> GetCriticalLogs(DateTime dataInicio, DateTime dataFim)
        {
            string sql = $@"
                SELECT * FROM {TABLE_NAME}
                WHERE is_critico = 1 AND timestamp_sistema >= ? AND timestamp_sistema <= ?
                ORDER BY timestamp_sistema DESC";

            DataTable dt = _dbManager.ExecuteQuery(sql,
                ("dataInicio", dataInicio),
                ("dataFim", dataFim));

            return dt.Rows.Cast<DataRow>()
                .Select(r => MapToLog(r))
                .ToList();
        }

        public List<LogOperacionalDetalhado> GetLogsByAction(string tipoAcao, int limit = 100)
        {
            string sql = $@"
                SELECT * FROM {TABLE_NAME}
                WHERE tipo_acao = ?
                ORDER BY timestamp_sistema DESC
                LIMIT ?";

            DataTable dt = _dbManager.ExecuteQuery(sql,
                ("tipoAcao", tipoAcao),
                ("limit", limit));

            return dt.Rows.Cast<DataRow>()
                .Select(r => MapToLog(r))
                .ToList();
        }

        private LogOperacionalDetalhado MapToLog(DataRow row)
        {
            return new LogOperacionalDetalhado
            {
                Id = Convert.ToInt32(row["id"]),
                UsuarioId = row["usuario_id"] != DBNull.Value ? Convert.ToInt32(row["usuario_id"]) : null,
                DataOperacional = Convert.ToDateTime(row["data_operacional"]),
                TimestampSistema = Convert.ToDateTime(row["timestamp_sistema"]),
                TipoAcao = row["tipo_acao"]?.ToString() ?? string.Empty,
                TabelaAfetada = row["tabela_afetada"]?.ToString() ?? string.Empty,
                RegistroId = row["registro_id"] != DBNull.Value ? Convert.ToInt32(row["registro_id"]) : null,
                DescricaoAcao = row["descricao_acao"]?.ToString() ?? string.Empty,
                DadosAntigos = row["dados_antigos_json"]?.ToString() ?? "{}",
                DadosNovos = row["dados_novos_json"]?.ToString() ?? "{}",
                EnderecoIP = row["endereco_ip"]?.ToString() ?? string.Empty,
                NomeMaquina = row["nome_maquina"]?.ToString() ?? string.Empty,
                StatusOperacao = row["status_operacao"]?.ToString() ?? "Sucesso",
                MensagemErro = row["mensagem_erro"]?.ToString() ?? string.Empty,
                IsCritico = row["is_critico"] != DBNull.Value && Convert.ToInt32(row["is_critico"]) == 1
            };
        }
    }

    /// <summary>
    /// Repositório para Arquivo RDT
    /// Histórico de exportações e arquivamento
    /// </summary>
    public class ArquivoRDTRepository
    {
        protected readonly DatabaseManager _dbManager;

        public ArquivoRDTRepository(DatabaseManager dbManager)
        {
            _dbManager = dbManager;
        }

        public int CreateArquivo(ArquivoRDT arquivo)
        {
            string sql = @"
                INSERT INTO arquivo_rdt (
                    data_operacional, timestamp_sistema, usuario_id, versao_rdo,
                    numero_rdo, caminho_arquivo, tipo_arquivo, tamanho_bytes,
                    hash_arquivo, data_exportacao, usuario_exportacao,
                    status_arquivo, observacoes, data_arquivo, usuario_arquivo
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";

            _dbManager.ExecuteCommand(sql,
                ("data_operacional", arquivo.DataOperacional),
                ("timestamp_sistema", arquivo.TimestampSistema),
                ("usuario_id", arquivo.UsuarioId ?? (object)DBNull.Value),
                ("versao_rdo", arquivo.VersaoRdo),
                ("numero_rdo", arquivo.NumeroRdo),
                ("caminho_arquivo", arquivo.CaminhoArquivo),
                ("tipo_arquivo", arquivo.TipoArquivo),
                ("tamanho_bytes", arquivo.Tamanhobytes),
                ("hash_arquivo", arquivo.HashArquivo),
                ("data_exportacao", arquivo.DataExportacao ?? (object)DBNull.Value),
                ("usuario_exportacao", arquivo.UsuarioExportacao),
                ("status_arquivo", arquivo.StatusArquivo),
                ("observacoes", arquivo.Observacoes),
                ("data_arquivo", arquivo.DataArquivo ?? (object)DBNull.Value),
                ("usuario_arquivo", arquivo.UsuarioArquivo)
            );

            return (int)_dbManager.ExecuteScalar("SELECT last_insert_rowid()");
        }

        public List<ArquivoRDT> GetArquivosByData(DateTime data)
        {
            string sql = @"
                SELECT * FROM arquivo_rdt
                WHERE DATE(data_operacional) = DATE(?)
                ORDER BY timestamp_sistema DESC";

            DataTable dt = _dbManager.ExecuteQuery(sql, ("data", data));
            return dt.Rows.Cast<DataRow>()
                .Select(r => MapToArquivo(r))
                .ToList();
        }

        public int CountArquivos(string status = "Ativo")
        {
            string sql = "SELECT COUNT(*) FROM arquivo_rdt WHERE status_arquivo = ?";
            var result = _dbManager.ExecuteScalar(sql, ("status", status));
            return result != null ? Convert.ToInt32(result) : 0;
        }

        private ArquivoRDT MapToArquivo(DataRow row)
        {
            return new ArquivoRDT
            {
                Id = Convert.ToInt32(row["id"]),
                DataOperacional = Convert.ToDateTime(row["data_operacional"]),
                TimestampSistema = Convert.ToDateTime(row["timestamp_sistema"]),
                UsuarioId = row["usuario_id"] != DBNull.Value ? Convert.ToInt32(row["usuario_id"]) : null,
                VersaoRdo = Convert.ToInt32(row["versao_rdo"]),
                NumeroRdo = row["numero_rdo"]?.ToString() ?? string.Empty,
                CaminhoArquivo = row["caminho_arquivo"]?.ToString() ?? string.Empty,
                TipoArquivo = row["tipo_arquivo"]?.ToString() ?? "PDF",
                Tamanhobytes = Convert.ToInt64(row["tamanho_bytes"]),
                HashArquivo = row["hash_arquivo"]?.ToString() ?? string.Empty,
                DataExportacao = row["data_exportacao"] != DBNull.Value ? Convert.ToDateTime(row["data_exportacao"]) : null,
                UsuarioExportacao = row["usuario_exportacao"]?.ToString() ?? string.Empty,
                StatusArquivo = row["status_arquivo"]?.ToString() ?? "Ativo",
                Observacoes = row["observacoes"]?.ToString() ?? string.Empty,
                DataArquivo = row["data_arquivo"] != DBNull.Value ? Convert.ToDateTime(row["data_arquivo"]) : null,
                UsuarioArquivo = row["usuario_arquivo"]?.ToString() ?? string.Empty
            };
        }
    }

    /// <summary>
    /// Repositório para Configuração de Menu
    /// </summary>
    public class MenuConfiguracaoRepository
    {
        protected readonly DatabaseManager _dbManager;

        public MenuConfiguracaoRepository(DatabaseManager dbManager)
        {
            _dbManager = dbManager;
        }

        public List<MenuConfiguracao> GetMenusPorModulo(string modulo)
        {
            string sql = @"
                SELECT * FROM menu_configuracao
                WHERE modulo = ? AND is_ativo = 1
                ORDER BY ordem_exibicao ASC";

            DataTable dt = _dbManager.ExecuteQuery(sql, ("modulo", modulo));
            return dt.Rows.Cast<DataRow>()
                .Select(r => MapToMenu(r))
                .ToList();
        }

        public List<MenuConfiguracao> GetMenusDisponiveis(string nivelUser)
        {
            string sql = @"
                SELECT * FROM menu_configuracao
                WHERE is_ativo = 1 AND (
                    nivel_minimo = ? OR 
                    nivel_minimo = 'Operacional' OR
                    requer_autorizacao = 0
                )
                ORDER BY ordem_exibicao ASC";

            DataTable dt = _dbManager.ExecuteQuery(sql, ("nivel", nivelUser));
            return dt.Rows.Cast<DataRow>()
                .Select(r => MapToMenu(r))
                .ToList();
        }

        private MenuConfiguracao MapToMenu(DataRow row)
        {
            return new MenuConfiguracao
            {
                Id = Convert.ToInt32(row["id"]),
                CodigoMenu = row["codigo_menu"]?.ToString() ?? string.Empty,
                NomeMenu = row["nome_menu"]?.ToString() ?? string.Empty,
                TipoMenu = row["tipo_menu"]?.ToString() ?? string.Empty,
                Descricao = row["descricao"]?.ToString() ?? string.Empty,
                PaginaVinculada = row["pagina_vinculada"]?.ToString() ?? string.Empty,
                Icone = row["icone"]?.ToString() ?? string.Empty,
                OrdemExibicao = Convert.ToInt32(row["ordem_exibicao"]),
                IsAtivo = row["is_ativo"] != DBNull.Value && Convert.ToInt32(row["is_ativo"]) == 1,
                RequerAutorizacao = row["requer_autorizacao"] != DBNull.Value && Convert.ToInt32(row["requer_autorizacao"]) == 1,
                NivelMinimo = row["nivel_minimo"]?.ToString() ?? "Operacional",
                MesesCompativel = row["meses_compativel"]?.ToString() ?? string.Empty,
                Modulo = row["modulo"]?.ToString() ?? string.Empty,
                TimestampCriacao = Convert.ToDateTime(row["timestamp_criacao"]),
                Observacoes = row["observacoes"]?.ToString() ?? string.Empty
            };
        }
    }

    /// <summary>
    /// Repositório para Configuração de E-mail
    /// </summary>
    public class ConfiguracaoEmailRepository
    {
        protected readonly DatabaseManager _dbManager;

        public ConfiguracaoEmailRepository(DatabaseManager dbManager)
        {
            _dbManager = dbManager;
        }

        public ConfiguracaoEmail GetEmailConfigByTurno(int numeroTurno)
        {
            string sql = @"
                SELECT * FROM configuracao_email
                WHERE numero_turno = ?";

            DataTable dt = _dbManager.ExecuteQuery(sql, ("turno", numeroTurno));
            if (dt.Rows.Count == 0) return null;

            return MapToConfig(dt.Rows[0]);
        }

        public void UpdateConfig(ConfiguracaoEmail config)
        {
            string sql = @"
                UPDATE configuracao_email SET
                    dados_emails_json = ?, destinatarios = ?, cco = ?,
                    assunto_padrao = ?, corpo_padrao = ?, is_ativo = ?,
                    envia_automaticamente = ?, hora_envio = ?,
                    timestamp_atualizacao = ?, usuario_id_atualizacao = ?, observacoes = ?
                WHERE numero_turno = ?";

            _dbManager.ExecuteCommand(sql,
                ("dados_emails_json", config.DadosEmails),
                ("destinatarios", config.Destinatarios),
                ("cco", config.CCo),
                ("assunto_padrao", config.AssuntoPadrao),
                ("corpo_padrao", config.CorpoPadrao),
                ("is_ativo", config.IsAtivo ? 1 : 0),
                ("envia_automaticamente", config.EnviaAutomaticamente ? 1 : 0),
                ("hora_envio", config.HoraEnvio ?? (object)DBNull.Value),
                ("timestamp_atualizacao", DateTime.Now),
                ("usuario_id_atualizacao", config.UsuarioIdAtualizacao ?? (object)DBNull.Value),
                ("observacoes", config.Observacoes),
                ("numero_turno", config.NumeroTurno)
            );
        }

        private ConfiguracaoEmail MapToConfig(DataRow row)
        {
            return new ConfiguracaoEmail
            {
                Id = Convert.ToInt32(row["id"]),
                NumeroTurno = Convert.ToInt32(row["numero_turno"]),
                TimestampCriacao = Convert.ToDateTime(row["timestamp_criacao"]),
                TimestampAtualizacao = row["timestamp_atualizacao"] != DBNull.Value ? Convert.ToDateTime(row["timestamp_atualizacao"]) : null,
                UsuarioIdAtualizacao = row["usuario_id_atualizacao"] != DBNull.Value ? Convert.ToInt32(row["usuario_id_atualizacao"]) : null,
                DadosEmails = row["dados_emails_json"]?.ToString() ?? "{}",
                Destinatarios = row["destinatarios"]?.ToString() ?? string.Empty,
                CCo = row["cco"]?.ToString() ?? string.Empty,
                AssuntoPadrao = row["assunto_padrao"]?.ToString() ?? "RDO Diário",
                CorpoPadrao = row["corpo_padrao"]?.ToString() ?? string.Empty,
                IsAtivo = row["is_ativo"] != DBNull.Value && Convert.ToInt32(row["is_ativo"]) == 1,
                EnviaAutomaticamente = row["envia_automaticamente"] != DBNull.Value && Convert.ToInt32(row["envia_automaticamente"]) == 1,
                HoraEnvio = row["hora_envio"] != DBNull.Value ? Convert.ToInt32(row["hora_envio"]) : null,
                Observacoes = row["observacoes"]?.ToString() ?? string.Empty
            };
        }
    }
}
