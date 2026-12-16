// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Text;
using System.Text.Json;
using WinAppMigration.Cli.Pipelines.Uwp;
using WinAppMigration.Enforcement;

namespace UwpMigration.Enforcement.Tests;

[TestClass]
public sealed class DevelopmentDiagnosticsTests
{
    [TestMethod]
    public async Task SummaryPrioritizesErrorsButPreservesAllWarningsAndOriginalStreams()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        const string output = """{"Error":"Build failed (exit code 1)."}""";
        const string error = @"Controls\Editor.xaml(16,11,16,70): error WMC0010: Unknown attachable member 'Cursor'.";
        var warnings = string.Join("\r\n", Enumerable.Range(0, 400).Select(index =>
            $@"Views\View{index}.cs(12,3): warning CS0618: Preserve warning {index}."));
        var stderr = $"{warnings}\r\n{error}\r\n{error}\r\nunrecognized context \u4e2d\U0001f680\r\n";
        var receipt = await BuildAsync(fixture, new(1, output, stderr));
        var originalDiagnostics = JsonSerializer.Serialize(receipt.Diagnostics);

        var text = await UwpDevOutput.SummarizeAsync(receipt, CancellationToken.None);

        Assert.IsLessThanOrEqualTo(UwpDevOutput.MaximumBytes,
            Encoding.UTF8.GetByteCount(text + Environment.NewLine));
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        var summary = root.GetProperty("DiagnosticSummary");
        Assert.IsFalse(root.GetProperty("Success").GetBoolean());
        Assert.AreEqual(1, root.GetProperty("ExitCode").GetInt32());
        Assert.AreEqual("WMC0010", root.GetProperty("Diagnostics")[0].GetProperty("code").GetString());
        Assert.AreEqual(2L, summary.GetProperty("ErrorCount").GetInt64());
        Assert.AreEqual(400L, summary.GetProperty("WarningCount").GetInt64());
        Assert.IsGreaterThan(0, summary.GetProperty("OmittedGroups").GetInt32());
        using var full = JsonDocument.Parse(await File.ReadAllTextAsync(
            fixture.Path(root.GetProperty("ResultPath").GetString()!)));
        Assert.AreEqual(401, full.RootElement.GetProperty("Diagnostics").GetArrayLength());
        Assert.AreEqual(originalDiagnostics, JsonSerializer.Serialize(receipt.Diagnostics));
        Assert.AreEqual(output, await File.ReadAllTextAsync(fixture.Path(receipt.OutputPath)));
        Assert.AreEqual(stderr, await File.ReadAllTextAsync(fixture.Path(receipt.ErrorPath)));
    }

    [TestMethod]
    public async Task OversizedMessagesAndLocationsAreExplicitExcerptsWithCompleteResultAvailable()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        var message = string.Concat(Enumerable.Repeat("\u4e2d\U0001f680\"\\", 2000));
        var error = JsonSerializer.Serialize(new { Error = message });
        var receipt = await BuildAsync(fixture, new(1, error, "original diagnostic context"));
        var locations = Enumerable.Range(0, 1000).Select(index =>
            new string('x', 500) + $@"\Page{index}.xaml:12").ToList();
        receipt.Diagnostics.Add(new()
        {
            Severity = "error",
            Code = "WMC0010",
            Message = message,
            Count = 1000,
            Locations = locations
        });

        var text = await UwpDevOutput.SummarizeAsync(receipt, CancellationToken.None);

        Assert.IsLessThanOrEqualTo(UwpDevOutput.MaximumBytes,
            Encoding.UTF8.GetByteCount(text + Environment.NewLine));
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        var summary = root.GetProperty("DiagnosticSummary");
        Assert.IsTrue(summary.GetProperty("ExcerptsTruncated").GetBoolean());
        Assert.IsTrue(summary.GetProperty("ErrorTruncated").GetBoolean());
        Assert.AreEqual(0, summary.GetProperty("OmittedGroups").GetInt32());
        Assert.AreEqual("WMC0010", root.GetProperty("Diagnostics")[0].GetProperty("code").GetString());
        using var full = JsonDocument.Parse(await File.ReadAllTextAsync(
            fixture.Path(root.GetProperty("ResultPath").GetString()!)));
        Assert.AreEqual(message, full.RootElement.GetProperty("Error").GetString());
        Assert.AreEqual(message, full.RootElement.GetProperty("Diagnostics")[0].GetProperty("message").GetString());
        Assert.AreEqual(1000, full.RootElement.GetProperty("Diagnostics")[0].GetProperty("locations").GetArrayLength());
    }

    [TestMethod]
    [DataRow("MSB3073")]
    [DataRow("MSB6006")]
    public async Task WrapperFailureReportsTheDiagnosticGapWithoutGuessingOrRetrying(string code)
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        var process = new DevelopmentProcessRunner(new EnforcementProcessResult(1, """{"Error":"Build failed (exit code 1)."}""",
            $@"C:\sdk\Xaml.targets(594,9): error {code}: XamlCompiler.exe exited with code 1."));
        var receipt = await ExecuteBuildAsync(fixture, process);

        using var document = JsonDocument.Parse(await UwpDevOutput.SummarizeAsync(receipt, CancellationToken.None));

        var root = document.RootElement;
        var summary = root.GetProperty("DiagnosticSummary");
        Assert.AreEqual("tool-failure-only", summary.GetProperty("Status").GetString());
        StringAssert.Contains(summary.GetProperty("Note").GetString(), "may be missing");
        Assert.AreEqual(code, root.GetProperty("Diagnostics")[0].GetProperty("code").GetString());
        Assert.HasCount(1, process.Calls);
        CollectionAssert.DoesNotContain(process.Calls[0].ToArray(), "--property");
        Assert.IsFalse(receipt.Success);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task UnrecognizedFailureAndExceptionContextRemainAvailableWithoutInventedDiagnostics(bool infrastructureFailure)
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        const string context = "System.InvalidOperationException: outer\r\n ---> System.ArgumentException: inner\r\n   at App.Start()\r\n";
        var receipt = await BuildAsync(fixture, new(7, """{"Error":"Build failed."}""", context)
        {
            InfrastructureFailure = infrastructureFailure
        });

        using var document = JsonDocument.Parse(await UwpDevOutput.SummarizeAsync(receipt, CancellationToken.None));

        var root = document.RootElement;
        Assert.IsFalse(root.GetProperty("Success").GetBoolean());
        Assert.AreEqual(7, root.GetProperty("ExitCode").GetInt32());
        Assert.AreEqual(infrastructureFailure, root.GetProperty("InfrastructureFailure").GetBoolean());
        Assert.AreEqual("no-compiler-errors-reported",
            root.GetProperty("DiagnosticSummary").GetProperty("Status").GetString());
        Assert.AreEqual(0, root.GetProperty("Diagnostics").GetArrayLength());
        Assert.AreEqual(context, await File.ReadAllTextAsync(fixture.Path(receipt.ErrorPath)));
    }

    [TestMethod]
    public async Task WarningsDoNotTurnSuccessfulBuildIntoFailure()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        var receipt = await BuildAsync(fixture, new(0, "{}", "warning NU1903: Retained package warning."));

        using var document = JsonDocument.Parse(await UwpDevOutput.SummarizeAsync(receipt, CancellationToken.None));

        var root = document.RootElement;
        Assert.IsTrue(root.GetProperty("Success").GetBoolean());
        Assert.AreEqual(1L, root.GetProperty("DiagnosticSummary").GetProperty("WarningCount").GetInt64());
        Assert.AreEqual("NU1903", root.GetProperty("Diagnostics")[0].GetProperty("code").GetString());
    }

    [TestMethod]
    public async Task CompilerEvidencePrecedesToolExitErrorsWithoutDiscardingEither()
    {
        using var fixture = await MigrationTestFixture.CreateAsync();
        var receipt = await BuildAsync(fixture, new(1, """{"Error":"Build failed."}""",
            "Xaml.targets(594,9): error MSB3073: Compiler exited with code 1.\n" +
            "Page.xaml(16,11): error WMC0010: Invalid member."));

        using var document = JsonDocument.Parse(await UwpDevOutput.SummarizeAsync(receipt, CancellationToken.None));

        var root = document.RootElement;
        var diagnostics = root.GetProperty("Diagnostics");
        Assert.AreEqual("compiler-errors-reported",
            root.GetProperty("DiagnosticSummary").GetProperty("Status").GetString());
        Assert.AreEqual("WMC0010", diagnostics[0].GetProperty("code").GetString());
        Assert.AreEqual("MSB3073", diagnostics[1].GetProperty("code").GetString());
        Assert.AreEqual(0, root.GetProperty("DiagnosticSummary").GetProperty("OmittedGroups").GetInt32());
    }

    [TestMethod]
    public void CompilerDiagnosticsRetainFileLineAndGroupLocationlessErrors()
    {
        var diagnostics = DiagnosticGrouper.Group(
            "Page.xaml(16,11,16,70): error WMC0010: Invalid member.\n" +
            "error CS0006: Metadata missing.\n" +
            "error CS0006: Metadata missing.\n" +
            "Unrecognized compiler failure context.\n");

        Assert.HasCount(2, diagnostics);
        var xaml = diagnostics.Single(group => group.Code == "WMC0010");
        CollectionAssert.AreEqual(new[] { "Page.xaml:16" }, xaml.Locations);
        Assert.AreEqual(2, diagnostics.Single(group => group.Code == "CS0006").Count);
        Assert.IsEmpty(diagnostics.Single(group => group.Code == "CS0006").Locations);
    }

    private static Task<DevelopmentResult> BuildAsync(MigrationTestFixture fixture, EnforcementProcessResult result) =>
        ExecuteBuildAsync(fixture, new DevelopmentProcessRunner(result));

    private static async Task<DevelopmentResult> ExecuteBuildAsync(
        MigrationTestFixture fixture, DevelopmentProcessRunner process)
    {
        await TodoExecutionService.RecordImplementationAsync(
            fixture.Root, "UWMIG014", "implemented", "Preserved the source selection implementation.");
        return await new UwpDevelopmentRunner(process).BuildAsync(fixture.Root, new());
    }
}
