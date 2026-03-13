using System;
using System.Collections.Generic;
using SIGO.Core.Models;
using SIGO.Data.Repositories;

namespace SIGO.UI.Services
{
    public class OilThreePeriodValues
    {
        public Dictionary<int, decimal> TodayByUg { get; set; } = new();
        public Dictionary<int, decimal> PreviousDayByUg { get; set; } = new();
        public Dictionary<int, decimal> MonthEndByUg { get; set; } = new();
    }

    public class ReadingsGateway
    {
        private readonly MidnightReadingRepository _midnightRepo;
        private readonly ReposicaoOleoLubRepository _oleoOperacionalRepo;
        private readonly ReposicaoOleoLubDiaRepository _oleoDailyFactsRepo;

        public ReadingsGateway(
            MidnightReadingRepository midnightRepo,
            ReposicaoOleoLubRepository oleoOperacionalRepo,
            ReposicaoOleoLubDiaRepository oleoDailyFactsRepo)
        {
            _midnightRepo = midnightRepo ?? throw new ArgumentNullException(nameof(midnightRepo));
            _oleoOperacionalRepo = oleoOperacionalRepo ?? throw new ArgumentNullException(nameof(oleoOperacionalRepo));
            _oleoDailyFactsRepo = oleoDailyFactsRepo ?? throw new ArgumentNullException(nameof(oleoDailyFactsRepo));
        }

        public (int? sessionId, bool isCompleted) GetSession(DateTime date)
        {
            return _midnightRepo.GetSession(date);
        }

        public List<MidnightReadingValue> GetReadingsForSession(int sessionId)
        {
            return _midnightRepo.GetReadingsForSession(sessionId);
        }

        public List<MidnightReadingValue> GetReadingsForDate(DateTime date)
        {
            var (sessionId, _) = _midnightRepo.GetSession(date);
            return sessionId.HasValue
                ? _midnightRepo.GetReadingsForSession(sessionId.Value)
                : new List<MidnightReadingValue>();
        }

        public Dictionary<string, (double? num, string txt)> GetPreviousDayReadings(DateTime date)
        {
            return _midnightRepo.GetReadingsByExactDate(date.AddDays(-1));
        }

        public Dictionary<string, double?> GetMonthReferenceReadings(DateTime date)
        {
            return _midnightRepo.GetReadingsAtEndOfMonth(date);
        }

        public OilThreePeriodValues GetOilThreePeriods(DateTime date)
        {
            var result = new OilThreePeriodValues();

            var todayOleoData = _oleoDailyFactsRepo.GetByDate(date);
            if (todayOleoData.Rows.Count == 0)
            {
                todayOleoData = _oleoOperacionalRepo.GetAggregatedByDate(date);
            }

            if (todayOleoData.Rows.Count == 0)
            {
                todayOleoData = _oleoDailyFactsRepo.GetHistoricoByDate(date);
            }

            foreach (System.Data.DataRow row in todayOleoData.Rows)
            {
                if (row["ug_numero"] != DBNull.Value && row["quantidade_litros"] != DBNull.Value)
                {
                    int ug = Convert.ToInt32(row["ug_numero"]);
                    decimal qty = Convert.ToDecimal(row["quantidade_litros"]);
                    result.TodayByUg[ug] = qty;
                }
            }

            DateTime previousDate = date.AddDays(-1);
            var previousOleoData = _oleoDailyFactsRepo.GetByDate(previousDate);
            foreach (System.Data.DataRow row in previousOleoData.Rows)
            {
                if (row["ug_numero"] != DBNull.Value && row["quantidade_litros"] != DBNull.Value)
                {
                    int ug = Convert.ToInt32(row["ug_numero"]);
                    decimal qty = Convert.ToDecimal(row["quantidade_litros"]);
                    result.PreviousDayByUg[ug] = qty;
                }
            }

            DateTime firstDayThisMonth = new DateTime(date.Year, date.Month, 1);
            DateTime lastDayPreviousMonth = firstDayThisMonth.AddDays(-1);
            var monthEndOleoData = _oleoDailyFactsRepo.GetByDate(lastDayPreviousMonth);
            if (monthEndOleoData.Rows.Count == 0)
            {
                monthEndOleoData = _oleoDailyFactsRepo.GetHistoricoByDate(lastDayPreviousMonth);
            }
            foreach (System.Data.DataRow row in monthEndOleoData.Rows)
            {
                if (row["ug_numero"] != DBNull.Value && row["quantidade_litros"] != DBNull.Value)
                {
                    int ug = Convert.ToInt32(row["ug_numero"]);
                    decimal qty = Convert.ToDecimal(row["quantidade_litros"]);
                    result.MonthEndByUg[ug] = qty;
                }
            }

            return result;
        }
    }
}
