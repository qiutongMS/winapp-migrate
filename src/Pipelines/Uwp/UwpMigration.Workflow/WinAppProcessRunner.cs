// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using WinAppMigration.Shared;

namespace UwpMigration.Workflow;

public sealed record WinAppProcessResult(
    int ExitCode,
    string Output,
    string Error)
{
    public bool InfrastructureFailure { get; init; }
}

public interface IWinAppProcessRunner
{
    Task<WinAppProcessResult> RunAsync(
        string executable,
        DirectoryInfo workingDirectory,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default);
}

public sealed class WinAppProcessRunner : IWinAppProcessRunner
{
    public async Task<WinAppProcessResult> RunAsync(
        string executable,
        DirectoryInfo workingDirectory,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        var result = await ProcessExecution.RunAsync(
            executable, workingDirectory, arguments, cancellationToken);
        return new(result.ExitCode, result.Output, result.Error)
        {
            InfrastructureFailure = result.InfrastructureFailure
        };
    }
}
