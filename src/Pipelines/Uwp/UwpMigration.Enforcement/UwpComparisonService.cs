// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Net;
using System.Text.Json;
using WinAppMigration.Enforcement;

namespace UwpMigration.Enforcement;

public sealed record ComparisonDiagnosticResult(
    string ArtifactClass, string VerificationScope, string Rules, DateTimeOffset GeneratedAt,
    string SourceTree, string SourceTreeSha256, string TargetTree, string TargetTreeSha256,
    bool Comparable, bool Matches, string Reason, IReadOnlyList<SurfaceComparisonDiagnostic> Diagnostics,
    string ArtifactPath)
{
    public string? HtmlReportPath { get; init; }
}

public static class UwpComparisonService
{
    public static async Task<ComparisonDiagnosticResult> CompareAsync(
        DirectoryInfo target, string sourceTree, string targetTree, bool writeHtml = false,
        CancellationToken cancellationToken = default)
    {
        var files = await UwpWorkspaceStore.LoadReportAsync(target, cancellationToken);
        await using var operationLock = await EnforcementStore.AcquireLockAsync(files.Target, cancellationToken);
        sourceTree = Resolve(sourceTree);
        targetTree = Resolve(targetTree);
        var sourceHash = StateClosureProtocol.FileHash(files.Target, sourceTree);
        var targetHash = StateClosureProtocol.FileHash(files.Target, targetTree);
        var comparison = SurfaceTreeComparison.Compare(files.Target, sourceTree, targetTree);
        if (sourceHash != StateClosureProtocol.FileHash(files.Target, sourceTree) ||
            targetHash != StateClosureProtocol.FileHash(files.Target, targetTree))
            throw new InvalidDataException("Comparison inputs changed during diagnostic evaluation.");
        var artifact = $".migration-evidence/comparison/result-{Guid.NewGuid():N}.json";
        var result = new ComparisonDiagnosticResult("diagnostic", "caller-selected-uia-tree-comparison",
            SurfaceTreeComparison.RulesIdentity, DateTimeOffset.UtcNow, sourceTree, sourceHash, targetTree, targetHash,
            comparison.Comparable, comparison.Matches, comparison.Reason, comparison.Diagnostics, artifact)
        {
            HtmlReportPath = writeHtml ? Path.ChangeExtension(artifact, ".html") : null
        };
        if (result.HtmlReportPath is not null)
        {
            var html = "<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><title>UIA comparison diagnostics</title>" +
                "<h1>Caller-selected UIA comparison</h1><p>Diagnostic only; not capture provenance or target acceptance.</p><pre>" +
                WebUtility.HtmlEncode(JsonSerializer.Serialize(result, EnforcementStore.JsonOptions)) + "</pre></html>";
            await EnforcementStore.WriteTextAtomicAsync(files.Target, result.HtmlReportPath, html, cancellationToken);
        }
        await EnforcementStore.WriteAtomicAsync(files.Target, artifact, result, cancellationToken);
        return result;

        string Resolve(string path)
        {
            if (!EnforcementStore.TryResolveContainedPath(files.Target, path, out var full, out var error) ||
                !File.Exists(full))
                throw new InvalidDataException(error ?? "Comparison input does not exist.");
            return Path.GetRelativePath(files.Target.FullName, full).Replace('\\', '/');
        }
    }
}
