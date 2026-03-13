using System.Text.Json.Serialization;
using System.Collections.Generic;
using System;
using System.Globalization;

namespace SIGO.Core.Models.Dtos
{
    public class RdoDto
    {
        private static readonly CultureInfo CulturePtBr = new CultureInfo("pt-BR");

        [JsonPropertyName("data_operacional")]
        public DateTime DataOperacional { get; set; } = DateTime.Now;

        [JsonIgnore]
        public string DataExtenso 
        {
            get 
            {
                string raw = DataOperacional.ToString("dddd, d 'de' MMMM 'de' yyyy", CulturePtBr);
                if (string.IsNullOrEmpty(raw)) return raw;
                return char.ToUpper(raw[0]) + raw.Substring(1);
            }
        }

        [JsonIgnore]
        public string DataCurta => DataOperacional.ToString("dd/MM/yyyy");

        [JsonIgnore]
        public string DataAnteriorCurta => DataOperacional.AddDays(-1).ToString("dd/MM/yyyy");

        // 1. ENERGIA
        // 1.1 ENERGIA BRUTA PRODUZIDA
        [JsonPropertyName("ug01_geracao")] public string Ug01Geracao { get; set; } = "-";
        [JsonPropertyName("ug01_pot_media")] public string Ug01PotMedia { get; set; } = "-";
        [JsonPropertyName("ug01_acum_mes")] public string Ug01AcumMes { get; set; } = "-";
        [JsonPropertyName("ug01_partidas")] public string Ug01Partidas { get; set; } = "-";
        [JsonPropertyName("ug01_tempo_op")] public string Ug01TempoOp { get; set; } = "-";
        [JsonPropertyName("ug01_tempo_op_acum")] public string Ug01TempoOpAcum { get; set; } = "-";
        [JsonPropertyName("ug01_horimetro")] public string Ug01Horimetro { get; set; } = "-";
        [JsonPropertyName("ug01_lavagem")] public string Ug01Lavagem { get; set; } = "-";
        [JsonPropertyName("ug01_lavagem_perc")] public double Ug01LavagemPerc { get; set; } = 0;

        [JsonPropertyName("ug02_geracao")] public string Ug02Geracao { get; set; } = "-";
        [JsonPropertyName("ug02_pot_media")] public string Ug02PotMedia { get; set; } = "-";
        [JsonPropertyName("ug02_acum_mes")] public string Ug02AcumMes { get; set; } = "-";
        [JsonPropertyName("ug02_partidas")] public string Ug02Partidas { get; set; } = "-";
        [JsonPropertyName("ug02_tempo_op")] public string Ug02TempoOp { get; set; } = "-";
        [JsonPropertyName("ug02_tempo_op_acum")] public string Ug02TempoOpAcum { get; set; } = "-";
        [JsonPropertyName("ug02_horimetro")] public string Ug02Horimetro { get; set; } = "-";
        [JsonPropertyName("ug02_lavagem")] public string Ug02Lavagem { get; set; } = "-";
        [JsonPropertyName("ug02_lavagem_perc")] public double Ug02LavagemPerc { get; set; } = 0;

        // Lista completa para as 20 UGs (Novo Padrão)
        [JsonPropertyName("ugs")] public List<UgDataDto> Ugs { get; set; } = new List<UgDataDto>();

        [JsonPropertyName("total_geracao")] public string TotalGeracao { get; set; } = "-";
        [JsonPropertyName("total_pot_media")] public string TotalPotMedia { get; set; } = "-";
        [JsonPropertyName("total_acum_mes")] public string TotalAcumMes { get; set; } = "-";
        [JsonPropertyName("total_partidas")] public string TotalPartidas { get; set; } = "-";
        [JsonPropertyName("media_partidas")] public string MediaPartidas { get; set; } = "-";
        [JsonPropertyName("media_hs_op_mes")] public string MediaHsOpMes { get; set; } = "-";

        // 1.2 ENERGIA LÍQUIDA PRODUZIDA
        [JsonPropertyName("total_geracao_liq")] public string TotalGeracaoLiq { get; set; } = "-";
        [JsonPropertyName("total_pot_liq_media")] public string TotalPotLiqMedia { get; set; } = "-";
        [JsonPropertyName("total_acum_mes_liq")] public string TotalAcumMesLiq { get; set; } = "-";

        // 1.3 ENERGIA CONSUMIDA
        [JsonPropertyName("baa901_consumo")] public string Baa901Consumo { get; set; } = "-";
        [JsonPropertyName("baa901_pot_media")] public string Baa901PotMedia { get; set; } = "-";
        [JsonPropertyName("baa901_acum_mes")] public string Baa901AcumMes { get; set; } = "-";
        [JsonPropertyName("baa901_medidor")] public string Baa901Medidor { get; set; } = "-";

        [JsonPropertyName("baa902_consumo")] public string Baa902Consumo { get; set; } = "-";
        [JsonPropertyName("baa902_pot_media")] public string Baa902PotMedia { get; set; } = "-";
        [JsonPropertyName("baa902_acum_mes")] public string Baa902AcumMes { get; set; } = "-";
        [JsonPropertyName("baa902_medidor")] public string Baa902Medidor { get; set; } = "-";

        [JsonPropertyName("baa903_consumo")] public string Baa903Consumo { get; set; } = "-";
        [JsonPropertyName("baa903_pot_media")] public string Baa903PotMedia { get; set; } = "-";
        [JsonPropertyName("baa903_acum_mes")] public string Baa903AcumMes { get; set; } = "-";
        [JsonPropertyName("baa903_medidor")] public string Baa903Medidor { get; set; } = "-";

