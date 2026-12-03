// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace UwpMigration.Workflow.Tests;

[TestClass]
public sealed class PluginHookTests
{
    [TestMethod]
    public async Task HookConfigurationUsesTheUwpDevelopmentGuard()
    {
        var config = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(Path.GetDirectoryName(HookPath())!, "hooks.json")))!;
        var command = config["hooks"]!["preToolUse"]!.AsArray().Single()!["powershell"]!.GetValue<string>();
        StringAssert.Contains(command, "guard-development.ps1");
    }

    [TestMethod]
    public async Task GuardKeepsBuildRunBehindTheGateway()
    {
        using var fixture = await HookFixture.CreateAsync();
        foreach (var command in new[]
        {
            "winapp run . --detach --json", "winapp --verbose run . --detach --json", "winapp run . -- --help",
            "& 'C:\\tools\\winapp.exe' build . --json", "& $env:WINAPP_MIGRATE_WINAPP_PATH run .",
            "$wa = Get-Command winapp; & $wa run .", "Invoke-Expression 'winapp run .'",
            "Start-Process winapp -ArgumentList 'run','.'", "bash -c 'winapp run .'"
        })
        {
            var result = await fixture.InvokeAsync(command);
            Assert.AreEqual(0, result.ExitCode, result.Error);
            Assert.AreEqual("deny", JsonNode.Parse(result.Output)!["permissionDecision"]!.GetValue<string>(), command);
        }
    }

    [TestMethod]
    public async Task GuardAllowsNativeUiVerificationAndTheMigrationWorkflow()
    {
        using var fixture = await HookFixture.CreateAsync();
        foreach (var command in new[]
        {
            "winapp-migrate uwp create . --output target", "winapp-migrate uwp verify .",
            "winapp-migrate uwp dev build .", "winapp-migrate uwp dev run .",
            "winapp ui list-windows --json", "winapp ui inspect -w 42 --json",
            "& $env:WINAPP_MIGRATE_WINAPP_PATH ui inspect -w 42 --json",
            "winapp run --help", "dotnet test"
        })
        {
            var result = await fixture.InvokeAsync(command);
            Assert.AreEqual(0, result.ExitCode, result.Error);
            Assert.AreEqual("{}", result.Output.Trim(), command);
        }
    }

    [TestMethod]
    public async Task GuardRemembersTheMigrationSessionAcrossConcurrentToolsAndDirectoryChanges()
    {
        using var fixture = await HookFixture.CreateAsync();
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => fixture.InvokeAsync("winapp-migrate uwp todo status .")));
        foreach (var result in results)
        {
            Assert.AreEqual(0, result.ExitCode, result.Error);
            Assert.AreEqual("{}", result.Output.Trim());
        }
        var denied = await fixture.InvokeAsync("winapp run .", fixture.Outside.FullName);
        Assert.AreEqual(0, denied.ExitCode, denied.Error);
        Assert.AreEqual("deny", JsonNode.Parse(denied.Output)!["permissionDecision"]!.GetValue<string>());
        var ui = await fixture.InvokeAsync("winapp ui inspect -w 42 --json", fixture.Outside.FullName);
        Assert.AreEqual(0, ui.ExitCode, ui.Error);
        Assert.AreEqual("{}", ui.Output.Trim());
    }

    [TestMethod]
    public async Task GuardDoesNotAffectNonMigrationSessions()
    {
        using var fixture = await HookFixture.CreateAsync();
        var result = await fixture.InvokeAsync("winapp run .", fixture.Outside.FullName);
        Assert.AreEqual(0, result.ExitCode, result.Error);
        Assert.AreEqual("{}", result.Output.Trim());
    }

    [TestMethod]
    public async Task GuardReportsMalformedPayloads()
    {
        using var fixture = await HookFixture.CreateAsync();
        var result = await fixture.InvokeRawAsync("{");
        Assert.AreEqual(2, result.ExitCode);
        StringAssert.Contains(result.Error, "development hook failed");
    }

    private static string HookPath([CallerFilePath] string file = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", "..", "..", "..",
            "plugins", "winapp-migrate", "com.github.copilot", "hooks", "guard-development.ps1"));

    private sealed class HookFixture : IDisposable
    {
        private DirectoryInfo Target { get; } = TestDirectories.Create("hook-target");
        internal DirectoryInfo Outside { get; } = TestDirectories.Create("hook-outside");
        private DirectoryInfo PluginData { get; } = TestDirectories.Create("hook-data");

        internal static async Task<HookFixture> CreateAsync()
        {
            var fixture = new HookFixture();
            await File.WriteAllTextAsync(Path.Combine(fixture.Target.FullName, "migration-report.json"),
                """{"schemaVersion":"2.0","source":{"root":"C:\\source"},"target":{"root":"."}}""");
            return fixture;
        }

        internal Task<HookResult> InvokeAsync(string command, string? cwd = null) =>
            InvokeRawAsync(JsonSerializer.Serialize(new
            {
                sessionId = "hook-session",
                cwd = cwd ?? Target.FullName,
                toolName = "powershell",
                toolArgs = new { command }
            }));

        internal async Task<HookResult> InvokeRawAsync(string payload)
        {
            var start = new ProcessStartInfo("pwsh")
            {
                WorkingDirectory = Target.FullName,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-File", HookPath() })
                start.ArgumentList.Add(argument);
            start.Environment["COPILOT_PLUGIN_DATA"] = PluginData.FullName;
            using var process = Process.Start(start) ?? throw new InvalidOperationException("The hook process did not start.");
            await process.StandardInput.WriteAsync(payload);
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            return new(process.ExitCode, await output, await error);
        }

        public void Dispose()
        {
            TestDirectories.Delete(Target);
            TestDirectories.Delete(Outside);
            TestDirectories.Delete(PluginData);
        }
    }

    private sealed record HookResult(int ExitCode, string Output, string Error);
}
