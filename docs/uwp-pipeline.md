# UWP pipeline reference

Start with the [repository code guide](../README.md) for entry points and developer commands, and the [UWP Skill](../plugins/winapp-migrate/skills/uwp-to-winapp/SKILL.md) for the agent procedure.

The product performs mechanical conversion, TODO repair bookkeeping, and target build/run. The agent validates the repaired TODOs against their source behavior using the generated guidance, targeted tests and released WinApp UI.

## Host prerequisites

Use Windows, the .NET 10 SDK, PowerShell 7, and released WinApp CLI v0.8.0 or later. The migrated target additionally needs the Windows SDK, Windows App SDK, deployment model and permissions selected by that project.

Development resolves WinApp CLI from `--winapp`, `WINAPP_MIGRATE_WINAPP_PATH`, or PATH, in that order. The product does not build or launch the original classic UWP app; inspecting that source at runtime requires a separate workflow and its own prerequisites.

## Commands

```text
winapp-migrate uwp create <source> --output <target>
winapp-migrate uwp verify <target> [--target-project <relative-project-path>]
winapp-migrate uwp decide-project-item <target> <item> <strategy> <rationale>
winapp-migrate uwp todo status <target>
winapp-migrate uwp todo record <target> <todo-id> --outcome <implemented|failed> --summary <text>
winapp-migrate uwp todo discover <target> <todo-id> --category <category> --priority <priority> --summary <text> --reason <text> --phase <phase> --signature <signature> --evidence <path>
winapp-migrate uwp dev build <target>
winapp-migrate uwp dev run <target> [--debug-output]
winapp ui list-windows --json
winapp ui inspect -w <target-hwnd> --json
```

Use each command's `--help` for evidence, build-selection and project-item options. `create` accepts `--package-identity <guid>` and `--portable-report` to stabilize template identity and relocate target-root addressing; portable reports still depend on the recorded source checkout.

## Mechanical safety and inventory

Mechanical input is one explicit entry directory: at most one top-level C# project and one top-level Windows foundation manifest are accepted, and project XML is checked before scaffold writes. A manifest-backed partial inventory or a manifest-less project explicitly declaring UAP is supported, but neither establishes a runnable source baseline. Unrelated projects, ambiguous entries and arbitrary `<Project/>` inputs are rejected. Nested project files are preserved as references rather than silently incorporated into entry compilation.

The official `winui` template owns target SDK, minimum OS, package identity and desktop bootstrap. `UWMIG020` records declared target profile facts and requires evaluated version/deployment decisions before feature prescriptions. Packaged/unpackaged activation and versioned background, OAuth or capture support must be checked against the selected release; historical unsupported lists are not universal policy. HWND-initialized `Windows.UI.Popups.MessageDialog` remains supported. Modernization is optional, not permission to change source behavior.

C# namespace edits use syntax nodes and project declaration/shadow guards. Emitted platform references are rooted where necessary; application namespaces and matching XAML identities remain unchanged. Literals, comments, XAML text and ordinary business resource keys are preserved. XAML edits affect actual namespace declarations, and `.resw` edits affect recognized WinRT attached-property keys. These conservative syntax rules are not a semantic compiler or proof of one-to-one SDK mappings. Reflection/serialized type text receives provisional `UWMIG019` review.

Dispatcher rewriting is limited to a proven Page's unqualified/inherited access with no conflicting source or partial members. Other receivers and callback dispatch remain TODOs. `RunAsync` is not blindly replaced with `TryEnqueue`: owner, ordering, completion, errors, rejection and cancellation require source-specific evidence. Unknown encodings retain source bytes and explicit inspection failures. Window/view, display, picker and selector guidance distinguishes detection from API identity, effective scope, reachability and SDK behavior.

