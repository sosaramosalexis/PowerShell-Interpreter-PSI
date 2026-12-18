# PSI Architecture

## 1. Purpose

PowerShell Interpreter (PSI) is a reusable interpretation and capability-intelligence layer for the PowerShell ecosystem. It discovers what a PowerShell environment can do, describes those capabilities in a normalized form, validates proposed operations, and produces structured plans for a separate execution boundary.

PSI is independent of any particular application or product.

## 2. Architectural boundaries

PSI should not collapse all responsibilities into one process or trust boundary. The following components have distinct responsibilities and may be deployed together or separately.

| Component | Responsibility | Must not become |
|---|---|---|
| Client / interface | Collect user intent and display results | A source of authorization |
| PSI core | Discover, catalog, interpret, validate, and plan PowerShell operations | A privileged executor |
| Tenant / identity connector | Establish caller and target context; expose identity and tenant metadata | A policy bypass |
| Policy / authorization layer | Decide whether the identified caller may perform the requested action | A natural-language guess |
| Executioner | Enforce execution policy, approval, isolation, and controlled handoff | An unrestricted shell proxy |
| PowerShell runtime | Parse and execute PowerShell according to its language/runtime semantics | A capability catalog |
| Provider / service | Perform the underlying administrative operation | A substitute for caller authorization |

A deployment may combine components physically, but their contracts and responsibilities should remain distinct.

## 3. Logical architecture

```text
                    CLIENT / USER
                          |
                          v
                 PSI Public Interface
                          |
             +------------+-------------+
             |                          |
             v                          v
      Request Resolver           Capability Catalog
             |                          ^
             v                          |
       Intent Normalizer         Discovery Providers
             |                    - local runtime
             v                    - installed modules
       Plan Validator             - registered sources
             |
             v
       Structured Operation Plan
             |
       +-----+--------------------+
       |                          |
       v                          v
 Tenant / Identity           Policy / Approval
 Connector                   (deployment-owned)
       |                          |
       +------------+-------------+
                    |
                    v
                Executioner
                    |
                    v
            PowerShell Runtime
                    |
                    v
          Modules / Service APIs
                    |
                    v
         Administrative Providers
                    |
                    v
         Structured Execution Result
                    |
                    v
              Result Reporter
                    |
                    v
                 CLIENT
```

The result reporter may be implemented by PSI or the integrating application. The contract should allow either arrangement.

## 4. PSI core subsystems

### 4.1 Discovery

Discovery adapters inspect configured PowerShell environments and sources. A local discovery pass should capture the actual installed command surface, including command type, module, module version, parameter metadata, parameter sets, aliases, help metadata, and compatibility information where available.

Discovery should be repeatable and safe. It should not execute administrative commands merely to enumerate metadata.

### 4.2 Catalog

The catalog stores normalized capability records with provenance:

- Discovery source and timestamp.
- PowerShell edition and version.
- Operating system / platform information where relevant.
- Module name and version.
- Command name and type.
- Parameter sets and type metadata.
- Availability status (for example: installed locally, indexed remotely, unavailable, or stale).
- Documentation references and known constraints.

Catalog entries are descriptive metadata, not executable permissions.

### 4.3 Request resolver

The resolver maps a request to one or more candidate capabilities. It should support deterministic aliases and explicit operation identifiers first. Optional language-model assistance may propose a candidate for ambiguous natural-language requests, but the proposal must be checked by PSI and the deployment's policy layer.

### 4.4 Intent normalizer

Normalize a resolved request into a stable, versioned representation. A conceptual plan may contain:

- operation_id
- target_context
- arguments
- required_capabilities
- dependencies
- risk_class
- approval_requirement
- correlation_id
- catalog_provenance

The schema must distinguish user-supplied values from values obtained from trusted identity or tenant context. A client must not be able to assert its own trusted identity merely by placing a username or tenant identifier in the request body.

### 4.5 Plan validator

Validate the operation identifier, argument names, types, parameter-set compatibility, required dependencies, and target context. Reject unknown or ambiguous operations. Validation is not authorization; the plan must still pass the deployment's policy and approval controls.

### 4.6 Integration API

Expose a documented, versioned interface for clients and execution adapters. Prefer structured requests and responses over passing free-form scripts between components. Define stable error categories for invalid requests, unresolved intent, missing capabilities, incompatible runtime, policy denial, approval required, and execution failure.

## 5. Tenant and identity integration

Tenant and identity integration is a separate boundary from PowerShell interpretation.

A connector may provide:
- Authenticated principal identity.
- Tenant or directory context.
- Authentication method and token metadata (never raw secrets in PSI logs).
- Granted roles, scopes, and relevant claims.
- Target environment and connection state.

The connector must establish these facts through a trusted authentication flow. PSI must not treat caller-supplied identity strings as proof of identity. Tenant selection, token acquisition, consent, credential storage, and token renewal belong to the connector or its host.

