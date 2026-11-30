// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

namespace UwpMigration.Enforcement;

internal static class TodoStatusService
{
    internal static TodoStatusSummary Build(
        IReadOnlyList<TodoExecutionAssessment> assessments,
        TodoExecutionProgressDocument progress)
    {
        var required = assessments.Where(assessment =>
            assessment.Todo.Priority.Equals("required", StringComparison.OrdinalIgnoreCase)).ToArray();
        var pendingImplementation = required.Where(assessment =>
            assessment.ImplementationStatus == "pending").ToArray();
        var handoffs = required.SelectMany(assessment => assessment.HumanValidationItems).ToList();
        var current = pendingImplementation.FirstOrDefault() ??
            required.FirstOrDefault();
        return new TodoStatusSummary
        {
            Phase = pendingImplementation.Length > 0 ? "implementation" : "acceptance",
            Todos = new MigrationTodoProgressSummary
            {
                Required = required.Length,
                PendingImplementation = pendingImplementation.Length,
                Implemented = required.Count(assessment => assessment.ImplementationStatus == "implemented")
            },
            TotalAttempts = progress.Todos.Sum(todo => todo.Attempt),
            CurrentAction = current?.NextCommand ??
                "Prepare the surface inventory and start explicit machine acceptance.",
            NextCheckpoint = pendingImplementation.Length > 0 ? "Complete a round of TODO implementation using normal development tools." :
                "Prepare the source surface inventory and start explicit machine acceptance.",
            LatestFailureSignature = progress.Todos.SelectMany(todo => todo.Events)
                .Where(item => !string.IsNullOrWhiteSpace(item.FailureSignature))
                .MaxBy(item => item.RecordedAt)?.FailureSignature,
            HumanValidationItems = handoffs
        };
    }
}
