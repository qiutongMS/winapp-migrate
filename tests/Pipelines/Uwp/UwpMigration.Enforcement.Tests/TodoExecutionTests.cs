// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Text.Json.Nodes;
using UwpMigration.Contracts;
using WinAppMigration.Enforcement;

namespace UwpMigration.Enforcement.Tests;

[TestClass]
public sealed class TodoExecutionTests
{
    [TestMethod]
    public async Task BookkeepingIgnoresMalformedAcceptanceArtifacts()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        const string plan = ".migration-evidence/state-plan.json";
        const string build = ".migration-evidence/enforcement/build-attestation.json";
        await EnforcementStore.WriteTextAtomicAsync(fixture.Root, plan, "{");
        await EnforcementStore.WriteTextAtomicAsync(fixture.Root, build, "{");
        Assert.AreEqual("implementation", (await TodoExecutionService.StatusAsync(fixture.Root)).Phase);
        var result = await TodoExecutionService.RecordImplementationAsync(
            fixture.Root, "UWMIG014", "implemented", "Completed the implementation.");
        Assert.AreEqual("implemented", result.ImplementationStatus);
        Assert.AreEqual("not-assessed", result.VerificationStatus);
        Assert.AreEqual("review-implementation", result.NextOperation);
        var status = await TodoExecutionService.StatusAsync(fixture.Root);
        Assert.AreEqual("implementation-review", status.Phase);
        StringAssert.Contains(status.CurrentAction, "uwp dev");
        Assert.AreEqual("{", await File.ReadAllTextAsync(fixture.Path(build)));
    }

    [TestMethod]
    public async Task FailureHistoryDoesNotAuthorizeOrPreventAnotherImplementation()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        var failed = await TodoExecutionService.RecordImplementationAsync(
            fixture.Root, "UWMIG014", "failed", "The source selection contract remains incomplete.",
            "selection-missing", "Preserve explicit selection handling.", ["selection-diagnostic.json"]);
        Assert.AreEqual("pending", failed.ImplementationStatus);
        Assert.AreEqual("selection-missing", failed.History.Single().FailureSignature);
        var repaired = await TodoExecutionService.RecordImplementationAsync(
            fixture.Root, "UWMIG014", "implemented", "Preserved the selection contract.");
        Assert.AreEqual("implemented", repaired.ImplementationStatus);
        Assert.AreEqual("not-assessed", repaired.VerificationStatus);
        Assert.AreEqual("selection-missing", repaired.History[0].FailureSignature);
        Assert.AreEqual("Preserve explicit selection handling.", repaired.History[0].RetryCondition);
        CollectionAssert.AreEqual(new[] { "selection-diagnostic.json" }, repaired.History[0].Evidence);
        Assert.AreEqual("passed", repaired.History[1].Outcome);
    }

    [TestMethod]
    public async Task RecordingImplementationPreservesLegacyApproachHistory()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await EnforcementStore.WriteTextAtomicAsync(fixture.Root, EnforcementStore.TodoProgressPath, """
            {
              "schemaVersion": "3.0",
              "todos": [{
                "todoId": "UWMIG014",
                "currentApproachKey": "preserve-template",
                "currentApproachRationale": "Retain the source item presentation.",
                "attempt": 1,
                "events": [{
                  "sequence": 1,
                  "attempt": 1,
                  "kind": "approach-selected",
                  "outcome": "selected",
                  "summary": "Selected the original presentation.",
                  "approachKey": "preserve-template",
                  "recordedAt": "2026-01-01T00:00:00Z",
                  "evidence": []
                }]
              }]
            }
            """);
        var assessment = await TodoExecutionService.RecordImplementationAsync(
            fixture.Root, "UWMIG014", "implemented", "Preserved the source template.");
        Assert.AreEqual("implemented", assessment.ImplementationStatus);
        Assert.HasCount(1, assessment.History);
        var (document, error) = await EnforcementStore.TryLoadAsync<TodoExecutionProgressDocument>(
            fixture.Root, EnforcementStore.TodoProgressPath);
        Assert.IsNull(error);
        Assert.AreEqual(TodoExecutionProgressDocument.CurrentSchemaVersion, document!.SchemaVersion);
        var progress = document!.Todos.Single();
        Assert.AreEqual("preserve-template", progress.CurrentApproachKey);
        Assert.AreEqual("Retain the source item presentation.", progress.CurrentApproachRationale);
        Assert.HasCount(2, progress.Events);
        Assert.AreEqual("preserve-template", progress.Events[0].ApproachKey);
    }

    [TestMethod]
    [DataRow("old-schema")]
    [DataRow("missing-schema")]
    [DataRow("old-event")]
    public async Task RetiredProgressIsRejectedWithoutInferenceOrReplacement(string mutation)
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        await TodoExecutionService.RecordImplementationAsync(
            fixture.Root, "UWMIG014", "implemented", "Preserved source item presentation.");
        var path = fixture.Path(EnforcementStore.TodoProgressPath);
        var node = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
        if (mutation == "old-schema") node["schemaVersion"] = "2.4";
        if (mutation == "missing-schema") node.AsObject().Remove("schemaVersion");
        if (mutation == "old-event") node["todos"]![0]!["events"]![0]!["kind"] = "development-surface-verification";
        var original = node.ToJsonString();
        await File.WriteAllTextAsync(path, original);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => TodoExecutionService.StatusAsync(fixture.Root));
        Assert.AreEqual(original, await File.ReadAllTextAsync(path));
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
        var (progress, _) = await EnforcementStore.TryLoadAsync<TodoExecutionProgressDocument>(
            fixture.Root, EnforcementStore.TodoProgressPath);
        Assert.AreEqual("UWMIG014", progress!.Todos.Single().TodoId);
    }

    [TestMethod]
    public async Task DiscoveredObligationRetainsCategoryScopeAndEvidence()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        var todo = await TodoExecutionService.DiscoverAsync(
            fixture.Root, "DISC001", "dispatcher", "required", "Preserve UI dispatch.",
            "The migrated callback still needs UI-thread dispatch.", "implementation", "dispatcher-obligation",
            ["dispatcher-diagnostic.json"], ["Page.xaml.cs"],
            affectedStates: ["selection-active", "selection-empty"], touchPaths: ["Page.xaml.cs"]);
        Assert.AreEqual("dispatcher", todo.Category);
        Assert.AreEqual("discovered", todo.Origin);
        Assert.AreEqual("dispatcher-obligation", todo.Discovery!.Signature);
        CollectionAssert.AreEqual(new[] { "Page.xaml.cs" }, todo.TouchSet.Paths);
        var persisted = (await fixture.LoadReportAsync()).Todos.Last();
        Assert.AreEqual("DISC001", persisted.Id);
        CollectionAssert.AreEqual(new[] { "selection-active", "selection-empty" }, persisted.AffectedStates);
        var pending = await TodoExecutionService.ShowAsync(fixture.Root, "DISC001");
        Assert.AreEqual("implementation-review", pending.Todo.Guidance!.CompletionChecks.Single().VerificationKind);
        var handoff = pending.HumanValidationItems.Single();
        Assert.AreEqual(todo.Summary, handoff.Behavior);
        Assert.IsFalse(string.IsNullOrWhiteSpace(handoff.ExpectedOutcome));
        var implemented = await TodoExecutionService.RecordImplementationAsync(
            fixture.Root, "DISC001", "implemented", "Preserved selection dispatch; runtime behavior remains unverified.");
        Assert.AreEqual("implemented", implemented.ImplementationStatus);
        Assert.AreEqual("not-assessed", implemented.VerificationStatus);
        Assert.AreEqual(handoff.CheckId, implemented.HumanValidationItems.Single().CheckId);
        Assert.IsFalse(File.Exists(fixture.Path(".migration-evidence/state-plan.json")));
        Assert.IsFalse(File.Exists(fixture.Path(".migration-evidence/enforcement/build-attestation.json")));
    }

    [TestMethod]
    public async Task ReviewHandoffExcludesMechanicalChecksWithoutHidingBehaviorReview()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        var report = await fixture.LoadReportAsync();
        report.Todos[0].Guidance = new MigrationRepairGuidance
        {
            ReasonCode = "activation-review",
            CompletionChecks =
            [
                new() { Id = "compatibility", Summary = "Check UWP residuals.", VerificationKind = "target-uwp-compatibility", Target = "target", Expected = "passed" },
                new() { Id = "graph", Summary = "Check contained project ownership.", VerificationKind = "report-field", Target = "mechanicalVerification.targetProjectGraph.status", Expected = "passed-or-not-required" },
                new() { Id = "activation", Summary = "Review activation routing.", VerificationKind = "activation-contract-review", Target = "activationAnalysis.contracts", Expected = "Preserve activation payload handling." }
            ]
        };
        await fixture.SaveReportAsync(report);

        var assessment = await TodoExecutionService.ShowAsync(fixture.Root, "UWMIG014");

        var handoff = assessment.HumanValidationItems.Single();
        Assert.AreEqual("activation", handoff.CheckId);
        Assert.AreEqual("Review activation routing.", handoff.Behavior);
        Assert.AreEqual("Preserve activation payload handling.", handoff.ExpectedOutcome);
    }

    [TestMethod]
    public async Task DiagnosticsAssociateOnlyKnownExactTodoLocations()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        CollectionAssert.AreEqual(new[] { "UWMIG014" },
            (await TodoExecutionService.RelatedTodoIdsAsync(fixture.Root,
                DiagnosticGrouper.Group($"{fixture.Path("MainPage.xaml")}(12): error XAM0001: Invalid control."))).ToArray());
        Assert.IsEmpty(await TodoExecutionService.RelatedTodoIdsAsync(fixture.Root,
            DiagnosticGrouper.Group("Other.xaml(12): error XAM0001: Invalid control.")));
    }
}
