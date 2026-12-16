# UWP pipeline reference

Start with the [repository code guide](../README.md) for entry points and developer commands, and the [UWP Skill](../plugins/winapp-migrate/skills/uwp-to-winapp/SKILL.md) for the agent procedure.

The product performs mechanical conversion, TODO repair bookkeeping, and target development. It does not implement machine acceptance, source execution/capture/comparison, surface plans, or a proof-based completion workflow.

## Host prerequisites

Use Windows, the .NET 10 SDK, PowerShell 7, and released WinApp CLI v0.8.0 or later. The migrated target additionally needs the Windows SDK, Windows App SDK, deployment model and permissions selected by that project.

Development resolves WinApp CLI from `--winapp`, `WINAPP_MIGRATE_WINAPP_PATH`, or PATH, in that order. The product does not build or launch the original classic UWP app; inspecting that source at runtime requires a separate workflow and its own prerequisites.

## Commands

```text
winapp-migrate uwp create <source> --output <target>
winapp-migrate uwp verify <target> [--target-project <relative-project-path>]
winapp-migrate uwp decide-project-item <target> <item> <strategy> <rationale>
winapp-migrate uwp todo status <target> [--cursor <cursor>]
winapp-migrate uwp todo show <target> <todo-id> [--cursor <cursor>]
winapp-migrate uwp todo record <target> <todo-id> --outcome <implemented|failed> --summary <text>
winapp-migrate uwp todo discover <target> <todo-id> --category <category> --priority <priority> --summary <text> --reason <text> --phase <phase> --signature <signature> --evidence <path>
winapp-migrate uwp dev build <target>
winapp-migrate uwp dev run <target> [--debug-output]
winapp-migrate uwp dev ui <target> -- <winapp-ui-arguments>
```

Use each command's `--help` for evidence, build-selection and project-item options. `create` accepts `--package-identity <guid>` and `--portable-report` to stabilize template identity and relocate target-root addressing; portable reports still depend on the recorded source checkout.

## Mechanical safety and inventory

Mechanical input is one explicit entry directory containing exactly one top-level C# UWP `.csproj` and at most one top-level Windows foundation manifest. Missing or ambiguous entry projects and invalid project XML are rejected before scaffold writes; a manifest without an entry `.csproj` is not supported. A manifest-less project explicitly declaring UAP is supported. The source project does not need to build or launch, and input validation does not establish a runnable source baseline. Unrelated projects and arbitrary `<Project/>` inputs are rejected. Nested project files are preserved as references rather than silently incorporated into entry compilation.

The official `winui` template owns target SDK, minimum OS, package identity and desktop bootstrap. `UWMIG020` records declared target profile facts and bounded original entry-project/manifest support-profile declarations, citing preserved source evidence without evaluating imports, conditions or expressions. It requires evaluated version/deployment decisions and explicit reconciliation of conflicting declarations or intentional minimum-OS relaxation; neither silently retaining the scaffold minimum nor copying the highest source version is a compatibility decision. Packaged/unpackaged activation and versioned background, OAuth or capture support must be checked against the selected release; historical unsupported lists are not universal policy. HWND-initialized `Windows.UI.Popups.MessageDialog` remains supported. Modernization is optional, not permission to change source behavior.

C# namespace edits use syntax nodes and project declaration/shadow guards. Emitted platform references are rooted where necessary; application namespaces and matching XAML identities remain unchanged. Literals, comments, XAML text and ordinary business resource keys are preserved. XAML edits affect actual namespace declarations, and `.resw` edits affect recognized WinRT attached-property keys. These conservative syntax rules are not a semantic compiler or proof of one-to-one SDK mappings. Reflection/serialized type text receives provisional `UWMIG019` review.

Dispatcher rewriting is limited to a proven Page's unqualified/inherited access with no conflicting source or partial members. Other receivers and callback dispatch remain TODOs. `RunAsync` is not blindly replaced with `TryEnqueue`: owner, ordering, completion, errors, rejection and cancellation require source-specific evidence. Unknown encodings retain source bytes and explicit inspection failures. Window/view, display, picker and selector guidance distinguishes detection from API identity, effective scope, reachability and SDK behavior.

Physical preservation is separate from active SDK ownership. Supported classic Compile/Page declarations establish source activity; inactive, nested, conditional or otherwise unproven inputs and build controls remain under `.uwp-source` rather than becoming active SDK glob inputs. Source exclusion/default-item switches and custom build controls prevent optimistic default ownership inference. Conflicting MainWindow definitions and rebinding callers/code-behind pairs remain references until explicitly ported. `UWMIG018` records semantic source-build obligations, including cited `LangVersion` declarations and required compiler/source-generator output without blindly copying language settings or evaluating source imports; use the TODO workflow rather than project-item decisions for these construction choices.

