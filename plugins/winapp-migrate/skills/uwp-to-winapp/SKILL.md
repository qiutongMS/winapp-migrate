---
name: uwp-to-winapp
description: "Experimental mechanical migration and TODO repair guidance for C# UWP to WinUI 3. No machine acceptance or source/UIA comparison."
---

# UWP migration repair experiment

Preserve the application; do not redesign it. Keep every page, control, resource,
helper and destination unless authoritative platform evidence proves there is no
desktop equivalent. Preserve consumed values, events, bindings, async completion,
errors and lifetime behavior. Empty shims are not replacements.

This profile provides mechanical conversion and structured TODO guidance only.
There is no source surface inventory, product source runtime, surface binding,
canonical build/replay gateway, reachability verdict or product finalization.
Do not invoke `uwp source`, `uwp closure` or `todo bind-surface`, use another
product binary to restore these capabilities, or manufacture their artifacts.

Use ordinary development tools, including WinApp build/run/UI where appropriate,
to compile, launch, inspect and repair the target. The experiment's independent
evaluator checks the actual application; product receipts are not required.
The migration task and preservation requirements are unchanged.

## Create and inspect the target

Pass the exact entry UWP project directory:

```powershell
winapp-migrate uwp create "<source-project-directory>" --output "<target>"
winapp-migrate uwp verify "<target>"
```

Use `decide-project-item` for report-declared file ownership decisions. Do not
hand-edit mechanically owned report fields. Read source code, resources and
navigation registrations to understand the application.

## Implement migration TODOs

Start from report detection facts, candidate strategies, risks, forbidden
shortcuts and completion conditions. Strategies are non-exhaustive.

```powershell
winapp-migrate uwp todo status "<target>"
winapp-migrate uwp todo assess "<target>" "<todo-id>"
winapp-migrate uwp todo record "<target>" "<todo-id>" --outcome implemented --summary "<change>" --evidence "<path>"
```

Implementation records are bookkeeping, not acceptance. This profile reports
verification as not assessed; report completion conditions describe what must
be checked independently, not a request to collect unavailable product proof.
Review actual source preservation and runtime behavior with ordinary tools.
Repair confirmed failures, and use `todo discover` only for a genuinely omitted
migration obligation. Integrate related changes before a common build.

## Read knowledge on demand

| When | Reference |
|---|---|
| Source packages cannot be used unchanged | [Dependencies](references/dependency-contracts.md) |
| Source declares protocol or file activation | [Activation](references/activation-contracts.md) |
| Ownership, XAML, collections or controls differ | [Platform differences](references/platform-semantic-differences.md) |

## Handoff

Report implementation changes, actual build/run observations, remaining defects
and unverified behavior. Do not claim product closure or full equivalence. The
host controls the unchanged time/credit budget and stopping policy.
