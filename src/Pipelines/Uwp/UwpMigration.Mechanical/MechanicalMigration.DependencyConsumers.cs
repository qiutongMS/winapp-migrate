// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using UwpMigration.Contracts;

namespace UwpMigration.Mechanical;

public static partial class MechanicalMigration
{
    public sealed partial class Engine
    {
        private static readonly string[] DependencyFrameworkNamespaces = ["System", "Windows", "Microsoft.UI.Xaml"];

        private static List<MigrationLocation> DependencyDeclarationLocations(
            string sourceRoot, string targetRoot, string relativeProject, int? line)
        {
            var sourcePath = Path.GetFullPath(Path.Combine(sourceRoot, relativeProject));
            if (!File.Exists(sourcePath) || TryFindReparsePointAncestor(sourcePath, out _))
            {
                Console.Out.WriteLine($"[WARN] Dependency declaration evidence is unavailable: {relativeProject}");
                return [];
            }
            return [PreserveDependencyContext(sourceRoot, targetRoot, sourcePath, line)];
        }

        private static MigrationLocation PreserveDependencyContext(
            string sourceRoot, string targetRoot, string sourcePath, int? line)
        {
            var relative = NormalizePath(Path.GetRelativePath(sourceRoot, sourcePath));
            var existing = IsOutsideRoot(relative) ? null : SourceProjectEvidencePath(relative);
            if (existing is not null && File.Exists(Path.Combine(targetRoot, existing)))
                return new() { Path = existing, Line = line };

            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(relative)));
            var evidence = Path.Combine(".uwp-source", "dependency-context", hash + ".reference");
            var destination = Path.Combine(targetRoot, evidence);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(sourcePath, destination, overwrite: true);
            return new() { Path = NormalizePath(evidence), Line = line };
        }

        private static List<MigrationGuidanceFact> CreateDependencyConsumerFacts(
            string sourceRoot, string targetRoot, IReadOnlyList<string> sourceFiles)
        {
            const int maxXamlConsumers = 12;
            const int maxCallbackMethods = 12;
            var facts = new List<MigrationGuidanceFact>();
            var roots = new Dictionary<string, CompilationUnitSyntax>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in sourceFiles.Where(file => file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
            {
                if (!TryReadInspectableText(file, out var text))
                {
                    InspectionIssue(file, "C# text could not be read.");
                    continue;
                }
                var syntax = CSharpPlatformIdentity.Parse(text);
                if (syntax.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
                {
                    InspectionIssue(file, "C# syntax could not be parsed completely.");
                    continue;
                }
                roots.Add(file, syntax);
            }

            var localTypes = roots.Values.SelectMany(root => root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
                .Select(CSharpPlatformIdentity.QualifiedTypeName).ToHashSet(StringComparer.Ordinal);
            var methods = roots.SelectMany(pair => pair.Value.DescendantNodes().OfType<ClassDeclarationSyntax>()
                .SelectMany(type => type.Members.OfType<MethodDeclarationSyntax>()
                    .Select(method => (File: pair.Key, Type: CSharpPlatformIdentity.QualifiedTypeName(type), Method: method))))
                .ToList();
            var consumers = new List<(string File, XElement Element, string Type, string? Name,
                List<(string File, MethodDeclarationSyntax Method, bool Callback)> Methods)>();
            XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
            foreach (var file in sourceFiles.Where(file => file.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)))
            {
                XDocument document;
                try
                {
                    document = XDocument.Parse(ReadTextFile(file).Content, LoadOptions.SetLineInfo);
                }
                catch (Exception exception) when (exception is XmlException or DecoderFallbackException
                    or IOException or UnauthorizedAccessException)
                {
                    InspectionIssue(file, exception.Message);
                    continue;
                }
                var className = (string?)document.Root?.Attribute(xaml + "Class");
                foreach (var element in document.Root?.DescendantsAndSelf() ?? [])
                {
                    var ns = element.Name.NamespaceName;
                    if (!ns.StartsWith("using:", StringComparison.Ordinal)
                        || IsFrameworkNamespace(ns[6..])
                        || localTypes.Contains(ns[6..] + "." + element.Name.LocalName)
                        || element.Name.LocalName.Contains('.', StringComparison.Ordinal))
                        continue;
                    var name = (string?)element.Attribute(xaml + "Name");
                    var callbacks = element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration
                            && attribute.Name.NamespaceName.Length == 0
                            && Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(attribute.Value))
                        .Select(attribute => attribute.Value).ToHashSet(StringComparer.Ordinal);
                    var relatedMethods = methods.Where(method => method.Type == className
                            && (callbacks.Contains(method.Method.Identifier.ValueText)
                                || name is not null && method.Method.DescendantNodes()
                                    .OfType<MemberAccessExpressionSyntax>().Any(access =>
                                        access.Expression.ToString() == name || access.Expression.ToString() == "this." + name)))
                        .OrderByDescending(method => callbacks.Contains(method.Method.Identifier.ValueText))
                        .ThenBy(method => method.File, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(method => method.Method.SpanStart)
                        .Select(method => (method.File, method.Method, callbacks.Contains(method.Method.Identifier.ValueText))).ToList();
                    consumers.Add((file, element, ns[6..] + "." + element.Name.LocalName, name, relatedMethods));
                }
            }

            var selected = consumers.OrderByDescending(consumer => consumer.Methods.Count > 0)
                .ThenByDescending(consumer =>
                    consumer.Element.Attributes().Count(attribute => attribute.Value.Contains('{')) * 4
                    + consumer.Methods.Count * 2)
                .ThenBy(consumer => consumer.File, StringComparer.OrdinalIgnoreCase)
                .ThenBy(consumer => LineNumber(consumer.Element))
                .Take(maxXamlConsumers).ToList();
            foreach (var consumer in selected)
            {
                var attributes = string.Join("; ", consumer.Element.Attributes()
                    .Where(attribute => !attribute.IsNamespaceDeclaration)
                    .Select(attribute => $"{attribute.Name.LocalName}=\"{attribute.Value}\""));
                ConsumerFact(
                    $"Source '{NormalizePath(Path.GetRelativePath(sourceRoot, consumer.File))}' uses '{consumer.Type}'"
                    + $" (name '{consumer.Name ?? "<unnamed>"}'): {DependencyExcerpt(attributes, 900)}",
                    consumer.File, LineNumber(consumer.Element));
            }
            var related = selected.SelectMany(consumer => consumer.Methods)
                .GroupBy(method => (method.File, method.Method.SpanStart))
                .OrderByDescending(group => group.Any(method => method.Callback))
                .Select(group => group.First()).ToList();
            foreach (var (file, method, _) in related.Take(maxCallbackMethods))
            {
                var calls = method.DescendantNodes().OfType<InvocationExpressionSyntax>()
                    .Select(call => (call.Parent is AwaitExpressionSyntax ? "await " : "") + call.Expression)
                    .Distinct(StringComparer.Ordinal);
                var assignments = method.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                    .Select(assignment => assignment.ToString()).Distinct(StringComparer.Ordinal);
                var members = method.DescendantNodes().OfType<MemberAccessExpressionSyntax>()
                    .Select(access => access.ToString()).Distinct(StringComparer.Ordinal);
                var line = method.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                ConsumerFact(
                    $"Source '{NormalizePath(Path.GetRelativePath(sourceRoot, file))}' callback/consumer"
                    + $" '{method.Identifier.ValueText}{method.ParameterList}':"
                    + $" calls [{DependencyExcerpt(string.Join("; ", calls), 240)}];"
                    + $" assignments [{DependencyExcerpt(string.Join("; ", assignments), 400)}];"
                    + $" member accesses [{DependencyExcerpt(string.Join("; ", members), 200)}]."
                    + " Inspect the cited body for full ordering, awaiting and lifetime semantics.",
                    file, line);
            }

            facts.Add(new()
            {
                Id = "dependency-consumer-scope",
                Authority = "provisional-detection",
                Summary = $"Bounded source hints select {selected.Count} of {consumers.Count} candidate XAML uses"
                    + $" and {Math.Min(related.Count, maxCallbackMethods)} of {related.Count} associated callback/member-use methods."
                    + " These are namespace/name syntax associations, not proven package/type bindings, active project membership or runtime reachability."
                    + " Only safely inventoried entry-source C#/XAML is sampled; code-only consumers, linked/external source, dependency internals, generated code and omitted uses still require inspection."
                    + " Excerpts are truncated where marked; use the preserved source files for complete contracts."
            });
            return facts;

            void ConsumerFact(string summary, string file, int? line) => facts.Add(new()
            {
                Id = $"dependency-consumer:{facts.Count}",
                Authority = "provisional-detection",
                Summary = summary,
                Locations = [PreserveDependencyContext(sourceRoot, targetRoot, file, line)]
            });

            void InspectionIssue(string file, string reason)
            {
                var relative = NormalizePath(Path.GetRelativePath(sourceRoot, file));
                Console.Out.WriteLine($"[WARN] Dependency consumer inspection: {relative}: {reason}");
                facts.Add(new()
                {
                    Id = $"dependency-consumer-inspection:{facts.Count}",
                    Authority = "provisional-detection",
                    Summary = $"Source '{relative}' was not inspected for dependency consumers: {DependencyExcerpt(reason, 300)}"
                });
            }
        }

        private static bool IsFrameworkNamespace(string ns) =>
            DependencyFrameworkNamespaces.Any(prefix =>
                ns == prefix || ns.StartsWith(prefix + ".", StringComparison.Ordinal));

        private static string DependencyExcerpt(string value, int limit)
        {
            var compact = string.Join(" ", value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            return compact.Length <= limit ? compact : compact[..limit] + " ... [truncated]";
        }
    }
}
