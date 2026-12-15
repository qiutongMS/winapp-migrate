// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using UwpMigration.Contracts;
using WinAppMigration.Enforcement;

namespace UwpMigration.Enforcement.Tests;

[TestClass]
public sealed class DevelopmentTests
{
    public TestContext TestContext { get; set; } = null!;

    private static EnforcementProcessResult LaunchSuccess() => new(0, """{"ProcessId":4242}""", "");

    [TestMethod]
    [DataRow("build", false, "required")]
    [DataRow("run", false, "required")]
    [DataRow("run", true, "required")]
    [DataRow("build", false, "recommended")]
    [DataRow("build", false, "optional")]
    public async Task FirstDevelopmentRequiresEveryTodoImplementation(string operation, bool debugOutput, string priority)
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        var report = await fixture.LoadReportAsync();
        report.Todos.Single().Priority = priority;
        await fixture.SaveReportAsync(report);
        var process = new DevelopmentProcessRunner(LaunchSuccess());
        var runner = new UwpDevelopmentRunner(process, TestWindowOwnerResolver.Shared);
        Task<DevelopmentResult> InvokeAsync() => operation == "build"
            ? runner.BuildAsync(fixture.Root, new())
            : runner.RunAsync(fixture.Root, new(), debugOutput);

        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(InvokeAsync);
        StringAssert.Contains(error.Message, "UWMIG014");
        Assert.IsEmpty(process.Calls);
        Assert.IsFalse(File.Exists(fixture.Path(EnforcementStore.TodoProgressPath)));
        var pending = await TodoExecutionService.StatusAsync(fixture.Root);
        Assert.AreEqual(1, pending.PendingFirstPass);
        Assert.AreEqual("implementation", pending.Phase);
        StringAssert.Contains(pending.CurrentAction, "before the first");

