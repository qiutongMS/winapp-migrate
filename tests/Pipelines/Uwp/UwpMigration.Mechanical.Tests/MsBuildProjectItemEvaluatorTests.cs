// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.ComponentModel;
using System.Text.Json;
using UwpMigration.Mechanical;

namespace UwpMigration.Mechanical.Tests;

[TestClass]
public class MsBuildProjectItemEvaluatorTests : BaseCommandTests
{
    [TestMethod]
    public async Task EvaluateAsync_ForwardsEscapedContextToEvaluationAndDuplicateValidation()
    {
        var directory = _tempDirectory.CreateSubdirectory("Context");
        var assets = Path.Combine(directory.FullName, "project.assets.json");
        await File.WriteAllTextAsync(assets, """{"packageFolders":{},"libraries":{}}""", TestContext.CancellationToken);
        var runner = new FakeProcessRunner
        {
            RunDotnetArgumentListHandler = arguments =>
                arguments.Contains($"--target:{MsBuildProjectItemEvaluator.DuplicatePriItemsTarget}")
                    ? (0, string.Empty, string.Empty) : (0, EmptyEvaluation(assets), string.Empty)
        };
        var properties = new Dictionary<string, string> { ["Configuration"] = "Release", ["Flavor"] = "$(Literal);One,Two%Three" };
        var evaluator = new MsBuildProjectItemEvaluator(runner);

        var evaluation = await evaluator.EvaluateAsync(new FileInfo(Path.Combine(directory.FullName, "App.csproj")),
            properties, TestContext.CancellationToken);

        Assert.IsTrue(evaluation.Succeeded, evaluation.Error);
        Assert.AreEqual(properties["Flavor"], evaluation.GlobalProperties["Flavor"]);
        Assert.HasCount(2, runner.ArgumentListInvocations);
        foreach (var invocation in runner.ArgumentListInvocations)
        {
            CollectionAssert.Contains(invocation.ToList(), "--property:Configuration=Release");
            CollectionAssert.Contains(invocation.ToList(), "--property:Flavor=%24%28Literal%29%3BOne%2CTwo%25Three");
        }
    }

    [TestMethod]
    public async Task EvaluateAsync_QueriesAllKindsAndReturnsFullPaths()
    {
        var projectDirectory =
            _tempDirectory.CreateSubdirectory("Evaluator");
        var projectPath = Path.Combine(
            projectDirectory.FullName,
            "App.csproj");
        var sourcePath = Path.Combine(
            projectDirectory.FullName,
            "Nested",
            "Model.cs");
        var definingProject = Path.Combine(
            projectDirectory.FullName,
            "DefaultItems.props");
        var packageFolder = Path.Combine(
            projectDirectory.FullName,
            "packages");
        var fallbackPackageFolder = Path.Combine(
            projectDirectory.FullName,
            "fallback-packages");
        var packageDirectory = Path.Combine(
            fallbackPackageFolder,
            "contoso.package",
            "1.0.0");
        Directory.CreateDirectory(packageDirectory);
        var assetsFile = Path.Combine(
            projectDirectory.FullName,
            "project.assets.json");
        await File.WriteAllTextAsync(
            assetsFile,
            $$"""
            {
              "packageFolders": {
                "{{packageFolder.Replace("\\", "\\\\", StringComparison.Ordinal)}}\\": {},
                "{{fallbackPackageFolder.Replace("\\", "\\\\", StringComparison.Ordinal)}}\\": {}
              },
              "libraries": {
                "Contoso.Package/1.0.0": {
                  "type": "package",
                  "path": "contoso.package/1.0.0"
                }
              }
            }
            """,
            TestContext.CancellationToken);
        var dotNet = new FakeProcessRunner
        {
            RunDotnetArgumentListHandler = arguments =>
            {
                if (arguments.Contains(
                        $"--target:{MsBuildProjectItemEvaluator.DuplicatePriItemsTarget}"))
                {
                    return (0, string.Empty, string.Empty);
                }
                CollectionAssert.IsSubsetOf(
                    MsBuildProjectItemEvaluator.ItemKinds
                        .Select(kind => $"--getItem:{kind}")
                        .ToList(),
                    arguments.ToList());
                CollectionAssert.Contains(
                    arguments.ToList(),
                    $"--getProperty:{MsBuildProjectItemEvaluator.ProjectAssetsFileProperty}");
                return (
                    0,
                    $$"""
                    {
                      "Properties": {
                        "ProjectAssetsFile": "{{assetsFile.Replace("\\", "\\\\", StringComparison.Ordinal)}}"
                      },
                      "Items": {
                        "Compile": [
                          {
                            "Identity": "Nested\\Model.cs",
                            "FullPath": "{{sourcePath.Replace("\\", "\\\\", StringComparison.Ordinal)}}",
                            "DefiningProjectFullPath": "{{definingProject.Replace("\\", "\\\\", StringComparison.Ordinal)}}",
                            "Link": "Shared\\Model.cs",
                            "Generator": "MSBuild:Compile"
                          }
                        ],
                        "EmbeddedResource": [],
                        "Page": [],
                        "ApplicationDefinition": [],
                        "PRIResource": [],
                        "Content": [],
                        "None": [],
                        "ProjectReference": []
                      }
                    }
                    """,
                    string.Empty);
            }
        };
        var evaluator = new MsBuildProjectItemEvaluator(dotNet);

        var result = await evaluator.EvaluateAsync(
            new FileInfo(projectPath),
            TestContext.CancellationToken);

        Assert.IsTrue(result.Succeeded, result.Error);
        Assert.IsTrue(result.DuplicatePriItemsValidated);
        var item = result.Items.Single();
        Assert.AreEqual("Compile", item.Kind);
        Assert.AreEqual(sourcePath, item.FullPath);
        Assert.AreEqual(definingProject, item.DefiningProjectFullPath);
        Assert.AreEqual("Shared\\Model.cs", item.Metadata["Link"]);
        Assert.AreEqual("MSBuild:Compile", item.Metadata["Generator"]);
        CollectionAssert.AreEquivalent(
            new[] { packageDirectory },
            result.RestoredPackageDirectories.ToList());
        Assert.HasCount(2, dotNet.ArgumentListWorkingDirectories);
        Assert.IsTrue(dotNet.ArgumentListWorkingDirectories.All(
            directory => directory.FullName == projectDirectory.FullName));
    }