        [JsonPropertyName("baa904_consumo")] public string Baa904Consumo { get; set; } = "-";
        [JsonPropertyName("baa904_pot_media")] public string Baa904PotMedia { get; set; } = "-";
        [JsonPropertyName("baa904_acum_mes")] public string Baa904AcumMes { get; set; } = "-";
        [JsonPropertyName("baa904_medidor")] public string Baa904Medidor { get; set; } = "-";

        [JsonPropertyName("total_consumo_mwh")] public string TotalConsumoMwh { get; set; } = "-";
        [JsonPropertyName("total_consumo_pot_media")] public string TotalConsumoPotMedia { get; set; } = "-";
        [JsonPropertyName("total_consumo_acum_mes")] public string TotalConsumoAcumMes { get; set; } = "-";
        [JsonPropertyName("total_consumo_medidor")] public string TotalConsumoMedidor { get; set; } = "-";

        // Standby (Alimentador Concessionaria)
        [JsonPropertyName("bae901_final")] public string Bae901Final { get; set; } = "-";
        [JsonPropertyName("bae901_inicial")] public string Bae901Inicial { get; set; } = "-";
        [JsonPropertyName("bae901_consumo")] public string Bae901Consumo { get; set; } = "-";
        [JsonPropertyName("bae901_pot_media")] public string Bae901PotMedia { get; set; } = "-";
        [JsonPropertyName("bae901_acum_mes")] public string Bae901AcumMes { get; set; } = "-";

        // 2. COMBUSTÍVEIS
        [JsonPropertyName("ug01_comb_wois")] public string Ug01CombWois { get; set; } = "-";
        [JsonPropertyName("ug01_comb_sfoc")] public string Ug01CombSfoc { get; set; } = "-";
        [JsonPropertyName("ug01_comb_medidor")] public string Ug01CombMedidor { get; set; } = "-";

        [JsonPropertyName("ug02_comb_wois")] public string Ug02CombWois { get; set; } = "-";
        [JsonPropertyName("ug02_comb_sfoc")] public string Ug02CombSfoc { get; set; } = "-";
        [JsonPropertyName("ug02_comb_medidor")] public string Ug02CombMedidor { get; set; } = "-";

        [JsonPropertyName("total_comb_wois")] public string TotalCombWois { get; set; } = "-";
        [JsonPropertyName("total_comb_medidor")] public string TotalCombMedidor { get; set; } = "-";

        // 2.2 FLUXÔMETRO GERAL
        [JsonPropertyName("feeder_hfo_final")] public string FeederHfoFinal { get; set; } = "-";
        [JsonPropertyName("feeder_hfo_inicial")] public string FeederHfoInicial { get; set; } = "-";
        [JsonPropertyName("feeder_hfo_consumo")] public string FeederHfoConsumo { get; set; } = "-";
        [JsonPropertyName("feeder_hfo_acum_mes")] public string FeederHfoAcumMes { get; set; } = "-";
        [JsonPropertyName("feeder_hfo_sfoc")] public string FeederHfoSfoc { get; set; } = "-";
        [JsonPropertyName("maior_sfoc_dia")] public string MaiorSfocDia { get; set; } = "-";
        [JsonPropertyName("menor_sfoc_dia")] public string MenorSfocDia { get; set; } = "-";
        [JsonPropertyName("maior_sfoc_acum_mes")] public string MaiorSfocAcumMes { get; set; } = "-";
        [JsonPropertyName("menor_sfoc_acum_mes")] public string MenorSfocAcumMes { get; set; } = "-";

        [JsonPropertyName("total_hfo_consumido")] public string TotalHfoConsumido { get; set; } = "-";
        [JsonPropertyName("feeder_lfo_final")] public string FeederLfoFinal { get; set; } = "-";
        [JsonPropertyName("feeder_lfo_inicial")] public string FeederLfoInicial { get; set; } = "-";
        [JsonPropertyName("total_lfo_diferenca_final")] public string TotalLfoDiferencaFinal { get; set; } = "-";
        [JsonPropertyName("total_lfo_diferenca_inicial")] public string TotalLfoDiferencaInicial { get; set; } = "-";
        [JsonPropertyName("total_lfo_diferenca")] public string TotalLfoDiferenca { get; set; } = "-";
        [JsonPropertyName("total_lfo_fluxometro")] public string TotalLfoFluxometro { get; set; } = "-";
        [JsonPropertyName("lfo_transferido_caldeira_kg")] public string LfoTransferidoCaldeiraKg { get; set; } = "-";
        [JsonPropertyName("lfo_transferido_caldeira_acum_mes_kg")] public string LfoTransferidoCaldeiraAcumMesKg { get; set; } = "-";
        [JsonPropertyName("lfo_transferido_incendio_kg")] public string LfoTransferidoIncendioKg { get; set; } = "-";
        [JsonPropertyName("lfo_consumido_caldeira_kg")] public string LfoConsumidoCaldeiraKg { get; set; } = "-";

        // 2.3 ESTOQUE DE COMBUSTÍVEL
        [JsonPropertyName("hfo_tq1_lastro")] public string HfoTq1Lastro { get; set; } = "-";
        [JsonPropertyName("hfo_tq1_vol")] public string HfoTq1Vol { get; set; } = "-";
        [JsonPropertyName("hfo_tq1_wois_final")] public string HfoTq1WoisFinal { get; set; } = "-";
        [JsonPropertyName("hfo_tq1_wois_inicial")] public string HfoTq1WoisInicial { get; set; } = "-";
        [JsonPropertyName("hfo_tq1_autonomia")] public string HfoTq1Autonomia { get; set; } = "-";
        [JsonPropertyName("hfo_tq1_regua")] public string HfoTq1Regua { get; set; } = "-";

