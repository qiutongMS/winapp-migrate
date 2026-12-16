// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Xml.Linq;

namespace UwpMigration.Mechanical.Tests;

public partial class MigrateCommandTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task XamlBuildContract_RoutineGeneratorsNeedNoAdditionalReview(bool metadataAttribute)
    {
        var source = await CreateXamlBuildContractSourceAsync(metadataAttribute);
        var (target, exit, output) = await MigrateAsync(source, "routine-xaml-output", "XamlContractApp");

        Assert.AreEqual(0, exit, output);
        Assert.AreEqual(await ReadAsync(source, "MainPage.xaml"), await ReadAsync(target, "MainPage.xaml"));
        StringAssert.Contains(await ReadAsync(target, "MainPage.xaml.cs"), "Microsoft.UI.Xaml.Controls");
        Assert.AreEqual(
            await ReadAsync(source, "App.xaml"),
            await ReadAsync(target, ".uwp-source", "App.xaml.reference"));
        Assert.AreEqual(
            await ReadAsync(source, "XamlContract.csproj"),
            await ReadAsync(target, ".uwp-source", "XamlContract.csproj.reference"));
        using var report = await ReadReportAsync(target);
        var todos = report.RootElement.GetProperty("todos").EnumerateArray().ToArray();
        Assert.IsFalse(todos.Any(todo => todo.GetProperty("id").GetString() == "UWMIG018"));
        Assert.IsTrue(todos.Any(todo => todo.GetProperty("id").GetString() == "UWMIG004"));
    }

    [TestMethod]
    [DataRow("preview", false)]
    [DataRow("$(CompilerLanguage)", true)]
    public async Task XamlBuildContract_SourceLanguageRequirementsNeedExplicitReview(string version, bool conditional)
    {
        var source = await CreateXamlBuildContractSourceAsync();
        var document = XDocument.Load(Path.Combine(source.FullName, "XamlContract.csproj"));
        var ns = document.Root!.Name.Namespace;
        var group = new XElement(ns + "PropertyGroup", new XElement(ns + "LangVersion", version));
        if (conditional)
            group.SetAttributeValue("Condition", "'$(Configuration)' == 'Debug'");
        document.Root.Add(group);
        var original = document.ToString();
        await WriteAsync(source, "XamlContract.csproj", original);

        var (target, exit, output) = await MigrateAsync(source, "language-contract-output", "XamlContractApp");

        Assert.AreEqual(0, exit, output);
        using var report = await ReadReportAsync(target);
        var todo = report.RootElement.GetProperty("todos").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == "UWMIG018");
        var location = todo.GetProperty("locations").EnumerateArray().Single();
        var path = location.GetProperty("path").GetString()!.Replace('/', Path.DirectorySeparatorChar);
        var evidence = await ReadAsync(target, path);
        Assert.AreEqual(original, evidence);
        Assert.AreEqual(original, await ReadAsync(source, "XamlContract.csproj"));
        StringAssert.Contains(evidence.Split('\n')[location.GetProperty("line").GetInt32() - 1], $"<LangVersion>{version}</LangVersion>");
        var fact = todo.GetProperty("guidance").GetProperty("facts").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == "source-language-version");
        StringAssert.Contains(fact.GetProperty("summary").GetString()!, $"LangVersion='{version}' (conditional/Choose={conditional})");
        var factLocation = fact.GetProperty("locations")[0];
        Assert.AreEqual(location.GetProperty("path").GetString(), factLocation.GetProperty("path").GetString());
        Assert.AreEqual(location.GetProperty("line").GetInt32(), factLocation.GetProperty("line").GetInt32());
        var targetDocument = XDocument.Parse(await ReadAsync(target, "XamlContractApp.csproj"));
        Assert.IsFalse(targetDocument.Descendants().Any(element => element.Name.LocalName == "LangVersion"));
    }

    [TestMethod]
    [DataRow("Page", "CustomXamlGenerator")]
    [DataRow("Compile", "MSBuild:Compile")]
    [DataRow("None", "MSBuild:Compile")]
    public async Task XamlBuildContract_CustomOrNonXamlGeneratorsStillNeedReview(string kind, string generator)
    {
        var source = await CreateXamlBuildContractSourceAsync();
        var document = XDocument.Load(Path.Combine(source.FullName, "XamlContract.csproj"));
        var ns = document.Root!.Name.Namespace;
        var item = document.Descendants(ns + kind).SingleOrDefault();
        if (item is null)
        {
            item = new XElement(ns + kind, new XAttribute("Include", @"Assets\message.txt"));
            document.Root.Element(ns + "ItemGroup")!.Add(item);
            await WriteAsync(source, @"Assets\message.txt", "copy contract");
        }
        item.SetElementValue(ns + "Generator", generator);
        await WriteAsync(source, "XamlContract.csproj", document.ToString());
        var (target, exit, output) = await MigrateAsync(source, "custom-generator-output", "XamlContractApp");

        Assert.AreEqual(0, exit, output);
        using var report = await ReadReportAsync(target);
        var todo = report.RootElement.GetProperty("todos").EnumerateArray()
            .Single(todo => todo.GetProperty("id").GetString() == "UWMIG018");
        var location = todo.GetProperty("locations").EnumerateArray().Single();
        var declaration = (await ReadAsync(source, "XamlContract.csproj")).Split('\n')
            [location.GetProperty("line").GetInt32() - 1];
        StringAssert.Contains(declaration, $"<{kind} ");
    }

    [TestMethod]
    [DataRow("Page")]
    [DataRow("None")]
    public async Task XamlBuildContract_CopyMetadataStillNeedsReview(string kind)
    {
        var source = await CreateXamlBuildContractSourceAsync();
        var document = XDocument.Load(Path.Combine(source.FullName, "XamlContract.csproj"));
        var ns = document.Root!.Name.Namespace;
        var item = document.Descendants(ns + kind).SingleOrDefault();
        if (item is null)
        {
            item = new XElement(ns + kind, new XAttribute("Include", @"Assets\message.txt"));
            document.Root.Element(ns + "ItemGroup")!.Add(item);
            await WriteAsync(source, @"Assets\message.txt", "copy contract");
        }
        item.Add(new XElement(ns + "CopyToOutputDirectory", "PreserveNewest"));
        await WriteAsync(source, "XamlContract.csproj", document.ToString());
        var (target, exit, output) = await MigrateAsync(source, "copy-contract-output", "XamlContractApp");

        Assert.AreEqual(0, exit, output);
        using var report = await ReadReportAsync(target);
        var todo = report.RootElement.GetProperty("todos").EnumerateArray()
            .Single(todo => todo.GetProperty("id").GetString() == "UWMIG018");
        Assert.AreEqual("required", todo.GetProperty("priority").GetString());
        var location = todo.GetProperty("locations").EnumerateArray().Single();
        var declaration = (await ReadAsync(source, "XamlContract.csproj")).Split('\n')
            [location.GetProperty("line").GetInt32() - 1];
        StringAssert.Contains(declaration, $"<{kind} ");
    }

    [TestMethod]
    [DataRow("item-condition")]
    [DataRow("metadata-condition")]
    [DataRow("missing-source")]
    [DataRow("choose")]
    [DataRow("startup-page")]
    [DataRow("alternate-application")]
    public async Task XamlBuildContract_UnprovenDeclarationsStillNeedReview(string uncertainty)
    {
        var source = await CreateXamlBuildContractSourceAsync();
        var document = XDocument.Load(Path.Combine(source.FullName, "XamlContract.csproj"));
        var ns = document.Root!.Name.Namespace;
        var page = document.Descendants(ns + "Page").Single();
        var reviewedItem = page;
        switch (uncertainty)
        {
            case "item-condition":
                page.SetAttributeValue("Condition", "'true' == 'true'");
                break;
            case "metadata-condition":
                page.Element(ns + "Generator")!.SetAttributeValue("Condition", "'true' == 'true'");
                break;
            case "missing-source":
                page.SetAttributeValue("Include", "Missing.xaml");
                break;
            case "choose":
                page.Remove();
                document.Root.Add(new XElement(ns + "Choose",
                    new XElement(ns + "When", new XAttribute("Condition", "'true' == 'true'"),
                        new XElement(ns + "ItemGroup", page))));
                break;
            case "startup-page":
                page.SetAttributeValue("Include", "MainWindow.xaml");
                await WriteAsync(source, "MainWindow.xaml", await ReadAsync(source, "MainPage.xaml"));
                break;
            case "alternate-application":
                reviewedItem = document.Descendants(ns + "ApplicationDefinition").Single();
                reviewedItem.SetAttributeValue("Include", "CustomApp.xaml");
                await WriteAsync(source, "CustomApp.xaml", await ReadAsync(source, "App.xaml"));
                break;
            default:
                Assert.Fail($"Unexpected uncertainty: {uncertainty}");
                break;
        }
        await WriteAsync(source, "XamlContract.csproj", document.ToString());
        var (target, exit, output) = await MigrateAsync(source, "uncertain-xaml-output", "XamlContractApp");

        Assert.AreEqual(0, exit, output);
        using var report = await ReadReportAsync(target);
        var todo = report.RootElement.GetProperty("todos").EnumerateArray()
            .Single(todo => todo.GetProperty("id").GetString() == "UWMIG018");
        var projectLines = (await ReadAsync(source, "XamlContract.csproj")).Split('\n');
        Assert.IsTrue(todo.GetProperty("locations").EnumerateArray().Any(location =>
            location.TryGetProperty("line", out var line)
            && projectLines[line.GetInt32() - 1].Contains($"<{reviewedItem.Name.LocalName} ", StringComparison.Ordinal)
            && projectLines[line.GetInt32() - 1].Contains(
                $"Include=\"{reviewedItem.Attribute("Include")!.Value}\"", StringComparison.Ordinal)));
    }

    private async Task<DirectoryInfo> CreateXamlBuildContractSourceAsync(bool metadataAttribute = false)
    {
        var source = await CreateUwpSourceAsync("XamlContract");
        var document = XDocument.Parse(ClassicUwpCsproj);
        var ns = document.Root!.Name.Namespace;
        var page = document.Descendants(ns + "Page").Single();
        page.SetAttributeValue("Include", "MainPage.xaml");
        page.Attribute("Exclude")!.Remove();
        foreach (var item in document.Descendants().Where(element =>
            element.Name.LocalName is "Page" or "ApplicationDefinition"))
        {
            if (metadataAttribute)
                item.SetAttributeValue("Generator", "MSBuild:Compile");
            else
                item.Add(new XElement(ns + "Generator", "MSBuild:Compile"));
            item.Add(new XElement(ns + "SubType", "Designer"));
        }
        await WriteAsync(source, "XamlContract.csproj", document.ToString());
        await WriteAsync(source, "App.xaml", """
            <Application xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                         x:Class="XamlContractApp.App" />
            """);
        await WriteAsync(source, "App.xaml.cs", """
            namespace XamlContractApp;
            public sealed partial class App : Windows.UI.Xaml.Application { }
            """);
        await WriteAsync(source, "MainPage.xaml", """
            <Page xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                  xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                  x:Class="XamlContractApp.MainPage"><TextBlock Text="Ready" /></Page>
            """);
        await WriteAsync(source, "MainPage.xaml.cs", """
            using Windows.UI.Xaml.Controls;
            namespace XamlContractApp;
            public sealed partial class MainPage : Page { }
            """);
        return source;
    }
}
