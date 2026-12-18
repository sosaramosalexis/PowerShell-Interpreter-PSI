# Development checkpoints

## 1 — Foundation
Core capability records, discovery contract, JSON catalog serialization and tests.
Build on Windows and Linux through GitHub Actions. **Completed.**

## 2 — Runtime discovery
Locate PowerShell 7 installations and collect runtime information. Enumerate modules and commands without connecting to tenants. Record partial failures. **Completed.**

## 3 — Metadata and catalog
Extract parameter sets, aliases, types and mandatory flags. **Metadata extraction completed.**
Catalog persistence, search and safe refresh are implemented and verified in Checkpoint 4.

## 4 — Catalog operations and CLI
Persist validated catalogs, search by command name/module/type, inspect parameter sets, and refresh without replacing a last-known-good catalog after incomplete discovery. **In progress.**

## 5 — Validation and release
Validate structured requests against discovered metadata. Document installation and compatibility, test on Windows and Linux, and publish versioned artifacts.

Execution, authentication and optional AI remain separate from discovery. Discoverability does not imply authorization.