        [JsonPropertyName("hfo_tq2_lastro")] public string HfoTq2Lastro { get; set; } = "-";
        [JsonPropertyName("hfo_tq2_vol")] public string HfoTq2Vol { get; set; } = "-";
        [JsonPropertyName("hfo_tq2_wois_final")] public string HfoTq2WoisFinal { get; set; } = "-";
        [JsonPropertyName("hfo_tq2_wois_inicial")] public string HfoTq2WoisInicial { get; set; } = "-";
        [JsonPropertyName("hfo_tq2_autonomia")] public string HfoTq2Autonomia { get; set; } = "-";
        [JsonPropertyName("hfo_tq2_total")] public string HfoTq2Total { get; set; } = "-";
        [JsonPropertyName("hfo_tq2_regua")] public string HfoTq2Regua { get; set; } = "-";
        [JsonPropertyName("hfo_tq2_regua_inicial")] public string HfoTq2ReguaInicial { get; set; } = "-";

        [JsonPropertyName("hfo_tq_int_lastro")] public string HfoTqIntLastro { get; set; } = "-";
        [JsonPropertyName("hfo_tq_int_vol")] public string HfoTqIntVol { get; set; } = "-";
        [JsonPropertyName("hfo_tq_int_total")] public string HfoTqIntTotal { get; set; } = "-";
        [JsonPropertyName("hfo_tq_int_inicial")] public string HfoTqIntInicial { get; set; } = "-";
        [JsonPropertyName("hfo_tq_int_regua_final")] public string HfoTqIntReguaFinal { get; set; } = "-";
        [JsonPropertyName("hfo_tq_int_regua_inicial")] public string HfoTqIntReguaInicial { get; set; } = "-";

        [JsonPropertyName("hfo_tq_dia_lastro")] public string HfoTqDiaLastro { get; set; } = "-";
        [JsonPropertyName("hfo_tq_dia_vol")] public string HfoTqDiaVol { get; set; } = "-";
        [JsonPropertyName("hfo_tq_dia_total")] public string HfoTqDiaTotal { get; set; } = "-";
        [JsonPropertyName("hfo_tq_dia_inicial")] public string HfoTqDiaInicial { get; set; } = "-";
        [JsonPropertyName("hfo_tq_dia_regua_final")] public string HfoTqDiaReguaFinal { get; set; } = "-";
        [JsonPropertyName("hfo_tq_dia_regua_inicial")] public string HfoTqDiaReguaInicial { get; set; } = "-";

        [JsonPropertyName("hfo_tq1_regua_inicial")] public string HfoTq1ReguaInicial { get; set; } = "-";
        [JsonPropertyName("total_hfo_regua_inicial")] public string TotalHfoReguaInicial { get; set; } = "-";

        [JsonPropertyName("total_hfo_lastro")] public string TotalHfoLastro { get; set; } = "-";
        [JsonPropertyName("total_hfo_vol")] public string TotalHfoVol { get; set; } = "-";
        [JsonPropertyName("total_hfo_wois_final")] public string TotalHfoWoisFinal { get; set; } = "-";
        [JsonPropertyName("total_hfo_wois_inicial")] public string TotalHfoWoisInicial { get; set; } = "-";
        [JsonPropertyName("total_hfo_autonomia")] public string TotalHfoAutonomia { get; set; } = "-";
        [JsonPropertyName("total_hfo_autonomia_display")] public string TotalHfoAutonomiaDisplay { get; set; } = "-";
        [JsonPropertyName("total_hfo_autonomia_d")] public string TotalHfoAutonomiaDias { get; set; } = "-";
        [JsonPropertyName("total_hfo_regua")] public string TotalHfoRegua { get; set; } = "-";

        [JsonPropertyName("lfo_tq_lastro")] public string LfoTqLastro { get; set; } = "-";
        [JsonPropertyName("lfo_tq_vol")] public string LfoTqVol { get; set; } = "-";
        [JsonPropertyName("lfo_tq_wois_final")] public string LfoTqWoisFinal { get; set; } = "-";
        [JsonPropertyName("lfo_tq_wois_inicial")] public string LfoTqWoisInicial { get; set; } = "-";
        [JsonPropertyName("lfo_tq_regua_final")] public string LfoTqReguaFinal { get; set; } = "-";
        [JsonPropertyName("lfo_tq_regua_inicial")] public string LfoTqReguaInicial { get; set; } = "-";

        [JsonPropertyName("total_lfo_lastro")] public string TotalLfoLastro { get; set; } = "-";
        [JsonPropertyName("total_lfo_vol")] public string TotalLfoVol { get; set; } = "-";
        [JsonPropertyName("total_lfo_wois_final")] public string TotalLfoWoisFinal { get; set; } = "-";
        [JsonPropertyName("total_lfo_wois_inicial")] public string TotalLfoWoisInicial { get; set; } = "-";
        [JsonPropertyName("total_lfo_regua")] public string TotalLfoRegua { get; set; } = "-";
        [JsonPropertyName("total_lfo_regua_inicial")] public string TotalLfoReguaInicial { get; set; } = "-";
        [JsonPropertyName("total_lfo_final")] public string TotalLfoFinal { get; set; } = "-";
        [JsonPropertyName("total_lfo_inicial")] public string TotalLfoInicial { get; set; } = "-";
        [JsonPropertyName("total_lfo_acum")] public string TotalLfoAcum { get; set; } = "-";

        // 2.4 RECEBIMENTO DE COMBUSTÍVEL
        [JsonPropertyName("paa_901_final")] public string Paa901Final { get; set; } = "-";
        [JsonPropertyName("paa_901_inicial")] public string Paa901Inicial { get; set; } = "-";
        [JsonPropertyName("paa_901_rec")] public string Paa901Rec { get; set; } = "-";
        [JsonPropertyName("paa_901_acum")] public string Paa901Acum { get; set; } = "-";

        [JsonPropertyName("paa_902_final")] public string Paa902Final { get; set; } = "-";
        [JsonPropertyName("paa_902_inicial")] public string Paa902Inicial { get; set; } = "-";
        [JsonPropertyName("paa_902_rec")] public string Paa902Rec { get; set; } = "-";
        [JsonPropertyName("paa_902_acum")] public string Paa902Acum { get; set; } = "-";

