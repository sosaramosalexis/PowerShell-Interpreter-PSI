# PSI Product Mission and Scope

## Mission

PowerShell Interpreter (PSI) exists to turn plain-language administrative intent into validated, structured PowerShell operations that a separate, controlled execution service can carry out and report.

The product is designed to sit behind an AI coding/agent interface such as OpenCode. The administrator describes the task; the client hands the request to PSI; PSI understands the intent and prepares the correct operation; Executioner independently enforces trust, policy, and execution controls; Reporter preserves the result and its audit trail.

The goal is to reduce repeated model reasoning, prompt/context overhead, and token consumption for routine administration—not to eliminate all model usage or claim zero-token operation.

## The product we are building

PSI is **not** intended to teach an AI the entirety of PowerShell, index every command ever published, or become a universal PowerShell shell. It is a focused administrative task interpreter with an extensible capability catalog.

It should reliably understand the administrative jobs the product intends to support, discover the PowerShell capabilities and metadata needed for those jobs, resolve natural variations in how people ask for them, validate the resulting operation, and produce a stable handoff.

The system must not be a brittle collection of phrase-to-command aliases. Aliases and synonyms can help resolution, but the interpreter must reason over task intent, supported task definitions, capability metadata, parameters, target context, dependencies, risk, and policy requirements. If a request is ambiguous or outside the supported scope, it must ask for clarification or reject it safely rather than guessing.

## Intended workflow

```text
Administrator
    |
    | natural-language administrative request
    v
OpenCode / client
    |  lightweight orchestration and user interaction
    v
PSI — Interpreter (the brain)
    |  resolve task intent
    |  discover/select supported PowerShell capabilities
    |  validate arguments, dependencies, target and risk
    |  produce a versioned structured operation
    v
Executioner — independent execution boundary
    |  establish trusted identity and tenant context
    |  retrieve/use protected credentials and connections
    |  independently enforce policy, permissions and approvals
    |  execute approved PowerShell operation in controlled runtime
    v
Reporter — audit and results
    |  correlate request, decision and execution events
    |  preserve verifiable outcome and audit evidence
    v
OpenCode / client
    |
    v
Administrator receives concise result and relevant details
```

This is a handoff pipeline, not one blended agent. Each component has a distinct contract and trust boundary.

## Component responsibilities

### OpenCode / client

- Provides the conversational interface and receives the administrator's request.
- Calls PSI through a stable integration interface.
- Presents clarification questions, approval requests, and results.
- Should not need to repeatedly rediscover command syntax, module documentation, or routine procedures when PSI already has the supported task definition.
- Must not receive or store privileged secrets merely to pass them through the conversation.

### PSI — interpreter and planner

- Understand the requested administrative outcome, not just exact phrases.
- Resolve supported tasks, synonyms, entities, and required context.
- Use a curated, extensible task catalog backed by discovered PowerShell command/module metadata.
- Select appropriate commands and parameter sets for the detected environment and installed module versions.
- Validate required arguments, types, dependencies, compatibility, target context, and operation risk.
- Reject unsupported, ambiguous, malformed, or unsafe requests; request missing information when needed.
- Produce a versioned, structured operation plan and correlation identifier.
- Never hold privileged credentials or perform live privileged execution.
- Never treat interpretation or a successful validation as authorization.

### Executioner — controlled executor

- Independently authenticate or bind trusted caller, tenant, and target context.
- Keep credentials, access tokens, and connection material in an appropriate protected credential boundary, not in prompts or PSI logs.
- Independently enforce authorization, least privilege, policy, approval requirements, and execution constraints. Do not blindly trust a PSI decision.
- Select and manage the approved PowerShell runtime and service connections.
- Execute only structured, validated, policy-approved operations through controlled adapters—not arbitrary untrusted script text.
- Return normalized, correlated outcomes and safe error details.

### Reporter — audit and result layer

- Receive verifiable events from PSI and Executioner.
- Correlate interpretation, policy, approval, execution, and result records.
- Preserve who/what/where/when/outcome evidence, subject to privacy and retention policy.
- Distinguish requested, planned, denied, approved, started, completed, failed, and cancelled states.
- Never authorize or execute operations.

## Initial product scope: high-value administrative tasks

The first catalog should prioritize recurring tasks that currently require repetitive manual steps or extensive agent context. Initial focus:

### Microsoft Entra ID

- User lookup and account status.
- Password reset.
- Revoke sessions / sign-in session controls where supported and authorized.
- MFA methods review and supported reset/re-registration workflows.
- Block and unblock sign-in.
- Sign-in log lookup and filtering.

### Microsoft 365 / Exchange Online

- Message trace search and filtering.
- Mailbox and recipient lookups.
- Common mail-flow troubleshooting queries.
- Selected mailbox and mail-flow administrative tasks as their permissions and safety requirements are defined.

### Microsoft 365 administration

- Tenant, user, license, and service information lookups.
- Common account and service administration tasks exposed through supported PowerShell modules or service APIs.

### Windows Server / Active Directory

- User and group lookups and routine account administration.
- Selected service, server, and directory health/administration tasks.

This list defines direction, not a claim that these operations are already implemented. Each task must be explicitly cataloged, tested, permissioned, and documented before it is represented as supported.

