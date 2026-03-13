namespace SIGO.UI.Models
{
    public sealed class SadoChartRecommendation
    {
        public SadoMetricClass MetricClass { get; init; }
        public SadoChartKind ChartKind { get; init; }
        public bool SupportsDailyVariationToggle { get; init; }
        public string Hint { get; init; } = string.Empty;
    }
}
