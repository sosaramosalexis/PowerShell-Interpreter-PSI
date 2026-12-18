# Intent resolver boundary

## Purpose

The intent resolver translates an administrator's natural-language request into a structured candidate for a curated administrative task. PSI treats that candidate as untrusted input and validates it through the task catalog, discovered PowerShell capability catalog, and existing operation validator.

## Pipeline

`Administrator request → ITaskIntentResolver → TaskProposal → AdministrativeTaskPlanner → TaskPlanResult`

The resolver returns one of three outcomes:

- `Proposal`: a candidate task ID and typed input values.
- `ClarificationRequired`: a question or questions needed before a safe proposal can be made.
- `Unsupported`: the request does not map to a currently supported task.

The pipeline forwards the original request to the injected resolver, then validates every proposal. A resolver cannot add task IDs, inputs, PowerShell parameters, or commands outside the curated definitions. Unknown tasks, unexpected inputs, invalid types, and missing discovered capabilities are rejected by the planner.

## OpenAI-compatible provider adapter

`OpenAiCompatibleTaskIntentResolver` implements the resolver boundary using a chat-completions-compatible endpoint with JSON-object output. It is provider-neutral at the HTTP protocol level and can target a hosted provider or a local model server.

Configuration is supplied by the host application:

- An absolute HTTPS endpoint, or HTTP bound to loopback only.
- A model identifier.
- An optional API key, supplied to the adapter as a bearer token.
- A host-managed `HttpClient` with its own timeout and lifetime policy.

Do not commit API keys or place them in request text, task catalogs, logs, or model output. Prefer a local model endpoint when administrative request text should not leave the administrator's environment. When using a hosted provider, administrators must approve the provider's data-handling terms before sending requests; user identifiers and other request content may be disclosed to that provider.

The adapter asks for a constrained JSON response and returns only a candidate task proposal, clarification, or unsupported result. It does not construct or execute PowerShell. Provider errors are surfaced to the host; the host must convert them into a safe client-facing failure without exposing provider diagnostics or credentials. The response body is limited to 64 KiB and JSON nesting to 16 levels.

## Trust boundaries

- Resolver output is untrusted.
- The task planner remains authoritative for task IDs, declared inputs, types, capability mappings, and operation validation.
- A valid plan is not authorization and does not grant tenant access.
- The resolver does not authenticate, authorize, connect to a tenant, execute PowerShell, or emit Reporter audit events.
- Executioner must independently authenticate the caller, enforce permissions and policy, and authorize the operation before any future execution.

## Current limitations

The repository now contains an HTTP adapter, but no provider endpoint, model, API key, or host registration is configured. CI tests use a fake HTTP handler; they prove request construction and response parsing, not connectivity to a real model or natural-language accuracy. A real provider integration must be configured and evaluated with a representative paraphrase/ambiguity test set before being described as production-ready.
