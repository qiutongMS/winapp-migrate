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
                        CompletionConditions = ["The behavior is verified."]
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
            new[] { "The behavior is verified." },
            guidance.CompletionConditions);
        CollectionAssert.AreEqual(new[] { "Probe the owning window." }, guidance.Classification.DiscriminatingTests);
        Assert.AreEqual(
            "UWMIG999",
            roundTripped.Todos.Single().Id);
    }

    [TestMethod]
    [DataRow("missing-conditions")]
    [DataRow("empty-condition")]
    [DataRow("missing-tests")]
    [DataRow("empty-test")]
    public void TodoContract_RequiresCompletionConditionsAndValidationSteps(string mutation)
    {
        var todo = CurrentTodo();
        if (mutation == "missing-conditions") todo.Guidance!.CompletionConditions.Clear();
        if (mutation == "empty-condition") todo.Guidance!.CompletionConditions[0] = " ";
        if (mutation == "missing-tests") todo.Guidance!.Classification!.DiscriminatingTests.Clear();
        if (mutation == "empty-test") todo.Guidance!.Classification!.DiscriminatingTests[0] = " ";

        Assert.ThrowsExactly<InvalidDataException>(() =>
            MigrationTodoValidator.ValidatePersisted([todo]));
    }

    [TestMethod]
    [DataRow("validation")]
    [DataRow("affectedSurfaces")]
    [DataRow("completionChecks")]
    public void TodoContract_RejectsRetiredMachineContracts(string property)
    {
        var report = new MigrationReport
        {
            Source = new MigrationProject { Root = "source" },
            Target = new MigrationProject { Root = "target" },
            Todos = [CurrentTodo()]
        };
        var node = JsonNode.Parse(JsonSerializer.Serialize(
            report, MigrateJsonContext.Default.MigrationReport))!;
        if (property == "validation")
            node[property] = new JsonObject();
        else if (property == "affectedSurfaces")
            node["todos"]![0]![property] = new JsonArray("main");
        else
            node["todos"]![0]!["guidance"]![property] = new JsonArray();
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize(
            node.ToJsonString(), MigrateJsonContext.Default.MigrationReport));
    }

    private static MigrationTodo CurrentTodo() => new()
    {
        Id = "UWMIG-CURRENT",
        Category = "test",
        Priority = "required",
        Summary = "Preserve the main surface.",
        Reason = "The main surface is inventoried.",
        Guidance = new MigrationRepairGuidance
        {
            ReasonCode = "test",
            CompletionConditions = ["The main page retains source selection and error behavior."],
            Classification = new()
            {
                Status = "confirmed",
                Summary = "The source main page owns the selected item.",
                DiscriminatingTests = ["Select and clear items through the original event paths."]
            }
        }
    };

    [TestMethod]
    [DataRow("1.6")]
    [DataRow("1.7")]
    public async Task ReportStoreRejectsEarlierSchemas(string schema)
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
                  "target": { "root": "target" },
                  "validation": { "statePlan": ".migration-evidence/state-plan.json" }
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
