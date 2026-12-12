using System.Text.Json;
using Bevdox.Models;
using Bevdox.Services;

namespace Bevdox.Tests;

public sealed class ConfigStoreTests
{
    [Fact]
    public void Merge_PreservesStoredOrderAndRenamesWhileUpdatingDiscoveryData()
    {
        var existing = new BevdoxConfig
        {
            Instances = [Box("zulu", displayName: "My box"), Box("alpha")]
        };
        var freshZulu = Box("ZULU", state: "Running");

        var merged = ConfigStore.Merge(existing, [Box("alpha"), freshZulu]);

        Assert.Equal(["ZULU", "alpha"], merged.Instances.Select(i => i.UniqueId));
        Assert.Same(freshZulu, merged.Instances[0]);
        Assert.Equal("My box", merged.Instances[0].DisplayName);
        Assert.Equal("Running", merged.Instances[0].State);
    }

    [Fact]
    public void Merge_AppendsNewMachinesAfterSurvivorsInDeterministicOrder()
    {
        var existing = new BevdoxConfig { Instances = [Box("zulu"), Box("alpha")] };

        var merged = ConfigStore.Merge(existing,
            [Box("delta"), Box("alpha"), Box("bravo"), Box("zulu")]);
        var reversed = ConfigStore.Merge(existing,
            [Box("zulu"), Box("bravo"), Box("alpha"), Box("delta")]);

        Assert.Equal(["zulu", "alpha", "bravo", "delta"],
            merged.Instances.Select(i => i.UniqueId));
        Assert.Equal(merged.Instances.Select(i => i.UniqueId),
            reversed.Instances.Select(i => i.UniqueId));
    }

    [Fact]
    public void Merge_RemovesMissingMachinesWithoutReorderingSurvivors()
    {
        var existing = new BevdoxConfig
        {
            Instances = [Box("zulu"), Box("removed"), Box("alpha")]
        };

        var merged = ConfigStore.Merge(existing, [Box("alpha"), Box("zulu")]);

        Assert.Equal(["zulu", "alpha"], merged.Instances.Select(i => i.UniqueId));
    }

    [Fact]
    public void Merge_ClearsTheLastMachineAfterSuccessfulEmptyDiscovery()
    {
        var existing = new BevdoxConfig { Instances = [Box("removed")] };

        var merged = ConfigStore.Merge(existing, []);

        Assert.Empty(merged.Instances);
        Assert.NotNull(merged.LastRefreshUtc);
        Assert.Single(existing.Instances);
    }

    [Fact]
    public void Merge_RetainsFailedProjectMachinesInPlaceAndRemovesConfirmedDeletions()
    {
        var retained = Box("retained", project: "offline", displayName: "Keep me");
        var existing = new BevdoxConfig
        {
            Instances = [Box("zulu"), retained, Box("removed"), Box("alpha")]
        };
        ProjectFailure[] failures = [new("OFFLINE", "HTTPS://DEV.EXAMPLE", "Unavailable")];

        var merged = ConfigStore.Merge(existing,
            [Box("new"), Box("alpha"), Box("zulu")], failures);

        Assert.Equal(["zulu", "retained", "alpha", "new"],
            merged.Instances.Select(i => i.UniqueId));
        Assert.Same(retained, merged.Instances[1]);
        Assert.Equal("Keep me", merged.Instances[1].DisplayName);
    }

    [Fact]
    public void Merge_EmptyDiscoveryRetainsOnlyMachinesFromFailedProjects()
    {
        var existing = new BevdoxConfig
        {
            Instances = [Box("retained", project: "offline"), Box("removed")]
        };
        ProjectFailure[] failures = [new("offline", "https://dev.example", "Unavailable")];

        var merged = ConfigStore.Merge(existing, [], failures);

        Assert.Equal(["retained"], merged.Instances.Select(i => i.UniqueId));
    }

    [Fact]
    public void Merge_FailureDoesNotRetainMachinesFromAnotherDevCenter()
    {
        var existing = new BevdoxConfig { Instances = [Box("removed", project: "offline")] };
        ProjectFailure[] failures = [new("offline", "https://other.example", "Unavailable")];

        var merged = ConfigStore.Merge(existing, [], failures);

        Assert.Empty(merged.Instances);
    }

    [Fact]
    public void JsonRoundTrip_PreservesListOrderWithoutAdditionalOrderProperties()
    {
        var config = new BevdoxConfig { Instances = [Box("zulu"), Box("alpha")] };

        var json = JsonSerializer.Serialize(config, BevdoxJsonContext.Default.BevdoxConfig);
        var restored = JsonSerializer.Deserialize(json, BevdoxJsonContext.Default.BevdoxConfig);

        Assert.NotNull(restored);
        Assert.Equal(["zulu", "alpha"], restored.Instances.Select(i => i.UniqueId));
        using var document = JsonDocument.Parse(json);
        Assert.Equal(["instances"], document.RootElement.EnumerateObject().Select(p => p.Name));
    }

    private static DevBoxInstance Box(
        string id, string project = "project", string? displayName = null, string state = "Stopped") => new()
    {
        UniqueId = id,
        OriginalName = id,
        DisplayName = displayName,
        ProjectName = project,
        DevCenterUri = "https://dev.example",
        State = state,
        Location = "westus3"
    };
}
