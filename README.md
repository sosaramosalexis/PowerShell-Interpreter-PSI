# PowerShell Interpreter (PSI)

**PowerShell Interpreter (PSI)** is an independent, open-source project for discovering, cataloging, understanding, and preparing PowerShell capabilities for controlled execution.

PSI is intended to sit between a user-facing interface or automation client and an execution layer. It helps a client understand what PowerShell operations are available, what inputs they require, what dependencies and permissions may apply, and how a request can be represented as a structured operation.

PSI is not tied to a particular application, tenant, identity provider, execution service, or user interface.

> **Product mission:** PSI is a focused administrative task interpreter for OpenCode—not a universal PowerShell command dictionary. Read the authoritative [Product Mission and Scope](docs/PRODUCT-MISSION.md) before planning implementation or checkpoints. Repository working rules are in [AGENTS.md](AGENTS.md).

## Public project status dashboard

PSI has a public, read-only project dashboard that brings development progress and cross-platform CI results into one view:

**[Open the PSI Project Status Dashboard](https://sosaramosalexis.github.io/PowerShell-Interpreter-PSI-/)**

The dashboard reads public GitHub repository and Actions data, matches workflow runs to the exact current development commit, and displays individual Ubuntu and Windows job results. It refreshes automatically and does not require a visitor to sign in.

Implementation and reuse reference: [Public Project Dashboard Guide](docs/PUBLIC-PROJECT-DASHBOARD.md). The guide explains the page architecture, GitHub API data flow, exact-SHA validation, GitHub Pages setup, security considerations, and how to adapt the pattern for other repositories.

Dashboard source: [index.html on the public-dashboard branch](https://github.com/sosaramosalexis/PowerShell-Interpreter-PSI-/blob/public-dashboard/index.html).

## Project goals

- Build a broad, extensible knowledge layer for the PowerShell ecosystem.
- Discover PowerShell commands, functions, modules, parameters, types, and metadata from available installations and sources.
- Normalize discovered capabilities into searchable, machine-readable records.
- Translate requests into structured intents and operation plans.
- Validate operation names, arguments, types, dependencies, and compatibility before execution is requested.
- Expose stable interfaces that different clients, tenant connectors, and execution backends can integrate with.
- Keep interpretation separate from identity, authorization, and execution.

## What PSI is — and is not

PSI is a capability-discovery and interpretation layer around PowerShell. It does not replace the PowerShell language parser, engine, host, or runtime. Actual PowerShell semantics and command execution remain the responsibility of the PowerShell runtime.

PSI should aim for comprehensive coverage through discovery and extensible catalogs rather than attempting to hard-code or bundle every command in existence. The available command surface depends on the PowerShell edition/version, operating system, installed modules, module versions, and the sources configured for discovery.

PSI does not automatically grant access to a tenant or make an operation permissible. Knowing that a command exists is not authorization to run it.

## Conceptual flow

```text
User / Client / Agent
        |
        v
PowerShell Interpreter (PSI)
  - request interpretation
  - capability discovery and catalog
  - parameter and type validation
  - operation-plan generation
        |
        +--------------------+
        |                    |
        v                    v
Tenant / Identity        Executioner
Connector               - policy enforcement
- tenant context        - approval gates
- identity context      - execution controls
- available scopes      - audit boundary
        |                    |
        +---------+----------+
                  |
                  v
          PowerShell Runtime
                  |
                  v
       PowerShell modules / providers
                  |
                  v
    Microsoft Graph, Entra, Exchange,
    Azure, Active Directory, and others
```

The diagram describes integration boundaries, not a requirement that every deployment use the same products. A deployment may provide different identity connectors, executioners, providers, and PowerShell runtimes.

## Core responsibilities

### 1. Capability discovery

Discover commands and metadata from configured PowerShell installations and module sources. Capture, where available:

- Command name, command type, and module.
- Module name, version, source, and compatibility information.
- Parameters, parameter sets, aliases, mandatory status, and accepted types.
- Help and synopsis metadata.
- Required modules and other declared dependencies.
- Platform and PowerShell-version constraints.

Discovery must distinguish locally installed capabilities from remotely documented or otherwise indexed capabilities. A catalog entry does not imply that the command is installed or executable in the current environment.

### 2. Capability catalog

Normalize discovered metadata into versioned, searchable records. Preserve source and discovery timestamps so consumers can determine where a capability came from and whether it is available in the current runtime.

### 3. Request interpretation

Resolve a user or client request into a structured intent. Interpretation may use deterministic matching, aliases, metadata, and optionally an AI-assisted resolver. Any AI-produced result is an untrusted proposal until PSI validates it against the catalog and the caller's policy.

### 4. Operation planning and validation

Produce a structured plan containing the intended operation, arguments, required capabilities, dependencies, target context, and risk/approval metadata. Validate structure and parameter types before handing the plan to an execution layer.

### 5. Integration contracts

Provide documented, versioned contracts for clients, tenant/identity connectors, and execution backends. Keep those contracts independent of any one host application.

## Recommended first implementation milestone: PowerShell discovery

The first implementation priority should be a reliable **local PowerShell capability discovery engine**. PSI should learn what is actually available in a selected PowerShell environment before attempting broad natural-language interpretation or live administrative execution.

The initial discovery prototype should:

1. Detect the PowerShell edition, version, executable, operating system, and runtime environment.
2. Enumerate available commands using PowerShell's command-discovery facilities, including cmdlets, functions, aliases, scripts, and applications where appropriate.
3. Enumerate installed and discoverable modules, recording module name, version, path, source, and compatibility metadata where available.
4. Capture command metadata, including command type, module ownership, parameter sets, parameter names, aliases, mandatory status, accepted types, and help/synopsis information where available.
5. Preserve provenance and distinguish commands that are installed locally from commands that are merely documented or discovered from an external index.
6. Export normalized records to a versioned machine-readable format, initially JSON.
7. Support repeatable scans and catalog refreshes without executing administrative operations.
8. Report discovery errors and incomplete metadata explicitly rather than silently treating partial results as complete.

### Initial deliverables

- A PowerShell discovery script or module that can inspect a selected local runtime.
- A documented JSON schema for discovered modules and commands.
- A sample catalog generated from a clean, reproducible test environment.
- Tests for missing modules, duplicate command names, multiple module versions, incomplete help metadata, and platform/runtime differences.
- A short report showing what was discovered, what could not be discovered, and the environment used.

### Scope boundaries for the first milestone

Do not connect to a live tenant, acquire tenant credentials, or execute administrative changes in this milestone. Do not build arbitrary script execution or an AI agent yet. The first goal is trustworthy discovery and catalog data.

This milestone creates the factual foundation for later deterministic request resolution, parameter validation, tenant/identity integration, and a separately controlled Executioner.

## Current implementation

The current foundation includes a .NET 8 core, local PowerShell 7 discovery, command and parameter metadata extraction, versioned JSON catalogs, and a cross-platform GitHub Actions build. The CLI supports scanning, safe catalog refresh, search, and command inspection.

### CLI quick start

Run these commands from the repository root:

```powershell
# Discover the current PowerShell environment and export a JSON snapshot
dotnet run --project src/PSI.CLI -- scan ./artifacts/catalog.json

# Refresh the default persistent catalog (only a complete scan replaces it)
dotnet run --project src/PSI.CLI -- refresh ./psi-catalog.json

# Search command names and module names
dotnet run --project src/PSI.CLI -- search Get- --catalog ./psi-catalog.json

# Filter by module and command type
dotnet run --project src/PSI.CLI -- search service --module Microsoft.PowerShell.Management --type Cmdlet

# Inspect parameter sets, types, aliases, and mandatory flags
dotnet run --project src/PSI.CLI -- inspect Get-Service --catalog ./psi-catalog.json
```

Search and inspect default to `./psi-catalog.json` when `--catalog` is omitted. These commands read catalog metadata; they do not execute the inspected PowerShell commands.

### Validate a structured request

Create a JSON request file. Argument values are JSON values, and parameter names may use their discovered aliases.

```json
{
  "commandName": "Get-Service",
  "moduleName": "Microsoft.PowerShell.Management",
  "parameterSetName": "Name",
  "arguments": {
    "Name": "Spooler"
  }
}
```

Validate it against a previously generated catalog:

```powershell
dotnet run --project src/PSI.CLI -- validate ./request.json ./psi-catalog.json
```

A successful result contains a normalized operation with canonical parameter names. A failed result contains structured issue codes such as `CommandNotFound`, `UnknownParameter`, `MissingRequiredParameter`, `ParameterTypeMismatch`, or `ParameterSetAmbiguous`. PSI does not invoke the command. Custom PowerShell types that PSI cannot safely infer are not rejected based on guessed type rules; the runtime remains authoritative for final binding.

Validation is not authorization, approval, or execution. A valid operation must still pass the integrating deployment's identity, policy, and execution controls.


## Security principles

- **Separation of concerns:** interpretation, identity, authorization, and execution are separate responsibilities.
- **Deny by default:** an unknown, invalid, or unauthorized operation must not be executed.
- **No implicit shell access:** interpreting a request must not silently become unrestricted script or shell execution.
- **Explicit authorization:** the execution layer enforces caller identity, tenant context, roles/scopes, policy, and approval requirements.
- **Least privilege:** connectors and execution services receive only the permissions needed for their configured operations.
- **Auditable handoff:** operation plans and execution outcomes should carry correlation identifiers and sufficient metadata for audit.
- **Secret hygiene:** credentials, tokens, certificates, and tenant secrets must not be stored in the capability catalog or emitted in logs.
- **Safe failure:** missing metadata, unavailable modules, policy errors, and validation failures must stop the operation rather than bypass controls.

PSI can describe the permissions a command appears to require, but it cannot independently prove that a caller is authorized. The identity and execution layers must make that decision.

## Extensibility

PSI should support providers and adapters for different PowerShell environments and administrative ecosystems, including (where installed, licensed, and configured):

- PowerShell built-in commands and modules.
- Microsoft Graph PowerShell SDK.
- Microsoft Entra and Microsoft 365 administration modules.
- Exchange Online PowerShell.
- Azure PowerShell.
- Active Directory PowerShell.
- Community and organization-specific modules.
- Custom functions and scripts exposed through explicitly registered capability definitions.

The list is illustrative, not a promise that every module is bundled, supported, or available in every environment.

## Runtime and cost model

The core discovery, catalog, matching, and validation functions should be usable locally without requiring a paid AI API. Optional AI-assisted interpretation must remain replaceable and must never be required for deterministic operations.

Actual runtime requirements and resource consumption depend on the installed PowerShell environment, module set, catalog size, and deployment model.

## Project status

The discovery and catalog foundation is under active development on the `phase-1-foundation` branch. Request interpretation, structured validation, tenant/identity connectors, authorization policy, and controlled execution are future milestones and are not implemented yet.

Implementation status, supported versions, installation instructions, and tested integrations should be updated as they become available.

## License

No license has been declared yet. Until a license file is added, the repository being public does not by itself grant general permission to reuse, modify, or redistribute its contents. Choose and add an explicit open-source license before advertising PSI as licensed for unrestricted community reuse.
