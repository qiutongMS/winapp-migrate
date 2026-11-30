// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.CommandLine;
using System.Text.Json;
using System.Text.Json.Nodes;
using WinAppMigration.Cli.Pipelines.Uwp;
using UwpMigration.Contracts;
using UwpMigration.Mechanical;
using WinAppMigration.Enforcement;

namespace UwpMigration.Enforcement.Tests;

[TestClass]
public sealed partial class RunnerAcceptanceTests
{
    [TestMethod]
    public async Task LegacyFindings_ImportOnceWithoutTrustingEvidenceOrWritingTheLedger()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var legacy = new SemanticFindingLedger
        {
            Findings =
            [
                new SemanticFinding
                {
                    Id = "mapped", Category = "surface", Status = "open", StateIds = ["state-1"],
                    SourceInvariant = "Preserve the required surface.", CompletionCondition = "Its structure matches.",
                    ValidationEvidence = ["old-untrusted-proof.json"],
                    CompletionAssertions =
                    [
                        new FindingCompletionAssertion { StateId = "state-1", AssertionId = SurfaceCheckIds.StructureMatch },
                        new FindingCompletionAssertion { StateId = "state-1", AssertionId = "activation-contract" }
                    ],
                    NextActions = ["Review activation without inferring UI parity."]
                },
                new SemanticFinding
                {
                    Id = "resolved", Category = "behavior", Status = "resolved",
                    SourceInvariant = "A resolved old issue.", CompletionCondition = "Already resolved."
                }
            ]
        };
        await EnforcementStore.WriteAtomicAsync(fixture.Root, EnforcementStore.FindingLedgerPath, legacy);
        var original = await File.ReadAllTextAsync(fixture.Path(EnforcementStore.FindingLedgerPath));

