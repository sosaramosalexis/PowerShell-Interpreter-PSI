# Local discovery

Requirements: .NET 8 SDK and PowerShell 7 (pwsh) installed.

From the repository root:

```sh
dotnet run --project src/PSI.CLI -- scan artifacts/catalog.json
```

Optionally supply an explicit pwsh executable path as the last argument.
The scan uses a fixed embedded script with no profile and disables module
autoloading. It enumerates commands available in the fresh session, not every
installed module. It does not connect to tenants or execute discovered commands.
Aliases are recorded without parameter sets. Missing metadata is reported as
warnings; incomplete scans exit with status 1 but still export the catalog.
Errors starting PowerShell or writing the file also return status 1.
Invalid CLI usage returns 2.

The executable argument selects a local trusted PowerShell binary; do not accept
it from untrusted callers. Module discovery and broader installed-module metadata
are future checkpoints. Discovery is not authorization.
