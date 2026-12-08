using System.Globalization;

namespace MovieDownloader.Core.Models;

/// <summary>Mise en forme lisible (tailles, durées) en français.</summary>
public static class Format
{
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    public static string Size(double? bytes)
    {
        if (bytes is null) return "?";
        string[] units = ["o", "Ko", "Mo", "Go", "To"];
        var value = bytes.Value;
        var i = 0;
        while (Math.Abs(value) >= 1024 && i < units.Length - 1)
        {
            value /= 1024;
            i++;
        }
        return i == 0 ? $"{value:0} {units[i]}" : string.Format(Fr, "{0:0.0} {1}", value, units[i]);
    }

    public static string Duration(TimeSpan? duration)
    {
        if (duration is null) return "";
        var d = TimeSpan.FromSeconds(Math.Round(duration.Value.TotalSeconds));
        return d.TotalHours >= 1 ? $"{(int)d.TotalHours}:{d.Minutes:00}:{d.Seconds:00}" : $"{d.Minutes}:{d.Seconds:00}";
    }
}
