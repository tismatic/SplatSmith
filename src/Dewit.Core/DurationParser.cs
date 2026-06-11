namespace Dewit.Core;

internal static class DurationParser
{
    public static TimeSpan Parse(string value)
    {
        value = value.Trim();
        if (value.Length == 0)
        {
            return TimeSpan.Zero;
        }

        if (value.EndsWith("ms", StringComparison.OrdinalIgnoreCase) && int.TryParse(value[..^2], out var milliseconds))
        {
            return TimeSpan.FromMilliseconds(milliseconds);
        }

        if (value.EndsWith('s') && int.TryParse(value[..^1], out var seconds))
        {
            return TimeSpan.FromSeconds(seconds);
        }

        if (value.EndsWith('m') && int.TryParse(value[..^1], out var minutes))
        {
            return TimeSpan.FromMinutes(minutes);
        }

        return int.TryParse(value, out var rawSeconds) ? TimeSpan.FromSeconds(rawSeconds) : TimeSpan.Zero;
    }
}