        [JsonPropertyName("paa_903_final")] public string Paa903Final { get; set; } = "-";
        [JsonPropertyName("paa_903_inicial")] public string Paa903Inicial { get; set; } = "-";
        [JsonPropertyName("paa_903_rec")] public string Paa903Rec { get; set; } = "-";
        [JsonPropertyName("paa_903_acum")] public string Paa903Acum { get; set; } = "-";

        [JsonPropertyName("paa_904_final")] public string Paa904Final { get; set; } = "-";
        [JsonPropertyName("paa_904_inicial")] public string Paa904Inicial { get; set; } = "-";
        [JsonPropertyName("paa_904_rec")] public string Paa904Rec { get; set; } = "-";
        [JsonPropertyName("paa_904_acum")] public string Paa904Acum { get; set; } = "-";

        [JsonPropertyName("paa_904_lfo_final")] public string Paa904LfoFinal { get; set; } = "-";
        [JsonPropertyName("paa_904_lfo_inicial")] public string Paa904LfoInicial { get; set; } = "-";
        [JsonPropertyName("paa_904_lfo_rec")] public string Paa904LfoRec { get; set; } = "-";
        [JsonPropertyName("paa_904_lfo_acum")] public string Paa904LfoAcum { get; set; } = "-";

        [JsonPropertyName("hfo_caminhoes_qtd")] public string HfoCaminhoesQtd { get; set; } = "-";
        [JsonPropertyName("hfo_caminhoes_qtd_mes")] public string HfoCaminhoesQtdMes { get; set; } = "-";
        [JsonPropertyName("hfo_volume_massico")] public string HfoVolumeMassico { get; set; } = "-";
        [JsonPropertyName("lfo_caminhoes_qtd")] public string LfoCaminhoesQtd { get; set; } = "-";
        [JsonPropertyName("lfo_caminhoes_qtd_mes")] public string LfoCaminhoesQtdMes { get; set; } = "-";
        [JsonPropertyName("lfo_volume_massico")] public string LfoVolumeMassico { get; set; } = "-";
        [JsonPropertyName("lo_caminhoes_qtd")] public string LoCaminhoesQtd { get; set; } = "-";
        [JsonPropertyName("lo_caminhoes_qtd_mes")] public string LoCaminhoesQtdMes { get; set; } = "-";
        [JsonPropertyName("lo_volume_massico")] public string LoVolumeMassico { get; set; } = "-";
        [JsonPropertyName("borra_caminhoes_qtd")] public string BorraCaminhoesQtd { get; set; } = "-";
        [JsonPropertyName("borra_volume_kg")] public string BorraVolumeKg { get; set; } = "-";
        [JsonPropertyName("borra_total_descarregado_mes")] public string BorraTotalDescarregadoMes { get; set; } = "-";
        [JsonPropertyName("borra_caminhoes_qtd_mes")] public string BorraCaminhoesQtdMes { get; set; } = "-";
        [JsonPropertyName("lo_used_caminhoes_qtd")] public string LoUsedCaminhoesQtd { get; set; } = "-";
        [JsonPropertyName("lo_used_volume_kg")] public string LoUsedVolumeKg { get; set; } = "-";
        [JsonPropertyName("lo_used_total_descarregado_mes")] public string LoUsedTotalDescarregadoMes { get; set; } = "-";
        [JsonPropertyName("lo_used_caminhoes_qtd_mes")] public string LoUsedCaminhoesQtdMes { get; set; } = "-";

        [JsonIgnore] public string TotalHfoRec { get; set; } = "-";
        [JsonIgnore] public string TotalHfoRecebimentoNf { get; set; } = "-";
        [JsonPropertyName("rec_acumul_mes_kg_balanca")] public string RecAcumulMesKgBalanca { get; set; } = "-";
        [JsonPropertyName("lo_rec_dia_kg_balanca")] public string LoRecDiaKgBalanca { get; set; } = "-";
        [JsonPropertyName("lo_acumul_mes_kg_balanca")] public string LoAcumulMesKgBalanca { get; set; } = "-";

        // 3. ÓLEO LUBRIFICANTE
        [JsonPropertyName("lub_novo_final")] public string LubNovoFinal { get; set; } = "-";
        [JsonPropertyName("lub_novo_inicial")] public string LubNovoInicial { get; set; } = "-";
        [JsonPropertyName("lub_manut1_final")] public string LubManut1Final { get; set; } = "-";
        [JsonPropertyName("lub_manut1_inicial")] public string LubManut1Inicial { get; set; } = "-";
        [JsonPropertyName("lub_manut2_final")] public string LubManut2Final { get; set; } = "-";
        [JsonPropertyName("lub_manut2_inicial")] public string LubManut2Inicial { get; set; } = "-";
        [JsonPropertyName("lub_novo_consumo")] public string LubNovoConsumo { get; set; } = "-";
        [JsonPropertyName("lub_novo_leitura_24")] public string LubNovoLeitura24 { get; set; } = "-";
        [JsonPropertyName("lub_novo_leitura_00")] public string LubNovoLeitura00 { get; set; } = "-";
        [JsonPropertyName("total_lub_final")] public string TotalLubFinal { get; set; } = "-";
        [JsonPropertyName("total_lub_inicial")] public string TotalLubInicial { get; set; } = "-";
        
