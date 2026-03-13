using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SIGO.Core.Models;
using SIGO.Data;
using SIGO.Data.Repositories;
using SIGO.UI.Services;
using System.Globalization;

namespace SIGO.UI.Views
{
    public partial class HomeScreenPage : Page
    {
        private static readonly IReadOnlyDictionary<int, string> UgToGroupMap = new Dictionary<int, string>
        {
            { 1, "01G1-A" }, { 2, "01G1-A" }, { 3, "01G1-A" }, { 4, "01G1-A" }, { 5, "01G1-A" },
            { 6, "01G1-B" }, { 7, "01G1-B" }, { 8, "01G1-B" }, { 9, "01G1-B" }, { 10, "01G1-B" },
            { 11, "01G2-A" }, { 12, "01G2-A" }, { 13, "01G2-A" }, { 14, "01G2-A" }, { 15, "01G2-A" },
            { 16, "01G2-B" }, { 17, "01G2-B" }, { 18, "01G2-B" }, { 19, "01G2-B" }, { 20, "01G2-B" }
        };

        public HomeScreenPage()
        {
            InitializeComponent();
            LoadInitialData();
            LoadSafetyData();
            LoadOperationalSummaryFromLatestRdo();
            LoadPerturbationKpis();
        }

        private void LoadInitialData()
        {
            // Painel de Data/Hora removido - apenas carrega dados de segurança e heat rate
        }

        private void LoadSafetyData()
        {
            try
            {
                var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
                if (dbManager != null)
                {
                    var safetyService = new SafetyService(dbManager);
                    var counters = safetyService.GetCurrentCounters();

                    TxtDiasAmb.Text = counters["seg_dias_amb"].ToString("D4");
                    TxtDiasCom.Text = counters["seg_dias_com"].ToString("D4");
                    TxtAcidSem.Text = counters["seg_acid_sem"].ToString("P2"); // Usando P2 como exemplo se fosse %, mas aqui são números simples. 
                    // Ajustando para D2 (decimal 2 casas)
                    TxtAcidSem.Text = counters["seg_acid_sem"].ToString("D2");
                    TxtAcidCom.Text = counters["seg_acid_com"].ToString("D2");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Erro ao carregar dados SSMA na Home: {ex.Message}");
            }
        }

        private void BtnConfigSafety_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
                if (dbManager != null)
                {
                    var configWindow = new SafetyConfigWindow(dbManager);
                    configWindow.Owner = Window.GetWindow(this);
                    configWindow.ShowDialog();
                    
                    // Recarregar dados após fechar a janela
                    LoadSafetyData();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao abrir configuração de segurança: {ex.Message}");
            }
        }

        private void LoadOperationalSummaryFromLatestRdo()
        {
            try
            {
                var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
                if (dbManager == null)
                {
                    ClearOperationalIndicators();
                    return;
                }

                var latestRdoDate = GetLatestValidRdoDate(dbManager);
                if (!latestRdoDate.HasValue)
                {
                    ClearOperationalIndicators();
                    ClearRanking();
                    TxtHeatRateData.Text = "Referência: Sem RDO válido consolidado";
                    if (TxtUltimoRdoRef != null)
                        TxtUltimoRdoRef.Text = "Referencias do ultimo RDO consolidado: --/--/----";
                    return;
                }

                LoadHeatRateData(dbManager, latestRdoDate.Value);
                LoadOperationalIndicators(dbManager, latestRdoDate.Value);
                LoadPerformanceRanking(dbManager, latestRdoDate.Value);

                if (TxtUltimoRdoRef != null)
                    TxtUltimoRdoRef.Text = $"Referencias do ultimo RDO consolidado: {latestRdoDate.Value:dd/MM/yyyy}";
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Erro ao carregar resumo operacional da Home: {ex.Message}");
                ClearOperationalIndicators();
                ClearRanking();
                TxtHeatRatePlanta.Text = "---";
                TxtHeatRateData.Text = "Referência: erro ao carregar";
            }
        }

