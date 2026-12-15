// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Xml.Linq;

namespace UwpMigration.Mechanical.Tests;

public partial class MigrateCommandTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Migrate_TargetProfileCitesConflictingSourceDeclarationsWithoutSelectingMinimum(bool hasProject)
    {
        var source = _tempDirectory.CreateSubdirectory("SourceProfile");
        if (hasProject)
            await WriteAsync(source, "SourceProfile.csproj", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>uap10.0</TargetFramework>
                    <TargetPlatformVersion>10.0.22621.0</TargetPlatformVersion>
                    <TargetPlatformMinVersion>10.0.22621.0</TargetPlatformMinVersion>
                  </PropertyGroup>
                </Project>
                """);
        await WriteAsync(source, "Package.appxmanifest", """
            <Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10">
              <Dependencies>
                <TargetDeviceFamily Name="Windows.Universal" MinVersion="10.0.10240.0" MaxVersionTested="10.0.22621.0" />
              </Dependencies>
              <Applications><Application Id="App" /></Applications>
            </Package>
            """);
        var target = NewTarget("source-profile-output");
        ArrangeTemplateCreation(target, "TargetProfile", template =>
        {
            var path = Path.Combine(template.FullName, "TargetProfile.csproj");
            var document = XDocument.Load(path);
            document.Root!.Elements().First(element => element.Name.LocalName == "PropertyGroup")
                .SetElementValue("TargetPlatformMinVersion", "10.0.17763.0");
            document.Save(path);
        });

        var (exit, output) = await InvokeAsync(source, target);

        Assert.AreEqual(0, exit, output);
        using var report = await ReadReportAsync(target);
        var guidance = report.RootElement.GetProperty("todos").EnumerateArray()
            .Single(todo => todo.GetProperty("id").GetString() == "UWMIG020").GetProperty("guidance");
        var facts = guidance.GetProperty("facts").EnumerateArray().ToArray();
        StringAssert.Contains(facts.Single(fact => fact.GetProperty("id").GetString() == "selected-target-profile")
            .GetProperty("summary").GetString()!, "TargetPlatformMinVersion=10.0.17763.0");
        var sourceFacts = facts.Where(fact => fact.GetProperty("id").GetString()!
            .StartsWith("source-support-constraints:", StringComparison.Ordinal)).ToArray();
        Assert.HasCount(hasProject ? 2 : 1, sourceFacts);
        var summaries = string.Join(" ", sourceFacts.Select(fact => fact.GetProperty("summary").GetString()));
        StringAssert.Contains(summaries, "MinVersion='10.0.10240.0'");
        StringAssert.Contains(summaries, "MaxVersionTested='10.0.22621.0'");
        if (hasProject)
            StringAssert.Contains(summaries, "TargetPlatformMinVersion='10.0.22621.0'");
        else
            Assert.DoesNotContain("SourceProfile.csproj", summaries);
        foreach (var fact in sourceFacts)
        {
            Assert.AreEqual("provisional-detection", fact.GetProperty("authority").GetString());
            foreach (var location in fact.GetProperty("locations").EnumerateArray())
            {
                var path = location.GetProperty("path").GetString()!.Replace('/', Path.DirectorySeparatorChar);
                var text = await ReadAsync(target, path);
                var original = fact.GetProperty("summary").GetString()!.Contains("SourceProfile.csproj", StringComparison.Ordinal)
                    ? "SourceProfile.csproj" : "Package.appxmanifest";
                Assert.AreEqual(await ReadAsync(source, original), text);
                StringAssert.Contains(text.Split('\n')[location.GetProperty("line").GetInt32() - 1], "<Target");
            }
        }
        var targetDocument = XDocument.Parse(await ReadAsync(target, "TargetProfile.csproj"));
        Assert.AreEqual("10.0.17763.0", targetDocument.Descendants()
            .Single(element => element.Name.LocalName == "TargetPlatformMinVersion").Value);
    }

    [TestMethod]
    public async Task Migrate_TargetProfileKeepsConditionalAndExpressionConstraintsUnevaluated()
    {
        var source = await CreateUwpSourceAsync("ConditionalProfile");
        await WriteAsync(source, "ConditionalProfile.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>uap10.0</TargetFramework>
                <TargetPlatformMinVersion>10.0.22621.0</TargetPlatformMinVersion>
              </PropertyGroup>
              <Choose>
                <When Condition="'$(Configuration)' == 'Release'">
                  <PropertyGroup><TargetPlatformMinVersion>$(ProductMinimum)</TargetPlatformMinVersion></PropertyGroup>
                </When>
                <Otherwise>
                  <PropertyGroup><TargetPlatformMinVersion>10.0.10240.0</TargetPlatformMinVersion></PropertyGroup>
                </Otherwise>
              </Choose>
              <ItemGroup>
                <PackageReference Include="Vendor.Package" Version="1.0">
                  <TargetPlatformMinVersion>metadata-only-version</TargetPlatformMinVersion>
                </PackageReference>
              </ItemGroup>
            </Project>
            """);

        var (target, exit, output) = await MigrateAsync(source, "conditional-profile-output", "ConditionalProfile");

        Assert.AreEqual(0, exit, output);
        using var report = await ReadReportAsync(target);
        var fact = report.RootElement.GetProperty("todos").EnumerateArray()
            .Single(todo => todo.GetProperty("id").GetString() == "UWMIG020").GetProperty("guidance")
            .GetProperty("facts").EnumerateArray().Single(item => item.GetProperty("id").GetString()!
                .StartsWith("source-support-constraints:", StringComparison.Ordinal)
                && item.GetProperty("summary").GetString()!.Contains("ConditionalProfile.csproj", StringComparison.Ordinal));
        var summary = fact.GetProperty("summary").GetString()!;
        StringAssert.Contains(summary, "TargetPlatformMinVersion='10.0.22621.0' (conditional/Choose=False)");
        StringAssert.Contains(summary, "TargetPlatformMinVersion='$(ProductMinimum)' (conditional/Choose=True)");
        StringAssert.Contains(summary, "TargetPlatformMinVersion='10.0.10240.0' (conditional/Choose=True)");
        Assert.AreEqual(4, fact.GetProperty("locations").GetArrayLength());
        Assert.DoesNotContain("metadata-only-version", summary);
        Assert.DoesNotContain("$(ProductMinimum)", await ReadAsync(target, "ConditionalProfile.csproj"));
    }
}
