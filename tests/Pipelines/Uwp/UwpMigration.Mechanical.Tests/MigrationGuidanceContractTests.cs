// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Text.Json;
using System.Text.Json.Nodes;
using UwpMigration.Contracts;

namespace UwpMigration.Mechanical.Tests;

[TestClass]
public class MigrationGuidanceContractTests
{
    [TestMethod]
    public void Guidance_RoundTripsThroughSourceGeneratedJson()
    {
        var report = new MigrationReport
        {
            Source = new MigrationProject { Root = "source" },
            Target = new MigrationProject { Root = "target" },
            Todos =
            [
                new()
                {
                    Id = "UWMIG999",
                    Category = "test",
                    Priority = "required",
                    Summary = "Repair a deterministic condition.",
                    Reason = "A deterministic fact requires semantic repair.",
                    Locations = [new() { Path = "View.xaml", Line = 12 }],
                    AffectedStates = ["selected-item"],
                    Guidance = new MigrationRepairGuidance
                    {
                        ReasonCode = "test-reason",
                        Facts =
                        [
                            new()
                            {
                                Id = "test-fact",
                                Summary = "The target contains the test condition.",
                                Authority = "authoritative-detection",
                                Locations = [new() { Path = "Selector.cs", Line = 8 }]
                            }
                        ],
                        Classification = new MigrationGuidanceClassification
                        {
                            Status = "ambiguous",
                            Summary = "Two project-specific contracts are plausible.",
                            Candidates =
                            [
                                new()
                                {
                                    Type = "owner-a",
                                    Confidence = "medium",
                                    Reason = "The first owner is reachable."
                                }
                            ],
                            DiscriminatingTests = ["Probe the owning window."]
                        },
                        MechanicallyAppliedTransforms =
                        [
                            new()
                            {
                                Id = "TEST-TRANSFORM",
                                Summary = "Applied the safe portion."
                            }
                        ],
                        CandidateStrategies =
                        [
                            new()
                            {
                                Id = "test-strategy",
                                Summary = "Use the explicit target contract.",
                                Actions = ["Apply the target contract."],
                                Preconditions = ["The owner is known."],
                                Risks = ["The wrong owner changes behavior."]
                            }
                        ],
                        ForbiddenShortcuts = ["Do not guess the owner."],
                        CompletionConditions = ["Review selection handling and report unexercised behavior."],
                        CompletionChecks =
                        [
                            new()
                            {
                                Id = "test-check",
                                Summary = "Review the source selection contract.",
                                VerificationKind = "implementation-review",
                                Target = "UWMIG999",
                                Expected = "source-contract-preserved"
                            }
                        ]
                    }
                }
            ]
        };

        var json = JsonSerializer.Serialize(
            report,
            MigrateJsonContext.Default.MigrationReport);
        var roundTripped = JsonSerializer.Deserialize(
            json,
            MigrateJsonContext.Default.MigrationReport)!;

        Assert.AreEqual("2.0", roundTripped.SchemaVersion);
        CollectionAssert.AreEqual(new[] { "selected-item" }, roundTripped.Todos.Single().AffectedStates);
        var guidance = roundTripped.Todos.Single().Guidance!;
        Assert.AreEqual("test-reason", guidance.ReasonCode);
        Assert.AreEqual("test-fact", guidance.Facts.Single().Id);
        Assert.AreEqual(
            "authoritative-detection",
            guidance.Facts.Single().Authority);
        Assert.AreEqual(8, guidance.Facts.Single().Locations.Single().Line);
        Assert.AreEqual("ambiguous", guidance.Classification!.Status);
        Assert.AreEqual(
            "medium",
            guidance.Classification.Candidates.Single().Confidence);
        Assert.IsFalse(guidance.CandidateStrategiesExhaustive);
        Assert.AreEqual(
            "TEST-TRANSFORM",
            guidance.MechanicallyAppliedTransforms.Single().Id);
        Assert.AreEqual(
            "test-strategy",
            guidance.CandidateStrategies.Single().Id);
        CollectionAssert.AreEqual(
            new[] { "Do not guess the owner." },
            guidance.ForbiddenShortcuts);
        CollectionAssert.AreEqual(
            new[] { "Review selection handling and report unexercised behavior." },
            guidance.CompletionConditions);
        Assert.AreEqual(
            "implementation-review",
            guidance.CompletionChecks.Single().VerificationKind);
        Assert.AreEqual(
            "UWMIG999",
            roundTripped.Todos.Single().Id);
    }

    [TestMethod]
    [DataRow("state-set")]
    [DataRow("surface-check")]
    [DataRow("surface-binding")]
    [DataRow("build-attestation")]
    [DataRow("report-collection-status")]
    [DataRow("todo-resolution-evidence")]
    [DataRow("missing-checks")]
    [DataRow("missing-expected")]
    public void TodoContract_RejectsRetiredOrIncompleteCompletionProtocol(string mutation)
    {
        var todo = CurrentReviewTodo();
        if (mutation == "missing-checks")
            todo.Guidance!.CompletionChecks.Clear();
        else if (mutation == "missing-expected")
            todo.Guidance!.CompletionChecks[0].Expected = "";
        else
            todo.Guidance!.CompletionChecks[0].VerificationKind = mutation;

        Assert.ThrowsExactly<InvalidDataException>(() =>
            MigrationTodoValidator.ValidatePersisted([todo]));
    }

    [TestMethod]
    [DataRow("affectedSurfaces")]
    [DataRow("checkIds")]
    [DataRow("assertionIds")]
    [DataRow("validation")]
    public void TodoContract_RejectsRetiredJsonNames(string property)
    {
        var report = new MigrationReport
        {
            Source = new MigrationProject { Root = "source" },
            Target = new MigrationProject { Root = "target" },
            Todos = [CurrentReviewTodo()]
        };
        var node = JsonNode.Parse(JsonSerializer.Serialize(
            report, MigrateJsonContext.Default.MigrationReport))!;
        if (property == "validation")
            node[property] = new JsonObject();
        else if (property == "affectedSurfaces")
            node["todos"]![0]![property] = new JsonArray("main");
        else
            node["todos"]![0]!["guidance"]!["completionChecks"]![0]![property] =
                new JsonArray("target-reachable");
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize(
            node.ToJsonString(), MigrateJsonContext.Default.MigrationReport));
    }

    private static MigrationTodo CurrentReviewTodo() => new()
    {
        Id = "UWMIG-CURRENT",
        Category = "test",
        Priority = "required",
        Summary = "Preserve main-page behavior.",
        Reason = "Source main-page behavior needs a target implementation.",
        AffectedStates = ["main"],
        Guidance = new MigrationRepairGuidance
        {
            ReasonCode = "test",
            CompletionChecks =
            [
                new()
                {
                    Id = "main-review",
                    Summary = "Review the main-page implementation.",
                    VerificationKind = "implementation-review",
                    Target = "UWMIG-CURRENT",
                    Expected = "source-contract-preserved"
                }
            ]
        }
    };

    [TestMethod]
    [DataRow("1.6")]
    [DataRow("1.7")]
    public async Task ReportStoreRejectsRetiredSchemas(string schema)
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(
                path,
                $$"""
                {
                  "schemaVersion": "{{schema}}",
                  "source": { "root": "source" },
                  "target": { "root": "target" }
                }
                """);

            var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(
                () => MigrationReportStore.LoadAsync(
                    path,
                    CancellationToken.None));

            StringAssert.Contains(
                error.Message,
                $"schemaVersion '{schema}' is not supported");
        }
        finally
        {
            File.Delete(path);
        }
    }
}
