using System;
using System.Diagnostics;

namespace LeonidaLauncher;

internal sealed class DownloadMeter
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private long previous;

    public bool Sample(long bytes, long total, out double rate)
    {
        double seconds = clock.Elapsed.TotalSeconds;
        rate = 0;
        if (seconds < .5 && bytes < total) return false;
        rate = (bytes - previous) / Math.Max(.001, seconds);
        previous = bytes;
        clock.Restart();
        return true;
    }

    public static string Percent(long bytes, long total) =>
        bytes >= total ? "100 %" : $"{Math.Floor(1000d * Math.Max(0,bytes) / total) / 10:0.#} %";

    public static string Details(long bytes, long total, double rate)
    {
        if (bytes >= total) return "Téléchargement terminé";
        if (rate <= 0 || !double.IsFinite(rate)) return "0 o/s · Temps restant : en attente";
        double seconds = Math.Ceiling((total - bytes) / rate);
        string remaining = seconds switch
        {
            > 86400 => $"{Math.Ceiling(seconds / 86400):N0} j",
            >= 3600 => $"{Math.Floor(seconds / 3600):0} h {Math.Floor(seconds / 60) % 60:00} min",
            >= 60 => $"{Math.Floor(seconds / 60):0} min {seconds % 60:00} s",
            _ => $"{seconds:0} s"
        };
        string speed = rate < 1000 ? $"{rate:N0} o" : rate < 1e6 ? $"{rate/1000:N1} ko" : GameInstall.FormatSize(rate);
        return $"{speed}/s · Reste ≈ {remaining}";
    }
}
