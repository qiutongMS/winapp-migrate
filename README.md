# WinApp Migrate

WinApp Migrate moves C# UWP applications to WinUI 3 and the Windows App SDK. It provides an agent Skill, deterministic conversion, source-specific migration TODOs, and target development tools.

The workflow is **mechanical conversion -> parallel first-pass TODO implementation -> integrated build/run -> TODO validation and iterative repair -> honest handoff**. The first target build/run is blocked until every current TODO has a completed implementation. Independent repairs use concurrent subagents with disjoint ownership when the host supports delegation; the parent integrates and records the first pass before the common build. The agent then validates each TODO's completion conditions and source-specific scenarios. An implementation record or successful build does not establish application equivalence.

## How the system fits together

```text
Agent + UWP Skill
       |
       v
winapp-migrate CLI
       +--> mechanical conversion and verification --> target + report + TODOs
       +--> TODO status / record / discover ---------> implementation history
       +--> development build / run ----------------> released WinApp CLI

Agent + TODO validation ----------------------------> released WinApp UI
```

The mechanical engine inventories files, applies conservative C#/XAML transforms, accounts for project items, and reports remaining obligations. The workflow layer records TODO implementation and failures, checks the first-pass ordering, and forwards build/run to WinApp CLI with saved diagnostics. The Skill owns source understanding, semantic repairs, and TODO validation. UI automation uses WinApp CLI directly; migration does not duplicate its process/window automation.

## Commands

```powershell
winapp-migrate uwp create "<source-project-directory>" --output "<target>"
winapp-migrate uwp verify "<target>"
winapp-migrate uwp decide-project-item "<target>" "<item>" "<strategy>" "<rationale>"
winapp-migrate uwp todo status "<target>"
winapp-migrate uwp todo record "<target>" "<todo-id>" --outcome implemented --summary "<change>"
winapp-migrate uwp todo discover --help
winapp-migrate uwp dev build "<target>"
winapp-migrate uwp dev run "<target>"
winapp ui list-windows --json
winapp ui inspect -w <target-hwnd> --json
```

`verify` checks mechanical inventory, known incompatible contracts, activation declarations, project-item decisions, and target-project ownership. It does not build the app or verify its behavior. `todo record` preserves implementation/failure history and reports `verificationStatus: not-assessed`; it cannot bypass mechanical verification.

Before the first development build/run, implement and record all current TODOs, including recommended/optional items. `todo status` reports `pendingFirstPass` and `firstDevelopmentStartedAt`. Once the first allowed attempt begins, failures and newly discovered TODOs do not close this one-time gate; normal iterative debugging remains available. This tracks implementation order, not behavioral acceptance.

After launch, identify the target's windows using the PID returned by `dev run`. Exercise each TODO's `completionConditions` and `classification.discriminatingTests`; use source review, targeted tests and native WinApp UI as appropriate. Record failures against their TODO, repair and repeat. Report checks that could not be completed instead of inferring success.

## Code map

| Area | Entry point | Responsibility |
|---|---|---|
| Agent procedure | [Skill](plugins/winapp-migrate/skills/uwp-to-winapp/SKILL.md) | Source-preserving repair and explicit handoff |
| Tool-use boundary | [Hook](plugins/winapp-migrate/com.github.copilot/hooks/README.md) | Route target build/run through the first-pass gate |
| CLI | [Program.cs](src/WinAppMigration.Cli/Program.cs), [UwpCommand.cs](src/WinAppMigration.Cli/Pipelines/Uwp/UwpCommand.cs) | Register commands and invoke pipeline services |
| Report contracts | [MigrationReport.cs](src/Pipelines/Uwp/UwpMigration.Contracts/MigrationReport.cs) | Inventory, declarations, project decisions, TODO guidance, mechanical verification |
| Mechanical engine | [MechanicalMigration.cs](src/Pipelines/Uwp/UwpMigration.Mechanical/MechanicalMigration.cs) | Deterministic conversion and current target checks |
| Mechanical commands | [UwpMechanicalService.cs](src/Pipelines/Uwp/UwpMigration.Workflow/UwpMechanicalService.cs) | Verification and explicit project-item decisions |
| TODO bookkeeping | [TodoExecutionService.cs](src/Pipelines/Uwp/UwpMigration.Workflow/TodoExecutionService.cs) | Implementation/failure history, discoveries and first-pass ordering |
| Target development | [UwpDevelopmentRunner.cs](src/Pipelines/Uwp/UwpMigration.Workflow/UwpDevelopmentRunner.cs) | WinApp build/run and saved diagnostics |
| Workspace I/O | [UwpWorkspaceStore.cs](src/Pipelines/Uwp/UwpMigration.Workflow/UwpWorkspaceStore.cs) | Atomic artifact writes using mechanical path checks and report locks |

There are four production projects: CLI, Contracts, Mechanical and Workflow. The workflow layer has no acceptance state machine, surface/check protocol, launch signatures, replay window bindings, or generic Skill policy engine. Build/run serialization is separate from the short report/TODO transaction lock, so bookkeeping remains available while WinApp is running.

This branch uses report schema `2.0` and TODO history schema `4.0` at `.migration-evidence/todo-progress.json`. Older formats are not upgraded or silently reinterpreted. Use `create` with a fresh target; do not overwrite an existing repaired target, copy old history, or change schema numbers by hand.

## Isolated TODO guideline benchmarks

This branch also provides a separate `winapp-migrate-benchmark` plugin with the explicitly selected `todo-repair` agent for already migrated fixtures. It repairs only the supplied TODO group, then uses the existing development tools and fixed checks. See [the benchmark input contract](docs/todo-repair-benchmark.md). Cases are supplied by the caller; this is not another product migration workflow.

## Build and test

Use Windows, the .NET 10 SDK, PowerShell 7, and released WinApp CLI v0.8.0 or later. Building migrated applications additionally requires their selected Windows SDK and Windows App SDK prerequisites. See [the pipeline reference](docs/uwp-pipeline.md).

```powershell
dotnet restore WinAppMigration.slnx
dotnet build WinAppMigration.slnx --configuration Release --no-restore
dotnet run --project src\WinAppMigration.Cli\WinAppMigration.Cli.csproj --configuration Release --no-build -- uwp --help
dotnet test --solution WinAppMigration.slnx --configuration Release --no-restore
```

The repository selects Microsoft.Testing.Platform in `global.json`; use `--solution` or `--project` explicitly. Release builds enforce recommended analyzers and treat warnings as errors.

```powershell
dotnet test --project tests\Pipelines\Uwp\UwpMigration.Mechanical.Tests\UwpMigration.Mechanical.Tests.csproj --configuration Release --no-restore --filter 'FullyQualifiedName~MigrateProjectItemDecisionTests'
dotnet test --project tests\Pipelines\Uwp\UwpMigration.Workflow.Tests\UwpMigration.Workflow.Tests.csproj --configuration Release --no-restore --filter 'FullyQualifiedName~DevelopmentTests'
```

Mechanical tests cover transforms, inventory, project-item decisions, path safety and report integrity. Workflow tests cover bookkeeping, first-pass ordering, development diagnostics, hooks and child-process handling. These are tool regressions, not evidence that a migrated application preserves every source behavior.

## Related tools

`microsoft/win-dev-skills` discovers and pins the released Plugin. This repository owns migration implementation. Released `microsoft/winappCli` owns general Windows packaging, launch, diagnostics and UI automation; WinApp Migrate invokes it rather than bundling or forking it. Static WinUI diagnostics come from a separately versioned analyzer package.
