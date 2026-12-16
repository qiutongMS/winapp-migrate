# WinApp Migrate

WinApp Migrate moves C# UWP applications to WinUI 3 and the Windows App SDK. It provides an agent Skill, deterministic conversion, source-specific migration TODOs, and target development tools.

The workflow is **mechanical conversion -> parallel first-pass TODO implementation -> integrated build/run -> implementation review and honest handoff**. The first target build/run is blocked until every current TODO has a completed implementation. Independent repairs use concurrent subagents with disjoint ownership when the host supports delegation; the parent integrates and records the first pass before the common build. The product does not perform machine acceptance, source/target UIA comparison, surface planning, or proof-based completion. An implementation label or successful build does not establish application equivalence.

## How the system fits together

```text
Agent + UWP Skill
       |
       v
winapp-migrate CLI
       +--> mechanical conversion and verification --> target + report + TODOs
       +--> TODO status / show / record / discover --> guidance + implementation history
       +--> development build / run / UI ------------> released WinApp CLI
                                                            |
                                                   diagnostics + live identity
```

The Skill owns source understanding and semantic repairs. The mechanical engine inventories files, applies conservative C#/XAML transforms, accounts for project items, and reports remaining obligations. Development commands build and launch the target, save diagnostic output, and constrain UI operations to the recorded live process and its windows. Business, visual, lifecycle, accessibility, and other behavioral equivalence remain separately validated obligations.

## Commands

```powershell
winapp-migrate uwp create "<source-project-directory>" --output "<target>"
winapp-migrate uwp verify "<target>"
winapp-migrate uwp decide-project-item "<target>" "<item>" "<strategy>" "<rationale>"
winapp-migrate uwp todo status "<target>"
winapp-migrate uwp todo show "<target>" "<todo-id>"
winapp-migrate uwp todo record "<target>" "<todo-id>" --outcome implemented --summary "<change>"
winapp-migrate uwp todo discover --help
winapp-migrate uwp dev build "<target>"
winapp-migrate uwp dev run "<target>"
winapp-migrate uwp dev ui "<target>" -- list-windows --json
winapp-migrate uwp dev ui "<target>" -- inspect -w <target-hwnd> --json
```

`create` requires exactly one top-level C# UWP `.csproj` in the source directory. Manifest-only input is rejected before target generation. The source project does not need to build or launch.

Literal project references, including conditional and transitive references, are discovered inside the source Git workspace without enabling their conditions. Supported C# and UWP/XAML libraries become independent projects under `.migration-projects`; their files are not merged into the entry application. Use `--source-workspace "<directory>"` to explicitly include siblings without Git or a dependency in another repository. The tool reads referenced project directories, not every project in the workspace; unresolved paths, unsupported project types and custom build logic remain explicit TODOs.

Explicit literal shared-file references inside that workspace are copied into each owning project's `.migration-files/<workspace-relative-path>`, retaining supported item metadata, conditions and Choose branches without SDK default-glob activation. Shared resources require explicit logical/output identities. Dynamic paths, unsafe traversal, conflicting destinations and unmodeled source build controls remain TODOs; source imports and targets are not executed to guess their effects.

`verify` checks mechanical inventory, known incompatible contracts, activation declarations, project-item decisions, and target-project ownership. It does not build the app or verify its behavior. `todo record` preserves implementation/failure history and reports `verificationStatus: not-assessed`; it cannot bypass mechanical verification.

Use `verify --configuration Release --architecture x64` and, when needed, `--framework`, `--runtime` or repeatable `--property Name=Value` for a specific evaluation context. The report distinguishes evaluated references from candidate-only ownership checks. A pass never means that every configuration was evaluated or that the build-time framework/platform negotiation succeeded.

`todo status` provides a compact index with per-item `showCommand` entries. `todo show` reads original guidance and history without changing them. Both return bounded pages: follow `nextCommand` until `hasMore` is false instead of printing the whole report. See the [TODO output format](docs/uwp-pipeline.md#todo-implementation-bookkeeping).

Before the first development build/run, implement and record all current TODOs, including recommended/optional items. `todo status` reports `pendingFirstPass` and `firstDevelopmentStartedAt`. Once the first allowed attempt begins, failures and newly discovered TODOs do not close this one-time gate; normal iterative debugging remains available. This tracks implementation order, not behavioral acceptance.

## Code map

| Area | Entry point | Responsibility |
|---|---|---|
| Agent procedure | [Skill](plugins/winapp-migrate/skills/uwp-to-winapp/SKILL.md) | Source-preserving repair and explicit handoff |
| Tool-use boundary | [Hook](plugins/winapp-migrate/com.github.copilot/hooks/README.md) | Keep target build/run/UI behind the development gateway |
| CLI | [Program.cs](src/WinAppMigration.Cli/Program.cs), [UwpCommand.cs](src/WinAppMigration.Cli/Pipelines/Uwp/UwpCommand.cs) | Register commands and invoke pipeline services |
| Report contracts | [MigrationReport.cs](src/Pipelines/Uwp/UwpMigration.Contracts/MigrationReport.cs) | Inventory, declarations, project decisions, TODO guidance, mechanical verification |
| Report preparation | [MigrationReportPreparation.cs](src/Pipelines/Uwp/UwpMigration.Mechanical/MigrationReportPreparation.cs) | Explicitly complete report defaults and TODO guidance before persistence |
| Report storage | [MigrationReportStore.cs](src/Pipelines/Uwp/UwpMigration.Mechanical/MigrationReportStore.cs) | Validate and atomically persist reports without enriching them |
| Mechanical engine | [MechanicalMigration.cs](src/Pipelines/Uwp/UwpMigration.Mechanical/MechanicalMigration.cs) | Deterministic conversion and current target checks |
| Mechanical commands | [UwpMechanicalService.cs](src/Pipelines/Uwp/UwpMigration.Enforcement/UwpMechanicalService.cs) | Locking, verification and explicit project-item decisions |
| TODO bookkeeping | [TodoExecutionService.cs](src/Pipelines/Uwp/UwpMigration.Enforcement/TodoExecutionService.cs) | Implementation history, discoveries and unverified handoffs |
| Target development | [UwpDevelopmentRunner.cs](src/Pipelines/Uwp/UwpMigration.Enforcement/UwpDevelopmentRunner.cs) | Build/run/UI diagnostics and live process ownership |
| Runtime support | [EnforcementStore.cs](src/WinAppMigration.Enforcement/EnforcementStore.cs), [WindowOwnerResolver.cs](src/WinAppMigration.Enforcement/WindowOwnerResolver.cs) | Contained artifact paths, atomic writes, locks and Windows process/window identity |

The `*.Enforcement` project names are retained to avoid unnecessary project/namespace churn; they now contain only support used by the migration and development commands, not an acceptance engine. Mechanical transforms and report contracts remain separate from this runtime support.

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
dotnet test --project tests\Pipelines\Uwp\UwpMigration.Enforcement.Tests\UwpMigration.Enforcement.Tests.csproj --configuration Release --no-restore --filter 'FullyQualifiedName~DevelopmentTests'
```

Mechanical tests cover transforms, inventory, project-item decisions, path safety and report integrity. Runtime tests cover bookkeeping, development diagnostics, process ownership, hooks and child-process handling. These are tool regressions, not evidence that a migrated application preserves every source behavior.

## Related tools

`microsoft/win-dev-skills` discovers and pins the released Plugin. This repository owns migration implementation. Released `microsoft/winappCli` owns general Windows packaging, launch, diagnostics and UI automation; WinApp Migrate invokes it rather than bundling or forking it. Static WinUI diagnostics come from a separately versioned analyzer package.
