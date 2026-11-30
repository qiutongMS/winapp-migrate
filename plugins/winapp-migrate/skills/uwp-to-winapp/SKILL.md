---
name: uwp-to-winapp
description: "Use immediately when migrating, porting, or converting a C# UWP app to WinUI 3 or the Windows App SDK, including projects using Windows.UI.Xaml or UWP Package.appxmanifest files. C++/WinRT and Visual Basic UWP migrations are out of scope."
---

# UWP to WinApp migration

Preserve the application; do not redesign it. Keep every page, control, resource, helper, and navigation destination unless authoritative platform evidence proves that WinUI 3 has no desktop equivalent. Preserve consumed values, events, bindings, asynchronous completion, errors, and lifetime behavior; empty shims are not replacements.

Use `winapp-migrate uwp` for conversion, TODOs, development, and explicit acceptance. Do not invoke raw `winapp run`, `winapp build`, or `winapp ui`. The tool owns report facts, process identity, evidence validation, and verdicts; the agent owns source understanding, target implementation, and navigation recipes. Keep app-specific adapters in the migrated solution, not in the migration tools.

The default order is **mechanical conversion -> TODO repair -> machine acceptance -> concrete feedback and repair**. Ordinary repair/build/run/UI work must not wait for a surface plan, proof binding, source baseline, or acceptance checkpoint. Source/UIA comparison is an optional diagnostic, not another phase before repair.

Machine acceptance is **UI Surface Reachability**: current mechanical/analyzer build and stable canonical launch, complete required/excluded source inventory and mapping, and authenticated target reachability with observed destination identity landmarks for every required surface. UIA tree comparison is optional diagnostic evidence, not a hard gate: semantically equivalent UWP and WinUI interfaces need not expose matching provider trees. Behavioral, pixel, lifecycle, restoration, timing, pointer-input, accessibility-quality, and business-logic equivalence remain separate validation obligations, not permission to omit implementation.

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

## 2. Implement migration TODOs

Start from the report's detection facts, candidate strategies, risks, forbidden shortcuts, and completion checks. Strategies are non-exhaustive; choose a source-preserving implementation rather than forcing a suggested approach.

```powershell
winapp-migrate uwp todo status "<target>"
winapp-migrate uwp dev build "<target>"
winapp-migrate uwp dev run "<target>"
winapp-migrate uwp dev ui "<target>" -- list-windows --json
winapp-migrate uwp dev ui "<target>" -- inspect -w <target-hwnd> --json
winapp-migrate uwp todo record "<target>" "<todo-id>" --outcome implemented --summary "<change>" --evidence "<path>"
```

Use `dev run --debug-output` for foreground runtime diagnostics. Development commands use normal builds and live launch/window ownership, not machine acceptance. They save diagnostic logs without canonical proofs, automatic screenshots, comparison reports, or acceptance progress. They remain available even when a prior acceptance run is stopped or complete.

`todo status` and `todo record` read implementation bookkeeping only: `verificationStatus: not-assessed` is not a pass or a failed verification. Preserve consumed behavior and repair all currently known implementation work before preparing acceptance. Record actual failures against the existing TODO; `todo discover` is for a genuinely new migration obligation, not each compiler diagnostic. Missing app-owned implementation is unfinished work, not an external blocker.

Do not run `todo assess`, create a surface plan, bind TODO surfaces, or collect canonical receipts just to start or continue repair. Explicit `todo assess` belongs to current-check review during acceptance; implementation labels do not prove those checks.

If delegating, partition work by disjoint touch/conflict sets, give overlapping work one owner, and integrate changes before the common build and replay.

## 3. Perform explicit machine acceptance

After a repair round, read [the surface plan and capture guide](references/ui-surface-parity.md). Use `source inventory` to obtain original definition keys, including inherited XAML roots and inline/code-created popups. Create `.migration-evidence\state-plan.json` accounting for every app-owned window, page, dialog, flyout, and independently presented user control, including startup/navigation registrations. Declare destination-specific visible `targetIdentity` landmarks and actual routes; do not use a shared window or navigation button as a page identity.

