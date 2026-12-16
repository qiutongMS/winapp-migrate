// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Xml.Linq;
using UwpMigration.Mechanical;
using WinAppMigration.Cli.Pipelines.Uwp;

namespace UwpMigration.Mechanical.Tests;

[TestClass]
[DoNotParallelize]
public class MigrateSourceProjectTests : MigrateCommandTestBase
{
    private readonly MsBuildProjectItemEvaluator _evaluator = new(new ProcessRunner());

    private Task<(int ExitCode, string Output)> CreateAsync(DirectoryInfo source, DirectoryInfo target, params string[] arguments)
    {
        ArrangeBasicTemplateCreation("AppApp", customizeTemplate: directory =>
        {
            var path = Path.Combine(directory.FullName, "AppApp.csproj");
            var project = XDocument.Load(path);
            project.Root!.Element("PropertyGroup")!.Add(new XElement("TargetPlatformMinVersion", "10.0.17763.0"));
            project.Save(path);
        });
        return InvokeCapturingConsoleAsync(new MigrateCommand(new MechanicalMigration.Engine(FakeDotNet, _evaluator)),
            [source.FullName, "--output", target.FullName, .. arguments]);
    }

    private Task<(int ExitCode, string Output)> VerifyAsync(DirectoryInfo target, params string[] arguments) =>
        InvokeCapturingConsoleAsync(new MigrateVerifyCommand(_evaluator), [target.FullName, .. arguments]);

    [TestMethod]
    public async Task Create_MigratesReleaseOnlyTransitiveLibrariesAndPreservesReferenceContext()
    {
        var workspace = _tempDirectory.CreateSubdirectory("Workspace");
        workspace.CreateSubdirectory(".git");
        var source = workspace.CreateSubdirectory("App");
        var library = workspace.CreateSubdirectory("Library");
        var shared = library.CreateSubdirectory("Shared");
        await WriteAsync(source, "App.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup>
              <ItemGroup Condition="'$(Configuration)' == 'Release'">
                <ProjectReference Include="..\Library\Library.csproj" Condition="'$(SkipLibrary)' != 'true'">
                  <AdditionalProperties>Flavor=One</AdditionalProperties>
                </ProjectReference>
              </ItemGroup>
            </Project>
            """);
        await WriteAsync(library, "Library.csproj", """
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
              <PropertyGroup><TargetPlatformIdentifier>UAP</TargetPlatformIdentifier><OutputType>Library</OutputType><RootNamespace>Original.Library</RootNamespace></PropertyGroup>
              <ItemGroup>
                <Compile Include="Control.xaml.cs"><DependentUpon>Control.xaml</DependentUpon></Compile>
                <Page Include="Control.xaml" />
                <Content Include="data.json"><CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory></Content>
                <PRIResource Include="Strings\en-US\Resources.resw"><TargetPath>Strings\en-US\Resources.resw</TargetPath></PRIResource>
                <ProjectReference Include="Shared\Shared.csproj"><AdditionalProperties>Flavor=Two</AdditionalProperties><GlobalPropertiesToRemove>Keep</GlobalPropertiesToRemove><SetConfiguration>Configuration=Debug</SetConfiguration><SetPlatform>Platform=AnyCPU</SetPlatform></ProjectReference>
              </ItemGroup>
            </Project>
            """);
        await WriteAsync(library, "Control.xaml.cs", "namespace Original.Library; public class Control : Windows.UI.Xaml.Controls.UserControl { }");
        await WriteAsync(library, "Control.xaml", """<UserControl xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" />""");
        await WriteAsync(library, "data.json", """{"original":true}""");
        await WriteAsync(library, @"Strings\en-US\Resources.resw", "<root />");
        await WriteAsync(shared, "Shared.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");
        await WriteAsync(shared, "Model.cs", "namespace Original.Shared; public class Model { }");
        var original = await ReadAsync(library, "Control.xaml.cs");
        var target = NewTarget("Output");

        var (exit, output) = await CreateAsync(source, target);

        Assert.AreEqual(0, exit, output);
        Assert.AreEqual(original, await ReadAsync(library, "Control.xaml.cs"));
        var entry = XDocument.Parse(await ReadAsync(target, "AppApp.csproj"));
        var reference = entry.Descendants("ProjectReference").Single();
        Assert.AreEqual("'$(Configuration)' == 'Release'", (string?)reference.Parent!.Attribute("Condition"));
        Assert.AreEqual("'$(SkipLibrary)' != 'true'", (string?)reference.Attribute("Condition"));
        Assert.AreEqual("Flavor=One", reference.Element("AdditionalProperties")!.Value);
        var targetLibrary = Path.GetFullPath((string)reference.Attribute("Include")!, target.FullName);
        Assert.IsTrue(File.Exists(targetLibrary));
        var converted = XDocument.Load(targetLibrary);
        Assert.AreEqual("Library", converted.Descendants("OutputType").Single().Value);
        Assert.AreEqual("net10.0-windows10.0.19041.0", converted.Descendants("TargetFramework").Single().Value);
        Assert.AreEqual("10.0.17763.0", converted.Descendants("TargetPlatformMinVersion").Single().Value);
        Assert.AreEqual("Original.Library", converted.Descendants("RootNamespace").Single().Value);
        Assert.AreEqual("PreserveNewest", converted.Descendants("Content").Single().Element("CopyToOutputDirectory")!.Value);
        Assert.AreEqual(@"Strings\en-US\Resources.resw", converted.Descendants("PRIResource").Single().Element("TargetPath")!.Value);
        Assert.IsTrue(File.Exists(Path.Combine(Path.GetDirectoryName(targetLibrary)!, @"Strings\en-US\Resources.resw")));
        StringAssert.Contains(await File.ReadAllTextAsync(Path.Combine(Path.GetDirectoryName(targetLibrary)!, "Control.xaml.cs"), TestContext.CancellationToken),
            "Microsoft.UI.Xaml.Controls.UserControl");
        Assert.IsFalse(File.Exists(Path.Combine(target.FullName, "Control.xaml.cs")));
        using (var report = await ReadReportAsync(target))
        {
            var dependencies = report.RootElement.GetProperty("dependencyAnalysis");
            Assert.AreEqual(3, dependencies.GetProperty("projects").GetArrayLength());
            Assert.AreEqual("resolved", dependencies.GetProperty("projectReferences")[0].GetProperty("resolutionStatus").GetString());
            var graph = report.RootElement.GetProperty("mechanicalVerification").GetProperty("targetProjectGraph");
            Assert.AreEqual("passed", graph.GetProperty("status").GetString());
            StringAssert.Contains(graph.GetProperty("scope").GetString(), "not-all-configurations");
            Assert.IsTrue(graph.GetProperty("evaluations").EnumerateArray().Any(item =>
                item.GetProperty("role").GetString() == "candidate-ownership-only"));
        }

        var (verifyExit, verifyOutput) = await VerifyAsync(target, "--configuration", "Release", "--architecture", "x64",
            "--runtime", "win-x64", "--framework", "net10.0-windows10.0.19041.0", "--property", "Keep=parent");

        Assert.AreEqual(0, verifyExit, verifyOutput);
        using var verified = await ReadReportAsync(target);
        var evaluations = verified.RootElement.GetProperty("mechanicalVerification")
            .GetProperty("targetProjectGraph").GetProperty("evaluations").EnumerateArray().ToList();
        var libraryEvaluation = evaluations.Single(item => item.GetProperty("project").GetString()!.EndsWith("/Library.csproj", StringComparison.Ordinal));
        Assert.AreEqual("Release", libraryEvaluation.GetProperty("properties").GetProperty("Configuration").GetString());
        Assert.AreEqual("x64", libraryEvaluation.GetProperty("properties").GetProperty("Platform").GetString());
        Assert.AreEqual("One", libraryEvaluation.GetProperty("properties").GetProperty("Flavor").GetString());
        var sharedEvaluation = evaluations.Single(item => item.GetProperty("project").GetString()!.EndsWith("/Shared.csproj", StringComparison.Ordinal));
        Assert.AreEqual("Two", sharedEvaluation.GetProperty("properties").GetProperty("Flavor").GetString());
        Assert.AreEqual("Debug", sharedEvaluation.GetProperty("properties").GetProperty("Configuration").GetString());
        Assert.AreEqual("AnyCPU", sharedEvaluation.GetProperty("properties").GetProperty("Platform").GetString());
        Assert.AreEqual("win-x64", sharedEvaluation.GetProperty("properties").GetProperty("RuntimeIdentifier").GetString());
        Assert.AreEqual("net10.0", sharedEvaluation.GetProperty("properties").GetProperty("TargetFramework").GetString());
        Assert.IsFalse(sharedEvaluation.GetProperty("properties").TryGetProperty("Keep", out _));
    }

