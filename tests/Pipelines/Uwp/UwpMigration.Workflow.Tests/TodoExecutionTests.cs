// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Text.Json.Nodes;

namespace UwpMigration.Workflow.Tests;

[TestClass]
public sealed class TodoExecutionTests
{
    [TestMethod]
    public async Task ImplementationRecordsDoNotClaimBehavioralVerification()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        Assert.AreEqual("implementation", (await TodoExecutionService.StatusAsync(fixture.Root)).Phase);
        var result = await TodoExecutionService.RecordImplementationAsync(fixture.Root, "UWMIG014", "implemented", "Preserved source selection.");
        Assert.AreEqual("implemented", result.ImplementationStatus);
        Assert.AreEqual("not-assessed", result.VerificationStatus);
        Assert.AreEqual("review-implementation", result.NextOperation);
        Assert.AreEqual("implementation-review", (await TodoExecutionService.StatusAsync(fixture.Root)).Phase);
    }

    [TestMethod]
    public async Task FailureHistoryDoesNotAuthorizeOrPreventAnotherImplementation()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        var failed = await TodoExecutionService.RecordImplementationAsync(fixture.Root, "UWMIG014", "failed",
            "The source selection contract remains incomplete.", "selection-missing", "Preserve explicit selection.", ["selection-diagnostic.json"]);
        Assert.AreEqual("pending", failed.ImplementationStatus);
        var repaired = await TodoExecutionService.RecordImplementationAsync(fixture.Root, "UWMIG014", "implemented", "Preserved selection.");
        Assert.AreEqual("implemented", repaired.ImplementationStatus);
        Assert.AreEqual("not-assessed", repaired.VerificationStatus);
        Assert.AreEqual(2, repaired.Attempt);
        Assert.AreEqual("selection-missing", repaired.History[0].FailureSignature);
        Assert.AreEqual("Preserve explicit selection.", repaired.History[0].RetryCondition);
        CollectionAssert.AreEqual(new[] { "selection-diagnostic.json" }, repaired.History[0].Evidence);
        Assert.AreEqual("implemented", repaired.History[1].Outcome);
    }

    [TestMethod]
    [DataRow("3.0")]
    [DataRow("3.1")]
    public async Task LegacyHistoryIsRejectedWithoutRewritingIt(string schema)
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        var original = $$"""{"schemaVersion":"{{schema}}","todos":[]}""";
        await UwpWorkspaceStore.WriteTextAtomicAsync(fixture.Root, UwpWorkspaceStore.TodoProgressPath, original);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => TodoExecutionService.StatusAsync(fixture.Root));
        Assert.AreEqual(original, await File.ReadAllTextAsync(fixture.Path(UwpWorkspaceStore.TodoProgressPath)));
    }

    [TestMethod]
    [DataRow("missing-schema")]
    [DataRow("old-event")]
    [DataRow("invalid-outcome")]
    [DataRow("invalid-start")]
    public async Task InvalidHistoryIsRejectedWithoutReplacement(string mutation)
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await TodoExecutionService.RecordImplementationAsync(fixture.Root, "UWMIG014", "implemented", "Preserved source selection.");
        var path = fixture.Path(UwpWorkspaceStore.TodoProgressPath);
        var node = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
        if (mutation == "missing-schema") node.AsObject().Remove("schemaVersion");
        if (mutation == "old-event") node["todos"]![0]!["events"]![0]!["kind"] = "approach-selected";
        if (mutation == "invalid-outcome") node["todos"]![0]!["events"]![0]!["outcome"] = "passed";
        if (mutation == "invalid-start") node["firstDevelopmentStartedAt"] = "0001-01-01T00:00:00Z";
        var original = node.ToJsonString();
        await File.WriteAllTextAsync(path, original);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => TodoExecutionService.StatusAsync(fixture.Root));
        Assert.AreEqual(original, await File.ReadAllTextAsync(path));
    }

    [TestMethod]
    public async Task RetiredReportLabelsAreRejectedWithoutRewritingFiles()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        var path = fixture.Path("migration-report.json");
        var report = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
        report["todos"]![0]!["status"] = "verified";
        var original = report.ToJsonString();
        await File.WriteAllTextAsync(path, original);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => TodoExecutionService.StatusAsync(fixture.Root));
        Assert.AreEqual(original, await File.ReadAllTextAsync(path));
        Assert.IsFalse(File.Exists(fixture.Path(UwpWorkspaceStore.TodoProgressPath)));
    }

    [TestMethod]
    public async Task RetiredTodoKeepsHistoryWithoutBlockingCurrentTasks()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await TodoExecutionService.RecordImplementationAsync(fixture.Root, "UWMIG014", "implemented", "Repaired.");
        var report = await fixture.LoadReportAsync();
        report.Todos.Clear();
        await fixture.SaveReportAsync(report);
        var status = await TodoExecutionService.StatusAsync(fixture.Root);
        Assert.AreEqual(0, status.Todos.Required);
        Assert.AreEqual("implementation-review", status.Phase);
        var progress = await UwpWorkspaceStore.ReadAsync<TodoExecutionProgressDocument>(fixture.Root, UwpWorkspaceStore.TodoProgressPath);
        Assert.AreEqual("UWMIG014", progress!.Todos.Single().TodoId);
    }

    [TestMethod]
    public async Task DiscoveredObligationRetainsCategoryScopeAndEvidence()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        var todo = await TodoExecutionService.DiscoverAsync(fixture.Root, "DISC001", "dispatcher", "required", "Preserve UI dispatch.",
            "The callback needs UI-thread dispatch.", "implementation", "dispatcher-obligation",
            ["dispatcher-diagnostic.json"], ["Page.xaml.cs"], touchPaths: ["Page.xaml.cs"]);
        Assert.AreEqual("dispatcher", todo.Category);
        Assert.AreEqual("discovered", todo.Origin);
        Assert.AreEqual("dispatcher-obligation", todo.Discovery!.Signature);
        CollectionAssert.AreEqual(new[] { "Page.xaml.cs" }, todo.TouchSet.Paths);
        Assert.AreEqual("DISC001", (await fixture.LoadReportAsync()).Todos.Last().Id);
    }

    [TestMethod]
    public async Task ConcurrentRecordsKeepEveryImplementationAttempt()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await Task.WhenAll(Enumerable.Range(0, 6).Select(index =>
            TodoExecutionService.RecordImplementationAsync(fixture.Root, "UWMIG014", "failed", $"Attempt {index}.")));
        var status = await TodoExecutionService.StatusAsync(fixture.Root);
        Assert.AreEqual(6, status.TotalAttempts);
        var progress = await UwpWorkspaceStore.ReadAsync<TodoExecutionProgressDocument>(fixture.Root, UwpWorkspaceStore.TodoProgressPath);
        Assert.AreEqual(6, progress!.Todos.Single().Events.Select(item => item.Summary).Distinct().Count());
    }
}