Content/PRIResource accounting retains attribute/element metadata and refuses unknown operation/conditional semantics or duplicate declarations. A `.resw` extension alone does not establish default PRI ownership. Stable identity includes ancestor and ordered Choose context, so source declaration changes reopen decisions. `sourceDeclaration` and `sourceContext` record current original-source facts without executing source imports.

Target-graph verification follows evaluated ProjectReference edges recursively and checks discovered nested default-item roots. Missing/external references and accidental compilation/generation overlap remain failures. Legitimate shared None/content and intentional linked/explicit sources are not inherently errors. Default-item checks are bounded to recognized SDK definition origins; unusual providers require explicit build/profile review.

Guidance locations address target-relative evidence, usually `.uwp-source/<original-path>.reference`. Preserved files are historical snapshots; current declaration/context facts come from `source.root`. Do not overwrite the original source or confuse those identities. Binary references and excluded DLL assets remain dependency evidence. Public `.cer` certificates are not private signing keys; their runtime/trust use needs review, while private key material remains excluded.

`UWMIG003` remains one TODO with the existing JSON contract and execution gate. Internal case classification dispatches declared package compatibility, inspected source-library integration, associated browser-control contracts and unresolved dependency evidence to separate guidance builders. Equivalent unconditional package declarations share a fact while retaining every source location; different versions or resolution states are not merged, and unresolved/conditional declarations retain separate facts. Package replacement/adapter alternatives apply only to declared packages; inspected library references receive graph, library-internal API and target-ownership guidance. Conditional, missing or uninspectable declarations receive resolution guidance rather than an assumed replacement or port.

Consumer evidence samples dependency-related C# constructions, typed member uses, qualified/aliased static uses, XAML attributes and associated callbacks independently. Separate finite budgets and per-type/namespace grouping keep repeated controls from crowding out code-only consumers. Both `Name` and `x:Name` identify XAML receivers; unaliased framework short-name chains are conservatively omitted rather than presented as external dependency candidates. Explicit aliases and qualified vendor types remain eligible. Facts cite preserved source locations and report omitted coverage; syntax/import associations do not establish package/project binding, active compilation or reachability. The browser strategy is scoped to controls whose associated callbacks contain browser API type evidence, not similarly named packages or unrelated WebViews. It separates initialization/assets, state/providers, projection choice, synchronous results and lifetime/error obligations. Completion distinguishes implementation review and minimal checks from unverified behavior; complex automated UI acceptance is not required.

`UWMIG004` likewise remains one TODO, selecting activation-payload, asynchronous-owner, persistence and callback-context investigations from bounded original C#/XAML evidence. It cites preserved original members and type-use associations, not a proven call graph or evaluated build membership; unreadable, ambiguous and omitted source remains explicit. The first implementation pass must trace the actual entry/content path and complete owned-instance chain, including navigated-away pages, pending work and state capture before disposal. Implementation review, minimal observed behavior and unverified behavior are separate; complex automated UI acceptance and exhaustive race/restore matrices are outside TODO optimization.

`UWMIG007` keeps the existing confirmed-platform `Window.Current` trigger and one TODO, grouping immediate member syntax into compositor, content/activation, dispatcher-owner and unclassified investigations. The specific `Window.Current.CoreWindow.Dispatcher` chain also selects the existing dispatcher-owner group; other CoreWindow operations do not inherit that classification. Only present groups receive strategies, with at most two bounded examples per group and a separate field/property-initializer summary; every detected location remains listed. Existing visuals, elements and windows are ownership candidates, not automatically selected owners. Initializer hints do not follow deferred functions or prove execution timing. Facts describe the generated target snapshot, not later-edited code or runtime behavior; unknown identities remain under `UWMIG023`, direct Bounds uses remain under `UWMIG008`, and dispatch semantics reuse `UWMIG005` where applicable.

Inventory counts describe disposition of eligible inventoried paths, not byte equality, active compilation, opaque-directory completeness or behavior. `coverageStatus` and `uninspectedSourcePaths` expose untraversed reparse paths with `UWMIG022`. Target inspection failures prevent a clean mechanical result.

## Verification and project-item decisions

`verify` rechecks the current target's known incompatible UWP APIs/namespaces, activation declarations, project items, inventory and target-project graph. It updates mechanically owned report facts, not application source. `--target-project` selects a contained supported target after a project rename.