## Capability discovery versus task intelligence

PSI should use PowerShell discovery to understand what is available, including command names, modules, module versions, parameter sets, parameter types, aliases, help metadata, and platform compatibility.

However, raw discovery is not the product experience by itself. A discovered cmdlet is only a capability candidate. The task catalog maps an administrator's desired outcome to one or more supported capabilities and defines:

- Natural-language names, synonyms, and required entities.
- Required and optional inputs, validation rules, and safe defaults.
- Supported module/runtime versions and compatibility constraints.
- Required identity scopes/roles and target context.
- Risk classification, confirmation/approval requirements, and reversibility.
- Expected outputs, safe error mapping, and reporting events.
- Tests proving the task's behavior without and, when approved, with controlled execution.

This avoids hardcoding a global list of aliases while keeping the supported surface deliberate and maintainable as Microsoft modules evolve.

## Token-efficiency objective

A primary product benefit is reducing the repeated context and reasoning OpenCode needs for routine administrative work.

PSI should move reusable knowledge—task definitions, command selection, parameter metadata, validation rules, and operation construction—into deterministic software and versioned catalogs wherever practical. OpenCode should send a compact intent/context request and receive a compact structured plan or result.

Measure this benefit rather than merely claiming it. For representative tasks, compare the baseline workflow with the PSI-assisted workflow using:
- Input and output tokens consumed by the client/model.
- Number of model turns and tool round trips.
- Time from request to validated plan and completed operation.
- Clarification/error rate and task success rate.
- Safety outcomes, including denied operations and prevented mis-targeting.

The goal is materially lower token and context consumption while preserving correctness, transparency, and safety. Do not optimize token count by removing required validation, authorization, approval, or audit controls.

## Productization and commercial direction

The intended outcome is a reusable administrative automation solution that can be integrated into Kaismo/OpenCode and potentially packaged for other organizations.

Product requirements therefore include:
- Stable, versioned APIs and component contracts.
- Installable and maintainable components with clear configuration boundaries.
- Secure credential and tenant-connection management.
- Extensible task packs/catalogs for supported platforms.
- Clear setup, update, backup, recovery, and operational documentation.
- Role-based access, approval controls, audit retention, and safe defaults.
- Predictable results and clear explanations when a task is unsupported.
- A user experience simpler than navigating multiple admin portals and Telegram menus, without hiding important confirmations or consequences.

Commercial readiness is a later milestone. Do not market a task, connector, security control, or execution capability as available until it is implemented and validated.

## Non-goals and guardrails

- Not a universal natural-language interface for every PowerShell command.
- Not a static alias dictionary as the primary interpretation mechanism.
- Not a replacement for PowerShell, Microsoft admin portals, or the underlying service APIs.
- Not a GUI automation system dependent on changing portal layouts.
- Not an unrestricted remote shell or arbitrary script execution endpoint.
- Not a credential/token store inside PSI or the language-model conversation.
- Not a system where PSI alone grants permission to execute.
- Not a claim that current fake-transport tests demonstrate live tenant connectivity or real administrative execution.

Prefer supported PowerShell modules and stable service interfaces over brittle UI navigation. Because modules and service APIs evolve, discovery, version awareness, compatibility tests, and task-specific validation are essential.

## Development decision rule

Every proposed feature, checkpoint, and test should answer:

1. Which real administrative task, integration contract, safety property, or operational requirement does this advance?
2. Does it close a demonstrated gap, or duplicate coverage already proven?
3. Does it move the system toward an end-to-end OpenCode → PSI → Executioner → Reporter workflow?
4. Is its scope and completion criterion measurable?
5. Does it preserve independent authorization, protected credentials, least privilege, and auditability?

Do not create an endless sequence of near-identical micro-checkpoints. Once a safety property has adequate representative coverage, document the evidence and move to the next product milestone. Add further tests when they cover a distinct risk, fix a defect, or protect a meaningful contract.

## Product milestones

1. **Foundation and contract hardening:** reliable interpretation models, structured operation protocol, independent execution boundary, correlation, safe errors, cancellation, and representative failure recovery.
2. **Task catalog and interpreter quality:** define the initial Entra ID and Microsoft 365 task packs; support natural phrasing, synonyms, clarification, capability/version resolution, and argument validation.
3. **OpenCode integration:** expose a compact, stable tool/API contract and demonstrate a complete request/plan/result round trip with no secrets in model context.
4. **Executioner operational integration:** protected credentials, tenant connections, independent policy and approvals, controlled PowerShell runtime, and the first approved live administrative tasks.
5. **Reporter end-to-end audit:** correlated, verifiable events across the complete lifecycle and useful concise reports to the client.
6. **Productization:** deployment, configuration, upgrades, monitoring, security review, documentation, supportability, and measured token/time improvements.

A milestone is complete only when its stated acceptance criteria are implemented and verified. A green unit-test workflow alone does not mean live tenant administration is ready.

## Current-state honesty

The repository's existing implementation and checkpoint records define what is actually implemented. The architecture and product mission above describe the intended destination. At the current foundation stage, protocol and adapter tests use fake transports; they do not prove live PowerShell execution, Microsoft tenant connectivity, credential acquisition, or completed OpenCode integration. Keep these distinctions explicit in documentation, dashboards, and product claims.
