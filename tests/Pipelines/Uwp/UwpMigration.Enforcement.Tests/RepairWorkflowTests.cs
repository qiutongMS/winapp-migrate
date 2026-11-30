// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using UwpMigration.Enforcement;
using WinAppMigration.Enforcement;

namespace UwpMigration.Enforcement.Tests;

public sealed partial class RunnerAcceptanceTests
{
    [TestMethod]
    public async Task Repair_BookkeepingIgnoresMalformedAcceptanceArtifacts()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var report = await fixture.LoadReportAsync();
        var todo = ProjectTodo();
        report.Todos.Add(todo);
        await fixture.SaveReportAsync(report);
        await File.WriteAllTextAsync(fixture.Path(".migration-evidence/state-plan.json"), "{");
        await File.WriteAllTextAsync(fixture.Path(EnforcementStore.BuildAttestationPath), "{");
        var status = await TodoExecutionService.StatusAsync(fixture.Root);
        Assert.AreEqual("implementation", status.Phase);
        var result = await TodoExecutionService.RecordImplementationAsync(
            fixture.Root, todo.Id, "implemented", "Completed the implementation.");
        Assert.AreEqual("implemented", result.ImplementationStatus);
        Assert.AreEqual("not-assessed", result.VerificationStatus);
        Assert.AreEqual("{", await File.ReadAllTextAsync(fixture.Path(EnforcementStore.BuildAttestationPath)));
    }

    [TestMethod]
    [DataRow("record")]
    [DataRow("synchronize")]
    public async Task Repair_FinalPublicationRejectsInputsChangedDuringVerification(string operation)
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var probe = await CaptureClosureProbeAsync(fixture);
        if (operation == "synchronize")
            await UwpEnforcementRunner.RecordSurfaceAsync(
                fixture.Root, TestWindowOwnerResolver.Shared, "state-1", [probe.ArtifactPath]);
        var reportPath = fixture.Path("migration-report.json");
        var report = await File.ReadAllTextAsync(reportPath);
        var snapshot = await File.ReadAllTextAsync(fixture.Path(EnforcementStore.StatePath));
        var resolver = new PublicationMutationResolver(
            () => operation == "record"
                ? File.Exists(fixture.Path(StateClosureProtocol.AttestationPath("state-1")))
                : File.ReadAllText(reportPath) != report,
            () => File.WriteAllText(fixture.Path("ChangedDuringVerification.cs"),
                "internal sealed class ChangedDuringVerification { }"));

        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(() => operation == "record"
            ? UwpEnforcementRunner.RecordSurfaceAsync(fixture.Root, resolver, "state-1", [probe.ArtifactPath])
            : UwpEnforcementRunner.SynchronizeReportAsync(fixture.Root, resolver));
        Assert.IsTrue(resolver.Mutated);
        StringAssert.Contains(error.Message, "Target inputs changed during");
        Assert.AreEqual(snapshot, await File.ReadAllTextAsync(fixture.Path(EnforcementStore.StatePath)));
    }

    [TestMethod]
    public async Task Repair_DiagnosticsAssociateOnlyKnownExactTodoLocations()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var report = await fixture.LoadReportAsync();
        var todo = ProjectTodo();
        todo.Locations = [new() { Path = "MainPage.xaml" }];
        report.Todos.Add(todo);
        await fixture.SaveReportAsync(report);
        var diagnostics = DiagnosticGrouper.Group($"{fixture.Path("MainPage.xaml")}(12): error XAM0001: Invalid control.");
        CollectionAssert.AreEqual(new[] { todo.Id },
            (await TodoExecutionService.RelatedTodoIdsAsync(fixture.Root, diagnostics)).ToArray());
        Assert.IsEmpty(await TodoExecutionService.RelatedTodoIdsAsync(fixture.Root,
            DiagnosticGrouper.Group("Other.xaml(12): error XAM0001: Invalid control.")));
    }

    [TestMethod]
    public async Task Repair_ComparisonReportIsExplicitAndCannotChangeAcceptance()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        await fixture.RunTargetAsync();
        await fixture.VerifyStateAsync();
        await UwpEnforcementRunner.SynchronizeReportAsync(fixture.Root, TestWindowOwnerResolver.Shared);
        var before = await File.ReadAllTextAsync(fixture.Path(EnforcementStore.ProgressPath));
        var plan = await fixture.LoadAsync<StatePlanDocument>(ClosurePlan);
        var result = await UwpComparisonService.CompareAsync(fixture.Root,
            plan.States[0].Source.TreeEvidence!, plan.States[0].Target.TreeEvidence!, writeHtml: true);
        Assert.IsTrue(File.Exists(fixture.Path(result.HtmlReportPath!)));
        Assert.AreEqual(before, await File.ReadAllTextAsync(fixture.Path(EnforcementStore.ProgressPath)));
        Assert.AreEqual("passed", (await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared)).Status);
    }

    [TestMethod]
    public async Task Repair_DevelopmentDoesNotReadOrModifyAcceptanceState()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        await File.WriteAllTextAsync(fixture.Path(ClosurePlan), "{");
        await File.WriteAllTextAsync(fixture.Path(EnforcementStore.ProgressPath), "{");
        var process = new FakeProcessRunner(BuildSuccess(), ReplaySuccess(), new(0, ClosureTree, ""));
        var runner = new UwpDevelopmentRunner(process, TestWindowOwnerResolver.Shared);
        var build = await runner.BuildAsync(fixture.Root, new());
        var run = await runner.RunAsync(fixture.Root, new());
        var ui = await runner.InvokeUiAsync(fixture.Root, "winapp", ["inspect", "--json", "-w", "42"]);
        Assert.IsTrue(build.Success);
        Assert.IsTrue(run.Success, run.Error);
        Assert.IsTrue(ui.Success);
        Assert.AreEqual("diagnostic", ui.ArtifactClass);
        Assert.AreEqual("{", await File.ReadAllTextAsync(fixture.Path(EnforcementStore.ProgressPath)));
        Assert.IsFalse(File.Exists(fixture.Path(EnforcementStore.BuildAttestationPath)));
        Assert.IsFalse(File.Exists(fixture.Path(EnforcementStore.ReplayAttestationPath)));
        Assert.IsFalse(File.Exists(fixture.Path(SurfaceComparisonArtifacts.IndexPath)));
        Assert.IsEmpty(process.ScreenshotCalls);
    }

    [TestMethod]
    public async Task Repair_DevelopmentRemainsAvailableAfterMachineCompletion()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        await fixture.RunTargetAsync();
        await fixture.VerifyStateAsync();
        var completed = await UwpEnforcementRunner.SynchronizeReportAsync(fixture.Root, TestWindowOwnerResolver.Shared);
        Assert.AreEqual("complete", completed.Disposition?.Kind);
        var before = await File.ReadAllTextAsync(fixture.Path(EnforcementStore.ProgressPath));
        var runner = new UwpDevelopmentRunner(new FakeProcessRunner(BuildSuccess()), TestWindowOwnerResolver.Shared);
        Assert.IsTrue((await runner.BuildAsync(fixture.Root, new())).Success);
        Assert.AreEqual(before, await File.ReadAllTextAsync(fixture.Path(EnforcementStore.ProgressPath)));
    }

    [TestMethod]
    public async Task Repair_DevelopmentReceiptCannotBecomeCanonicalEvidence()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        await fixture.RunTargetAsync();
        var result = await new UwpDevelopmentRunner(new FakeProcessRunner(ReplaySuccess()), TestWindowOwnerResolver.Shared)
            .RunAsync(fixture.Root, new());
        const string path = ".migration-evidence/development/receipt.json";
        await EnforcementStore.WriteAtomicAsync(fixture.Root, path, result);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            UwpEnforcementRunner.RecordSurfaceAsync(fixture.Root, TestWindowOwnerResolver.Shared, "state-1", [path]));
    }

    [TestMethod]
    [DataRow("--app=Other")]
    [DataRow("--process-id:999")]
    [DataRow("--pid=999")]
    [DataRow("--output=..\\outside.json")]
    public async Task Repair_DevelopmentRejectsSelectorAndOutputOverrides(string argument)
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(ReplaySuccess());
        var runner = new UwpDevelopmentRunner(process, TestWindowOwnerResolver.Shared);
        await runner.RunAsync(fixture.Root, new());
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            runner.InvokeUiAsync(fixture.Root, "winapp", ["inspect", "--json", "-w", "42", argument]));
        Assert.AreEqual(1, process.CallCount);
    }

    [TestMethod]
    public async Task Repair_DevelopmentRejectsReusedPidAndForeignWindow()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(ReplaySuccess());
        await new UwpDevelopmentRunner(process, TestWindowOwnerResolver.Shared).RunAsync(fixture.Root, new());
        var foreign = new UwpDevelopmentRunner(process, new TestWindowOwnerResolver(999));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            foreign.InvokeUiAsync(fixture.Root, "winapp", ["inspect", "--json", "-w", "42"]));
        var reused = new UwpDevelopmentRunner(process, new TestWindowOwnerResolver(4242,
            startedAt: TestWindowOwnerResolver.ProcessStartedAt.AddDays(1)));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            reused.InvokeUiAsync(fixture.Root, "winapp", ["inspect", "--json", "-w", "42"]));
        Assert.AreEqual(1, process.CallCount);
    }

    [TestMethod]
    public async Task Repair_DevelopmentAllowsClosingItsProcessButRejectsLaterUi()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(ReplaySuccess(), new(0, """{"success":true}""", ""));
        var resolver = new DevelopmentLifetimeResolver(() => process.CallCount < 2);
        var runner = new UwpDevelopmentRunner(process, resolver);
        await runner.RunAsync(fixture.Root, new());
        Assert.IsTrue((await runner.InvokeUiAsync(
            fixture.Root, "winapp", ["close", "-w", "42"])).Success);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            runner.InvokeUiAsync(fixture.Root, "winapp", ["inspect", "--json", "-w", "42"]));
        Assert.AreEqual(2, process.CallCount);
    }

    private sealed class PublicationMutationResolver(Func<bool> ready, Action mutate) : IWindowOwnerResolver
    {
        internal bool Mutated { get; private set; }

        public bool TryGetProcessId(long windowHandle, out int processId) =>
            TestWindowOwnerResolver.Shared.TryGetProcessId(windowHandle, out processId);

        public bool TryGetProcessIdentity(int processId, out ProcessIdentity identity)
        {
            if (!Mutated && ready())
            {
                Mutated = true;
                mutate();
            }
            return TestWindowOwnerResolver.Shared.TryGetProcessIdentity(processId, out identity);
        }
    }

    private sealed class DevelopmentLifetimeResolver(Func<bool> isRunning) : IWindowOwnerResolver
    {
        public bool TryGetProcessId(long windowHandle, out int processId)
        {
            processId = isRunning() && windowHandle == 42 ? 4242 : 0;
            return processId > 0;
        }

        public bool TryGetProcessIdentity(int processId, out ProcessIdentity identity)
        {
            identity = new(processId, TestWindowOwnerResolver.ProcessStartedAt);
            return isRunning();
        }
    }
}