        private void LoadPerturbationKpis()
        {
            try
            {
                var dbManager = Application.Current.Properties["DatabaseManager"] as DatabaseManager;
                if (dbManager == null)
                {
                    ClearPerturbationKpis();
                    return;
                }

                var repository = new PerturbationRepository(dbManager);
                var events = repository.GetRecent(300);
                if (events.Count == 0)
                {
                    ClearPerturbationKpis();
                    return;
                }

                var ordered = events.OrderByDescending(x => x.DataHoraInicio).ToList();
                var totalEventos = ordered.Count;
                var totalHoras = ordered.Sum(x => x.DuracaoHoras);
                var indisponiveisAgora = GetUnavailableUgsNow(ordered, DateTime.Now).Count;
                var groupedHours = ordered
                    .Where(x => !string.IsNullOrWhiteSpace(x.Grupo))
                    .GroupBy(x => x.Grupo)
                    .Select(g => new { Grupo = g.Key, Horas = g.Sum(x => x.DuracaoHoras) })
                    .ToList();

                var groupCards = UgToGroupMap.Values
                    .Distinct()
                    .OrderBy(x => x)
                    .Select(group =>
                    {
                        var groupEvents = groupedHours.FirstOrDefault(x => x.Grupo == group);
                        return new HomePerturbationGroupCard
                        {
                            Grupo = group,
                            EventosLabel = $"Eventos: {ordered.Count(x => x.Grupo == group)}",
                            HorasLabel = $"Indisp.: {(groupEvents?.Horas ?? 0):N2} h"
                        };
                    })
                    .ToList();

                var grupoCritico = groupedHours
                    .OrderByDescending(x => x.Horas)
                    .FirstOrDefault();

                TxtPerturbTotalEventos.Text = totalEventos.ToString(CultureInfo.InvariantCulture);
                TxtPerturbDowntime.Text = totalHoras.ToString("N2", new CultureInfo("pt-BR"));
                TxtPerturbUgsIndisp.Text = indisponiveisAgora.ToString(CultureInfo.InvariantCulture);
                TxtPerturbGrupoCritico.Text = grupoCritico == null || grupoCritico.Horas <= 0 ? "--" : grupoCritico.Grupo;
                TxtPerturbRefDate.Text = $"Perturbações: referência {ordered[0].DataHoraInicio:dd/MM/yyyy}";
                PerturbationGroupList.ItemsSource = groupCards;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Erro ao carregar KPIs de perturbação na Home: {ex.Message}");
                ClearPerturbationKpis();
            }
        }

        private void ClearPerturbationKpis()
        {
            TxtPerturbTotalEventos.Text = "0";
            TxtPerturbDowntime.Text = "0,00";
            TxtPerturbUgsIndisp.Text = "0";
            TxtPerturbGrupoCritico.Text = "--";
            TxtPerturbRefDate.Text = "Perturbações: sem referência";
            PerturbationGroupList.ItemsSource = UgToGroupMap.Values
                .Distinct()
                .OrderBy(x => x)
                .Select(x => new HomePerturbationGroupCard
                {
                    Grupo = x,
                    EventosLabel = "Eventos: 0",
                    HorasLabel = "Indisp.: 0,00 h"
                })
                .ToList();
        }

        private static HashSet<int> GetUnavailableUgsNow(IEnumerable<PerturbationEvent> events, DateTime now)
        {
            return events
                .Where(x => x.DataHoraInicio <= now && (!x.DataHoraFim.HasValue || x.DataHoraFim.Value > now))
                .Select(x => x.UgNumero)
                .ToHashSet();
        }

