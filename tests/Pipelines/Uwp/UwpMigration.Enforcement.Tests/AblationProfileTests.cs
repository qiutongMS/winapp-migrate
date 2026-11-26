// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using WinAppMigration.Cli.Pipelines.Uwp;
using WinAppMigration.Enforcement;

namespace UwpMigration.Enforcement.Tests;

public sealed partial class RunnerAcceptanceTests
{
    [TestMethod]
    public void Ablation_TargetClosureRetainsInventoryButNotSourceRuntime()
    {
        var source = new UwpSourceCommand(new FakeProcessRunner());
        CollectionAssert.AreEqual(new[] { "inventory" },
            source.Subcommands.Select(command => command.Name).ToArray());
        var closure = new UwpEnforceCommand(new FakeProcessRunner());
        Assert.IsFalse(closure.Subcommands.Any(command => command.Name == "bind-source"));
        Assert.IsTrue(closure.Subcommands.Any(command => command.Name == "navigate"));
        Assert.IsTrue(closure.Subcommands.Any(command => command.Name == "finalize"));
    }

    [TestMethod]
    public async Task Ablation_TargetClosureDoesNotComputeSourceComparison()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var probe = await CaptureClosureProbeAsync(fixture, new EnforcementProcessResult(
            0, ClosureTree.Replace("Ready", "Changed", StringComparison.Ordinal), ""));
        var recorded = await UwpEnforcementRunner.RecordSurfaceAsync(fixture.Root,
            TestWindowOwnerResolver.Shared, "state-1", [probe.ArtifactPath]);
        var state = recorded.StateVerifications.Single(item => item.Id == "state-1");
        Assert.IsTrue(state.IsReachable);
        Assert.AreEqual(SurfaceVerificationResult.HumanValidationRequired, state.Result);
        StringAssert.Contains(state.Reason, "not assessed");
        Assert.IsTrue(state.ComparisonDiagnostics is null or { Count: 0 });
    }
}
