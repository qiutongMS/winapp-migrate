// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Text.Json;
using System.Text.Json.Nodes;
using UwpMigration.Mechanical;

namespace UwpMigration.Mechanical.Tests;

public partial class MigrateCommandTests
{
    [TestMethod]
    [DataRow("using Microsoft.UI.Xaml; var window = Window.Current;", "UWPC003")]
    [DataRow("using Window = Microsoft.UI.Xaml.Window; var window = Window.Current;", "UWPC003")]
    [DataRow("using W = Microsoft.UI.Xaml.Window; var window = W.Current;", "UWPC003")]
    [DataRow("var window = Windows.UI.Core.CoreWindow.GetForCurrentThread();", "UWPC002")]
    [DataRow("using Windows.UI.Core; CoreDispatcher dispatcher;", "UWPC002")]
    [DataRow("var view = Windows.UI.ViewManagement.ApplicationView.GetForCurrentView();", "UWPC004")]
    [DataRow("using Microsoft.UI.Xaml; var text = $\"Window: {Window.Current}\";", "UWPC003")]
    public async Task Verify_RejectsCurrentUwpResidueRegardlessOfTodoLabel(string code, string rule)
    {
        var source = await CreateUwpSourceAsync("CompatibilityApp");
        var target = NewTarget("compatibility-output");
        ArrangeTemplateCreation(target, "CompatibilityApp");
        var (created, output) = await InvokeAsync(source, target);
        Assert.AreEqual(0, created, output);
        await WriteAsync(target, "Compatibility.cs", code);

        var (failed, diagnostic) = await InvokeVerifyAsync(target);

        Assert.AreEqual(1, failed, diagnostic);
        StringAssert.Contains(diagnostic, $"Compatibility.cs:1: [{rule}]");
        var reportPath = Path.Combine(target.FullName, "migration-report.json");
        var report = JsonNode.Parse(await File.ReadAllTextAsync(reportPath))!;
        var todo = report["todos"]!.AsArray()
            .Single(item => item!["id"]!.GetValue<string>() == "UWMIG017")!;
        todo["status"] = "verified";
        await File.WriteAllTextAsync(reportPath, report.ToJsonString());
        var (stillFailed, _) = await InvokeVerifyAsync(target);
        Assert.AreEqual(1, stillFailed);
        using (var current = await ReadReportAsync(target))
            Assert.AreEqual("pending", current.RootElement.GetProperty("todos").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == "UWMIG017")
                .GetProperty("status").GetString());

