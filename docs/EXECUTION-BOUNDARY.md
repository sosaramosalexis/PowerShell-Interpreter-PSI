# Execution boundary

PSI separates discovery, validation, authorization and execution.

OperationCoordinator accepts a validated operation, caller ID, and cancellation token. It checks cancellation, requests authorization, and invokes the injected executor only after an explicit allow decision. Denials return a failed result; authorization exceptions propagate without execution. Cancellation is checked again before invoking the executor.

DenyAllAuthorizer is the default policy. No PowerShell execution adapter or CLI execution command is implemented. The coordinator expects a trusted caller to validate requests first; the caller ID must eventually come from authenticated identity, not untrusted request text. Production policy, immutable operation snapshots and safe parameter binding remain future work.

Tests use fake executors to cover allow, deny, authorization errors and cancellation. Never construct scripts by concatenating user input.
