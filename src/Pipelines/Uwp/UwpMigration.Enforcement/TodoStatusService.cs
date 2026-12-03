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
        var pendingImplementation = assessments.Where(assessment =>
            assessment.ImplementationStatus == "pending").ToArray();
        var handoffs = required.SelectMany(assessment => assessment.HumanValidationItems).ToList();
        var current = pendingImplementation.FirstOrDefault(assessment =>
                assessment.Todo.Priority.Equals("required", StringComparison.OrdinalIgnoreCase)) ??
            pendingImplementation.FirstOrDefault() ??
            required.FirstOrDefault();
        return new TodoStatusSummary
        {
            Phase = pendingImplementation.Length > 0 ? "implementation" : "implementation-review",
            Todos = new MigrationTodoProgressSummary
            {
                Required = required.Length,
                PendingImplementation = required.Count(assessment => assessment.ImplementationStatus == "pending"),
                Implemented = required.Count(assessment => assessment.ImplementationStatus == "implemented")
            },
            TotalAttempts = progress.Todos.Sum(todo => todo.Attempt),
            PendingFirstPass = progress.FirstDevelopmentStartedAt is null ? pendingImplementation.Length : 0,
            FirstDevelopmentStartedAt = progress.FirstDevelopmentStartedAt,
            CurrentAction = current?.NextCommand ?? TodoExecutionService.ImplementationReview,
            NextCheckpoint = pendingImplementation.Length == 0 ? TodoExecutionService.ImplementationReview :
                progress.FirstDevelopmentStartedAt is null ? TodoExecutionService.FirstPassImplementation :
                "Complete the remaining TODO implementation using normal development tools.",
            LatestFailureSignature = progress.Todos.SelectMany(todo => todo.Events)
                .Where(item => !string.IsNullOrWhiteSpace(item.FailureSignature))
                .MaxBy(item => item.RecordedAt)?.FailureSignature,
            HumanValidationItems = handoffs
        };
    }
}
