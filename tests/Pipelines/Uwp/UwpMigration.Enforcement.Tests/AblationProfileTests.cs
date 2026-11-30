// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Text.Json;
using WinAppMigration.Cli.Pipelines.Uwp;
using WinAppMigration.Enforcement;

namespace UwpMigration.Enforcement.Tests;

public sealed partial class RunnerAcceptanceTests
{
    [TestMethod]
    [DataRow("status", false)]
    [DataRow("status", true)]
    [DataRow("record", false)]
    public async Task Ablation_M_BookkeepingNeverSchedulesUnavailableAcceptance(string operation, bool implemented)
    {
        using var fixture = await RunnerFixture.CreateAsync(unstarted: true);
        var report = await fixture.LoadReportAsync();
        report.Todos.Add(Uwmig014());
        await fixture.SaveReportAsync(report);
        Directory.CreateDirectory(fixture.Path(EnforcementStore.EnforcementDirectory));
        await File.WriteAllTextAsync(fixture.Path(report.Validation.StatePlan), "{");
        await File.WriteAllTextAsync(fixture.Path(EnforcementStore.BuildAttestationPath), "{");
        await File.WriteAllTextAsync(fixture.Path(EnforcementStore.ProgressPath), "{");
        if (implemented)
            await TodoExecutionService.RecordImplementationAsync(
                fixture.Root, "UWMIG014", "implemented", "Preserved source behavior.");
        var command = new UwpTodoCommand(TestWindowOwnerResolver.Shared);
        var arguments = operation == "status"
            ? new[] { "status", fixture.Root.FullName }
            : ["record", fixture.Root.FullName, "UWMIG014", "--outcome", "implemented", "--summary", "Preserved source behavior."];
        var original = Console.Out;
        using var output = new StringWriter();
        try
        {
            Console.SetOut(output);
            var parsed = command.Parse(arguments);
            Assert.AreEqual(0, await parsed.InvokeAsync(parsed.InvocationConfiguration, CancellationToken.None));
        }
        finally { Console.SetOut(original); }
        using var document = JsonDocument.Parse(output.ToString());
        if (operation == "status")
        {
            Assert.AreEqual(implemented ? "implementation-review" : "implementation",
                document.RootElement.GetProperty("todoProgress").GetProperty("phase").GetString());
            Assert.AreEqual(implemented ? 1 : 0,
                document.RootElement.GetProperty("todoProgress").GetProperty("todos").GetProperty("implemented").GetInt32());
            if (implemented)
                StringAssert.Contains(document.RootElement.GetProperty("currentAction").GetString()!, "unavailable");
        }
        else
        {
            Assert.AreEqual("not-assessed", document.RootElement.GetProperty("verificationStatus").GetString());
            Assert.AreEqual("review-implementation", document.RootElement.GetProperty("nextOperation").GetString());
            Assert.AreEqual(1, document.RootElement.GetProperty("history").GetArrayLength());
        }
        Assert.IsFalse(command.Subcommands.Any(child => child.Name is "assess" or "bind-surface"));
        Assert.AreEqual("{", await File.ReadAllTextAsync(fixture.Path(EnforcementStore.ProgressPath)));
        Assert.IsFalse(File.Exists(fixture.Path(EnforcementStore.StatePath)));
    }
}