        await WriteAsync(target, "Compatibility.cs", "var window = App.MainWindow;");
        var (repaired, repairedOutput) = await InvokeVerifyAsync(target);
        Assert.AreEqual(0, repaired, repairedOutput);
        using var repairedReport = await ReadReportAsync(target);
        Assert.AreEqual(0, repairedReport.RootElement.GetProperty("mechanicalVerification")
            .GetProperty("incompatibleUwpResiduals").GetArrayLength());
        Assert.IsFalse(repairedReport.RootElement.GetProperty("todos").EnumerateArray()
            .Any(item => item.GetProperty("id").GetString() == "UWMIG017"));
    }

    [TestMethod]
    public async Task Compatibility_AllowsDesktopWinRtAndNonCodeExamples()
    {
        var root = _tempDirectory.CreateSubdirectory("allowed-compatibility");
        await WriteAsync(root, "Allowed.cs", """
            using Windows.Storage;
            using Windows.Foundation;
            using Windows.UI;
            using Windows.UI.Composition;
            // Window.Current; Windows.UI.Xaml.Controls.Button; CoreDispatcher
            const string example = "Window.Current; CoreDispatcher";
            var dialog = new Windows.UI.Popups.MessageDialog("Ready");
            WinRT.Interop.InitializeWithWindow.Initialize(dialog, hwnd);
            class Window { public static object Current => new(); }
            var custom = Window.Current;
            """);
        await WriteAsync(root, "Allowed.xaml", """
            <Page xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                  xmlns:local="using:Example">
              <!-- <MediaElement /> -->
              <local:MediaElement />
            </Page>
            """);
        await WriteAsync(root, ".uwp-source\\Original.cs", "var window = Window.Current;");
        await WriteAsync(root, ".migration-evidence\\Example.cs", "var window = Window.Current;");
        await WriteAsync(root, "obj\\Generated.cs", "var window = Window.Current;");
        Assert.IsEmpty(MechanicalMigration.Engine.FindIncompatibleUwpResiduals(root.FullName));
    }

    [TestMethod]
    public async Task Migrate_ApiIdentityGuidanceCitesScopedConsumersAndUnprovenOwners()
    {
        var source = await CreateUwpSourceAsync("ApiIdentityApp");
        await WriteAsync(source, "Imports.cs", "global using Missing.Dependency;");
        await WriteAsync(source, "Capture.cs", """
            using Windows.UI.Xaml;
            using Windows.Graphics.Display;
            namespace Example;
            class Capture
            {
                Window _left;
                Window _right;
                void Screenshot(Window owner)
                {
                    var displayInfo = DisplayInformation.GetForCurrentView();
                    var scale = displayInfo.RawPixelsPerViewPixel;
                    System.Action callback = () => Use(displayInfo.DoNotAssociateInLambda);
                    void Nested() { Use(displayInfo.DoNotAssociateInLocalFunction); }
                    { Use(displayInfo.DoNotAssociateInNestedBlock); }
                    displayInfo = NextDisplay();
                    var unrelated = displayInfo.DoNotAssociateAfterAssignment;
                    var content = Window.Current.Content;
                    Window.Current.Activate();
                }
                void Other()
                {
                    dynamic displayInfo = null;
                    var unrelated = displayInfo.DoNotAssociateAcrossMethods;
                }
            }
            """);
        var (target, exit, output) = await MigrateAsync(source, "api-identity-output", "ApiIdentityApp");
        Assert.AreEqual(0, exit, output);
        using var report = await ReadReportAsync(target);
        var todo = report.RootElement.GetProperty("todos").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == "UWMIG023");
        Assert.AreEqual("pending", todo.GetProperty("status").GetString());
        Assert.AreEqual(3, todo.GetProperty("locations").GetArrayLength());
        var guidance = todo.GetProperty("guidance");
        var facts = guidance.GetProperty("facts").EnumerateArray().ToArray();
        Assert.IsTrue(facts.All(fact => fact.GetProperty("authority").GetString() == "provisional-detection"));
        var context = facts.Single(fact => fact.GetProperty("id").GetString()!.StartsWith("api-identity-context:", StringComparison.Ordinal));
        var contextText = context.GetProperty("summary").GetString()!;
        StringAssert.Contains(contextText, "global using Missing.Dependency;");
        StringAssert.Contains(contextText, "Window _left");
        StringAssert.Contains(contextText, "Window _right");
        StringAssert.Contains(contextText, "not owner proof");
        var uses = facts.Where(fact => fact.GetProperty("id").GetString()!.StartsWith("api-identity-use:", StringComparison.Ordinal)).ToArray();
        Assert.AreEqual(3, uses.Length);
        var display = uses.Single(fact => fact.GetProperty("summary").GetString()!.Contains("DisplayInformation.GetForCurrentView", StringComparison.Ordinal));
        var displayText = display.GetProperty("summary").GetString()!;
        StringAssert.Contains(displayText, "Example.Capture.Screenshot");
        StringAssert.Contains(displayText, "Window owner");
        StringAssert.Contains(displayText, "displayInfo.RawPixelsPerViewPixel");
        Assert.IsFalse(displayText.Contains("DoNotAssociate", StringComparison.Ordinal));
        var lines = (await ReadAsync(target, "Capture.cs")).Split('\n');
        foreach (var fact in uses)
        {
            var location = fact.GetProperty("locations")[0];
            Assert.AreEqual("Capture.cs", location.GetProperty("path").GetString());
            Assert.IsTrue(lines[location.GetProperty("line").GetInt32() - 1].Contains(".Current", StringComparison.Ordinal)
                || lines[location.GetProperty("line").GetInt32() - 1].Contains(".GetForCurrentView", StringComparison.Ordinal));
        }
        var actions = string.Join(" ", guidance.GetProperty("candidateStrategies").EnumerateArray()
            .SelectMany(strategy => strategy.GetProperty("actions").EnumerateArray()).Select(action => action.GetString()));
        foreach (var existing in new[] { "UWMIG004", "UWMIG007", "UWMIG009", "UWMIG015", "UWMIG017" })
            StringAssert.Contains(actions, existing);
        StringAssert.Contains(actions, "DataRequested");
        StringAssert.Contains(actions, "title-bar");
    }

    [TestMethod]
    [DataRow("using Microsoft.UI.Xaml; class C { object M() => Window.Current; }", false, true, "")]
    [DataRow("using W = Microsoft.UI.Xaml.Window; class C { object M() => W.Current; }", false, true, "")]
    [DataRow("using Window = Business.Session; class C { object M() => Window.Current; }", true, false, "Window = Business.Session")]
    [DataRow("namespace Business; class Window { public static object Current => null; } class C { object M() => Window.Current; }", false, false, "")]
    [DataRow("using Missing.Dependency; using Microsoft.UI.Xaml; class C { object M(dynamic Window) => Window.Current; }", true, false, "dynamic Window")]
    [DataRow("using Missing.Dependency; using Microsoft.UI.Xaml; class C : ExternalBase { object M() => Window.Current; }", true, false, "ExternalBase")]
    public async Task Migrate_ApiIdentityGuidancePreservesPlatformAndBusinessBoundaries(
        string code, bool unresolved, bool incompatible, string context)
    {
        var source = await CreateUwpSourceAsync("ApiIdentityBoundaryApp");
        await WriteAsync(source, "Consumer.cs", code);
        var (target, exit, output) = await MigrateAsync(source, "api-identity-boundary-output", "ApiIdentityBoundaryApp");
        Assert.AreEqual(0, exit, output);
        using var report = await ReadReportAsync(target);
        var todos = report.RootElement.GetProperty("todos").EnumerateArray().ToArray();
        Assert.AreEqual(incompatible, todos.Any(todo => todo.GetProperty("id").GetString() == "UWMIG017"));
        Assert.AreEqual(unresolved, todos.Any(todo => todo.GetProperty("id").GetString() == "UWMIG023"));
        if (unresolved)
        {
            var todo = todos.Single(todo => todo.GetProperty("id").GetString() == "UWMIG023");
            Assert.AreEqual("pending", todo.GetProperty("status").GetString());
            var summaries = string.Join(" ", todo.GetProperty("guidance").GetProperty("facts").EnumerateArray()
                .Select(fact => fact.GetProperty("summary").GetString()));
            StringAssert.Contains(summaries, context);
            StringAssert.Contains(summaries, "not a binding proof");
        }
    }

    [TestMethod]
    public async Task Verify_ApiIdentityGuidanceRefreshesCurrentFactsWithoutClosingUncertainty()
    {
        var source = await CreateUwpSourceAsync("ApiIdentityRefreshApp");
        await WriteAsync(source, "Consumer.cs", """
            using Missing.Original;
            using Microsoft.UI.Xaml;
            class C { object M() => Window.Current.Content; }
            """);
        var (target, exit, output) = await MigrateAsync(source, "api-identity-refresh-output", "ApiIdentityRefreshApp");
        Assert.AreEqual(0, exit, output);
        await WriteAsync(target, "Consumer.cs", """
            using Missing.Current;
            using Microsoft.UI.Xaml;

            class C { object M() => Window.Current.Bounds; }
            """);

        var (verified, diagnostic) = await InvokeVerifyAsync(target);

        Assert.AreEqual(0, verified, diagnostic);
        using (var report = await ReadReportAsync(target))
        {
            var todo = report.RootElement.GetProperty("todos").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == "UWMIG023");
            Assert.AreEqual("pending", todo.GetProperty("status").GetString());
            Assert.AreEqual(4, todo.GetProperty("locations")[0].GetProperty("line").GetInt32());
            var text = todo.GetProperty("guidance").GetProperty("facts").GetRawText();
            StringAssert.Contains(text, "Missing.Current");
            StringAssert.Contains(text, "Window.Current.Bounds");
            Assert.IsFalse(text.Contains("Missing.Original", StringComparison.Ordinal));
            Assert.IsFalse(text.Contains("Window.Current.Content", StringComparison.Ordinal));
        }

        await WriteAsync(target, "Consumer.cs", "class C { object M() => global::Microsoft.UI.Xaml.Window.Current; }");
        var (qualified, qualifiedOutput) = await InvokeVerifyAsync(target);
        Assert.AreEqual(1, qualified, qualifiedOutput);
        using var qualifiedReport = await ReadReportAsync(target);
        var qualifiedTodos = qualifiedReport.RootElement.GetProperty("todos").EnumerateArray().ToArray();
        Assert.IsFalse(qualifiedTodos.Any(todo => todo.GetProperty("id").GetString() == "UWMIG023"));
        Assert.IsTrue(qualifiedTodos.Any(todo => todo.GetProperty("id").GetString() == "UWMIG017"));
    }

    [TestMethod]
    public async Task Migrate_ApiIdentityGuidanceBoundsHintsWithoutDroppingLocations()
    {
        var source = await CreateUwpSourceAsync("ApiIdentityBoundedApp");
        await WriteAsync(source, "Consumer.cs",
            "using Missing.Dependency; using Microsoft.UI.Xaml; class C { void M() {\n"
            + string.Concat(Enumerable.Repeat("_ = Window.Current.Content;\n", 35)) + "} }");
        var (target, exit, output) = await MigrateAsync(source, "api-identity-bounded-output", "ApiIdentityBoundedApp");
        Assert.AreEqual(0, exit, output);
        using var report = await ReadReportAsync(target);
        var todo = report.RootElement.GetProperty("todos").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == "UWMIG023");
        Assert.AreEqual(35, todo.GetProperty("locations").GetArrayLength());
        var facts = todo.GetProperty("guidance").GetProperty("facts").EnumerateArray().ToArray();
        Assert.AreEqual(32, facts.Count(fact => fact.GetProperty("id").GetString()!.StartsWith("api-identity-use:", StringComparison.Ordinal)));
        var scope = facts.Single(fact => fact.GetProperty("id").GetString() == "api-identity-scope");
        StringAssert.Contains(scope.GetProperty("summary").GetString()!, "32 of 35");
        StringAssert.Contains(scope.GetProperty("summary").GetString()!, "not a binding proof");
    }

    [TestMethod]
    [DataRow("Screen.xaml", "<Page><MediaElement /></Page>", "UWPC005")]
    [DataRow("Screen.xaml", "<Page><CaptureElement /></Page>", "UWPC005")]
    [DataRow("Target.csproj", "<Project><PropertyGroup><TargetPlatformIdentifier>UAP</TargetPlatformIdentifier></PropertyGroup></Project>", "UWPC006")]
    [DataRow("Target.csproj", "<Project><PropertyGroup><OutputType>AppContainerExe</OutputType></PropertyGroup></Project>", "UWPC006")]
    [DataRow("Target.csproj", "<Project><ItemGroup><PackageReference Include=\"Microsoft.NETCore.UniversalWindowsPlatform\" /></ItemGroup></Project>", "UWPC006")]
    [DataRow("Target.csproj", "<Project><ItemGroup><Content Include=\"$(SharedContentDir)\\Assets\\logo.png\" /></ItemGroup></Project>", "UWPC006")]
    [DataRow("Target.csproj", "<Project>", "UWPC000")]
    public async Task Compatibility_ReportsXamlAndProjectResidue(string path, string content, string rule)
    {
        var root = _tempDirectory.CreateSubdirectory("xml-compatibility");
        await WriteAsync(root, path, content);
        var issue = MechanicalMigration.Engine.FindIncompatibleUwpResiduals(root.FullName).Single();
        Assert.AreEqual(rule, issue.RuleId);
        Assert.AreEqual(path, issue.Location.Path);
        Assert.AreEqual(1, issue.Location.Line);
        Assert.IsFalse(string.IsNullOrWhiteSpace(issue.RequiredResolution));
    }

    [TestMethod]
    public async Task Migrate_TodosIncludeStructuredExecutionContract()
    {
        var source = await CreateUwpSourceAsync("TodoContractApp");
        var shared = _tempDirectory.CreateSubdirectory("TodoContractShared");
        await WriteAsync(shared, "TodoContractShared.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>netstandard2.0</TargetFramework></PropertyGroup>
            </Project>
            """);
        await WriteAsync(source, "TodoContractApp.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Legacy.Todo" Version="2.4.6" />
                <ProjectReference Include="..\TodoContractShared\TodoContractShared.csproj" />
              </ItemGroup>
            </Project>
            """);
        await WriteAsync(source, "App.xaml", "<Application />");
        await WriteAsync(
            source,
            "App.xaml.cs",
            "namespace TodoContractApp; public sealed partial class App { }");
        var target = new DirectoryInfo(Path.Combine(
            _tempDirectory.FullName,
            "todo-contract-output"));
        ArrangeTemplateCreation(target, "TodoContractApp");

        var (exit, output) = await InvokeAsync(source, target);

        Assert.AreEqual(0, exit, output);
        StringAssert.Contains(output, "TODO contract:");
        using var report = JsonDocument.Parse(await File.ReadAllTextAsync(
            Path.Combine(target.FullName, "migration-report.json"),
            TestContext.CancellationToken));
        Assert.AreEqual(
            "1.7",
            report.RootElement.GetProperty("schemaVersion").GetString());
        Assert.IsFalse(report.RootElement.TryGetProperty("todoGraph", out _));
        var todos = report.RootElement.GetProperty("todos")
            .EnumerateArray()
            .ToDictionary(todo => todo.GetProperty("id").GetString()!);
        foreach (var id in new[]
        {
            "UWMIG001",
            "UWMIG002",
            "UWMIG003",
            "UWMIG004"
        })
        {
            var todo = todos[id];
            Assert.IsFalse(todo.TryGetProperty("workSlices", out _));
            Assert.AreEqual(
                "mechanical",
                todo.GetProperty("origin").GetString());
            Assert.IsFalse(todo.TryGetProperty("dependsOn", out _));
            Assert.IsTrue(todo.GetProperty("touchSet")
                .GetProperty("conflictKeys").GetArrayLength() > 0);
            Assert.IsTrue(todo.GetProperty("affectedFeatures")
                .GetArrayLength() > 0);
            var guidance = todo.GetProperty("guidance");
            Assert.IsTrue(guidance.GetProperty("facts").GetArrayLength() > 0);
            Assert.IsTrue(guidance.GetProperty("completionChecks")
                .GetArrayLength() > 0);
            Assert.IsFalse(guidance.GetProperty("completionChecks")
                .EnumerateArray()
                .Any(check =>
                    check.GetProperty("verificationKind").GetString() ==
                    "state-set"));
            Assert.IsTrue(guidance.GetProperty("candidateStrategies")
                .EnumerateArray()
                .All(strategy =>
                    strategy.GetProperty("preconditions").GetArrayLength() > 0
                    && strategy.GetProperty("risks").GetArrayLength() > 0));
        }
        Assert.AreEqual(
            "app-resources",
            todos["UWMIG001"].GetProperty("category").GetString());
        Assert.AreEqual(
            "startup-lifecycle",
            todos["UWMIG004"].GetProperty("category").GetString());
        foreach (var id in new[] { "UWMIG001", "UWMIG004" })
        {
            var checks = todos[id].GetProperty("guidance").GetProperty("completionChecks").EnumerateArray();
            var check = checks.Single(check => check.GetProperty("verificationKind").GetString() == "surface-binding");
            Assert.IsTrue(todos[id].GetProperty("guidance").GetProperty("completionChecks").EnumerateArray()
                .Any(check => check.GetProperty("verificationKind").GetString() == "todo-resolution-evidence"));
            Assert.AreEqual("surface-binding", check.GetProperty("verificationKind").GetString());
            Assert.AreEqual(id, check.GetProperty("target").GetString());
            Assert.AreEqual(0, todos[id].GetProperty("affectedSurfaces").GetArrayLength());
        }
        Assert.AreEqual(
            "App.xaml",
            todos["UWMIG001"].GetProperty("touchSet")
                .GetProperty("paths")[0].GetString());
        CollectionAssert.Contains(
            todos["UWMIG004"].GetProperty("touchSet")
                .GetProperty("paths")
                .EnumerateArray()
                .Select(path => path.GetString())
                .ToArray(),
            "App.xaml.cs");

        var dependencyFacts = todos["UWMIG003"]
            .GetProperty("guidance")
            .GetProperty("facts")
            .EnumerateArray()
            .Select(fact => fact.GetProperty("summary").GetString()!)
            .ToArray();
        Assert.IsTrue(dependencyFacts.Any(summary =>
            summary.Contains("Legacy.Todo", StringComparison.Ordinal)
            && summary.Contains("review-required", StringComparison.Ordinal)));
        Assert.IsTrue(dependencyFacts.Any(summary =>
            summary.Contains(
                @"..\TodoContractShared\TodoContractShared.csproj",
                StringComparison.Ordinal)
            && summary.Contains("resolved", StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow("todoGraph")]
    [DataRow("dependsOn")]
    [DataRow("workSlices")]
    public async Task Verify_RetiredTodoProtocolsAreRejectedWithoutRewritingReport(string field)
    {
        var source = await CreateUwpSourceAsync("LegacyTodoContractApp");
        await WriteAsync(source, "App.xaml", "<Application />");
        await WriteAsync(
            source,
            "App.xaml.cs",
            "namespace LegacyTodoContractApp; public sealed partial class App { }");
        var target = new DirectoryInfo(Path.Combine(
            _tempDirectory.FullName,
            "legacy-todo-contract-output"));
        ArrangeTemplateCreation(target, "LegacyTodoContractApp");
        var (migrateExit, migrateOutput) = await InvokeAsync(source, target);
        Assert.AreEqual(0, migrateExit, migrateOutput);

        var reportPath = Path.Combine(target.FullName, "migration-report.json");
        var report = JsonNode.Parse(await File.ReadAllTextAsync(
            reportPath,
            TestContext.CancellationToken))!;
        var todos = report["todos"]!.AsArray()
            .ToDictionary(todo => todo!["id"]!.GetValue<string>());
        todos["UWMIG001"]!["status"] = "accepted";
        if (field == "dependsOn")
            todos["UWMIG001"]![field] = new JsonArray("UWMIG003");
        if (field == "workSlices")
            todos["UWMIG001"]![field] = new JsonArray
        {
            new JsonObject
            {
                ["id"] = "UWMIG001:legacy-work",
                ["stage"] = "preparation"
            }
        };
        if (field == "todoGraph")
            report[field] = new JsonObject
            {
                ["status"] = "valid",
                ["workItems"] = new JsonArray(),
                ["edges"] = new JsonArray(),
                ["executionWaves"] = new JsonArray(),
                ["issues"] = new JsonArray()
            };
        await File.WriteAllTextAsync(
            reportPath,
            report.ToJsonString(new JsonSerializerOptions
            {
                WriteIndented = true
            }),
            TestContext.CancellationToken);
        var original = await File.ReadAllTextAsync(reportPath, TestContext.CancellationToken);

        var (verifyExit, verifyOutput) = await InvokeVerifyAsync(target);

        Assert.AreNotEqual(0, verifyExit, verifyOutput);
        StringAssert.Contains(verifyOutput, field);
        Assert.AreEqual(original, await File.ReadAllTextAsync(reportPath, TestContext.CancellationToken));
    }
}
