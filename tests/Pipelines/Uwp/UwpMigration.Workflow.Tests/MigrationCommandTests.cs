// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Text.Json;
using UwpMigration.Mechanical;
using WinAppMigration.Cli.Pipelines.Uwp;
using UwpMigration.Workflow;

namespace UwpMigration.Workflow.Tests;

[TestClass]
[DoNotParallelize]
public sealed class MigrationCommandTests
{
    [TestMethod]
    public void Commands_ExposeOnlyMechanicalRepairAndDevelopment()
    {
        var process = new ProcessRunner();
        var evaluator = new MsBuildProjectItemEvaluator(process);
        var command = new UwpCommand(new MechanicalMigration.Engine(process, evaluator),
            evaluator, new WinAppProcessRunner());
        CollectionAssert.AreEquivalent(new[] { "create", "verify", "decide-project-item", "dev", "todo" },
            command.Subcommands.Select(child => child.Name).ToArray());
        CollectionAssert.AreEquivalent(new[] { "status", "record", "discover" },
            command.Subcommands.Single(child => child.Name == "todo").Subcommands.Select(child => child.Name).ToArray());
        CollectionAssert.AreEquivalent(new[] { "build", "run" },
            command.Subcommands.Single(child => child.Name == "dev").Subcommands.Select(child => child.Name).ToArray());
    }

    [TestMethod]
    [DataRow("build", false)]
    [DataRow("run", false)]
    [DataRow("run", true)]
    public async Task DevelopmentCommandRejectsIncompleteFirstPassWithoutInvokingWinApp(string operation, bool debugOutput)
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        var process = new DevelopmentProcessRunner();
        var command = new UwpDevCommand(process);
        string[] arguments = debugOutput
            ? [operation, fixture.Root.FullName, "--debug-output"]
            : [operation, fixture.Root.FullName];
        var original = Console.Out;
        using var output = new StringWriter();
        try
        {
            Console.SetOut(output);
            var parsed = command.Parse(arguments);
            Assert.AreEqual(1, await parsed.InvokeAsync(parsed.InvocationConfiguration, CancellationToken.None));
        }
        finally { Console.SetOut(original); }
        using var document = JsonDocument.Parse(output.ToString());
        Assert.AreEqual("error", document.RootElement.GetProperty("status").GetString());
        StringAssert.Contains(document.RootElement.GetProperty("error").GetString(), "UWMIG014");
        Assert.IsEmpty(process.Calls);
    }

    [TestMethod]
    [DataRow("status", false)]
    [DataRow("status", true)]
    [DataRow("record", false)]
    public async Task BookkeepingNeverSchedulesUnavailableAcceptance(string operation, bool implemented)
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        if (implemented)
            await TodoExecutionService.RecordImplementationAsync(
                fixture.Root, "UWMIG014", "implemented", "Preserved source behavior.");
        var command = new UwpTodoCommand();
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
            Assert.AreEqual(implemented ? 0 : 1,
                document.RootElement.GetProperty("todoProgress").GetProperty("pendingFirstPass").GetInt32());
        }
        else
        {
            Assert.AreEqual("not-assessed", document.RootElement.GetProperty("verificationStatus").GetString());
            Assert.AreEqual("review-implementation", document.RootElement.GetProperty("nextOperation").GetString());
            Assert.AreEqual(1, document.RootElement.GetProperty("history").GetArrayLength());
        }
    }
}
