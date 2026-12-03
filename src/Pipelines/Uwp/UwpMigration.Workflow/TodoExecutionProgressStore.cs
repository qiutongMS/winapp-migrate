// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using UwpMigration.Contracts;

namespace UwpMigration.Workflow;

internal static class TodoExecutionProgressStore
{
    internal static async Task<TodoExecutionContext> LoadBookkeepingAsync(
        DirectoryInfo target, CancellationToken token)
    {
        var files = await UwpWorkspaceStore.LoadReportAsync(target, token);
        var progress = await UwpWorkspaceStore.ReadAsync<TodoExecutionProgressDocument>(
            files.Target, UwpWorkspaceStore.TodoProgressPath, token) ?? new();
        if (progress.SchemaVersion != TodoExecutionProgressDocument.CurrentSchemaVersion)
            throw new InvalidDataException($"todo-progress.json schemaVersion '{progress.SchemaVersion}' is not supported.");
        if (progress.FirstDevelopmentStartedAt == default(DateTimeOffset))
            throw new InvalidDataException("todo-progress.json contains an invalid first development start.");
        if (progress.Todos is null || progress.Todos.Any(item => item is null ||
            string.IsNullOrWhiteSpace(item.TodoId) || item.Events is null ||
            item.Events.Any(entry => entry is null || entry.Outcome is not ("implemented" or "failed") ||
                string.IsNullOrWhiteSpace(entry.Summary) || entry.RecordedAt == default || entry.Evidence is null)) ||
            progress.Todos.Select(item => item.TodoId).Distinct(StringComparer.Ordinal).Count() != progress.Todos.Count)
            throw new InvalidDataException("todo-progress.json contains invalid TODO implementation history.");
        return new(files.Report, progress);
    }

    internal static Task SaveAsync(
        DirectoryInfo target, TodoExecutionProgressDocument progress, CancellationToken token) =>
        UwpWorkspaceStore.WriteAtomicAsync(target, UwpWorkspaceStore.TodoProgressPath, progress, token);
}

internal sealed record TodoExecutionContext(MigrationReport Report, TodoExecutionProgressDocument Progress);