    [TestMethod]
    public async Task EvaluateAsync_DuplicatePriItemsFailClosed()
    {
        var projectDirectory =
            _tempDirectory.CreateSubdirectory("DuplicatePriEvaluator");
        var assetsFile = Path.Combine(
            projectDirectory.FullName,
            "project.assets.json");
        await File.WriteAllTextAsync(
            assetsFile,
            """{"packageFolders":{},"libraries":{}}""",
            TestContext.CancellationToken);
        var dotNet = new FakeProcessRunner
        {
            RunDotnetArgumentListHandler = arguments =>
                arguments.Contains(
                    $"--target:{MsBuildProjectItemEvaluator.DuplicatePriItemsTarget}")
                    ? (
                        1,
                        string.Empty,
                        "error NETSDK1022: Duplicate 'PRIResource' items were included.")
                    : (
                        0,
                        EmptyEvaluation(assetsFile),
                        string.Empty)
        };
        var evaluator = new MsBuildProjectItemEvaluator(dotNet);

        var result = await evaluator.EvaluateAsync(
            new FileInfo(Path.Combine(
                projectDirectory.FullName,
                "App.csproj")),
            TestContext.CancellationToken);

        Assert.IsFalse(result.Succeeded);
        StringAssert.Contains(result.Error, "NETSDK1022");
        Assert.HasCount(2, dotNet.ArgumentListInvocations);
    }

    [TestMethod]
    public async Task EvaluateAsync_MissingDuplicatePriTargetRemainsUnvalidated()
    {
        var projectDirectory =
            _tempDirectory.CreateSubdirectory("MissingDuplicatePriTarget");
        var assetsFile = Path.Combine(
            projectDirectory.FullName,
            "project.assets.json");
        await File.WriteAllTextAsync(
            assetsFile,
            """{"packageFolders":{},"libraries":{}}""",
            TestContext.CancellationToken);
        var dotNet = new FakeProcessRunner
        {
            RunDotnetArgumentListHandler = arguments =>
                arguments.Contains(
                    $"--target:{MsBuildProjectItemEvaluator.DuplicatePriItemsTarget}")
                    ? (
                        1,
                        string.Empty,
                        $"error MSB4057: The target \"{MsBuildProjectItemEvaluator.DuplicatePriItemsTarget}\" does not exist in the project.")
                    : (
                        0,
                        EmptyEvaluation(assetsFile),
                        string.Empty)
        };
        var evaluator = new MsBuildProjectItemEvaluator(dotNet);

        var result = await evaluator.EvaluateAsync(
            new FileInfo(Path.Combine(
                projectDirectory.FullName,
                "App.csproj")),
            TestContext.CancellationToken);

        Assert.IsTrue(result.Succeeded, result.Error);
        Assert.IsFalse(result.DuplicatePriItemsValidated);
        Assert.HasCount(2, dotNet.ArgumentListInvocations);
    }