    [TestMethod]
    public async Task Create_PreservesChooseBranchesWithoutEnablingBothReferences()
    {
        var workspace = _tempDirectory.CreateSubdirectory("Branches");
        var source = workspace.CreateSubdirectory("App");
        await WriteAsync(source, "App.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup>
              <Choose>
                <When Condition="'$(Configuration)' == 'Release'"><ItemGroup><ProjectReference Include="..\First\Shared.csproj" /></ItemGroup></When>
                <Otherwise><ItemGroup><ProjectReference Include="..\Second\Shared.csproj" /></ItemGroup></Otherwise>
              </Choose>
            </Project>
            """);
        foreach (var name in new[] { "First", "Second" })
        {
            var library = workspace.CreateSubdirectory(name);
            await WriteAsync(library, "Shared.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");
            await WriteAsync(library, "Model.cs", $"namespace {name}; public class Model {{ }}");
        }
        var target = NewTarget("BranchOutput");

        var (exit, output) = await CreateAsync(source, target, "--source-workspace", workspace.FullName);

        Assert.AreEqual(0, exit, output);
        var entry = XDocument.Parse(await ReadAsync(target, "AppApp.csproj"));
        Assert.HasCount(2, entry.Root!.Element("Choose")!.Elements().ToList());
        var debug = await _evaluator.EvaluateAsync(new FileInfo(Path.Combine(target.FullName, "AppApp.csproj")), TestContext.CancellationToken);
        var release = await _evaluator.EvaluateAsync(new FileInfo(Path.Combine(target.FullName, "AppApp.csproj")),
            new Dictionary<string, string> { ["Configuration"] = "Release" }, TestContext.CancellationToken);
        StringAssert.Contains(debug.Items.Single(item => item.Kind == "ProjectReference").FullPath, "Second");
        StringAssert.Contains(release.Items.Single(item => item.Kind == "ProjectReference").FullPath, "First");
    }

    [TestMethod]
    public async Task Create_ReportsDynamicMissingUnsupportedAndOutsideWorkspaceReferences()
    {
        var workspace = _tempDirectory.CreateSubdirectory("Bounded");
        workspace.CreateSubdirectory(".git");
        var source = workspace.CreateSubdirectory("App");
        await WriteAsync(source, "App.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="$(Dynamic)" />
                <ProjectReference Include="..\Missing\Missing.csproj" Condition="false" />
                <ProjectReference Include="..\Legacy\Legacy.vbproj" />
                <ProjectReference Include="..\..\Outside\Outside.csproj" />
              </ItemGroup>
            </Project>
            """);
        await WriteAsync(workspace, @"Legacy\Legacy.vbproj", "<Project />");
        await WriteAsync(_tempDirectory, @"Outside\Outside.csproj", """<Project><ItemGroup><PackageReference Include="Do.Not.Inspect" /></ItemGroup></Project>""");
        var target = NewTarget("BoundedOutput");

        var (exit, output) = await CreateAsync(source, target);

        Assert.AreEqual(0, exit, output);
        using var report = await ReadReportAsync(target);
        var dependencies = report.RootElement.GetProperty("dependencyAnalysis");
        var statuses = dependencies.GetProperty("projectReferences").EnumerateArray()
            .Select(reference => reference.GetProperty("resolutionStatus").GetString()).ToList();
        CollectionAssert.AreEquivalent(new[] { "unresolved", "missing", "resolved", "outside-workspace-or-unsafe" }, statuses);
        Assert.AreEqual(2, dependencies.GetProperty("projects").GetArrayLength());
        Assert.AreEqual(0, dependencies.GetProperty("packageReferences").GetArrayLength());
        var legacy = dependencies.GetProperty("projects").EnumerateArray().Single(project => project.GetProperty("path").GetString()!.EndsWith(".vbproj", StringComparison.Ordinal));
        Assert.AreEqual("review-required", legacy.GetProperty("migrationStatus").GetString());
        var entry = XDocument.Parse(await ReadAsync(target, "AppApp.csproj"));
        Assert.IsFalse(entry.Descendants("ProjectReference").Any());
        StringAssert.Contains(report.RootElement.GetProperty("todos").ToString(), "$(Dynamic)");
    }

