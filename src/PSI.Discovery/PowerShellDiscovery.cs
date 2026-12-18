using System.Diagnostics;
using System.Text;
using System.Text.Json;
using PSI.Core;
using PSI.Core.Contracts;
using PSI.Core.Models;

namespace PSI.Discovery;

/// <summary>Runs only PSI's embedded read-only discovery script in a local pwsh process.</summary>
public sealed class PowerShellDiscovery(string executable = "pwsh") : ICapabilityDiscovery
{
    public async Task<CapabilityCatalog> DiscoverAsync(CancellationToken cancellationToken = default)
    {
        using var resource = typeof(PowerShellDiscovery).Assembly
            .GetManifestResourceStream("PSI.Discovery.discover.ps1")
            ?? throw new InvalidOperationException("Discovery script missing.");
        using var reader = new StreamReader(resource);
        var script = await reader.ReadToEndAsync(cancellationToken);
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true
        };
        foreach (var arg in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand", encoded })
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot start PowerShell.");
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errors = process.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            await process.WaitForExitAsync(cancellationToken);
            var json = await output;
            var stderr = await errors;
            if (process.ExitCode != 0)
                throw new InvalidOperationException(
                    $"PowerShell exited with code {process.ExitCode}. stderr: {Preview(stderr)} stdout: {Preview(json)}");

            try
            {
                return CatalogJson.Deserialize(json);
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException(
                    $"PowerShell discovery did not return valid catalog JSON. " +
                    $"stdout length: {json.Length}; stdout preview: {Preview(json)}; " +
                    $"stderr preview: {Preview(stderr)}",
                    ex);
            }
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            throw;
        }
    }

    private static string Preview(string value)
    {
        const int limit = 500;
        var escaped = new StringBuilder();
        foreach (var character in value.Take(limit))
        {
            if (char.IsControl(character))
                escaped.Append($"\\u{(int)character:X4}");
            else
                escaped.Append(character);
        }

        if (value.Length > limit)
            escaped.Append("…");

        return escaped.ToString();
    }
}
