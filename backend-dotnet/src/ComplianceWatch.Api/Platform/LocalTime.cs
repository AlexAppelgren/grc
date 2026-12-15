namespace ComplianceWatch.Platform;

public static class LocalTime
{
    /// <summary>
    /// The UTC instant of a local date and hour in a zone. An hour the clocks skip when summer
    /// time starts does not exist on that day; it is read as the hour after, so what is set to
    /// run then runs once the clocks have moved, where the conversion would refuse the time.
    /// </summary>
    public static DateTime ToUtc(DateOnly day, int hour, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(new TimeOnly(hour, 0));
        return TimeZoneInfo.ConvertTimeToUtc(zone.IsInvalidTime(local) ? local.AddHours(1) : local, zone);
    }
}
