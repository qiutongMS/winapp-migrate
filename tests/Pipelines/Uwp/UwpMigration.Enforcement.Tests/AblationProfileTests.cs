// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using WinAppMigration.Cli.Pipelines.Uwp;
using WinAppMigration.Enforcement;

namespace UwpMigration.Enforcement.Tests;

public sealed partial class RunnerAcceptanceTests
{
    [TestMethod]
    public async Task Ablation_T_TargetAcceptanceNeedsNoSourceDiagnostics()
    {
        var process = new FakeProcessRunner();
        var source = new UwpSourceCommand(process);
        CollectionAssert.AreEqual(new[] { "inventory" }, source.Subcommands.Select(command => command.Name).ToArray());
        var closure = new UwpEnforceCommand(process, TestWindowOwnerResolver.Shared);
        Assert.IsFalse(closure.Subcommands.Any(command => command.Name == "bind-source"));
        Assert.IsTrue(closure.Subcommands.Any(command => command.Name == "attest"));
        using var fixture = await RunnerFixture.CreateAsync();
        var plan = await fixture.LoadAsync<StatePlanDocument>(ClosurePlan);
        plan.States.Single().Source = new StateObservation { Status = "not-run" };
        plan.States.Single().Comparison.Status = "not-run";
        await EnforcementStore.WriteAtomicAsync(fixture.Root, ClosurePlan, plan);
        await fixture.RunTargetAsync();
        await fixture.VerifyStateAsync();
        var result = await UwpEnforcementRunner.SynchronizeReportAsync(fixture.Root, TestWindowOwnerResolver.Shared);
        Assert.AreEqual("passed", result.Status);
        Assert.AreEqual(SurfaceVerificationResult.Reachable, result.StateVerifications.Single().Result);
    }
}