A capability's metadata may describe known permission requirements, but the connector and policy layer determine the permissions actually present and whether they are sufficient.

## 6. Executioner integration

The Executioner is the controlled handoff to a PowerShell runtime. It receives a validated operation plan, checks the deployment's policy and approval state, and executes only within its configured authority.

Recommended controls:
- Explicit operation allowlists or policy rules.
- Caller, tenant, and target binding.
- Risk classification and human approval for sensitive changes.
- Constrained parameter binding.
- Runtime isolation and resource limits appropriate to the deployment.
- Timeouts and cancellation.
- Structured output and error handling.
- Correlation IDs and audit events.
- No automatic fallback from a denied operation to arbitrary script execution.

Do not assume that quoting or escaping a string makes arbitrary PowerShell safe. Avoid constructing scripts by concatenating untrusted input. Prefer typed parameter binding and registered operations.

## 7. PowerShell runtime and providers

The PowerShell runtime remains the authority for PowerShell language behavior. PSI may discover and describe commands, but the runtime determines whether a command is available and executes it.

Providers may include built-in PowerShell commands and installed modules for Microsoft Graph, Entra, Exchange Online, Azure, Active Directory, and other ecosystems. Availability depends on installation, version, platform, authentication, licensing, and network access.

A provider integration should declare its dependencies, supported runtime versions, authentication expectations, permission metadata, and tested operations.

## 8. Security model and trust boundaries

Treat every boundary crossing as a checkpoint:

1. **Ingress:** authenticate the client and validate the request envelope.
2. **Interpretation:** resolve only known or explicitly registered capabilities.
3. **Validation:** verify arguments, types, dependencies, and target context.
4. **Identity binding:** obtain principal and tenant context from trusted connectors.
5. **Authorization:** evaluate policy, roles/scopes, risk, and approval requirements.
6. **Execution:** enforce the approved operation in a constrained runtime.
7. **Result handling:** sanitize outputs, protect secrets, record audit metadata, and return a correlated result.

Each checkpoint should produce an explicit outcome such as allow, deny, hold-for-approval, or error. A failure must not silently skip a checkpoint.

Never place access tokens, client secrets, certificates, passwords, or other credentials in the capability catalog, operation plan, or ordinary logs. Store and handle secrets through the deployment's approved secret-management mechanism.

## 9. Optional AI integration

AI is optional and replaceable. It may assist with natural-language resolution when deterministic matching is insufficient. It must return a structured proposal, not execute commands, acquire credentials, select an untrusted tenant, or override policy.

The PSI core should support deterministic operation by explicit IDs, aliases, and validated parameters without requiring an external model API. This keeps routine interpretation local and avoids mandatory token consumption.

## 10. Completeness strategy

“Support all of PowerShell” should be pursued through extensible discovery, metadata normalization, and provider adapters—not by manually embedding every command in PSI.

Coverage has several distinct meanings and must be reported separately:

- Language/runtime knowledge.
- Commands documented in the catalog.
- Commands discovered in the current local environment.
- Commands available in a selected remote or indexed source.
- Commands tested with PSI's planning and validation.
- Commands approved for execution by a particular deployment.

A command being documented or discoverable does not mean it is installed, compatible, authenticated, licensed, safe, or authorized.

## 11. Suggested implementation stages

1. **Contracts first:** define request, capability, operation-plan, error, and result schemas.
2. **Local discovery prototype:** inspect a selected PowerShell runtime and export command/module metadata.
3. **Catalog:** normalize, version, search, and refresh discovered metadata.
4. **Deterministic resolver:** support explicit operation IDs, names, aliases, and typed arguments.
5. **Validation:** verify parameters, parameter sets, dependencies, and compatibility.
6. **Execution adapter contract:** hand validated plans to a mock Executioner; do not connect to live tenants yet.
7. **Security tests:** cover unknown commands, malformed arguments, spoofed identity, wrong tenant, missing permissions, denied approvals, secret leakage, and execution timeouts.
8. **Provider integrations:** add and test modules incrementally, documenting exact prerequisites.
9. **Optional AI resolver:** add only after deterministic paths and validation are reliable.
10. **Compatibility and release process:** publish supported runtime/module matrices, versioned schemas, and reproducible tests.

## 12. Non-goals

- Reimplementing the PowerShell language parser or runtime.
- Automatically granting tenant access or permissions.
- Treating every discovered command as safe to execute.
- Running arbitrary scripts because a natural-language request appears to ask for them.
- Requiring a paid AI API for routine operations.
- Assuming every Microsoft service API is free, unthrottled, or available under every tenant license.

## 13. Current status

The repository currently implements local PowerShell discovery, versioned catalog persistence and search, command inspection, and deterministic validation of structured command requests against discovered parameter metadata. Validation produces a normalized operation description only; it does not authenticate callers, authorize operations, request approval, or execute PowerShell.

Tenant/identity connectors, deployment policy enforcement, and a controlled Executioner remain future stages. Each implementation stage must be validated with tests and documented support matrices.
