using PSI.Core;
using PSI.Discovery;

if (args.Length == 0 || args[0] != "scan")
{
    Console.Error.WriteLine("Usage: psi scan <output.json> [pwsh-executable]");
    return 2;
}
if (args.Length is < 2 or > 3)
{
    Console.Error.WriteLine("Usage: psi scan <output.json> [pwsh-executable]");
    return 2;
}
try
{
    var discovery = new PowerShellDiscovery(args.Length == 3 ? args[2] : "pwsh");
    var catalog = await discovery.DiscoverAsync();
    var path = Path.GetFullPath(args[1]);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    await File.WriteAllTextAsync(path, CatalogJson.Serialize(catalog));
    Console.WriteLine($"Exported {catalog.Capabilities.Length} commands to {path}");
    if (!catalog.IsComplete)
    {
        foreach (var warning in catalog.Warnings) Console.Error.WriteLine(warning);
        return 1;
    }
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Discovery failed: {ex.Message}");
    return 1;
}
