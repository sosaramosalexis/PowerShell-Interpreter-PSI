# Development checkpoints

## 1 — Foundation
Core capability records, discovery contract, JSON catalog serialization and tests.
Build on Windows and Linux through GitHub Actions. **Completed.**

## 2 — Runtime discovery
Locate PowerShell 7 installations and collect runtime information. Enumerate modules and commands without connecting to tenants. Record partial failures. **Completed.**

## 3 — Metadata and catalog
Extract parameter sets, aliases, types and mandatory flags. **Completed.**

## 4 — Catalog operations and CLI
Persist validated catalogs, search by command name/module/type, inspect parameter sets, and refresh without replacing a last-known-good catalog after incomplete discovery. **Completed.**

## 5 — Structured request validation
Accept structured command requests, resolve commands and parameter sets, normalize aliases, and validate required parameters and known value types without executing PowerShell. **Completed; CI passed.**

## 6 — Execution boundary and release readiness
Define a non-executing handoff contract for a separate Executioner, with deny-by-default authorization and unit tests. **Completed; CI passed.** See EXECUTION-BOUNDARY.md. Next: test orchestration with fake executors before implementing execution. No tenant connection or privileged command execution is included in this stage.

Execution, authentication, authorization and optional AI remain separate responsibilities. Discoverability and successful validation do not imply authorization or permission to execute.

## 7–65 — Core, authorization and protocol foundation
Checkpoints 7 through 65 are completed. They establish authorization orchestration, immutable operation handoff, deny-by-default policy contracts, structured outcomes, a versioned Executioner protocol, strict serialization and validation, transport-neutral adapters, failure isolation, and cross-platform regression coverage. Checkpoint details and CI history are preserved in Git history.

## 66 — Entra ID task planning foundation
Add a curated Entra ID user lookup task, typed task inputs, capability binding, required permission metadata, and a planner that validates untrusted proposals against the task and discovered capability catalogs. **Completed; CI passed on Ubuntu and Windows.**

## 67 — Natural-language intent pipeline
Add a replaceable resolver interface and pipeline that forwards administrator language to an injected resolver, then validates every candidate through the task planner. Stub resolver tests prove the boundary and fail-closed behavior. **Completed; CI passed on Ubuntu and Windows.**

## 68 — Model-provider adapter boundary
Add an OpenAI-compatible chat-completions adapter that requests constrained JSON, parses proposal/clarification/unsupported outcomes, protects API keys in authorization headers, restricts non-TLS endpoints to loopback, and bounds response size/depth. Fake HTTP tests verify protocol behavior. **Pending CI.**

## Next milestone
Configure a real local or approved hosted model provider, build a representative Entra ID intent evaluation set (paraphrases, missing identifiers, ambiguous users, unsupported requests, and prompt-injection attempts), and measure task accuracy, clarification quality, false-positive plans, latency, token use, and end-to-end turns. Do not claim production natural-language understanding until those evaluations pass. Then expose the versioned OpenCode contract through a local transport. Executioner remains independently responsible for identity, authorization, approvals, and execution.
