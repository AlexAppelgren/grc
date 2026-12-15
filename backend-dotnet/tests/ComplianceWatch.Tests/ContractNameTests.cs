using ComplianceWatch.Platform;

namespace ComplianceWatch.Tests;

/// <summary>
/// The OpenAPI document names each schema after its type's short name, so two modules that each
/// define a type of the same name would publish one component for both. Shared references live
/// once in Modules/SharedRefs.cs; every other contract name is unique.
/// </summary>
public sealed class ContractNameTests
{
    [Fact]
    public void No_two_contract_types_share_a_name()
    {
        var clashes = typeof(IModule).Assembly.GetTypes()
            .Where(t => t is { IsPublic: true, Namespace: not null } && t.Namespace.StartsWith("ComplianceWatch.Modules", StringComparison.Ordinal))
            .GroupBy(t => t.Name, StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(t => t.Namespace))}")
            .ToList();
        Assert.True(clashes.Count == 0, "Types named alike in different modules (put a shared one in Modules/SharedRefs.cs or rename): " + string.Join("; ", clashes));
    }
}