Known incompatible contracts include `Window.Current`, UWP window/dispatcher APIs, view-bound calls, unsupported XAML controls and UWP project settings. Findings retain rule IDs, paths, lines and required resolutions in `mechanicalVerification.incompatibleUwpResiduals` and `UWMIG017`. Recording implementation cannot clear these checks. Comments, examples in strings, build/evidence directories and preserved `.uwp-source` files are excluded from target API checks.

`create` records remaining migration work without requiring a fully repaired target. Passing `verify` does not prove that the app compiles, launches, preserves resource precedence or handles activation, side effects and runtime behavior correctly.

`decide-project-item` handles the report's decision-required Content/PRIResource entries using authoritative evaluated path, metadata and ownership facts. The six strategies are `sdk-default-item`, `explicit-target-item`, `copied-linked-content`, `target-owned-replacement`, `target-not-required`, and `intentionally-not-migrated`. Use exact item IDs or unambiguous prefixes and the required rationale/evidence; this is not a way to rewrite arbitrary report status fields.

## TODO implementation bookkeeping

`todo status/show/record` read the current report and implementation history only. They do not load a surface plan, fingerprint the app or assess runtime evidence. Pending required implementation takes priority, followed by other pending TODOs; when no implementation remains, the next phase is `implementation-review`, not an acceptance gate.

`status` returns counts and a compact index of every current TODO, including its ID, summary, priority, implementation status, location count and `showCommand`. It does not duplicate each TODO's guidance or human-validation handoff. `show` returns the original TODO, including all guidance fields, with its implementation history and unverified handoffs. Neither operation marks guidance as read or authorizes implementation.

`status` and `show` use a versioned JSON page envelope with `entries`, `contentVersion`, `offset`, `hasMore`, and, when needed, `nextCursor` and `nextCommand`. Each output is at most 8192 UTF-8 bytes including its trailing newline. Read one page per tool invocation and follow `nextCommand` until `hasMore` is false; a loop that prints multiple pages in one shell response can exceed the host's output limit despite each CLI page being bounded. Entries contain an original JSON Pointer `path` and its `value`; the empty path addresses the whole document. Large objects/arrays are divided into child entries without dropping fields. A string too large for one entry is delivered as ordered `text` parts at the same path with UTF-16 `textOffset` and total `textLength`; concatenate the parts without interpreting them as new facts. Empty collections, nulls and original text remain intact. Offsets count entries, not TODOs.

Continuation cursors bind to the exact displayed content version, including implementation history. If that content changes during reading, the command rejects the stale cursor explicitly; restart that read without `--cursor` rather than mixing versions. This pagination changes CLI display only, not report or history schemas. Continuation and per-item commands use PowerShell single-quoted arguments.

`record` accepts `implemented` or `failed`, retains concise summaries, failure signatures, retry notes and evidence paths, and reports `verificationStatus: not-assessed` with `verificationScope: implementation-bookkeeping`. Its response is a compact acknowledgement with the TODO ID, implementation status, attempt, next operation and `showCommand`; use `show` to read guidance/history instead of repeating them on every record. Existing history survives target changes and TODOs leaving the current report. Legacy approach metadata remains readable and inert; it neither grants retry permission nor establishes success.

`discover` adds a genuinely new migration obligation with category, origin, phase, signature, evidence and touch/conflict scope. Optional repeatable `--affected-state` values are descriptive application/business-state context, serialized as `affectedStates`; they neither identify a surface plan nor generate machine acceptance checks. Record ordinary compiler/runtime failures against the existing TODO rather than manufacturing a new obligation for each diagnostic. Declared strategies are non-exhaustive; the source contract determines the implementation.

Report schema is `2.0`; older reports are rejected rather than inferred or upgraded. The report retains mechanical facts and checks, implementation/review guidance, and descriptive affected states. It no longer declares a state plan, source baseline, target replay, parity verdict, surface assertions or build attestations. `implementation-review` describes source-contract review, not evidence-backed terminal acceptance. Completion conditions distinguish implementation work from later build/runtime observations, and `show` keeps non-mechanical review and unexercised behavior in its human-validation handoff even after implementation is recorded.

TODO history still uses schema `3.1` at `.migration-evidence/enforcement/todo-progress.json`, including the optional `firstDevelopmentStartedAt` timestamp. History schema `3.0` remains readable and is upgraded on the next bookkeeping write without discarding history; earlier unsupported schemas still fail explicitly. Old acceptance artifacts are neither consumed nor rewritten.

## First implementation pass

