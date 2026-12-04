using System.Globalization;
using System.Text;
using APIQA.Application.Interfaces;
using APIQA.Application.Services;
using Renci.SshNet;

namespace APIQA.Infrastructure.ExternalServices;

public class SshHostResourceProbe : IHostResourceProbe
{
    public Task<(double Cpu, double Memory)> MeasureAsync(
        string host, int port, string username, string password,
        string? linuxCommand = null, string? windowsCommand = null, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        using var client = new SshClient(host, port, username, password);
        client.HostKeyReceived += (_, e) => e.CanTrust = true;
        client.ConnectionInfo.Timeout = TimeSpan.FromSeconds(12);
        client.Connect();
        try
        {
            var linux = false;
            try
            {
                linux = Run(client, "uname -s").Contains("Linux", StringComparison.OrdinalIgnoreCase);
            }
            catch (InvalidOperationException)
            {
                linux = false;
            }
            var command = linux
                ? SshMeasureCommands.EffectiveLinux(linuxCommand)
                : WindowsCommand(SshMeasureCommands.EffectiveWindows(windowsCommand));
            var output = Run(client, command);
            return Task.FromResult(Parse(output));
        }
        finally
        {
            if (client.IsConnected) client.Disconnect();
        }
    }

    private static string WindowsCommand(string script)
    {
        var text = script.Trim();
        if (text.StartsWith("powershell", StringComparison.OrdinalIgnoreCase)) return text;
        return "powershell -NoProfile -NonInteractive -EncodedCommand " +
            Convert.ToBase64String(Encoding.Unicode.GetBytes(text));
    }

    private static string Run(SshClient client, string command)
    {
        using var cmd = client.CreateCommand(command);
        cmd.CommandTimeout = TimeSpan.FromSeconds(20);
        var stdout = cmd.Execute();
        if (cmd.ExitStatus == 0) return stdout.Trim();
        var error = string.IsNullOrWhiteSpace(cmd.Error) ? stdout : cmd.Error;
        throw new InvalidOperationException(string.IsNullOrWhiteSpace(error)
            ? $"команда завершилась с кодом {cmd.ExitStatus}"
            : error.Trim());
    }

    private static (double Cpu, double Memory) Parse(string output)
    {
        var parts = output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2
            || !double.TryParse(parts[^2], NumberStyles.Float, CultureInfo.InvariantCulture, out var cpu)
            || !double.TryParse(parts[^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var mem))
            throw new InvalidOperationException("SSH не вернул доли CPU и памяти");
        return (Math.Clamp(cpu, 0, 1), Math.Clamp(mem, 0, 1));
    }
}
