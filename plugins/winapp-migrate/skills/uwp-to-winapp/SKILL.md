---
name: uwp-to-winapp
description: "Experimental C# UWP migration with TODO repair and target machine closure, without source runtime or UIA comparison diagnostics."
---

# UWP target-closure experiment

Preserve the application; do not redesign it. Keep every page, control, resource, helper, and navigation destination unless authoritative platform evidence proves that WinUI 3 has no desktop equivalent. Preserve consumed values, events, bindings, asynchronous completion, errors, and lifetime behavior; empty shims are not replacements.

Use `winapp-migrate uwp` for conversion, TODOs, source inventory, and target closure. Do not invoke raw `winapp run`, `winapp build`, or `winapp ui`. The tool owns report facts, evidence validation, and verdicts; the agent owns source understanding, target implementation, and navigation recipes. Keep app-specific adapters in the migrated solution, not in the migration tools.

Machine acceptance is **UI Surface Reachability**: current mechanical/analyzer build and stable canonical launch, complete required/excluded source inventory and mapping, and authenticated target reachability with observed destination identity landmarks for every required surface. UIA tree comparison is not assessed in this experiment profile. Behavioral, pixel, lifecycle, restoration, timing, pointer-input, accessibility-quality, and business-logic equivalence remain separate validation obligations, not permission to omit implementation.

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

## 2. Inventory source UI surfaces

Read [the surface plan and capture guide](references/ui-surface-parity.md). Run `winapp-migrate uwp source inventory "<target>"` to obtain source definition keys, including inherited XAML roots and inline/code-created popups. Create `<target>\.migration-evidence\state-plan.json` using its schema and example. Account for all app-owned windows, pages, dialogs, flyouts, and independently presented user controls, including startup and navigation registrations. Declare destination-specific `targetIdentity` landmarks for every required surface, using a stable target root/control ID or heading rather than a shared window or navigation button. Seal the inventory and identities before workflow assessment:

```powershell
winapp-migrate uwp closure seal-contract "<target>"
winapp-migrate uwp closure assess "<target>"
```

## 3. Source comparison is unavailable

Read source code and inventory to understand routes and destination identities.
Do not invoke source run/capture/diagnose or closure bind-source, use another
product binary to restore them, or manufacture source baseline receipts.
Keep source/comparison results unverified. Target observations and identity
checks remain required; this profile does not relax target machine closure.

## 4. Implement migration TODOs

Start from the report's detection facts, candidate strategies, risks, forbidden shortcuts, and completion checks. Strategies are non-exhaustive; choose a source-preserving implementation rather than forcing a suggested approach.

```powershell
winapp-migrate uwp todo status "<target>"
winapp-migrate uwp todo assess "<target>" "<todo-id>"
winapp-migrate uwp todo record "<target>" "<todo-id>" --outcome implemented --summary "<change>" --evidence "<path>"
```

Implementation and failure records are bookkeeping, not verification. Read `implementationStatus`, `verificationStatus`, and `verificationScope` independently. Preserve `comparisonDiagnostics` for review; neither mismatch nor incomplete comparison alone calls for application repairs, extra builds, or repeated captures. Repair independently established source-preservation defects through the existing TODO.

When a UI reachability obligation lacks its proof mapping, bind the smallest existing required surface to the target check that actually proves it. A `surface-binding` completion check is an unresolved obligation, not a surface ID:

```powershell
winapp-migrate uwp todo bind-surface "<target>" "<todo-id>" `
  --surface "<surface-id>" `
  --check "target-reachable" `
  --check-id "<stable-check-id>" `
  --summary "<why-this-surface-proves-the-TODO>"
```

Project-only checks need no surface binding. Existing `uia-structure-match` assertions retain their honest diagnostic result and human handoff, but do not block machine closure. Business behavior outside UI Surface Reachability needs explicit human validation, not an invented homepage binding. Build and launch failures remain project-level work unless evidence proves an omitted app-owned migration obligation; use `todo discover` for that obligation, not for each diagnostic. Missing app-owned implementation is unfinished work, not an external blocker.

If delegating, partition work by disjoint touch/conflict sets, give overlapping work one owner, and integrate changes before the common build and replay.

## 5. Build and launch through the closure gateway

Ensure the target references `Microsoft.Windows.SDK.BuildTools.WinUIAnalyzer` with `PrivateAssets="all"`, then run:

```powershell
winapp-migrate uwp closure attest "<target>"
```

Repair actual failures and retry as needed. Use `closure diagnose` for raw diagnostics and `todo record --outcome failed` to attach the repair summary and evidence to the existing TODO; discover a new TODO only for a new obligation. Diagnostics are not retry prerequisites. Collection or input-review failures require fixing the collection or inputs, not application code. After target changes, obtain a fresh build and replay before capturing target evidence.

## 6. Capture and record surface checks

For each required surface, declare its actual navigation recipe from source understanding and execute it against the current replay-owned HWND. Source tree binding is unavailable:

```powershell
winapp-migrate uwp closure navigate "<target>" --surface "<surface-id>" --window <target-hwnd>
```

The tool checks the parent's current proof and declared identity landmarks, stops at the first failed action, captures the final observation, and requires the destination's visible landmarks before recording reachability. A currently reachable parent can start a dependent route without source capture or parity success. Incidental focus, unrelated data, and framework wrappers do not block identity checks; explicitly declared scene state still must match. Manual `closure capture` and `record-surface` require the complete ordered trace, including its initial inspect. Reachability needs genuine successful navigation, supported target observations, current ownership, and authenticated receipts; a partial target observation never proves full tree parity. The tool derives the two outcomes separately and shares the current facts with exactly mapped TODOs.

The tool may retain target screenshots alongside surface-bound JSON inspections.
They are target evidence, not a source/target comparison or an extra acceptance gate.

## 7. Finalize

After every required target is authentically reachable and the project/inventory gates pass, finalize without iterating to make UIA trees match:

```powershell
winapp-migrate uwp closure finalize "<target>" --strict
```

For an incomplete machine handoff, use `closure assess` and non-strict `closure finalize` to preserve honest current results. Report the product's `completion` checkpoint and remaining obligations; a model's final response does not mean migration completion. UIA mismatch, absent source capture, or incomparable trees alone do not make machine acceptance incomplete.

When the host decides to end iteration, record its budget, no-progress, or external-blocker decision with `closure stop --reason <reason>`. The stopped result remains incomplete, retains outstanding gates, and returns nonzero; the tool does not choose the host's limits or treat stopping as success.

Report the `ui-surface-reachability` verification scope, honest UIA diagnostic results, every human-validation item, remaining implementation obligations and findings, and excluded surfaces with their reasons. Out-of-scope obligations do not block machine acceptance or become verified when it passes. Do not claim complete app equivalence from this bounded result.
