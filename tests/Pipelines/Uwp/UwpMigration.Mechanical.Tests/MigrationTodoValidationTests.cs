// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Text.Json;
using UwpMigration.Contracts;

namespace UwpMigration.Mechanical.Tests;

[TestClass]
public sealed class MigrationTodoValidationTests
{
    [TestMethod]
    public void Prepare_CompletesMechanicalTodoContract()
    {
        var todo = Todo("UWMIG001");
        var report = Report(todo);

        MigrationReportPreparation.Prepare(report);

        Assert.AreEqual("mechanical", todo.Origin);
        Assert.IsNull(todo.Discovery);
        Assert.IsNotNull(todo.Guidance);
        Assert.IsNotEmpty(todo.Guidance.Facts);
        Assert.IsNotEmpty(todo.Guidance.CompletionChecks);
        CollectionAssert.Contains(
            todo.AffectedFeatures,
            todo.Category);
        CollectionAssert.Contains(
            todo.TouchSet.ConflictKeys,
            $"category:{todo.Category}");
    }

    [TestMethod]
    public void Prepare_PreservesBusinessStatesWithoutGeneratingSurfaceAcceptance()
    {
        var todo = Todo("UWMIG001");
        todo.AffectedStates = ["selection-active", "selection-empty"];

        MigrationReportPreparation.Prepare(Report(todo));

        CollectionAssert.AreEqual(new[] { "selection-active", "selection-empty" }, todo.AffectedStates);
        var check = todo.Guidance!.CompletionChecks.Single();
        Assert.AreEqual("implementation-review", check.VerificationKind);
        Assert.AreEqual(todo.Id, check.Target);
        Assert.AreEqual("source-contract-preserved", check.Expected);
        MigrationTodoValidator.ValidatePersisted([todo]);
    }

    [TestMethod]
    public void Prepare_AcceptsDiscoveredTodoWithEvidence()
    {
        var todo = Todo("UWDISC001");
        todo.Origin = "discovered";
        todo.Discovery = new MigrationTodoDiscovery
        {
            Phase = "runtime",
            Signature = "startup-null-reference",
            Evidence = ["runtime/startup.json"]
        };

        MigrationReportPreparation.Prepare(Report(todo));

        Assert.AreEqual("discovered", todo.Origin);
        Assert.AreEqual("runtime", todo.Discovery.Phase);
    }

    [TestMethod]
    public void Prepare_RejectsUnknownOrigin()
    {
        var todo = Todo("UWMIG001");
        todo.Origin = "generated";

        var exception = Assert.ThrowsExactly<InvalidDataException>(() =>
            MigrationReportPreparation.Prepare(Report(todo)));

        StringAssert.Contains(exception.Message, "[invalid-todo-origin]");
    }

    [TestMethod]
    public void Prepare_RejectsIncompleteDiscovery()
    {
        var todo = Todo("UWDISC001");
        todo.Origin = "discovered";
        todo.Discovery = new MigrationTodoDiscovery
        {
            Phase = "runtime",
            Signature = "",
            Evidence = []
        };

        var exception = Assert.ThrowsExactly<InvalidDataException>(() =>
            MigrationReportPreparation.Prepare(Report(todo)));

        StringAssert.Contains(exception.Message, "[invalid-todo-discovery]");
    }

    [TestMethod]
    public void Prepare_RejectsInvalidRawNodes()
    {
        var invalidLocation = Todo("UWMIG002");
        invalidLocation.Locations = [null!];
        var invalidTouchSet = Todo("UWMIG003");
        invalidTouchSet.TouchSet = null!;

        var exception = Assert.ThrowsExactly<InvalidDataException>(() =>
            MigrationReportPreparation.Prepare(Report(
                null!,
                invalidLocation,
                invalidTouchSet)));

        StringAssert.Contains(exception.Message, "[invalid-todo-node]");
        StringAssert.Contains(exception.Message, "[invalid-location-node]");
        StringAssert.Contains(exception.Message, "[invalid-touch-set]");
    }

