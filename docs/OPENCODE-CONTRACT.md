# OpenCode integration contract — initial proposal

**Status:** contract proposal; no HTTP endpoint or live OpenCode integration is implemented yet.

## Purpose

OpenCode should send one compact administrative intent to PSI rather than repeatedly loading PowerShell module documentation, command syntax, and task-specific validation rules into model context.

PSI owns the curated task catalog, capability lookup, input validation, and operation planning. A natural-language resolver may be supplied by a replaceable provider; its proposal is untrusted and must be validated by PSI. Executioner independently establishes trusted identity and tenant context, applies policy and approvals, and controls execution.

## Request envelope — version 1

The proposed transport shape is \`POST /v1/interpret\`. The eventual transport may be local process, stdio, or HTTP without changing the JSON contract.

\`\`\`json
{
  "protocolVersion": 1,
  "correlationId": "client-generated-id",
  "intent": "Check whether alexis@example.com can sign in",
  "contextHints": {
    "platform": "Microsoft Entra ID"
  }
}
\`\`\`

Rules:

- \`intent\` is the administrator's original request, not PowerShell source.
- \`contextHints\` are hints only. They are never proof of caller identity, tenant membership, permissions, or authorization.
- Do not include passwords, access tokens, client secrets, certificates, or other credentials.
- The client may provide a correlation ID; PSI validates and preserves it for the handoff.
- Missing information is resolved through a clarification response, not guessed.

## Response envelope — version 1

A planned response is compact and machine-readable:

\`\`\`json
{
  "protocolVersion": 1,
  "correlationId": "client-generated-id",
  "status": "planned",
  "taskId": "entra.user.lookup",
  "riskClass": "readOnly",
  "operation": {
    "commandName": "Get-MgUser",
    "moduleName": "Microsoft.Graph.Users",
    "parameterSetName": "Get",
    "arguments": {
      "UserId": "alexis@example.com",
      "Property": ["id", "displayName", "userPrincipalName", "mail", "accountEnabled"]
    }
  },
  "requiredPermissions": ["User.Read.All"]
}
\`\`\`

Other statuses:

- \`needsClarification\`: return missing task inputs and a concise question.
- \`unsupported\`: no supported task matches the request.
- \`rejected\`: malformed input, unavailable capability, incompatible metadata, or failed validation.

The response is a plan, not an authorization grant or execution result. The client must not report success until Executioner returns a correlated successful outcome.

## Initial task: \`entra.user.lookup\`

The first task is read-only. It accepts a UPN or directory object identifier and maps it to \`Get-MgUser\` from \`Microsoft.Graph.Users\`, selecting \`id\`, \`displayName\`, \`userPrincipalName\`, \`mail\`, and \`accountEnabled\`.

The task definition declares \`User.Read.All\` as its permission requirement because it requests \`accountEnabled\`, a property that must be explicitly selected. Executioner must still verify the actual delegated/application permission model, consent, caller roles, tenant context, and policy before any future execution.

References:
- [Get-MgUser — Microsoft Learn](https://learn.microsoft.com/en-us/powershell/module/microsoft.graph.users/get-mguser?view=graph-powershell-1.0)
- [Microsoft 365: View user accounts with PowerShell](https://learn.microsoft.com/en-us/microsoft-365/enterprise/view-user-accounts-with-microsoft-365-powershell?view=o365-worldwide)

## Trust and lifecycle boundaries

1. OpenCode collects the request and displays clarification.
2. PSI resolves a task proposal and validates it against the task and capability catalogs.
3. PSI returns a structured plan with correlation ID and risk metadata.
4. Executioner independently binds the authenticated caller and tenant, checks permissions/policy/approval, and executes only an approved operation.
5. Reporter records correlated lifecycle events and returns the verifiable outcome.
6. OpenCode presents the result.

PSI must never accept caller-supplied tenant or principal strings as trusted identity. The plan must not contain credentials. The current repository has no live tenant connector, no HTTP endpoint, and no real Executioner transport.