Before the first target development build/run, complete and record the source implementation for every current TODO, regardless of priority. This includes genuinely new obligations discovered before that attempt. Source changes are not yet build/runtime verified: do not claim otherwise or mark incomplete work implemented merely to pass the gate. Human validation obligations remain separate.

When the host supports delegation, execute independent first-pass repairs with concurrent subagents. Partition by disjoint touched files and conflict/shared-contract boundaries, assign overlapping TODOs to one owner, and keep shared project/resource/startup edits under one owner. Give each child its relevant guidance, explicit file ownership, shared interfaces, and a prohibition on target/library build, launch and UI operations. Children return code changes, covered obligations and blockers. The parent integrates every group, reviews the combined source, and records the completed implementations before the common build. Unsupported delegation or inseparable work uses one owner without bypassing the ordering.

`todo status` exposes `pendingFirstPass`, counting pending current TODOs before development begins, and `firstDevelopmentStartedAt`. The first `dev build` or `dev run` reads the current report and implementation history, selects the target project, validates build arguments, checks every current TODO, and persists `firstDevelopmentStartedAt` within one workspace state critical section. TODO discovery, implementation recording and mechanical report updates use the same state lock, with report locks acquired afterward where needed. A discovery committed before first admission must be implemented; a discovery committed afterward does not reopen the gate. Pending implementations prevent invoking WinApp. No separate approval or acceptance command is required.

The state lock is released before invoking external development commands. A separate development-operation lock serializes build, run and UI operations through diagnostic and launch-record persistence, without blocking TODO status, show, record or discovery for the duration of a build or foreground diagnostic run. Lock order is development-operation (when needed), then workspace state, then report; TODO bookkeeping never acquires the development-operation lock.

This is a one-time ordering constraint: once an allowed attempt begins, a failed build, reopened TODO or later discovery does not block ordinary iterative build/run/UI. Malformed implementation history fails explicitly; existing acceptance artifacts cannot authorize the first attempt.

## Target development

`dev build` invokes released WinApp CLI with `run <project> --no-launch --json`. `dev run` uses `run <project> --detach --json`; `--debug-output` instead requests foreground runtime diagnostics. Build-selection options are forwarded as configuration, architecture, runtime, framework and explicit Name=Value properties.

Build/run/UI stdout and stderr are saved unchanged under `.migration-evidence/development`. The CLI returns a bounded, error-first diagnostic index with counts, explicit omission/truncation flags and `ResultPath` pointing to the complete result and diagnostic groups. `OutputPath` and `ErrorPath` retain all original output, including warnings, exception details and unrecognized lines; use `--raw-output` on build/run/UI to print those streams unchanged. Reported diagnostics are evidence, not root-cause analysis. Wrapper-only errors such as `MSB3073` explicitly indicate that the underlying compiler diagnostic may be missing; do not infer a source fix or silently rerun with different build properties. Build/run result parsing preserves real exit codes, structured-output errors and infrastructure failures. These diagnostic observations are not an application-equivalence verdict.

A successful detached launch records both the OS PID and process start time. The record is signed with the existing Windows user key `WinAppMigration.StateClosure.v1` so existing development records remain usable. This is same-user tamper evidence, not an OS security boundary against arbitrary code running as that user.

`dev ui` authenticates the launch record and requires a live matching process. Use unbound `list-windows` for discovery. Other operations require one explicit `-w/--window` owned by the launched process. A trusted Windows `PickerHost` under `SystemApps` is allowed only when its live owner chain reaches that process. Ownership is checked before and after the operation; closing a window/process can succeed, but later commands need a new live launch.

Window/output options accept separated, `=` and `:` forms, including `-w 42`, `--window=0x2a`, and `-o:path`. Alternative app/PID selectors, ambiguous window options and output paths outside the target are rejected. Screenshots require an explicit contained output; none are captured automatically.

The Skill hook denies raw WinApp build/run/UI and opaque/dynamic launchers in an active migration session, even after changing the shell working directory. Informational `--help` remains available. Use the development gateway for target operations; the hook itself does not establish correctness.

## Review and handoff

Report actual mechanical checks, build/run observations, repaired and remaining TODOs, and behavior that has not been validated. Semantic review of startup/resources, business behavior, lifecycle, timing, visuals and accessibility remains necessary. Neither implementation bookkeeping nor UI observations prove those obligations automatically.

Budgets, no-progress stopping and any independent application evaluation belong to the calling host. The migration product has no acceptance finalization, terminal disposition, canonical proof, source/UIA comparator or automatic screenshot/report-rendering step.
