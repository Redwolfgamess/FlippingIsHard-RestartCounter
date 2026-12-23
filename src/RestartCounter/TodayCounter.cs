using System;
using System.Globalization;

namespace RestartCounter;

/// <summary>Derives the daily count from changes in the game's lifetime restart statistic.</summary>
internal sealed class TodayCounter
{
    public string Date { get; private set; }
    public int LastTotal { get; private set; }
    public int Count { get; private set; }

    public TodayCounter(string date, int lastTotal, int count)
    {
        Date = date ?? "";
        LastTotal = Math.Max(-1, lastTotal);
        Count = Math.Max(0, count);
    }

    private static string Day(DateTime now) => now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Returns whether the persisted counter state changed.</summary>
    public bool Observe(int? total, DateTime now)
    {
        string day = Day(now);
        if (Date != day)
        {
            // Establish a new baseline at rollover so the lifetime total is never counted as today.
            Date = day;
            Count = 0;
            LastTotal = total ?? -1;
            return true;
        }
        // Ignore temporary decreases during loading to avoid counting the same restarts twice.
        if (!total.HasValue || total.Value < 0 || total.Value <= LastTotal) return false;
        if (LastTotal >= 0 && total.Value > LastTotal)
            Count = (int)Math.Min(int.MaxValue, (long)Count + total.Value - LastTotal);
        // The reset shortcut explicitly rebases the counter if the lifetime total was reset.
        LastTotal = total.Value;
        return true;
    }

    public void Reset(int? total, DateTime now)
    {
        Date = Day(now);
        Count = 0;
        LastTotal = total.HasValue && total.Value >= 0 ? total.Value : -1;
    }
}