        // 3. 3 CONSUMO DE ÓLEO LUBRIFICANTE (RDO - Óleo das UGs)
        [JsonPropertyName("ug01_carter_var")] public string Ug01CarterVar { get; set; } = "-";
        [JsonPropertyName("ug01_carter_consumo")] public string Ug01CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug01_carter_consumo_lit")] public string Ug01CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug01_carter_relacao")] public string Ug01CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug01_carter_nivel")] public string Ug01CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug01_carter_completado")] public string Ug01CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug01_carter_sloc")] public string Ug01CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug02_carter_var")] public string Ug02CarterVar { get; set; } = "-";
        [JsonPropertyName("ug02_carter_consumo")] public string Ug02CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug02_carter_consumo_lit")] public string Ug02CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug02_carter_relacao")] public string Ug02CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug02_carter_nivel")] public string Ug02CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug02_carter_completado")] public string Ug02CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug02_carter_sloc")] public string Ug02CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug04_carter_var")] public string Ug04CarterVar { get; set; } = "-";
        [JsonPropertyName("ug04_carter_consumo")] public string Ug04CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug04_carter_consumo_lit")] public string Ug04CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug04_carter_relacao")] public string Ug04CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug04_carter_nivel")] public string Ug04CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug04_carter_completado")] public string Ug04CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug04_carter_sloc")] public string Ug04CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug05_carter_var")] public string Ug05CarterVar { get; set; } = "-";
        [JsonPropertyName("ug05_carter_consumo")] public string Ug05CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug05_carter_consumo_lit")] public string Ug05CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug05_carter_relacao")] public string Ug05CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug05_carter_nivel")] public string Ug05CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug05_carter_completado")] public string Ug05CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug05_carter_sloc")] public string Ug05CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug03_carter_var")] public string Ug03CarterVar { get; set; } = "-";
        [JsonPropertyName("ug03_carter_consumo")] public string Ug03CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug03_carter_consumo_lit")] public string Ug03CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug03_carter_relacao")] public string Ug03CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug03_carter_nivel")] public string Ug03CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug03_carter_completado")] public string Ug03CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug03_carter_sloc")] public string Ug03CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug06_carter_var")] public string Ug06CarterVar { get; set; } = "-";
        [JsonPropertyName("ug06_carter_consumo")] public string Ug06CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug06_carter_consumo_lit")] public string Ug06CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug06_carter_relacao")] public string Ug06CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug06_carter_nivel")] public string Ug06CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug06_carter_completado")] public string Ug06CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug06_carter_sloc")] public string Ug06CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug07_carter_var")] public string Ug07CarterVar { get; set; } = "-";
        [JsonPropertyName("ug07_carter_consumo")] public string Ug07CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug07_carter_consumo_lit")] public string Ug07CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug07_carter_relacao")] public string Ug07CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug07_carter_nivel")] public string Ug07CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug07_carter_completado")] public string Ug07CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug07_carter_sloc")] public string Ug07CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug08_carter_var")] public string Ug08CarterVar { get; set; } = "-";
        [JsonPropertyName("ug08_carter_consumo")] public string Ug08CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug08_carter_consumo_lit")] public string Ug08CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug08_carter_relacao")] public string Ug08CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug08_carter_nivel")] public string Ug08CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug08_carter_completado")] public string Ug08CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug08_carter_sloc")] public string Ug08CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug09_carter_var")] public string Ug09CarterVar { get; set; } = "-";
        [JsonPropertyName("ug09_carter_consumo")] public string Ug09CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug09_carter_consumo_lit")] public string Ug09CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug09_carter_relacao")] public string Ug09CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug09_carter_nivel")] public string Ug09CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug09_carter_completado")] public string Ug09CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug09_carter_sloc")] public string Ug09CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug10_carter_var")] public string Ug10CarterVar { get; set; } = "-";
        [JsonPropertyName("ug10_carter_consumo")] public string Ug10CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug10_carter_consumo_lit")] public string Ug10CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug10_carter_relacao")] public string Ug10CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug10_carter_nivel")] public string Ug10CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug10_carter_completado")] public string Ug10CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug10_carter_sloc")] public string Ug10CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug11_carter_var")] public string Ug11CarterVar { get; set; } = "-";
        [JsonPropertyName("ug11_carter_consumo")] public string Ug11CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug11_carter_consumo_lit")] public string Ug11CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug11_carter_relacao")] public string Ug11CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug11_carter_nivel")] public string Ug11CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug11_carter_completado")] public string Ug11CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug11_carter_sloc")] public string Ug11CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug12_carter_var")] public string Ug12CarterVar { get; set; } = "-";
        [JsonPropertyName("ug12_carter_consumo")] public string Ug12CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug12_carter_consumo_lit")] public string Ug12CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug12_carter_relacao")] public string Ug12CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug12_carter_nivel")] public string Ug12CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug12_carter_completado")] public string Ug12CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug12_carter_sloc")] public string Ug12CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug13_carter_var")] public string Ug13CarterVar { get; set; } = "-";
        [JsonPropertyName("ug13_carter_consumo")] public string Ug13CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug13_carter_consumo_lit")] public string Ug13CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug13_carter_relacao")] public string Ug13CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug13_carter_nivel")] public string Ug13CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug13_carter_completado")] public string Ug13CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug13_carter_sloc")] public string Ug13CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug14_carter_var")] public string Ug14CarterVar { get; set; } = "-";
        [JsonPropertyName("ug14_carter_consumo")] public string Ug14CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug14_carter_consumo_lit")] public string Ug14CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug14_carter_relacao")] public string Ug14CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug14_carter_nivel")] public string Ug14CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug14_carter_completado")] public string Ug14CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug14_carter_sloc")] public string Ug14CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug15_carter_var")] public string Ug15CarterVar { get; set; } = "-";
        [JsonPropertyName("ug15_carter_consumo")] public string Ug15CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug15_carter_consumo_lit")] public string Ug15CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug15_carter_relacao")] public string Ug15CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug15_carter_nivel")] public string Ug15CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug15_carter_completado")] public string Ug15CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug15_carter_sloc")] public string Ug15CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug16_carter_var")] public string Ug16CarterVar { get; set; } = "-";
        [JsonPropertyName("ug16_carter_consumo")] public string Ug16CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug16_carter_consumo_lit")] public string Ug16CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug16_carter_relacao")] public string Ug16CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug16_carter_nivel")] public string Ug16CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug16_carter_completado")] public string Ug16CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug16_carter_sloc")] public string Ug16CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug17_carter_var")] public string Ug17CarterVar { get; set; } = "-";
        [JsonPropertyName("ug17_carter_consumo")] public string Ug17CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug17_carter_consumo_lit")] public string Ug17CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug17_carter_relacao")] public string Ug17CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug17_carter_nivel")] public string Ug17CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug17_carter_completado")] public string Ug17CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug17_carter_sloc")] public string Ug17CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug18_carter_var")] public string Ug18CarterVar { get; set; } = "-";
        [JsonPropertyName("ug18_carter_consumo")] public string Ug18CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug18_carter_consumo_lit")] public string Ug18CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug18_carter_relacao")] public string Ug18CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug18_carter_nivel")] public string Ug18CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug18_carter_completado")] public string Ug18CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug18_carter_sloc")] public string Ug18CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug19_carter_var")] public string Ug19CarterVar { get; set; } = "-";
        [JsonPropertyName("ug19_carter_consumo")] public string Ug19CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug19_carter_consumo_lit")] public string Ug19CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug19_carter_relacao")] public string Ug19CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug19_carter_nivel")] public string Ug19CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug19_carter_completado")] public string Ug19CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug19_carter_sloc")] public string Ug19CarterSloc { get; set; } = "-";

        [JsonPropertyName("ug20_carter_var")] public string Ug20CarterVar { get; set; } = "-";
        [JsonPropertyName("ug20_carter_consumo")] public string Ug20CarterConsumo { get; set; } = "-";
        [JsonPropertyName("ug20_carter_consumo_lit")] public string Ug20CarterConsumoLit { get; set; } = "-";
        [JsonPropertyName("ug20_carter_relacao")] public string Ug20CarterRelacao { get; set; } = "-";
        [JsonPropertyName("ug20_carter_nivel")] public string Ug20CarterNivel { get; set; } = "-";
        [JsonPropertyName("ug20_carter_completado")] public string Ug20CarterCompletado { get; set; } = "-";
        [JsonPropertyName("ug20_carter_sloc")] public string Ug20CarterSloc { get; set; } = "-";

        [JsonPropertyName("total_carter_consumo")] public string TotalCarterConsumoDia { get; set; } = "-";
        [JsonPropertyName("total_carter_relacao")] public string TotalCarterRelacaoDia { get; set; } = "-";
        [JsonPropertyName("total_lub_consumido")] public string TotalLubConsumido { get; set; } = "-";
        [JsonPropertyName("total_lub_sloc")] public string TotalLubSloc { get; set; } = "-";
        [JsonPropertyName("corp_lub_consumo_dia")] public string CorpLubConsumoDia { get; set; } = "-";
        [JsonPropertyName("corp_lub_abastecimento")] public string CorpLubAbastecimento { get; set; } = "-";
        [JsonPropertyName("corp_lub_reposicao_novo")] public string CorpLubReposicaoNovo { get; set; } = "-";
        [JsonPropertyName("corp_lub_sloc")] public string CorpLubSloc { get; set; } = "-";
        [JsonPropertyName("corp_lub_consumo_acum")] public string CorpLubConsumoAcum { get; set; } = "-";
        [JsonPropertyName("corp_lub_reposicao_acum")] public string CorpLubReposicaoAcum { get; set; } = "-";

        // 4. OUTRAS INFORMAÇÕES
        [JsonPropertyName("osmose_final")] public string OsmoseFinal { get; set; } = "-";
        [JsonPropertyName("osmose_inicial")] public string OsmoseInicial { get; set; } = "-";
        [JsonPropertyName("osmose_consumo")] public string OsmoseConsumo { get; set; } = "-";
        [JsonPropertyName("osmose_acum_mes")] public string OsmoseAcumMes { get; set; } = "-";

        [JsonPropertyName("borra_final")] public string BorraFinal { get; set; } = "-";
        [JsonPropertyName("borra_inicial")] public string BorraInicial { get; set; } = "-";
        [JsonPropertyName("borra_consumo")] public string BorraConsumo { get; set; } = "-";
        [JsonPropertyName("borra_acum_mes")] public string BorraAcumMes { get; set; } = "-";

        [JsonPropertyName("oleo_usado_final")] public string OleoUsadoFinal { get; set; } = "-";
        [JsonPropertyName("oleo_usado_inicial")] public string OleoUsadoInicial { get; set; } = "-";
        [JsonPropertyName("oleo_usado_consumo")] public string OleoUsadoConsumo { get; set; } = "-";
        [JsonPropertyName("oleo_usado_acum_mes")] public string OleoUsadoAcumMes { get; set; } = "-";

        // SEGURANÇA
        [JsonPropertyName("seg_dias_amb")] public string SegDiasAmb { get; set; } = "-";
        [JsonPropertyName("seg_acid_sem")] public string SegAcidSem { get; set; } = "-";
        [JsonPropertyName("seg_dias_com")] public string SegDiasCom { get; set; } = "-";
        [JsonPropertyName("seg_acid_com")] public string SegAcidCom { get; set; } = "-";

        // 3. 4 HORÍMETROS DAS SEPARADORAS (20 separadores)
        [JsonPropertyName("sep01_horim")] public string Sep01Horim { get; set; } = "-";
        [JsonPropertyName("sep01_dia")] public string Sep01Dia { get; set; } = "-";
        [JsonPropertyName("sep01_mes")] public string Sep01Mes { get; set; } = "-";
        [JsonPropertyName("sep02_horim")] public string Sep02Horim { get; set; } = "-";
        [JsonPropertyName("sep02_dia")] public string Sep02Dia { get; set; } = "-";
        [JsonPropertyName("sep02_mes")] public string Sep02Mes { get; set; } = "-";
        [JsonPropertyName("sep03_horim")] public string Sep03Horim { get; set; } = "-";
        [JsonPropertyName("sep03_dia")] public string Sep03Dia { get; set; } = "-";
        [JsonPropertyName("sep03_mes")] public string Sep03Mes { get; set; } = "-";
        [JsonPropertyName("sep04_horim")] public string Sep04Horim { get; set; } = "-";
        [JsonPropertyName("sep04_dia")] public string Sep04Dia { get; set; } = "-";
        [JsonPropertyName("sep04_mes")] public string Sep04Mes { get; set; } = "-";
        [JsonPropertyName("sep05_horim")] public string Sep05Horim { get; set; } = "-";
        [JsonPropertyName("sep05_dia")] public string Sep05Dia { get; set; } = "-";
        [JsonPropertyName("sep05_mes")] public string Sep05Mes { get; set; } = "-";
        [JsonPropertyName("sep06_horim")] public string Sep06Horim { get; set; } = "-";
        [JsonPropertyName("sep06_dia")] public string Sep06Dia { get; set; } = "-";
        [JsonPropertyName("sep06_mes")] public string Sep06Mes { get; set; } = "-";
        [JsonPropertyName("sep07_horim")] public string Sep07Horim { get; set; } = "-";
        [JsonPropertyName("sep07_dia")] public string Sep07Dia { get; set; } = "-";
        [JsonPropertyName("sep07_mes")] public string Sep07Mes { get; set; } = "-";
        [JsonPropertyName("sep08_horim")] public string Sep08Horim { get; set; } = "-";
        [JsonPropertyName("sep08_dia")] public string Sep08Dia { get; set; } = "-";
        [JsonPropertyName("sep08_mes")] public string Sep08Mes { get; set; } = "-";
        [JsonPropertyName("sep09_horim")] public string Sep09Horim { get; set; } = "-";
        [JsonPropertyName("sep09_dia")] public string Sep09Dia { get; set; } = "-";
        [JsonPropertyName("sep09_mes")] public string Sep09Mes { get; set; } = "-";
        [JsonPropertyName("sep10_horim")] public string Sep10Horim { get; set; } = "-";
        [JsonPropertyName("sep10_dia")] public string Sep10Dia { get; set; } = "-";
        [JsonPropertyName("sep10_mes")] public string Sep10Mes { get; set; } = "-";
        [JsonPropertyName("sep11_horim")] public string Sep11Horim { get; set; } = "-";
        [JsonPropertyName("sep11_dia")] public string Sep11Dia { get; set; } = "-";
        [JsonPropertyName("sep11_mes")] public string Sep11Mes { get; set; } = "-";
        [JsonPropertyName("sep12_horim")] public string Sep12Horim { get; set; } = "-";
        [JsonPropertyName("sep12_dia")] public string Sep12Dia { get; set; } = "-";
        [JsonPropertyName("sep12_mes")] public string Sep12Mes { get; set; } = "-";
        [JsonPropertyName("sep13_horim")] public string Sep13Horim { get; set; } = "-";
        [JsonPropertyName("sep13_dia")] public string Sep13Dia { get; set; } = "-";
        [JsonPropertyName("sep13_mes")] public string Sep13Mes { get; set; } = "-";
        [JsonPropertyName("sep14_horim")] public string Sep14Horim { get; set; } = "-";
        [JsonPropertyName("sep14_dia")] public string Sep14Dia { get; set; } = "-";
        [JsonPropertyName("sep14_mes")] public string Sep14Mes { get; set; } = "-";
        [JsonPropertyName("sep15_horim")] public string Sep15Horim { get; set; } = "-";
        [JsonPropertyName("sep15_dia")] public string Sep15Dia { get; set; } = "-";
        [JsonPropertyName("sep15_mes")] public string Sep15Mes { get; set; } = "-";
        [JsonPropertyName("sep16_horim")] public string Sep16Horim { get; set; } = "-";
        [JsonPropertyName("sep16_dia")] public string Sep16Dia { get; set; } = "-";
        [JsonPropertyName("sep16_mes")] public string Sep16Mes { get; set; } = "-";
        [JsonPropertyName("sep17_horim")] public string Sep17Horim { get; set; } = "-";
        [JsonPropertyName("sep17_dia")] public string Sep17Dia { get; set; } = "-";
        [JsonPropertyName("sep17_mes")] public string Sep17Mes { get; set; } = "-";
        [JsonPropertyName("sep18_horim")] public string Sep18Horim { get; set; } = "-";
        [JsonPropertyName("sep18_dia")] public string Sep18Dia { get; set; } = "-";
        [JsonPropertyName("sep18_mes")] public string Sep18Mes { get; set; } = "-";
        [JsonPropertyName("sep19_horim")] public string Sep19Horim { get; set; } = "-";
        [JsonPropertyName("sep19_dia")] public string Sep19Dia { get; set; } = "-";
        [JsonPropertyName("sep19_mes")] public string Sep19Mes { get; set; } = "-";
        [JsonPropertyName("sep20_horim")] public string Sep20Horim { get; set; } = "-";
        [JsonPropertyName("sep20_dia")] public string Sep20Dia { get; set; } = "-";
        [JsonPropertyName("sep20_mes")] public string Sep20Mes { get; set; } = "-";
        [JsonPropertyName("separadores")] public List<SeparadorDataDto> Separadores { get; set; } = new List<SeparadorDataDto>();

        // 2.1 COMBUSTÍVEL POR UG (Fluxômetro dos Motores)
        [JsonPropertyName("combustiveis_ug")] public List<CombustivelUgDto> CombustiveisUg { get; set; } = new List<CombustivelUgDto>();

        // CORPORATIVO (Campos específicos)
        [JsonPropertyName("operacao_resumo")] public string OperacaoResumo { get; set; } = "Não houveram ocorrências relevantes.";
        [JsonPropertyName("observacoes")] public string Observacoes { get; set; } = "";

        // Helpers para XAML
        [JsonIgnore] public List<UgDataDto> Ugs1to10 => Ugs?.Count >= 10 ? Ugs.GetRange(0, 10) : Ugs;
        [JsonIgnore] public List<UgDataDto> Ugs11to20 => Ugs?.Count >= 20 ? Ugs.GetRange(10, 10) : new List<UgDataDto>();
        [JsonIgnore] public List<SeparadorDataDto> Separadores1to10 => Separadores?.Count >= 10 ? Separadores.GetRange(0, 10) : Separadores;
        [JsonIgnore] public List<SeparadorDataDto> Separadores11to20 => Separadores?.Count >= 20 ? Separadores.GetRange(10, 10) : new List<SeparadorDataDto>();
    }

    public class UgDataDto
    {
        [JsonPropertyName("id")] public int Id { get; set; }
        [JsonPropertyName("nome")] public string Nome { get; set; } = "";
        
        // Status e Motivos (Corporativo)
        [JsonPropertyName("status_cor")] public string StatusCor { get; set; } = "Gray"; 
        [JsonPropertyName("status_texto")] public string StatusTexto { get; set; } = "";
        [JsonPropertyName("motivo")] public string Motivo { get; set; } = "";
        [JsonPropertyName("previsao_retorno")] public string PrevisaoRetorno { get; set; } = "";

        // Energia
        [JsonPropertyName("geracao")] public string Geracao { get; set; } = "-";
        [JsonPropertyName("pot_media")] public string PotMedia { get; set; } = "-";
        [JsonPropertyName("acum_mes")] public string AcumMes { get; set; } = "-";
        [JsonPropertyName("partidas")] public string Partidas { get; set; } = "-";
        [JsonPropertyName("tempo_op")] public string TempoOp { get; set; } = "-";
        [JsonPropertyName("tempo_op_acum")] public string TempoOpAcum { get; set; } = "-";
        [JsonPropertyName("horimetro")] public string Horimetro { get; set; } = "-";
        [JsonPropertyName("lavagem")] public string Lavagem { get; set; } = "-";
        [JsonPropertyName("lavagem_cor")] public string LavagemCor { get; set; } = "Green";
        [JsonPropertyName("lavagem_perc")] public double LavagemPerc { get; set; } = 0;

        // Combustível
        [JsonPropertyName("comb_wois")] public string CombWois { get; set; } = "-";
        [JsonPropertyName("comb_sfoc")] public string CombSfoc { get; set; } = "-";
        [JsonPropertyName("comb_medidor")] public string CombMedidor { get; set; } = "-";
        [JsonPropertyName("comb_sfoc_acum")] public string CombSfocAcum { get; set; } = "-";
        [JsonPropertyName("comb_flux_media")] public string CombFluxMedia { get; set; } = "-";
        [JsonPropertyName("comb_flux_acum")] public string CombFluxAcum { get; set; } = "-";

        // Óleo
        [JsonPropertyName("carter_var")] public string CarterVar { get; set; } = "-";
        [JsonPropertyName("carter_consumo")] public string CarterConsumo { get; set; } = "-";
        [JsonPropertyName("carter_relacao")] public string CarterRelacao { get; set; } = "-";
        [JsonPropertyName("carter_nivel")] public string CarterNivel { get; set; } = "-";
        [JsonPropertyName("carter_completado")] public string CarterCompletado { get; set; } = "-";
        [JsonPropertyName("carter_sloc")] public string CarterSloc { get; set; } = "-";
        [JsonPropertyName("carter_nivel_cor")] public string CarterNivelCor { get; set; } = "Gray"; 
        
        // Separadoras
        [JsonPropertyName("sep_dia")] public string SepDia { get; set; } = "-";
        [JsonPropertyName("sep_mes")] public string SepMes { get; set; } = "-";
        [JsonPropertyName("sep_horim")] public string SepHorim { get; set; } = "-";
        [JsonPropertyName("sep_horim_mes_ant")] public string SepHorimMesAnt { get; set; } = "-";
    }

    public class SeparadorDataDto
    {
        [JsonPropertyName("id")] public int Id { get; set; }
        [JsonPropertyName("nome")] public string Nome { get; set; } = "";
        [JsonPropertyName("horas_dia")] public string HorasDia { get; set; } = "-";
        [JsonPropertyName("horas_mes")] public string HorasMes { get; set; } = "-";
        [JsonPropertyName("horimetro")] public string Horimetro { get; set; } = "-";
        [JsonPropertyName("horim_mes_ant")] public string HorimMesAnt { get; set; } = "-";
    }

    public class CombustivelUgDto
    {
        [JsonPropertyName("id")] public int Id { get; set; }
        [JsonPropertyName("nome")] public string Nome { get; set; } = "";
        [JsonPropertyName("wois_sum")] public string WoisSum { get; set; } = "-";
        [JsonPropertyName("sfoc")] public string Sfoc { get; set; } = "-";
        [JsonPropertyName("medidor")] public string Medidor { get; set; } = "-";
        [JsonPropertyName("sfoc_acum")] public string SfocAcum { get; set; } = "-";
        [JsonPropertyName("flux_acum")] public string FluxAcum { get; set; } = "-";
    }
}
