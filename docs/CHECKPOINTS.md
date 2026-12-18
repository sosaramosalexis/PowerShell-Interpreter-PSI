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
Define a non-executing handoff contract for a separate Executioner, with deny-by-default authorization and unit tests. **Implemented; CI pending.** See EXECUTION-BOUNDARY.md. Next: test orchestration with fake executors before implementing execution. No tenant connection or privileged command execution is included in this stage.

Execution, authentication, authorization and optional AI remain separate responsibilities. Discoverability and successful validation do not imply authorization or permission to execute.
