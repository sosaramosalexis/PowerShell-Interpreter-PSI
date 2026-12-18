using PSI.Core;
using PSI.Core.Models;
using System.Text.Json;
using PSI.Discovery;

return await RunAsync(args);

static async Task<int> RunAsync(string[] args)
{
    if (args.Length == 0)
        return Usage();

    try
    {
        switch (args[0].ToLowerInvariant())
        {
            case "scan":
                if (args.Length is < 2 or > 3) return Usage();
                return await ScanAsync(args[1], args.Length == 3 ? args[2] : "pwsh");

            case "refresh":
                if (args.Length is < 2 or > 3) return Usage();
                return await RefreshAsync(args[1], args.Length == 3 ? args[2] : "pwsh");

            case "search":
                return await SearchAsync(args[1..]);

            case "inspect":
                return await InspectAsync(args[1..]);

            case "validate":
                if (args.Length is < 2 or > 3) return Usage();
                return await ValidateAsync(args[1], args.Length == 3 ? args[2] : "psi-catalog.json");

            default:
                return Usage();
        }
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"PSI error: {ex.Message}");
        return 1;
    }
}

static async Task<int> ScanAsync(string outputPath, string executable)
{
    var catalog = await new PowerShellDiscovery(executable).DiscoverAsync();
    var path = Path.GetFullPath(outputPath);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    await File.WriteAllTextAsync(path, CatalogJson.Serialize(catalog));
    Console.WriteLine($"Exported {catalog.Capabilities.Length} commands to {path}");
    PrintWarnings(catalog);
    return catalog.IsComplete ? 0 : 1;
}

static async Task<int> RefreshAsync(string catalogPath, string executable)
{
    var catalog = await new PowerShellDiscovery(executable).DiscoverAsync();
    PrintWarnings(catalog);
    if (!catalog.IsComplete)
    {
        Console.Error.WriteLine("Refresh was not committed. The previous catalog, if present, was preserved.");
        return 1;
    }

    await new CatalogStore().SaveAsync(catalogPath, catalog);
    Console.WriteLine($"Catalog refreshed: {Path.GetFullPath(catalogPath)} ({catalog.Capabilities.Length} commands)");
    return 0;
}

static async Task<int> SearchAsync(string[] args)
{
    if (args.Length == 0) return Usage();
    var query = args[0];
    var options = ParseOptions(args[1..], "--catalog", "--module", "--type");
    var catalog = await new CatalogStore().LoadAsync(options.GetValueOrDefault("--catalog") ?? "psi-catalog.json");
    var matches = CatalogSearch.Search(catalog, query,
        options.GetValueOrDefault("--module"), options.GetValueOrDefault("--type"));

    foreach (var item in matches)
        Console.WriteLine($"{item.Name}  [{item.CommandType}]  {item.Module?.Name ?? "No module"}");

    Console.WriteLine($"{matches.Length} match(es).");
    return 0;
}

static async Task<int> InspectAsync(string[] args)
{
    if (args.Length == 0) return Usage();
    var commandName = args[0];
    var options = ParseOptions(args[1..], "--catalog", "--module");
    var catalog = await new CatalogStore().LoadAsync(options.GetValueOrDefault("--catalog") ?? "psi-catalog.json");
    var matches = CatalogSearch.Inspect(catalog, commandName, options.GetValueOrDefault("--module"));

    if (matches.Length == 0)
    {
        Console.Error.WriteLine($"Command not found: {commandName}");
        return 1;
    }
    if (matches.Length > 1)
    {
        Console.Error.WriteLine($"'{commandName}' is ambiguous. Specify --module:");
        foreach (var match in matches) Console.Error.WriteLine($"  {match.Module?.Name ?? "No module"}");
        return 2;
    }

    PrintCapability(matches[0]);
    return 0;
}


static async Task<int> ValidateAsync(string requestPath, string catalogPath)
{
    var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
    var requestJson = await File.ReadAllTextAsync(requestPath);
    var request = JsonSerializer.Deserialize<OperationRequest>(requestJson, jsonOptions)
        ?? throw new InvalidDataException("Request file must contain a JSON object.");

    var catalog = await new CatalogStore().LoadAsync(catalogPath);
    var result = OperationValidator.Validate(catalog, request);
    Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
    return result.IsValid ? 0 : 1;
}

static Dictionary<string, string> ParseOptions(string[] args, params string[] allowed)
{
    var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (var index = 0; index < args.Length; index++)
    {
        var key = args[index];
        if (!allowed.Contains(key, StringComparer.OrdinalIgnoreCase) ||
            index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
            throw new ArgumentException($"Invalid or incomplete option: {key}");
        result[key] = args[++index];
    }
    return result;
}

static void PrintCapability(Capability capability)
{
    Console.WriteLine($"{capability.Name} ({capability.CommandType})");
    Console.WriteLine($"Module: {capability.Module?.Name ?? "No module"} {capability.Module?.Version}");
    Console.WriteLine($"Discovered: {capability.DiscoveredAt:O}");
    foreach (var set in capability.ParameterSets)
    {
        Console.WriteLine($"  Parameter set: {set.Name}");
        foreach (var parameter in set.Parameters)
        {
            var mandatory = parameter.Mandatory ? " mandatory" : "";
            var aliases = parameter.Aliases.Length == 0 ? "" : $" aliases: {string.Join(", ", parameter.Aliases)}";
            Console.WriteLine($"    -{parameter.Name} : {parameter.Type}{mandatory}{aliases}");
        }
    }
}

static void PrintWarnings(CapabilityCatalog catalog)
{
    foreach (var warning in catalog.Warnings)
        Console.Error.WriteLine($"Warning: {warning}");
}

static int Usage()
{
    Console.Error.WriteLine("""
    Usage:
      psi scan <output.json> [pwsh-executable]
      psi refresh <catalog.json> [pwsh-executable]
      psi search <query> [--catalog <path>] [--module <name>] [--type <command-type>]
      psi inspect <command-name> [--catalog <path>] [--module <name>]
      psi validate <request.json> [catalog.json]

    Search and inspect use ./psi-catalog.json unless --catalog is supplied.
    Validate reads a structured JSON request and never executes its command.
    """);
    return 2;
}