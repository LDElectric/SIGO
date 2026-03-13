using SIGO.UI.Models;

namespace SIGO.UI.Services
{
    public sealed class SadoChartRecommendationService
    {
        public SadoChartRecommendation Recommend(SadoMetricClass metricClass, bool indexedMode, bool scatterMode)
        {
            if (scatterMode)
            {
                return new SadoChartRecommendation
                {
                    MetricClass = metricClass,
                    ChartKind = SadoChartKind.Linha,
                    Hint = "Correlacao usa pontos e regressao."
                };
            }

            if (indexedMode)
            {
                return new SadoChartRecommendation
                {
                    MetricClass = metricClass,
                    ChartKind = SadoChartKind.Linha,
                    Hint = "Base 100 padroniza a comparacao de tendencia."
                };
            }

            return metricClass switch
            {
                SadoMetricClass.DeltaDiario => new SadoChartRecommendation
                {
                    MetricClass = metricClass,
                    ChartKind = SadoChartKind.Barra,
                    Hint = "Metrica de delta diario: barras por padrao."
                },
                SadoMetricClass.EventoDiscreto => new SadoChartRecommendation
                {
                    MetricClass = metricClass,
                    ChartKind = SadoChartKind.Evento,
                    Hint = "Evento discreto: hastes para destacar ocorrencias."
                },
                SadoMetricClass.Totalizador => new SadoChartRecommendation
                {
                    MetricClass = metricClass,
                    ChartKind = SadoChartKind.Linha,
                    SupportsDailyVariationToggle = true,
                    Hint = "Totalizador em linha monotona; variacao diaria opcional."
                },
                SadoMetricClass.Nivel => new SadoChartRecommendation
                {
                    MetricClass = metricClass,
                    ChartKind = SadoChartKind.Step,
                    Hint = "Nivel com baixa variacao: step line para leitura mais clara."
                },
                _ => new SadoChartRecommendation
                {
                    MetricClass = metricClass,
                    ChartKind = SadoChartKind.Linha,
                    Hint = "Indicador continuo: linha."
                }
            };
        }
    }
}
