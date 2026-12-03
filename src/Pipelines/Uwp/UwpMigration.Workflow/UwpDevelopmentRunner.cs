// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

namespace UwpMigration.Workflow;

public sealed class DevelopmentResult
{
    public required string Operation { get; init; }
    public required string TargetRoot { get; init; }
    public required string Project { get; init; }
    public required string OutputPath { get; init; }
    public required string ErrorPath { get; init; }
    public int ExitCode { get; init; }
    public bool Success { get; init; }
    public bool InfrastructureFailure { get; init; }
    public string? Error { get; init; }
    public List<DiagnosticGroup> Diagnostics { get; init; } = [];
    public int? ProcessId { get; init; }
    public DateTimeOffset CompletedAt { get; init; }
}

public sealed class UwpDevelopmentRunner(IWinAppProcessRunner processRunner)
{
    public Task<DevelopmentResult> BuildAsync(DirectoryInfo target, DevelopmentOptions options,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(target, options, "build", false, cancellationToken);

    public Task<DevelopmentResult> RunAsync(DirectoryInfo target, DevelopmentOptions options,
        bool debugOutput = false, CancellationToken cancellationToken = default) =>
        ExecuteAsync(target, options, "run", debugOutput, cancellationToken);

    private async Task<DevelopmentResult> ExecuteAsync(DirectoryInfo target, DevelopmentOptions options,
        string operation, bool debugOutput, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(options);
        target = UwpWorkspaceStore.ResolveTarget(target);
        await using var developmentLock = UwpWorkspaceStore.AcquireDevelopmentLock(target);
        string project;
        List<string> arguments;
        await using (await UwpWorkspaceStore.AcquireLockAsync(target, token))
        {
            var files = await UwpWorkspaceStore.LoadReportAsync(target, token);
            project = UwpWorkspaceStore.ResolveTargetProject(files);
            arguments = ["run", project, debugOutput ? "--debug-output" : operation == "build" ? "--no-launch" : "--detach"];
            if (!debugOutput)
                arguments.Add("--json");
            AddBuildSelection(arguments, options);
            await TodoExecutionService.BeginDevelopmentAsync(target, DateTimeOffset.UtcNow, token);
        }
        var raw = await processRunner.RunAsync(options.WinAppExecutable, target, arguments, token);
        var parsed = WinAppRunResultParser.Parse(raw.Output);
        var error = !debugOutput && !parsed.Structured
            ? "WinApp did not return a structured development build/run result." : parsed.Error;
        if (operation == "run" && !debugOutput && raw.ExitCode == 0 &&
            !raw.InfrastructureFailure && string.IsNullOrWhiteSpace(error) && parsed.ProcessId is not > 0)
            error = "WinApp did not return a positive process ID for the detached launch.";
        var directory = $".migration-evidence/development/{operation}-{Guid.NewGuid():N}";
        var output = $"{directory}/stdout.log";
        var errors = $"{directory}/stderr.log";
        await UwpWorkspaceStore.WriteTextAtomicAsync(target, output, raw.Output, token);
        await UwpWorkspaceStore.WriteTextAtomicAsync(target, errors, raw.Error, token);
        return new()
        {
            Operation = operation,
            TargetRoot = target.FullName,
            Project = project,
            OutputPath = output,
            ErrorPath = errors,
            ExitCode = raw.ExitCode,
            Success = raw.ExitCode == 0 && !raw.InfrastructureFailure && string.IsNullOrWhiteSpace(error),
            InfrastructureFailure = raw.InfrastructureFailure,
            Error = error,
            Diagnostics = DiagnosticGrouper.Group($"{raw.Error}{Environment.NewLine}{raw.Output}"),
            ProcessId = parsed.ProcessId,
            CompletedAt = DateTimeOffset.UtcNow
        };
    }

    private static void AddBuildSelection(List<string> arguments, DevelopmentOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.WinAppExecutable))
            throw new ArgumentException("The WinApp executable must not be empty.", nameof(options));
        foreach (var (name, value) in new[]
        {
            ("--configuration", options.Configuration), ("--arch", options.Architecture),
            ("--runtime", options.Runtime), ("--framework", options.Framework)
        })
            if (!string.IsNullOrWhiteSpace(value))
                arguments.AddRange([name, value]);
        foreach (var property in options.Properties)
        {
            if (string.IsNullOrWhiteSpace(property) || property.IndexOf('=') <= 0)
                throw new ArgumentException("Each WinApp CLI property must use Name=Value syntax.", nameof(options));
            arguments.AddRange(["--property", property]);
        }
    }
}