        await TodoExecutionService.RecordImplementationAsync(
            fixture.Root, "UWMIG014", "failed", "Source implementation is still incomplete.");
        await Assert.ThrowsExactlyAsync<InvalidDataException>(InvokeAsync);
        Assert.IsEmpty(process.Calls);
        await CompleteFirstPassAsync(fixture);
        Assert.IsTrue((await InvokeAsync()).Success);
        Assert.HasCount(1, process.Calls);
        var ready = await TodoExecutionService.StatusAsync(fixture.Root);
        Assert.AreEqual(0, ready.PendingFirstPass);
        Assert.IsNotNull(ready.FirstDevelopmentStartedAt);
    }

    [TestMethod]
    public async Task NewlyDiscoveredTodoBeforeFirstDevelopmentMustAlsoBeImplemented()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        await DiscoverImplementationAsync(fixture);
        var process = new DevelopmentProcessRunner(new EnforcementProcessResult(0, "{}", ""));
        var runner = new UwpDevelopmentRunner(process, TestWindowOwnerResolver.Shared);
        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            runner.BuildAsync(fixture.Root, new()));
        StringAssert.Contains(error.Message, "DISC001");
        Assert.IsEmpty(process.Calls);
        await TodoExecutionService.RecordImplementationAsync(
            fixture.Root, "DISC001", "implemented", "Preserved the discovered callback.");
        Assert.IsTrue((await runner.BuildAsync(fixture.Root, new())).Success);
    }

    [TestMethod]
    public async Task FailedFirstBuildStillAllowsFurtherDevelopmentWithReopenedAndNewTodos()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        var process = new DevelopmentProcessRunner(
            new(1, """{"Error":"Compilation failed."}""", ""), new(0, "{}", ""), LaunchSuccess());
        Assert.IsFalse((await new UwpDevelopmentRunner(process, TestWindowOwnerResolver.Shared)
            .BuildAsync(fixture.Root, new())).Success);
        var started = (await TodoExecutionService.StatusAsync(fixture.Root)).FirstDevelopmentStartedAt;
        Assert.IsNotNull(started);
        await TodoExecutionService.RecordImplementationAsync(
            fixture.Root, "UWMIG014", "failed", "Compilation exposed an incomplete type contract.");
        await DiscoverImplementationAsync(fixture);
        var runner = new UwpDevelopmentRunner(process, TestWindowOwnerResolver.Shared);
        Assert.IsTrue((await runner.BuildAsync(fixture.Root, new())).Success);
        Assert.IsTrue((await runner.RunAsync(fixture.Root, new())).Success);
        var status = await TodoExecutionService.StatusAsync(fixture.Root);
        Assert.AreEqual(2, status.Todos.PendingImplementation);
        Assert.AreEqual(0, status.PendingFirstPass);
        Assert.AreEqual(started, status.FirstDevelopmentStartedAt);
        Assert.HasCount(3, process.Calls);
    }

    [TestMethod]
    public async Task MalformedTodoProgressDoesNotAuthorizeFirstDevelopment()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await EnforcementStore.WriteTextAtomicAsync(fixture.Root, EnforcementStore.TodoProgressPath, "{");
        var process = new DevelopmentProcessRunner(new EnforcementProcessResult(0, "{}", ""));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            new UwpDevelopmentRunner(process).BuildAsync(fixture.Root, new()));
        Assert.IsEmpty(process.Calls);
        Assert.AreEqual("{", await File.ReadAllTextAsync(fixture.Path(EnforcementStore.TodoProgressPath)));
    }

    [TestMethod]
    public async Task InvalidBuildOptionsDoNotReleaseFirstPassForLaterDiscoveries()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        var process = new DevelopmentProcessRunner(new EnforcementProcessResult(0, "{}", ""));
        var runner = new UwpDevelopmentRunner(process, TestWindowOwnerResolver.Shared);
        await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
            runner.BuildAsync(fixture.Root, new() { Properties = ["MissingEquals"] }));
        Assert.IsNull((await TodoExecutionService.StatusAsync(fixture.Root)).FirstDevelopmentStartedAt);
        await DiscoverImplementationAsync(fixture);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => runner.BuildAsync(fixture.Root, new()));
        Assert.IsEmpty(process.Calls);
    }

    [TestMethod]
    public async Task DiscoveryWaitsForWorkspaceStateTransaction()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        await using var stateLock = await EnforcementStore.AcquireLockAsync(fixture.Root, TestContext.CancellationToken);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        cancellation.CancelAfter(TimeSpan.FromSeconds(2));

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            DiscoverImplementationAsync(fixture, cancellation.Token));

        Assert.HasCount(1, (await fixture.LoadReportAsync()).Todos);
        Assert.IsNull((await TodoExecutionProgressStore.LoadProgressAsync(
            fixture.Root, TestContext.CancellationToken)).FirstDevelopmentStartedAt);
    }

    [TestMethod]
    public async Task DevelopmentUsesReportCommittedBeforeStateLockAcquisition()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        var process = new DevelopmentProcessRunner(new EnforcementProcessResult(0, "{}", ""));
        var runner = new UwpDevelopmentRunner(process, TestWindowOwnerResolver.Shared);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        cancellation.CancelAfter(TimeSpan.FromSeconds(10));
        Task<DevelopmentResult> build;
        var renamedProject = fixture.Path("Renamed.csproj");
        await using (var stateLock = await EnforcementStore.AcquireLockAsync(fixture.Root, cancellation.Token))
        {
            build = runner.BuildAsync(fixture.Root, new(), cancellation.Token);
            var report = await fixture.LoadReportAsync();
            await File.WriteAllTextAsync(renamedProject, "<Project />", cancellation.Token);
            report.Target.ProjectFile = "Renamed.csproj";
            await fixture.SaveReportAsync(report);
        }

        var result = await build;

        Assert.IsTrue(result.Success);
        Assert.AreEqual(renamedProject, process.Calls.Single()[1]);
        Assert.AreEqual(renamedProject, result.Project);
    }

    [TestMethod]
    [DataRow("build", false)]
    [DataRow("run", false)]
    [DataRow("run", true)]
    [DataRow("ui", false)]
    public async Task DevelopmentDoesNotHoldStateLockDuringExternalProcess(string operation, bool debugOutput)
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        var process = new BlockingDevelopmentProcessRunner(operation == "ui" ? 2 : 1);
        var runner = new UwpDevelopmentRunner(process, TestWindowOwnerResolver.Shared);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        cancellation.CancelAfter(TimeSpan.FromSeconds(10));
        if (operation == "ui")
            await runner.RunAsync(fixture.Root, new(), cancellationToken: cancellation.Token);
        var execution = operation switch
        {
            "build" => runner.BuildAsync(fixture.Root, new(), TestContext.CancellationToken),
            "run" => runner.RunAsync(fixture.Root, new(), debugOutput, TestContext.CancellationToken),
            _ => runner.InvokeUiAsync(fixture.Root, "winapp", ["inspect", "-w", "42"], TestContext.CancellationToken)
        };
        try
        {
            await process.Started.Task.WaitAsync(cancellation.Token);
            var started = (await TodoExecutionService.StatusAsync(fixture.Root, cancellation.Token)).FirstDevelopmentStartedAt;
            Assert.IsNotNull(started);
            await DiscoverImplementationAsync(fixture, cancellation.Token);
            var status = await TodoExecutionService.StatusAsync(fixture.Root, cancellation.Token);
            Assert.AreEqual(0, status.PendingFirstPass);
            Assert.AreEqual(1, status.Todos.PendingImplementation);
            Assert.AreEqual(started, status.FirstDevelopmentStartedAt);
            Assert.AreEqual("pending", (await TodoExecutionService.ShowAsync(
                fixture.Root, "DISC001", cancellation.Token)).ImplementationStatus);
            await TodoExecutionService.RecordImplementationAsync(
                fixture.Root, "DISC001", "implemented", "Preserved the discovered callback.",
                cancellationToken: cancellation.Token);
            Assert.AreEqual("implemented", (await TodoExecutionService.ShowAsync(
                fixture.Root, "DISC001", cancellation.Token)).ImplementationStatus);
        }
        finally
        {
            process.Release.TrySetResult();
            await execution;
        }
        Assert.IsTrue((await execution).Success);
    }

    [TestMethod]
    [DataRow("build")]
    [DataRow("ui")]
    public async Task DevelopmentOperationsRemainSerializedWithoutHoldingStateLock(string nextOperation)
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        var process = new BlockingDevelopmentProcessRunner();
        var runner = new UwpDevelopmentRunner(process, TestWindowOwnerResolver.Shared);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        cancellation.CancelAfter(TimeSpan.FromSeconds(10));
        var first = runner.RunAsync(fixture.Root, new(), cancellationToken: TestContext.CancellationToken);
        try
        {
            await process.Started.Task.WaitAsync(cancellation.Token);
            using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
            waiting.CancelAfter(TimeSpan.FromSeconds(2));
            await Assert.ThrowsAsync<OperationCanceledException>(() => nextOperation == "build"
                ? runner.BuildAsync(fixture.Root, new(), waiting.Token)
                : runner.InvokeUiAsync(fixture.Root, "winapp", ["inspect", "-w", "42"], waiting.Token));
            Assert.HasCount(1, process.Calls);
        }
        finally
        {
            process.Release.TrySetResult();
            await first;
        }
    }

    [TestMethod]
    public async Task DevelopmentDoesNotReadOrModifyAcceptanceState()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        const string progress = ".migration-evidence/enforcement/progress.json";
        await EnforcementStore.WriteTextAtomicAsync(fixture.Root, progress, "{");
        var process = new DevelopmentProcessRunner(new(0, "{}", ""), LaunchSuccess(), new(0, "{}", ""));
        var runner = new UwpDevelopmentRunner(process, TestWindowOwnerResolver.Shared);
        Assert.IsTrue((await runner.BuildAsync(fixture.Root, new())).Success);
        Assert.IsTrue((await runner.RunAsync(fixture.Root, new())).Success);
        var ui = await runner.InvokeUiAsync(fixture.Root, "winapp", ["inspect", "--json", "-w", "42"]);
        Assert.IsTrue(ui.Success);
        Assert.AreEqual("diagnostic", ui.ArtifactClass);
        Assert.AreEqual("{", await File.ReadAllTextAsync(fixture.Path(progress)));
        Assert.IsFalse(File.Exists(fixture.Path(".migration-evidence/enforcement/build-attestation.json")));
        Assert.IsFalse(File.Exists(fixture.Path(".migration-evidence/enforcement/state.json")));
        Assert.IsFalse(process.Calls.Any(call => call.Contains("screenshot")));
    }

    [TestMethod]
    public async Task DevelopmentForwardsBuildSelectionAndDebugModeWithoutAcceptanceFlags()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        var process = new DevelopmentProcessRunner(new(0, "{}", ""), LaunchSuccess(), new(0, "debug output", ""));
        var runner = new UwpDevelopmentRunner(process, TestWindowOwnerResolver.Shared);
        var options = new DevelopmentOptions
        {
            Configuration = "Release",
            Architecture = "x64",
            Runtime = "win-x64",
            Framework = "net10.0-windows10.0.19041.0",
            Properties = ["Example=Value"]
        };
        await runner.BuildAsync(fixture.Root, options);
        await runner.RunAsync(fixture.Root, options);
        await runner.RunAsync(fixture.Root, options, debugOutput: true);
        var selection = new[]
        {
            "--configuration", "Release", "--arch", "x64", "--runtime", "win-x64",
            "--framework", "net10.0-windows10.0.19041.0", "--property", "Example=Value"
        };
        CollectionAssert.AreEqual(new[] { "run", fixture.Path("Target.csproj"), "--no-launch", "--json" }.Concat(selection).ToArray(),
            process.Calls[0].ToArray());
        CollectionAssert.AreEqual(new[] { "run", fixture.Path("Target.csproj"), "--detach", "--json" }.Concat(selection).ToArray(),
            process.Calls[1].ToArray());
        CollectionAssert.AreEqual(new[] { "run", fixture.Path("Target.csproj"), "--debug-output" }.Concat(selection).ToArray(),
            process.Calls[2].ToArray());
    }

    [TestMethod]
    [DataRow("--app=Other")]
    [DataRow("--process-id:999")]
    [DataRow("--pid=999")]
    [DataRow("--output=..\\outside.json")]
    public async Task DevelopmentRejectsSelectorAndOutputOverrides(string argument)
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        var process = new DevelopmentProcessRunner(LaunchSuccess());
        var runner = new UwpDevelopmentRunner(process, TestWindowOwnerResolver.Shared);
        await runner.RunAsync(fixture.Root, new());
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            runner.InvokeUiAsync(fixture.Root, "winapp", ["inspect", "--json", "-w", "42", argument]));
        Assert.HasCount(1, process.Calls);
    }

    [TestMethod]
    public async Task DevelopmentRejectsReusedPidAndForeignWindow()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        var process = new DevelopmentProcessRunner(LaunchSuccess());
        await new UwpDevelopmentRunner(process, TestWindowOwnerResolver.Shared).RunAsync(fixture.Root, new());
        var foreign = new UwpDevelopmentRunner(process, new TestWindowOwnerResolver(999));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            foreign.InvokeUiAsync(fixture.Root, "winapp", ["inspect", "--json", "-w", "42"]));
        var reused = new UwpDevelopmentRunner(process, new TestWindowOwnerResolver(4242,
            startedAt: TestWindowOwnerResolver.ProcessStartedAt.AddDays(1)));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            reused.InvokeUiAsync(fixture.Root, "winapp", ["inspect", "--json", "-w", "42"]));
        Assert.HasCount(1, process.Calls);
    }

    [TestMethod]
    public async Task DevelopmentRejectsTamperedLaunchRecord()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        var process = new DevelopmentProcessRunner(LaunchSuccess());
        var runner = new UwpDevelopmentRunner(process, TestWindowOwnerResolver.Shared);
        await runner.RunAsync(fixture.Root, new());
        var path = fixture.Path(".migration-evidence/development/launch.json");
        var launch = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
        launch["ProcessId"] = 999;
        await File.WriteAllTextAsync(path, launch.ToJsonString());
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            runner.InvokeUiAsync(fixture.Root, "winapp", ["inspect", "--json", "-w", "42"]));
        Assert.HasCount(1, process.Calls);
    }

    [TestMethod]
    [DataRow("inspect", "-w", "42")]
    [DataRow("inspect", "--window=0x2a", "")]
    [DataRow("list-windows", "--json", "")]
    public async Task DevelopmentAllowsOwnedWindowAndUnboundDiscovery(string command, string option, string value)
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        var process = new DevelopmentProcessRunner(LaunchSuccess(), new(0, "{}", ""));
        var runner = new UwpDevelopmentRunner(process, TestWindowOwnerResolver.Shared);
        await runner.RunAsync(fixture.Root, new());
        string[] arguments = value.Length == 0 ? [command, option] : [command, option, value];
        Assert.IsTrue((await runner.InvokeUiAsync(fixture.Root, "winapp", arguments)).Success);
    }

    [TestMethod]
    public async Task DevelopmentAllowsClosingItsProcessButRejectsLaterUi()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        var process = new DevelopmentProcessRunner(LaunchSuccess(), new(0, """{"success":true}""", ""));
        var resolver = new DevelopmentLifetimeResolver(() => process.Calls.Count < 2);
        var runner = new UwpDevelopmentRunner(process, resolver);
        await runner.RunAsync(fixture.Root, new());
        Assert.IsTrue((await runner.InvokeUiAsync(fixture.Root, "winapp", ["close", "-w", "42"])).Success);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            runner.InvokeUiAsync(fixture.Root, "winapp", ["inspect", "--json", "-w", "42"]));
        Assert.HasCount(2, process.Calls);
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    public async Task DevelopmentAllowsOnlyTrustedPickerHostOwnedByItsLaunch(bool trusted, bool owned)
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        var process = new DevelopmentProcessRunner(LaunchSuccess(), new(0, "{}", ""));
        var runner = new UwpDevelopmentRunner(process, new PickerOwnerResolver(trusted, owned));
        await runner.RunAsync(fixture.Root, new());
        if (trusted && owned)
            Assert.IsTrue((await runner.InvokeUiAsync(fixture.Root, "winapp", ["inspect", "-w", "84"])).Success);
        else
        {
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
                runner.InvokeUiAsync(fixture.Root, "winapp", ["inspect", "-w", "84"]));
            Assert.HasCount(1, process.Calls);
        }
    }

    private static Task<TodoExecutionAssessment> CompleteFirstPassAsync(MigrationTestFixture fixture) =>
        TodoExecutionService.RecordImplementationAsync(
            fixture.Root, "UWMIG014", "implemented", "Preserved the source selection implementation.");

    private static Task<MigrationTodo> DiscoverImplementationAsync(
        MigrationTestFixture fixture, CancellationToken cancellationToken = default) =>
        TodoExecutionService.DiscoverAsync(
            fixture.Root, "DISC001", "dispatcher", "required", "Preserve callback dispatch.",
            "The source callback needs desktop UI dispatch.", "implementation", "callback-dispatch", ["MainPage.xaml"],
            cancellationToken: cancellationToken);

    private sealed class BlockingDevelopmentProcessRunner(int blockedCall = 1) : IEnforcementProcessRunner
    {
        internal ConcurrentQueue<IReadOnlyList<string>> Calls { get; } = new();
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<EnforcementProcessResult> RunAsync(string executable, DirectoryInfo workingDirectory,
            IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            Calls.Enqueue(arguments.ToArray());
            if (Calls.Count == blockedCall)
            {
                Started.TrySetResult();
                await Release.Task.WaitAsync(cancellationToken);
            }
            return LaunchSuccess();
        }
    }

    private sealed class PickerOwnerResolver(bool trusted, bool owned) : IWindowOwnerResolver, IWindowRelationshipResolver
    {
        public bool TryGetProcessId(long windowHandle, out int processId)
        {
            processId = windowHandle == 42 ? 4242 : windowHandle == 84 ? 9001 : 0;
            return processId > 0;
        }

        public bool TryGetProcessIdentity(int processId, out ProcessIdentity identity)
        {
            identity = new(processId, TestWindowOwnerResolver.ProcessStartedAt);
            return processId is 4242 or 9001;
        }

        public bool TryGetWindowRelationship(long windowHandle, out WindowRelationship relationship)
        {
            var executable = trusted
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "SystemApps", "PickerHost.exe")
                : @"C:\Untrusted\PickerHost.exe";
            relationship = new(new(9001, TestWindowOwnerResolver.ProcessStartedAt), owned ? 42 : 99, "PickerHost", executable);
            return windowHandle == 84;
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
