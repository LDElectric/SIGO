using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SIGO.Core.Models
{
    /// <summary>
    /// Modelo de Log Operacional Detalhado
    /// Tabela: LOG (16 colunas, 6.448 linhas)
    /// Auditoria completa de todas as operações no sistema
    /// </summary>
    [Table("log_operacional")]
    public class LogOperacionalDetalhado
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("usuario_id")]
        public int? UsuarioId { get; set; }

        [Column("data_operacional")]
        public DateTime DataOperacional { get; set; }

        [Column("timestamp_sistema")]
        public DateTime TimestampSistema { get; set; } = DateTime.Now;

        [Column("tipo_acao")]
        [MaxLength(100)]
        public string TipoAcao { get; set; } = string.Empty; // Criação, Edição, Exclusão, Impressão, etc

        [Column("tabela_afetada")]
        [MaxLength(100)]
        public string TabelaAfetada { get; set; } = string.Empty;

        [Column("registro_id")]
        public int? RegistroId { get; set; }

        [Column("descricao_acao")]
        [MaxLength(500)]
        public string DescricaoAcao { get; set; } = string.Empty;

        [Column("dados_antigos_json")]
        public string DadosAntigos { get; set; } = "{}";

        [Column("dados_novos_json")]
        public string DadosNovos { get; set; } = "{}";

        [Column("endereco_ip")]
        [MaxLength(50)]
        public string EnderecoIP { get; set; } = string.Empty;

        [Column("nome_maquina")]
        [MaxLength(100)]
        public string NomeMaquina { get; set; } = string.Empty;

        [Column("status_operacao")]
        [MaxLength(50)]
        public string StatusOperacao { get; set; } = "Sucesso"; // Sucesso, Erro, Aviso

        [Column("mensagem_erro")]
        [MaxLength(500)]
        public string MensagemErro { get; set; } = string.Empty;

        [Column("is_critico")]
        public bool IsCritico { get; set; } = false;
    }

    /// <summary>
    /// Modelo de Arquivo RDT
    /// Tabela: ARQ.RDT
    /// Histórico de exportações e arquivamento de RDOs
    /// </summary>
    [Table("arquivo_rdt")]
    public class ArquivoRDT
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("data_operacional")]
        public DateTime DataOperacional { get; set; }

        [Column("timestamp_sistema")]
        public DateTime TimestampSistema { get; set; } = DateTime.Now;

        [Column("usuario_id")]
        public int? UsuarioId { get; set; }

        [Column("versao_rdo")]
        public int VersaoRdo { get; set; } = 1;

        [Column("numero_rdo")]
        [MaxLength(50)]
        public string NumeroRdo { get; set; } = string.Empty;

        [Column("caminho_arquivo")]
        [MaxLength(500)]
        public string CaminhoArquivo { get; set; } = string.Empty;

        [Column("tipo_arquivo")]
        [MaxLength(50)]
        public string TipoArquivo { get; set; } = "PDF"; // PDF, Excel, JSON

        [Column("tamanho_bytes")]
        public long Tamanhobytes { get; set; } = 0;

        [Column("hash_arquivo")]
        [MaxLength(100)]
        public string HashArquivo { get; set; } = string.Empty;

        [Column("data_exportacao")]
        public DateTime? DataExportacao { get; set; }

        [Column("usuario_exportacao")]
        [MaxLength(100)]
        public string UsuarioExportacao { get; set; } = string.Empty;

        [Column("status_arquivo")]
        [MaxLength(50)]
        public string StatusArquivo { get; set; } = "Ativo"; // Ativo, Arquivado, Deletado

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;

        [Column("data_arquivo")]
        public DateTime? DataArquivo { get; set; }

        [Column("usuario_arquivo")]
        [MaxLength(100)]
        public string UsuarioArquivo { get; set; } = string.Empty;
    }

    /// <summary>
    /// Modelo de Configuração de Menu
    /// Tabela: Menu (41 colunas, 145 linhas)
    /// Configurações de menus, dashboards e navegação
    /// </summary>
    [Table("menu_configuracao")]
    public class MenuConfiguracao
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("codigo_menu")]
        [MaxLength(50)]
        public string CodigoMenu { get; set; } = string.Empty;

        [Column("nome_menu")]
        [MaxLength(100)]
        public string NomeMenu { get; set; } = string.Empty;

        [Column("tipo_menu")]
        [MaxLength(50)]
        public string TipoMenu { get; set; } = string.Empty; // Dashboard, Tabela, Relatório

        [Column("descricao")]
        [MaxLength(500)]
        public string Descricao { get; set; } = string.Empty;

        [Column("pagina_vinculada")]
        [MaxLength(100)]
        public string PaginaVinculada { get; set; } = string.Empty;

        [Column("icone")]
        [MaxLength(50)]
        public string Icone { get; set; } = string.Empty;

        [Column("ordem_exibicao")]
        public int OrdemExibicao { get; set; } = 0;

        [Column("is_ativo")]
        public bool IsAtivo { get; set; } = true;

        [Column("requer_autorizacao")]
        public bool RequerAutorizacao { get; set; } = true;

        [Column("nivel_minimo")]
        [MaxLength(50)]
        public string NivelMinimo { get; set; } = "Operacional"; // Admin, Supervisor, Operacional

        [Column("meses_compativel")]
        [MaxLength(200)]
        public string MesesCompativel { get; set; } = string.Empty; // Compatível com quais meses

        [Column("modulo")]
        [MaxLength(50)]
        public string Modulo { get; set; } = string.Empty;

        [Column("timestamp_criacao")]
        public DateTime TimestampCriacao { get; set; } = DateTime.Now;

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Modelo de Configuração de E-mail por Turno
    /// Tabelas: e-mail Turno 1, e-mail Turno 2, e-mail Turno 3, e-mail
    /// Consolidando em um único modelo com campo de turno
    /// </summary>
    [Table("configuracao_email")]
    public class ConfiguracaoEmail
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("numero_turno")]
        public int NumeroTurno { get; set; } // 1, 2, 3 ou 0 para geral

        [Column("timestamp_criacao")]
        public DateTime TimestampCriacao { get; set; } = DateTime.Now;

        [Column("timestamp_atualizacao")]
        public DateTime? TimestampAtualizacao { get; set; }

        [Column("usuario_id_atualizacao")]
        public int? UsuarioIdAtualizacao { get; set; }

        // Dados consolidados em JSON para flexibilidade
        [Column("dados_emails_json")]
        public string DadosEmails { get; set; } = "{}";

        [Column("destinatarios")]
        [MaxLength(1000)]
        public string Destinatarios { get; set; } = string.Empty;

        [Column("cco")]
        [MaxLength(1000)]
        public string CCo { get; set; } = string.Empty;

        [Column("assunto_padrao")]
        [MaxLength(200)]
        public string AssuntoPadrao { get; set; } = "RDO Diário";

        [Column("corpo_padrao")]
        [MaxLength(2000)]
        public string CorpoPadrao { get; set; } = string.Empty;

        [Column("is_ativo")]
        public bool IsAtivo { get; set; } = true;

        [Column("envia_automaticamente")]
        public bool EnviaAutomaticamente { get; set; } = false;

        [Column("hora_envio")]
        public int? HoraEnvio { get; set; } // Hora do dia para envio automático

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Modelo de Configuração de Impressão
    /// Tabela: IMPRRESSÃO DE LEITURAS
    /// Controle de impressão de RDOs e relatórios
    /// </summary>
    [Table("configuracao_impressao")]
    public class ConfiguracaoImpressao
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("data_operacional")]
        public DateTime DataOperacional { get; set; }

        [Column("timestamp_sistema")]
        public DateTime TimestampSistema { get; set; } = DateTime.Now;

        [Column("usuario_id")]
        public int? UsuarioId { get; set; }

        [Column("tipo_documento")]
        [MaxLength(50)]
        public string TipoDocumento { get; set; } = string.Empty; // RDO, NewRDO, Leituras

        [Column("numero_copias")]
        public int NumeroCopias { get; set; } = 1;

        [Column("impressora")]
        [MaxLength(100)]
        public string Impressora { get; set; } = string.Empty;

        [Column("opcoes_impressao_json")]
        public string OpcoesImpressao { get; set; } = "{}";

        [Column("data_impressao")]
        public DateTime? DataImpressao { get; set; }

        [Column("status_impressao")]
        [MaxLength(50)]
        public string StatusImpressao { get; set; } = "Pendente"; // Pendente, Impresso, Erro

        [Column("numero_paginas")]
        public int? NumeroPaginas { get; set; }

        [Column("orientacao")]
        [MaxLength(20)]
        public string Orientacao { get; set; } = "Retrato";

        [Column("tamanho_papel")]
        [MaxLength(20)]
        public string TamanhoPapel { get; set; } = "A4";

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }
}
