namespace APIQA.Application.Services;

public static class SshMeasureCommands
{
    public const string Linux =
        "a=$(awk '/^cpu /{print $2+$3+$4+$5+$6+$7+$8,$5+$6}' /proc/stat); sleep 1; " +
        "b=$(awk '/^cpu /{print $2+$3+$4+$5+$6+$7+$8,$5+$6}' /proc/stat); " +
        "awk -v a=\"$a\" -v b=\"$b\" 'BEGIN{split(a,x,\" \"); split(b,y,\" \"); dt=y[1]-x[1]; di=y[2]-x[2]; cpu=(dt>0)?(dt-di)/dt:0} " +
        "/MemTotal:/{t=$2} /MemAvailable:/{m=$2} END{mem=(t>0 && m!=\"\")?(t-m)/t:0; printf \"%.4f %.4f\\n\", cpu, mem}' /proc/meminfo";

    public const string Windows =
        """
        $p = (Get-CimInstance Win32_Processor | Measure-Object LoadPercentage -Average).Average
        $o = Get-CimInstance Win32_OperatingSystem
        $m = ($o.TotalVisibleMemorySize - $o.FreePhysicalMemory) / $o.TotalVisibleMemorySize
        '{0:0.0000} {1:0.0000}' -f ($p / 100), $m
        """;

    public static string EffectiveLinux(string? stored) =>
        string.IsNullOrWhiteSpace(stored) ? Linux : stored.Trim();

    public static string EffectiveWindows(string? stored) =>
        string.IsNullOrWhiteSpace(stored) ? Windows.Trim() : stored.Trim();
}
