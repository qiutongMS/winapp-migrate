---
name: uwp-to-winapp
description: "Use immediately when migrating, porting, or converting a C# UWP app to WinUI 3 or the Windows App SDK, including projects using Windows.UI.Xaml or UWP Package.appxmanifest files. C++/WinRT and Visual Basic UWP migrations are out of scope."
---

# UWP to WinApp migration

Preserve the application; do not redesign it. Keep every page, control, resource, helper, and navigation destination unless authoritative platform evidence proves that WinUI 3 has no desktop equivalent. Preserve consumed values, events, bindings, asynchronous completion, errors, and lifetime behavior; empty shims are not replacements.

Use `winapp-migrate uwp` for conversion, TODO bookkeeping, and development. Machine acceptance, surface binding, and source/UIA comparison are not part of this product. Do not invoke raw `winapp run`, `winapp build`, or `winapp ui`. The tool owns report facts and development process identity; the agent owns source understanding and target implementation. Keep app-specific adapters in the migrated solution, not in the migration tools.

The order is **mechanical conversion -> TODO repair -> implementation review and honest handoff**. Ordinary repair/build/run/UI work must not wait for a surface plan, proof binding, source baseline, or acceptance checkpoint.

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

## 2. Implement migration TODOs

Start with the TODO index, then use each relevant item's `showCommand` to read its original detection facts, candidate strategies, risks, forbidden shortcuts, and completion checks. Strategies are non-exhaustive; choose a source-preserving implementation rather than forcing a suggested approach.

```powershell
winapp-migrate uwp todo status "<target>"
winapp-migrate uwp todo show "<target>" "<todo-id>"
winapp-migrate uwp dev build "<target>"
winapp-migrate uwp dev run "<target>"
winapp-migrate uwp dev ui "<target>" -- list-windows --json
winapp-migrate uwp dev ui "<target>" -- inspect -w <target-hwnd> --json
winapp-migrate uwp todo record "<target>" "<todo-id>" --outcome implemented --summary "<change>" --evidence "<path>"
```

`status` and `show` return bounded JSON pages. Read one page per tool invocation and follow `nextCommand` while `hasMore` is true; do not loop through or concatenate multiple pages in one shell response, which can exceed the host's output limit again. A preview or the first page is not the complete guidance. Entries identify original JSON paths; oversized strings continue as `text` parts with UTF-16 `textOffset` and `textLength`. If a cursor becomes stale after report/history changes, restart that read without `--cursor`. Do not dump the entire report to retrieve TODO guidance.

Use `dev run --debug-output` for foreground runtime diagnostics. Development commands use normal builds and live launch/window ownership. They save diagnostic logs without canonical proofs, automatic screenshots, comparison reports, or acceptance progress.

`todo status` and `todo record` read implementation bookkeeping only: `verificationStatus: not-assessed` is not a pass or a failed verification. Preserve consumed behavior and repair all currently known implementation work before the final implementation review. Record actual failures against the existing TODO; `todo discover` is for a genuinely new migration obligation, not each compiler diagnostic. Missing app-owned implementation is unfinished work, not an external blocker.

Do not create a surface plan, bind TODO surfaces, or collect canonical receipts. Implementation labels do not prove behavior; review it separately and report unverified obligations.

If delegating, partition work by disjoint touch/conflict sets, give overlapping work one owner, and give each delegate the relevant TODO IDs and `showCommand` entries so it can read all related guidance pages. Integrate changes before the common build and replay.

## 3. Review and report implementation

Keep the normal development build/run/UI path available while resolving the remaining TODOs. If useful, request a target screenshot explicitly with `dev ui -- screenshot -w <target-hwnd> --output ".migration-evidence\development\target.png"`. It remains diagnostic evidence, not a canonical acceptance receipt.

Report actual build/launch results, preserved source behavior, remaining TODOs, and unverified behavioral obligations. `todo record --outcome implemented` records implementation bookkeeping only. Do not invent a surface plan, rewrite pending verification as verified, or claim machine completion. Budget and no-progress stopping belong to the host.
