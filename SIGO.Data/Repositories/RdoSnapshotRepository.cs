// ================================================================
// RdoSnapshotRepository.cs
// ================================================================
// Repositório para leitura e escrita das tabelas de snapshot geral do RDO.
// Cobre: Fases 3+4 — Feeder HFO, Tanques, BAA/BAE, PAA, Osmose, Borra, Segurança

using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using SIGO.Data;

namespace SIGO.Data.Repositories
{
    /// <summary>
    /// Acesso às tabelas rdo_snapshot_geral e rdo_snapshot_status_ug.
    /// Upsert e leitura de todos os campos gerais do RDO por data.
    /// </summary>
    public class RdoSnapshotRepository
    {
        private readonly DatabaseManager _db;

        public RdoSnapshotRepository(DatabaseManager db)
        {
            _db = db;
        }

        // ─────────────────────────────────────────────────────────────
        // LEITURA
        // ─────────────────────────────────────────────────────────────

        /// <summary>Lê o snapshot geral para uma data.</summary>
        public RdoSnapshotGeralDto? GetGeralForDate(DateTime date, bool isPreview)
        {
            try
            {
                if (!TableExists("rdo_snapshot_geral")) return null;

                var dt = _db.ExecuteQuery(
                    "SELECT * FROM rdo_snapshot_geral WHERE data_operacional = @date AND is_preview = @preview LIMIT 1",
                    ("@date", date.Date.ToString("yyyy-MM-dd")),
                    ("@preview", isPreview ? 1 : 0));

                if (dt.Rows.Count == 0) return null;
                return MapGeralRow(dt.Rows[0]);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoSnapshotRepository] GetGeral error: {ex.Message}");
                return null;
            }
        }

