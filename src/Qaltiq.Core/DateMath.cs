namespace Qaltiq.Core;

public enum CalendarUnit { Days, Weeks, Months, Years }
public readonly record struct DateDifference(int TotalDays, int Years, int Months, int Days);

public static class DateMath
{
    public static DateOnly Shift(DateOnly date, int count, CalendarUnit unit) => unit switch
    {
        CalendarUnit.Days => date.AddDays(count),
        CalendarUnit.Weeks => date.AddDays(checked(count * 7)),
        CalendarUnit.Months => date.AddMonths(count),
        CalendarUnit.Years => date.AddYears(count),
        _ => throw new ArgumentOutOfRangeException(nameof(unit))
    };

    public static DateDifference Between(DateOnly start, DateOnly end)
    {
        var direction = start <= end ? 1 : -1;
        var from = direction > 0 ? start : end;
        var to = direction > 0 ? end : start;
        var years = to.Year - from.Year;
        if (from.AddYears(years) > to) years--;
        var anchor = from.AddYears(years);
        var months = (to.Year - anchor.Year) * 12 + to.Month - anchor.Month;
        if (anchor.AddMonths(months) > to) months--;
        return new(end.DayNumber - start.DayNumber, years * direction, months * direction,
            (to.DayNumber - anchor.AddMonths(months).DayNumber) * direction);
    }
}
