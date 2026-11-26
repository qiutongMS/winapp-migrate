// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Text.Json;
using WinAppMigration.Cli.Pipelines.Uwp;
using WinAppMigration.Enforcement;

namespace UwpMigration.Enforcement.Tests;

public sealed partial class RunnerAcceptanceTests
{
    [TestMethod]
    [DataRow("status")]
    [DataRow("assess")]
    [DataRow("record")]
    public async Task Ablation_MigrationRepairDoesNotRequireOrAdvertiseClosure(string operation)
    {
        using var fixture = await RunnerFixture.CreateAsync(unstarted: true);
        var report = await fixture.LoadReportAsync();
        report.Todos.Add(Uwmig014());
        await fixture.SaveReportAsync(report);
        Directory.CreateDirectory(fixture.Path(EnforcementStore.EnforcementDirectory));
        await File.WriteAllTextAsync(fixture.Path(EnforcementStore.BuildAttestationPath), "{");
        await File.WriteAllTextAsync(fixture.Path(EnforcementStore.ReplayAttestationPath), "{");
        await File.WriteAllTextAsync(fixture.Path(report.Validation.StatePlan), "{");
        var command = new UwpTodoCommand(TestWindowOwnerResolver.Shared);
        var arguments = operation switch
        {
            "status" => new[] { "status", fixture.Root.FullName },
            "assess" => ["assess", fixture.Root.FullName, "UWMIG014"],
            _ => ["record", fixture.Root.FullName, "UWMIG014",
                "--outcome", "implemented", "--summary", "Preserved source behavior."]
        };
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
        var assessment = operation == "status"
            ? document.RootElement.GetProperty("todoProgress")[0] : document.RootElement;
        Assert.AreEqual("not-assessed", assessment.GetProperty("verificationStatus").GetString());
        Assert.AreEqual(operation == "record" ? "implemented" : "pending",
            assessment.GetProperty("implementationStatus").GetString());
        Assert.IsFalse(assessment.TryGetProperty("surfaces", out _));
        Assert.AreNotEqual("bind-surface", assessment.GetProperty("nextOperation").GetString());
        Assert.IsFalse(File.Exists(fixture.Path(EnforcementStore.StatePath)));
        Assert.IsFalse(command.Subcommands.Any(child => child.Name == "bind-surface"));
        if (operation == "record")
        {
            Assert.AreEqual(1, assessment.GetProperty("attempt").GetInt32());
            Assert.AreEqual(1, assessment.GetProperty("history").GetArrayLength());
            var reassessment = (await TodoExecutionService.AssessAsync(fixture.Root, "UWMIG014")).Single();
            Assert.AreEqual("implemented", reassessment.ImplementationStatus);
        }
    }

    [TestMethod]
    public async Task Ablation_MigrationRepairAllowsAnEmptyTodoList()
    {
        using var fixture = await RunnerFixture.CreateAsync(unstarted: true);
        var report = await fixture.LoadReportAsync();
        report.Todos.Clear();
        await fixture.SaveReportAsync(report);
        Assert.AreEqual(0, (await TodoExecutionService.AssessAsync(fixture.Root)).Count);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            TodoExecutionService.AssessAsync(fixture.Root, "unknown"));
    }
}
