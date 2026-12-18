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

## Replaceable implementation

`ITaskIntentResolver` is an integration boundary, not an NLP implementation. A future model-backed resolver can be injected without changing the task planner. It should use task descriptions, input definitions, platform context, and available capability metadata to identify the best candidate; it must not generate executable PowerShell scripts.

The current repository includes the interface and a tested pipeline with stub resolvers. It does **not** yet include a production model provider, embeddings, a phrase-alias dictionary, an HTTP endpoint, or an OpenCode connection. Natural-language understanding is therefore not yet active end-to-end.

## Safety boundaries

- Resolver output is untrusted.
- The task planner remains the authority for whether a proposed task and its inputs are structurally valid.
- A valid plan is not authorization and does not grant tenant access.
- The pipeline does not connect to a tenant, authenticate, authorize, execute PowerShell, or emit Reporter audit events.
- Executioner must independently authenticate the caller, enforce permissions and policy, and authorize the operation before any future execution.

## Next integration work

Implement and evaluate a model-backed resolver behind `ITaskIntentResolver`. Use a test set of natural-language paraphrases, missing-entity requests, ambiguous requests, and unsupported administrative tasks. Measure task accuracy, clarification quality, false-positive planning, tokens, turns, and tool round trips. Only after that should the versioned OpenCode contract be exposed through a real local transport.