Physical preservation is separate from active SDK ownership. Supported classic Compile/Page declarations establish source activity; inactive, nested, conditional or otherwise unproven inputs and build controls remain under `.uwp-source` rather than becoming active SDK glob inputs. Source exclusion/default-item switches and custom build controls prevent optimistic default ownership inference. Conflicting MainWindow definitions and rebinding callers/code-behind pairs remain references until explicitly ported. `UWMIG018` records semantic source-build obligations; use the TODO workflow rather than project-item decisions for these construction choices.

Content/PRIResource accounting retains attribute/element metadata and refuses unknown operation/conditional semantics or duplicate declarations. A `.resw` extension alone does not establish default PRI ownership. Stable identity includes ancestor and ordered Choose context, so source declaration changes reopen decisions. `sourceDeclaration` and `sourceContext` record current original-source facts without executing source imports.

Target-graph verification follows evaluated ProjectReference edges recursively and checks discovered nested default-item roots. Missing/external references and accidental compilation/generation overlap remain failures. Legitimate shared None/content and intentional linked/explicit sources are not inherently errors. Default-item checks are bounded to recognized SDK definition origins; unusual providers require explicit build/profile review.

Guidance locations address target-relative evidence, usually `.uwp-source/<original-path>.reference`. Preserved files are historical snapshots; current declaration/context facts come from `source.root`. Do not overwrite the original source or confuse those identities. Binary references and excluded DLL assets remain dependency evidence. Public `.cer` certificates are not private signing keys; their runtime/trust use needs review, while private key material remains excluded.

Inventory counts describe disposition of eligible inventoried paths, not byte equality, active compilation, opaque-directory completeness or behavior. `coverageStatus` and `uninspectedSourcePaths` expose untraversed reparse paths with `UWMIG022`. Target inspection failures prevent a clean mechanical result.

## Verification and project-item decisions

`verify` rechecks the current target's known incompatible UWP APIs/namespaces, activation declarations, project items, inventory and target-project graph. It updates mechanically owned report facts, not application source. `--target-project` selects a contained supported target after a project rename.

Known incompatible contracts include `Window.Current`, UWP window/dispatcher APIs, view-bound calls, unsupported XAML controls and UWP project settings. Findings retain rule IDs, paths, lines and required resolutions in `mechanicalVerification.incompatibleUwpResiduals` and `UWMIG017`. Recording implementation cannot clear these checks. Comments, examples in strings, build/evidence directories and preserved `.uwp-source` files are excluded from target API checks.

`create` records remaining migration work without requiring a fully repaired target. Passing `verify` does not prove that the app compiles, launches, preserves resource precedence or handles activation, side effects and runtime behavior correctly.

`decide-project-item` handles the report's decision-required Content/PRIResource entries using authoritative evaluated path, metadata and ownership facts. The six strategies are `sdk-default-item`, `explicit-target-item`, `copied-linked-content`, `target-owned-replacement`, `target-not-required`, and `intentionally-not-migrated`. Use exact item IDs or unambiguous prefixes and the required rationale/evidence; this is not a way to rewrite arbitrary report status fields.

## TODO implementation bookkeeping

`todo status/record` read the current report and implementation history only. Pending required implementation takes priority, followed by other pending TODOs. When no implementation remains, `implementation-review` directs the agent to build, launch and validate the TODO completion conditions; it is not an automatic correctness verdict. Guidance retains detection facts, candidate strategies, risks, completion conditions and `classification.discriminatingTests`, not machine surface/check bindings.

`record` accepts `implemented` or `failed`, retains concise summaries, failure signatures, retry notes and evidence paths, and reports `verificationStatus: not-assessed` with `verificationScope: implementation-bookkeeping`. A TODO's latest recorded outcome determines implementation status. Existing history survives target changes and TODOs leaving the current report. Mechanical TODOs describe detected obligations and have no independent status label.

`discover` adds a genuinely new migration obligation with category, origin, phase, signature, evidence and touch/conflict scope. Record ordinary compiler/runtime failures against the existing TODO rather than manufacturing a new obligation for each diagnostic. Declared strategies are non-exhaustive; the source contract determines the implementation.

