using System.Text.Json;
using PSI.Core.Models;

namespace PSI.Core.TaskPacks;

/// <summary>Initial read-only Entra ID task pack.</summary>
public static class EntraIdTaskPack
{
    public static AdministrativeTaskCatalog Create()
    {
        using var properties = JsonDocument.Parse(
            """["id","displayName","userPrincipalName","mail","accountEnabled"]""");

        return new AdministrativeTaskCatalog("1.0",
        [
            new AdministrativeTaskDefinition(
                "entra.user.lookup",
                "Microsoft Entra ID",
                "Look up a user and account status",
                "Retrieve a directory user's profile and determine whether sign-in is enabled, using a user principal name or directory object identifier.",
                TaskRiskClass.ReadOnly,
                [
                    new TaskInputDefinition("userIdentifier",
                        "User principal name (UPN) or Entra ID object identifier.",
                        TaskInputType.String, true)
                ],
                new TaskCapabilityBinding("Get-MgUser", "Microsoft.Graph.Users", "Get",
                [
                    new TaskParameterBinding("UserId", "userIdentifier", null),
                    new TaskParameterBinding("Property", null, properties.RootElement.Clone())
                ]),
                ["User.Read.All"],
                ["id", "displayName", "userPrincipalName", "mail", "accountEnabled"])
        ]);
    }
}
