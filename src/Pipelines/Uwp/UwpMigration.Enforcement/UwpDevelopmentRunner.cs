// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Text.Json;
using WinAppMigration.Enforcement;

namespace UwpMigration.Enforcement;

public sealed class DevelopmentResult
{
    public string ArtifactClass { get; init; } = "diagnostic";
    public required string Operation { get; init; }
    public required string TargetRoot { get; init; }
    public required string Project { get; init; }
    public required string OutputPath { get; init; }
    public required string ErrorPath { get; init; }
    public int ExitCode { get; init; }
    public bool Success { get; set; }
    public bool InfrastructureFailure { get; init; }
    public string? Error { get; set; }
    public List<DiagnosticGroup> Diagnostics { get; init; } = [];
    public int? ProcessId { get; init; }
    public DateTimeOffset? ProcessStartedAt { get; init; }
    public DateTimeOffset CompletedAt { get; init; }
    public string? Seal { get; set; }
    public string? SealPublicKey { get; set; }
}

public sealed class UwpDevelopmentRunner(
    IEnforcementProcessRunner processRunner,
    IWindowOwnerResolver? windowOwnerResolver = null,
    TimeProvider? timeProvider = null)
{
    private const string LaunchPath = ".migration-evidence/development/launch.json";
    private readonly IWindowOwnerResolver _resolver = windowOwnerResolver ??
        processRunner as IWindowOwnerResolver ?? WindowsWindowOwnerResolver.Instance;
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;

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
        var files = await UwpWorkspaceStore.LoadReportAsync(target, token);
        await using var operationLock = await EnforcementStore.AcquireLockAsync(files.Target, token);
        var project = UwpWorkspaceStore.ResolveTargetProject(files);
        var arguments = debugOutput
            ? BuildDiagnosticArguments(project, options)
            : BuildRunArguments(project, options,
                operation == "build" ? "--no-launch" : "--detach");
        await TodoExecutionService.BeginDevelopmentAsync(files.Target, _time.GetUtcNow(), token);
        var raw = await processRunner.RunAsync(options.WinAppExecutable, files.Target, arguments, token);
        var parsed = WinAppRunResultParser.Parse(raw.Output);
        ProcessIdentity identity = default;
        var success = raw.ExitCode == 0 && !raw.InfrastructureFailure && string.IsNullOrWhiteSpace(parsed.Error) &&
            (debugOutput || parsed.Structured);
        var error = !debugOutput && !parsed.Structured
            ? "WinApp did not return a structured development build/run result." : parsed.Error;
        if (operation == "run" && !debugOutput && success &&
            (parsed.ProcessId is not > 0 ||
             !_resolver.TryGetProcessIdentity(parsed.ProcessId.Value, out identity) ||
             identity.ProcessId != parsed.ProcessId || identity.StartedAt == DateTimeOffset.MinValue ||
             identity.StartedAt > _time.GetUtcNow()))
        {
            success = false;
            error = "Cannot establish the development launch's live PID and start time.";
        }
        var result = await SaveOutputAsync(files, operation, raw, token, parsed.ProcessId,
            identity.StartedAt == default ? null : identity.StartedAt);
        result.Success = success;
        result.Error = error;
        if (operation == "run" && !debugOutput)
        {
            (result.Seal, result.SealPublicKey) = DevelopmentLaunchSeal.SignDocument("development-launch", LaunchPayload(result));
            await EnforcementStore.WriteAtomicAsync(files.Target, LaunchPath, result, token);
        }
        return result;
    }

    public async Task<DevelopmentResult> InvokeUiAsync(DirectoryInfo target, string executable,
        IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
    {
        if (arguments.Count == 0)
            throw new ArgumentException("A WinApp UI command is required.", nameof(arguments));
        var files = await UwpWorkspaceStore.LoadReportAsync(target, cancellationToken);
        await using var operationLock = await EnforcementStore.AcquireLockAsync(files.Target, cancellationToken);
        var (launch, error) = await EnforcementStore.TryLoadAsync<DevelopmentResult>(files.Target, LaunchPath, cancellationToken);
        if (launch is null || error is not null || !launch.Success ||
            launch.ArtifactClass != "diagnostic" || launch.Operation != "run" ||
            launch.TargetRoot != files.Target.FullName || launch.Project != UwpWorkspaceStore.ResolveTargetProject(files) ||
            launch.ProcessId is not > 0 || launch.ProcessStartedAt is null)
            throw new InvalidDataException(error ?? "Run uwp dev run before development UI automation.");
        if (!DevelopmentLaunchSeal.VerifyDocument("development-launch",
                LaunchPayload(launch), launch.Seal, launch.SealPublicKey))
            throw new InvalidDataException("The development launch record is not authentic.");
        var identity = new ProcessIdentity(launch.ProcessId.Value, launch.ProcessStartedAt.Value);
        if (!_resolver.TryGetProcessIdentity(identity.ProcessId, out var live) || live != identity)
            throw new InvalidDataException("The development process exited or its PID was reused.");
        if (WinAppUiArguments.SingleOption(arguments, "-a", "--app") is not null ||
            WinAppUiArguments.SingleOption(arguments, "--pid", "--process-id") is not null)
            throw new InvalidDataException("Development UI commands must address a window owned by the recorded launch.");
        WindowBindingEvidence? binding = null;
        long? window = null;
        if (arguments[0] != "list-windows")
        {
            window = ReplayWindowBinding.RequireWindow(arguments);
            binding = WindowBindingResolver.ResolveForReplay(_resolver, window.Value, identity);
        }
        var output = WinAppUiArguments.SingleOption(arguments, "-o", "--output");
        if (arguments[0] == "screenshot" && output is null)
            throw new InvalidDataException("Specify a target-contained --output for an explicit screenshot.");
        if (output is not null)
        {
            var relative = Path.IsPathRooted(output) ? Path.GetRelativePath(files.Target.FullName, output) : output;
            if (!EnforcementStore.TryResolveContainedPath(files.Target, relative, out _, out var outputError))
                throw new InvalidDataException(outputError);
        }
        var command = WinAppUiArguments.WithDefaultInspectDepth(arguments);
        var raw = await processRunner.RunAsync(executable, files.Target, ["ui", .. command], cancellationToken);
        if (_resolver.TryGetProcessIdentity(identity.ProcessId, out live) && live != identity)
            throw new InvalidDataException("The development process identity changed during the UI operation.");
        if (window is not null && binding is not null &&
            _resolver.TryGetOwnerIdentity(window.Value, out _) &&
            !WindowBindingResolver.MatchesLiveBinding(_resolver, window.Value, identity, binding))
            throw new InvalidDataException("The development window changed ownership during the UI operation.");
        return await SaveOutputAsync(files, "ui", raw, cancellationToken);
    }

    private static string LaunchPayload(DevelopmentResult launch) =>
        JsonSerializer.Serialize(new
        {
            launch.ArtifactClass,
            launch.Operation,
            launch.TargetRoot,
            launch.Project,
            launch.Success,
            launch.ProcessId,
            launch.ProcessStartedAt,
            launch.CompletedAt
        }, EnforcementStore.JsonOptions);

    private static List<string> BuildRunArguments(string project, DevelopmentOptions options, string mode)
    {
        var arguments = new List<string> { "run", project, mode, "--json" };
        AddBuildSelectionArguments(arguments, options);
        return arguments;
    }

    private static List<string> BuildDiagnosticArguments(string project, DevelopmentOptions options)
    {
        var arguments = new List<string> { "run", project, "--debug-output" };
        AddBuildSelectionArguments(arguments, options);
        return arguments;
    }

    private static void AddBuildSelectionArguments(List<string> arguments, DevelopmentOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.Configuration))
            arguments.AddRange(["--configuration", options.Configuration]);
        if (!string.IsNullOrWhiteSpace(options.Architecture))
            arguments.AddRange(["--arch", options.Architecture]);
        if (!string.IsNullOrWhiteSpace(options.Runtime))
            arguments.AddRange(["--runtime", options.Runtime]);
        if (!string.IsNullOrWhiteSpace(options.Framework))
            arguments.AddRange(["--framework", options.Framework]);
        foreach (var property in options.Properties)
        {
            if (string.IsNullOrWhiteSpace(property) || !property.Contains('='))
                throw new ArgumentException("Each WinApp CLI property must use Name=Value syntax.", nameof(options));
            arguments.AddRange(["--property", property]);
        }
    }

    private async Task<DevelopmentResult> SaveOutputAsync(UwpWorkspaceFiles files, string operation,
        EnforcementProcessResult raw, CancellationToken token, int? processId = null, DateTimeOffset? processStart = null)
    {
        var directory = $".migration-evidence/development/{operation}-{Guid.NewGuid():N}";
        var output = $"{directory}/stdout.log";
        var error = $"{directory}/stderr.log";
        await EnforcementStore.WriteTextAtomicAsync(files.Target, output, raw.Output, token);
        await EnforcementStore.WriteTextAtomicAsync(files.Target, error, raw.Error, token);
        return new()
        {
            Operation = operation,
            TargetRoot = files.Target.FullName,
            Project = UwpWorkspaceStore.ResolveTargetProject(files),
            OutputPath = output,
            ErrorPath = error,
            ExitCode = raw.ExitCode,
            Success = raw.ExitCode == 0 && !raw.InfrastructureFailure,
            InfrastructureFailure = raw.InfrastructureFailure,
            Diagnostics = DiagnosticGrouper.Group($"{raw.Error}{Environment.NewLine}{raw.Output}"),
            ProcessId = processId,
            ProcessStartedAt = processStart,
            CompletedAt = _time.GetUtcNow()
        };
    }
}
