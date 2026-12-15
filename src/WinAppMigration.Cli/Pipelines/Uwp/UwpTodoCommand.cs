// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.CommandLine;
using System.Text.Json;
using UwpMigration.Enforcement;
using WinAppMigration.Enforcement;

namespace WinAppMigration.Cli.Pipelines.Uwp;

internal sealed class UwpTodoCommand : Command
{
    public UwpTodoCommand()
        : base(
            "todo",
            "Assess implementation progress, preserve failure/evidence history, and record discovered migration work.")
    {
        Subcommands.Add(new StatusCommand());
        Subcommands.Add(new ShowCommand());
        Subcommands.Add(new RecordCommand());
        Subcommands.Add(new DiscoverCommand());
    }

    private sealed class StatusCommand : Command
    {
        internal StatusCommand()
            : base(
                "status",
                "Emit lightweight implementation bookkeeping and pending work without running acceptance checks.")
        {
            var target = TargetArgument();
            var cursor = CursorOption();
            Arguments.Add(target);
            Options.Add(cursor);
            SetAction((result, token) => InvokeGuardedAsync(async () =>
            {
                var targetValue = result.GetValue(target)!;
                var todos = await TodoExecutionService.StatusAsync(targetValue, token);
                var command = UwpTodoOutput.Command("status", targetValue);
                var items = todos.Items.Select(item => new
                {
                    id = item.Id,
                    summary = item.Summary,
                    priority = item.Priority,
                    implementationStatus = item.ImplementationStatus,
                    locationCount = item.LocationCount,
                    showCommand = UwpTodoOutput.Command("show", targetValue, item.Id)
                }).ToArray();
                Console.Out.WriteLine(UwpTodoOutput.Page(new
                {
                    phase = todos.Phase,
                    todoProgress = new
                    {
                        todos = todos.Todos,
                        totalAttempts = todos.TotalAttempts,
                        pendingFirstPass = todos.PendingFirstPass,
                        firstDevelopmentStartedAt = todos.FirstDevelopmentStartedAt
                    },
                    latestFailureSignature = todos.LatestFailureSignature,
                    nextCheckpoint = todos.NextCheckpoint,
                    currentAction = items.FirstOrDefault(item => item.priority.Equals("required", StringComparison.OrdinalIgnoreCase)
                        && item.implementationStatus == "pending")?.showCommand
                        ?? items.FirstOrDefault(item => item.implementationStatus == "pending")?.showCommand
                        ?? todos.CurrentAction,
                    items
                }, command, result.GetValue(cursor)));
                return 0;
            }));
        }
    }

    private sealed class ShowCommand : Command
    {
        internal ShowCommand()
            : base("show", "Read a TODO's original guidance, implementation history, and unverified handoffs in bounded pages.")
        {
            var target = TargetArgument();
            var todoId = TodoIdArgument();
            var cursor = CursorOption();
            Arguments.Add(target);
            Arguments.Add(todoId);
            Options.Add(cursor);
            SetAction((result, token) => InvokeGuardedAsync(async () =>
            {
                var targetValue = result.GetValue(target)!;
                var id = result.GetValue(todoId)!;
                var assessment = await TodoExecutionService.ShowAsync(targetValue, id, token);
                Console.Out.WriteLine(UwpTodoOutput.Page(
                    assessment, UwpTodoOutput.Command("show", targetValue, id), result.GetValue(cursor)));
                return 0;
            }));
        }
    }

    private sealed class RecordCommand : Command
    {
        internal RecordCommand()
            : base(
                "record",
                "Record a TODO implementation result with concise failure/evidence history.")
        {
            var target = TargetArgument();
            var todoId = TodoIdArgument();
            var outcome = RequiredStringOption(
                "--outcome",
                "Outcome: implemented or failed.");
            var summary = RequiredStringOption(
                "--summary",
                "Concise description of the implementation or failure.");
            var failureSignature = new Option<string?>("--failure-signature")
            {
                Description = "Optional stable failure signature."
            };
            var retryCondition = new Option<string?>("--retry-condition")
            {
                Description = "Optional repair or retry note; not an authorization prerequisite."
            };
            var evidence = RepeatedOption(
                "--evidence",
                "Target-relative implementation or failure evidence path.");
            Arguments.Add(target);
            Arguments.Add(todoId);
            Options.Add(outcome);
            Options.Add(summary);
            Options.Add(failureSignature);
            Options.Add(retryCondition);
            Options.Add(evidence);
            SetAction((result, token) => InvokeGuardedAsync(async () =>
            {
                var assessment =
                    await TodoExecutionService.RecordImplementationAsync(
                        result.GetValue(target)!,
                        result.GetValue(todoId)!,
                        result.GetValue(outcome)!,
                        result.GetValue(summary)!,
                        result.GetValue(failureSignature),
                        result.GetValue(retryCondition),
                        result.GetValue(evidence) ?? [],
                        token);
                Write(new
                {
                    schemaVersion = "1.0",
                    todoId = assessment.Todo.Id,
                    implementationStatus = assessment.ImplementationStatus,
                    verificationStatus = assessment.VerificationStatus,
                    verificationScope = assessment.VerificationScope,
                    attempt = assessment.Attempt,
                    nextOperation = assessment.NextOperation,
                    showCommand = UwpTodoOutput.Command("show", result.GetValue(target)!, assessment.Todo.Id)
                });
                return 0;
            }));
        }

    }

