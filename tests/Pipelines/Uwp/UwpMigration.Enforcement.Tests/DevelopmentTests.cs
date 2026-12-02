// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Text.Json.Nodes;
using WinAppMigration.Enforcement;

namespace UwpMigration.Enforcement.Tests;

[TestClass]
public sealed class DevelopmentTests
{
    private static EnforcementProcessResult LaunchSuccess() => new(0, """{"ProcessId":4242}""", "");

    [TestMethod]
    public async Task DevelopmentDoesNotReadOrModifyAcceptanceState()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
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
