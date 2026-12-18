# Repository working instructions

## Product mission is authoritative

Before proposing architecture changes, checkpoints, tests, or features, read [docs/PRODUCT-MISSION.md](docs/PRODUCT-MISSION.md). It is the authoritative product-purpose, scope, and prioritization reference for this repository. Keep it aligned with the README and architecture docs.

## What we are building

PSI is a focused administrative task interpreter used behind OpenCode (initially in Kaismo). The administrator describes an outcome in natural language; OpenCode hands the intent to PSI; PSI resolves and validates a supported administrative task and creates a structured operation; Executioner independently enforces trust, policy, and controlled PowerShell execution; Reporter records correlated, verifiable events and results.

The purpose includes materially reducing repetitive model context/reasoning and token use for recurring administrative work. Do not claim zero-token operation.

PSI is not intended to understand every PowerShell command globally, nor is it a static alias-to-cmdlet dictionary. Build a deliberate, extensible catalog of high-value administrative tasks, backed by PowerShell capability discovery and version/parameter metadata. Initial priorities are Microsoft Entra ID, Microsoft 365 / Exchange Online, and selected Windows Server / Active Directory tasks.

## Architecture boundaries

- **OpenCode/client:** conversational interface, orchestration, clarification and result presentation.
- **PSI:** intent interpretation, task/capability resolution, compatibility and argument validation, risk metadata, structured operation planning. No privileged live execution and no secrets.
- **Executioner:** trusted caller/tenant binding, protected credentials/connections, independent authorization and policy enforcement, approvals, controlled PowerShell execution.
- **Reporter:** correlated audit events and verifiable outcomes. No authorization or execution.

Never collapse these roles. PSI validation is not authorization. Executioner must not blindly trust PSI. Never put raw credentials or access tokens into model context or PSI logs.

## Scope and checkpoint discipline

- Prioritize end-to-end product milestones over accumulating checkpoint numbers.
- Every checkpoint must map to a distinct product requirement, integration contract, meaningful safety property, or demonstrated defect.
- Do not create repetitive micro-checkpoints for trivial variations after a property has adequate representative coverage.
- After the current adapter robustness tranche, perform a coverage review and move toward task catalog/interpreter and OpenCode integration work unless a concrete defect or uncovered risk justifies more hardening.
- Keep fake-transport tests clearly distinguished from live execution. Never imply that tenant connectivity or privileged execution exists unless implemented and verified.
- A green test workflow is evidence for that commit and those tests only; it is not proof of production readiness.
- Preserve the repository's branch/PR rules: do not merge PR #1 or modify `main` without explicit user approval.
- Continue cross-platform validation on Ubuntu and Windows for applicable changes, inspect individual jobs, and do not advance a checkpoint without PASS on both systems.
