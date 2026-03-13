using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SIGO.Core.Models
{
    /// <summary>
    /// Modelo de Resumo de Energia
    /// Tabela: RESUMO ENERGIA (976 colunas, 748 linhas)
    /// Banco de dados consolidado de energia e combustível dos motores
    /// </summary>
    [Table("resumo_energia")]
    public class ResumoEnergia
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

        // Dados de energia bruta
        [Column("energia_bruta_total_mwh")]
        public decimal? EnergiaBrutaTotalMWh { get; set; }

        [Column("energia_bruta_g1")]
        public decimal? EnergiaBrutaG1 { get; set; }

        [Column("energia_bruta_g2")]
        public decimal? EnergiaBrutaG2 { get; set; }

        // Dados de combustível
        [Column("consumo_combustivel_total")]
        public decimal? ConsumoCombustevelTotal { get; set; }

        [Column("consumo_combustivel_g1")]
        public decimal? ConsumoCombustevelG1 { get; set; }

        [Column("consumo_combustivel_g2")]
        public decimal? ConsumoCombustevelG2 { get; set; }

        // Dados de óleo lubrificante
        [Column("consumo_oleo_total")]
        public decimal? ConsumoOleoTotal { get; set; }

        [Column("consumo_oleo_g1")]
        public decimal? ConsumoOleoG1 { get; set; }

        [Column("consumo_oleo_g2")]
        public decimal? ConsumoOleoG2 { get; set; }

        // Dados de performance
        [Column("sfoc_medio")]
        public decimal? SfocMedio { get; set; } // Specific Fuel Oil Consumption

        [Column("horas_operacao_total")]
        public decimal? HorasOperacaoTotal { get; set; }

        [Column("disponibilidade_percentual")]
        public decimal? DisponibilidadePercentual { get; set; }

        // Armazenar dados detalhados em JSON para flexibilidade
        [Column("dados_motores_json")]
        public string DadosMotoresJson { get; set; } = "{}";

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Modelo de Controle Horário
    /// Tabela: Controle horário (163 colunas, 793 linhas)
    /// Controle de operação por turno/hora dos motores
    /// </summary>
    [Table("controle_horario")]
    public class ControleHorario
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
        [MaxLength(20)]
        public string Turno { get; set; } = string.Empty;

        [Column("hora")]
        public int? Hora { get; set; }

        // Dados por motor (Motor 1-10)
        [Column("dados_turnos_json")]
        public string DadosTurnosJson { get; set; } = "{}";

        [Column("energia_horaria_mwh")]
        public decimal? EnergiaHorariaMWh { get; set; }

        [Column("combustivel_horario")]
        public decimal? CombustivelHorario { get; set; }

        [Column("temperatura_media")]
        public decimal? TemperaturaMedia { get; set; }

        [Column("pressao_media")]
        public decimal? PressaoMedia { get; set; }

        [Column("rotacao_media")]
        public decimal? RotacaoMedia { get; set; }

        [Column("status_operacao")]
        [MaxLength(50)]
        public string StatusOperacao { get; set; } = "Operando"; // Operando, Parado, Manutenção

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Modelo de Produção de Energia
    /// Tabela: Produção de Energia (11 colunas, 147 linhas)
    /// Medidores de saída BAO (MWh)
    /// </summary>
    [Table("producao_energia")]
    public class ProducaoEnergia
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

        [Column("leitura_inicial_mwh")]
        public decimal? LeituraInicialMWh { get; set; }

        [Column("leitura_final_mwh")]
        public decimal? LeituraFinalMWh { get; set; }

        [Column("producao_diaria_mwh")]
        public decimal? ProducaoDiariaMWh { get; set; }

        [Column("horas_operacao")]
        public decimal? HorasOperacao { get; set; }

        [Column("fator_capacidade")]
        public decimal? FatorCapacidade { get; set; }

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Modelo de Energia Bruta e Combustível UGs 01-10
    /// Tabela: 01 Energia (76 colunas, 36 linhas)
    /// Dados consolidados por UG (Unidade Geradora)
    /// </summary>
    [Table("energia_01")]
    public class Energia01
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

        // Dados detalhados por UG
        [Column("dados_ugs_json")]
        public string DadosUGsJson { get; set; } = "{}";

        [Column("energia_total_mwh")]
        public decimal? EnergiaTotalMWh { get; set; }

        [Column("combustivel_total")]
        public decimal? CombusTevelTotal { get; set; }

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Modelo de Energia Bruta e Combustível UGs 11-20
    /// Tabela: 02 Energia (76 colunas, 36 linhas)
    /// Dados consolidados por UG (Unidade Geradora)
    /// </summary>
    [Table("energia_02")]
    public class Energia02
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

        // Dados detalhados por UG (11-20)
        [Column("dados_ugs_json")]
        public string DadosUGsJson { get; set; } = "{}";

        [Column("energia_total_mwh")]
        public decimal? EnergiaTotalMWh { get; set; }

        [Column("combustivel_total")]
        public decimal? CombusTevelTotal { get; set; }

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Modelo de Energia Líquida
    /// Tabela: 03 LIQUIDA (34 colunas, 36 linhas)
    /// Energia líquida após decontos de consumo próprio
    /// </summary>
    [Table("energia_03_liquida")]
    public class Energia03Liquida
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

        [Column("energia_bruta_mwh")]
        public decimal? EnergiaBrutaMWh { get; set; }

        [Column("consumo_proprio_mwh")]
        public decimal? ConsumoProprioMWh { get; set; }

        [Column("energia_liquida_mwh")]
        public decimal? EnergiaLiquidaMWh { get; set; }

        [Column("perdas_transmissao_mwh")]
        public decimal? PerdastransmissaoMWh { get; set; }

        [Column("energia_entregue_mwh")]
        public decimal? EnergiaEntregeMWh { get; set; }

        [Column("percentual_liquida")]
        public decimal? PercentualLiquida { get; set; }

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Modelo de Energia SFOC
    /// Tabela: Energia SFOC (18 colunas, 49 linhas)
    /// SFOC = Specific Fuel Oil Consumption (consumo específico de óleo diesel)
    /// </summary>
    [Table("energia_sfoc")]
    public class EnergiaSFOC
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

        [Column("energia_gerada_mwh")]
        public decimal? EnergiaGeradaMWh { get; set; }

        [Column("combustivel_consumido_litros")]
        public decimal? CombustivelConsumidoLitros { get; set; }

        [Column("sfoc_valor")]
        public decimal? SfocValor { get; set; } // g/kWh

        [Column("sfoc_esperado")]
        public decimal? SfocEsperado { get; set; }

        [Column("variacao_sfoc")]
        public decimal? VariacaoSfoc { get; set; }

        [Column("status_sfoc")]
        [MaxLength(50)]
        public string StatusSfoc { get; set; } = "Normal"; // Normal, Elevado, Crítico

        [Column("observacoes")]
        [MaxLength(500)]
        public string Observacoes { get; set; } = string.Empty;
    }
}
