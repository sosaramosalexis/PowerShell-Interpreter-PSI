# Checkpoint 6: Execution boundary

PSI separates discovery, validation, authorization and execution.

1. Discover capabilities from the local PowerShell runtime.
2. Validate a structured request against the catalog.
3. Evaluate the caller and applicable policy using IOperationAuthorizer.
4. Only after an explicit allow decision may a future orchestrator invoke an executor.

## Current scope

DenyAllAuthorizer denies every operation, including validated ones. IOperationExecutor is a contract only: there is no execution adapter or CLI execution command. The interfaces alone do not enforce ordering; the future orchestrator must enforce it and be tested for fail-closed behavior.

## Next implementation

Add an orchestrator with an injected authorizer and executor. Test denial, authorization errors, cancellation and successful authorization using a fake executor before introducing any PowerShell execution adapter. Do not construct scripts by concatenating user input.
