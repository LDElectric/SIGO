using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SIGO.Core.Models
{
    /// <summary>
    /// Modelo de Relatório Diário de Operação (RDO)
    /// Tabela: RDO (33 colunas, 2.596 linhas)
    /// Formato para impressão A4
    /// </summary>
    [Table("rdo_report")]
    public class RdoModel
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Required]
        [Column("data_operacional")]
        public DateTime DataOperacional { get; set; }

        [Column("usuario_id")]
        public int? UsuarioId { get; set; }

        [Column("timestamp_sistema")]
        public DateTime TimestampSistema { get; set; } = DateTime.Now;

        // Identificação do Relatório
        [Column("numero_rdo")]
        [MaxLength(50)]
        public string NumeroRdo { get; set; } = string.Empty;

        [Column("usina_codigo")]
        [MaxLength(50)]
        public string UsinaCodigio { get; set; } = "Standard Power Unit"; // Industrial Plant Alpha Energética S/A

        // Dados de Energia
        [Column("energia_gerada_total_mwh")]
        public decimal? EnergiaGeradaTotalMWh { get; set; }

        [Column("energia_liquida_mwh")]
        public decimal? EnergiaLiquidaMWh { get; set; }

        [Column("energia_exportada_mwh")]
        public decimal? EnergiaExportadaMWh { get; set; }

        // Dados Operacionais
        [Column("horas_operacao_total")]
        public decimal? HorasOperacaoTotal { get; set; }

        [Column("disponibilidade_percentual")]
        public decimal? DisponibilidadePercentual { get; set; }

        [Column("confiabilidade_percentual")]
        public decimal? ConfiabilidadePercentual { get; set; }

        // Consumos
        [Column("consumo_combustivel_total_litros")]
        public decimal? ConsumoCombustivelTotalLitros { get; set; }

        [Column("consumo_oleo_lubrificante_litros")]
        public decimal? ConsumoOleoLubrificanteLitros { get; set; }

        // Performance
        [Column("sfoc_medio_gkwh")]
        public decimal? SfocMedioGkWh { get; set; } // Specific Fuel Oil Consumption

        [Column("consumo_especifico_oleo")]
        public decimal? ConsumoEspecificoOleo { get; set; }

        // Dados Operacionais
        [Column("temperatura_media")]
        public decimal? TemperaturaMedia { get; set; }

        [Column("pressao_media")]
        public decimal? PressaoMedia { get; set; }

        // Dados de Manutenção
        [Column("lavagens_realizadas")]
        public int? LavagensRealizadas { get; set; }

        [Column("manutencoes_realizadas")]
        public int? ManutencoesRealizadas { get; set; }

        // Fechamento
        [Column("status_fechamento")]
        [MaxLength(50)]
        public string StatusFechamento { get; set; } = "Aberto"; // Aberto, Fechado, Revisado

        [Column("data_fechamento")]
        public DateTime? DataFechamento { get; set; }

        [Column("usuario_fechamento_id")]
        public int? UsuarioFechamentoId { get; set; }

        // Informações Adicionais
        [Column("observacoes_gerais")]
        [MaxLength(1000)]
        public string ObservacoesGerais { get; set; } = string.Empty;

        [Column("assinatura_operador")]
        [MaxLength(200)]
        public string AssinaturaOperador { get; set; } = string.Empty;

        [Column("assinatura_supervisor")]
        [MaxLength(200)]
        public string AssinaturaSupervisor { get; set; } = string.Empty;

        [Column("email_responsavel")]
        [MaxLength(200)]
        public string EmailResponsavel { get; set; } = string.Empty;

        // Armazenamento de dados complexos
        [Column("dados_detalhados_json")]
        public string DadosDetalhados { get; set; } = "{}"; // Para campos adicionais/cálculos

        [Column("versao_impressao")]
        public int VersaoImpressao { get; set; } = 1;

        [Column("is_locked")]
        public bool IsLocked { get; set; } = false;
    }

    /// <summary>
    /// Modelo de Novo Relatório Diário de Operação (NEW RDO)
    /// Tabela: NEW RDO (35 colunas, 2.696 linhas)
    /// Versão melhorada do RDO com layout atualizado para impressão A4
    /// </summary>
    [Table("new_rdo_report")]
    public class NewRdoModel
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Required]
        [Column("data_operacional")]
        public DateTime DataOperacional { get; set; }

        [Column("usuario_id")]
        public int? UsuarioId { get; set; }

        [Column("timestamp_sistema")]
        public DateTime TimestampSistema { get; set; } = DateTime.Now;

        // Identificação do Relatório
        [Column("numero_rdo")]
        [MaxLength(50)]
        public string NumeroRdo { get; set; } = string.Empty;

        [Column("usina_codigo")]
        [MaxLength(50)]
        public string UsinaCodigio { get; set; } = "Standard Power Unit"; // Industrial Plant Alpha Energética S/A

        [Column("usina_nome_completo")]
        [MaxLength(200)]
        public string UsinaNomeCompleto { get; set; } = "USINA TERMOELÉTRICA Industrial Plant Alpha ENERGÉTICA";

        // Período do Relatório
        [Column("dia")]
        public int? Dia { get; set; }

        [Column("mes")]
        [MaxLength(20)]
        public string Mes { get; set; } = string.Empty;

        [Column("ano")]
        public int? Ano { get; set; }

        // Dados de Geração
        [Column("geracao_bruta_mwh")]
        public decimal? GeracaoBrutaMWh { get; set; }

        [Column("geracao_liquida_mwh")]
        public decimal? GeracaoLiquidaMWh { get; set; }

        [Column("exportacao_mwh")]
        public decimal? ExportacaoMWh { get; set; }

        [Column("consumo_proprio_mwh")]
        public decimal? ConsumoProprioMWh { get; set; }

        // Dados de Combustível
        [Column("consumo_combustivel_total_litros")]
        public decimal? ConsumoCombustivelTotalLitros { get; set; }

        [Column("sfoc_g_kwh")]
        public decimal? SfocGKwh { get; set; }

        // Dados de Óleo
        [Column("consumo_oleo_lubrificante_litros")]
        public decimal? ConsumoOleoLubrificanteLitros { get; set; }

        // Operação
        [Column("horas_operacao")]
        public decimal? HorasOperacao { get; set; }

        [Column("disponibilidade_percentual")]
        public decimal? DisponibilidadePercentual { get; set; }

        [Column("confiabilidade_percentual")]
        public decimal? ConfiabilidadePercentual { get; set; }

        // Manutenção
        [Column("manutencoes_previstas")]
        public int? ManutencoesPrevistas { get; set; }

        [Column("manutencoes_realizadas")]
        public int? ManutencoesRealizadas { get; set; }

        [Column("lavagens_turbina")]
        public int? LavagensturbIna { get; set; }

        // Eventos e Observações
        [Column("eventos_operacionais")]
        [MaxLength(500)]
        public string EventosOperacionais { get; set; } = string.Empty;

        [Column("observacoes")]
        [MaxLength(1000)]
        public string Observacoes { get; set; } = string.Empty;

        // Responsáveis
        [Column("operador_turno")]
        [MaxLength(100)]
        public string OperadorTurno { get; set; } = string.Empty;

        [Column("supervisor")]
        [MaxLength(100)]
        public string Supervisor { get; set; } = string.Empty;

        [Column("email_responsavel")]
        [MaxLength(200)]
        public string EmailResponsavel { get; set; } = string.Empty;

        [Column("assinatura_operador")]
        [MaxLength(200)]
        public string AssinaturaOperador { get; set; } = string.Empty;

        [Column("assinatura_supervisor")]
        [MaxLength(200)]
        public string AssinaturaSuperVisor { get; set; } = string.Empty;

        // Fechamento
        [Column("status_fechamento")]
        [MaxLength(50)]
        public string StatusFechamento { get; set; } = "Aberto"; // Aberto, Fechado, Revisado

        [Column("data_fechamento")]
        public DateTime? DataFechamento { get; set; }

        [Column("usuario_fechamento_id")]
        public int? UsuarioFechamentoId { get; set; }

        // Configuração de Impressão
        [Column("versao_impressao")]
        public int VersaoImpressao { get; set; } = 1;

        [Column("dados_adicionais_json")]
        public string DadosAdicionais { get; set; } = "{}";

        [Column("is_locked")]
        public bool IsLocked { get; set; } = false;
    }
}
