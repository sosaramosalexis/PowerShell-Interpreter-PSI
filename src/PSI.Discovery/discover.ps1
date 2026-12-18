$ErrorActionPreference = 'Stop'
# Discovery communicates with PSI through machine-readable JSON only.
if ($PSStyle) { $PSStyle.OutputRendering = 'PlainText' }
Import-Module Microsoft.PowerShell.Utility -ErrorAction Stop
Import-Module Microsoft.PowerShell.Management -ErrorAction Stop
$PSModuleAutoLoadingPreference = 'None'
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$warnings = [System.Collections.Generic.List[string]]::new()
$commands = [System.Collections.Generic.List[object]]::new()
try {
    $items = Get-Command -All -CommandType Cmdlet,Function,Alias -ErrorAction Stop
    foreach ($cmd in $items) {
        try {
            $sets = @()
            if ($cmd.CommandType -ne 'Alias') {
                foreach ($set in $cmd.ParameterSets) {
                    $parameters = @(
                        foreach ($p in $set.Parameters) {
                            @{
                                name = $p.Name
                                type = $p.ParameterType.FullName
                                mandatory = $p.IsMandatory
                                aliases = @($p.Aliases)
                            }
                        }
                    )
                    $sets += @{ name = $set.Name; parameters = $parameters }
                }
            }
            $module = $null
            if ($cmd.Module) {
                $module = @{ name = $cmd.Module.Name; version = $cmd.Module.Version.ToString() }
            }
            $commands.Add(@{
                name = $cmd.Name
                commandType = $cmd.CommandType.ToString()
                module = $module
                parameterSets = @($sets)
                discoverySource = 'LocalRuntime'
                discoveredAt = [DateTimeOffset]::UtcNow.ToString('o')
            })
        } catch {
            $warnings.Add("Metadata unavailable for $($cmd.Name): $($_.Exception.Message)")
        }
    }
} catch {
    $warnings.Add("Command enumeration failed: $($_.Exception.Message)")
}
$catalog = @{
    schemaVersion = '1.0'
    runtime = @{
        edition = $PSVersionTable.PSEdition
        version = $PSVersionTable.PSVersion.ToString()
        platform = [System.Runtime.InteropServices.RuntimeInformation]::OSDescription
        executable = (Get-Process -Id $PID).Path
    }
    createdAt = [DateTimeOffset]::UtcNow.ToString('o')
    isComplete = ($warnings.Count -eq 0)
    capabilities = @($commands.ToArray())
    warnings = @($warnings.ToArray())
}
[Console]::Out.WriteLine(($catalog | ConvertTo-Json -Depth 20 -Compress))
