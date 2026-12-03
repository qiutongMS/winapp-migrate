// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using UwpMigration.Contracts;
using UwpMigration.Mechanical;

namespace UwpMigration.Workflow;

public static class TodoExecutionService
{
    public const string FirstPassImplementation =
        "Complete and record the first implementation pass for every migration TODO before the first uwp dev build/run. Parallelize disjoint source changes and integrate them first; do not mark unfinished work implemented.";

    public const string ImplementationReview =
        "Run uwp verify, build and launch with uwp dev, and test the TODO completion conditions using WinApp UI and source-specific checks. Report unverified behavior separately.";

    public static async Task<TodoStatusSummary> StatusAsync(
        DirectoryInfo target, CancellationToken cancellationToken = default)
    {
        await using var operationLock = await UwpWorkspaceStore.AcquireLockAsync(target, cancellationToken);
        var context = await TodoExecutionProgressStore.LoadBookkeepingAsync(target, cancellationToken);
        return TodoStatusService.Build(context.Report.Todos.Select(todo => Assess(context, todo)).ToArray(), context.Progress);
    }

    internal static async Task BeginDevelopmentAsync(
        DirectoryInfo target, DateTimeOffset startedAt, CancellationToken token)
    {
        var context = await TodoExecutionProgressStore.LoadBookkeepingAsync(target, token);
        if (context.Progress.FirstDevelopmentStartedAt is not null)
            return;
        var pending = context.Report.Todos.Where(todo => !IsImplemented(context, todo)).Select(todo => todo.Id).ToArray();
        if (pending.Length > 0)
            throw new InvalidDataException($"{FirstPassImplementation} Pending TODOs: {string.Join(", ", pending)}.");
        context.Progress.FirstDevelopmentStartedAt = startedAt;
        await TodoExecutionProgressStore.SaveAsync(target, context.Progress, token);
    }

    public static async Task<TodoExecutionAssessment> RecordImplementationAsync(
        DirectoryInfo target, string todoId, string outcome, string summary,
        string? failureSignature = null, string? retryCondition = null,
        IReadOnlyList<string>? evidence = null, CancellationToken cancellationToken = default)
    {
        RequireText(todoId, nameof(todoId));
        RequireText(summary, nameof(summary));
        if (outcome is not ("implemented" or "failed"))
            throw new InvalidDataException("TODO implementation outcome must be 'implemented' or 'failed'.");
        await using var operationLock = await UwpWorkspaceStore.AcquireLockAsync(target, cancellationToken);
        var context = await TodoExecutionProgressStore.LoadBookkeepingAsync(target, cancellationToken);
        var todo = context.Report.Todos.SingleOrDefault(item => item.Id == todoId) ??
            throw new InvalidDataException($"migration-report.json does not contain TODO '{todoId}'.");
        var progress = context.Progress.Todos.SingleOrDefault(item => item.TodoId == todoId);
        if (progress is null)
        {
            progress = new() { TodoId = todoId };
            context.Progress.Todos.Add(progress);
        }
        progress.Events.Add(new()
        {
            Outcome = outcome,
            Summary = summary,
            FailureSignature = failureSignature,
            RetryCondition = retryCondition,
            Evidence = Normalize(evidence ?? []),
            RecordedAt = DateTimeOffset.UtcNow
        });
        await TodoExecutionProgressStore.SaveAsync(target, context.Progress, cancellationToken);
        return Assess(context, todo);
    }

    public static async Task<MigrationTodo> DiscoverAsync(
        DirectoryInfo target, string todoId, string category, string priority, string summary,
        string reason, string phase, string signature, IReadOnlyList<string>? evidence = null,
        IReadOnlyList<string>? locations = null, IReadOnlyList<string>? affectedFeatures = null,
        IReadOnlyList<string>? touchPaths = null, IReadOnlyList<string>? conflictKeys = null,
        CancellationToken cancellationToken = default)
    {
        RequireText(todoId, nameof(todoId));
        RequireText(category, nameof(category));
        RequireText(summary, nameof(summary));
        RequireText(reason, nameof(reason));
        RequireText(phase, nameof(phase));
        RequireText(signature, nameof(signature));
        if (priority is not ("required" or "recommended" or "optional"))
            throw new InvalidDataException("Discovered TODO priority must be required, recommended, or optional.");
        var paths = Normalize(evidence ?? []);
        if (paths.Count == 0)
            throw new InvalidDataException("A discovered TODO requires at least one evidence path.");
        await using var operationLock = await UwpWorkspaceStore.AcquireLockAsync(target, cancellationToken);
        var files = await UwpWorkspaceStore.LoadReportAsync(target, cancellationToken);
        if (files.Report.Todos.Any(todo => todo.Id == todoId))
            throw new InvalidDataException($"migration-report.json already contains TODO '{todoId}'.");
        var todo = new MigrationTodo
        {
            Id = todoId,
            Category = category,
            Priority = priority,
            Origin = "discovered",
            Summary = summary,
            Reason = reason,
            Locations = Normalize(locations ?? []).Select(path => new MigrationLocation { Path = path }).ToList(),
            AffectedFeatures = Normalize(affectedFeatures ?? []),
            TouchSet = new() { Paths = Normalize(touchPaths ?? []), ConflictKeys = Normalize(conflictKeys ?? []) },
            Discovery = new() { Phase = phase, Signature = signature, Evidence = paths }
        };
        files.Report.Todos.Add(todo);
        files.Report.Summary.TodoCategories = files.Report.Todos.Count;
        await MigrationReportStore.WriteAtomicAsync(files.ReportPath, files.Report, cancellationToken);
        return todo;
    }

    private static TodoExecutionAssessment Assess(TodoExecutionContext context, MigrationTodo todo)
    {
        var progress = context.Progress.Todos.SingleOrDefault(item => item.TodoId == todo.Id);
        var implemented = IsImplemented(context, todo);
        return new()
        {
            Todo = todo,
            ImplementationStatus = implemented ? "implemented" : "pending",
            VerificationStatus = "not-assessed",
            Attempt = progress?.Events.Count ?? 0,
            History = progress is null ? [] : [.. progress.Events],
            NextOperation = implemented ? "review-implementation" : "record-implementation",
            NextCommand = context.Progress.FirstDevelopmentStartedAt is null &&
                context.Report.Todos.Any(item => !IsImplemented(context, item))
                    ? FirstPassImplementation : ImplementationReview
        };
    }

    private static bool IsImplemented(TodoExecutionContext context, MigrationTodo todo) =>
        context.Progress.Todos.SingleOrDefault(item => item.TodoId == todo.Id)?.Events.LastOrDefault()?.Outcome == "implemented";

    private static List<string> Normalize(IEnumerable<string> values) =>
        values.Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

    private static void RequireText(string value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"{name} cannot be null, empty, or whitespace.", name);
    }
}