    [TestMethod]
    public async Task Create_RequiresExplicitWorkspaceForSiblingsWithoutGit()
    {
        var workspace = Directory.CreateTempSubdirectory("winapp-migrate-no-git-");
        RegisterCleanup(workspace.FullName);
        var source = workspace.CreateSubdirectory("App");
        await WriteAsync(source, "App.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup><ItemGroup><ProjectReference Include="..\Lib\Lib.csproj" /></ItemGroup></Project>""");
        await WriteAsync(workspace, @"Lib\Lib.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");
        var target = NewTarget("NoGitOutput");

        var (exit, output) = await CreateAsync(source, target);

        Assert.AreEqual(0, exit, output);
        using var report = await ReadReportAsync(target);
        Assert.AreEqual(1, report.RootElement.GetProperty("dependencyAnalysis").GetProperty("projects").GetArrayLength());
        Assert.AreEqual("outside-workspace-or-unsafe", report.RootElement.GetProperty("dependencyAnalysis")
            .GetProperty("projectReferences")[0].GetProperty("resolutionStatus").GetString());
        await WriteAsync(source, @"Extra\Extra.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");
        var sourceProject = XDocument.Parse(await ReadAsync(source, "App.csproj"));
        sourceProject.Root!.Add(new XElement("ItemGroup", new XElement("ProjectReference", new XAttribute("Include", @"Extra\Extra.csproj"))));
        sourceProject.Save(Path.Combine(source.FullName, "App.csproj"));

        var (verifyExit, verifyOutput) = await VerifyAsync(target);

        Assert.AreEqual(0, verifyExit, verifyOutput);
        using var refreshed = await ReadReportAsync(target);
        var discovered = refreshed.RootElement.GetProperty("dependencyAnalysis").GetProperty("projects").EnumerateArray()
            .Single(project => project.GetProperty("path").GetString() == "Extra/Extra.csproj");
        Assert.AreEqual("review-required", discovered.GetProperty("migrationStatus").GetString());
        Assert.IsFalse(discovered.TryGetProperty("targetProject", out _));
        Assert.IsFalse(Directory.Exists(Path.Combine(target.FullName, ".migration-projects")));
    }

    [TestMethod]
    public async Task Verify_DetectsMissingConditionallyInactiveLibraryInput()
    {
        var workspace = _tempDirectory.CreateSubdirectory("MissingInput");
        var source = workspace.CreateSubdirectory("App");
        await WriteAsync(source, "App.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup><ItemGroup Condition="'$(Configuration)' == 'Release'"><ProjectReference Include="..\Lib\Lib.csproj" /></ItemGroup></Project>""");
        await WriteAsync(workspace, @"Lib\Lib.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");
        await WriteAsync(workspace, @"Lib\Model.cs", "public class Model { }");
        var target = NewTarget("MissingInputOutput");
        var (exit, output) = await CreateAsync(source, target, "--source-workspace", workspace.FullName);
        Assert.AreEqual(0, exit, output);
        File.Delete(Path.Combine(target.FullName, @".migration-projects\Lib\Model.cs"));

        var (verifyExit, verifyOutput) = await VerifyAsync(target);

        Assert.AreEqual(1, verifyExit, verifyOutput);
        using var report = await ReadReportAsync(target);
        Assert.AreEqual("incomplete", report.RootElement.GetProperty("mechanicalVerification").GetProperty("targetProjectGraph").GetProperty("status").GetString());
        await WriteAsync(target, @".migration-projects\Lib\Renamed.cs", "public class Model { }");
        var libraryPath = Path.Combine(target.FullName, @".migration-projects\Lib\Lib.csproj");
        var library = XDocument.Load(libraryPath);
        library.Descendants("Compile").Single().SetAttributeValue("Include", "Renamed.cs");
        library.Save(libraryPath);
        File.Move(Path.Combine(target.FullName, "AppApp.csproj"), Path.Combine(target.FullName, "RenamedApp.csproj"));

        var (renamedExit, renamedOutput) = await VerifyAsync(target, "--target-project", "RenamedApp.csproj");

        Assert.AreEqual(0, renamedExit, renamedOutput);
    }

    [TestMethod]
    public async Task Create_RejectsWorkspaceAndOutputOverlapBeforeScaffolding()
    {
        var source = _tempDirectory.CreateSubdirectory("InvalidWorkspace");
        await WriteAsync(source, "App.csproj", ClassicUwpCsproj);
        var unrelated = _tempDirectory.CreateSubdirectory("Unrelated");
        var target = NewTarget("InvalidWorkspaceOutput");

        var (exit, output) = await CreateAsync(source, target, "--source-workspace", unrelated.FullName);

        Assert.AreEqual(1, exit, output);
        Assert.IsFalse(target.Exists);
        Assert.IsEmpty(FakeDotNet.ArgumentListInvocations);
        await WriteAsync(unrelated, "Lib.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");
        await WriteAsync(source, "App.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup><ItemGroup><ProjectReference Include="..\Unrelated\Lib.csproj" /></ItemGroup></Project>""");

        var (overlapExit, overlapOutput) = await CreateAsync(source, unrelated);

        Assert.AreEqual(1, overlapExit, overlapOutput);
        StringAssert.Contains(overlapOutput, "output overlaps a source dependency");
        Assert.IsEmpty(FakeDotNet.ArgumentListInvocations);
    }

    [TestMethod]
    public async Task Create_RetainsOrderedPropertiesChooseItemsAndReferenceRemovals()
    {
        var workspace = _tempDirectory.CreateSubdirectory("Ordered");
        await WriteAsync(workspace, ".git", "gitdir: unused-test-marker");
        var source = workspace.CreateSubdirectory("App");
        var library = workspace.CreateSubdirectory("Lib");
        await WriteAsync(source, "App.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>uap10.0</TargetFramework><Pick>first</Pick></PropertyGroup>
              <ItemGroup><ProjectReference Include="..\Lib\Lib.csproj" /></ItemGroup>
              <ItemGroup Condition="'$(Pick)' == 'second'"><ProjectReference Remove="..\Lib\Lib.csproj" /></ItemGroup>
              <PropertyGroup><Pick>second</Pick></PropertyGroup>
            </Project>
            """);
        await WriteAsync(library, "Lib.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework><Pick>first</Pick></PropertyGroup>
              <Choose>
                <When Condition="'$(Pick)' == 'first'">
                  <PropertyGroup><Pick>second</Pick><DefineConstants>ONE</DefineConstants></PropertyGroup>
                  <ItemGroup><Content Include="data.json"><CopyToOutputDirectory>Always</CopyToOutputDirectory></Content></ItemGroup>
                </When>
                <Otherwise><ItemGroup><Content Include="wrong.json" /></ItemGroup></Otherwise>
              </Choose>
              <ItemGroup><Compile Remove="Excluded\**\*.cs" /></ItemGroup>
            </Project>
            """);
        await WriteAsync(library, "data.json", "{}");
        await WriteAsync(library, "Model.cs", "public class Model { }");
        await WriteAsync(library, @"Excluded\Excluded.cs", "public class Excluded { }");
        var target = NewTarget("OrderedOutput");

        var (exit, output) = await CreateAsync(source, target);

        Assert.AreEqual(0, exit, output);
        var entry = await _evaluator.EvaluateAsync(new FileInfo(Path.Combine(target.FullName, "AppApp.csproj")), TestContext.CancellationToken);
        Assert.IsFalse(entry.Items.Any(item => item.Kind == "ProjectReference"), "The copied Remove must retain its evaluated property condition.");
        var converted = new FileInfo(Path.Combine(target.FullName, @".migration-projects\Lib\Lib.csproj"));
        var evaluated = await _evaluator.EvaluateAsync(converted, TestContext.CancellationToken);
        Assert.AreEqual("data.json", evaluated.Items.Single(item => item.Kind == "Content").Identity);
        Assert.AreEqual("Model.cs", evaluated.Items.Single(item => item.Kind == "Compile").Identity);
        Assert.HasCount(1, XDocument.Load(converted.FullName).Root!.Elements("Choose").ToList());
    }

