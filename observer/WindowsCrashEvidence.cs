using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Security;
using System.Xml.Linq;

namespace LeonidaLauncher.Diagnostics;

internal sealed record WindowsBoot(string Id, DateTime StartedUtc);

internal static class WindowsCrashEvidence
{
    public static WindowsBoot? CurrentBoot()
    {
        const string query = "*[System[Provider[@Name='Microsoft-Windows-Kernel-General'] and EventID=12]]";
        try
        {
            using var reader = SystemEvents(query);
            using var boot = reader.ReadEvent();
            if (boot?.TimeCreated is not DateTime started || boot.RecordId is not long record) return null;
            DateTime utc = started.ToUniversalTime();
            return new(FormattableString.Invariant($"{record}:{utc.Ticks}"), utc);
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException or SecurityException) { return null; }
    }

    public static CrashEvidence AddSystemSignals(CrashSession session, WindowsBoot? restarted, CrashEvidence evidence)
    {
        var signals = new SortedSet<string>(evidence.Signals, StringComparer.Ordinal);
        uint? bugcheck = null;
        DateTime until = restarted is null ? DateTime.UtcNow : restarted.StartedUtc.AddMinutes(5);
        if (until <= session.StartedUtc || session.StartedUtc.Kind != DateTimeKind.Utc) return evidence;
        string sinceTime = EventTime(session.StartedUtc);
        string untilTime = EventTime(until);
        string query = "*[System[((Provider[@Name='Display'] and EventID=4101) or " +
            "(Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41)) and " +
            $"TimeCreated[@SystemTime >= '{sinceTime}' and @SystemTime <= '{untilTime}']]]";
        try
        {
            using var reader = SystemEvents(query);
            for (int count = 0; count < 48; count++)
            {
                using var record = reader.ReadEvent();
                if (record is null) break;
                if (record.TimeCreated is not DateTime eventTime) continue;
                DateTime utc = eventTime.ToUniversalTime();
                if (record.Id == 4101 && (restarted is null || utc < restarted.StartedUtc))
                    signals.Add("windows_display_reset");
                if (record.Id != 41 || restarted is null ||
                    utc < restarted.StartedUtc.AddMinutes(-1) || utc > restarted.StartedUtc.AddMinutes(5)) continue;
                signals.Add("windows_unexpected_restart");
                XElement node = XElement.Parse(record.ToXml());
                string? code = (string?)node.Descendants(node.Name.Namespace + "Data")
                    .FirstOrDefault(element => (string?)element.Attribute("Name") == "BugcheckCode");
                if (uint.TryParse(code, NumberStyles.None, CultureInfo.InvariantCulture, out uint value) && value != 0)
                {
                    bugcheck = value;
                    signals.Add("windows_bugcheck");
                }
            }
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException or SecurityException or System.Xml.XmlException) { }
        if (session.Pid > 0 && evidence.Logs is { } logs)
        {
            string appQuery = "*[System[Provider[@Name='Application Error'] and EventID=1000 and " +
                $"TimeCreated[@SystemTime >= '{sinceTime}' and @SystemTime <= '{untilTime}']]]";
            try
            {
                using var reader = new EventLogReader(new EventLogQuery("Application", PathType.LogName, appQuery) { ReverseDirection = true });
                for (int count = 0; count < 48; count++)
                {
                    using var record = reader.ReadEvent();
                    if (record == null) break;
                    var xml = XElement.Parse(record.ToXml());
                    string? Field(string key) => xml.Descendants(xml.Name.Namespace + "Data")
                        .FirstOrDefault(e => (string?)e.Attribute("Name") == key)?.Value;
                    string pid = Field("ProcessId") ?? "";
                    bool hex = pid.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
                    if (!int.TryParse(hex ? pid[2..] : pid, hex ? NumberStyles.HexNumber : NumberStyles.None,
                        CultureInfo.InvariantCulture, out int id) || id != session.Pid) continue;
                    if (!string.Equals(Field("AppName"), session.Build.Engine == "amd" ? CrashProtocol.EngineName :
                        CrashProtocol.VodkaEngineName, StringComparison.OrdinalIgnoreCase) &&
                        !(session.Build.Engine=="nvidia" && CrashProtocol.IsTequila(Field("AppName")??""))) continue;
                    evidence = evidence with { Logs = logs with { WindowsModule = EngineCrashEvidence.Module(Field("ModuleName") ?? "") } };
                    break;
                }
            }
            catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException or SecurityException or System.Xml.XmlException) { }
        }
        return evidence with { Signals = signals.ToArray(), Bugcheck = bugcheck };
    }

    private static EventLogReader SystemEvents(string query) =>
        new(new EventLogQuery("System", PathType.LogName, query) { ReverseDirection = true });

    private static string EventTime(DateTime utc) => utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
}
