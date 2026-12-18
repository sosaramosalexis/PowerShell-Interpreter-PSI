namespace PSI.Core.Models;

public sealed record RuntimeInfo(string Edition, string Version, string Platform, string Executable);
public sealed record ParameterInfo(string Name, string Type, bool Mandatory, string[] Aliases);
public sealed record ParameterSet(string Name, ParameterInfo[] Parameters);
public sealed record ModuleInfo(string Name, string Version);
public sealed record Capability(
    string Name,
    string CommandType,
    ModuleInfo? Module,
    ParameterSet[] ParameterSets,
    string DiscoverySource,
    DateTimeOffset DiscoveredAt);
public sealed record CapabilityCatalog(
    string SchemaVersion,
    RuntimeInfo Runtime,
    DateTimeOffset CreatedAt,
    bool IsComplete,
    Capability[] Capabilities,
    string[] Warnings);