        var before = await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared);
        var imported = (await fixture.LoadReportAsync()).Todos.Single();
        Assert.AreEqual("pending", imported.Status);
        Assert.HasCount(2, imported.Guidance!.CompletionChecks);
        var mapped = imported.Guidance.CompletionChecks.Single(check => check.VerificationKind == "surface-check");
        Assert.AreEqual("state-1", mapped.Target);
        CollectionAssert.AreEqual(new[] { SurfaceCheckIds.StructureMatch }, mapped.AssertionIds);
        CollectionAssert.Contains(imported.Discovery!.Evidence, "old-untrusted-proof.json");
        Assert.HasCount(2, before.HumanValidationItems);
        Assert.IsTrue(before.HumanValidationItems.All(item => item.TodoId == imported.Id));
        Assert.IsTrue(before.HumanValidationItems.Any(item => item.CheckId == mapped.Id));

        await new UwpEnforcementRunner(SuccessfulLaunch()).RunAsync(fixture.Root, new UwpEnforcementOptions());
        await fixture.VerifyStateAsync();
        var synchronized = await UwpEnforcementRunner.SynchronizeReportAsync(fixture.Root, TestWindowOwnerResolver.Shared);
        await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared);
        var after = (await fixture.LoadReportAsync()).Todos.Single();

        Assert.AreEqual("passed", synchronized.Status);
        Assert.AreEqual("pending", after.Status);
        Assert.AreEqual(imported.Id, after.Id);
        Assert.HasCount(2, after.Guidance!.CompletionChecks);
        Assert.AreEqual(original, await File.ReadAllTextAsync(fixture.Path(EnforcementStore.FindingLedgerPath)));
        var stateJson = JsonNode.Parse(await File.ReadAllTextAsync(fixture.Path(EnforcementStore.StatePath)))!;
        Assert.IsNull(stateJson["findings"]);
    }

    [TestMethod]
    public async Task LegacyFindings_SnapshotOnlyObligationIsPreservedBeforeTheSnapshotIsReplaced()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        await WriteLegacySnapshotAsync(fixture,
            new SemanticFinding
            {
                Id = "snapshot-only", Category = "behavior", Status = "open",
                SourceInvariant = "Do not lose an old unfinished obligation.",
                CompletionCondition = "Review its original scope."
            });

        await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared);
        await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared);

        var todo = (await fixture.LoadReportAsync()).Todos.Single();
        Assert.AreEqual("pending", todo.Status);
        Assert.AreEqual("Do not lose an old unfinished obligation.", todo.Summary);
        CollectionAssert.Contains(todo.Discovery!.Evidence, EnforcementStore.StatePath);
    }

    [TestMethod]
    public async Task LegacyFindings_VerifiedAwayLinkedTodoIsNotRecreatedFromOldInput()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var report = await fixture.LoadReportAsync();
        report.Todos.Add(new MigrationTodo
        {
            Id = "VERIFY-AWAY", Category = "behavior", Priority = "required",
            Summary = "Repair a source obligation.", Reason = "Later verification removes this TODO."
        });
        await fixture.SaveReportAsync(report);
        await EnforcementStore.WriteAtomicAsync(fixture.Root, EnforcementStore.FindingLedgerPath,
            new SemanticFindingLedger
            {
                Findings =
                [
                    new SemanticFinding
                    {
                        Id = "linked-verify-away", Category = "behavior", Status = "open", TodoIds = ["VERIFY-AWAY"],
                        SourceInvariant = "Repair a source obligation.", CompletionCondition = "The repair is complete."
                    }
                ]
            });
        var original = await File.ReadAllBytesAsync(fixture.Path(EnforcementStore.FindingLedgerPath));
        await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared);
        report = await fixture.LoadReportAsync();
        Assert.AreEqual("VERIFY-AWAY", report.Todos.Single().Id);
        report.Todos.Clear();
        await fixture.SaveReportAsync(report);

        await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared);
        await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared);

        Assert.IsEmpty((await fixture.LoadReportAsync()).Todos);
        CollectionAssert.AreEqual(original, await File.ReadAllBytesAsync(fixture.Path(EnforcementStore.FindingLedgerPath)));
        CollectionAssert.AreEqual(original, await File.ReadAllBytesAsync(fixture.Path($"{EnforcementStore.FindingLedgerPath}.imported")));
    }

    private static Task WriteLegacySnapshotAsync(RunnerFixture fixture, params SemanticFinding[] findings)
    {
        var snapshot = JsonSerializer.SerializeToNode(new EnforcementSnapshot
        {
            Phase = "source-oracle", Status = "blocked", TargetFingerprint = "legacy"
        }, EnforcementStore.JsonOptions)!;
        snapshot["findings"] = JsonSerializer.SerializeToNode(findings, EnforcementStore.JsonOptions);
        return EnforcementStore.WriteTextAtomicAsync(fixture.Root, EnforcementStore.StatePath, snapshot.ToJsonString());
    }

    [TestMethod]
    public async Task Run_MissingAnalyzerDoesNotInvokeWinApp()
    {
        using var fixture = await RunnerFixture.CreateAsync(analyzer: false);
        var process = new FakeProcessRunner();
        var runner = new UwpEnforcementRunner(process);

        var snapshot = await runner.RunAsync(
            fixture.Root,
            new UwpEnforcementOptions());

        Assert.AreEqual("analyzer", snapshot.Frontier?.Kind);
        Assert.AreEqual(0, process.CallCount);
    }

    [TestMethod]
    public async Task Cli_RunDispatchesBuildAndReplay()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(
            new EnforcementProcessResult(0, """{"AUMID":"Contoso.App"}""", ""),
            new EnforcementProcessResult(0, """{"ProcessId":4242}""", ""));
        var command = new UwpEnforceCommand(process);
        var parseResult = command.Parse(
            ["attest", fixture.Root.FullName]);

        var exitCode = await parseResult.InvokeAsync(
            parseResult.InvocationConfiguration,
            CancellationToken.None);

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(2, process.CallCount);
        Assert.IsTrue(File.Exists(
            fixture.Path(EnforcementStore.StatePath)));
    }

    [TestMethod]
    public async Task Cli_AttestReturnsFailureWhenCanonicalExecutionFails()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(
            new EnforcementProcessResult(0, "not json", ""));
        var command = new UwpEnforceCommand(process);
        var parseResult = command.Parse(["attest", fixture.Root.FullName]);

        var exitCode = await parseResult.InvokeAsync(
            parseResult.InvocationConfiguration,
            CancellationToken.None);

        Assert.AreEqual(1, exitCode);
        Assert.AreEqual(1, process.CallCount);
    }

    [TestMethod]
    public async Task Cli_AssessmentIsAdvisoryUnlessStrictIsRequested()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var command = new UwpEnforceCommand(new FakeProcessRunner());
        var advisory = command.Parse(["assess", fixture.Root.FullName]);
        var strict = command.Parse(["assess", fixture.Root.FullName, "--strict"]);
        var advisoryFinalize = command.Parse(["finalize", fixture.Root.FullName]);
        var strictFinalize = command.Parse(["finalize", fixture.Root.FullName, "--strict"]);

        var advisoryExit = await advisory.InvokeAsync(
            advisory.InvocationConfiguration,
            CancellationToken.None);
        var strictExit = await strict.InvokeAsync(
            strict.InvocationConfiguration,
            CancellationToken.None);
        var advisoryFinalizeExit = await advisoryFinalize.InvokeAsync(
            advisoryFinalize.InvocationConfiguration,
            CancellationToken.None);
        var strictFinalizeExit = await strictFinalize.InvokeAsync(
            strictFinalize.InvocationConfiguration,
            CancellationToken.None);

        Assert.AreEqual(0, advisoryExit);
        Assert.AreEqual(2, strictExit);
        Assert.AreEqual(0, advisoryFinalizeExit);
        Assert.AreEqual(2, strictFinalizeExit);
    }

    [TestMethod]
    public async Task Cli_StrictAssessmentAndFinalizeSucceedAfterClosurePasses()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        await new UwpEnforcementRunner(SuccessfulLaunch()).RunAsync(
            fixture.Root, new UwpEnforcementOptions());
        await fixture.VerifyStateAsync();
        var command = new UwpEnforceCommand(new FakeProcessRunner());
        var strictFinalize = command.Parse(
            ["finalize", fixture.Root.FullName, "--strict"]);

        var finalizeExit = await strictFinalize.InvokeAsync(
            strictFinalize.InvocationConfiguration,
            CancellationToken.None);
        var strictAssess = command.Parse(
            ["assess", fixture.Root.FullName, "--strict"]);
        var assessExit = await strictAssess.InvokeAsync(
            strictAssess.InvocationConfiguration,
            CancellationToken.None);

        Assert.AreEqual(0, finalizeExit);
        Assert.AreEqual(0, assessExit);
    }

    [TestMethod]
    public async Task Run_InvalidBuildJsonRecordsFailure()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(
            new EnforcementProcessResult(0, "not json", ""));
        var runner = new UwpEnforcementRunner(process);

        var snapshot = await runner.RunAsync(
            fixture.Root,
            new UwpEnforcementOptions());

        Assert.AreEqual("build", snapshot.Frontier?.Kind);
        Assert.AreEqual("tool", snapshot.Frontier?.RepairOwner);
        Assert.AreEqual(1, process.CallCount);
        var attestation = await fixture.LoadAsync<BuildAttestation>(
            EnforcementStore.BuildAttestationPath);
        Assert.IsFalse(attestation.StructuredOutput);
        Assert.IsFalse(attestation.Success);
        Assert.IsFalse(File.Exists(fixture.Path(EnforcementStore.AttemptLedgerPath)));
    }

    [TestMethod]
    public async Task Run_EmptyBuildObjectDoesNotAttestPackagedSuccess()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(
            new EnforcementProcessResult(0, "{}", ""));
        var runner = new UwpEnforcementRunner(process);

        await runner.RunAsync(fixture.Root, new UwpEnforcementOptions());

        var attestation = await fixture.LoadAsync<BuildAttestation>(
            EnforcementStore.BuildAttestationPath);
        Assert.IsFalse(attestation.Success);
    }

    [TestMethod]
    public async Task Run_GroupsBuildDiagnostics()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        const string errors =
            "a.cs(1,2): error CS1002: ; expected\n" +
            "b.cs(5,6): error CS1002: ; expected\n";
        var process = new FakeProcessRunner(
            new EnforcementProcessResult(1, """{"Error":"Build failed"}""", errors));
        var runner = new UwpEnforcementRunner(process);

        await runner.RunAsync(fixture.Root, new UwpEnforcementOptions());

        var attestation = await fixture.LoadAsync<BuildAttestation>(
            EnforcementStore.BuildAttestationPath);
        Assert.HasCount(1, attestation.Diagnostics);
        Assert.AreEqual(2, attestation.Diagnostics[0].Count);
        Assert.AreEqual("CS1002", attestation.Diagnostics[0].Code);
        CollectionAssert.AreEquivalent(new[] { "a.cs:1", "b.cs:5" }, attestation.Diagnostics[0].Locations);
    }

    [TestMethod]
    public async Task Run_SuccessfulBuildAndDetachedLaunchAreAttested()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(
            new EnforcementProcessResult(0, """{"AUMID":"Contoso.App"}""", ""),
            new EnforcementProcessResult(
                0,
                """{"AUMID":"Contoso.App","ProcessId":4242}""",
                ""));
        var runner = new UwpEnforcementRunner(process);

        var snapshot = await runner.RunAsync(
            fixture.Root,
            new UwpEnforcementOptions());

        Assert.AreEqual(2, process.CallCount);
        Assert.AreEqual("state", snapshot.Frontier?.Kind);
        CollectionAssert.AreEqual(
            new[] { "run", fixture.ProjectPath, "--no-launch", "--json" },
            process.Calls[0]);
        CollectionAssert.AreEqual(
            new[] { "run", fixture.ProjectPath, "--no-build", "--detach", "--json" },
            process.Calls[1]);
        CollectionAssert.AreEqual(
            new[] { WorkflowOperation.Build, WorkflowOperation.Replay },
            snapshot.Workflow!.Operations.Select(operation => operation.Kind).ToArray());
        var build = await fixture.LoadAsync<BuildAttestation>(
            EnforcementStore.BuildAttestationPath);
        CollectionAssert.AreEqual(
            new[] { "winapp" }.Concat(process.Calls[0]).ToArray(),
            build.Command);
        var replay = await fixture.LoadAsync<ReplayAttestation>(
            EnforcementStore.ReplayAttestationPath);
        Assert.IsTrue(replay.Success);
        Assert.AreEqual(4242, replay.ProcessId);
        Assert.AreEqual("Contoso.App", replay.Aumid);
        CollectionAssert.AreEqual(
            new[] { "winapp" }.Concat(process.Calls[1]).ToArray(),
            replay.Command);
    }

    [TestMethod]
    public async Task Assess_RawTargetOutputCannotReplaceGatewayAttestation()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        await File.WriteAllTextAsync(
            fixture.Path(".migration-evidence/raw-winapp-output.json"),
            """{"AUMID":"Contoso.App","ProcessId":4242}""");

        var snapshot = await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared);

        Assert.AreEqual("build", snapshot.Frontier?.Kind);
        Assert.AreEqual(
            "blocked",
            snapshot.Gates.Single(gate => gate.Id == "fresh-build").Status);
        Assert.IsEmpty(snapshot.Workflow!.Operations);
        Assert.IsFalse(File.Exists(fixture.Path(EnforcementStore.BuildAttestationPath)));
        Assert.IsFalse(File.Exists(fixture.Path(EnforcementStore.ReplayAttestationPath)));
    }

    [TestMethod]
    public async Task Assess_SourceBaselineEvidenceDoesNotRequireTargetOperation()
    {
        using var fixture = await RunnerFixture.CreateAsync();

        var snapshot = await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared);

        Assert.IsFalse(snapshot.Gates.Any(gate => gate.Id == "source-oracle"));
        Assert.AreEqual("captured", (await fixture.LoadAsync<StatePlanDocument>(ClosurePlan)).States[0].Source.Status);
        Assert.AreEqual(WorkflowStage.MechanicalStabilization, snapshot.Stage);
        Assert.IsEmpty(snapshot.Workflow!.Operations);
    }

    [TestMethod]
    public async Task Run_ForceReplayReusesBuildParameters()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(
            new EnforcementProcessResult(0, """{"AUMID":"Contoso.App"}""", ""),
            new EnforcementProcessResult(0, """{"ProcessId":4242}""", ""),
            new EnforcementProcessResult(0, """{"ProcessId":4343}""", ""));
        var runner = new UwpEnforcementRunner(process);
        var options = new UwpEnforcementOptions
        {
            Configuration = "Release",
            Architecture = "x64",
            Runtime = "win-x64",
            Framework = "net10.0-windows10.0.19041.0",
            Properties = ["Feature=Enabled"]
        };
        await runner.RunAsync(fixture.Root, options);
        var evidence = ".migration-evidence/new-discriminating-observation.txt";
        await File.WriteAllTextAsync(fixture.Path(evidence), "A new navigation observation requires another controlled launch.");

        await runner.RunAsync(
            fixture.Root,
            new UwpEnforcementOptions
            {
                Configuration = options.Configuration,
                Architecture = options.Architecture,
                Runtime = options.Runtime,
                Framework = options.Framework,
                Properties = options.Properties,
                ForceReplay = true
            });

        Assert.AreEqual(3, process.CallCount);
        CollectionAssert.Contains(process.Calls[0], "--no-launch");
        CollectionAssert.Contains(process.Calls[1], "--no-build");
        CollectionAssert.Contains(process.Calls[2], "--no-build");
        foreach (var arguments in process.Calls)
        {
            CollectionAssert.Contains(arguments, "Release");
            CollectionAssert.Contains(arguments, "x64");
            CollectionAssert.Contains(arguments, "win-x64");
            CollectionAssert.Contains(
                arguments,
                "net10.0-windows10.0.19041.0");
            CollectionAssert.Contains(arguments, "Feature=Enabled");
        }
        var replay = await fixture.LoadAsync<ReplayAttestation>(
            EnforcementStore.ReplayAttestationPath);
        Assert.AreEqual(4343, replay.ProcessId);
    }

    [TestMethod]
    [DataRow("""{"AUMID":"Contoso.App"}""")]
    [DataRow("""{"AUMID":"Contoso.App","ProcessId":"4242"}""")]
    [DataRow("""{"AUMID":"Contoso.App","ProcessId":{}}""")]
    public async Task Run_InvalidProcessIdentityIsToolFault(string output)
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(
            new EnforcementProcessResult(0, """{"AUMID":"Contoso.App"}""", ""),
            new EnforcementProcessResult(0, output, ""));
        var runner = new UwpEnforcementRunner(process);

        var snapshot = await runner.RunAsync(
            fixture.Root,
            new UwpEnforcementOptions());

        Assert.AreEqual("replay", snapshot.Frontier?.Kind);
        Assert.AreEqual("tool", snapshot.Frontier?.RepairOwner);
        var replay = await fixture.LoadAsync<ReplayAttestation>(
            EnforcementStore.ReplayAttestationPath);
        Assert.IsFalse(replay.Success);
        Assert.IsFalse(File.Exists(fixture.Path(EnforcementStore.AttemptLedgerPath)));
    }

    [TestMethod]
    public async Task Run_ForceReplayCanRetryAFailedLaunchWithoutDiagnosis()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(
            new EnforcementProcessResult(0, """{"AUMID":"Contoso.App"}""", ""),
            new EnforcementProcessResult(0, """{"AUMID":"Contoso.App"}""", ""),
            new EnforcementProcessResult(0, """{"ProcessId":4343}""", ""));
        var runner = new UwpEnforcementRunner(process);
        await runner.RunAsync(fixture.Root, new UwpEnforcementOptions());

        var snapshot = await runner.RunAsync(
            fixture.Root,
            new UwpEnforcementOptions { ForceReplay = true });

        Assert.AreEqual("state", snapshot.Frontier?.Kind);
        Assert.IsTrue(snapshot.Replay!.Success);
        Assert.AreEqual(3, process.CallCount);
    }

    [TestMethod]
    public async Task Diagnose_PersistsDebugOutputAttestation()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(
            new EnforcementProcessResult(0, """{"AUMID":"Contoso.App"}""", ""),
            new EnforcementProcessResult(0, """{"ProcessId":4242}""", ""),
            new EnforcementProcessResult(
                unchecked((int)0xC000027B),
                "debug output",
                "stowed exception"));
        var runner = new UwpEnforcementRunner(process);
        await runner.RunAsync(fixture.Root, new UwpEnforcementOptions());

        var attestation = await runner.DiagnoseAsync(
            fixture.Root,
            new UwpEnforcementOptions());

        Assert.AreEqual(unchecked((int)0xC000027B), attestation.ExitCode);
        CollectionAssert.AreEqual(
            new[]
            {
                "run",
                fixture.ProjectPath,
                "--debug-output"
            },
            process.Calls[2]);
        Assert.AreEqual(
            "debug output",
            await File.ReadAllTextAsync(fixture.Path(
                attestation.StandardOutputPath)));
        Assert.AreEqual(
            "stowed exception",
            await File.ReadAllTextAsync(fixture.Path(
                attestation.StandardErrorPath)));
        Assert.AreEqual(
            "diagnostic",
            attestation.ArtifactClass);
        Assert.AreEqual(MigrationArtifactClass.Producer, attestation.Producer);
        Assert.IsFalse(File.Exists(fixture.Path(
            EnforcementStore.DiagnosticAttestationPath)));
    }

    [TestMethod]
    public async Task Cli_UiForwardsArgumentsAndExitCode()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(
            new EnforcementProcessResult(0, """{"AUMID":"Contoso.App"}""", ""),
            new EnforcementProcessResult(0, """{"ProcessId":4242}""", ""),
            new EnforcementProcessResult(7, "ui output", "ui error"));
        var runner = new UwpEnforcementRunner(process);
        await runner.RunAsync(fixture.Root, new UwpEnforcementOptions());
        var command = new UwpEnforceCommand(process);
        var parseResult = command.Parse(
            ["capture", fixture.Root.FullName, "--", "list", "--json"]);

        using var writer = new StringWriter();
        var original = Console.Out;
        int exitCode;
        try
        {
            Console.SetOut(writer);
            exitCode = await parseResult.InvokeAsync(
                parseResult.InvocationConfiguration,
                CancellationToken.None);
        }
        finally
        {
            Console.SetOut(original);
        }

        Assert.AreEqual(7, exitCode);
        var receipt = JsonNode.Parse(writer.ToString())!.AsObject();
        Assert.AreEqual(MigrationArtifactClass.DevelopmentProbe,
            receipt["artifactClass"]!.GetValue<string>());
        Assert.IsNull(receipt["output"]);
        Assert.IsFalse(writer.ToString().Contains(
            "ui output",
            StringComparison.Ordinal));
        CollectionAssert.AreEqual(
            new[] { "ui", "list", "--json" },
            process.Calls[2]);
        var probe = await fixture.LoadAsync<UiDevelopmentProbe>(
            EnforcementStore.UiProbePath);
        Assert.AreEqual(MigrationArtifactClass.DevelopmentProbe, probe.ArtifactClass);
        Assert.AreEqual(MigrationArtifactClass.Producer, probe.Producer);
        Assert.AreEqual((await fixture.LoadAsync<EnforcementSnapshot>(
            EnforcementStore.StatePath)).TargetFingerprint, probe.TargetFingerprint);
        CollectionAssert.AreEqual(
            new[] { "winapp", "ui", "list", "--json" },
            probe.Command);
        Assert.IsTrue(File.Exists(fixture.Path(probe.ArtifactPath)));
        Assert.AreEqual(probe.Id,
            (await fixture.LoadAsync<UiDevelopmentProbe>(
                probe.ArtifactPath)).Id);
        Assert.AreEqual("ui output",
            await File.ReadAllTextAsync(fixture.Path(probe.StandardOutputPath)));
        Assert.AreEqual("ui error",
            await File.ReadAllTextAsync(fixture.Path(probe.StandardErrorPath)));
    }

    [TestMethod]
    public async Task Ui_RepeatedInspectionRecordsIndependentAuthenticatedReceipts()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(
            new EnforcementProcessResult(0, """{"AUMID":"Contoso.App"}""", ""),
            new EnforcementProcessResult(0, """{"ProcessId":4242}""", ""),
            new EnforcementProcessResult(0, """{"windows":[]}""", ""),
            new EnforcementProcessResult(0, """{"nodes":[]}""", ""),
            new EnforcementProcessResult(0, """{"nodes":[]}""", ""),
            new EnforcementProcessResult(0, """{"ProcessId":4243}""", ""),
            new EnforcementProcessResult(0, """{"windows":[]}""", ""));
        var runner = new UwpEnforcementRunner(process);
        var initial = await runner.RunAsync(
            fixture.Root,
            new UwpEnforcementOptions());
        const string intent = ".migration-evidence/state-intent.json";
        await File.WriteAllTextAsync(
            fixture.Path(intent),
            JsonSerializer.Serialize(new
            {
                targetFingerprint = initial.TargetFingerprint,
                replayAttestationId = initial.Replay!.Id,
                stateId = "state-1",
                expectedOutcome = "State remains usable."
            }));

        var first = await runner.InvokeUiAsync(
            fixture.Root,
            "winapp",
            ["list-windows", "--json"],
            [intent]);
        var second = await runner.InvokeUiAsync(
            fixture.Root,
            "winapp",
            ["inspect", "--window", "Main", "--json"],
            [intent]);

        Assert.AreNotEqual(first.Id, second.Id);
        Assert.AreEqual(first.ReplayAttestationId, second.ReplayAttestationId);
        Assert.AreNotEqual(first.CommandSignature, second.CommandSignature);
        Assert.IsTrue(File.Exists(fixture.Path(first.ArtifactPath)));
        Assert.IsTrue(File.Exists(fixture.Path(second.ArtifactPath)));
        var third = await runner.InvokeUiAsync(
                fixture.Root,
                "winapp",
                ["inspect", "--window", "Main", "--json"],
                [intent]);
        Assert.AreNotEqual(second.Id, third.Id);
        Assert.AreEqual(second.CommandSignature, third.CommandSignature);
        Assert.AreEqual(5, process.CallCount);
        var progress = await fixture.LoadAsync<WorkflowProgress>(
            EnforcementStore.ProgressPath);
        var uiOperations = progress.Operations
            .Where(operation => operation.Kind == WorkflowOperation.UiAction)
            .ToArray();
        Assert.AreEqual(3, uiOperations.Length);
        Assert.AreEqual(
            uiOperations[0].EvidenceFingerprint,
            uiOperations[1].EvidenceFingerprint);
        Assert.AreNotEqual(
            uiOperations[0].Signature,
            uiOperations[1].Signature);

        const string replayEvidence = ".migration-evidence/replay-evidence.json";
        await File.WriteAllTextAsync(
            fixture.Path(replayEvidence),
            """{"reason":"Revalidate the completed state sequence."}""");
        var replayed = await runner.RunAsync(
            fixture.Root,
            new UwpEnforcementOptions
            {
                ForceReplay = true,
            });
        Assert.AreNotEqual(
            first.ReplayAttestationId,
            replayed.Replay!.Id);
        var current = await runner.InvokeUiAsync(
                fixture.Root,
                "winapp",
                ["list-windows", "--json"],
                [intent]);
        Assert.AreEqual(replayed.Replay.Id, current.ReplayAttestationId);
        Assert.AreEqual(7, process.CallCount);
    }

    [TestMethod]
    public async Task Cli_UiRawOutputEscapeHatchForwardsPersistedPayload()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(
            new EnforcementProcessResult(0, """{"AUMID":"Contoso.App"}""", ""),
            new EnforcementProcessResult(0, """{"ProcessId":4242}""", ""),
            new EnforcementProcessResult(3, "focused output", "focused error"));
        await new UwpEnforcementRunner(process).RunAsync(
            fixture.Root,
            new UwpEnforcementOptions());
        var parseResult = new UwpEnforceCommand(process).Parse(
            ["capture", fixture.Root.FullName, "--raw-output", "--", "list-windows"]);
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var originalOut = Console.Out;
        var originalError = Console.Error;
        int exitCode;
        try
        {
            Console.SetOut(stdout);
            Console.SetError(stderr);
            exitCode = await parseResult.InvokeAsync(
                parseResult.InvocationConfiguration,
                CancellationToken.None);
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }

        Assert.AreEqual(3, exitCode);
        Assert.AreEqual("focused output", stdout.ToString());
        Assert.AreEqual("focused error", stderr.ToString());
    }

    [TestMethod]
    public async Task Cli_AssessWritesBoundedReceiptUnlessFullOutputIsRequested()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(
            new EnforcementProcessResult(0, """{"AUMID":"Contoso.App"}""", ""),
            new EnforcementProcessResult(0, """{"ProcessId":4242}""", ""));
        await new UwpEnforcementRunner(process).RunAsync(
            fixture.Root,
            new UwpEnforcementOptions());
        var command = new UwpEnforceCommand(process);

        var receipt = await InvokeWithCapturedOutputAsync(
            command.Parse(["assess", fixture.Root.FullName]));
        var compact = JsonNode.Parse(receipt)!.AsObject();
        Assert.IsNull(compact["workflow"]);
        Assert.IsTrue(receipt.Length < 20_000);
        Assert.AreEqual(
            EnforcementStore.StatePath,
            compact["artifacts"]!["state"]!.GetValue<string>());
        Assert.IsNotNull(compact["latest"]!["replay"]);

        var fullOutput = await InvokeWithCapturedOutputAsync(
            command.Parse(["assess", fixture.Root.FullName, "--full"]));
        var full = JsonNode.Parse(fullOutput)!.AsObject();
        Assert.IsNotNull(full["workflow"]);
        Assert.IsTrue(fullOutput.Length > receipt.Length);
    }

    [TestMethod]
    public async Task Ui_RequiresFreshCanonicalReplay()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(
            new EnforcementProcessResult(0, "unused", ""));
        var runner = new UwpEnforcementRunner(process);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            runner.InvokeUiAsync(
                fixture.Root,
                "winapp",
                ["list-windows", "--json"]));

        Assert.AreEqual(0, process.CallCount);
    }

    [TestMethod]
    public async Task Run_RepeatedFailureDoesNotRequireArtificialTargetChanges()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var failure = new EnforcementProcessResult(
            1,
            """{"Error":"same build failure"}""",
            "error CS1002: ; expected");
        var process = new FakeProcessRunner(failure, failure, failure);
        var runner = new UwpEnforcementRunner(process);

        await runner.RunAsync(fixture.Root, new UwpEnforcementOptions());
        await runner.RunAsync(fixture.Root, new UwpEnforcementOptions
        {
            ForceReplay = true
        });
        var snapshot = await runner.RunAsync(
            fixture.Root,
            new UwpEnforcementOptions());

        Assert.AreEqual(3, process.CallCount);
        Assert.AreEqual("build", snapshot.Frontier?.Kind);
    }

    [TestMethod]
    public async Task SyncReport_ClosedFixturePasses()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(
            new EnforcementProcessResult(0, """{"AUMID":"Contoso.App"}""", ""),
            new EnforcementProcessResult(0, """{"ProcessId":4242}""", ""));
        var runner = new UwpEnforcementRunner(process);
        await runner.RunAsync(fixture.Root, new UwpEnforcementOptions());
        await fixture.VerifyStateAsync();

        var snapshot = await UwpEnforcementRunner.SynchronizeReportAsync(
            fixture.Root, TestWindowOwnerResolver.Shared);

        Assert.AreEqual("passed", snapshot.Status);
        Assert.IsNull(snapshot.Frontier);
        var report = JsonSerializer.Deserialize(
            await File.ReadAllTextAsync(fixture.Path("migration-report.json")),
            MigrateJsonContext.Default.MigrationReport)!;
        Assert.AreEqual("state-1", report.Validation.SourceBaseline.States.Single().Id);
        Assert.AreEqual("captured", report.Validation.SourceBaseline.States.Single().Status);
        Assert.AreEqual("passed", report.Validation.TargetReplay.States.Single().Status);
        var plan = await fixture.LoadAsync<StatePlanDocument>(ClosurePlan);
        var sourceTree = plan.States.Single().Source.TreeEvidence;
        var targetTree = plan.States.Single().Target.TreeEvidence;
        Assert.IsNotNull(sourceTree);
        Assert.IsNotNull(targetTree);
        Assert.IsTrue(File.Exists(fixture.Path(sourceTree)));
        Assert.IsTrue(File.Exists(fixture.Path(targetTree)));
        Assert.IsFalse(File.Exists(fixture.Path(".migration-evidence/target/state-1-ui.json")));
    }

    [TestMethod]
    public async Task SyncReport_FinalizesSchema14WithoutLosingTodoData()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var report = await fixture.LoadReportAsync();
        report.SchemaVersion = "1.4";
        report.Todos.Add(new MigrationTodo
        {
            Id = "UWMIG-LEGACY",
            Category = "legacy-fixture",
            Priority = "required",
            Status = "accepted",
            Summary = "Preserve this accepted TODO.",
            Reason = "The schema upgrade must not discard old report data.",
            Locations =
            [
                new()
                {
                    Path = "LegacyPage.xaml.cs",
                    Line = 42
                }
            ]
        });
        await fixture.SaveReportAsync(report);
        await new UwpEnforcementRunner(SuccessfulLaunch()).RunAsync(
            fixture.Root,
            new UwpEnforcementOptions());
        await fixture.VerifyStateAsync();

        var snapshot = await UwpEnforcementRunner.SynchronizeReportAsync(
            fixture.Root, TestWindowOwnerResolver.Shared);

        Assert.AreEqual("passed", snapshot.Status);
        var finalized = await fixture.LoadReportAsync();
        Assert.AreEqual("1.7", finalized.SchemaVersion);
        var legacyTodo = finalized.Todos.Single(todo =>
            todo.Id == "UWMIG-LEGACY");
        Assert.AreEqual("accepted", legacyTodo.Status);
        Assert.AreEqual(
            "The schema upgrade must not discard old report data.",
            legacyTodo.Reason);
        Assert.AreEqual(42, legacyTodo.Locations.Single().Line);
        Assert.IsNotNull(legacyTodo.Guidance);
        Assert.AreEqual(
            "provisional",
            legacyTodo.Guidance.Classification?.Status);
        Assert.IsFalse(
            legacyTodo.Guidance.CandidateStrategiesExhaustive);
        Assert.IsNotEmpty(legacyTodo.Guidance.Facts);
    }

    [TestMethod]
    public async Task SyncReport_VerifiesPendingRequiredTodoOnlyAfterMappedStatesClose()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var report = await fixture.LoadReportAsync();
        report.Todos.Add(new MigrationTodo
        {
            Id = "UWMIG001",
            Category = "app-resources",
            Priority = "required",
            Summary = "Finish app resources.",
            Reason = "The app resource migration requires semantic verification.",
            AffectedStates = ["state-1"],
            Guidance = new MigrationRepairGuidance
            {
                ReasonCode = "app-resources",
                CompletionChecks =
                [
                    new MigrationCompletionCheck
                    {
                        Id = "app-resource-main-name",
                        Summary =
                            "The main state resolves the required resources.",
                        VerificationKind = "surface-check",
                        Target = "state-1",
                        Expected = "passed",
                        AssertionIds =
                        [
                            SurfaceCheckIds.TargetReachable,
                            SurfaceCheckIds.StructureMatch
                        ]
                    }
                ]
            }
        });
        await fixture.SaveReportAsync(report);
        await new UwpEnforcementRunner(SuccessfulLaunch()).RunAsync(
            fixture.Root, new UwpEnforcementOptions());
        await fixture.WriteTargetEvidenceAsync();
        var plan = await fixture.LoadAsync<StatePlanDocument>(
            ".migration-evidence/state-plan.json");
        plan.States[0].Target.Evidence =
        [
            ".migration-evidence/states/state-1/target.png",
            ".migration-evidence/states/state-1/stdout.log"
        ];
        await EnforcementStore.WriteAtomicAsync(
            fixture.Root, ".migration-evidence/state-plan.json", plan);

        var open = await UwpEnforcementRunner.SynchronizeReportAsync(fixture.Root, TestWindowOwnerResolver.Shared);

        Assert.AreEqual("blocked", open.Status);
        Assert.AreEqual(
            "pending",
            (await fixture.LoadReportAsync()).Todos.Single().Status);

        await fixture.VerifyStateAsync();
        var closed = await UwpEnforcementRunner.SynchronizeReportAsync(fixture.Root, TestWindowOwnerResolver.Shared);

        Assert.AreEqual("passed", closed.Status);
        Assert.AreEqual(
            "pending",
            (await fixture.LoadReportAsync()).Todos.Single().Status);
        var assessed = (await TodoExecutionService.AssessAsync(
            fixture.Root, "UWMIG001", TestWindowOwnerResolver.Shared)).Single();
        Assert.IsTrue(assessed.HumanValidationItems.Any(item => item.TodoId == "UWMIG001"));
    }

    [TestMethod]
    public async Task SyncReport_BusinessOnlyTodoDoesNotReopenVerifiedSurfaceParity()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        await new UwpEnforcementRunner(SuccessfulLaunch()).RunAsync(
            fixture.Root, new UwpEnforcementOptions());
        await fixture.VerifyStateAsync();
        var initiallyComplete =
            await UwpEnforcementRunner.SynchronizeReportAsync(fixture.Root, TestWindowOwnerResolver.Shared);
        Assert.AreEqual("complete", initiallyComplete.Disposition?.Kind);

        var report = await fixture.LoadReportAsync();
        report.Todos.Add(new MigrationTodo
        {
            Id = "UWMIG002",
            Category = "activation",
            Priority = "required",
            Summary = "Finish activation behavior.",
            Reason = "The required activation work is not mapped to a surface."
        });
        await fixture.SaveReportAsync(report);

        var reassessed = await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared);
        Assert.AreEqual("passed", reassessed.Status);
        Assert.AreEqual("complete", reassessed.Disposition?.Kind);
        var todo = (await TodoExecutionService.AssessAsync(
            fixture.Root, "UWMIG002", TestWindowOwnerResolver.Shared)).Single();
        Assert.AreEqual("human-validation-required", todo.VerificationStatus);
        Assert.IsNull(todo.HumanValidationItems.Single().StateId);
        Assert.AreEqual(
            "pending",
            (await fixture.LoadReportAsync()).Todos.Single().Status);
    }

    [TestMethod]
    public async Task SyncReport_VerifiesProjectClosureOnlyTodo()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var report = await fixture.LoadReportAsync();
        report.Todos.Add(new MigrationTodo
        {
            Id = "UWMIG-BUILD",
            Category = "project-dependencies",
            Priority = "required",
            Summary = "Complete the target project graph.",
            Reason = "The TODO is proven by project closure.",
            Guidance = new MigrationRepairGuidance
            {
                ReasonCode = "project-closure",
                CompletionChecks =
                [
                    new()
                    {
                        Id = "target-build-passed",
                        Summary = "The current target build passes.",
                        VerificationKind = "build-attestation",
                        Target = "target-build",
                        Expected = "passed"
                    }
                ]
            }
        });
        await fixture.SaveReportAsync(report);
        await new UwpEnforcementRunner(SuccessfulLaunch()).RunAsync(
            fixture.Root,
            new UwpEnforcementOptions());
        await fixture.VerifyStateAsync();

        var snapshot = await UwpEnforcementRunner.SynchronizeReportAsync(
            fixture.Root,
            TestWindowOwnerResolver.Shared);

        Assert.AreEqual("passed", snapshot.Status);
        Assert.AreEqual(
            "verified",
            (await fixture.LoadReportAsync()).Todos.Single().Status);
    }

    [TestMethod]
    public async Task SyncReport_PreservesExistingTerminalTodoStatuses()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var report = await fixture.LoadReportAsync();
        report.Todos.AddRange(
        [
            new MigrationTodo
            {
                Id = "UWMIG001",
                Category = "app-resources",
                Priority = "required",
                Status = "accepted",
                Summary = "Accepted app resource decision.",
                Reason = "The decision was explicitly accepted."
            },
            new MigrationTodo
            {
                Id = "UWMIG003",
                Category = "code",
                Priority = "required",
                Status = "verified",
                Summary = "Verified code migration.",
                Reason = "The code behavior was already verified."
            }
        ]);
        await fixture.SaveReportAsync(report);
        await new UwpEnforcementRunner(SuccessfulLaunch()).RunAsync(
            fixture.Root, new UwpEnforcementOptions());
        await fixture.VerifyStateAsync();

        var snapshot = await UwpEnforcementRunner.SynchronizeReportAsync(
            fixture.Root, TestWindowOwnerResolver.Shared);

        Assert.AreEqual("passed", snapshot.Status);
        var statuses = (await fixture.LoadReportAsync()).Todos
            .ToDictionary(todo => todo.Id, todo => todo.Status);
        Assert.AreEqual("accepted", statuses["UWMIG001"]);
        Assert.AreEqual("verified", statuses["UWMIG003"]);
    }

    [TestMethod]
    [DataRow("source-tree")]
    [DataRow("target-tree")]
    public async Task SyncReport_ReportsMissingOrInvalidEvidenceWithoutDeclaringSuccess(
        string invalidEvidence)
    {
        using var fixture = await RunnerFixture.CreateAsync();
        await new UwpEnforcementRunner(SuccessfulLaunch()).RunAsync(
            fixture.Root, new UwpEnforcementOptions());
        await fixture.VerifyStateAsync();
        if (invalidEvidence == "source-tree")
        {
            File.Delete(fixture.Path(
                ".migration-evidence/states/state-1/source-ui.json"));
        }
        else
        {
            var plan = await fixture.LoadAsync<StatePlanDocument>(".migration-evidence/state-plan.json");
            var rawTree = plan.States[0].Target.Evidence.Single(path => path.EndsWith("/stdout.log", StringComparison.Ordinal) &&
                File.ReadAllText(fixture.Path(path)).Contains("windows", StringComparison.Ordinal));
            await File.WriteAllTextAsync(
                fixture.Path(rawTree),
                """{"success":true,"message":"The action completed."}""");
        }

        var synchronized = await UwpEnforcementRunner.SynchronizeReportAsync(fixture.Root, TestWindowOwnerResolver.Shared);
        if (invalidEvidence == "source-tree")
        {
            Assert.AreEqual("passed", synchronized.Status);
            Assert.IsTrue(synchronized.StateVerifications.Single().IsReachable);
            return;
        }
        Assert.AreEqual("blocked", synchronized.Status);
        Assert.AreEqual("unverified", synchronized.StateVerifications.Single().Level);
        Assert.AreEqual("unverified", (await fixture.LoadReportAsync()).Validation.ParityStatus);
        Assert.IsFalse(File.Exists(fixture.Path(".migration-evidence/target/state-1-ui.json")));
    }

    [TestMethod]
    public async Task SyncReport_ReportsOutOfRootEvidenceWithoutReadingOrBlessingIt()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        await new UwpEnforcementRunner(SuccessfulLaunch()).RunAsync(
            fixture.Root, new UwpEnforcementOptions());
        await fixture.VerifyStateAsync();
        var plan = await fixture.LoadAsync<StatePlanDocument>(
            ".migration-evidence/state-plan.json");
        plan.States[0].Source.Evidence[0] = "../outside.json";
        plan.States[0].Source.TreeEvidence = "../outside.json";
        await EnforcementStore.WriteAtomicAsync(
            fixture.Root, ".migration-evidence/state-plan.json", plan);

        var synchronized = await UwpEnforcementRunner.SynchronizeReportAsync(fixture.Root, TestWindowOwnerResolver.Shared);
        Assert.AreEqual("passed", synchronized.Status);
        Assert.IsTrue(synchronized.StateVerifications.Single().IsReachable);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            UwpComparisonService.CompareAsync(fixture.Root, "../outside.json", plan.States[0].Target.TreeEvidence!));
        var report = await fixture.LoadReportAsync();
        Assert.AreEqual("unverified", report.Validation.ParityStatus);
        Assert.IsFalse(File.Exists(fixture.Path(".migration-evidence/target/state-1-ui.json")));
    }

    [TestMethod]
    public async Task Assess_AcceptsObjectValidationStatesFromSemanticSnapshot()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var reportPath = fixture.Path("migration-report.json");
        var report = JsonNode.Parse(await File.ReadAllTextAsync(reportPath))!.AsObject();
        report["validation"]!["sourceBaseline"]!["status"] = "captured";
        report["validation"]!["sourceBaseline"]!["states"] = new JsonArray(
            new JsonObject
            {
                ["id"] = "state-1",
                ["status"] = "captured"
            });
        report["validation"]!["targetReplay"]!["states"] = new JsonArray(
            new JsonObject
            {
                ["id"] = "state-1",
                ["status"] = "unverified",
                ["reason"] = "A fresh runner-controlled replay is required."
            });
        await File.WriteAllTextAsync(reportPath, report.ToJsonString());

        var snapshot = await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared);

        Assert.AreEqual(WorkflowStage.MechanicalStabilization, snapshot.Stage);
        Assert.AreEqual("build", snapshot.Frontier?.Kind);
    }

    [TestMethod]
    public async Task SyncReport_RejectsParseableInvalidStatePlan()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var plan = await fixture.LoadAsync<StatePlanDocument>(
            ".migration-evidence/state-plan.json");
        plan.States[0].SourceDefinitions.Clear();
        await EnforcementStore.WriteAtomicAsync(
            fixture.Root,
            ".migration-evidence/state-plan.json",
            plan);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            UwpEnforcementRunner.SynchronizeReportAsync(fixture.Root, TestWindowOwnerResolver.Shared));
    }

    [TestMethod]
    public async Task Assess_InvalidStatePlanJsonFailsClosed()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        await File.WriteAllTextAsync(
            fixture.Path(".migration-evidence/state-plan.json"),
            "{");

        var snapshot = await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared);

        Assert.AreEqual("state-plan", snapshot.Frontier?.Kind);
    }

    [TestMethod]
    public async Task Assess_InvalidAttestationDoesNotCreateReplacementHistory()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        await EnforcementStore.WriteTextAtomicAsync(
            fixture.Root,
            EnforcementStore.BuildAttestationPath,
            "{");

        var snapshot = await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared);

        Assert.AreEqual("evidence", snapshot.Frontier?.Kind);
        Assert.IsFalse(File.Exists(
            fixture.Path(EnforcementStore.StatePath)));
        Assert.IsFalse(File.Exists(fixture.Path(EnforcementStore.ProgressPath)));
        Assert.AreEqual("{", await File.ReadAllTextAsync(fixture.Path(EnforcementStore.BuildAttestationPath)));
    }

    [TestMethod]
    public async Task Assess_MissingReportDoesNotMutateTarget()
    {
        var target = TestDirectories.Create(
            "enforcement-missing-report-");
        try
        {
            await Assert.ThrowsExactlyAsync<FileNotFoundException>(() =>
                UwpEnforcementRunner.AssessAsync(target, TestWindowOwnerResolver.Shared));

            Assert.IsFalse(Directory.Exists(System.IO.Path.Combine(
                target.FullName,
                ".migration-evidence")));
        }
        finally
        {
            target.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void WinAppParser_RejectsCamelCaseContract()
    {
        var parsed = WinAppRunResultParser.Parse(
            """{"processId":42,"error":"failed"}""");

        Assert.IsTrue(parsed.Structured);
        Assert.IsNull(parsed.ProcessId);
        Assert.IsNull(parsed.Error);
    }

    private static async Task<string> InvokeWithCapturedOutputAsync(
        ParseResult parseResult)
    {
        using var writer = new StringWriter();
        var original = Console.Out;
        try
        {
            Console.SetOut(writer);
            await parseResult.InvokeAsync(
                parseResult.InvocationConfiguration,
                CancellationToken.None);
        }
        finally
        {
            Console.SetOut(original);
        }
        return writer.ToString();
    }

    private sealed class FakeProcessRunner(
        params EnforcementProcessResult[] results)
        : IEnforcementProcessRunner, IWindowOwnerResolver
    {
        private readonly Queue<EnforcementProcessResult> _results =
            new(results);

        internal int CallCount { get; private set; }
        internal List<string[]> Calls { get; } = [];
        internal List<string[]> ScreenshotCalls { get; } = [];
        internal bool SaveComparisonScreenshots { get; set; }
        internal byte[]? ComparisonScreenshotContent { get; set; }

        public bool TryGetProcessId(long windowHandle, out int processId)
        {
            processId = windowHandle == TestWindowOwnerResolver.WindowHandle ? 4242 : 0;
            return processId > 0;
        }

        public bool TryGetProcessIdentity(int processId, out ProcessIdentity identity)
        {
            identity = new ProcessIdentity(processId, TestWindowOwnerResolver.ProcessStartedAt);
            return processId > 0;
        }

        public Task<EnforcementProcessResult> RunAsync(
            string fileName,
            DirectoryInfo workingDirectory,
            IReadOnlyList<string> arguments,
            CancellationToken cancellationToken = default)
        {
            if (arguments.Count > 1 && arguments[1] == "screenshot" && arguments[^2] == "-o" &&
                arguments[^1].EndsWith("comparison.png", StringComparison.Ordinal))
            {
                ScreenshotCalls.Add([.. arguments]);
                if (SaveComparisonScreenshots)
                    File.WriteAllBytes(arguments[^1], ComparisonScreenshotContent ?? PngTestData.Create());
                return Task.FromResult(new EnforcementProcessResult(
                    SaveComparisonScreenshots ? 0 : 1, "", "Optional screenshot unavailable."));
            }
            CallCount++;
            Calls.Add([.. arguments]);
            return Task.FromResult(_results.Dequeue());
        }
    }

    private sealed class RunnerFixture : IDisposable
    {
        private RunnerFixture(DirectoryInfo root, string projectPath)
        {
            Root = root;
            ProjectPath = projectPath;
        }

        internal DirectoryInfo Root { get; }
        internal string ProjectPath { get; }
        internal StatePlanDocument RequiredPlan { get; private set; } = null!;
        internal RequiredStateContractDocument RequiredContract { get; private set; } = null!;

        internal static async Task<RunnerFixture> CreateAsync(
            bool analyzer = true, bool unstarted = false)
        {
            var root = TestDirectories.Create("enforcement-runner-");
            var projectPath = System.IO.Path.Combine(
                root.FullName,
                "Target.csproj");
            var analyzerReference = analyzer
                ? """
                  <ItemGroup>
                    <PackageReference Include="Microsoft.Windows.SDK.BuildTools.WinUIAnalyzer"
                                      Version="1.0.0"
                                      PrivateAssets="all" />
                  </ItemGroup>
                  """
                : "";
            await File.WriteAllTextAsync(
                projectPath,
                $"""
                 <Project Sdk="Microsoft.NET.Sdk">
                   <PropertyGroup><TargetFramework>net10.0-windows10.0.19041.0</TargetFramework></PropertyGroup>
                   {analyzerReference}
                 </Project>
                 """);
            await File.WriteAllTextAsync(
                System.IO.Path.Combine(
                    root.FullName,
                    "MainPage.xaml"),
                """
                <Page xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" />
                """);
            var report = new MigrationReport
            {
                Source = new MigrationProject
                {
                    Root = root.FullName,
                    ProjectFile = "Source.csproj"
                },
                Target = new MigrationProject
                {
                    Root = root.FullName,
                    ProjectFile = "Target.csproj"
                }
            };
            report.MechanicalVerification.Status = "passed";
            if (!unstarted)
            {
                await EnforcementStore.WriteTextAtomicAsync(
                    root,
                    ".migration-evidence/states/state-1/source-ui.json",
                    """{"windows":[{"elements":[{"type":"Window","automationId":"main","name":"Ready","isOffscreen":false}]}]}""");
            }
            await File.WriteAllTextAsync(
                System.IO.Path.Combine(root.FullName, "migration-report.json"),
                JsonSerializer.Serialize(
                    report,
                    MigrateJsonContext.Default.MigrationReport));
            await EnforcementStore.WriteAtomicAsync(
                root,
                report.Validation.StatePlan,
                new StatePlanDocument
                {
                    States =
                    [
                        new()
                        {
                            Id = "state-1",
                            Kind = "page",
                            SourceDefinitions = ["MainPage.xaml"],
                            TargetIdentity = [new() { Type = "Window", AutomationId = "main" }],
                            Verification = new StateVerificationContract
                            {
                                TreeProbeIndex = 0
                            },
                            Source = new StateObservation
                            {
                                Status = unstarted ? "not-run" : "captured",
                                Evidence = unstarted ? [] :
                                [
                                    ".migration-evidence/states/state-1/source-ui.json"
                                ],
                                TreeEvidence = unstarted
                                    ? null
                                    : ".migration-evidence/states/state-1/source-ui.json"
                            },
                            Target = new StateObservation
                            {
                                Status = "unverified",
                                Reason = "Target behavior has not been observed."
                            },
                            Comparison = new StateComparison
                            {
                                Status = "unverified",
                                Reason = "No comparable source state exists."
                            }
                        }
                    ]
                });
            var (initialPlan, _) = await EnforcementStore.TryLoadAsync<StatePlanDocument>(root, report.Validation.StatePlan);
            if (!unstarted) ContractTestAuthority.Prepare(root, initialPlan!);
            await EnforcementStore.WriteAtomicAsync(root, report.Validation.StatePlan, initialPlan);
            return new RunnerFixture(root, projectPath);
        }

        internal static async Task<RunnerFixture> CreateRequiredAsync(
            bool observeSource = false)
        {
            var fixture = await CreateAsync(unstarted: true);
            try
            {
                fixture.RequiredPlan = await NewRequiredPlanAsync(fixture);
                ContractTestAuthority.Prepare(fixture.Root, fixture.RequiredPlan);
                fixture.RequiredContract = await fixture.LoadAsync<RequiredStateContractDocument>(RequiredStateContracts.Path);
                if (observeSource)
                {
                    await ObserveSourceAsync(fixture, fixture.RequiredPlan);
                }
                return fixture;
            }
            catch
            {
                fixture.Dispose();
                throw;
            }
        }

        internal Task<EnforcementSnapshot> RunTargetAsync() =>
            new UwpEnforcementRunner(SuccessfulLaunch())
                .RunAsync(Root, new UwpEnforcementOptions());

        internal async Task VerifyStateAsync()
        {
            await WriteTargetEvidenceAsync();
            const string intent = ".migration-evidence/state-closure-intent.json";
            var replay = await LoadAsync<ReplayAttestation>(EnforcementStore.ReplayAttestationPath);
            var runner = new UwpEnforcementRunner(new EvidenceProcessRunner(this),
                windowOwnerResolver: new TestWindowOwnerResolver(replay.ProcessId!.Value));
            await EnforcementStore.WriteTextAtomicAsync(Root, intent,
                JsonSerializer.Serialize(new { stateId = "state-1", replayAttestationId = replay.Id }));
            var inspect = await runner.InvokeUiAsync(Root, "winapp", ["inspect", "--json", "-w", "42"], [intent], "state-1");
            await UwpEnforcementRunner.RecordSurfaceAsync(
                Root,
                new TestWindowOwnerResolver(replay.ProcessId!.Value),
                "state-1",
                [inspect.ArtifactPath]);
        }

        internal async Task WriteTargetEvidenceAsync()
        {
            await WritePngAsync(Path(
                ".migration-evidence/states/state-1/target.png"));
            await File.WriteAllTextAsync(
                Path(".migration-evidence/states/state-1/action.log"),
                """{"success":true,"message":"The action completed."}""");
            await File.WriteAllTextAsync(
                Path(".migration-evidence/states/state-1/stdout.log"),
                """{"windows":[{"elements":[{"type":"Window","automationId":"main","name":"Ready","isOffscreen":false}]}]}""");
        }

        internal async Task<MigrationReport> LoadReportAsync() =>
            JsonSerializer.Deserialize(
                await File.ReadAllTextAsync(Path("migration-report.json")),
                MigrateJsonContext.Default.MigrationReport)!;

        internal async Task SaveReportAsync(MigrationReport report)
        {
            MigrationReportStore.NormalizeForWrite(report);
            await File.WriteAllTextAsync(
                Path("migration-report.json"),
                JsonSerializer.Serialize(
                    report,
                    MigrateJsonContext.Default.MigrationReport));
        }

        internal string Path(string relativePath) =>
            System.IO.Path.Combine(
                Root.FullName,
                relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));

        internal async Task<T> LoadAsync<T>(string relativePath)
            where T : class
        {
            var (value, error) = await EnforcementStore.TryLoadAsync<T>(
                Root,
                relativePath);
            Assert.IsNull(error);
            return value!;
        }

        private static async Task WritePngAsync(string path)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(
                path,
                PngTestData.Create());
        }

        private sealed class EvidenceProcessRunner(RunnerFixture fixture) : IEnforcementProcessRunner
        {
            public async Task<EnforcementProcessResult> RunAsync(
                string fileName, DirectoryInfo workingDirectory, IReadOnlyList<string> arguments,
                CancellationToken cancellationToken = default)
            {
                if (arguments[1] == "screenshot")
                {
                    await WritePngAsync(fixture.Path(".migration-evidence/states/state-1/target.png"));
                    return new EnforcementProcessResult(0, """{"success":true}""", "");
                }
                return new EnforcementProcessResult(0,
                    await File.ReadAllTextAsync(fixture.Path(".migration-evidence/states/state-1/stdout.log"), cancellationToken), "");
            }
        }

        public void Dispose() => TestDirectories.Delete(Root);
    }
}