    [TestMethod]
    public async Task Analyze_EvaluatesSameProjectWithDistinctCaseSensitivePropertyValues()
    {
        var target = _tempDirectory.CreateSubdirectory("Contexts");
        await WriteAsync(target, "App.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0-windows10.0.19041.0</TargetFramework><EnableDefaultItems>false</EnableDefaultItems></PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="Lib\Lib.csproj"><AdditionalProperties>Flavor=One;Configuration=Release</AdditionalProperties></ProjectReference>
                <ProjectReference Include="Lib\Lib.csproj"><AdditionalProperties>Flavor=one;Configuration=Release</AdditionalProperties></ProjectReference>
              </ItemGroup>
            </Project>
            """);
        await WriteAsync(target, @"Lib\Lib.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");
        var entry = await _evaluator.EvaluateAsync(new FileInfo(Path.Combine(target.FullName, "App.csproj")),
            new Dictionary<string, string> { ["TargetFramework"] = "net10.0-windows10.0.19041.0" }, TestContext.CancellationToken);

        var graph = await MechanicalMigration.Engine.AnalyzeTargetProjectGraphAsync(target.FullName,
            Path.Combine(target.FullName, "App.csproj"), _evaluator, TestContext.CancellationToken, entry);

        Assert.AreEqual("passed", graph.Status);
        var libraries = graph.Evaluations.Where(evaluation => evaluation.Role == "evaluated-reference").ToList();
        Assert.HasCount(2, libraries);
        Assert.IsTrue(libraries.All(evaluation => evaluation.Properties["Configuration"] == "Release"));
        Assert.IsTrue(libraries.All(evaluation => evaluation.Properties["TargetFramework"] == "net10.0"));
        CollectionAssert.AreEquivalent(new[] { "One", "one" }, libraries.Select(evaluation => evaluation.Properties["Flavor"]).ToList());
    }

    [TestMethod]
    public async Task Analyze_DoesNotClaimDefaultOrMultiTargetedEvaluationIsASelectedReferenceContext()
    {
        var target = _tempDirectory.CreateSubdirectory("UnknownContext");
        await WriteAsync(target, "App.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultItems>false</EnableDefaultItems></PropertyGroup>
              <ItemGroup><ProjectReference Include="Lib\Lib.csproj"><AdditionalProperties>Flavor=selected</AdditionalProperties></ProjectReference></ItemGroup>
            </Project>
            """);
        await WriteAsync(target, @"Lib\Lib.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFrameworks>net10.0;netstandard2.0</TargetFrameworks></PropertyGroup></Project>""");

        var unsupported = await MechanicalMigration.Engine.AnalyzeTargetProjectGraphAsync(target.FullName,
            Path.Combine(target.FullName, "App.csproj"), FakeMsBuildEvaluator, TestContext.CancellationToken);
        var multiTargeted = await MechanicalMigration.Engine.AnalyzeTargetProjectGraphAsync(target.FullName,
            Path.Combine(target.FullName, "App.csproj"), _evaluator, TestContext.CancellationToken);

        Assert.AreEqual("incomplete", unsupported.Status);
        Assert.IsTrue(unsupported.Issues.Any(issue => issue.Reason.Contains("does not support", StringComparison.Ordinal)));
        Assert.AreEqual("selected", unsupported.Evaluations.Single(evaluation => evaluation.Role == "evaluated-reference").Properties["Flavor"]);
        Assert.AreEqual("incomplete", multiTargeted.Status);
        Assert.IsTrue(multiTargeted.Issues.Any(issue => issue.Reason.Contains("multi-targeted", StringComparison.Ordinal)));
        var entryProject = XDocument.Load(Path.Combine(target.FullName, "App.csproj"));
        entryProject.Descendants("TargetFramework").Single().ReplaceWith(new XElement("TargetFrameworks", "net10.0;netstandard2.0"));
        entryProject.Save(Path.Combine(target.FullName, "App.csproj"));
        await WriteAsync(target, @"Lib\Lib.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");

        var multiTargetedEntry = await MechanicalMigration.Engine.AnalyzeTargetProjectGraphAsync(target.FullName,
            Path.Combine(target.FullName, "App.csproj"), _evaluator, TestContext.CancellationToken);

        Assert.AreEqual("incomplete", multiTargetedEntry.Status);
        Assert.IsTrue(multiTargetedEntry.Issues.Any(issue => issue.Reason.Contains("multi-targeted entry", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Create_DoesNotFollowSourceProjectJunction()
    {
        var workspace = _tempDirectory.CreateSubdirectory("JunctionWorkspace");
        workspace.CreateSubdirectory(".git");
        var source = workspace.CreateSubdirectory("App");
        var external = _tempDirectory.CreateSubdirectory("JunctionExternal");
        await WriteAsync(source, "App.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup><ItemGroup><ProjectReference Include="..\Linked\Library.csproj" /></ItemGroup></Project>""");
        await WriteAsync(external, "Library.csproj", """<Project><ItemGroup><PackageReference Include="Do.Not.Read" /></ItemGroup></Project>""");
        var junction = Path.Combine(workspace.FullName, "Linked");
        if (!TryCreateDirectoryJunction(junction, external.FullName, out _))
        {
            Assert.Inconclusive("The host cannot create a Windows directory junction.");
            return;
        }
        try
        {
            var target = NewTarget("JunctionOutput");
            var (exit, output) = await CreateAsync(source, target);
            Assert.AreEqual(0, exit, output);
            using var report = await ReadReportAsync(target);
            var analysis = report.RootElement.GetProperty("dependencyAnalysis");
            Assert.AreEqual(1, analysis.GetProperty("projects").GetArrayLength());
            Assert.AreEqual(0, analysis.GetProperty("packageReferences").GetArrayLength());
            Assert.AreEqual("outside-workspace-or-unsafe", analysis.GetProperty("projectReferences")[0].GetProperty("resolutionStatus").GetString());
        }
        finally
        {
            Directory.Delete(junction);
        }
    }

    [TestMethod]
    public async Task Analyze_DetectsLibraryToLibraryDefaultCompileOverlap()
    {
        var target = _tempDirectory.CreateSubdirectory("LibraryOverlap");
        await WriteAsync(target, "App.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultItems>false</EnableDefaultItems></PropertyGroup><ItemGroup><ProjectReference Include="Parent\Parent.csproj" /></ItemGroup></Project>""");
        await WriteAsync(target, @"Parent\Parent.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><ProjectReference Include="Child\Child.csproj" /></ItemGroup></Project>""");
        await WriteAsync(target, @"Parent\Child\Child.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");
        await WriteAsync(target, @"Parent\Child\Model.cs", "public class Model { }");

        var graph = await MechanicalMigration.Engine.AnalyzeTargetProjectGraphAsync(target.FullName,
            Path.Combine(target.FullName, "App.csproj"), _evaluator, TestContext.CancellationToken);

        Assert.AreEqual("failed", graph.Status);
        Assert.IsTrue(graph.Issues.Any(issue => issue.Kind == "nested-project-default-item-collision"
            && issue.Reason.Contains("Parent/Parent.csproj", StringComparison.Ordinal)
            && issue.Reason.Contains("Parent/Child/Child.csproj", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Create_MigratesClassicClrLibraryWithoutSilentlyRetargetingIt()
    {
        var source = _tempDirectory.CreateSubdirectory("ClassicApp");
        var library = _tempDirectory.CreateSubdirectory("ClassicLibrary");
        await WriteAsync(source, "App.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup><ItemGroup><ProjectReference Include="..\ClassicLibrary\ClassicLibrary.csproj" /></ItemGroup></Project>""");
        await WriteAsync(library, "ClassicLibrary.csproj", """
            <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
              <PropertyGroup><OutputType>Library</OutputType><TargetFrameworkVersion>v4.8</TargetFrameworkVersion><AssemblyName>Original.Library</AssemblyName></PropertyGroup>
              <ItemGroup><Compile Include="Models\**\*.cs" Exclude="Models\Excluded.cs" /></ItemGroup>
              <Import Project="$(MSBuildToolsPath)\Microsoft.CSharp.targets" />
            </Project>
            """);
        await WriteAsync(library, @"Models\Model.cs", "public class Model { }");
        await WriteAsync(library, @"Models\Excluded.cs", "public class Excluded { }");
        var target = NewTarget("ClassicOutput");

        var (exit, output) = await CreateAsync(source, target);

        Assert.AreEqual(0, exit, output);
        var converted = XDocument.Load(Path.Combine(target.FullName, @".migration-projects\ClassicLibrary\ClassicLibrary.csproj"));
        Assert.AreEqual("net48", converted.Descendants("TargetFramework").Single().Value);
        Assert.AreEqual("Original.Library", converted.Descendants("AssemblyName").Single().Value);
        Assert.IsTrue(File.Exists(Path.Combine(target.FullName, @".migration-projects\ClassicLibrary\Models\Model.cs")));
        Assert.IsFalse(File.Exists(Path.Combine(target.FullName, @".migration-projects\ClassicLibrary\Models\Excluded.cs")));
        using var report = await ReadReportAsync(target);
        StringAssert.Contains(report.RootElement.GetProperty("todos").ToString(), "framework compatibility");
    }

    [TestMethod]
    [DataRow("default", true)]
    [DataRow("disabled", false)]
    [DataRow("excluded", false)]
    public async Task Create_DoesNotActivateExcludedOrDisabledDefaultLibraryResources(string mode, bool expectedOwner)
    {
        var source = _tempDirectory.CreateSubdirectory("ResourceApp");
        var library = _tempDirectory.CreateSubdirectory("ResourceLibrary");
        await WriteAsync(source, "App.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup><ItemGroup><ProjectReference Include="..\ResourceLibrary\ResourceLibrary.csproj" /></ItemGroup></Project>""");
        var setting = mode switch
        {
            "disabled" => "<EnableDefaultEmbeddedResourceItems>false</EnableDefaultEmbeddedResourceItems>",
            "excluded" => "<DefaultItemExcludes>$(DefaultItemExcludes);Data.resx</DefaultItemExcludes>",
            _ => string.Empty
        };
        await WriteAsync(library, "ResourceLibrary.csproj", $"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework>{setting}</PropertyGroup></Project>""");
        await WriteAsync(library, "Data.resx", "<root />");
        var target = NewTarget("ResourceOutput");

        var (exit, output) = await CreateAsync(source, target);

        Assert.AreEqual(0, exit, output);
        var project = new FileInfo(Path.Combine(target.FullName, @".migration-projects\ResourceLibrary\ResourceLibrary.csproj"));
        var evaluation = await _evaluator.EvaluateAsync(project, TestContext.CancellationToken);
        Assert.IsTrue(evaluation.Succeeded, evaluation.Error);
        Assert.AreEqual(expectedOwner, evaluation.Items.Any(item => item.Kind == "EmbeddedResource"));
        Assert.IsTrue(File.Exists(Path.Combine(project.DirectoryName!, "Data.resx")));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Create_DoesNotActivateForeignNamespaceReferenceDeclarations(bool foreignItem)
    {
        var source = _tempDirectory.CreateSubdirectory("ForeignApp");
        var library = _tempDirectory.CreateSubdirectory("ForeignLibrary");
        var declaration = foreignItem
            ? """<custom:ProjectReference Include="..\ForeignLibrary\Lib.csproj" />"""
            : """<ProjectReference Include="..\ForeignLibrary\Lib.csproj"><custom:AdditionalProperties>Flavor=unexpected</custom:AdditionalProperties></ProjectReference>""";
        await WriteAsync(source, "App.csproj", $"""<Project Sdk="Microsoft.NET.Sdk" xmlns:custom="urn:not-msbuild"><PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup><ItemGroup>{declaration}</ItemGroup></Project>""");
        await WriteAsync(library, "Lib.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");
        var target = NewTarget("ForeignOutput");

        var (exit, output) = await CreateAsync(source, target);

        Assert.AreEqual(0, exit, output);
        Assert.IsFalse(XDocument.Load(Path.Combine(target.FullName, "AppApp.csproj")).Descendants("ProjectReference").Any());
        using var report = await ReadReportAsync(target);
        StringAssert.Contains(report.RootElement.GetProperty("todos").ToString(), "no target reference was enabled");
    }

    [TestMethod]
    public async Task Create_MigratesLiteralSharedFilesWithoutLeakingProjectOwnership()
    {
        var workspace = _tempDirectory.CreateSubdirectory("SharedWorkspace");
        workspace.CreateSubdirectory(".git");
        var source = workspace.CreateSubdirectory("App");
        var library = workspace.CreateSubdirectory("Lib");
        var shared = workspace.CreateSubdirectory("Common");
        await WriteAsync(source, "App.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="..\Lib\Lib.csproj" />
                <Compile Include="..\Common\Model.cs"><Link>Models\Model.cs</Link></Compile>
                <Page Include="..\Common\View.xaml"><Link>Views\View.xaml</Link><Generator>MSBuild:Compile</Generator></Page>
                <Content Include="..\Common\One\data.json"><Link>Data\first.json</Link><CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory></Content>
                <Content Include="..\Common\Two\data.json" Link="Data\second.json" />
                <PRIResource Include="..\Common\Strings\en-US\Resources.resw"><Link>Strings\en-US\Resources.resw</Link></PRIResource>
                <None Include="..\Common\readme.txt"><TargetPath>Docs\readme.txt</TargetPath></None>
                <EmbeddedResource Include="..\Common\payload.xml"><LogicalName>Original.Payload</LogicalName></EmbeddedResource>
              </ItemGroup>
            </Project>
            """);
        await WriteAsync(library, "Lib.csproj", """
            <Project>
              <PropertyGroup><TargetPlatformIdentifier>UAP</TargetPlatformIdentifier><OutputType>Library</OutputType></PropertyGroup>
              <ItemGroup>
                <Compile Include="..\Common\Model.cs" />
                <PRIResource Include="..\Common\Strings\en-US\Resources.resw"><Link>Strings\en-US\Resources.resw</Link></PRIResource>
              </ItemGroup>
            </Project>
            """);
        const string model = """namespace Shared; public class Model { public const string Hint = "MainWindow"; }""";
        await WriteAsync(shared, "Model.cs", model);
        await WriteAsync(shared, "View.xaml", """<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" />""");
        await WriteAsync(shared, @"One\data.json", """{"source":1}""");
        await WriteAsync(shared, @"Two\data.json", """{"source":2}""");
        await WriteAsync(shared, @"Strings\en-US\Resources.resw", "<root />");
        await WriteAsync(shared, "readme.txt", "original");
        await WriteAsync(shared, "payload.xml", "<original />");
        var target = NewTarget("SharedOutput");

        var (exit, output) = await CreateAsync(source, target);

        Assert.AreEqual(0, exit, output);
        Assert.AreEqual(model, await ReadAsync(shared, "Model.cs"));
        Assert.AreEqual("""{"source":1}""", await ReadAsync(target, @".migration-files\Common\One\data.json"));
        Assert.AreEqual("""{"source":2}""", await ReadAsync(target, @".migration-files\Common\Two\data.json"));
        var entryProject = new FileInfo(Path.Combine(target.FullName, "AppApp.csproj"));
        var libraryProject = new FileInfo(Path.Combine(target.FullName, @".migration-projects\Lib\Lib.csproj"));
        var entry = await _evaluator.EvaluateAsync(entryProject, TestContext.CancellationToken);
        var converted = await _evaluator.EvaluateAsync(libraryProject, TestContext.CancellationToken);
        Assert.IsTrue(entry.Succeeded, entry.Error);
        Assert.IsTrue(converted.Succeeded, converted.Error);
        var entryModel = entry.Items.Single(item => item.Kind == "Compile" && item.FullPath.EndsWith("Model.cs", StringComparison.Ordinal));
        var libraryModel = converted.Items.Single(item => item.Kind == "Compile");
        Assert.AreNotEqual(entryModel.FullPath, libraryModel.FullPath);
        StringAssert.StartsWith(libraryModel.FullPath, libraryProject.DirectoryName!);
        Assert.AreEqual(model, await File.ReadAllTextAsync(libraryModel.FullPath, TestContext.CancellationToken));
        Assert.HasCount(1, entry.Items.Where(item => item.Kind == "Page" && item.FullPath.EndsWith("View.xaml", StringComparison.Ordinal)).ToList());
        var content = entry.Items.Single(item => item.Kind == "Content" && item.FullPath.EndsWith(@"One\data.json", StringComparison.Ordinal));
        Assert.AreEqual(@"Data\first.json", content.Metadata["Link"]);
        Assert.AreEqual("PreserveNewest", content.Metadata["CopyToOutputDirectory"]);
        using var report = await ReadReportAsync(target);
        var projectItems = report.RootElement.GetProperty("mechanicalVerification").GetProperty("projectItems");
        Assert.AreEqual(3, projectItems.GetProperty("migratedItems").GetInt32());
        Assert.AreEqual(0, projectItems.GetProperty("unresolvedItems").GetArrayLength());
        var projects = report.RootElement.GetProperty("dependencyAnalysis").GetProperty("projects").EnumerateArray().ToList();
        Assert.AreEqual(7, projects.Single(project => project.GetProperty("migrationStatus").GetString() == "entry-project")
            .GetProperty("sharedFileItems").GetArrayLength());
        Assert.AreEqual(2, projects.Single(project => project.GetProperty("migrationStatus").GetString() == "mechanically-migrated")
            .GetProperty("sharedFileItems").GetArrayLength());
        Assert.AreEqual("passed", report.RootElement.GetProperty("mechanicalVerification").GetProperty("targetProjectGraph").GetProperty("status").GetString());
    }

    [TestMethod]
    public async Task Create_PreservesSharedFileConditionsChooseAndConditionalMetadata()
    {
        var workspace = _tempDirectory.CreateSubdirectory("ConditionalShared");
        var source = workspace.CreateSubdirectory("App");
        await WriteAsync(source, "App.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup>
              <ItemGroup Condition="'$(Configuration)' == 'Release'">
                <Compile Include="..\Common\ReleaseOnly.cs" />
              </ItemGroup>
              <Choose>
                <When Condition="'$(Configuration)' == 'Release'">
                  <ItemGroup><Content Include="..\Common\release.txt"><Link>Data\active.txt</Link><CopyToOutputDirectory Condition="'$(Configuration)' == 'Release'">Always</CopyToOutputDirectory></Content></ItemGroup>
                </When>
                <Otherwise>
                  <ItemGroup><Content Include="..\Common\debug.txt"><Link>Data\active.txt</Link></Content></ItemGroup>
                </Otherwise>
              </Choose>
            </Project>
            """);
        await WriteAsync(workspace, @"Common\ReleaseOnly.cs", "public class ReleaseOnly { }");
        await WriteAsync(workspace, @"Common\release.txt", "release");
        await WriteAsync(workspace, @"Common\debug.txt", "debug");
        var target = NewTarget("ConditionalSharedOutput");

        var (exit, output) = await CreateAsync(source, target, "--source-workspace", workspace.FullName);

        Assert.AreEqual(0, exit, output);
        var project = new FileInfo(Path.Combine(target.FullName, "AppApp.csproj"));
        var debug = await _evaluator.EvaluateAsync(project, TestContext.CancellationToken);
        var release = await _evaluator.EvaluateAsync(project,
            new Dictionary<string, string> { ["Configuration"] = "Release" }, TestContext.CancellationToken);
        Assert.IsTrue(debug.Succeeded, debug.Error);
        Assert.IsTrue(release.Succeeded, release.Error);
        Assert.IsFalse(debug.Items.Any(item => item.Kind == "Compile" && item.FullPath.EndsWith("ReleaseOnly.cs", StringComparison.Ordinal)),
            "SDK defaults must not activate a conditionally excluded shared input.");
        Assert.HasCount(1, release.Items.Where(item => item.Kind == "Compile" && item.FullPath.EndsWith("ReleaseOnly.cs", StringComparison.Ordinal)).ToList());
        StringAssert.EndsWith(debug.Items.Single(item => item.Kind == "Content").FullPath, "debug.txt");
        var releaseContent = release.Items.Single(item => item.Kind == "Content");
        StringAssert.EndsWith(releaseContent.FullPath, "release.txt");
        Assert.AreEqual("Always", releaseContent.Metadata["CopyToOutputDirectory"]);
        using var report = await ReadReportAsync(target);
        Assert.AreEqual(2, report.RootElement.GetProperty("mechanicalVerification").GetProperty("projectItems").GetProperty("migratedItems").GetInt32());

        File.Delete(Path.Combine(target.FullName, @".migration-files\Common\ReleaseOnly.cs"));
        var (verifyExit, verifyOutput) = await VerifyAsync(target);
        Assert.AreEqual(1, verifyExit, verifyOutput);
        using var verified = await ReadReportAsync(target);
        Assert.AreEqual("incomplete", verified.RootElement.GetProperty("mechanicalVerification").GetProperty("targetProjectGraph").GetProperty("status").GetString());
    }

    [TestMethod]
    public async Task Create_LeavesUnsafeDynamicAndPathDependentSharedFilesAsReview()
    {
        var workspace = _tempDirectory.CreateSubdirectory("UnsafeShared");
        var source = workspace.CreateSubdirectory("App");
        await WriteAsync(source, "App.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup>
              <ItemGroup>
                <Content Include="..\..\Outside\data.txt"><Link>Data\outside.txt</Link></Content>
                <Compile Include="..\Common\$(Flavor).cs" />
                <Content Include="..\Common\*.txt"><Link>Data\wildcard.txt</Link></Content>
                <Content Include="..\Common\one.txt"><Link>..\escape.txt</Link></Content>
                <Content Include="..\Common\two.txt" Condition="Exists('..\Common\two.txt')"><Link>Data\two.txt</Link></Content>
                <Content Include="..\Common\one.txt."><Link>Data\alias.txt</Link></Content>
                <Content Include="..\Common\%6fne.txt"><Link>Data\escaped.txt</Link></Content>
                <Content Include="..\Common\missing.txt"><Link>Data\missing.txt</Link></Content>
                <PRIResource Include="..\Common\Resources.resw"><Link Condition="'$(Configuration)' == 'Release'">Strings\Resources.resw</Link></PRIResource>
              </ItemGroup>
            </Project>
            """);
        await WriteAsync(_tempDirectory, @"Outside\data.txt", "outside marker");
        await WriteAsync(workspace, @"Common\one.txt", "one");
        await WriteAsync(workspace, @"Common\two.txt", "two");
        await WriteAsync(workspace, @"Common\Resources.resw", "<root />");
        var target = NewTarget("UnsafeSharedOutput");

        var (exit, output) = await CreateAsync(source, target, "--source-workspace", workspace.FullName);

        Assert.AreEqual(0, exit, output);
        Assert.IsFalse(Directory.Exists(Path.Combine(target.FullName, ".migration-files")));
        var project = XDocument.Parse(await ReadAsync(target, "AppApp.csproj"));
        Assert.IsFalse(project.Descendants().Attributes("Include").Any(attribute => attribute.Value.Contains("Common", StringComparison.Ordinal)));
        using var report = await ReadReportAsync(target);
        Assert.AreEqual(0, report.RootElement.GetProperty("dependencyAnalysis").GetProperty("projects")[0].GetProperty("sharedFileItems").GetArrayLength());
        StringAssert.Contains(report.RootElement.GetProperty("todos").ToString(), "path-dependent conditions");
    }

    [TestMethod]
    public async Task Create_DoesNotReplaceFilesWithConflictingSharedLogicalPaths()
    {
        var workspace = _tempDirectory.CreateSubdirectory("ConflictingShared");
        var source = workspace.CreateSubdirectory("App");
        await WriteAsync(source, "App.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup>
              <ItemGroup>
                <Content Include="Data\existing.json" />
                <Content Include="..\Common\replacement.json"><Link>Data\.\existing.json</Link></Content>
                <Content Include="..\Common\first.json"><Link>Data\duplicate.json</Link></Content>
                <Content Include="..\Common\second.json"><Link>Data\duplicate.json</Link></Content>
              </ItemGroup>
            </Project>
            """);
        await WriteAsync(source, @"Data\existing.json", """{"original":true}""");
        foreach (var name in new[] { "replacement", "first", "second" })
            await WriteAsync(workspace, $@"Common\{name}.json", """{"replacement":true}""");
        var target = NewTarget("ConflictingSharedOutput");

        var (exit, output) = await CreateAsync(source, target, "--source-workspace", workspace.FullName);

        Assert.AreEqual(0, exit, output);
        Assert.AreEqual("""{"original":true}""", await ReadAsync(target, @"Data\existing.json"));
        Assert.IsFalse(Directory.Exists(Path.Combine(target.FullName, ".migration-files")));
        using var report = await ReadReportAsync(target);
        StringAssert.Contains(report.RootElement.GetProperty("todos").ToString(), "conflicts with another declaration");
    }

    [TestMethod]
    [DataRow("remove")]
    [DataRow("update")]
    [DataRow("import")]
    [DataRow("inherited")]
    public async Task Create_DoesNotGuessSharedItemOperationsOrInheritedBuildControls(string mode)
    {
        var workspace = _tempDirectory.CreateSubdirectory("ControlledShared");
        var source = workspace.CreateSubdirectory("App");
        var control = mode switch
        {
            "remove" => """<ItemGroup><Compile Remove="..\Common\**\*.cs" /></ItemGroup>""",
            "update" => """<ItemGroup><Compile Update="..\Common\Model.cs"><Visible>false</Visible></Compile></ItemGroup>""",
            "import" => """<Import Project="custom.props" />""",
            _ => ""
        };
        await WriteAsync(source, "App.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup>
              <ItemGroup><Compile Include="..\Common\Model.cs" /></ItemGroup>
              {control}
            </Project>
            """);
        await WriteAsync(workspace, @"Common\Model.cs", "public class Model { }");
        if (mode == "inherited")
            await WriteAsync(workspace, "Directory.Build.props", "<Project />");
        var target = NewTarget("ControlledSharedOutput");

        var (exit, output) = await CreateAsync(source, target, "--source-workspace", workspace.FullName);

        Assert.AreEqual(0, exit, output);
        Assert.IsFalse(Directory.Exists(Path.Combine(target.FullName, ".migration-files")));
        using var report = await ReadReportAsync(target);
        StringAssert.Contains(report.RootElement.GetProperty("todos").ToString(), "shared");
    }

    [TestMethod]
    public async Task Create_RejectsReservedSharedDirectoryBeforeScaffolding()
    {
        var source = _tempDirectory.CreateSubdirectory("ReservedShared");
        await WriteAsync(source, "App.csproj", ClassicUwpCsproj);
        await WriteAsync(source, @".migration-files\original.txt", "do not replace");
        var target = NewTarget("ReservedSharedOutput");

        var (exit, output) = await CreateAsync(source, target);

        Assert.AreEqual(1, exit, output);
        Assert.IsEmpty(FakeDotNet.ArgumentListInvocations);
        Assert.IsFalse(Directory.Exists(target.FullName));
        Assert.AreEqual("do not replace", await ReadAsync(source, @".migration-files\original.txt"));
    }

    [TestMethod]
    public async Task Create_DoesNotFollowSharedFileReparsePoints()
    {
        var workspace = _tempDirectory.CreateSubdirectory("ReparseShared");
        var source = workspace.CreateSubdirectory("App");
        var shared = workspace.CreateSubdirectory("Common");
        var outside = _tempDirectory.CreateSubdirectory("OutsideShared");
        await WriteAsync(outside, "data.txt", "outside marker");
        var link = Path.Combine(shared.FullName, "linked.txt");
        try { File.CreateSymbolicLink(link, Path.Combine(outside.FullName, "data.txt")); }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            Assert.Inconclusive($"Symbolic-link creation is unavailable: {exception.Message}");
        }
        await WriteAsync(source, "App.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup>
              <ItemGroup><Content Include="..\Common\linked.txt"><Link>Data\linked.txt</Link></Content></ItemGroup>
            </Project>
            """);
        var target = NewTarget("ReparseSharedOutput");

        var (exit, output) = await CreateAsync(source, target, "--source-workspace", workspace.FullName);

        Assert.AreEqual(0, exit, output);
        Assert.IsFalse(Directory.Exists(Path.Combine(target.FullName, ".migration-files")));
        Assert.AreEqual("outside marker", await ReadAsync(outside, "data.txt"));
    }

    [TestMethod]
    [DataRow("public class App { }")]
    [DataRow("public class MainWindow { }")]
    [DataRow("public class Helper { object Create() => new MainWindow(); }")]
    public async Task Create_DoesNotActivateSharedStartupOrWindowIdentities(string code)
    {
        var workspace = _tempDirectory.CreateSubdirectory("SharedStartup");
        var source = workspace.CreateSubdirectory("App");
        await WriteAsync(source, "App.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup>
              <ItemGroup><Compile Include="..\Common\Helper.cs" /></ItemGroup>
            </Project>
            """);
        await WriteAsync(workspace, @"Common\Helper.cs", code);
        var target = NewTarget("SharedStartupOutput");

        var (exit, output) = await CreateAsync(source, target, "--source-workspace", workspace.FullName);

        Assert.AreEqual(0, exit, output);
        Assert.IsFalse(Directory.Exists(Path.Combine(target.FullName, ".migration-files")));
        using var report = await ReadReportAsync(target);
        StringAssert.Contains(report.RootElement.GetProperty("todos").ToString(), "startup/window identities");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Create_DoesNotActivateForeignNamespaceSharedDeclarations(bool foreignAncestor)
    {
        var workspace = _tempDirectory.CreateSubdirectory("ForeignShared");
        var source = workspace.CreateSubdirectory("App");
        var declaration = foreignAncestor
            ? """<foreign:Choose><When Condition="true"><ItemGroup><Compile Include="..\Common\Model.cs" /></ItemGroup></When></foreign:Choose>"""
            : """<ItemGroup><Compile Include="..\Common\Model.cs" foreign:Link="Models\Model.cs" /></ItemGroup>""";
        await WriteAsync(source, "App.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk" xmlns:foreign="urn:not-msbuild">
              <PropertyGroup><TargetFramework>uap10.0</TargetFramework></PropertyGroup>
              {declaration}
            </Project>
            """);
        await WriteAsync(workspace, @"Common\Model.cs", "public class Model { }");
        var target = NewTarget("ForeignSharedOutput");

        var (exit, output) = await CreateAsync(source, target, "--source-workspace", workspace.FullName);

        Assert.AreEqual(0, exit, output);
        Assert.IsFalse(Directory.Exists(Path.Combine(target.FullName, ".migration-files")));
        using var report = await ReadReportAsync(target);
        Assert.AreEqual(0, report.RootElement.GetProperty("dependencyAnalysis").GetProperty("projects")[0]
            .GetProperty("sharedFileItems").GetArrayLength());
        StringAssert.Contains(report.RootElement.GetProperty("todos").ToString(), "Review shared Compile input");
    }
}