        /// <summary>Lê status das UGs para uma data.</summary>
        public List<RdoSnapshotStatusUgDto> GetStatusUgsForDate(DateTime date, bool isPreview)
        {
            try
            {
                if (!TableExists("rdo_snapshot_status_ug")) return new();

                var dt = _db.ExecuteQuery(
                    "SELECT * FROM rdo_snapshot_status_ug WHERE data_operacional = @date AND is_preview = @preview ORDER BY ug_numero",
                    ("@date", date.Date.ToString("yyyy-MM-dd")),
                    ("@preview", isPreview ? 1 : 0));

                return dt.Rows.Cast<DataRow>().Select(r => new RdoSnapshotStatusUgDto
                {
                    UgNumero    = SafeInt(r, "ug_numero"),
                    StatusCor   = r["status_cor"]?.ToString() ?? "Gray",
                    StatusTexto = r["status_texto"]?.ToString() ?? "",
                    Motivo      = r["motivo"]?.ToString() ?? "",
                    PrevisaoRetorno = r["previsao_retorno"]?.ToString() ?? ""
                }).ToList();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoSnapshotRepository] GetStatusUgs error: {ex.Message}");
                return new List<RdoSnapshotStatusUgDto>();
            }
        }

        /// <summary>Lê os dados dos separadores para uma data.</summary>
        public List<RdoSnapshotSeparadorDto> GetSeparadoresForDate(DateTime date, bool isPreview)
        {
            try
            {
                if (!TableExists("rdo_snapshot_separadores")) return new List<RdoSnapshotSeparadorDto>();

                var dt = _db.ExecuteQuery(
                    "SELECT * FROM rdo_snapshot_separadores WHERE data_operacional = @date AND is_preview = @preview ORDER BY sep_numero",
                    ("@date", date.Date.ToString("yyyy-MM-dd")),
                    ("@preview", isPreview ? 1 : 0));

                return dt.Rows.Cast<DataRow>().Select(r => new RdoSnapshotSeparadorDto
                {
                    SepNumero   = SafeInt(r, "sep_numero"),
                    Horimetro   = SafeDec(r, "horimetro"),
                    HorasDia    = SafeDec(r, "horas_dia"),
                    HorasMes    = SafeDec(r, "horas_mes")
                }).ToList();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoSnapshotRepository] GetSeparadores error: {ex.Message}");
                return new List<RdoSnapshotSeparadorDto>();
            }
        }

        /// <summary>
        /// Calcula totais da estação dinamicamente a partir dos dados persistidos (Fase 1+2).
        /// Usado como fallback quando o snapshot geral ainda não foi gerado.
        /// </summary>
        public StationTotalsDto GetDynamicStationTotals(DateTime date, bool isPreview)
        {
            var res = new StationTotalsDto();
            try
            {
                // 1. Totais das UGs (Geração e LO) vindos do Tabelão
                var dtUg = _db.ExecuteQuery(@"
                    SELECT 
                        SUM(kwh_delta_dia) as total_gen,
                        SUM(oleo_delta_dia) as total_lo,
                        SUM(kwh_acum_mes) as acum_gen
                    FROM rdo_pre_calculated_daily
                    WHERE data_operacional = @date AND is_preview = @preview",
                    ("@date", date.Date.ToString("yyyy-MM-dd")),
                    ("@preview", isPreview ? 1 : 0));

                if (dtUg.Rows.Count > 0 && dtUg.Rows[0][0] != DBNull.Value)
                {
                    res.TotalGeracaoBrutaKwh = SafeDec(dtUg.Rows[0], "total_gen") ?? 0m;
                    res.TotalOilConsumoDia   = SafeDec(dtUg.Rows[0], "total_lo") ?? 0m;
                    res.TotalAcumMesBrutaKwh = SafeDec(dtUg.Rows[0], "acum_gen") ?? 0m;
                }

                // 2. Cálculo dinâmico de BAA (Consumo Interno) via MidnightReadings
                // Guia v3.3: anteriores nulos são tratados como zero.
                string dateStr = date.Date.ToString("yyyy-MM-dd");
                string prevStr = date.AddDays(-1).Date.ToString("yyyy-MM-dd");
                string prevMonthLastStr = new DateTime(date.Year, date.Month, 1).AddDays(-1).ToString("yyyy-MM-dd");

                var dtBaa = _db.ExecuteQuery(@"
                    WITH Cur AS (
                        SELECT tag_name, reading_value FROM MidnightReadingValues v 
                        JOIN MidnightReadingSessions s ON s.id = v.session_id 
                        WHERE DATE(s.reading_date) = @curr
                    ),
                    Prev AS (
                        SELECT tag_name, reading_value FROM MidnightReadingValues v 
                        JOIN MidnightReadingSessions s ON s.id = v.session_id 
                        WHERE DATE(s.reading_date) = @prev
                    ),
                    PrevMonth AS (
                        SELECT tag_name, reading_value FROM MidnightReadingValues v
                        JOIN MidnightReadingSessions s ON s.id = v.session_id
                        WHERE DATE(s.reading_date) = @prevMonthLast
                    )
                    SELECT 
                        SUM(MAX(0, CAST(Cur.reading_value AS REAL) - COALESCE(CAST(Prev.reading_value AS REAL), 0))) * 1000.0 as delta_kwh,
                        SUM(MAX(0, CAST(Cur.reading_value AS REAL) - COALESCE(CAST(PrevMonth.reading_value AS REAL), 0))) * 1000.0 as acum_mes_kwh
                    FROM Cur
                    LEFT JOIN Prev ON Cur.tag_name = Prev.tag_name
                    LEFT JOIN PrevMonth ON Cur.tag_name = PrevMonth.tag_name
                    WHERE Cur.tag_name IN (
                        'BAA_901_ACTIVE_ENERGY,_EXPORTED_MWH',
                        'BAA_902_ACTIVE_ENERGY,_EXPORTED_MWH',
                        'BAA_903_ACTIVE_ENERGY,_EXPORTED_MWH',
                        'BAA_904_ACTIVE_ENERGY,_EXPORTED_MWH'
                    )",
                    ("@curr", dateStr),
                    ("@prev", prevStr),
                    ("@prevMonthLast", prevMonthLastStr));

                if (dtBaa.Rows.Count > 0)
                {
                    res.TotalConsumoDiaKwh = SafeDec(dtBaa.Rows[0], "delta_kwh") ?? 0m;
                    res.TotalConsumoAcumMesKwh = SafeDec(dtBaa.Rows[0], "acum_mes_kwh") ?? 0m;
                }

                // 3. Energia líquida conforme guia: bruta - consumo interno (BAA)
                res.TotalGeracaoLiqKwh = Math.Max(0m, res.TotalGeracaoBrutaKwh - res.TotalConsumoDiaKwh);
                res.TotalAcumMesLiqKwh = Math.Max(0m, res.TotalAcumMesBrutaKwh - res.TotalConsumoAcumMesKwh);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoSnapshotRepository] GetDynamicStationTotals error: {ex.Message}");
            }
            return res;
        }

        // ─────────────────────────────────────────────────────────────
        // ESCRITA
        // ─────────────────────────────────────────────────────────────

        /// <summary>Insere ou substitui snapshot geral para uma data.</summary>
        public void UpsertGeral(RdoSnapshotGeralDto d)
        {
            try
            {
                var sql = @"
                    INSERT OR REPLACE INTO rdo_snapshot_geral (
                        data_operacional, is_preview, is_from_import,                        total_geracao_bruta_kwh, total_acum_mes_bruta_kwh,                        total_geracao_liq_kwh, total_geracao_liq_mwh, total_pot_liq_media, total_pot_liq_media_mw, total_acum_mes_liq_kwh,
                        baa901_consumo_kwh, baa901_consumo_mwh, baa901_pot_media, baa901_pot_media_mw, baa901_acum_mes_kwh, baa901_acum_mes_mwh, baa901_medidor, baa901_medidor_mwh,
                        baa902_consumo_kwh, baa902_consumo_mwh, baa902_pot_media, baa902_pot_media_mw, baa902_acum_mes_kwh, baa902_acum_mes_mwh, baa902_medidor, baa902_medidor_mwh,
                        baa903_consumo_kwh, baa903_consumo_mwh, baa903_pot_media, baa903_pot_media_mw, baa903_acum_mes_kwh, baa903_acum_mes_mwh, baa903_medidor, baa903_medidor_mwh,
                        baa904_consumo_kwh, baa904_consumo_mwh, baa904_pot_media, baa904_pot_media_mw, baa904_acum_mes_kwh, baa904_acum_mes_mwh, baa904_medidor, baa904_medidor_mwh,
                        total_consumo_kwh, total_consumo_mwh, total_consumo_pot_media, total_consumo_pot_media_mw, total_consumo_acum_mes, total_consumo_acum_mes_mwh,
                        bae901_consumo_kwh, bae901_consumo_mwh, bae901_pot_media, bae901_pot_media_mw, bae901_acum_mes, bae901_acum_mes_mwh, bae901_medidor_final, bae901_medidor_inicial,
                        feeder_hfo_final_kg, feeder_hfo_inicial_kg, feeder_hfo_consumo_kg,
                        feeder_hfo_acum_mes_kg, total_hfo_sfoc, total_hfo_sfoc_kg_mwh,
                        feeder_lfo_final_kg, feeder_lfo_inicial_kg,
                        total_lfo_diferenca_final_kg, total_lfo_diferenca_inicial_kg,
                        total_hfo_consumido, total_lfo_diferenca, total_lfo_fluxometro,
                        lfo_transferido_caldeira_kg, lfo_transferido_caldeira_acum_mes_kg,
                        lfo_transferido_incendio_kg, lfo_consumido_caldeira_kg,
                        hfo_tq1_wois_final, hfo_tq1_wois_inicial, hfo_tq1_vol, hfo_tq1_lastro, hfo_tq1_regua_final, hfo_tq1_regua_inicial, hfo_tq1_autonomia,
                        hfo_tq2_wois_final, hfo_tq2_wois_inicial, hfo_tq2_vol, hfo_tq2_lastro, hfo_tq2_regua_final, hfo_tq2_regua_inicial, hfo_tq2_autonomia,
                        hfo_tq_int_wois_final, hfo_tq_int_wois_inicial, hfo_tq_int_vol, hfo_tq_int_lastro, hfo_tq_int_regua_final, hfo_tq_int_regua_inicial,
                        hfo_tq_dia_wois_final, hfo_tq_dia_wois_inicial, hfo_tq_dia_vol, hfo_tq_dia_lastro, hfo_tq_dia_regua_final, hfo_tq_dia_regua_inicial,
                        total_hfo_wois_final, total_hfo_wois_inicial, total_hfo_vol, total_hfo_lastro, total_hfo_regua, total_hfo_regua_inicial, total_hfo_autonomia,
                        lfo_tq_wois_final, lfo_tq_wois_inicial, lfo_tq_vol, lfo_tq_lastro, lfo_tq_regua_final, lfo_tq_regua_inicial,
                        total_lfo_wois_final, total_lfo_wois_inicial, total_lfo_vol, total_lfo_lastro, total_lfo_regua, total_lfo_regua_inicial,
                        paa_901_final, paa_901_inicial, paa_901_rec, paa_901_acum,
                        paa_902_final, paa_902_inicial, paa_902_rec, paa_902_acum,
                        paa_903_final, paa_903_inicial, paa_903_rec, paa_903_acum,
                        paa_904_final, paa_904_inicial, paa_904_rec, paa_904_acum,
                        paa_904_lfo_final, paa_904_lfo_inicial, paa_904_lfo_rec, paa_904_lfo_acum,
                        hfo_caminhoes_qtd, hfo_volume_massico, lfo_caminhoes_qtd, lfo_volume_massico,
                        lub_novo_final, lub_novo_inicial, lub_novo_consumo,
                        lub_manut1_final, lub_manut1_inicial, lub_manut2_final, lub_manut2_inicial,
                        total_lub_consumido_kg, total_lub_sloc,
                        corp_lub_consumo_dia, corp_lub_reposicao_novo, corp_lub_sloc, corp_lub_consumo_acum, corp_lub_reposicao_acum,
                        osmose_final, osmose_inicial, osmose_consumo, osmose_acum_mes,
                        borra_final, borra_inicial, borra_consumo, borra_acum_mes,
                        oleo_usado_final, oleo_usado_inicial, oleo_usado_consumo, oleo_usado_acum_mes,
                        seg_dias_amb, seg_acid_sem, seg_dias_com, seg_acid_com,
                        timestamp_atualizacao
                    )
                    VALUES (
                        @date, @preview, 0,
                        @total_geracao_bruta_kwh, @total_acum_mes_bruta_kwh,
                        @total_geracao_liq_kwh, @total_geracao_liq_mwh, @total_pot_liq_media, @total_pot_liq_media_mw, @total_acum_mes_liq_kwh,
                        @baa901_consumo, @baa901_consumo_mwh, @baa901_pot, @baa901_pot_mw, @baa901_acum, @baa901_acum_mwh, @baa901_medidor, @baa901_medidor_mwh,
                        @baa902_consumo, @baa902_consumo_mwh, @baa902_pot, @baa902_pot_mw, @baa902_acum, @baa902_acum_mwh, @baa902_medidor, @baa902_medidor_mwh,
                        @baa903_consumo, @baa903_consumo_mwh, @baa903_pot, @baa903_pot_mw, @baa903_acum, @baa903_acum_mwh, @baa903_medidor, @baa903_medidor_mwh,
                        @baa904_consumo, @baa904_consumo_mwh, @baa904_pot, @baa904_pot_mw, @baa904_acum, @baa904_acum_mwh, @baa904_medidor, @baa904_medidor_mwh,
                        @total_consumo_kwh, @total_consumo_mwh, @total_consumo_pot, @total_consumo_pot_mw, @total_consumo_acum_mes, @total_consumo_acum_mes_mwh,
                        @bae901_consumo, @bae901_consumo_mwh, @bae901_pot, @bae901_pot_mw, @bae901_acum, @bae901_acum_mwh, @bae901_med_final, @bae901_med_inicial,
                        @feeder_final, @feeder_inicial, @feeder_consumo,
                        @feeder_acum, @total_sfoc, @total_sfoc_kg_mwh,
                        @feeder_lfo_final, @feeder_lfo_inicial,
                        @total_lfo_dif_final, @total_lfo_dif_inicial,
                        @total_hfo_consumido, @total_lfo_dif, @total_lfo_flux,
                        @lfo_transf_cald, @lfo_transf_cald_acum, @lfo_transf_inc, @lfo_cons_cald,
                        @tq1_wf, @tq1_wi, @tq1_vol, @tq1_las, @tq1_rf, @tq1_ri, @tq1_aut,
                        @tq2_wf, @tq2_wi, @tq2_vol, @tq2_las, @tq2_rf, @tq2_ri, @tq2_aut,
                        @tqi_wf, @tqi_wi, @tqi_vol, @tqi_las, @tqi_rf, @tqi_ri,
                        @tqd_wf, @tqd_wi, @tqd_vol, @tqd_las, @tqd_rf, @tqd_ri,
                        @thfo_wf, @thfo_wi, @thfo_vol, @thfo_las, @thfo_reg, @thfo_ri, @thfo_aut,
                        @lfo_wf, @lfo_wi, @lfo_vol, @lfo_las, @lfo_rf, @lfo_ri,
                        @tlfo_wf, @tlfo_wi, @tlfo_vol, @tlfo_las, @tlfo_reg, @tlfo_ri,
                        @p901f, @p901i, @p901r, @p901a,
                        @p902f, @p902i, @p902r, @p902a,
                        @p903f, @p903i, @p903r, @p903a,
                        @p904f, @p904i, @p904r, @p904a,
                        @p904lf, @p904li, @p904lr, @p904la,
                        @hfo_cam, @hfo_vol, @lfo_cam, @lfo_vol_m,
                        @lub_nf, @lub_ni, @lub_nc,
                        @lub_m1f, @lub_m1i, @lub_m2f, @lub_m2i,
                        @lub_cons_kg, @lub_sloc,
                        @corp_cons, @corp_rep, @corp_sloc, @corp_acum, @corp_rep_acum,
                        @osm_f, @osm_i, @osm_c, @osm_a,
                        @bor_f, @bor_i, @bor_c, @bor_a,
                        @ou_f, @ou_i, @ou_c, @ou_a,
                        @seg_da, @seg_as, @seg_dc, @seg_ac,
                        CURRENT_TIMESTAMP
                    )";

                _db.ExecuteCommand(sql,
                    ("@date",    d.DataOperacional.ToString("yyyy-MM-dd")),
                    ("@preview", d.IsPreview ? 1 : 0),
                    ("@total_geracao_bruta_kwh", N(d.TotalGeracaoBrutaKwh)),
                    ("@total_acum_mes_bruta_kwh", N(d.TotalAcumMesBrutaKwh)),
                    ("@total_geracao_liq_kwh",  N(d.TotalGeracaoLiqKwh)),
                    ("@total_geracao_liq_mwh",  null), // Serão preenchidas via UPDATE
                    ("@total_pot_liq_media",    N(d.TotalPotLiqMedia)),
                    ("@total_pot_liq_media_mw", null), // Serão preenchidas via UPDATE
                    ("@total_acum_mes_liq_kwh", N(d.TotalAcumMesLiqKwh)),
                    ("@baa901_consumo",  N(d.Baa901ConsumoKwh)),
                    ("@baa901_consumo_mwh", null), // Serão preenchidas via UPDATE
                    ("@baa901_pot",      N(d.Baa901PotMedia)),
                    ("@baa901_pot_mw",   null), // Serão preenchidas via UPDATE
                    ("@baa901_acum",     N(d.Baa901AcumMesKwh)),
                    ("@baa901_acum_mwh", null), // Serão preenchidas via UPDATE
                    ("@baa901_medidor",  N(d.Baa901Medidor)),
                    ("@baa901_medidor_mwh", null), // Serão preenchidas via UPDATE
                    ("@baa902_consumo",  N(d.Baa902ConsumoKwh)),
                    ("@baa902_consumo_mwh", null), // Serão preenchidas via UPDATE
                    ("@baa902_pot",      N(d.Baa902PotMedia)),
                    ("@baa902_pot_mw",   null), // Serão preenchidas via UPDATE
                    ("@baa902_acum",     N(d.Baa902AcumMesKwh)),
                    ("@baa902_acum_mwh", null), // Serão preenchidas via UPDATE
                    ("@baa902_medidor",  N(d.Baa902Medidor)),
                    ("@baa902_medidor_mwh", null), // Serão preenchidas via UPDATE
                    ("@baa903_consumo",  N(d.Baa903ConsumoKwh)),
                    ("@baa903_consumo_mwh", null), // Serão preenchidas via UPDATE
                    ("@baa903_pot",      N(d.Baa903PotMedia)),
                    ("@baa903_pot_mw",   null), // Serão preenchidas via UPDATE
                    ("@baa903_acum",     N(d.Baa903AcumMesKwh)),
                    ("@baa903_acum_mwh", null), // Serão preenchidas via UPDATE
                    ("@baa903_medidor",  N(d.Baa903Medidor)),
                    ("@baa903_medidor_mwh", null), // Serão preenchidas via UPDATE
                    ("@baa904_consumo",  N(d.Baa904ConsumoKwh)),
                    ("@baa904_consumo_mwh", null), // Serão preenchidas via UPDATE
                    ("@baa904_pot",      N(d.Baa904PotMedia)),
                    ("@baa904_pot_mw",   null), // Serão preenchidas via UPDATE
                    ("@baa904_acum",     N(d.Baa904AcumMesKwh)),
                    ("@baa904_acum_mwh", null), // Serão preenchidas via UPDATE
                    ("@baa904_medidor",  N(d.Baa904Medidor)),
                    ("@baa904_medidor_mwh", null), // Serão preenchidas via UPDATE
                    ("@total_consumo_kwh",      N(d.TotalConsumoKwh)),
                    ("@total_consumo_mwh",      null), // Serão preenchidas via UPDATE
                    ("@total_consumo_pot",      N(d.TotalConsumoPotMedia)),
                    ("@total_consumo_pot_mw",   null), // Serão preenchidas via UPDATE
                    ("@total_consumo_acum_mes",  N(d.TotalConsumoAcumMes)),
                    ("@total_consumo_acum_mes_mwh", null), // Serão preenchidas via UPDATE
                    ("@bae901_consumo",   N(d.Bae901ConsumoKwh)),
                    ("@bae901_consumo_mwh", null), // Serão preenchidas via UPDATE
                    ("@bae901_pot",       N(d.Bae901PotMedia)),
                    ("@bae901_pot_mw",    null), // Serão preenchidas via UPDATE
                    ("@bae901_acum",      N(d.Bae901AcumMes)),
                    ("@bae901_acum_mwh",  null), // Serão preenchidas via UPDATE
                    ("@bae901_med_final", N(d.Bae901MedidorFinal)),
                    ("@bae901_med_inicial", N(d.Bae901MedidorInicial)),
                    ("@feeder_final",   N(d.FeederHfoFinalKg)),
                    ("@feeder_inicial", N(d.FeederHfoInicialKg)),
                    ("@feeder_consumo", N(d.FeederHfoConsumoKg)),
                    ("@feeder_acum",    N(d.FeederHfoAcumMesKg)),
                    ("@total_sfoc",    N(d.TotalHfoSfoc)),
                    ("@total_sfoc_kg_mwh", null), // Será preenchida via UPDATE
                    ("@feeder_lfo_final", N(d.FeederLfoFinalKg)),
                    ("@feeder_lfo_inicial", N(d.FeederLfoInicialKg)),
                    ("@total_lfo_dif_final", N(d.TotalLfoDiferencaFinalKg)),
                    ("@total_lfo_dif_inicial", N(d.TotalLfoDiferencaInicialKg)),
                    ("@total_hfo_consumido", N(d.TotalHfoConsumido)),
                    ("@total_lfo_dif",   N(d.TotalLfoDiferenca)),
                    ("@total_lfo_flux",  N(d.TotalLfoFluxometro)),
                    ("@lfo_transf_cald", N(d.LfoTransferidoCaldeiraKg)),
                    ("@lfo_transf_cald_acum", N(d.LfoTransferidoCaldeiraAcumMesKg)),
                    ("@lfo_transf_inc", N(d.LfoTransferidoIncendioKg)),
                    ("@lfo_cons_cald", N(d.LfoConsumidoCaldeiraKg)),
                    ("@tq1_wf",  N(d.HfoTq1WoisFinal)),  ("@tq1_wi",  N(d.HfoTq1WoisInicial)),
                    ("@tq1_vol", N(d.HfoTq1Vol)),         ("@tq1_las", N(d.HfoTq1Lastro)),
                    ("@tq1_rf",  N(d.HfoTq1ReguaFinal)), ("@tq1_ri",  N(d.HfoTq1ReguaInicial)),
                    ("@tq1_aut", N(d.HfoTq1Autonomia)),
                    ("@tq2_wf",  N(d.HfoTq2WoisFinal)),  ("@tq2_wi",  N(d.HfoTq2WoisInicial)),
                    ("@tq2_vol", N(d.HfoTq2Vol)),         ("@tq2_las", N(d.HfoTq2Lastro)),
                    ("@tq2_rf",  N(d.HfoTq2ReguaFinal)), ("@tq2_ri",  N(d.HfoTq2ReguaInicial)),
                    ("@tq2_aut", N(d.HfoTq2Autonomia)),
                    ("@tqi_wf",  N(d.HfoTqIntWoisFinal)), ("@tqi_wi",  N(d.HfoTqIntWoisInicial)),
                    ("@tqi_vol", N(d.HfoTqIntVol)),        ("@tqi_las", N(d.HfoTqIntLastro)),
                    ("@tqi_rf",  N(d.HfoTqIntReguaFinal)),("@tqi_ri",  N(d.HfoTqIntReguaInicial)),
                    ("@tqd_wf",  N(d.HfoTqDiaWoisFinal)), ("@tqd_wi",  N(d.HfoTqDiaWoisInicial)),
                    ("@tqd_vol", N(d.HfoTqDiaVol)),        ("@tqd_las", N(d.HfoTqDiaLastro)),
                    ("@tqd_rf",  N(d.HfoTqDiaReguaFinal)),("@tqd_ri",  N(d.HfoTqDiaReguaInicial)),
                    ("@thfo_wf",  N(d.TotalHfoWoisFinal)),  ("@thfo_wi",  N(d.TotalHfoWoisInicial)),
                    ("@thfo_vol", N(d.TotalHfoVol)),         ("@thfo_las", N(d.TotalHfoLastro)),
                    ("@thfo_reg", N(d.TotalHfoRegua)),       ("@thfo_ri",  N(d.TotalHfoReguaInicial)),
                    ("@thfo_aut", N(d.TotalHfoAutonomia)),
                    ("@lfo_wf",  N(d.LfoTqWoisFinal)),  ("@lfo_wi",  N(d.LfoTqWoisInicial)),
                    ("@lfo_vol", N(d.LfoTqVol)),          ("@lfo_las", N(d.LfoTqLastro)),
                    ("@lfo_rf",  N(d.LfoTqReguaFinal)), ("@lfo_ri",  N(d.LfoTqReguaInicial)),
                    ("@tlfo_wf",  N(d.TotalLfoWoisFinal)),  ("@tlfo_wi",  N(d.TotalLfoWoisInicial)),
                    ("@tlfo_vol", N(d.TotalLfoVol)),         ("@tlfo_las", N(d.TotalLfoLastro)),
                    ("@tlfo_reg", N(d.TotalLfoRegua)),       ("@tlfo_ri",  N(d.TotalLfoReguaInicial)),
                    ("@p901f", N(d.Paa901Final)),  ("@p901i", N(d.Paa901Inicial)),
                    ("@p901r", N(d.Paa901Rec)),   ("@p901a", N(d.Paa901Acum)),
                    ("@p902f", N(d.Paa902Final)),  ("@p902i", N(d.Paa902Inicial)),
                    ("@p902r", N(d.Paa902Rec)),   ("@p902a", N(d.Paa902Acum)),
                    ("@p903f", N(d.Paa903Final)),  ("@p903i", N(d.Paa903Inicial)),
                    ("@p903r", N(d.Paa903Rec)),   ("@p903a", N(d.Paa903Acum)),
                    ("@p904f", N(d.Paa904Final)),  ("@p904i", N(d.Paa904Inicial)),
                    ("@p904r", N(d.Paa904Rec)),   ("@p904a", N(d.Paa904Acum)),
                    ("@p904lf", N(d.Paa904LfoFinal)),  ("@p904li", N(d.Paa904LfoInicial)),
                    ("@p904lr", N(d.Paa904LfoRec)),    ("@p904la", N(d.Paa904LfoAcum)),
                    ("@hfo_cam", N(d.HfoCaminhoesQtd)),  ("@hfo_vol", N(d.HfoVolumeMassico)),
                    ("@lfo_cam", N(d.LfoCaminhoesQtd)),  ("@lfo_vol_m", N(d.LfoVolumeMassico)),
                    ("@lub_nf", N(d.LubNovoFinal)),  ("@lub_ni", N(d.LubNovoInicial)),
                    ("@lub_nc", N(d.LubNovoConsumo)),
                    ("@lub_m1f", N(d.LubManut1Final)),  ("@lub_m1i", N(d.LubManut1Inicial)),
                    ("@lub_m2f", N(d.LubManut2Final)),  ("@lub_m2i", N(d.LubManut2Inicial)),
                    ("@lub_cons_kg", N(d.TotalLubConsumidoKg)),
                    ("@lub_sloc",    N(d.TotalLubSloc)),
                    ("@corp_cons",     N(d.CorpLubConsumoDia)),
                    ("@corp_rep",      N(d.CorpLubReposicaoNovo)),
                    ("@corp_sloc",     N(d.CorpLubSloc)),
                    ("@corp_acum",     N(d.CorpLubConsumoAcum)),
                    ("@corp_rep_acum", N(d.CorpLubReposicaoAcum)),
                    ("@osm_f", N(d.OsmoseFinal)),   ("@osm_i", N(d.OsmoseInicial)),
                    ("@osm_c", N(d.OsmoseConsumo)), ("@osm_a", N(d.OsmoseAcumMes)),
                    ("@bor_f", N(d.BorraFinal)),    ("@bor_i", N(d.BorraInicial)),
                    ("@bor_c", N(d.BorraConsumo)),  ("@bor_a", N(d.BorraAcumMes)),
                    ("@ou_f",  N(d.OleoUsadoFinal)),    ("@ou_i",  N(d.OleoUsadoInicial)),
                    ("@ou_c",  N(d.OleoUsadoConsumo)),  ("@ou_a",  N(d.OleoUsadoAcumMes)),
                    ("@seg_da", d.SegDiasAmb   ?? (object)DBNull.Value),
                    ("@seg_as", d.SegAcidSem   ?? (object)DBNull.Value),
                    ("@seg_dc", d.SegDiasCom   ?? (object)DBNull.Value),
                    ("@seg_ac", d.SegAcidCom   ?? (object)DBNull.Value)
                );

                // Atualizar valores MWh usando fórmula SQL (KWh / 1000)
                var updateSql = @"
                    UPDATE rdo_snapshot_geral SET
                        total_geracao_liq_mwh = ROUND(total_geracao_liq_kwh / 1000.0, 3),
                        total_pot_liq_media_mw = ROUND(total_pot_liq_media / 1000.0, 3),
                        baa901_consumo_mwh = ROUND(baa901_consumo_kwh / 1000.0, 3),
                        baa901_pot_media_mw = ROUND(baa901_pot_media / 1000.0, 3),
                        baa901_acum_mes_mwh = ROUND(baa901_acum_mes_kwh / 1000.0, 3),
                        baa901_medidor_mwh = ROUND(baa901_medidor / 1000.0, 3),
                        baa902_consumo_mwh = ROUND(baa902_consumo_kwh / 1000.0, 3),
                        baa902_pot_media_mw = ROUND(baa902_pot_media / 1000.0, 3),
                        baa902_acum_mes_mwh = ROUND(baa902_acum_mes_kwh / 1000.0, 3),
                        baa902_medidor_mwh = ROUND(baa902_medidor / 1000.0, 3),
                        baa903_consumo_mwh = ROUND(baa903_consumo_kwh / 1000.0, 3),
                        baa903_pot_media_mw = ROUND(baa903_pot_media / 1000.0, 3),
                        baa903_acum_mes_mwh = ROUND(baa903_acum_mes_kwh / 1000.0, 3),
                        baa903_medidor_mwh = ROUND(baa903_medidor / 1000.0, 3),
                        baa904_consumo_mwh = ROUND(baa904_consumo_kwh / 1000.0, 3),
                        baa904_pot_media_mw = ROUND(baa904_pot_media / 1000.0, 3),
                        baa904_acum_mes_mwh = ROUND(baa904_acum_mes_kwh / 1000.0, 3),
                        baa904_medidor_mwh = ROUND(baa904_medidor / 1000.0, 3),
                        total_consumo_mwh = ROUND(total_consumo_kwh / 1000.0, 3),
                        total_consumo_pot_media_mw = ROUND(total_consumo_pot_media / 1000.0, 3),
                        total_consumo_acum_mes_mwh = ROUND(total_consumo_acum_mes / 1000.0, 3),
                        bae901_consumo_mwh = ROUND(bae901_consumo_kwh / 1000.0, 3),
                        bae901_pot_media_mw = ROUND(bae901_pot_media / 1000.0, 3),
                        bae901_acum_mes_mwh = ROUND(bae901_acum_mes / 1000.0, 3),
                        total_hfo_sfoc_kg_mwh = ROUND(total_hfo_sfoc, 3)
                    WHERE data_operacional = @dateForUpdate AND is_preview = @previewForUpdate";

                _db.ExecuteCommand(updateSql,
                    ("@dateForUpdate", d.DataOperacional.ToString("yyyy-MM-dd")),
                    ("@previewForUpdate", d.IsPreview ? 1 : 0)
                );
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoSnapshotRepository] UpsertGeral error: {ex.Message}");

                if (TryAddMissingSnapshotColumn(ex.Message))
                {
                    System.Diagnostics.Debug.WriteLine("[RdoSnapshotRepository] Coluna ausente criada automaticamente. Repetindo UpsertGeral...");
                    UpsertGeral(d);
                    return;
                }

                throw;
            }
        }

        private bool TryAddMissingSnapshotColumn(string? errorMessage)
        {
            if (string.IsNullOrWhiteSpace(errorMessage))
                return false;

            var match = System.Text.RegularExpressions.Regex.Match(
                errorMessage,
                @"no\s+column\s+named\s+([A-Za-z0-9_]+)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);

            if (!match.Success)
                return false;

            var column = match.Groups[1].Value;
            if (string.IsNullOrWhiteSpace(column))
                return false;

            try
            {
                _db.ExecuteCommand($"ALTER TABLE rdo_snapshot_geral ADD COLUMN {column} DECIMAL");
                return true;
            }
            catch (Exception addEx)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoSnapshotRepository] Falha ao adicionar coluna '{column}': {addEx.Message}");
                return false;
            }
        }

        /// <summary>Insere ou substitui status de uma UG.</summary>
        public void UpsertStatusUg(DateTime date, bool isPreview, RdoSnapshotStatusUgDto s)
        {
            try
            {
                _db.ExecuteCommand(@"
                    INSERT OR REPLACE INTO rdo_snapshot_status_ug
                    (data_operacional, ug_numero, is_preview, status_cor, status_texto, motivo, previsao_retorno, timestamp_atualizacao)
                    VALUES (@date, @ug, @preview, @cor, @texto, @motivo, @prev, CURRENT_TIMESTAMP)",
                    ("@date",    date.Date.ToString("yyyy-MM-dd")),
                    ("@ug",      s.UgNumero),
                    ("@preview", isPreview ? 1 : 0),
                    ("@cor",     s.StatusCor ?? "Gray"),
                    ("@texto",   s.StatusTexto ?? ""),
                    ("@motivo",  s.Motivo ?? ""),
                    ("@prev",    s.PrevisaoRetorno ?? "")
                );
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoSnapshotRepository] UpsertStatusUg UG{s.UgNumero} error: {ex.Message}");
            }
        }

        /// <summary>Insere ou substitui dados de um separador.</summary>
        public void UpsertSeparador(DateTime date, bool isPreview, RdoSnapshotSeparadorDto s)
        {
            try
            {
                _db.ExecuteCommand(@"
                    INSERT OR REPLACE INTO rdo_snapshot_separadores
                    (data_operacional, sep_numero, is_preview, horimetro, horas_dia, horas_mes, timestamp_atualizacao)
                    VALUES (@date, @sep, @preview, @hor, @dia, @mes, CURRENT_TIMESTAMP)",
                    ("@date",    date.Date.ToString("yyyy-MM-dd")),
                    ("@sep",     s.SepNumero),
                    ("@preview", isPreview ? 1 : 0),
                    ("@hor",     N(s.Horimetro)),
                    ("@dia",     N(s.HorasDia)),
                    ("@mes",     N(s.HorasMes))
                );
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RdoSnapshotRepository] UpsertSeparador SEP-{s.SepNumero:D2} error: {ex.Message}");
            }
        }

        // ─────────────────────────────────────────────────────────────
        // HELPERS
        // ─────────────────────────────────────────────────────────────

        private static object N(decimal? v) => v.HasValue
            ? (object)Convert.ToDouble(v.Value)
            : DBNull.Value;

        private bool TableExists(string name)
        {
            try
            {
                var r = _db.ExecuteScalar(
                    "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=@n",
                    ("@n", name));
                return Convert.ToInt32(r ?? 0) > 0;
            }
            catch { return false; }
        }

        private static int SafeInt(DataRow r, string col)
        {
            if (r.Table.Columns.Contains(col) && r[col] != DBNull.Value)
                return int.TryParse(r[col].ToString(), out var v) ? v : 0;
            return 0;
        }

        private static decimal? SafeDec(DataRow r, string col)
        {
            if (!r.Table.Columns.Contains(col) || r[col] == DBNull.Value)
                return null;

            try
            {
                var value = r[col];

                // Avoid string round-trip for numeric values to prevent culture-based scale inflation.
                return value switch
                {
                    decimal d => d,
                    double d => Convert.ToDecimal(d),
                    float f => Convert.ToDecimal(f),
                    long l => l,
                    int i => i,
                    short s => s,
                    byte b => b,
                    string str => ParseFlexibleDecimal(str),
                    _ => ParseFlexibleDecimal(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty)
                };
            }
            catch
            {
                return null;
            }
        }

        private static decimal? ParseFlexibleDecimal(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return null;

            var text = input.Trim();
            int comma = text.LastIndexOf(',');
            int dot = text.LastIndexOf('.');

            if (comma >= 0 && dot >= 0)
            {
                if (comma > dot)
                {
                    text = text.Replace(".", string.Empty).Replace(",", ".");
                }
                else
                {
                    text = text.Replace(",", string.Empty);
                }
            }
            else if (comma >= 0)
            {
                text = text.Replace(",", ".");
            }

            if (decimal.TryParse(text, System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture, out var normalized))
                return normalized;

            if (decimal.TryParse(input, System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), out var ptBr))
                return ptBr;

            if (decimal.TryParse(input, System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out var inv))
                return inv;

            return null;
        }

        private static RdoSnapshotGeralDto MapGeralRow(DataRow r)
        {
            return new RdoSnapshotGeralDto
            {
                DataOperacional    = DateTime.Parse(r["data_operacional"].ToString()!),
                IsPreview          = Convert.ToInt32(r["is_preview"] ?? 0) != 0,
                TotalGeracaoBrutaKwh = SafeDec(r, "total_geracao_bruta_kwh"),
                TotalAcumMesBrutaKwh = SafeDec(r, "total_acum_mes_bruta_kwh"),
                TotalGeracaoLiqKwh = SafeDec(r, "total_geracao_liq_kwh"),
                TotalGeracaoLiqMwh = SafeDec(r, "total_geracao_liq_mwh"),
                TotalPotLiqMedia   = SafeDec(r, "total_pot_liq_media"),
                TotalPotLiqMediaMw = SafeDec(r, "total_pot_liq_media_mw"),
                TotalAcumMesLiqKwh = SafeDec(r, "total_acum_mes_liq_kwh"),
                Baa901ConsumoKwh   = SafeDec(r, "baa901_consumo_kwh"),
                Baa901ConsumoMwh   = SafeDec(r, "baa901_consumo_mwh"),
                Baa901PotMedia     = SafeDec(r, "baa901_pot_media"),
                Baa901PotMediaMw   = SafeDec(r, "baa901_pot_media_mw"),
                Baa901AcumMesKwh   = SafeDec(r, "baa901_acum_mes_kwh"),
                Baa901AcumMesMwh   = SafeDec(r, "baa901_acum_mes_mwh"),
                Baa901Medidor      = SafeDec(r, "baa901_medidor"),
                Baa901MedidorMwh   = SafeDec(r, "baa901_medidor_mwh"),
                Baa902ConsumoKwh   = SafeDec(r, "baa902_consumo_kwh"),
                Baa902ConsumoMwh   = SafeDec(r, "baa902_consumo_mwh"),
                Baa902PotMedia     = SafeDec(r, "baa902_pot_media"),
                Baa902PotMediaMw   = SafeDec(r, "baa902_pot_media_mw"),
                Baa902AcumMesKwh   = SafeDec(r, "baa902_acum_mes_kwh"),
                Baa902AcumMesMwh   = SafeDec(r, "baa902_acum_mes_mwh"),
                Baa902Medidor      = SafeDec(r, "baa902_medidor"),
                Baa902MedidorMwh   = SafeDec(r, "baa902_medidor_mwh"),
                Baa903ConsumoKwh   = SafeDec(r, "baa903_consumo_kwh"),
                Baa903ConsumoMwh   = SafeDec(r, "baa903_consumo_mwh"),
                Baa903PotMedia     = SafeDec(r, "baa903_pot_media"),
                Baa903PotMediaMw   = SafeDec(r, "baa903_pot_media_mw"),
                Baa903AcumMesKwh   = SafeDec(r, "baa903_acum_mes_kwh"),
                Baa903AcumMesMwh   = SafeDec(r, "baa903_acum_mes_mwh"),
                Baa903Medidor      = SafeDec(r, "baa903_medidor"),
                Baa903MedidorMwh   = SafeDec(r, "baa903_medidor_mwh"),
                Baa904ConsumoKwh   = SafeDec(r, "baa904_consumo_kwh"),
                Baa904ConsumoMwh   = SafeDec(r, "baa904_consumo_mwh"),
                Baa904PotMedia     = SafeDec(r, "baa904_pot_media"),
                Baa904PotMediaMw   = SafeDec(r, "baa904_pot_media_mw"),
                Baa904AcumMesKwh   = SafeDec(r, "baa904_acum_mes_kwh"),
                Baa904AcumMesMwh   = SafeDec(r, "baa904_acum_mes_mwh"),
                Baa904Medidor      = SafeDec(r, "baa904_medidor"),
                Baa904MedidorMwh   = SafeDec(r, "baa904_medidor_mwh"),
                TotalConsumoKwh    = SafeDec(r, "total_consumo_kwh"),
                TotalConsumoMwh    = SafeDec(r, "total_consumo_mwh"),
                TotalConsumoPotMedia = SafeDec(r, "total_consumo_pot_media"),
                TotalConsumoPotMediaMw = SafeDec(r, "total_consumo_pot_media_mw"),
                TotalConsumoAcumMes= SafeDec(r, "total_consumo_acum_mes"),
                TotalConsumoAcumMesMwh = SafeDec(r, "total_consumo_acum_mes_mwh"),
                Bae901ConsumoKwh   = SafeDec(r, "bae901_consumo_kwh"),
                Bae901ConsumoMwh   = SafeDec(r, "bae901_consumo_mwh"),
                Bae901PotMedia     = SafeDec(r, "bae901_pot_media"),
                Bae901PotMediaMw   = SafeDec(r, "bae901_pot_media_mw"),
                Bae901AcumMes      = SafeDec(r, "bae901_acum_mes"),
                Bae901AcumMesMwh   = SafeDec(r, "bae901_acum_mes_mwh"),
                Bae901MedidorFinal = SafeDec(r, "bae901_medidor_final"),
                Bae901MedidorInicial = SafeDec(r, "bae901_medidor_inicial"),
                FeederHfoFinalKg   = SafeDec(r, "feeder_hfo_final_kg"),
                FeederHfoInicialKg = SafeDec(r, "feeder_hfo_inicial_kg"),
                FeederHfoConsumoKg = SafeDec(r, "feeder_hfo_consumo_kg"),
                FeederHfoAcumMesKg = SafeDec(r, "feeder_hfo_acum_mes_kg"),
                TotalHfoSfoc      = SafeDec(r, "total_hfo_sfoc"),
                TotalHfoSfocKgMwh = SafeDec(r, "total_hfo_sfoc_kg_mwh"),
                FeederLfoFinalKg   = SafeDec(r, "feeder_lfo_final_kg"),
                FeederLfoInicialKg = SafeDec(r, "feeder_lfo_inicial_kg"),
                TotalLfoDiferencaFinalKg = SafeDec(r, "total_lfo_diferenca_final_kg"),
                TotalLfoDiferencaInicialKg = SafeDec(r, "total_lfo_diferenca_inicial_kg"),
                TotalHfoConsumido  = SafeDec(r, "total_hfo_consumido"),
                TotalLfoDiferenca  = SafeDec(r, "total_lfo_diferenca"),
                TotalLfoFluxometro = SafeDec(r, "total_lfo_fluxometro"),
                LfoTransferidoCaldeiraKg = SafeDec(r, "lfo_transferido_caldeira_kg"),
                LfoTransferidoCaldeiraAcumMesKg = SafeDec(r, "lfo_transferido_caldeira_acum_mes_kg"),
                LfoTransferidoIncendioKg = SafeDec(r, "lfo_transferido_incendio_kg"),
                LfoConsumidoCaldeiraKg = SafeDec(r, "lfo_consumido_caldeira_kg"),
                HfoTq1WoisFinal    = SafeDec(r, "hfo_tq1_wois_final"),
                HfoTq1WoisInicial  = SafeDec(r, "hfo_tq1_wois_inicial"),
                HfoTq1Vol          = SafeDec(r, "hfo_tq1_vol"),
                HfoTq1Lastro       = SafeDec(r, "hfo_tq1_lastro"),
                HfoTq1ReguaFinal   = SafeDec(r, "hfo_tq1_regua_final"),
                HfoTq1ReguaInicial = SafeDec(r, "hfo_tq1_regua_inicial"),
                HfoTq1Autonomia    = SafeDec(r, "hfo_tq1_autonomia"),
                HfoTq2WoisFinal    = SafeDec(r, "hfo_tq2_wois_final"),
                HfoTq2WoisInicial  = SafeDec(r, "hfo_tq2_wois_inicial"),
                HfoTq2Vol          = SafeDec(r, "hfo_tq2_vol"),
                HfoTq2Lastro       = SafeDec(r, "hfo_tq2_lastro"),
                HfoTq2ReguaFinal   = SafeDec(r, "hfo_tq2_regua_final"),
                HfoTq2ReguaInicial = SafeDec(r, "hfo_tq2_regua_inicial"),
                HfoTq2Autonomia    = SafeDec(r, "hfo_tq2_autonomia"),
                HfoTqIntWoisFinal  = SafeDec(r, "hfo_tq_int_wois_final"),
                HfoTqIntWoisInicial= SafeDec(r, "hfo_tq_int_wois_inicial"),
                HfoTqIntVol        = SafeDec(r, "hfo_tq_int_vol"),
                HfoTqIntLastro     = SafeDec(r, "hfo_tq_int_lastro"),
                HfoTqIntReguaFinal = SafeDec(r, "hfo_tq_int_regua_final"),
                HfoTqIntReguaInicial=SafeDec(r, "hfo_tq_int_regua_inicial"),
                HfoTqDiaWoisFinal  = SafeDec(r, "hfo_tq_dia_wois_final"),
                HfoTqDiaWoisInicial= SafeDec(r, "hfo_tq_dia_wois_inicial"),
                HfoTqDiaVol        = SafeDec(r, "hfo_tq_dia_vol"),
                HfoTqDiaLastro     = SafeDec(r, "hfo_tq_dia_lastro"),
                HfoTqDiaReguaFinal = SafeDec(r, "hfo_tq_dia_regua_final"),
                HfoTqDiaReguaInicial=SafeDec(r, "hfo_tq_dia_regua_inicial"),
                TotalHfoWoisFinal  = SafeDec(r, "total_hfo_wois_final"),
                TotalHfoWoisInicial= SafeDec(r, "total_hfo_wois_inicial"),
                TotalHfoVol        = SafeDec(r, "total_hfo_vol"),
                TotalHfoLastro     = SafeDec(r, "total_hfo_lastro"),
                TotalHfoRegua      = SafeDec(r, "total_hfo_regua"),
                TotalHfoReguaInicial=SafeDec(r, "total_hfo_regua_inicial"),
                TotalHfoAutonomia  = SafeDec(r, "total_hfo_autonomia"),
                LfoTqWoisFinal     = SafeDec(r, "lfo_tq_wois_final"),
                LfoTqWoisInicial   = SafeDec(r, "lfo_tq_wois_inicial"),
                LfoTqVol           = SafeDec(r, "lfo_tq_vol"),
                LfoTqLastro        = SafeDec(r, "lfo_tq_lastro"),
                LfoTqReguaFinal    = SafeDec(r, "lfo_tq_regua_final"),
                LfoTqReguaInicial  = SafeDec(r, "lfo_tq_regua_inicial"),
                TotalLfoWoisFinal  = SafeDec(r, "total_lfo_wois_final"),
                TotalLfoWoisInicial= SafeDec(r, "total_lfo_wois_inicial"),
                TotalLfoVol        = SafeDec(r, "total_lfo_vol"),
                TotalLfoLastro     = SafeDec(r, "total_lfo_lastro"),
                TotalLfoRegua      = SafeDec(r, "total_lfo_regua"),
                TotalLfoReguaInicial=SafeDec(r,"total_lfo_regua_inicial"),
                Paa901Final        = SafeDec(r, "paa_901_final"),
                Paa901Inicial      = SafeDec(r, "paa_901_inicial"),
                Paa901Rec          = SafeDec(r, "paa_901_rec"),
                Paa901Acum         = SafeDec(r, "paa_901_acum"),
                Paa902Final        = SafeDec(r, "paa_902_final"),
                Paa902Inicial      = SafeDec(r, "paa_902_inicial"),
                Paa902Rec          = SafeDec(r, "paa_902_rec"),
                Paa902Acum         = SafeDec(r, "paa_902_acum"),
                Paa903Final        = SafeDec(r, "paa_903_final"),
                Paa903Inicial      = SafeDec(r, "paa_903_inicial"),
                Paa903Rec          = SafeDec(r, "paa_903_rec"),
                Paa903Acum         = SafeDec(r, "paa_903_acum"),
                Paa904Final        = SafeDec(r, "paa_904_final"),
                Paa904Inicial      = SafeDec(r, "paa_904_inicial"),
                Paa904Rec          = SafeDec(r, "paa_904_rec"),
                Paa904Acum         = SafeDec(r, "paa_904_acum"),
                Paa904LfoFinal     = SafeDec(r, "paa_904_lfo_final"),
                Paa904LfoInicial   = SafeDec(r, "paa_904_lfo_inicial"),
                Paa904LfoRec       = SafeDec(r, "paa_904_lfo_rec"),
                Paa904LfoAcum      = SafeDec(r, "paa_904_lfo_acum"),
                HfoCaminhoesQtd    = SafeDec(r, "hfo_caminhoes_qtd"),
                HfoVolumeMassico   = SafeDec(r, "hfo_volume_massico"),
                LfoCaminhoesQtd    = SafeDec(r, "lfo_caminhoes_qtd"),
                LfoVolumeMassico   = SafeDec(r, "lfo_volume_massico"),
                LubNovoFinal       = SafeDec(r, "lub_novo_final"),
                LubNovoInicial     = SafeDec(r, "lub_novo_inicial"),
                LubNovoConsumo     = SafeDec(r, "lub_novo_consumo"),
                LubManut1Final     = SafeDec(r, "lub_manut1_final"),
                LubManut1Inicial   = SafeDec(r, "lub_manut1_inicial"),
                LubManut2Final     = SafeDec(r, "lub_manut2_final"),
                LubManut2Inicial   = SafeDec(r, "lub_manut2_inicial"),
                TotalLubConsumidoKg= SafeDec(r, "total_lub_consumido_kg"),
                TotalLubSloc       = SafeDec(r, "total_lub_sloc"),
                CorpLubConsumoDia  = SafeDec(r, "corp_lub_consumo_dia"),
                CorpLubReposicaoNovo=SafeDec(r, "corp_lub_reposicao_novo"),
                CorpLubSloc        = SafeDec(r, "corp_lub_sloc"),
                CorpLubConsumoAcum = SafeDec(r, "corp_lub_consumo_acum"),
                CorpLubReposicaoAcum=SafeDec(r,"corp_lub_reposicao_acum"),
                OsmoseFinal        = SafeDec(r, "osmose_final"),
                OsmoseInicial      = SafeDec(r, "osmose_inicial"),
                OsmoseConsumo      = SafeDec(r, "osmose_consumo"),
                OsmoseAcumMes      = SafeDec(r, "osmose_acum_mes"),
                BorraFinal         = SafeDec(r, "borra_final"),
                BorraInicial       = SafeDec(r, "borra_inicial"),
                BorraConsumo       = SafeDec(r, "borra_consumo"),
                BorraAcumMes       = SafeDec(r, "borra_acum_mes"),
                OleoUsadoFinal     = SafeDec(r, "oleo_usado_final"),
                OleoUsadoInicial   = SafeDec(r, "oleo_usado_inicial"),
                OleoUsadoConsumo   = SafeDec(r, "oleo_usado_consumo"),
                OleoUsadoAcumMes   = SafeDec(r, "oleo_usado_acum_mes"),
                SegDiasAmb         = r.Table.Columns.Contains("seg_dias_amb") && r["seg_dias_amb"] != DBNull.Value ? (int?)Convert.ToInt32(r["seg_dias_amb"]) : null,
                SegAcidSem         = r.Table.Columns.Contains("seg_acid_sem") && r["seg_acid_sem"] != DBNull.Value ? (int?)Convert.ToInt32(r["seg_acid_sem"]) : null,
                SegDiasCom         = r.Table.Columns.Contains("seg_dias_com") && r["seg_dias_com"] != DBNull.Value ? (int?)Convert.ToInt32(r["seg_dias_com"]) : null,
                SegAcidCom         = r.Table.Columns.Contains("seg_acid_com") && r["seg_acid_com"] != DBNull.Value ? (int?)Convert.ToInt32(r["seg_acid_com"]) : null,
            };
        }
    }

    // ================================================================
    // DTOs
    // ================================================================

    public class RdoSnapshotGeralDto
    {
        public DateTime DataOperacional { get; set; }
        public bool IsPreview { get; set; }

        // Energia Líquida
        public decimal? TotalGeracaoLiqKwh { get; set; }
        public decimal? TotalGeracaoLiqMwh { get; set; }
        public decimal? TotalPotLiqMedia { get; set; }
        public decimal? TotalPotLiqMediaMw { get; set; }
        public decimal? TotalAcumMesLiqKwh { get; set; }
        
        // Energia Bruta (faltava!)
        public decimal? TotalGeracaoBrutaKwh { get; set; }
        public decimal? TotalAcumMesBrutaKwh { get; set; }

        // BAA/BAE - Armazenamento Dual (KWh e MWh)
        public decimal? Baa901ConsumoKwh { get; set; }
        public decimal? Baa901ConsumoMwh { get; set; }
        public decimal? Baa901PotMedia { get; set; }
        public decimal? Baa901PotMediaMw { get; set; }
        public decimal? Baa901AcumMesKwh { get; set; }
        public decimal? Baa901AcumMesMwh { get; set; }
        public decimal? Baa901Medidor { get; set; }
        public decimal? Baa901MedidorMwh { get; set; }
        
        public decimal? Baa902ConsumoKwh { get; set; }
        public decimal? Baa902ConsumoMwh { get; set; }
        public decimal? Baa902PotMedia { get; set; }
        public decimal? Baa902PotMediaMw { get; set; }
        public decimal? Baa902AcumMesKwh { get; set; }
        public decimal? Baa902AcumMesMwh { get; set; }
        public decimal? Baa902Medidor { get; set; }
        public decimal? Baa902MedidorMwh { get; set; }
        
        public decimal? Baa903ConsumoKwh { get; set; }
        public decimal? Baa903ConsumoMwh { get; set; }
        public decimal? Baa903PotMedia { get; set; }
        public decimal? Baa903PotMediaMw { get; set; }
        public decimal? Baa903AcumMesKwh { get; set; }
        public decimal? Baa903AcumMesMwh { get; set; }
        public decimal? Baa903Medidor { get; set; }
        public decimal? Baa903MedidorMwh { get; set; }
        
        public decimal? Baa904ConsumoKwh { get; set; }
        public decimal? Baa904ConsumoMwh { get; set; }
        public decimal? Baa904PotMedia { get; set; }
        public decimal? Baa904PotMediaMw { get; set; }
        public decimal? Baa904AcumMesKwh { get; set; }
        public decimal? Baa904AcumMesMwh { get; set; }
        public decimal? Baa904Medidor { get; set; }
        public decimal? Baa904MedidorMwh { get; set; }
        
        public decimal? TotalConsumoKwh { get; set; }
        public decimal? TotalConsumoMwh { get; set; }
        public decimal? TotalConsumoPotMedia { get; set; }
        public decimal? TotalConsumoPotMediaMw { get; set; }
        public decimal? TotalConsumoAcumMes { get; set; }
        public decimal? TotalConsumoAcumMesMwh { get; set; }
        
        public decimal? Bae901ConsumoKwh { get; set; }
        public decimal? Bae901ConsumoMwh { get; set; }
        public decimal? Bae901PotMedia { get; set; }
        public decimal? Bae901PotMediaMw { get; set; }
        public decimal? Bae901AcumMes { get; set; }
        public decimal? Bae901AcumMesMwh { get; set; }
        public decimal? Bae901MedidorFinal { get; set; }
        public decimal? Bae901MedidorInicial { get; set; }

        // Feeder HFO
        public decimal? FeederHfoFinalKg { get; set; }
        public decimal? FeederHfoInicialKg { get; set; }
        public decimal? FeederHfoConsumoKg { get; set; }
        public decimal? FeederHfoAcumMesKg { get; set; }
        public decimal? TotalHfoSfoc { get; set; }
        public decimal? TotalHfoSfocKgMwh { get; set; }
        public decimal? FeederLfoFinalKg { get; set; }
        public decimal? FeederLfoInicialKg { get; set; }
        public decimal? TotalLfoDiferencaFinalKg { get; set; }
        public decimal? TotalLfoDiferencaInicialKg { get; set; }
        public decimal? TotalHfoConsumido { get; set; }
        public decimal? TotalLfoDiferenca { get; set; }
        public decimal? TotalLfoFluxometro { get; set; }
        public decimal? LfoTransferidoCaldeiraKg { get; set; }
        public decimal? LfoTransferidoCaldeiraAcumMesKg { get; set; }
        public decimal? LfoTransferidoIncendioKg { get; set; }
        public decimal? LfoConsumidoCaldeiraKg { get; set; }

        // Tanques HFO
        public decimal? HfoTq1WoisFinal { get; set; }
        public decimal? HfoTq1WoisInicial { get; set; }
        public decimal? HfoTq1Vol { get; set; }
        public decimal? HfoTq1Lastro { get; set; }
        public decimal? HfoTq1ReguaFinal { get; set; }
        public decimal? HfoTq1ReguaInicial { get; set; }
        public decimal? HfoTq1Autonomia { get; set; }
        public decimal? HfoTq2WoisFinal { get; set; }
        public decimal? HfoTq2WoisInicial { get; set; }
        public decimal? HfoTq2Vol { get; set; }
        public decimal? HfoTq2Lastro { get; set; }
        public decimal? HfoTq2ReguaFinal { get; set; }
        public decimal? HfoTq2ReguaInicial { get; set; }
        public decimal? HfoTq2Autonomia { get; set; }
        public decimal? HfoTqIntWoisFinal { get; set; }
        public decimal? HfoTqIntWoisInicial { get; set; }
        public decimal? HfoTqIntVol { get; set; }
        public decimal? HfoTqIntLastro { get; set; }
        public decimal? HfoTqIntReguaFinal { get; set; }
        public decimal? HfoTqIntReguaInicial { get; set; }
        public decimal? HfoTqDiaWoisFinal { get; set; }
        public decimal? HfoTqDiaWoisInicial { get; set; }
        public decimal? HfoTqDiaVol { get; set; }
        public decimal? HfoTqDiaLastro { get; set; }
        public decimal? HfoTqDiaReguaFinal { get; set; }
        public decimal? HfoTqDiaReguaInicial { get; set; }
        public decimal? TotalHfoWoisFinal { get; set; }
        public decimal? TotalHfoWoisInicial { get; set; }
        public decimal? TotalHfoVol { get; set; }
        public decimal? TotalHfoLastro { get; set; }
        public decimal? TotalHfoRegua { get; set; }
        public decimal? TotalHfoReguaInicial { get; set; }
        public decimal? TotalHfoAutonomia { get; set; }

        // Tanque LFO
        public decimal? LfoTqWoisFinal { get; set; }
        public decimal? LfoTqWoisInicial { get; set; }
        public decimal? LfoTqVol { get; set; }
        public decimal? LfoTqLastro { get; set; }
        public decimal? LfoTqReguaFinal { get; set; }
        public decimal? LfoTqReguaInicial { get; set; }
        public decimal? TotalLfoWoisFinal { get; set; }
        public decimal? TotalLfoWoisInicial { get; set; }
        public decimal? TotalLfoVol { get; set; }
        public decimal? TotalLfoLastro { get; set; }
        public decimal? TotalLfoRegua { get; set; }
        public decimal? TotalLfoReguaInicial { get; set; }

        // PAA
        public decimal? Paa901Final { get; set; }
        public decimal? Paa901Inicial { get; set; }
        public decimal? Paa901Rec { get; set; }
        public decimal? Paa901Acum { get; set; }
        public decimal? Paa902Final { get; set; }
        public decimal? Paa902Inicial { get; set; }
        public decimal? Paa902Rec { get; set; }
        public decimal? Paa902Acum { get; set; }
        public decimal? Paa903Final { get; set; }
        public decimal? Paa903Inicial { get; set; }
        public decimal? Paa903Rec { get; set; }
        public decimal? Paa903Acum { get; set; }
        public decimal? Paa904Final { get; set; }
        public decimal? Paa904Inicial { get; set; }
        public decimal? Paa904Rec { get; set; }
        public decimal? Paa904Acum { get; set; }
        public decimal? Paa904LfoFinal { get; set; }
        public decimal? Paa904LfoInicial { get; set; }
        public decimal? Paa904LfoRec { get; set; }
        public decimal? Paa904LfoAcum { get; set; }
        public decimal? HfoCaminhoesQtd { get; set; }
        public decimal? HfoVolumeMassico { get; set; }
        public decimal? LfoCaminhoesQtd { get; set; }
        public decimal? LfoVolumeMassico { get; set; }

        // Óleo — estoque
        public decimal? LubNovoFinal { get; set; }
        public decimal? LubNovoInicial { get; set; }
        public decimal? LubNovoConsumo { get; set; }
        public decimal? LubManut1Final { get; set; }
        public decimal? LubManut1Inicial { get; set; }
        public decimal? LubManut2Final { get; set; }
        public decimal? LubManut2Inicial { get; set; }
        public decimal? TotalLubConsumidoKg { get; set; }
        public decimal? TotalLubSloc { get; set; }
        public decimal? CorpLubConsumoDia { get; set; }
        public decimal? CorpLubReposicaoNovo { get; set; }
        public decimal? CorpLubSloc { get; set; }
        public decimal? CorpLubConsumoAcum { get; set; }
        public decimal? CorpLubReposicaoAcum { get; set; }

        // Outros
        public decimal? OsmoseFinal { get; set; }
        public decimal? OsmoseInicial { get; set; }
        public decimal? OsmoseConsumo { get; set; }
        public decimal? OsmoseAcumMes { get; set; }
        public decimal? BorraFinal { get; set; }
        public decimal? BorraInicial { get; set; }
        public decimal? BorraConsumo { get; set; }
        public decimal? BorraAcumMes { get; set; }
        public decimal? OleoUsadoFinal { get; set; }
        public decimal? OleoUsadoInicial { get; set; }
        public decimal? OleoUsadoConsumo { get; set; }
        public decimal? OleoUsadoAcumMes { get; set; }

        // Segurança
        public int? SegDiasAmb { get; set; }
        public int? SegAcidSem { get; set; }
        public int? SegDiasCom { get; set; }
        public int? SegAcidCom { get; set; }
    }

    public class RdoSnapshotStatusUgDto
    {
        public int UgNumero { get; set; }
        public string StatusCor { get; set; } = "Gray";
        public string StatusTexto { get; set; } = "";
        public string Motivo { get; set; } = "";
        public string PrevisaoRetorno { get; set; } = "";
    }

    public class RdoSnapshotSeparadorDto
    {
        public int SepNumero { get; set; }
        public decimal? Horimetro { get; set; }
        public decimal? HorasDia { get; set; }
        public decimal? HorasMes { get; set; }
    }

    public class StationTotalsDto
    {
        public decimal TotalGeracaoBrutaKwh { get; set; }
        public decimal TotalGeracaoLiqKwh { get; set; }
        public decimal TotalAcumMesBrutaKwh { get; set; }
        public decimal TotalAcumMesLiqKwh { get; set; }
        public decimal TotalConsumoDiaKwh { get; set; }
        public decimal TotalConsumoAcumMesKwh { get; set; }
        public decimal TotalOilConsumoDia { get; set; }
    }
}
