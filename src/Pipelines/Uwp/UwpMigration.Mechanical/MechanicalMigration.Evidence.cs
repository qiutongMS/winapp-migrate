// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Xml.Linq;
using UwpMigration.Contracts;

namespace UwpMigration.Mechanical;

public static partial class MechanicalMigration
{
    public sealed partial class Engine
    {
        private static void AddAssetDependencyEvidence(string sourceRoot, IReadOnlyList<string> files, MigrationReport report)
        {
            foreach (var file in files.Where(file => Path.GetExtension(file).ToLowerInvariant() is ".dll" or ".exe" or ".lib" or ".cer"))
            {
                var certificate = file.EndsWith(".cer", StringComparison.OrdinalIgnoreCase);
                report.DependencyAnalysis.Issues.Add(new()
                {
                    Kind = certificate ? "public-certificate-use-review" : "excluded-binary-asset-review",
                    SourceProject = report.Source.ProjectFile ?? "Package.appxmanifest",
                    Reason = $"Original source-root asset '{NormalizePath(Path.GetRelativePath(sourceRoot, file))}' "
                        + (certificate ? "is a public certificate, not private signing material; it was preserved as content, but trust/signing/runtime use requires review."
                            : "was intentionally not copied. Determine runtime loading, native deployment or assembly-reference obligations; do not indiscriminately copy or silently substitute binaries.")
                });
            }
            if (report.DependencyAnalysis.Issues.Count > 0)
                report.DependencyAnalysis.Status = "incomplete";
        }

        private static void AddTargetProfileEvidence(string targetRoot, string project, MigrationReport report)
        {
            var document = XDocument.Load(project);
            string Property(string name) => document.Descendants().FirstOrDefault(element => element.Name.LocalName == name)?.Value
                ?? "<template/build-owned; not statically resolved>";
            var package = document.Descendants().FirstOrDefault(element => element.Name.LocalName == "PackageReference"
                && (string?)element.Attribute("Include") == "Microsoft.WindowsAppSDK");
            var sdkVersion = (string?)package?.Attribute("Version")
                ?? package?.Elements().FirstOrDefault(element => element.Name.LocalName == "Version")?.Value
                ?? Property("WindowsAppSDKVersion");
            var location = new MigrationLocation { Path = NormalizePath(Path.GetRelativePath(targetRoot, project)) };
            report.Todos.Add(CreateTargetSupportProfileTodo(
                location,
                Property("TargetFramework"),
                Property("TargetPlatformMinVersion"),
                sdkVersion,
                Property("WindowsPackageType"),
                File.Exists(Path.Combine(targetRoot, "Package.appxmanifest"))));
        }

        private static void RefreshUncertainNamespaceTextTodo(string root, MigrationReport report)
        {
            var previous = report.Todos.FirstOrDefault(todo => todo.Id == "UWMIG019");
            report.Todos.RemoveAll(todo => todo.Id == "UWMIG019");
            var locations = new List<MigrationLocation>();
            var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in EnumerateContainedVerificationFiles(root, out _, skipReparsePoints: true).Where(file => Path.GetExtension(file).ToLowerInvariant()
                is ".cs" or ".json" or ".config" or ".resw"))
            {
                if (Path.GetFileName(file).Equals("migration-report.json", StringComparison.OrdinalIgnoreCase)
                    || !TryReadInspectableText(file, out var text))
                    continue;
                hashes[NormalizePath(Path.GetRelativePath(root, file))] =
                    Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
                if (file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                {
                    var mask = MaskCSharpNonCode(text);
                    foreach (var token in CSharpPlatformIdentity.Parse(text).DescendantTokens().Where(token =>
                        token.ValueText.Contains("Windows.UI.Xaml", StringComparison.Ordinal)))
                        if (!mask.AsSpan(token.SpanStart, token.Span.Length).Contains("Windows.UI.Xaml", StringComparison.Ordinal))
                            locations.Add(new() { Path = NormalizePath(Path.GetRelativePath(root, file)), Line = 1 + text.AsSpan(0, token.SpanStart).Count('\n') });
                }
                else if (text.Contains("Windows.UI.Xaml", StringComparison.Ordinal))
                    locations.Add(new() { Path = NormalizePath(Path.GetRelativePath(root, file)) });
            }
            if (locations.Count == 0)
                return;
            var fingerprint = string.Join("; ", locations.Select(location => location.Path).Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.Ordinal).Select(path => $"{path}:{hashes[path]}"));
            report.Todos.Add(CreateUncertainNamespaceTextTodo(locations, fingerprint, previous));
        }

        private static void RefreshUnresolvedApiIdentityTodo(string root, MigrationReport report)
        {
            var previous = report.Todos.FirstOrDefault(todo => todo.Id == "UWMIG023");
            report.Todos.RemoveAll(todo => todo.Id == "UWMIG023");
            var roots = ReadCSharpRoots(root);
            var locations = new List<MigrationLocation>();
            foreach (var (file, syntax) in roots)
                foreach (var access in syntax.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax>()
                    .Where(access => access.Name.Identifier.ValueText is "Current" or "GetForCurrentView"
                        && access.Expression is Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax))
                {
                    var name = ((Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax)access.Expression).Identifier.ValueText;
                    if (!KnownCurrentViewTypes.Any(type => type.EndsWith("." + name, StringComparison.Ordinal))
                        || KnownCurrentViewTypes.Any(type => CSharpPlatformIdentity.IsPlatformType(access.Expression, type, roots.Values))
                        || roots.Values.Any(candidate => candidate.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax>()
                            .Any(type => type.Identifier.ValueText == name)))
                        continue;
                    locations.Add(new() { Path = NormalizePath(Path.GetRelativePath(root, file)), Line = 1 + syntax.ToFullString().AsSpan(0, access.SpanStart).Count('\n') });
                }
            if (locations.Count == 0)
                return;
            report.Todos.Add(CreateUnresolvedApiIdentityTodo(locations, previous?.Status));
        }
    }
}
