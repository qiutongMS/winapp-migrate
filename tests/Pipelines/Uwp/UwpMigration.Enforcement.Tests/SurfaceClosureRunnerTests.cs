// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Text.Json;
using WinAppMigration.Cli.Pipelines.Uwp;
using WinAppMigration.Enforcement;
using UwpMigration.Contracts;

namespace UwpMigration.Enforcement.Tests;

public sealed partial class RunnerAcceptanceTests
{
    private const string ClosureTree =
        """{"windows":[{"elements":[{"type":"Window","automationId":"main","name":"Ready","isOffscreen":false}]}]}""";
    private const string ClosurePlan =
        ".migration-evidence/state-plan.json";

    [TestMethod]
    public async Task SurfaceClosure_CliFinalizesOriginalEvidenceWithoutMirrors()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var process = new FakeProcessRunner(
            BuildSuccess(),
            ReplaySuccess(),
            new EnforcementProcessResult(0, ClosureTree, ""));
        var runner = new UwpEnforcementRunner(process);
        await runner.RunAsync(
            fixture.Root,
            new UwpEnforcementOptions());
        var command =
            new UwpEnforceCommand(
                process,
                new TestWindowOwnerResolver(4242));
        var probe = await runner.InvokeUiAsync(
            fixture.Root,
            "winapp",
            ["inspect", "--json", "-w", "42"],
            [],
            "state-1");
        var recorded = command.Parse(
            [
                "record-surface",
                fixture.Root.FullName,
                "--surface",
                "state-1",
                "--probe",
                probe.ArtifactPath
            ]);
        Assert.AreEqual(
            0,
            await recorded.InvokeAsync(
                recorded.InvocationConfiguration,
                CancellationToken.None));
        var recordedSnapshot =
            await UwpEnforcementRunner.AssessAsync(
                fixture.Root,
                TestWindowOwnerResolver.Shared);
        Assert.AreEqual(
            "passed",
            recordedSnapshot.Gates.Single(gate =>
                gate.Id == "state-closure").Status);
        var completed =
            await UwpEnforcementRunner.SynchronizeReportAsync(
                fixture.Root,
                TestWindowOwnerResolver.Shared);
        Assert.AreEqual("complete", completed.Disposition?.Kind,
            JsonSerializer.Serialize(completed.Gates, EnforcementStore.JsonOptions));
        Assert.AreEqual(ClosureTree, await File.ReadAllTextAsync(fixture.Path(probe.StandardOutputPath)));
        Assert.IsFalse(File.Exists(fixture.Path(".migration-evidence/target/state-1-ui.json")));
        Assert.IsFalse(
            File.Exists(
                fixture.Path(
                    ".migration-evidence/target/state-1.png")));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task SurfaceClosure_FinalizesReachabilityWithoutDeclaringDiagnosticParity(bool unsupportedHost)
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var tree = unsupportedHost
            ? """
              {"windows":[{"elements":[{"type":"Window","automationId":"main","name":"Ready","isOffscreen":false,"className":"WinUIDesktopWin32WindowClass","children":[
                {"type":"Pane","className":"Microsoft.UI.Content.DesktopChildSiteBridge","children":[
                  {"type":"Pane","className":"InputSiteWindowClass","children":[{"type":"Text","name":"Ready"}]}]}
              ]}]}]}
              """
            : ClosureTree.Replace("Ready", "Changed", StringComparison.Ordinal);
        var probe = await CaptureClosureProbeAsync(fixture, new EnforcementProcessResult(0, tree, ""));
        await UwpEnforcementRunner.RecordSurfaceAsync(
            fixture.Root, TestWindowOwnerResolver.Shared, "state-1", [probe.ArtifactPath]);

