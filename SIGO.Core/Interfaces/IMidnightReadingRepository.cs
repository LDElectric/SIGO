using System;
using System.Collections.Generic;
using SIGO.Core.Models;

namespace SIGO.Core.Interfaces
{
    public interface IMidnightReadingRepository
    {
        Dictionary<string, (double? num, string txt)> GetReadingsByExactDate(DateTime date);
        Dictionary<string, double?> GetReadingsAtEndOfMonth(DateTime monthDate);
        void SetSessionCompleted(DateTime date, bool completed);
        DateTime? GetOldestUncompletedSessionDate();
        bool HasOpenSessionBefore(DateTime date);
        void DeleteSession(DateTime date);
        void ConsolidateHistoricalSessions(DateTime cutOffDate);
        DateTime? GetLatestCompletedSessionDate();
        (int? sessionId, bool isCompleted) GetSession(DateTime date);
        void SaveReading(int sessionId, MidnightReadingValue reading);
        void SaveReading(DateTime date, MidnightReadingValue reading);
        void SaveReadings(int sessionId, IEnumerable<MidnightReadingValue> readings);
        List<MidnightReadingValue> GetReadingsForSession(int sessionId);
        List<MidnightReadingValue> GetReadingsForSession(DateTime date);
        (int sessionId, bool isCompleted) EnsureSession(DateTime date, int userId = 1);
    }
}