    private sealed class DiscoverCommand : Command
    {
        internal DiscoverCommand()
            : base(
                "discover",
                "Add a migration obligation that was not predicted by mechanical analysis.")
        {
            var target = TargetArgument();
            var todoId = TodoIdArgument();
            var category = RequiredStringOption("--category", "Stable migration category.");
            var priority = RequiredStringOption(
                "--priority",
                "Priority: required, recommended, or optional.");
            var summary = RequiredStringOption("--summary", "Concise migration obligation.");
            var reason = RequiredStringOption("--reason", "Why this work is required.");
            var phase = RequiredStringOption(
                "--phase",
                "Discovery phase: implementation, build, runtime, or behavior.");
            var signature = RequiredStringOption(
                "--signature",
                "Stable signature for the omitted migration obligation.");
            var evidence = RepeatedRequiredOption(
                "--evidence",
                "Target-relative evidence that proves the missing migration obligation.");
            var locations = RepeatedOption("--location", "Affected target path.");
            var affectedStates = RepeatedOption("--affected-state", "Affected application or business state; descriptive context, not a surface-plan binding.");
            var affectedFeatures = RepeatedOption("--affected-feature", "Affected feature ID.");
            var touchPaths = RepeatedOption("--touch-path", "Expected implementation path.");
            var conflictKeys = RepeatedOption(
                "--conflict-key",
                "Shared implementation surface used to partition parallel TODO work.");
            Arguments.Add(target);
            Arguments.Add(todoId);
            Options.Add(category);
            Options.Add(priority);
            Options.Add(summary);
            Options.Add(reason);
            Options.Add(phase);
            Options.Add(signature);
            Options.Add(evidence);
            Options.Add(locations);
            Options.Add(affectedStates);
            Options.Add(affectedFeatures);
            Options.Add(touchPaths);
            Options.Add(conflictKeys);
            SetAction((result, token) => InvokeGuardedAsync(async () =>
            {
                var todo = await TodoExecutionService.DiscoverAsync(
                    result.GetValue(target)!,
                    result.GetValue(todoId)!,
                    result.GetValue(category)!,
                    result.GetValue(priority)!,
                    result.GetValue(summary)!,
                    result.GetValue(reason)!,
                    result.GetValue(phase)!,
                    result.GetValue(signature)!,
                    result.GetValue(evidence) ?? [],
                    result.GetValue(locations) ?? [],
                    result.GetValue(affectedStates) ?? [],
                    result.GetValue(affectedFeatures) ?? [],
                    result.GetValue(touchPaths) ?? [],
                    result.GetValue(conflictKeys) ?? [],
                    token);
                Write(todo);
                return 0;
            }));
        }
    }

    private static Argument<DirectoryInfo> TargetArgument() =>
        new("target")
        {
            Description = "Migrated target directory containing migration-report.json."
        };

    private static Option<string?> CursorOption() =>
        new("--cursor")
        {
            Description = "Continuation cursor from the preceding page. Restart without it if TODO content changes."
        };

    private static Argument<string> TodoIdArgument() =>
        new("todo-id")
        {
            Description = "Exact stable migration TODO ID."
        };

    private static Option<string> RequiredStringOption(
        string name,
        string description) =>
        new(name)
        {
            Required = true,
            Description = description
        };

    private static Option<string[]> RepeatedOption(
        string name,
        string description) =>
        new(name)
        {
            Arity = ArgumentArity.ZeroOrMore,
            AllowMultipleArgumentsPerToken = false,
            Description = description
        };

    private static Option<string[]> RepeatedRequiredOption(
        string name,
        string description) =>
        new(name)
        {
            Required = true,
            Arity = ArgumentArity.OneOrMore,
            AllowMultipleArgumentsPerToken = false,
            Description = description
        };

    private static void Write<T>(T value) =>
        Console.Out.WriteLine(
            JsonSerializer.Serialize(value, EnforcementStore.JsonOptions));

    private static async Task<int> InvokeGuardedAsync(
        Func<Task<int>> operation)
    {
        try
        {
            return await operation();
        }
        catch (Exception exception) when (
            exception is ArgumentException
            or InvalidDataException
            or IOException
            or UnauthorizedAccessException
            or EnforcementLockTimeoutException)
        {
            Write(new
            {
                schemaVersion = "1.0",
                status = exception is EnforcementLockTimeoutException ? "enforcement-busy" : "error",
                error = exception.Message
            });
            return 1;
        }
    }
}
