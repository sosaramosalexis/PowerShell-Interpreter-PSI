# Execution boundary

PSI separates discovery, validation, authorization and execution.

OperationCoordinator accepts a validated operation, caller ID, and cancellation token. It checks cancellation, requests authorization, and invokes the injected executor only after an explicit allow decision. The coordinator returns a structured ExecutionResult with one of four statuses: Succeeded, AuthorizationDenied, SubmissionRejected, or Failed.

Authorization denials and duplicate submissions return safe, stable messages and error codes; policy-specific denial reasons are not exposed. Executor exceptions are converted to a generic failure result without exception messages or stack details. Failed results returned by an adapter are also normalized so adapter error text and output are not exposed through this boundary. Successful adapter output is preserved.

Cancellation is intentionally not converted into an ordinary failure result. Cooperative cancellation is forwarded to the executor and OperationCanceledException propagates to the caller when its token is cancelled. Authorization provider exceptions also propagate and never invoke the executor.

DenyAllAuthorizer is the default policy. No PowerShell execution adapter or CLI execution command is implemented. The coordinator expects a trusted caller to validate requests first; the caller ID must eventually come from authenticated identity, not untrusted request text. Immutable operation snapshots are implemented. An optional in-memory allow-list matches exact caller identity and case-insensitive command, module and parameter set. It does not restrict argument values. Production identity, policy enforcement and safe parameter binding remain future work.

Tests use fake executors to cover allow, deny, authorization errors, sanitized execution failures, duplicate submissions and cancellation. Never construct scripts by concatenating user input.