Ensure the target references `Microsoft.Windows.SDK.BuildTools.WinUIAnalyzer` with `PrivateAssets="all"`:

```powershell
winapp-migrate uwp source inventory "<target>"
winapp-migrate uwp closure seal-contract "<target>"
winapp-migrate uwp closure attest "<target>"
```

Acceptance still requires a valid sealed original-source inventory, current mechanical/analyzer checks, a real canonical build/launch, and authentic target evidence. Development logs and implementation records cannot substitute for any of these.

For a TODO's unresolved `surface-binding` request, bind the smallest existing required surface to the check that actually proves it:

```powershell
winapp-migrate uwp todo bind-surface "<target>" "<todo-id>" `
  --surface "<surface-id>" --check "target-reachable" `
  --check-id "<stable-check-id>" --summary "<why-this-surface-proves-the-TODO>"
```

Project-only checks need no surface binding. Business/resource/lifecycle obligations and existing `uia-structure-match` requests retain explicit unverified human/diagnostic scope; do not invent a homepage binding or claim full equivalence.

Discover the current canonical replay window and execute each required route:

```powershell
winapp-migrate uwp closure capture "<target>" -- list-windows --json
winapp-migrate uwp closure navigate "<target>" --surface "<surface-id>" --window <target-hwnd>
winapp-migrate uwp todo assess "<target>"
winapp-migrate uwp closure finalize "<target>" --strict
```

Navigation authenticates the current start and visible destination landmarks, checks ownership/history per action, and stops at the first failure. A reachable parent needs no source capture or parity success. Manual bound `closure capture` and `record-surface` require the complete ordered trace, including its initial inspect. Current target reachability proofs contain no UIA comparison verdict.

### Return concrete feedback to repair

Repair independently established application failures through existing TODOs, then rerun affected acceptance after a fresh canonical build/replay. Fix missing inputs or capture/ownership/tool failures at that layer, not by changing application behavior. Diagnosis is not a retry prerequisite. `closure diagnose` is a compatibility alias for development debug output, not an acceptance milestone.

For an incomplete handoff, use `closure assess` or non-strict `closure finalize` to preserve honest current results. The product's completion checkpoint, not the model's final response, determines machine completion.

## 4. Use source/UIA diagnostics only when useful

Source diagnostics are available without a target acceptance plan and after acceptance completes:

```powershell
winapp-migrate uwp source run "<target>"
winapp-migrate uwp source capture "<target>" -- inspect -w <source-hwnd> --json
winapp-migrate uwp source compare "<target>" --source-tree "<source-stdout.log>" --target-tree "<target-stdout.log>"
winapp-migrate uwp dev ui "<target>" -- screenshot -w <target-hwnd> --output ".migration-evidence\development\target.png"
```

Comparison evaluates caller-selected trees and records hashes, rules, and diagnostics; it does not itself establish capture provenance or alter target acceptance. Source captures retain their own authenticated source/run/window provenance. If an immutable route-bound baseline is needed, use explicit `closure bind-source` with the complete ordered source trace. A zero-action startup uses one inspect receipt; existing bindings remain immutable for source diagnostics, not target prerequisites.

Screenshots are explicit requests only, not automatically attempted on inspect, recording, or finalization. Missing source captures, UIA mismatches, and incomparable trees alone do not call for extra builds, repeated captures, or app repairs. Never infer a UIA tree from source code or substitute a screenshot for a tree.

When the host decides to end iteration, record its budget, no-progress, or external-blocker decision with `closure stop --reason <reason>`. The stopped result remains incomplete, retains outstanding gates, and returns nonzero; the tool does not choose the host's limits or treat stopping as success.

Report the `ui-surface-reachability` scope, any explicitly collected UIA diagnostics, every human-validation item, remaining implementation obligations/findings, and excluded surfaces with reasons. Unperformed comparisons remain not assessed. Out-of-scope obligations do not become verified when machine acceptance passes; do not claim complete app equivalence.
