# Executioner integration contract

## Status

This document defines the first version of the boundary between PSI and a separately deployable Executioner. It is a protocol specification, not an executable adapter. The repository still has no live PowerShell executor, remote transport, tenant connector, or privileged command execution.

## Responsibilities

- **PSI** discovers capabilities, resolves and validates structured requests, and produces an immutable `ValidatedOperation`.
- **The trusted host** authenticates the caller and establishes the target environment. Caller identity and target context must not be trusted merely because they appear in user-controlled JSON.
- **The Executioner** independently enforces its configured execution policy, approval requirements, target binding, runtime isolation, resource limits, and final parameter binding before invoking PowerShell.
- **PowerShell** remains the authority for runtime command and language semantics.

The current `IOperationAuthorizer` is a PSI-side authorization gate. It does not replace the Executioner's final enforcement. Both gates must allow the operation; a failure or unavailable policy must fail closed.

## Request contract (version 1)

A request crossing a process or network boundary must be a structured data envelope with:

| Field | Requirement | Meaning |
|---|---|---|
| `protocolVersion` | Required | Exact protocol version, initially `1`. Reject unsupported major versions. |
| `correlationId` | Required | Opaque identifier used to correlate request, response, and audit events. |
| `operation` | Required | Validated operation data: command name, optional module, selected parameter set, and typed arguments. |
| `target` | Host-established | Target environment reference resolved by a trusted connector/host, not accepted as proof from an untrusted caller. |

The authenticated principal is established by the transport or trusted host and bound to the request out-of-band or through verifiable credentials. Do not accept a plain `callerId` field as authentication.

The operation payload contains command metadata and argument values only. It must never contain free-form PowerShell source, a script block, credentials, access tokens, or claims that the operation is authorized.

The current in-process `IOperationExecutor.ExecuteAsync(ValidatedOperation, CancellationToken)` remains the adapter seam for tests and future implementations. A transport adapter must map to the versioned envelope without weakening the immutable operation snapshot.

## Response contract

Every completed request returns a structured response correlated by `correlationId` and containing one stable outcome:

- `succeeded`: operation completed; output is present only when safe and applicable.
- `authorization_denied`: the Executioner policy rejected the operation.
- `submission_rejected`: request was invalid for the execution boundary, duplicated, or otherwise not accepted.
- `failed`: execution did not complete successfully.

Errors returned to callers must use stable codes and safe messages. Stack traces, exception messages, adapter diagnostics, secrets, and raw sensitive provider output belong only in access-controlled diagnostic/audit channels. Do not expose partial output from a failed operation by default.

Cancellation is a transport/runtime cancellation signal, not a successful response. It must be propagated to the running operation and reported distinctly by the host. A timeout must not be misreported as success.

## JSON wire format (version 1)

The PSI implementation serializes request and response envelopes as UTF-8-compatible JSON text using camelCase property names. Outcome values are stable snake_case strings (for example, `authorization_denied`); numeric enum values are not accepted. Unknown JSON properties and duplicate property names at any nesting depth are rejected to prevent parser-dependent interpretations or silently accepting caller-supplied fields such as identity or target claims. Request deserialization validates the protocol version, correlation ID, and required operation fields before returning the envelope. Response deserialization validates its correlation ID and outcome, rejects error fields on successful outcomes, and rejects output on non-success outcomes. JSON parsing and validation do not authenticate, authorize, or execute the operation. Request and response payloads are limited to 1 MiB (measured as UTF-8 bytes) and a maximum JSON nesting depth of 32; inbound payloads and serialized outbound payloads outside these limits are rejected. Semantic operation names (command, module, parameter set, and argument names) are limited to 256 printable characters, and an operation may contain at most 128 arguments. Argument names must also be unique under case-insensitive comparison, matching PowerShell parameter-name semantics; control characters, whitespace-only names, and names that differ only by casing are rejected before the immutable operation is created. Every non-success response must include an error code; successful responses must not include error metadata. Error codes are limited to 128 ASCII letters, digits, underscores, hyphens, or periods so clients can treat them as stable machine-readable identifiers. Safe error messages are limited to 1,024 printable ASCII characters (U+0020 through U+007E); control characters, non-ASCII characters, and whitespace-only messages are rejected. These rules apply to inbound validation and outbound serialization.

## Required enforcement sequence

1. Authenticate the caller and bind the principal to the request.
2. Resolve and verify the target context.
3. Validate protocol version and envelope shape.
4. Re-check the operation against the Executioner's own capability and policy configuration.
5. Evaluate risk and required approval; reject or hold when approval is absent.
6. Bind typed arguments without concatenating untrusted values into PowerShell source.
7. Execute in the configured constrained runtime with cancellation and resource limits.
8. Sanitize the result and emit correlated audit metadata.

No step may be skipped after an error, denial, missing context, or unavailable policy. There must be no fallback to arbitrary script execution.

## Compatibility and evolution

- Unknown protocol major versions are rejected.
- New optional fields may be added compatibly; existing field meanings must not change within a major version.
- Stable outcome names and error codes are part of the public contract.
- Correlation identifiers are not authorization tokens or idempotency guarantees.
- The current in-memory single-use safeguard is scoped to one `OperationCoordinator` instance. It does not provide durable or cross-process deduplication; a future remote protocol must define that separately.

## Current implementation boundary

Implemented today: structured validation, immutable operation snapshots, deny-by-default authorization, an injected in-process executor interface, single-use submissions per coordinator, cancellation propagation, structured outcomes, and safe error normalization. A transport-neutral `ExecutionerProtocolExecutor` now maps the executor seam to the versioned JSON envelopes through an injected `IExecutionerTransport`; the transport remains an interface only and is tested with fakes.

Not implemented: a remote protocol/transport, trusted identity or tenant binding, Executioner policy engine, approval workflow, PowerShell process adapter, runtime isolation, durable idempotency, or live execution.

Tests must continue to use fake executors until those future stages are explicitly designed and approved.
