// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Text.Json;
using System.Text.Json.Serialization;
using UwpMigration.Contracts;
using UwpMigration.Mechanical;

namespace UwpMigration.Workflow;

internal sealed record UwpWorkspaceFiles(
    DirectoryInfo Target, string ReportPath, MigrationReport Report);

public static class UwpWorkspaceStore
{
    internal const string TodoProgressPath = ".migration-evidence/todo-progress.json";

    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        AllowDuplicateProperties = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };

    internal static DirectoryInfo ResolveTarget(DirectoryInfo target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!MigrationPathResolver.TryCanonicalizeRoot(target.FullName, out var root, out var error))
            throw new InvalidDataException(error);
        var report = Path.Combine(root, "migration-report.json");
        if (!File.Exists(report))
            throw new FileNotFoundException("migration-report.json was not found in the target directory.", report);
        return new(root);
    }

    internal static async Task<UwpWorkspaceFiles> LoadReportAsync(
        DirectoryInfo target, CancellationToken token)
    {
        target = ResolveTarget(target);
        var path = Path.Combine(target.FullName, "migration-report.json");
        return new(target, path, await MigrationReportStore.LoadAsync(path, token));
    }

    internal static string ResolveTargetProject(UwpWorkspaceFiles workspace)
    {
        var project = ResolvePath(workspace.Target, workspace.Report.Target.ProjectFile);
        if (!File.Exists(project))
            throw new FileNotFoundException("The recorded target project does not exist.", project);
        return project;
    }

    internal static Task<MigrationReportTransactionLock> AcquireLockAsync(
        DirectoryInfo target, CancellationToken token = default) =>
        MigrationReportStore.AcquireTransactionLockAsync(
            Path.Combine(ResolveTarget(target).FullName, "migration-report.json"), token);

    internal static FileStream AcquireDevelopmentLock(DirectoryInfo target)
    {
        var path = PrepareOutputPath(target, ".migration-evidence/.locks/development.lock");
        try
        {
            return new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None,
                1, FileOptions.DeleteOnClose);
        }
        catch (IOException exception) when ((exception.HResult & 0xFFFF) is 32 or 33)
        {
            throw new InvalidDataException("Another development build/run is already using this target.", exception);
        }
    }

    internal static async Task<T?> ReadAsync<T>(
        DirectoryInfo target, string relative, CancellationToken token = default) where T : class
    {
        var path = ResolvePath(target, relative);
        if (Directory.Exists(path))
            throw new InvalidDataException($"{relative} must be a JSON file, not a directory.");
        if (!File.Exists(path))
            return null;
        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, token) ??
                throw new InvalidDataException($"{relative} contains JSON null.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"{relative} is invalid: {exception.Message}", exception);
        }
    }

    internal static Task WriteAtomicAsync<T>(
        DirectoryInfo target, string relative, T value, CancellationToken token = default) =>
        WriteFileAsync(target, relative,
            stream => JsonSerializer.SerializeAsync(stream, value, JsonOptions, token), token);

    internal static Task WriteTextAtomicAsync(
        DirectoryInfo target, string relative, string value, CancellationToken token = default) =>
        WriteFileAsync(target, relative, async stream =>
        {
            await using var writer = new StreamWriter(stream, leaveOpen: true);
            await writer.WriteAsync(value.AsMemory(), token);
            await writer.FlushAsync(token);
        }, token);

    private static async Task WriteFileAsync(
        DirectoryInfo target, string relative, Func<FileStream, Task> write, CancellationToken token)
    {
        var path = PrepareOutputPath(target, relative);
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 4096, FileOptions.WriteThrough))
            {
                await write(stream);
                await stream.FlushAsync(token);
            }
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    ResolvePath(target, relative);
                    File.Move(temporary, path, overwrite: true);
                    break;
                }
                catch (Exception exception) when (attempt < 6 &&
                    exception is IOException or UnauthorizedAccessException &&
                    (exception.HResult & 0xFFFF) is 5 or 32 or 33)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(100), token);
                }
            }
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private static string PrepareOutputPath(DirectoryInfo target, string relative)
    {
        var path = ResolvePath(target, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return ResolvePath(target, relative);
    }

    private static string ResolvePath(DirectoryInfo target, string? relative)
    {
        if (!MigrationPathResolver.TryResolveContainedRelativePath(
            target.FullName, relative, out var path, out _, out var error))
            throw new InvalidDataException(error);
        return path;
    }
}