    [TestMethod]
    public void Prepare_RejectsInvalidClassification()
    {
        var todo = Todo("UWMIG001");
        todo.Guidance = new MigrationRepairGuidance
        {
            ReasonCode = "test",
            Classification = new MigrationGuidanceClassification
            {
                Status = "guessed",
                Summary = "Invalid classification.",
                Candidates =
                [
                    new()
                    {
                        Type = "test",
                        Confidence = "certain",
                        Reason = "Invalid confidence."
                    }
                ]
            }
        };

        var exception = Assert.ThrowsExactly<InvalidDataException>(() =>
            MigrationReportPreparation.Prepare(Report(todo)));

        StringAssert.Contains(
            exception.Message,
            "[invalid-classification-status]");
        StringAssert.Contains(
            exception.Message,
            "[invalid-classification-confidence]");
    }

    [TestMethod]
    public void Prepare_CompletesCurrentMechanicalGuidance()
    {
        var todo = Todo("UWMIG001");
        todo.Guidance = new MigrationRepairGuidance
        {
            ReasonCode = "mechanical-reason"
        };

        MigrationReportPreparation.Prepare(Report(todo));

        Assert.AreEqual("mechanical-reason", todo.Guidance.ReasonCode);
        Assert.IsNotEmpty(todo.Guidance.Facts);
        Assert.AreEqual(
            "provisional",
            todo.Guidance.Classification?.Status);
        Assert.IsNotEmpty(todo.Guidance.CandidateStrategies);
        Assert.IsNotEmpty(todo.Guidance.ForbiddenShortcuts);
        Assert.IsNotEmpty(todo.Guidance.CompletionConditions);
        Assert.IsNotEmpty(todo.Guidance.CompletionChecks);
    }

    [TestMethod]
    public async Task ReportStore_WritesValidGuidanceWithoutEnrichingIt()
    {
        var todo = Todo("UWMIG001");
        todo.Guidance = new MigrationRepairGuidance
        {
            ReasonCode = "source-contract",
            CandidateStrategiesExhaustive = true,
            CompletionChecks =
            [
                new()
                {
                    Id = "source-review",
                    Summary = "Review the source implementation.",
                    VerificationKind = "implementation-review",
                    Target = todo.Id,
                    Expected = "source-contract-preserved"
                }
            ]
        };
        var report = Report(todo);
        var original = JsonSerializer.Serialize(report, MigrateJsonContext.Default.MigrationReport);
        var path = Path.GetTempFileName();
        try
        {
            await MigrationReportStore.WriteAtomicAsync(path, report, CancellationToken.None);

            Assert.AreEqual(original, await File.ReadAllTextAsync(path));
            Assert.AreEqual(original, JsonSerializer.Serialize(report, MigrateJsonContext.Default.MigrationReport));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public async Task ReportStore_RejectsIncompleteGuidanceWithoutChangingReportOrFile()
    {
        var report = Report(Todo("UWMIG001"));
        var original = JsonSerializer.Serialize(report, MigrateJsonContext.Default.MigrationReport);
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, "existing report");

            await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
                MigrationReportStore.WriteAtomicAsync(path, report, CancellationToken.None));

            Assert.AreEqual("existing report", await File.ReadAllTextAsync(path));
            Assert.AreEqual(original, JsonSerializer.Serialize(report, MigrateJsonContext.Default.MigrationReport));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static MigrationReport Report(params MigrationTodo[] todos) =>
        new()
        {
            Source = new MigrationProject { Root = "source" },
            Target = new MigrationProject { Root = "target" },
            Todos = [.. todos]
        };

    private static MigrationTodo Todo(string id) =>
        new()
        {
            Id = id,
            Category = "test",
            Priority = "required",
            Summary = $"Resolve {id}.",
            Reason = $"{id} was detected."
        };
}
