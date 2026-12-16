// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using UwpMigration.Contracts;
using UwpMigration.Mechanical;
using WinAppMigration.Cli.Pipelines.Uwp;
using WinAppMigration.Enforcement;

namespace UwpMigration.Enforcement.Tests;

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
            evaluator, new EnforcementProcessRunner());
        CollectionAssert.AreEquivalent(new[] { "create", "verify", "decide-project-item", "dev", "todo" },
            command.Subcommands.Select(child => child.Name).ToArray());
        CollectionAssert.AreEquivalent(new[] { "status", "show", "record", "discover" },
            command.Subcommands.Single(child => child.Name == "todo").Subcommands.Select(child => child.Name).ToArray());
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
    [DataRow("build", false)]
    [DataRow("run", false)]
    [DataRow("run", true)]
    public async Task DevelopmentRawOutputPreservesBothStreamsAndFailureExitCode(string operation, bool debugOutput)
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await TodoExecutionService.RecordImplementationAsync(
            fixture.Root, "UWMIG014", "implemented", "Preserved source behavior.");
        const string stdout = """{"Error":"Build failed (exit code 7)."}""";
        const string stderr = "original warning and exception context\r\n";
        var process = new DevelopmentProcessRunner(new EnforcementProcessResult(7, stdout, stderr));
        var command = new UwpDevCommand(process);
        var arguments = new List<string> { operation, fixture.Root.FullName, "--raw-output" };
        if (debugOutput)
            arguments.Add("--debug-output");
        var originalOut = Console.Out;
        var originalError = Console.Error;
        using var output = new StringWriter();
        using var errors = new StringWriter();
        try
        {
            Console.SetOut(output);
            Console.SetError(errors);
            var parsed = command.Parse(arguments.ToArray());
            Assert.AreEqual(7, await parsed.InvokeAsync(parsed.InvocationConfiguration, CancellationToken.None));
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }
        Assert.AreEqual(stdout, output.ToString());
        Assert.AreEqual(stderr, errors.ToString());
        Assert.HasCount(1, process.Calls);
    }

    [TestMethod]
    public async Task DevelopmentCommandReturnsDiagnosticIndexAndArchivesTheCompleteResult()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await TodoExecutionService.RecordImplementationAsync(
            fixture.Root, "UWMIG014", "implemented", "Preserved source behavior.");
        var process = new DevelopmentProcessRunner(
            new EnforcementProcessResult(1, """{"Error":"Build failed."}""", "Page.xaml(16,11): error WMC0010: Invalid member."));
        var command = new UwpDevCommand(process);
        var original = Console.Out;
        using var output = new StringWriter();
        try
        {
            Console.SetOut(output);
            var parsed = command.Parse(["build", fixture.Root.FullName]);
            Assert.AreEqual(1, await parsed.InvokeAsync(parsed.InvocationConfiguration, CancellationToken.None));
        }
        finally { Console.SetOut(original); }
        using var document = JsonDocument.Parse(output.ToString());
        var root = document.RootElement;
        Assert.AreEqual("WMC0010", root.GetProperty("Diagnostics")[0].GetProperty("code").GetString());
        Assert.AreEqual("compiler-errors-reported",
            root.GetProperty("DiagnosticSummary").GetProperty("Status").GetString());
        Assert.IsTrue(File.Exists(fixture.Path(root.GetProperty("ResultPath").GetString()!)));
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
            var status = document.RootElement.GetProperty("entries")[0].GetProperty("value");
            Assert.AreEqual(implemented ? "implementation-review" : "implementation",
                status.GetProperty("phase").GetString());
            Assert.AreEqual(implemented ? 1 : 0,
                status.GetProperty("todoProgress").GetProperty("todos").GetProperty("implemented").GetInt32());
            Assert.AreEqual(implemented ? 0 : 1,
                status.GetProperty("todoProgress").GetProperty("pendingFirstPass").GetInt32());
            StringAssert.Contains(status.GetProperty("items")[0].GetProperty("showCommand").GetString()!,
                "uwp todo show");
        }
        else
        {
            Assert.AreEqual("not-assessed", document.RootElement.GetProperty("verificationStatus").GetString());
            Assert.AreEqual("review-implementation", document.RootElement.GetProperty("nextOperation").GetString());
            Assert.AreEqual(1, document.RootElement.GetProperty("attempt").GetInt32());
            Assert.IsFalse(document.RootElement.TryGetProperty("todo", out _));
            Assert.IsFalse(document.RootElement.TryGetProperty("history", out _));
        }
    }

    [TestMethod]
    public async Task ShowPagesPreserveOriginalGuidanceLargeStringsAndHistory()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        var report = await fixture.LoadReportAsync();
        var text = string.Concat(Enumerable.Repeat("\u4e2d\U0001f680\"\\\n", 3000));
        report.Todos[0].Guidance = new()
        {
            ReasonCode = "source-contract",
            Facts = Enumerable.Range(0, 100).Select(index => new MigrationGuidanceFact
            {
                Id = $"consumer:{index}",
                Summary = $"Preserve source consumer {index}.",
                Locations = [new() { Path = $"Views/Consumer{index}.cs", Line = index + 1 }]
            }).ToList(),
            CandidateStrategies =
            [
                new()
                {
                    Id = "preserve-contract",
                    Summary = text,
                    Preconditions = ["Keep the actual owner."],
                    Actions = ["Preserve members, events, errors and lifetime."],
                    Risks = ["A compatible signature does not establish behavior."]
                }
            ],
            ForbiddenShortcuts = ["Do not remove the consumer."],
            CompletionConditions = ["Review the affected behavior separately."]
        };
        await fixture.SaveReportAsync(report);
        await TodoExecutionService.RecordImplementationAsync(
            fixture.Root, "UWMIG014", "failed", "The consumer still fails.", "consumer-failed");
        var originalReport = await File.ReadAllBytesAsync(fixture.Path("migration-report.json"));
        var originalProgress = await File.ReadAllBytesAsync(fixture.Path(EnforcementStore.TodoProgressPath));
        var (actual, pages) = await ReadPagesAsync("show", fixture.Root.FullName, "UWMIG014");
        Assert.IsGreaterThan(1, pages);
        var expected = new Dictionary<string, string>(StringComparer.Ordinal);
        AddLeaves(JsonSerializer.SerializeToNode(report.Todos[0], EnforcementStore.JsonOptions), "/todo", expected);
        foreach (var (path, value) in expected)
            Assert.AreEqual(value, actual[path], path);
        Assert.HasCount(expected.Count, actual.Where(item => item.Key.StartsWith("/todo/", StringComparison.Ordinal)));
        Assert.AreEqual(JsonSerializer.Serialize(text), actual["/todo/guidance/candidateStrategies/0/summary"]);
        Assert.AreEqual("\"consumer-failed\"", actual["/history/0/failureSignature"]);
        Assert.AreEqual("\"not-assessed\"", actual["/verificationStatus"]);
        CollectionAssert.AreEqual(originalReport, await File.ReadAllBytesAsync(fixture.Path("migration-report.json")));
        CollectionAssert.AreEqual(originalProgress, await File.ReadAllBytesAsync(fixture.Path(EnforcementStore.TodoProgressPath)));
    }

    [TestMethod]
    public async Task StatusPagesCoverEveryTodoWithoutGuidanceAndPrioritizeRequiredWork()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        var report = await fixture.LoadReportAsync();
        var summary = new string('s', 12000);
        report.Todos = Enumerable.Range(0, 60).Select(index => new MigrationTodo
        {
            Id = $"DISC{index}",
            Category = "source-contract",
            Priority = index == 0 ? "optional" : "required",
            Summary = index == 0 ? summary : $"Preserve consumer {index}.",
            Reason = "Preserve the source.",
            Locations = [new() { Path = $"View{index}.cs" }],
            Guidance = new() { ReasonCode = "source-contract", ForbiddenShortcuts = [new string('x', 20000)] }
        }).ToList();
        await fixture.SaveReportAsync(report);
        var (actual, pages) = await ReadPagesAsync("status", fixture.Root.FullName);
        Assert.IsGreaterThan(1, pages);
        Assert.AreEqual(JsonSerializer.Serialize(summary), actual["/items/0/summary"]);
        for (var index = 0; index < report.Todos.Count; index++)
        {
            Assert.AreEqual(JsonSerializer.Serialize(report.Todos[index].Id), actual[$"/items/{index}/id"]);
            Assert.AreEqual("1", actual[$"/items/{index}/locationCount"]);
            StringAssert.Contains(actual[$"/items/{index}/showCommand"], $"DISC{index}");
        }
        Assert.AreEqual(60, actual.Keys.Count(key => key.EndsWith("/id", StringComparison.Ordinal)));
        Assert.IsFalse(actual.Keys.Any(key => key.Contains("guidance", StringComparison.Ordinal)));
        Assert.IsFalse(actual.Keys.Any(key => key.Contains("humanValidationItems", StringComparison.Ordinal)));
        StringAssert.Contains(JsonSerializer.Deserialize<string>(actual["/currentAction"])!, "'DISC1'");
        Assert.AreEqual("59", actual["/todoProgress/todos/required"]);
        Assert.AreEqual("60", actual["/todoProgress/pendingFirstPass"]);
        Assert.IsFalse(File.Exists(fixture.Path(EnforcementStore.TodoProgressPath)));
    }

    [TestMethod]
    [DataRow("stale")]
    [DataRow("history")]
    [DataRow("malformed")]
    [DataRow("out-of-range")]
    public async Task ShowRejectsInvalidContinuationRatherThanMixingOrOmittingContent(string mutation)
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        var report = await fixture.LoadReportAsync();
        report.Todos[0].Reason = new string('x', 20000);
        await fixture.SaveReportAsync(report);
        var first = await InvokeAsync("show", fixture.Root.FullName, "UWMIG014");
        Assert.AreEqual(0, first.ExitCode);
        var page = JsonNode.Parse(first.Output)!;
        var cursor = page["nextCursor"]!.GetValue<string>();
        if (mutation == "stale")
        {
            report.Todos[0].Reason += "Changed source facts.";
            await fixture.SaveReportAsync(report);
        }
        else if (mutation == "history")
            await TodoExecutionService.RecordImplementationAsync(
                fixture.Root, "UWMIG014", "failed", "New runtime observation.", "new-failure");
        else
            cursor = mutation == "malformed"
                ? "invalid"
                : $"{page["contentVersion"]!.GetValue<string>()}:2147483647";
        var result = await InvokeAsync("show", fixture.Root.FullName, "UWMIG014", "--cursor", cursor);
        Assert.AreEqual(1, result.ExitCode);
        var error = JsonNode.Parse(result.Output)!;
        Assert.AreEqual("error", error["status"]!.GetValue<string>());
        StringAssert.Contains(error["error"]!.GetValue<string>(), "cursor");
        Assert.AreEqual(mutation == "history", File.Exists(fixture.Path(EnforcementStore.TodoProgressPath)));
    }

    [TestMethod]
    public async Task RecordAcknowledgementDoesNotRepeatLargeGuidanceOrDiscardHistory()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        var report = await fixture.LoadReportAsync();
        report.Todos[0].Reason = new string('x', 30000);
        await fixture.SaveReportAsync(report);
        var summary = new string('s', 12000);
        var result = await InvokeAsync("record", fixture.Root.FullName, "UWMIG014",
            "--outcome", "failed", "--summary", summary, "--failure-signature", "runtime-failed");
        Assert.AreEqual(0, result.ExitCode);
        Assert.IsLessThanOrEqualTo(UwpTodoOutput.MaximumBytes, Encoding.UTF8.GetByteCount(result.Output));
        var acknowledgement = JsonNode.Parse(result.Output)!;
        Assert.AreEqual("pending", acknowledgement["implementationStatus"]!.GetValue<string>());
        Assert.AreEqual("not-assessed", acknowledgement["verificationStatus"]!.GetValue<string>());
        Assert.IsFalse(acknowledgement.AsObject().ContainsKey("todo"));
        Assert.IsFalse(acknowledgement.AsObject().ContainsKey("history"));
        var (actual, _) = await ReadPagesAsync("show", fixture.Root.FullName, "UWMIG014");
        Assert.AreEqual(JsonSerializer.Serialize(summary), actual["/history/0/summary"]);
        Assert.AreEqual("\"runtime-failed\"", actual["/history/0/failureSignature"]);
    }

    [TestMethod]
    public async Task DiscoverCommandPreservesBusinessStateContextWithoutSurfaceBindings()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();

        var result = await InvokeAsync("discover", fixture.Root.FullName, "DISC001",
            "--category", "selection", "--priority", "required",
            "--summary", "Preserve selection behavior.", "--reason", "Selection requires source-preserving dispatch.",
            "--phase", "implementation", "--signature", "selection-dispatch",
            "--evidence", "Page.xaml.cs", "--affected-state", "selection-active", "--affected-state", "selection-empty");

        Assert.AreEqual(0, result.ExitCode, result.Output);
        var todo = JsonNode.Parse(result.Output)!;
        Assert.AreEqual("selection-active", todo["affectedStates"]![0]!.GetValue<string>());
        Assert.AreEqual("selection-empty", todo["affectedStates"]![1]!.GetValue<string>());
        Assert.IsFalse(todo.AsObject().ContainsKey("affectedSurfaces"));
        var (shown, _) = await ReadPagesAsync("show", fixture.Root.FullName, "DISC001");
        Assert.AreEqual("\"Preserve selection behavior.\"", shown["/humanValidationItems/0/behavior"]);
    }

    private static async Task<(Dictionary<string, string> Leaves, int Pages)> ReadPagesAsync(params string[] arguments)
    {
        var leaves = new Dictionary<string, string>(StringComparer.Ordinal);
        var texts = new Dictionary<string, StringBuilder>(StringComparer.Ordinal);
        var cursors = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;
        var pages = 0;
        do
        {
            var result = await InvokeAsync(cursor is null ? arguments : [.. arguments, "--cursor", cursor]);
            Assert.AreEqual(0, result.ExitCode, result.Output);
            Assert.IsLessThanOrEqualTo(UwpTodoOutput.MaximumBytes, Encoding.UTF8.GetByteCount(result.Output));
            var page = JsonNode.Parse(result.Output)!;
            foreach (var entry in page["entries"]!.AsArray())
            {
                var path = entry!["path"]!.GetValue<string>();
                if (entry.AsObject().ContainsKey("value"))
                    AddLeaves(entry["value"], path, leaves);
                else
                {
                    if (!texts.TryGetValue(path, out var text))
                        texts.Add(path, text = new StringBuilder());
                    Assert.AreEqual(text.Length, entry["textOffset"]!.GetValue<int>());
                    text.Append(entry["text"]!.GetValue<string>());
                    Assert.IsLessThanOrEqualTo(entry["textLength"]!.GetValue<int>(), text.Length);
                }
            }
            var hasMore = page["hasMore"]!.GetValue<bool>();
            cursor = hasMore ? page["nextCursor"]!.GetValue<string>() : null;
            if (hasMore)
            {
                Assert.IsTrue(cursors.Add(cursor!));
                StringAssert.Contains(page["nextCommand"]!.GetValue<string>(), $"--cursor '{cursor}'");
            }
            else
                Assert.IsNull(page["nextCommand"]);
            pages++;
            Assert.IsLessThan(500, pages);
        } while (cursor is not null);
        foreach (var (path, text) in texts)
            leaves.Add(path, JsonSerializer.Serialize(text.ToString()));
        return (leaves, pages);
    }

    private static void AddLeaves(JsonNode? value, string path, Dictionary<string, string> leaves)
    {
        if (value is JsonObject obj && obj.Count > 0)
        {
            foreach (var property in obj)
                AddLeaves(property.Value,
                    $"{path}/{property.Key.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal)}",
                    leaves);
        }
        else if (value is JsonArray array && array.Count > 0)
        {
            for (var index = 0; index < array.Count; index++)
                AddLeaves(array[index], $"{path}/{index}", leaves);
        }
        else
            leaves.Add(path, value?.ToJsonString() ?? "null");
    }

    private static async Task<(int ExitCode, string Output)> InvokeAsync(params string[] arguments)
    {
        var original = Console.Out;
        using var output = new StringWriter();
        try
        {
            Console.SetOut(output);
            var parsed = new UwpTodoCommand().Parse(arguments);
            var exitCode = await parsed.InvokeAsync(parsed.InvocationConfiguration, CancellationToken.None);
            return (exitCode, output.ToString());
        }
        finally { Console.SetOut(original); }
    }
}
