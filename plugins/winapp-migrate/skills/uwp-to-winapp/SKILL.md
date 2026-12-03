---
name: uwp-to-winapp
description: "Use immediately when migrating, porting, or converting a C# UWP app to WinUI 3 or the Windows App SDK, including projects using Windows.UI.Xaml or UWP Package.appxmanifest files. C++/WinRT and Visual Basic UWP migrations are out of scope."
---

# UWP to WinApp migration

Preserve the application; do not redesign it. Keep every page, control, resource, helper, and navigation destination unless authoritative platform evidence proves that WinUI 3 has no desktop equivalent. Preserve consumed values, events, bindings, asynchronous completion, errors, and lifetime behavior; empty shims are not replacements.

Use `winapp-migrate uwp` for conversion, TODO bookkeeping, and build/run. Use released `winapp ui` directly for UI validation after launch. Do not invoke raw `winapp run` or `winapp build`: the migration gateway owns the first-pass ordering and saves diagnostics. The tool owns mechanical report facts and implementation history; the agent owns source understanding, target repairs, and TODO validation. Keep app-specific adapters in the migrated solution, not in the migration tools.

The order is **mechanical conversion -> parallel first-pass TODO implementation -> integrated build/run -> TODO validation and iterative repair -> honest handoff**. Complete the first implementation pass for every current TODO before any target or library build or launch.

Normal development observations do not prove app equivalence. Behavioral, pixel, lifecycle, restoration, timing, pointer-input, accessibility-quality, and business-logic equivalence remain separate validation obligations, not permission to omit implementation.

Use `winapp-migrate --version` and the relevant command's `--help` to inspect the installed CLI. Let the tool validate artifact versions and report missing prerequisites; do not hand-edit mechanically owned report fields or derived evidence.

## Read migration knowledge on demand

| When | Reference |
|---|---|
| A source package or project cannot be used unchanged | [Dependency replacements](references/dependency-contracts.md) |
| The source declares protocol or file activation | [Activation routing](references/activation-contracts.md) |
| Window ownership, XAML, collections, or hosted controls behave differently after conversion | [Platform differences](references/platform-semantic-differences.md) |

## 1. Create or refresh the deterministic target

Identify the exact entry UWP `.csproj` and pass its containing project directory to `create`. Do not substitute a solution or unrelated repository root.

For a new target:

```powershell
winapp-migrate uwp create "<source-project-directory>" --output "<target>"
```

For an existing target, refresh mechanically owned evidence:

```powershell
winapp-migrate uwp verify "<target>"
```

Use `decide-project-item` for report-declared project-item decisions.

## 2. Complete the first TODO implementation pass

Read the current TODO list in `migration-report.json` and every item's full guidance: detection facts, candidate strategies, risks, forbidden shortcuts, `completionConditions`, and `classification.discriminatingTests`. `todo status` reports progress, not the complete guidance. Read bounded sections when necessary; a truncated tool response does not count as reading an item completely. Strategies are non-exhaustive; choose a source-preserving implementation rather than forcing a suggested approach. Do not build the target or its libraries to discover the initial repair scope.

```powershell
winapp-migrate uwp todo status "<target>"
```

Use multiple subagents concurrently for independent first-pass repair groups when the host supports delegation. Partition by disjoint file/touch/conflict sets, not one agent per TODO: overlapping TODOs and shared contracts must have one owner. Give every child its TODO IDs, relevant guidance, owned files, shared interface decisions, and the explicit prohibition on target/library build, launch, or UI operations during this pass. Keep shared project/resource/startup edits under one owner, and do independent parent-owned work while children run. If the host cannot delegate or no groups can safely run independently, keep the same first-pass-before-build order with one owner.

Children return actual source changes, covered TODO IDs, remaining blockers, and unverified obligations; they must not claim build/runtime success without running it. Wait for all first-pass work, integrate it, review cross-file contracts, and record only the implementations actually completed. Resolve unfinished app-owned work before building; do not mark it implemented just to open the gate.

```powershell
winapp-migrate uwp todo record "<target>" "<todo-id>" --outcome implemented --summary "<source change; not yet build/runtime verified>" --evidence "<source-path>"
winapp-migrate uwp todo status "<target>"
```

The first `dev build` or `dev run`, including `--debug-output`, is blocked until every current TODO is implemented, including recommended/optional items and obligations discovered before that attempt. `pendingFirstPass: 0` means the implementation-order prerequisite is satisfied, not that the app is correct. Parents should own integration and final bookkeeping rather than letting children declare the shared target ready.

`todo status` and `todo record` read implementation bookkeeping only: `verificationStatus: not-assessed` is neither a pass nor a failed behavioral check. Implementation must still be validated after the common build and launch.

## 3. Build, launch and validate the TODO repairs

After integrating and recording the entire first pass, run the common build, then launch and inspect the app.

```powershell
winapp-migrate uwp dev build "<target>"
winapp-migrate uwp dev run "<target>"
winapp ui list-windows --json
winapp ui inspect -w <target-hwnd> --json
```

Identify the launched target's windows using the PID returned by `dev run`; recheck after restart and do not interact with unrelated app instances. Validate each TODO's completion conditions and discriminating tests, using source review, targeted unit/integration tests, activation exercises and native WinApp UI as appropriate. Startup side effects, resource precedence, consumed values, event ordering, cancellation, lifecycle and picker behavior need checks suited to those contracts; a visible first window or matching UI tree is insufficient.

Once the first allowed build/run attempt begins, normal iterative development remains available even if it fails or later work reopens TODOs. Record actual failures against the existing TODO, repair them, rebuild and rerun the affected checks. `todo discover` is for a genuinely new migration obligation, not each compiler diagnostic. Run `uwp verify` on the repaired target and finish known implementation work before handoff.

Use `dev run --debug-output` for foreground runtime diagnostics. Build/run commands save diagnostic logs. Use `winapp ui --help` for native UI operations; request screenshots explicitly when useful, keep their output inside the target workspace, and do not confuse a screenshot with a functional test.

Report actual mechanical and build/launch results, each TODO repair and the checks performed with their outcomes, remaining failures, and behavior that could not be validated. `todo record --outcome implemented` records implementation, not behavioral success. Budget and no-progress stopping belong to the host.
