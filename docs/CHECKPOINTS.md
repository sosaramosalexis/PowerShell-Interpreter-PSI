# Development checkpoints

## 1 — Foundation
Core capability records, discovery contract, JSON catalog serialization and tests.
Build on Windows and Linux through GitHub Actions.

## 2 — Runtime discovery
Locate PowerShell 7 installations and collect runtime information. Enumerate modules and commands without connecting to tenants. Record partial failures.

## 3 — Metadata and catalog
Extract parameter sets, aliases, types and mandatory flags. Add catalog storage, search and refresh.

## 4 — Validation and CLI
Validate structured requests against discovered metadata. Add a CLI for scan, search and inspect.

## 5 — Release
Document installation and compatibility, test on Windows and Linux, and publish versioned artifacts.

Execution, authentication and optional AI remain separate from discovery. Discoverability does not imply authorization.