    [TestMethod]
    public async Task EvaluateAsync_MalformedAssetsPackageFolderFailsClosed()
    {
        var projectDirectory =
            _tempDirectory.CreateSubdirectory("MalformedAssetsEvaluator");
        var assetsFile = Path.Combine(
            projectDirectory.FullName,
            "project.assets.json");
        await File.WriteAllTextAsync(
            assetsFile,
            """
            {
              "packageFolders": {
                "C:\\bad\u0000folder\\": {}
              },
              "libraries": {}
            }
            """,
            TestContext.CancellationToken);
        var dotNet = new FakeProcessRunner
        {
            RunDotnetArgumentListHandler = _ =>
                (
                    0,
                    $$"""
                    {
                      "Properties": {
                        "ProjectAssetsFile": "{{assetsFile.Replace("\\", "\\\\", StringComparison.Ordinal)}}"
                      },
                      "Items": {
                        "Compile": [],
                        "EmbeddedResource": [],
                        "Page": [],
                        "ApplicationDefinition": [],
                        "PRIResource": [],
                        "Content": [],
                        "None": [],
                        "ProjectReference": []
                      }
                    }
                    """,
                    string.Empty)
        };
        var evaluator = new MsBuildProjectItemEvaluator(dotNet);

        var result = await evaluator.EvaluateAsync(
            new FileInfo(Path.Combine(
                projectDirectory.FullName,
                "App.csproj")),
            TestContext.CancellationToken);

        Assert.IsFalse(result.Succeeded);
        StringAssert.Contains(
            result.Error,
            "assets file is invalid");
    }

    [TestMethod]
    [DataRow(".")]
    [DataRow("package/..")]
    [DataRow("../escape")]
    [DataRow("C:/absolute/package")]
    [DataRow(". ")]
    [DataRow(".. ")]
    [DataRow("package. /version")]
    public async Task EvaluateAsync_UnsafePackageLibraryPathFailsClosed(
        string libraryPath)
    {
        var projectDirectory =
            _tempDirectory.CreateSubdirectory(
                $"UnsafeLibraryPath-{Guid.NewGuid():N}");
        var packageFolder = Path.Combine(
            projectDirectory.FullName,
            "packages");
        Directory.CreateDirectory(packageFolder);
        var assetsFile = Path.Combine(
            projectDirectory.FullName,
            "project.assets.json");
        await File.WriteAllTextAsync(
            assetsFile,
            $$"""
            {
              "packageFolders": {
                "{{packageFolder.Replace("\\", "\\\\", StringComparison.Ordinal)}}\\": {}
              },
              "libraries": {
                "Contoso.Package/1.0.0": {
                  "type": "package",
                  "path": {{JsonSerializer.Serialize(libraryPath)}}
                }
              }
            }
            """,
            TestContext.CancellationToken);
        var dotNet = new FakeProcessRunner
        {
            RunDotnetArgumentListHandler = _ =>
                (
                    0,
                    $$"""
                    {
                      "Properties": {
                        "ProjectAssetsFile": "{{assetsFile.Replace("\\", "\\\\", StringComparison.Ordinal)}}"
                      },
                      "Items": {
                        "Compile": [],
                        "EmbeddedResource": [],
                        "Page": [],
                        "ApplicationDefinition": [],
                        "PRIResource": [],
                        "Content": [],
                        "None": [],
                        "ProjectReference": []
                      }
                    }
                    """,
                    string.Empty)
        };
        var evaluator = new MsBuildProjectItemEvaluator(dotNet);

        var result = await evaluator.EvaluateAsync(
            new FileInfo(Path.Combine(
                projectDirectory.FullName,
                "App.csproj")),
            TestContext.CancellationToken);

        Assert.IsFalse(result.Succeeded);
        StringAssert.Contains(
            result.Error,
            "unsafe path");
    }

    [TestMethod]
    public async Task EvaluateAsync_MalformedJsonFailsClosed()
    {
        var projectDirectory =
            _tempDirectory.CreateSubdirectory("MalformedEvaluator");
        var dotNet = new FakeProcessRunner
        {
            RunDotnetArgumentListHandler = _ =>
                (0, """{ "Items": { "Compile": [""", string.Empty)
        };
        var evaluator = new MsBuildProjectItemEvaluator(dotNet);

        var result = await evaluator.EvaluateAsync(
            new FileInfo(Path.Combine(
                projectDirectory.FullName,
                "App.csproj")),
            TestContext.CancellationToken);

        Assert.IsFalse(result.Succeeded);
        StringAssert.Contains(result.Error, "malformed");
    }

    [TestMethod]
    public async Task EvaluateAsync_MissingDotNetFailsClosed()
    {
        var projectDirectory =
            _tempDirectory.CreateSubdirectory("MissingDotNetEvaluator");
        var dotNet = new FakeProcessRunner
        {
            RunDotnetArgumentListHandler = _ =>
                throw new Win32Exception("dotnet was not found")
        };
        var evaluator = new MsBuildProjectItemEvaluator(dotNet);

        var result = await evaluator.EvaluateAsync(
            new FileInfo(Path.Combine(
                projectDirectory.FullName,
                "App.csproj")),
            TestContext.CancellationToken);

        Assert.IsFalse(result.Succeeded);
        StringAssert.Contains(result.Error, "dotnet was not found");
    }

    private static string EmptyEvaluation(string assetsFile) =>
        $$"""
        {
          "Properties": {
            "ProjectAssetsFile": "{{assetsFile.Replace("\\", "\\\\", StringComparison.Ordinal)}}"
          },
          "Items": {
            "Compile": [],
            "EmbeddedResource": [],
            "Page": [],
            "ApplicationDefinition": [],
            "PRIResource": [],
            "Content": [],
            "None": [],
            "ProjectReference": []
          }
        }
        """;
}
