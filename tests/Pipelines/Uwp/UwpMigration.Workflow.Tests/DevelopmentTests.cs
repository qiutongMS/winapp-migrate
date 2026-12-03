// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using UwpMigration.Contracts;

namespace UwpMigration.Workflow.Tests;

[TestClass]
public sealed class DevelopmentTests
{
    private static WinAppProcessResult LaunchSuccess() => new(0, """{"ProcessId":4242}""", "");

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
        var runner = new UwpDevelopmentRunner(process);
        Task<DevelopmentResult> InvokeAsync() => operation == "build"
            ? runner.BuildAsync(fixture.Root, new()) : runner.RunAsync(fixture.Root, new(), debugOutput);

        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(InvokeAsync);
        StringAssert.Contains(error.Message, "UWMIG014");
        Assert.IsEmpty(process.Calls);
        Assert.IsFalse(File.Exists(fixture.Path(UwpWorkspaceStore.TodoProgressPath)));
        Assert.AreEqual(1, (await TodoExecutionService.StatusAsync(fixture.Root)).PendingFirstPass);
        await TodoExecutionService.RecordImplementationAsync(fixture.Root, "UWMIG014", "failed", "Source work is incomplete.");
        await Assert.ThrowsExactlyAsync<InvalidDataException>(InvokeAsync);
        Assert.IsEmpty(process.Calls);
        await CompleteFirstPassAsync(fixture);
        Assert.IsTrue((await InvokeAsync()).Success);
        Assert.HasCount(1, process.Calls);
        var status = await TodoExecutionService.StatusAsync(fixture.Root);
        Assert.AreEqual(0, status.PendingFirstPass);
        Assert.IsNotNull(status.FirstDevelopmentStartedAt);
    }

    [TestMethod]
    public async Task NewlyDiscoveredTodoBeforeFirstDevelopmentMustAlsoBeImplemented()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        await DiscoverAsync(fixture);
        var process = new DevelopmentProcessRunner(new WinAppProcessResult(0, "{}", ""));
        var runner = new UwpDevelopmentRunner(process);
        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(() => runner.BuildAsync(fixture.Root, new()));
        StringAssert.Contains(error.Message, "DISC001");
        Assert.IsEmpty(process.Calls);
        await TodoExecutionService.RecordImplementationAsync(fixture.Root, "DISC001", "implemented", "Preserved the callback.");
        Assert.IsTrue((await runner.BuildAsync(fixture.Root, new())).Success);
    }

    [TestMethod]
    public async Task FailedFirstBuildStillAllowsFurtherDevelopmentWithReopenedAndNewTodos()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        var process = new DevelopmentProcessRunner(new(1, """{"Error":"Compilation failed."}""", ""), new(0, "{}", ""), LaunchSuccess());
        var runner = new UwpDevelopmentRunner(process);
        Assert.IsFalse((await runner.BuildAsync(fixture.Root, new())).Success);
        var started = (await TodoExecutionService.StatusAsync(fixture.Root)).FirstDevelopmentStartedAt;
        Assert.IsNotNull(started);
        await TodoExecutionService.RecordImplementationAsync(fixture.Root, "UWMIG014", "failed", "A type contract is incomplete.");
        await DiscoverAsync(fixture);
        Assert.IsTrue((await runner.BuildAsync(fixture.Root, new())).Success);
        Assert.IsTrue((await runner.RunAsync(fixture.Root, new())).Success);
        var status = await TodoExecutionService.StatusAsync(fixture.Root);
        Assert.AreEqual(2, status.Todos.PendingImplementation);
        Assert.AreEqual(0, status.PendingFirstPass);
        Assert.AreEqual(started, status.FirstDevelopmentStartedAt);
    }

    [TestMethod]
    public async Task MalformedHistoryDoesNotAuthorizeFirstDevelopment()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await UwpWorkspaceStore.WriteTextAtomicAsync(fixture.Root, UwpWorkspaceStore.TodoProgressPath, "{");
        var process = new DevelopmentProcessRunner();
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => new UwpDevelopmentRunner(process).BuildAsync(fixture.Root, new()));
        Assert.IsEmpty(process.Calls);
        Assert.AreEqual("{", await File.ReadAllTextAsync(fixture.Path(UwpWorkspaceStore.TodoProgressPath)));
    }

    [TestMethod]
    public async Task InvalidBuildOptionsDoNotReleaseFirstPassForLaterDiscoveries()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        var process = new DevelopmentProcessRunner();
        var runner = new UwpDevelopmentRunner(process);
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => runner.BuildAsync(fixture.Root, new() { Properties = ["MissingEquals"] }));
        Assert.IsNull((await TodoExecutionService.StatusAsync(fixture.Root)).FirstDevelopmentStartedAt);
        await DiscoverAsync(fixture);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => runner.BuildAsync(fixture.Root, new()));
        Assert.IsEmpty(process.Calls);
    }

    [TestMethod]
    public async Task DevelopmentForwardsBuildSelectionAndDebugMode()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        var process = new DevelopmentProcessRunner(new(0, "{}", ""), LaunchSuccess(), new(0, "debug output", ""));
        var runner = new UwpDevelopmentRunner(process);
        var options = new DevelopmentOptions
        {
            Configuration = "Release",
            Architecture = "x64",
            Runtime = "win-x64",
            Framework = "net10.0-windows10.0.19041.0",
            Properties = ["Example=Value"]
        };
        await runner.BuildAsync(fixture.Root, options);
        var launch = await runner.RunAsync(fixture.Root, options);
        await runner.RunAsync(fixture.Root, options, debugOutput: true);
        var selection = new[]
        {
            "--configuration", "Release", "--arch", "x64", "--runtime", "win-x64",
            "--framework", "net10.0-windows10.0.19041.0", "--property", "Example=Value"
        };
        CollectionAssert.AreEqual(new[] { "run", fixture.Path("Target.csproj"), "--no-launch", "--json" }.Concat(selection).ToArray(), process.Calls[0].ToArray());
        CollectionAssert.AreEqual(new[] { "run", fixture.Path("Target.csproj"), "--detach", "--json" }.Concat(selection).ToArray(), process.Calls[1].ToArray());
        CollectionAssert.AreEqual(new[] { "run", fixture.Path("Target.csproj"), "--debug-output" }.Concat(selection).ToArray(), process.Calls[2].ToArray());
        Assert.AreEqual(4242, launch.ProcessId);
        Assert.AreEqual("""{"ProcessId":4242}""", await File.ReadAllTextAsync(fixture.Path(launch.OutputPath)));
    }

    [TestMethod]
    [DataRow("run", "{}", 0, false)]
    [DataRow("run", """{"Error":"","ProcessId":0}""", 0, false)]
    [DataRow("build", "not-json", 0, false)]
    [DataRow("build", """{"Error":"Compilation failed."}""", 0, false)]
    [DataRow("build", "{}", 17, false)]
    [DataRow("build", "{}", 0, true)]
    public async Task DevelopmentPreservesFailuresInsteadOfReportingSuccess(string operation, string output, int exitCode, bool infrastructure)
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        var process = new DevelopmentProcessRunner(new WinAppProcessResult(exitCode, output, "diagnostic error") { InfrastructureFailure = infrastructure });
        var runner = new UwpDevelopmentRunner(process);
        var result = operation == "build" ? await runner.BuildAsync(fixture.Root, new()) : await runner.RunAsync(fixture.Root, new());
        Assert.IsFalse(result.Success);
        Assert.AreEqual(exitCode, result.ExitCode);
        Assert.AreEqual(infrastructure, result.InfrastructureFailure);
        Assert.AreEqual(output, await File.ReadAllTextAsync(fixture.Path(result.OutputPath)));
        Assert.AreEqual("diagnostic error", await File.ReadAllTextAsync(fixture.Path(result.ErrorPath)));
    }

    [TestMethod]
    public async Task TodoOperationsRemainAvailableWhileDevelopmentRuns()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await CompleteFirstPassAsync(fixture);
        var process = new BlockingProcessRunner();
        var runner = new UwpDevelopmentRunner(process);
        var build = runner.BuildAsync(fixture.Root, new());
        try
        {
            await process.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await TodoExecutionService.StatusAsync(fixture.Root).WaitAsync(TimeSpan.FromSeconds(3));
            await TodoExecutionService.RecordImplementationAsync(fixture.Root, "UWMIG014", "failed", "Review the callback.")
                .WaitAsync(TimeSpan.FromSeconds(3));
            await DiscoverAsync(fixture).WaitAsync(TimeSpan.FromSeconds(3));
            var status = await TodoExecutionService.StatusAsync(fixture.Root);
            Assert.AreEqual(2, status.Todos.PendingImplementation);
            Assert.AreEqual(0, status.PendingFirstPass);
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() => runner.RunAsync(fixture.Root, new()));
        }
        finally
        {
            process.Release.TrySetResult();
            await build.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    private static Task<TodoExecutionAssessment> CompleteFirstPassAsync(MigrationTestFixture fixture) =>
        TodoExecutionService.RecordImplementationAsync(fixture.Root, "UWMIG014", "implemented", "Preserved source selection.");

    private static Task<MigrationTodo> DiscoverAsync(MigrationTestFixture fixture) =>
        TodoExecutionService.DiscoverAsync(fixture.Root, "DISC001", "dispatcher", "required", "Preserve callback dispatch.",
            "The source callback needs desktop UI dispatch.", "implementation", "callback-dispatch", ["MainPage.xaml"]);

    private sealed class BlockingProcessRunner : IWinAppProcessRunner
    {
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<WinAppProcessResult> RunAsync(string executable, DirectoryInfo workingDirectory,
            IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            Entered.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
            return new(0, "{}", "");
        }
    }
}