        var strict = new UwpEnforceCommand(new FakeProcessRunner(), TestWindowOwnerResolver.Shared)
            .Parse(["finalize", fixture.Root.FullName, "--strict"]);
        Assert.AreEqual(0, await strict.InvokeAsync(strict.InvocationConfiguration, CancellationToken.None));
        var synchronized = await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared);

        Assert.AreEqual("passed", synchronized.Status);
        Assert.AreEqual("complete", synchronized.Disposition?.Kind);
        Assert.AreEqual("passed", synchronized.Gates.Single(gate => gate.Id == "report-sync").Status);
        Assert.AreEqual("passed", synchronized.Gates.Single(gate => gate.Id == "state-closure").Status);
        Assert.AreEqual("passed", synchronized.Gates.Single(gate => gate.Id == "report-closure").Status);
        Assert.AreEqual(
            SurfaceVerificationResult.Reachable,
            synchronized.StateVerifications.Single().Result);
        var report = await fixture.LoadReportAsync();
        Assert.AreEqual("captured", report.Validation.SourceBaseline.Status);
        Assert.AreEqual("passed", report.Validation.TargetReplay.Status);
        Assert.AreEqual("unverified", report.Validation.ParityStatus);
        Assert.AreEqual(tree, await File.ReadAllTextAsync(fixture.Path(probe.StandardOutputPath)));

    }

    [TestMethod]
    public async Task SurfaceClosure_CampaignPreservesIndependentSurfacesAcrossAuthenticatedReplays()
    {
        using var fixture = await CreateCampaignFixtureAsync(2);
        await fixture.RunTargetAsync();
        var first = await CaptureCampaignSurfaceAsync(fixture, "state-1", ClosureTree);
        Assert.AreEqual(SurfaceVerificationResult.Reachable,
            first.StateVerifications.Single(item => item.Id == "state-1").Result);
        var firstReplay = first.Replay!.Id;
        var resolver = new TestWindowOwnerResolver(5252,
            startedAt: TestWindowOwnerResolver.ProcessStartedAt.AddDays(1));
        var replayRunner = new UwpEnforcementRunner(new FakeProcessRunner(
            ReplaySuccess() with { Output = ReplaySuccess().Output.Replace("4242", "5252", StringComparison.Ordinal) }),
            windowOwnerResolver: resolver);
        var relaunched = await replayRunner.RunAsync(fixture.Root, new UwpEnforcementOptions { ForceReplay = true });
        Assert.AreNotEqual(firstReplay, relaunched.Replay!.Id);
        Assert.AreEqual(SurfaceVerificationResult.Reachable,
            relaunched.StateVerifications.Single(item => item.Id == "state-1").Result);
        var second = await CaptureCampaignSurfaceAsync(fixture, "state-2", ClosureTree, resolver);
        Assert.IsTrue(second.StateVerifications.All(item => item.Result == SurfaceVerificationResult.Reachable));
        var observedAgain = await UwpEnforcementRunner.AssessAsync(fixture.Root, resolver);
        var completed = await UwpEnforcementRunner.SynchronizeReportAsync(fixture.Root, resolver);
        Assert.AreEqual("complete", completed.Disposition?.Kind,
            JsonSerializer.Serialize(completed.Gates, EnforcementStore.JsonOptions));
        Assert.IsTrue(completed.Gates.All(gate => gate.Status == "passed"));
    }

    [TestMethod]
    [DataRow("2.0")]
    [DataRow("3.0")]
    public async Task SurfaceClosure_UnsupportedSchemaIsRejectedBeforeProbeDerivation(string schema)
    {
        using var fixture = await RunnerFixture.CreateAsync();
        await fixture.RunTargetAsync();
        await fixture.VerifyStateAsync();
        var path = StateClosureProtocol.AttestationPath("state-1");
        var proof = await fixture.LoadAsync<StateClosureAttestation>(path);
        proof.SchemaVersion = schema;
        proof.Probes = ["missing-legacy-probe.json"];
        StateClosureSeal.Sign(proof);
        await EnforcementStore.WriteAtomicAsync(fixture.Root, path, proof);

        var snapshot = await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared);
        var surface = snapshot.StateVerifications.Single();
        Assert.AreEqual("unverified", surface.Level);
        StringAssert.Contains(surface.Reason, $"Unsupported surface closure attestation schema {schema}");
    }

    [TestMethod]
    public async Task SurfaceClosure_CampaignFinalizesVerifiedStaleUnsupportedAndMissingResultsHonestly()
    {
        using var fixture = await CreateCampaignFixtureAsync(4);
        await fixture.RunTargetAsync();
        await CaptureCampaignSurfaceAsync(fixture, "state-1", ClosureTree);
        await CaptureCampaignSurfaceAsync(fixture, "state-3", ClosureTree);
        var legacyPath = StateClosureProtocol.AttestationPath("state-3");
        var legacy = await fixture.LoadAsync<StateClosureAttestation>(legacyPath);
        legacy.SchemaVersion = "2.0";
        legacy.ComparisonRules = null;
        StateClosureSeal.Sign(legacy);
        await EnforcementStore.WriteAtomicAsync(fixture.Root, legacyPath, legacy);
        await new UwpEnforcementRunner(new FakeProcessRunner(ReplaySuccess()))
            .RunAsync(fixture.Root, new UwpEnforcementOptions { ForceReplay = true });
        const string unsupported = """
            {"windows":[{"elements":[{"type":"Window","automationId":"main","name":"Ready","isOffscreen":false,
            "className":"WinUIDesktopWin32WindowClass","children":[{"type":"Pane","className":"UnknownNativeHost",
            "children":[{"type":"Text","name":"Ready"}]}]}]}]}
            """;
        var recorded = await CaptureCampaignSurfaceAsync(fixture, "state-2", unsupported);
        Assert.AreEqual(SurfaceVerificationResult.Reachable,
            recorded.StateVerifications.Single(item => item.Id == "state-2").Result);
        var synchronized = await UwpEnforcementRunner.SynchronizeReportAsync(fixture.Root, TestWindowOwnerResolver.Shared);
        Assert.AreEqual("passed", synchronized.Gates.Single(gate => gate.Id == "report-sync").Status);
        Assert.AreEqual("needs-work", synchronized.Completion!.Outcome);
        CollectionAssert.AreEquivalent(new[] { "state-3", "state-4" }, synchronized.Completion.ActionableSurfaceIds.ToArray());
        Assert.IsEmpty(synchronized.Completion.ToolBlockedSurfaceIds);
        var report = await fixture.LoadReportAsync();
        Assert.AreEqual("unverified", report.Validation.ParityStatus);
        CollectionAssert.AreEqual(new[] { "passed", "passed", "unverified", "not-run" },
            report.Validation.TargetReplay.States.Select(state => state.Status).ToArray());
        Assert.IsFalse(File.Exists(fixture.Path(".migration-evidence/target/state-3-ui.json")));
        var strict = new UwpEnforceCommand(new FakeProcessRunner(), TestWindowOwnerResolver.Shared)
            .Parse(["finalize", fixture.Root.FullName, "--strict"]);
        Assert.AreNotEqual(0, await strict.InvokeAsync(strict.InvocationConfiguration, CancellationToken.None));
    }

    [TestMethod]
    [DataRow("archive")]
    [DataRow("raw-output")]
    [DataRow("source")]
    [DataRow("target-rules")]
    [DataRow("inputs")]
    [DataRow("target")]
    public async Task SurfaceClosure_CampaignRejectsChangedOrUntrustedEvidence(string change)
    {
        using var fixture = await CreateCampaignFixtureAsync(2);
        await fixture.RunTargetAsync();
        var recorded = await CaptureCampaignSurfaceAsync(fixture, "state-1", ClosureTree);
        var path = StateClosureProtocol.AttestationPath("state-1");
        var proof = await fixture.LoadAsync<StateClosureAttestation>(path);
        if (change == "archive")
            await File.AppendAllTextAsync(fixture.Path(CanonicalAttestationTrust.ReplayArchivePath(recorded.Replay!.Id)), " ");
        else if (change == "raw-output")
            await File.AppendAllTextAsync(fixture.Path(proof.TargetTreeEvidence!), " ");
        else if (change == "source")
        {
            var plan = await fixture.LoadAsync<StatePlanDocument>(ClosurePlan);
            await File.AppendAllTextAsync(fixture.Path(plan.States[0].Source.TreeEvidence!), " ");
        }
        else if (change == "target-rules")
        {
            proof.TargetRules = "another-target-validator";
            StateClosureSeal.Sign(proof);
            await EnforcementStore.WriteAtomicAsync(fixture.Root, path, proof);
        }
        else if (change == "inputs")
        {
            await new UwpEnforcementRunner(new FakeProcessRunner(BuildSuccess(), ReplaySuccess()))
                .RunAsync(fixture.Root, new UwpEnforcementOptions { ForceReplay = true, Architecture = "x86" });
        }
        else
            await File.AppendAllTextAsync(fixture.Path("MainPage.xaml"), "\n");
        var assessed = await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared);
        if (change == "source")
        {
            Assert.IsTrue(assessed.StateVerifications.Single(item => item.Id == "state-1").IsReachable);
            return;
        }
        Assert.AreEqual("unverified", assessed.StateVerifications.Single(item => item.Id == "state-1").Level);
        Assert.AreNotEqual("passed", assessed.Gates.Single(gate => gate.Id == "state-closure").Status);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task SurfaceClosure_NestedUnsupportedComparisonHasConsistentHandoffsAndRetryPolicy(bool applicationDifference)
    {
        var (source, target) = SurfaceTreeComparisonTests.NavigationViewTrees();
        source["windows"]![0]!["elements"]![0]!["automationId"] = "main";
        target["windows"]![0]!["elements"]![0]!["automationId"] = "main";
        target["windows"]![0]!["elements"]![0]!["children"]![0]!["children"]![0]!["children"]![0]!["children"]![1]!["automationId"] =
            "UnrecognizedScroll";
        if (applicationDifference)
            target["windows"]![0]!["elements"]![0]!["name"] = "Changed application name";
        using var fixture = await CreateCampaignFixtureAsync(1, source.ToJsonString());
        await fixture.RunTargetAsync();
        var recorded = await CaptureCampaignSurfaceAsync(fixture, "state-1", target.ToJsonString());
        Assert.AreEqual(SurfaceVerificationResult.Reachable,
            recorded.StateVerifications.Single().Result);
        var plan = await fixture.LoadAsync<StatePlanDocument>(ClosurePlan);
        var comparison = await UwpComparisonService.CompareAsync(fixture.Root,
            plan.States[0].Source.TreeEvidence!, plan.States[0].Target.TreeEvidence!);
        Assert.IsFalse(comparison.Matches);
        Assert.IsTrue(comparison.Diagnostics.Any(item => item.RepairOwner == (applicationDifference ? "application" : "tool")));
        var finalized = await UwpEnforcementRunner.SynchronizeReportAsync(fixture.Root, TestWindowOwnerResolver.Shared);
        Assert.AreEqual("complete", finalized.Disposition?.Kind);
        Assert.IsTrue(finalized.Disposition!.Terminal);
        Assert.IsFalse(finalized.Disposition.Retryable);
        if (!applicationDifference)
        {
            var process = new FakeProcessRunner();
            var complete = await new UwpEnforcementRunner(process)
                .RunAsync(fixture.Root, new UwpEnforcementOptions { ForceReplay = true });
            Assert.AreEqual("complete", complete.Disposition!.Kind);
            Assert.AreEqual(0, process.CallCount);
            await File.AppendAllTextAsync(fixture.Path("MainPage.xaml"), "\n");
            var reopened = await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared);
            Assert.AreEqual("continue", reopened.Disposition?.Kind);
            Assert.IsTrue(reopened.Disposition!.AllowedOperations.Contains(WorkflowOperation.Build));
        }
    }

    private static async Task<RunnerFixture> CreateCampaignFixtureAsync(int count, string? sourceTree = null)
    {
        var fixture = await RunnerFixture.CreateAsync(unstarted: true);
        var plan = await NewRequiredPlanAsync(fixture);
        for (var index = 2; index <= count; index++)
        {
            var definition = $"Page{index}.xaml";
            await File.WriteAllTextAsync(fixture.Path(definition),
                """<Page xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" />""");
            plan.States.Add(new MigrationState
            {
                Id = $"state-{index}",
                SourceDefinitions = [definition],
                TargetIdentity = [new() { Type = "Window", AutomationId = "main" }],
                Verification = new StateVerificationContract { TreeProbeIndex = 0 },
                Source = new StateObservation { Status = "not-run" },
                Target = new StateObservation { Status = "not-run" },
                Comparison = new StateComparison { Status = "not-run" }
            });
        }
        await EnforcementStore.WriteAtomicAsync(fixture.Root, ClosurePlan, plan);
        await UwpEnforcementRunner.SealContractAsync(fixture.Root);
        foreach (var state in plan.States)
        {
            var source = $".migration-evidence/states/{state.Id}/source-ui.json";
            await EnforcementStore.WriteTextAtomicAsync(fixture.Root, source, sourceTree ?? ClosureTree);
            state.Source = new StateObservation { Status = "captured", Evidence = [source], TreeEvidence = source };
            await SourceNavigationContracts.EstablishAsync(fixture.Root, state, "fixture-source",
                state.Source.Evidence, DateTimeOffset.UtcNow, default);
        }
        await EnforcementStore.WriteAtomicAsync(fixture.Root, ClosurePlan, plan);
        return fixture;
    }

    private static async Task<EnforcementSnapshot> CaptureCampaignSurfaceAsync(
        RunnerFixture fixture, string stateId, string tree, IWindowOwnerResolver? resolver = null)
    {
        resolver ??= TestWindowOwnerResolver.Shared;
        var probe = await new UwpEnforcementRunner(new FakeProcessRunner(new EnforcementProcessResult(0, tree, "")),
            windowOwnerResolver: resolver).InvokeUiAsync(
                fixture.Root, "winapp", ["inspect", "--json", "-w", "42"], [], stateId);
        return await UwpEnforcementRunner.RecordSurfaceAsync(
            fixture.Root, resolver, stateId, [probe.ArtifactPath]);
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task SurfaceClosure_LockContentionReturnsARetryableStructuredError()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        await using var held = await EnforcementStore.AcquireLockAsync(fixture.Root);
        var command = new UwpEnforceCommand(new FakeProcessRunner(), TestWindowOwnerResolver.Shared)
            .Parse(["assess", fixture.Root.FullName]);
        var original = Console.Out;
        using var writer = new StringWriter();
        try
        {
            Console.SetOut(writer);
            Assert.AreEqual(1, await command.InvokeAsync(command.InvocationConfiguration, CancellationToken.None));
        }
        finally { Console.SetOut(original); }
        using var json = JsonDocument.Parse(writer.ToString());
        Assert.AreEqual("enforcement-busy", json.RootElement.GetProperty("errorCode").GetString());
        Assert.IsTrue(json.RootElement.GetProperty("retryable").GetBoolean());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task SurfaceClosure_WindowsProbePathsRetainCanonicalEvidence(bool dotPrefix)
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var probe = await CaptureClosureProbeAsync(fixture);
        var windowsPath = (dotPrefix ? ".\\" : "") + probe.ArtifactPath.Replace('/', '\\');
        await UwpEnforcementRunner.RecordSurfaceAsync(
            fixture.Root, TestWindowOwnerResolver.Shared, "state-1", [windowsPath]);
        var proof = await fixture.LoadAsync<StateClosureAttestation>(
            StateClosureProtocol.AttestationPath("state-1"));
        Assert.AreEqual(probe.ArtifactPath, proof.Probes.Single());
        Assert.AreEqual(probe.StandardOutputPath, proof.TargetTreeEvidence);
        Assert.IsTrue(StateClosureSeal.Verify(proof));
        Assert.AreEqual("passed",
            (await UwpEnforcementRunner.SynchronizeReportAsync(fixture.Root, TestWindowOwnerResolver.Shared)).Status);
    }

    [TestMethod]
    public async Task SurfaceClosure_ProbePathAliasesCannotBypassDuplicateOrContainmentChecks()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var probe = await CaptureClosureProbeAsync(fixture);
        foreach (var paths in new[]
        {
            new[] { probe.ArtifactPath, probe.ArtifactPath.Replace('/', '\\') },
            new[] { "..\\" + probe.ArtifactPath.Replace('/', '\\') },
            new[] { fixture.Path(probe.ArtifactPath) }
        })
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
                UwpEnforcementRunner.RecordSurfaceAsync(
                    fixture.Root, TestWindowOwnerResolver.Shared, "state-1", paths));
    }

    [TestMethod]
    [DataRow("fingerprint")]
    [DataRow("replay")]
    [DataRow("state")]
    [DataRow("modified-output")]
    [DataRow("duplicate")]
    public async Task SurfaceClosure_RejectsUntrustedOrStaleProbes(
        string invalid)
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var probe = await CaptureClosureProbeAsync(fixture);
        var path = probe.ArtifactPath;
        if (invalid == "fingerprint")
            probe.TargetFingerprint = "wrong";
        if (invalid == "replay")
            probe.ReplayAttestationId = "wrong";
        if (invalid == "state")
            probe.StateId = "another-surface";
        if (invalid == "modified-output")
        {
            await File.WriteAllTextAsync(
                fixture.Path(probe.StandardOutputPath),
                ClosureTree + " ");
        }
        if (invalid is "fingerprint" or "replay" or "state")
        {
            await EnforcementStore.WriteAtomicAsync(
                fixture.Root,
                path,
                probe);
        }

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            UwpEnforcementRunner.RecordSurfaceAsync(
                fixture.Root,
                TestWindowOwnerResolver.Shared,
                "state-1",
                invalid == "duplicate"
                    ? [path, path]
                    : [path]));
    }

    [TestMethod]
    [DataRow("structured-failure")]
    [DataRow("text")]
    [DataRow("empty-tree")]
    [DataRow("duplicate-json-keys")]
    public async Task SurfaceClosure_UnsupportedTreeEvidenceIsInconclusive(
        string invalid)
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var output = invalid switch
        {
            "structured-failure" =>
                """{"success":false,"windows":[]}""",
            "text" => "passed verified true",
            "empty-tree" => """{"windows":[]}""",
            "duplicate-json-keys" =>
                """{"elements":[],"elements":[{"type":"Window"}]}""",
            _ => ClosureTree
        };
        var probe = await CaptureClosureProbeAsync(
            fixture,
            new EnforcementProcessResult(0, output, ""));

        if (invalid == "structured-failure")
        {
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
                UwpEnforcementRunner.RecordSurfaceAsync(
                    fixture.Root,
                    TestWindowOwnerResolver.Shared,
                    "state-1",
                    [probe.ArtifactPath]));
            return;
        }
        var snapshot =
            await UwpEnforcementRunner.RecordSurfaceAsync(
                fixture.Root,
                TestWindowOwnerResolver.Shared,
                "state-1",
                [probe.ArtifactPath]);
        Assert.AreEqual(
            StateVerificationLevel.EvidenceValid,
            snapshot.StateVerifications.Single().Level);
        Assert.AreEqual(
            SurfaceVerificationResult.HumanValidationRequired,
            snapshot.StateVerifications.Single().Result);
        Assert.AreEqual("state-1", snapshot.HumanValidationItems.Single().StateId);
    }

    [TestMethod]
    public async Task SurfaceClosure_NotAttemptedAndConfirmedMismatchRemainDistinct()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var pending = await UwpEnforcementRunner.AssessAsync(
            fixture.Root, TestWindowOwnerResolver.Shared);
        Assert.AreEqual(SurfaceVerificationResult.Pending, pending.StateVerifications.Single().Result);
        var probe = await CaptureClosureProbeAsync(fixture,
            new EnforcementProcessResult(0,
                """{"windows":[{"elements":[{"type":"Window","automationId":"main","name":"Changed","isOffscreen":false}]}]}""", ""));
        var failed = await UwpEnforcementRunner.RecordSurfaceAsync(
            fixture.Root, TestWindowOwnerResolver.Shared, "state-1", [probe.ArtifactPath]);
        Assert.AreEqual(SurfaceVerificationResult.Reachable, failed.StateVerifications.Single().Result);
        Assert.AreEqual("passed", failed.Gates.Single(gate => gate.Id == "state-closure").Status);
        Assert.IsNull(failed.Frontier?.RepairOwner);
        var plan = await fixture.LoadAsync<StatePlanDocument>(ClosurePlan);
        var comparison = await UwpComparisonService.CompareAsync(fixture.Root,
            plan.States[0].Source.TreeEvidence!, probe.StandardOutputPath);
        Assert.IsFalse(comparison.Matches);
        Assert.AreEqual("name", comparison.Diagnostics.Single().Property);
        Assert.IsNull(failed.StateVerifications.Single().ComparisonDiagnostics);
        var proofPath = plan.States.Single().Target.Attestation!;
        var proof = await fixture.LoadAsync<StateClosureAttestation>(proofPath);
        proof.ComparisonDiagnostics = [comparison.Diagnostics[0] with { RepairOwner = "tool" }];
        await EnforcementStore.WriteAtomicAsync(fixture.Root, proofPath, proof);
        var tampered = await UwpEnforcementRunner.AssessAsync(fixture.Root, TestWindowOwnerResolver.Shared);
        Assert.AreEqual(SurfaceVerificationResult.Pending, tampered.StateVerifications.Single().Result);
        Assert.IsNull(tampered.Frontier?.ComparisonDiagnostics);
    }

    [TestMethod]
    [DataRow("temporal-text", "capture")]
    [DataRow("unsupported-host", "tool")]
    public async Task SurfaceClosure_RoutesInputReviewAndToolHandoffs(
        string problem, string owner)
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var target = ClosureTree.Replace("Ready", "11/12/2026 4:21 PM", StringComparison.Ordinal);
        if (problem == "temporal-text")
        {
            var sourcePlan = await fixture.LoadAsync<StatePlanDocument>(ClosurePlan);
            await File.WriteAllTextAsync(fixture.Path(sourcePlan.States.Single().Source.TreeEvidence!),
                ClosureTree.Replace("Ready", "11/12/2026 3:54 PM", StringComparison.Ordinal));
        }
        else
        {
            target = """
                {"windows":[{"elements":[{"type":"Window","automationId":"main","name":"Ready","isOffscreen":false,"className":"WinUIDesktopWin32WindowClass","children":[
                  {"type":"Pane","className":"Microsoft.UI.Content.DesktopChildSiteBridge","children":[
                    {"type":"Pane","className":"InputSiteWindowClass","children":[{"type":"Text","name":"Ready"}]}]}
                ]}]}]}
                """;
        }
        var probe = await CaptureClosureProbeAsync(fixture, new EnforcementProcessResult(0, target, ""));

        var snapshot = await UwpEnforcementRunner.RecordSurfaceAsync(
            fixture.Root, TestWindowOwnerResolver.Shared, "state-1", [probe.ArtifactPath]);

        Assert.AreEqual(SurfaceVerificationResult.Reachable, snapshot.StateVerifications.Single().Result);
        Assert.IsNull(snapshot.Frontier?.RepairOwner);
        var plan = await fixture.LoadAsync<StatePlanDocument>(ClosurePlan);
        var comparison = await UwpComparisonService.CompareAsync(fixture.Root,
            plan.States.Single().Source.TreeEvidence!, probe.StandardOutputPath);
        var diagnostic = comparison.Diagnostics.Single();
        Assert.AreEqual(owner, diagnostic.RepairOwner);
        Assert.AreEqual(plan.States.Single().Source.TreeEvidence,
            diagnostic.SourceEvidence);
        if (problem == "unsupported-host")
        {
            Assert.IsFalse(comparison.Comparable);
        }
        else
        {
            Assert.IsEmpty(snapshot.Completion!.InputReviewSurfaceIds);
            StringAssert.Contains(diagnostic.SuggestedAction, "No text was ignored");
        }
        var json = await File.ReadAllTextAsync(fixture.Path(comparison.ArtifactPath));
        StringAssert.Contains(json, diagnostic.Kind);
        Assert.IsFalse(File.Exists(fixture.Path(SurfaceComparisonArtifacts.IndexPath)));
    }

    [TestMethod]
    public async Task SurfacePlan_ObservationEnumsAreValidatedBeforeSummary()
    {
        using var fixture = await RunnerFixture.CreateAsync();
        var plan =
            await fixture.LoadAsync<StatePlanDocument>(ClosurePlan);
        plan.States[0].Comparison.Status = "agent-passed";
        await EnforcementStore.WriteAtomicAsync(
            fixture.Root,
            ClosurePlan,
            plan);

        var snapshot =
            await UwpEnforcementRunner.AssessAsync(
                fixture.Root,
                TestWindowOwnerResolver.Shared);

        Assert.AreEqual(
            "blocked",
            snapshot.Gates.Single(
                gate => gate.Id == "state-plan").Status);
    }

    private static async Task<UiDevelopmentProbe>
        CaptureClosureProbeAsync(
            RunnerFixture fixture,
            EnforcementProcessResult? result = null,
            string? stateId = "state-1",
            IReadOnlyList<string>? arguments = null)
    {
        var plan =
            await fixture.LoadAsync<StatePlanDocument>(ClosurePlan);
        ContractTestAuthority.Prepare(fixture.Root, plan);
        await EnforcementStore.WriteAtomicAsync(
            fixture.Root,
            ClosurePlan,
            plan);
        await new UwpEnforcementRunner(SuccessfulLaunch()).RunAsync(
            fixture.Root,
            new UwpEnforcementOptions
            {
                ForceReplay = true
            });
        return await new UwpEnforcementRunner(
            new FakeProcessRunner(
                result ??
                new EnforcementProcessResult(0, ClosureTree, "")),
            windowOwnerResolver:
                new TestWindowOwnerResolver(4242))
            .InvokeUiAsync(
                fixture.Root,
                "winapp",
                arguments ??
                    ["inspect", "--json", "-w", "42"],
                [],
                stateId);
    }
}
