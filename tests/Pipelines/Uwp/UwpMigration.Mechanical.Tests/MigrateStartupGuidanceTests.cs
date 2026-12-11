// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Text.Json;

namespace UwpMigration.Mechanical.Tests;

public partial class MigrateCommandTests
{
    [TestMethod]
    public async Task Migrate_StartupGuidanceDoesNotInventContractsFromUnrelatedCodeOrDataDeserialization()
    {
        using var report = await MigrateStartupReportAsync("SimpleStartup", """
            class UwpApp
            {
                void OnLaunched()
                {
                    var page = new LandingPage();
                    var data = JsonConvert.DeserializeObject<Model>("SaveStateAsync FileActivatedEventArgs");
                    // await RegisterProvidersAsync(); ApplicationData.Current.LocalFolder;
                }
            }
            """,
            ("LandingPage.cs", "class LandingPage { }"),
            ("Unrelated.cs", """
                class Unrelated
                {
                    async Task InitializeAsync(FileActivatedEventArgs args)
                    {
                        await RegisterProvidersAsync();
                        await SaveStateAsync();
                    }
                }
                """));
        var guidance = StartupGuidance(report);
        CollectionAssert.AreEqual(new[] { "port-startup-contract" }, StartupStrategyIds(guidance));
        var facts = guidance.GetProperty("facts").ToString();
        StringAssert.Contains(facts, "UwpApp.OnLaunched");
        Assert.IsFalse(facts.Contains("Unrelated.InitializeAsync", StringComparison.Ordinal));
        Assert.IsFalse(guidance.GetProperty("candidateStrategies").ToString().Contains("preserve-session-restore-contract", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task Migrate_StartupGuidanceFollowsXamlOwnersAndPreservesOriginalMethodEvidence()
    {
        var source = await CreateUwpSourceAsync("OwnedStartup");
        await WriteAsync(source, "App.xaml.cs", """
            using Sample;
            class UwpApp { void OnLaunched() { var page = new WorkspacePage(); } }
            """);
        await WriteAsync(source, "WorkspacePage.cs", "namespace Sample; partial class WorkspacePage { }");
        const string pageXaml = """
            <Page xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                  xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                  xmlns:views="using:Sample.Views" x:Class="Sample.WorkspacePage">
              <views:TextDocument />
            </Page>
            """;
        const string documentSource = """
            using System.Threading.Tasks;
            namespace Sample.Views;
            class TextDocument
            {
                async Task ConnectAsync() { await editor.RegisterProvidersAsync(); }
            }
            """;
        await WriteAsync(source, "WorkspacePage.xaml", pageXaml);
        await WriteAsync(source, "Views\\TextDocument.cs", documentSource);
        var (target, exit, output) = await MigrateAsync(source, "owned-startup-output", "OwnedStartup");
        Assert.AreEqual(0, exit, output);
        using var report = await ReadReportAsync(target);
        var guidance = StartupGuidance(report);
        CollectionAssert.Contains(StartupStrategyIds(guidance), "coordinate-initialization-teardown");
        var hint = guidance.GetProperty("facts").EnumerateArray()
            .Single(fact => fact.GetProperty("summary").GetString()!.Contains("Sample.Views.TextDocument.ConnectAsync", StringComparison.Ordinal));
        StringAssert.Contains(hint.GetProperty("summary").GetString(), "'Sample.WorkspacePage' by XAML type use");
        StringAssert.Contains(hint.GetProperty("summary").GetString(), "await editor.RegisterProvidersAsync");
        var locations = hint.GetProperty("locations").EnumerateArray().ToArray();
        Assert.AreEqual(2, locations.Length);
        for (var index = 0; index < locations.Length; index++)
        {
            var location = locations[index];
            var path = location.GetProperty("path").GetString()!.Replace('/', Path.DirectorySeparatorChar);
            var original = index == 0 ? documentSource : pageXaml;
            Assert.AreEqual(original, await File.ReadAllTextAsync(Path.Combine(target.FullName, path)));
            var line = location.GetProperty("line").GetInt32();
            StringAssert.Contains(original.Split('\n')[line - 1], index == 0 ? "ConnectAsync" : "views:TextDocument");
        }
        Assert.AreEqual(1, report.RootElement.GetProperty("todos").EnumerateArray()
            .Count(todo => todo.GetProperty("id").GetString() == "UWMIG004"));
    }

    [TestMethod]
    public async Task Migrate_StartupGuidanceKeepsDependencyEvidenceLocationsIndependent()
    {
        var source = await CreateUwpSourceAsync("IndependentStartupEvidence");
        await WriteAsync(source, "IndependentStartupEvidence.csproj", ClassicUwpCsproj.Replace("</Project>",
            """<ItemGroup><PackageReference Include="External.Package" Version="1.0" /></ItemGroup></Project>""", StringComparison.Ordinal));
        await WriteAsync(source, "App.xaml.cs", """
            using DependencyLibrary;
            class UwpApp { void OnLaunched() { var client = new FeatureClient(); client.Initialize(); } }
            """);
        var (target, exit, output) = await MigrateAsync(source, "independent-startup-output", "IndependentStartupEvidence");
        Assert.AreEqual(0, exit, output);
        using var report = await ReadReportAsync(target);
        var dependency = report.RootElement.GetProperty("todos").EnumerateArray()
            .Single(todo => todo.GetProperty("id").GetString() == "UWMIG003");
        var consumer = dependency.GetProperty("guidance").GetProperty("facts").EnumerateArray()
            .Single(fact => fact.GetProperty("summary").GetString()!.Contains("FeatureClient", StringComparison.Ordinal));
        Assert.IsTrue(consumer.GetProperty("locations").EnumerateArray().All(location =>
            location.GetProperty("path").GetString()!.StartsWith(".uwp-source/dependency-context/", StringComparison.Ordinal)));
        Assert.IsTrue(File.Exists(Path.Combine(target.FullName, ".uwp-source", "App.xaml.cs.reference")));
    }

    [TestMethod]
    public async Task Migrate_StartupGuidanceLeavesAmbiguousTypeAssociationsUnresolved()
    {
        using var report = await MigrateStartupReportAsync("AmbiguousStartup", """
            using One;
            using Two;
            class UwpApp { void OnLaunched() { var page = new EditorPage(); } }
            """,
            ("One.cs", "namespace One; class EditorPage { void Save() { state.SaveStateAsync(); } }"),
            ("Two.cs", "namespace Two; class EditorPage { async Task InitializeAsync() { await RegisterProvidersAsync(); } }"));
        var guidance = StartupGuidance(report);
        CollectionAssert.AreEquivalent(new[] { "port-startup-contract", "resolve-startup-source-evidence" }, StartupStrategyIds(guidance));
        StringAssert.Contains(guidance.GetProperty("facts").ToString(), "ambiguous source-type associations were not followed");
        Assert.AreEqual("ambiguous", guidance.GetProperty("classification").GetProperty("status").GetString());
    }

    [TestMethod]
    public async Task Migrate_StartupGuidanceReportsUnparseableEntryWithoutInventingStrategies()
    {
        using var report = await MigrateStartupReportAsync("UnparsedStartup", """
            class UwpApp {
                void OnActivated(FileActivatedEventArgs args) {
            """);
        var guidance = StartupGuidance(report);
        CollectionAssert.AreEquivalent(new[] { "port-startup-contract", "resolve-startup-source-evidence" }, StartupStrategyIds(guidance));
        StringAssert.Contains(guidance.GetProperty("facts").ToString(), "incomplete C# syntax");
        StringAssert.Contains(guidance.GetProperty("facts").ToString(), "no inspectable preserved startup type");
    }

    [TestMethod]
    public async Task Migrate_StartupGuidanceBoundsHintsWithoutClaimingCompleteCoverage()
    {
        var methods = string.Join("\n", Enumerable.Range(0, 20).Select(index =>
            $"async Task Initialize{index}Async() {{ await device.InitializeDataAsync(); }}"));
        using var report = await MigrateStartupReportAsync("BoundedStartup", "class UwpApp {\n" + methods + "\n}");
        var guidance = StartupGuidance(report);
        var facts = guidance.GetProperty("facts").EnumerateArray().ToArray();
        Assert.AreEqual(2, facts.Count(fact => fact.GetProperty("id").GetString()!.StartsWith("startup-source:", StringComparison.Ordinal)));
        StringAssert.Contains(facts.Single(fact => fact.GetProperty("id").GetString() == "startup-source-scope")
            .GetProperty("summary").GetString(), "selected 2/20 member hints");
        StringAssert.Contains(guidance.GetProperty("classification").GetProperty("discriminatingTests").ToString(),
            "No sampled hint is proof that an unlisted contract is absent");
    }

    private static JsonElement StartupGuidance(JsonDocument report) => report.RootElement.GetProperty("todos").EnumerateArray()
        .Single(todo => todo.GetProperty("id").GetString() == "UWMIG004").GetProperty("guidance");

    private static string[] StartupStrategyIds(JsonElement guidance) => guidance.GetProperty("candidateStrategies").EnumerateArray()
        .Select(strategy => strategy.GetProperty("id").GetString()!).ToArray();
}
