using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SIGO.Core.Models
{
    /// <summary>
    /// Modelo de Relatório Diário de Operações (RDO)
    /// </summary>
    public class RDO
    {
        public int Id { get; set; }
        public DateTime DataOperacional { get; set; }
        public DateTime TimestampSistema { get; set; }
        public int? UsuarioId { get; set; }
        public bool IsLocked { get; set; } = false;
        public string Observacoes { get; set; } = string.Empty;

        public RDO() { }
    }

    /// <summary>
    /// Modelo de Novo RDO
    /// </summary>
    public class NewRDO
    {
        public int Id { get; set; }
        public DateTime DataOperacional { get; set; }
        public DateTime TimestampSistema { get; set; }
        public int? UsuarioId { get; set; }
        public bool IsLocked { get; set; } = false;
    }

    /// <summary>
    /// Modelo de Leitura da Meia Noite
    /// Tabela: Leituras da Meia Noite (65 colunas, 1.237 linhas)
    /// </summary>
    [Table("leituras_meia_noite")]
    public class LeituraMeianoite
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

        [Column("is_locked")]
        public bool IsLocked { get; set; } = false;

        [Column("numero_leitura")]
        public int? NumeroLeitura { get; set; }

        [Column("valor_leitura")]
        public decimal? ValorLeitura { get; set; }

        [Column("unidade_medida")]
        [MaxLength(50)]
        public string UnidadeMedida { get; set; } = string.Empty;

        [Column("instrumento")]
        [MaxLength(100)]
        public string Instrumento { get; set; } = string.Empty;

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;

        [Column("validado")]
        public bool Validado { get; set; } = false;
    }

    /// <summary>
    /// Modelo de Controle de Leituras
    /// Tabela: Controle de leituras (74 colunas, 281 linhas)
    /// </summary>
    [Table("controle_leituras")]
    public class ControleLeitura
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

        [Column("is_locked")]
        public bool IsLocked { get; set; } = false;

        [Column("numero_sequencial")]
        public int? NumeroSequencial { get; set; }

        [Column("tipo_leitura")]
        [MaxLength(100)]
        public string TipoLeitura { get; set; } = string.Empty;

        [Column("valor_esperado")]
        public decimal? ValorEsperado { get; set; }

        [Column("valor_obtido")]
        public decimal? ValorObtido { get; set; }

        [Column("variacao")]
        public decimal? Variacao { get; set; }

        [Column("status_validacao")]
        [MaxLength(50)]
        public string StatusValidacao { get; set; } = "Pendente";

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Modelo de Disponibilidade Operacional Diária
    /// Tabela: DIsp. Diaria Standard Power Unit (34 colunas, 645 linhas)
    /// </summary>
    [Table("disponibilidade_diaria")]
    public class DisponibilidadeOperacional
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

        [Column("is_locked")]
        public bool IsLocked { get; set; } = false;

        [Column("disponibilidade_percentual")]
        public decimal? DisponibilidadePercentual { get; set; }

        [Column("confiabilidade_percentual")]
        public decimal? ConfiabilidadePercentual { get; set; }

        [Column("horas_disponiveis")]
        public decimal? HorasDisponiveis { get; set; }

        [Column("horas_total")]
        public decimal HorasTotal { get; set; } = 24;

        [Column("motivos_indisponibilidade")]
        [MaxLength(500)]
        public string MotivosIndisponibilidade { get; set; } = string.Empty;

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Modelo de Preenchimento de Leituras
    /// Tabela: PREENCHIMENTO DE LEITURAS (2.061 colunas, 268 linhas)
    /// </summary>
    [Table("preenchimento_leituras")]
    public class PreenchimentoLeituras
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

        [Column("is_locked")]
        public bool IsLocked { get; set; } = false;

        [Column("turno")]
        [MaxLength(50)]
        public string Turno { get; set; } = string.Empty;

        [Column("dados_leituras_json")]
        public string DadosLeituras { get; set; } = "{}";

        [Column("status_preenchimento")]
        [MaxLength(50)]
        public string StatusPreenchimento { get; set; } = "Pendente";

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Modelo de Reposição de Óleo Lubrificante
    /// Tabela: Reposição de LO (28 colunas, 910 linhas)
    /// </summary>
    [Table("reposicao_oleo_lubrificante")]
    public class RepOleoLubrificante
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

        [Column("is_locked")]
        public bool IsLocked { get; set; } = false;

        [Column("mes")]
        [MaxLength(20)]
        public string Mes { get; set; } = string.Empty;

        [Column("dia")]
        public int? Dia { get; set; }

        [Column("motor_numero")]
        public int? MotorNumero { get; set; }

        [Column("tipo_oleo")]
        [MaxLength(100)]
        public string TipoOleo { get; set; } = string.Empty;

        [Column("quantidade_litros")]
        public decimal? QuantidadeLitros { get; set; }

        [Column("densidade_kg_l")]
        public decimal? DensidadeKgL { get; set; }

        [Column("fornecedor")]
        [MaxLength(200)]
        public string Fornecedor { get; set; } = string.Empty;

        [Column("lote_tank_id")]
        [MaxLength(100)]
        public string LoteTankId { get; set; } = string.Empty;

        [Column("validado")]
        public bool Validado { get; set; } = false;

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;

        [Column("assinatura_autorizado")]
        [MaxLength(200)]
        public string AssinaturaAutorizado { get; set; } = string.Empty;

        // Campos adicionais para tabela de detalhes (colunas A-M do Excel)
        [Column("status_ug")]
        [MaxLength(200)]
        public string StatusUG { get; set; } = string.Empty;

        [Column("sondagem_turnos")]
        [MaxLength(500)]
        public string SondagemTurnos { get; set; } = string.Empty;

        [Column("nivel_max_cm")]
        public double? NivelMaxCm { get; set; }

        [Column("nivel_atual_cm")]
        public double? NivelAtualCm { get; set; }

        [Column("fluxometro_inicial_m3")]
        public double? FluxometroInicialM3 { get; set; }

        [Column("fluxometro_final_m3")]
        public double? FluxometroFinalM3 { get; set; }

        [Column("justificativas")]
        [MaxLength(500)]
        public string Justificativas { get; set; } = string.Empty;

        [Column("problemas")]
        [MaxLength(500)]
        public string Problemas { get; set; } = string.Empty;

        [Column("origem_oleo")]
        [MaxLength(50)]
        public string OrigemOleo { get; set; } = "NEW_LUBE_OIL";

        // Propriedade auxiliar para compatibilidade com código existente
        public DateTime Data
        {
            get => DataOperacional;
            set => DataOperacional = value;
        }
    }

    /// <summary>
    /// Modelo de Abastecimento de Diesel
    /// Tabela: ABASTECIMENTO DE DIESEL (98 colunas, 13 linhas)
    /// </summary>
    [Table("abastecimento_diesel")]
    public class AbastecimentoDiesel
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

        [Column("is_locked")]
        public bool IsLocked { get; set; } = false;

        [Column("mes")]
        [MaxLength(20)]
        public string Mes { get; set; } = string.Empty;

        [Column("dia")]
        public int? Dia { get; set; }

        [Column("motor_numero")]
        public int? MotorNumero { get; set; }

        [Column("leitura_anterior")]
        public decimal? LeituraAnterior { get; set; }

        [Column("leitura_atual")]
        public decimal? LeituraAtual { get; set; }

        [Column("quantidade_abastecida")]
        public decimal? QuantidadeAbastecida { get; set; }

        [Column("unidade")]
        [MaxLength(20)]
        public string Unidade { get; set; } = "L";

        [Column("preco_unitario")]
        public decimal? PrecoUnitario { get; set; }

        [Column("custo_total")]
        public decimal? CustoTotal { get; set; }

        [Column("numero_nfe")]
        [MaxLength(50)]
        public string NumeroNFe { get; set; } = string.Empty;

        [Column("fornecedor")]
        [MaxLength(200)]
        public string Fornecedor { get; set; } = string.Empty;

        [Column("tanque_destino")]
        [MaxLength(100)]
        public string TanqueDestino { get; set; } = string.Empty;

        [Column("motorista")]
        [MaxLength(200)]
        public string Motorista { get; set; } = string.Empty;

        [Column("placa_caminhao")]
        [MaxLength(20)]
        public string PlacaCaminhao { get; set; } = string.Empty;

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Controle de Caldeira Auxiliar - Abastecimento de Diesel
    /// </summary>
    [Table("diesel_caldeira")]
    public class DieselCaldeira
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("data_operacional")]
        public DateTime DataOperacional { get; set; }

        [Column("hora")]
        public TimeSpan Hora { get; set; }

        [Column("fluxometro_inicial")]
        public decimal? FluxometroInicial { get; set; }

        [Column("fluxometro_final")]
        public decimal? FluxometroFinal { get; set; }

        [Column("regua_inicial")]
        public decimal? ReguaInicial { get; set; }

        [Column("regua_final")]
        public decimal? ReguaFinal { get; set; }

        [Column("usuario_id")]
        public int? UsuarioId { get; set; }

        [Column("timestamp_sistema")]
        public DateTime TimestampSistema { get; set; } = DateTime.Now;

        [Column("is_locked")]
        public bool IsLocked { get; set; }

        [Column("is_archived")]
        public bool IsArchived { get; set; }
    }

    /// <summary>
    /// Controle de Black Start - Abastecimento de Diesel
    /// </summary>
    [Table("diesel_black_start")]
    public class DieselBlackStart
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("data_operacional")]
        public DateTime DataOperacional { get; set; }

        [Column("hora")]
        public TimeSpan Hora { get; set; }

        [Column("fluxometro_inicial")]
        public decimal? FluxometroInicial { get; set; }

        [Column("fluxometro_final")]
        public decimal? FluxometroFinal { get; set; }

        [Column("usuario_id")]
        public int? UsuarioId { get; set; }

        [Column("timestamp_sistema")]
        public DateTime TimestampSistema { get; set; } = DateTime.Now;

        [Column("is_locked")]
        public bool IsLocked { get; set; }

        [Column("is_archived")]
        public bool IsArchived { get; set; }
    }

    /// <summary>
    /// Controle de Bomba de Combate a Incêndio - Abastecimento de Diesel
    /// </summary>
    [Table("diesel_incendio")]
    public class DieselIncendio
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("data_operacional")]
        public DateTime DataOperacional { get; set; }

        [Column("hora")]
        public TimeSpan Hora { get; set; }

        [Column("consumido")]
        public decimal? Consumido { get; set; }

        [Column("usuario_id")]
        public int? UsuarioId { get; set; }

        [Column("timestamp_sistema")]
        public DateTime TimestampSistema { get; set; } = DateTime.Now;

        [Column("is_locked")]
        public bool IsLocked { get; set; }

        [Column("is_archived")]
        public bool IsArchived { get; set; }
    }

    /// <summary>
    /// Controle de Limpeza - Abastecimento de Diesel
    /// </summary>
    [Table("diesel_limpeza")]
    public class DieselLimpeza
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("data_operacional")]
        public DateTime DataOperacional { get; set; }

        [Column("hora")]
        public TimeSpan Hora { get; set; }

        [Column("consumido")]
        public decimal? Consumido { get; set; }

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;

        [Column("usuario_id")]
        public int? UsuarioId { get; set; }

        [Column("timestamp_sistema")]
        public DateTime TimestampSistema { get; set; } = DateTime.Now;

        [Column("is_locked")]
        public bool IsLocked { get; set; }

        [Column("is_archived")]
        public bool IsArchived { get; set; }
    }

    /// <summary>
    /// Modelo de Controle de Combustível
    /// Tabela: Controle de combustível (10 colunas, 74 linhas)
    /// </summary>
    [Table("controle_combustivel")]
    public class ControleCombustivel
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

        [Column("is_locked")]
        public bool IsLocked { get; set; } = false;

        [Column("tipo_movimento")]
        [MaxLength(50)]
        public string TipoMovimento { get; set; } = string.Empty;

        [Column("quantidade")]
        public decimal? Quantidade { get; set; }

        [Column("unidade")]
        [MaxLength(20)]
        public string Unidade { get; set; } = "L";

        [Column("saldo")]
        public decimal? Saldo { get; set; }

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Modelo de Reposicao de Lub Oil QAM
    /// Tabela: reposicao_oil_qam
    /// </summary>
    [Table("reposicao_oil_qam")]
    public class ReposicaoOilQam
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

        [Column("is_locked")]
        public bool IsLocked { get; set; } = false;

        [Column("numero_sequencial")]
        public int? NumeroSequencial { get; set; }

        [Column("motor_numero")]
        public int? MotorNumero { get; set; }

        [Column("dia")]
        public int? Dia { get; set; }

        [Column("regua_inicial_cm")]
        public double? ReguaInicialCm { get; set; }

        [Column("regua_final_cm")]
        public double? ReguaFinalCm { get; set; }

        [Column("equipamento_qam")]
        [MaxLength(200)]
        public string EquipamentoQam { get; set; } = string.Empty;

        [Column("status")]
        [MaxLength(50)]
        public string Status { get; set; } = string.Empty;

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Modelo de Lavagem de Turbina
    /// Tabela: Lavagem de Turb. (41 colunas, 36 linhas)
    /// </summary>
    [Table("lavagem_turbina")]
    public class LavagemTurbina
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

        [Column("is_locked")]
        public bool IsLocked { get; set; } = false;

        [Column("numero_turbina")]
        public int? NumeroTurbina { get; set; }

        [Column("data_lavagem")]
        public DateTime? DataLavagem { get; set; }

        [Column("tipo_lavagem")]
        [MaxLength(100)]
        public string TipoLavagem { get; set; } = string.Empty;

        [Column("resultado")]
        [MaxLength(100)]
        public string Resultado { get; set; } = string.Empty;

        [Column("tempo_duracao_minutos")]
        public int? TempoDuracaoMinutos { get; set; }

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Modelo de Controle de Borra
    /// Tabela: Controle de Borra (7 colunas, 46 linhas)
    /// </summary>
    [Table("controle_borra")]
    public class ControleBorra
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

        [Column("is_locked")]
        public bool IsLocked { get; set; } = false;

        [Column("numero_documento")]
        [MaxLength(100)]
        public string NumeroDocumento { get; set; } = string.Empty;

        [Column("quantidade")]
        public decimal? Quantidade { get; set; }

        [Column("unidade")]
        [MaxLength(20)]
        public string Unidade { get; set; } = "kg";

        [Column("data_retirada")]
        public DateTime? DataRetirada { get; set; }

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Modelo de Manutenção Preventiva (HMR Componentes)
    /// Tabela: HMR Componentes (12 colunas, 64 linhas)
    /// HMR = Horas de Manutenção Requerida
    /// </summary>
    [Table("hmr_componentes")]
    public class HMRComponentes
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

        [Column("is_locked")]
        public bool IsLocked { get; set; } = false;

        [Column("numero_componente")]
        [MaxLength(50)]
        public string NumeroComponente { get; set; } = string.Empty;

        [Column("nome_componente")]
        [MaxLength(200)]
        public string NomeComponente { get; set; } = string.Empty;

        [Column("hmr_total")]
        public int? HmrTotal { get; set; }

        [Column("hmr_utilizado")]
        public int? HmrUtilizado { get; set; }

        [Column("hmr_restante")]
        public int? HmrRestante { get; set; }

        [Column("status_manutencao")]
        [MaxLength(50)]
        public string StatusManutencao { get; set; } = "OK";

        [Column("ultima_manutencao")]
        public DateTime? UltimaManutencao { get; set; }

        [Column("proxima_manutencao")]
        public DateTime? ProximaManutencao { get; set; }

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Modelo de Reposição de Óleo Lubrificante QAM
    /// Tabela: REPOSIÇÃO DE LUB OIL QAM (32 colunas, 23 linhas)
    /// </summary>
    [Table("reposicao_oil_qam")]
    public class ReposituOilQAM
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

        [Column("is_locked")]
        public bool IsLocked { get; set; } = false;

        [Column("numero_sequencial")]
        public int? NumeroSequencial { get; set; }

        [Column("equipamento_qam")]
        [MaxLength(100)]
        public string EquipamentoQAM { get; set; } = string.Empty;

        [Column("quantidade_litros")]
        public decimal? QuantidadeLitros { get; set; }

        [Column("viscosidade")]
        [MaxLength(50)]
        public string Viscosidade { get; set; } = string.Empty;

        [Column("data_reposicao")]
        public DateTime? DataReposicao { get; set; }

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }

    [Table("controle_residuo_borra")]
    public class ControleResiduoBorra
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("data_operacional")]
        public DateTime DataOperacional { get; set; }

        [Column("hora")]
        public TimeSpan Hora { get; set; }

        [Column("regua_inicial")]
        public decimal? ReguaInicial { get; set; }

        [Column("regua_final")]
        public decimal? ReguaFinal { get; set; }

        [Column("volume_descarregado")]
        public decimal? VolumeDescarregado { get; set; }

        [Column("timestamp_sistema")]
        public DateTime TimestampSistema { get; set; } = DateTime.Now;

        [Column("usuario_id")]
        public int? UsuarioId { get; set; }

        [Column("is_locked")]
        public bool IsLocked { get; set; } = false;

        [Column("is_archived")]
        public bool IsArchived { get; set; } = false;
    }

    [Table("controle_residuo_oleo_usado")]
    public class ControleResiduoOleoUsado
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("data_operacional")]
        public DateTime DataOperacional { get; set; }

        [Column("hora")]
        public TimeSpan Hora { get; set; }

        [Column("regua_inicial")]
        public decimal? ReguaInicial { get; set; }

        [Column("regua_final")]
        public decimal? ReguaFinal { get; set; }

        [Column("volume_descarregado")]
        public decimal? VolumeDescarregado { get; set; }

        [Column("timestamp_sistema")]
        public DateTime TimestampSistema { get; set; } = DateTime.Now;

        [Column("usuario_id")]
        public int? UsuarioId { get; set; }

        [Column("is_locked")]
        public bool IsLocked { get; set; } = false;

        [Column("is_archived")]
        public bool IsArchived { get; set; } = false;
    }

    /// <summary>
    /// Modelo Unificado de Históricos para Análise de Dados
    /// Suporta históricos de energia, combustíveis, tanques e sistemas auxiliares
    /// </summary>
    [Table("historicos_unificados")]
    public class HistoricoUnificado
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        // Identificação e contexto
        [Column("data_operacional")]
        public DateTime DataOperacional { get; set; }

        [Column("ug_numero")]
        public int? UgNumero { get; set; }

        [Column("tipo_historico")]
        [MaxLength(50)]
        public string TipoHistorico { get; set; } = string.Empty; // KWH, HORIMETRO, COMBUSTIVEL, TANQUE, BAA, BAO, AEB, SEPARADORA

        [Column("subtipo_historico")]
        [MaxLength(50)]
        public string SubtipoHistorico { get; set; } = string.Empty; // FLO, HFO, OL, AGUA, DIESEL, OCB1, etc

        [Column("equipamento_id")]
        [MaxLength(100)]
        public string? EquipamentoId { get; set; } // Para BAA, AEB, Separadora, etc

        [Column("tanque_id")]
        [MaxLength(100)]
        public string? TanqueId { get; set; } // Para históricos de tanques

        // Leituras e medições
        [Column("leitura_inicial")]
        public decimal? LeituraInicial { get; set; }

        [Column("leitura_final")]
        public decimal? LeituraFinal { get; set; }

        [Column("consumo")]
        public decimal? Consumo { get; set; }

        [Column("volume")]
        public decimal? Volume { get; set; }

        [Column("pressao")]
        public decimal? Pressao { get; set; }

        [Column("temperatura")]
        public decimal? Temperatura { get; set; }

        [Column("eficiencia")]
        public decimal? Eficiencia { get; set; }

        [Column("nivel_percentual")]
        public decimal? NivelPercentual { get; set; }

        // Unidades e metadados
        [Column("unidade")]
        [MaxLength(20)]
        public string Unidade { get; set; } = string.Empty; // kwh, L, m³, bar, °C, %, horas, etc

        [Column("status")]
        [MaxLength(50)]
        public string Status { get; set; } = "Normal";

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;

        [Column("timestamp_sistema")]
        public DateTime TimestampSistema { get; set; } = DateTime.Now;

        [Column("usuario_id")]
        public int? UsuarioId { get; set; }
    }

    /// <summary>
    /// DTO para comparação lado a lado de históricos
    /// </summary>
    public class ComparacaoHistoricoDTO
    {
        public int UgNumero { get; set; }
        public string NomeUG { get; set; } = string.Empty;
        public List<HistoricoUnificado> Historicos { get; set; } = new();
        public HistoricoEstatisticasDTO Estatisticas { get; set; } = new();
    }

    /// <summary>
    /// DTO para estatísticas de histórico
    /// </summary>
    public class HistoricoEstatisticasDTO
    {
        public decimal? Minimo { get; set; }
        public decimal? Maximo { get; set; }
        public decimal? Media { get; set; }
        public decimal? Total { get; set; }
        public decimal? Desvio { get; set; }
        public string Tendencia { get; set; } = "Estável"; // Aumentando, Diminuindo, Estável
        public int TotalRegistros { get; set; }
    }

    /// <summary>
    /// DTO para dados de tendência
    /// </summary>
    public class TendenciaDataDTO
    {
        public DateTime Data { get; set; }
        public decimal Valor { get; set; }
        public int? UgNumero { get; set; }
        public string? Categoria { get; set; }
    }
}