                private static DateTime? GetLatestValidRdoDate(DatabaseManager dbManager)
        {
            try
            {
                var sql = @"
                                        SELECT MAX(DATE(data_operacional))
                    FROM rdo_snapshot_geral
                                        WHERE COALESCE(is_preview, 0) = 0
                                            AND DATE(data_operacional) < DATE('now')";

                var value = dbManager.ExecuteScalar(sql);
                if (value == null || value == DBNull.Value)
                    return null;

                if (DateTime.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out var parsed))
                    return parsed.Date;

                // Fallback para base consolidada sem snapshot hidratado.
                var fuelFallback = dbManager.ExecuteScalar(@"
                    SELECT MAX(DATE(data_operacional))
                    FROM rdo_fuel_flux_per_generator
                    WHERE COALESCE(is_preview,0) = 0
                                            AND DATE(data_operacional) < DATE('now')
                      AND COALESCE(sfoc_dia,0) > 0");

                if (fuelFallback != null && fuelFallback != DBNull.Value &&
                    DateTime.TryParse(Convert.ToString(fuelFallback, CultureInfo.InvariantCulture), out parsed))
                {
                    return parsed.Date;
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        private void LoadHeatRateData(DatabaseManager dbManager, DateTime referenceDate)
        {
            try
            {
                var hrService = new HeatRateService(dbManager);
                var result = hrService.GetPlantaHeatRateResult(referenceDate);
                var heatRateDate = referenceDate;

                if (!result.IsValido)
                {
                    // Busca o ultimo dia valido de Heat Rate ate a data de referencia.
                    for (var d = referenceDate.AddDays(-1); d >= referenceDate.AddDays(-45); d = d.AddDays(-1))
                    {
                        var attempt = hrService.GetPlantaHeatRateResult(d);
                        if (!attempt.IsValido) continue;

                        result = attempt;
                        heatRateDate = d;
                        break;
                    }
                }

                if (result.IsValido)
                {
                    TxtHeatRatePlanta.Text = result.HeatRateAtual.ToString("N0", new CultureInfo("pt-BR"));
                    TxtHeatRateData.Text = $"Referência: {heatRateDate:dd/MM/yyyy} (PCI: {result.Pci} MJ/kg)";

                    // Lógica simples de cores: HR > 8600 = Vermelho, < 8200 = Verde, meio = Amarelo.
                    if (result.HeatRateAtual > 8600)
                        TxtHeatRatePlanta.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(231, 76, 60));
                    else if (result.HeatRateAtual < 8200)
                        TxtHeatRatePlanta.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(39, 174, 96));
                    else
                        TxtHeatRatePlanta.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(241, 196, 15));
                }
                else
                {
                    TxtHeatRatePlanta.Text = "---";
                    TxtHeatRateData.Text = $"Referência: {referenceDate:dd/MM/yyyy} (sem base para cálculo)";
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Erro ao carregar Heat Rate na Home: {ex.Message}");
                TxtHeatRatePlanta.Text = "---";
                TxtHeatRateData.Text = "Referência: erro ao carregar";
            }
        }

        private void BtnDetalhesHeatRate_Click(object sender, RoutedEventArgs e)
        {
            if (this.NavigationService != null)
            {
                this.NavigationService.Navigate(new HistoricosAnalisisPage());
            }
        }

        private void LoadOperationalIndicators(DatabaseManager dbManager, DateTime referenceDate)
        {
            try
            {
                var culture = new CultureInfo("pt-BR");

                var snapshot = new SIGO.Data.Repositories.RdoSnapshotRepository(dbManager)
                    .GetGeralForDate(referenceDate, isPreview: false);

                if (snapshot == null)
                {
                    ClearOperationalIndicators();
                    return;
                }

                                decimal sfoc = snapshot.TotalHfoSfocKgMwh ?? snapshot.TotalHfoSfoc ?? 0m;
                                decimal slocAcumulado = snapshot.TotalLubSloc ?? 0m;
                                decimal autonomiaHoras = snapshot.TotalHfoAutonomia ?? 0m;

                                if (sfoc <= 0m)
                                {
                                        var sfocSnapObj = dbManager.ExecuteScalar(@"
                                                SELECT COALESCE(total_hfo_sfoc_kg_mwh, total_hfo_sfoc)
                                                FROM rdo_snapshot_geral
                                                WHERE DATE(data_operacional) <= @d
                                                    AND COALESCE(is_preview,0)=0
                                                    AND COALESCE(total_hfo_sfoc_kg_mwh, total_hfo_sfoc, 0) > 0
                                                ORDER BY DATE(data_operacional) DESC
                                                LIMIT 1",
                                                ("@d", referenceDate.ToString("yyyy-MM-dd")));
                                        sfoc = ToDecimal(sfocSnapObj);
                                }

                                if (sfoc <= 0m)
                                {
                                        var sfocObj = dbManager.ExecuteScalar(@"
                                                SELECT AVG(sfoc_dia)
                                                FROM rdo_fuel_flux_per_generator
                                                WHERE DATE(data_operacional) <= @d
                                                    AND COALESCE(is_preview,0) = 0
                                                    AND COALESCE(sfoc_dia,0) > 0",
                                                ("@d", referenceDate.ToString("yyyy-MM-dd")));
                                        sfoc = ToDecimal(sfocObj);
                                }

                                if (slocAcumulado <= 0m)
                                {
                                    var slocSnapObj = dbManager.ExecuteScalar(@"
                                        SELECT total_lub_sloc
                                                FROM rdo_snapshot_geral
                                                WHERE DATE(data_operacional) <= @d
                                                    AND COALESCE(is_preview,0)=0
                                            AND COALESCE(total_lub_sloc, 0) > 0
                                                ORDER BY DATE(data_operacional) DESC
                                                LIMIT 1",
                                                ("@d", referenceDate.ToString("yyyy-MM-dd")));
                                    slocAcumulado = ToDecimal(slocSnapObj);
                                }

                                if (slocAcumulado <= 0m)
                                {
                                        var slocObj = dbManager.ExecuteScalar(@"
                                        SELECT COALESCE(corp_lub_consumo_acum,0) / NULLIF(COALESCE(total_acum_mes_bruta_kwh,0) / 1000.0, 0)
                                        FROM rdo_snapshot_geral
                                        WHERE DATE(data_operacional) <= @d
                                            AND COALESCE(is_preview,0) = 0
                                            AND COALESCE(corp_lub_consumo_acum,0) > 0
                                            AND COALESCE(total_acum_mes_bruta_kwh,0) > 0
                                        ORDER BY DATE(data_operacional) DESC
                                        LIMIT 1",
                                        ("@d", referenceDate.ToString("yyyy-MM-dd")));
                                    slocAcumulado = ToDecimal(slocObj);
                                }

                                if (autonomiaHoras <= 0m)
                                {
                                        var autonomiaObj = dbManager.ExecuteScalar(@"
                                                SELECT total_hfo_autonomia
                                                FROM rdo_snapshot_geral
                                                WHERE DATE(data_operacional) <= @d
                                                    AND COALESCE(is_preview,0) = 0
                                                    AND COALESCE(total_hfo_autonomia,0) > 0
                                                ORDER BY DATE(data_operacional) DESC
                                                LIMIT 1",
                                                ("@d", referenceDate.ToString("yyyy-MM-dd")));
                                        autonomiaHoras = ToDecimal(autonomiaObj);
                                }

                decimal autonomiaDias = autonomiaHoras > 0 ? autonomiaHoras / 24m : 0m;

                System.Diagnostics.Debug.WriteLine($"[HomeKPI] ref={referenceDate:yyyy-MM-dd} sfoc={sfoc} sloc_acum={slocAcumulado} aut_h={autonomiaHoras}");

                TxtSfocMedio.Text = sfoc > 0 ? sfoc.ToString("N1", culture) : "---";
                TxtSlocMedio.Text = slocAcumulado > 0 ? slocAcumulado.ToString("N2", culture) : "---";
                TxtAutonomiaDias.Text = autonomiaDias > 0 ? autonomiaDias.ToString("N1", culture) : "---";
                TxtAutonomiaHoras.Text = autonomiaHoras > 0 ? autonomiaHoras.ToString("N0", culture) : "---";
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Erro ao carregar indicadores operacionais na Home: {ex.Message}");
                ClearOperationalIndicators();
            }
        }

        private void ClearOperationalIndicators()
        {
            TxtSfocMedio.Text = "---";
            TxtSlocMedio.Text = "---";
            TxtAutonomiaDias.Text = "---";
            TxtAutonomiaHoras.Text = "---";
        }

        private void LoadPerformanceRanking(DatabaseManager dbManager, DateTime referenceDate)
        {
            try
            {
                                string? rankingDate = null;
                                var ranking = dbManager.ExecuteQuery(@"
                                    SELECT DATE(data_operacional) AS data_operacional, ug_numero, sfoc_dia
                                        FROM rdo_fuel_flux_per_generator
                                        WHERE DATE(data_operacional) = (
                                                SELECT MAX(DATE(data_operacional))
                                                FROM rdo_fuel_flux_per_generator
                                                WHERE DATE(data_operacional) <= @d
                                                    AND COALESCE(is_preview,0) = 0
                                                    AND COALESCE(sfoc_dia,0) > 0
                                        )
                                            AND COALESCE(is_preview,0) = 0
                                            AND COALESCE(sfoc_dia, 0) > 0
                                        ORDER BY sfoc_dia ASC, ug_numero ASC",
                                        ("@d", referenceDate.ToString("yyyy-MM-dd")));

                                if (ranking.Rows.Count > 0)
                                {
                                        rankingDate = Convert.ToString(ranking.Rows[0]["data_operacional"], CultureInfo.InvariantCulture);
                                }
                                else
                                {
                                        ranking = dbManager.ExecuteQuery(@"
                                                SELECT ug_numero,
                                                             ((COALESCE(combustivel_delta_dia,0) * 1000.0) / NULLIF(COALESCE(kwh_delta_dia,0),0)) AS sfoc_dia
                                                FROM rdo_pre_calculated_daily
                                                WHERE DATE(data_operacional) = (
                                                        SELECT MAX(DATE(data_operacional))
                                                        FROM rdo_pre_calculated_daily
                                                        WHERE DATE(data_operacional) <= @d
                                                            AND COALESCE(is_preview,0) = 0
                                                            AND COALESCE(kwh_delta_dia,0) > 0
                                                            AND COALESCE(combustivel_delta_dia,0) > 0
                                                )
                                                    AND COALESCE(is_preview,0) = 0
                                                    AND COALESCE(kwh_delta_dia,0) > 0
                                                    AND COALESCE(combustivel_delta_dia,0) > 0
                                                ORDER BY sfoc_dia ASC, ug_numero ASC",
                                                ("@d", referenceDate.ToString("yyyy-MM-dd")));

                                        if (ranking.Rows.Count > 0)
                                        {
                                                var dtObj = dbManager.ExecuteScalar(@"
                                                        SELECT MAX(DATE(data_operacional))
                                                        FROM rdo_pre_calculated_daily
                                                        WHERE DATE(data_operacional) <= @d
                                                            AND COALESCE(is_preview,0)=0
                                                            AND COALESCE(kwh_delta_dia,0) > 0
                                                            AND COALESCE(combustivel_delta_dia,0) > 0",
                                                        ("@d", referenceDate.ToString("yyyy-MM-dd")));
                                                rankingDate = dtObj == null || dtObj == DBNull.Value
                                                        ? null
                                                        : Convert.ToString(dtObj, CultureInfo.InvariantCulture);
                                        }
                                }

                var culture = new CultureInfo("pt-BR");
                var itens = new List<UgSfocRankingItem>();

                if (ranking != null)
                {
                    int posicao = 1;
                    foreach (System.Data.DataRow row in ranking.Rows)
                    {
                        var ug = row["ug_numero"] == DBNull.Value ? "-" : Convert.ToString(row["ug_numero"], CultureInfo.InvariantCulture);
                        var sfoc = row["sfoc_dia"] == DBNull.Value ? 0m : Convert.ToDecimal(row["sfoc_dia"], CultureInfo.InvariantCulture);
                        if (sfoc <= 0) continue;

                        itens.Add(new UgSfocRankingItem
                        {
                            Posicao = $"{posicao}.",
                            Ug = $"UG {ug}",
                            Sfoc = sfoc.ToString("N1", culture)
                        });
                        posicao++;
                    }
                }

                if (itens.Count == 0)
                {
                    itens.Add(new UgSfocRankingItem
                    {
                        Posicao = "-",
                        Ug = "Sem dados de SFOC por UG",
                        Sfoc = "---"
                    });
                }

                RankingSfocList.ItemsSource = itens;
                System.Diagnostics.Debug.WriteLine($"[HomeKPI] ranking_ref={rankingDate ?? "n/a"} itens={itens.Count} db={dbManager.DatabasePath}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Erro ao carregar ranking de SFOC por UG: {ex.Message}");
                ClearRanking();
            }
        }

        private void ClearRanking()
        {
            RankingSfocList.ItemsSource = new[]
            {
                new UgSfocRankingItem
                {
                    Posicao = "-",
                    Ug = "Sem dados de SFOC por UG",
                    Sfoc = "---"
                }
            };
        }

        private static decimal ToDecimal(object? value)
        {
            if (value == null || value == DBNull.Value)
                return 0m;

            return value switch
            {
                decimal d => d,
                double d => (decimal)d,
                float f => (decimal)f,
                int i => i,
                long l => l,
                _ => decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : 0m
            };
        }

        private void BtnSadoSfocSloc_Click(object sender, RoutedEventArgs e)
        {
            OpenSadoWindow("sfoc_sloc");
        }

        private void BtnSadoAutonomia_Click(object sender, RoutedEventArgs e)
        {
            OpenSadoWindow("autonomia_wois");
        }

        private void OpenSadoWindow(string preset)
        {
            try
            {
                var sadoWindow = new Window
                {
                    Title = "SADO - Ferramentas Analíticas",
                    Width = 1400,
                    Height = 900,
                    MinWidth = 1080,
                    MinHeight = 700,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Owner = Window.GetWindow(this)
                };

                var frame = new Frame
                {
                    NavigationUIVisibility = System.Windows.Navigation.NavigationUIVisibility.Hidden,
                    Content = new HistoricosAnalisisPage(preset)
                };

                sadoWindow.Content = frame;
                sadoWindow.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao abrir o SADO: {ex.Message}", "SADO", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private sealed class UgSfocRankingItem
        {
            public string Posicao { get; set; } = "-";
            public string Ug { get; set; } = string.Empty;
            public string Sfoc { get; set; } = "---";
        }

        private sealed class HomePerturbationGroupCard
        {
            public string Grupo { get; set; } = string.Empty;
            public string EventosLabel { get; set; } = "Eventos: 0";
            public string HorasLabel { get; set; } = "Indisp.: 0,00 h";
        }
    }
}