Report schema is `2.0`, without the old validation/state-plan fields, affected-surface IDs or structured completion-check protocol. TODO history is schema `4.0` at `.migration-evidence/todo-progress.json`, containing per-TODO implementation/failure events and optional `firstDevelopmentStartedAt`. Approach-selection history and redundant event sequence/attempt counters are not part of this format. Unsupported formats fail explicitly without replacement or automatic conversion. Start with a fresh target rather than editing schema numbers or overwriting prior repaired work.

## First implementation pass

Before the first target development build/run, complete and record the source implementation for every current TODO, regardless of priority. This includes genuinely new obligations discovered before that attempt. Source changes are not yet build/runtime verified: do not claim otherwise or mark incomplete work implemented merely to pass the gate. Human validation obligations remain separate.

When the host supports delegation, execute independent first-pass repairs with concurrent subagents. Partition by disjoint touched files and conflict/shared-contract boundaries, assign overlapping TODOs to one owner, and keep shared project/resource/startup edits under one owner. Give each child its relevant guidance, explicit file ownership, shared interfaces, and a prohibition on target/library build, launch and UI operations. Children return code changes, covered obligations and blockers. The parent integrates every group, reviews the combined source, and records the completed implementations before the common build. Unsupported delegation or inseparable work uses one owner without bypassing the ordering.

`todo status` exposes `pendingFirstPass`, counting pending current TODOs before development begins, and `firstDevelopmentStartedAt`. The first `dev build` or `dev run` checks implementation records under the report transaction lock and reports pending TODO IDs without invoking WinApp if any remain. With no pending implementations, it persists `firstDevelopmentStartedAt` before invoking the first attempt. Invalid build arguments do not release this gate.

This is a one-time ordering constraint: once an allowed attempt begins, a failed build, reopened TODO or later discovery does not block ordinary iterative build/run and native UI validation. Malformed implementation history fails explicitly.

## Target development

`dev build` invokes released WinApp CLI with `run <project> --no-launch --json`. `dev run` uses `run <project> --detach --json`; `--debug-output` instead requests foreground runtime diagnostics. Build-selection options are forwarded as configuration, architecture, runtime, framework and explicit Name=Value properties.

Build/run stdout and stderr are saved under `.migration-evidence/development`. Result parsing preserves real exit codes, structured-output errors and infrastructure failures. A detached launch must return a positive process ID. These observations are diagnostics, not an application-equivalence verdict.

Only one development build/run can use a target at a time. Its lock is independent of the report/TODO transaction lock; status, implementation records and discoveries remain available while the external WinApp process runs.

Use released `winapp ui` directly for target inspection and interaction. Identify the target's windows from the PID returned by `dev run`, recheck after restart, and do not confuse unrelated app instances or PickerHost windows with the target. WinApp owns UI argument handling and automation; the migration product does not issue signed launch records or maintain window bindings.

Save any explicitly requested screenshots or other validation output inside the target workspace. Nothing captures screenshots automatically. Refer to `winapp ui --help` for supported operations and selectors.

The UWP-specific hook routes WinApp build/run through `uwp dev`, while allowing native WinApp UI and informational `--help`. With plugin data available it remembers an active migration session across directory changes. It has no declarative policy contract or general-purpose policy engine. It helps maintain workflow ordering; it is not a security sandbox or a correctness verifier.

## Review and handoff

After the integrated build and launch, run `verify` and validate every TODO's completion conditions and discriminating tests. Select source review, targeted unit/integration tests, activation exercises, UI interaction or human validation according to the actual obligation. Record failures against their existing TODO, repair and repeat; do not stop at a successful build or a visible first window.

Report actual mechanical checks, build/run observations, TODO repairs, checks performed with their outcomes, remaining failures and unverified behavior. Semantic review of startup/resources, business behavior, lifecycle, timing, visuals and accessibility remains necessary. Budgets, no-progress stopping and independent application evaluation belong to the calling host.
