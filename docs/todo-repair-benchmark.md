# TODO guideline repair benchmark

This branch adds a separate benchmark-only Copilot plugin for the TODO repair stage. It does not change the production plugin, mechanical migration, production commands, the normal migration Skill, or the first-pass gate. It supplies no test cases and introduces no new scoring system.

## Agent entry

The plugin agent is `winapp-migrate-benchmark:todo-repair`. Its source is [`todo-repair.agent.md`](../plugins/winapp-migrate-benchmark/com.github.copilot/agents/todo-repair.agent.md), registered through the benchmark plugin's `extensions.com.github.copilot.agents` directory.

Load only `plugins\winapp-migrate-benchmark` for the isolated session, not the normal `plugins\winapp-migrate` plugin. The benchmark plugin has no migration Skills or hooks: a broadly triggered full migration Skill must not silently inject a different workflow/guideline. The prepared migration executable is supplied separately and still enforces its normal first-pass gate. For a local checkout, Copilot CLI can mount the benchmark plugin and select the agent explicitly:

```powershell
copilot --plugin-dir "C:\path\to\winapp-migrate\plugins\winapp-migrate-benchmark" --agent winapp-migrate-benchmark:todo-repair
```

The benchmark host supplies the task inputs below in a fresh session. Do not enable a globally installed normal migration plugin in that session. A host that supplies agent instructions directly can use the Markdown body as its fixed prompt instead; it must not also invoke the full migration Skill. No model is pinned in the agent file; keep the host-selected model, tool permissions and budgets identical across variants.

## Inputs supplied by the case author

| Input | Contract |
|---|---|
| Target workspace | A fresh writable copy of an already mechanically migrated fixture. Most repairs are complete; the selected group remains entirely unrepaired. |
| Guideline JSON path | A read-only JSON object with a nonempty `todos` array. Use the complete selected TODO objects, including IDs, facts, locations and guidance, rather than only IDs or summaries. This file defines the selected scope and guideline variant. |
| Migration command | A prepared `winapp-migrate` command or executable path, with WinApp CLI and the target's build prerequisites already available. Tool installation/build is not part of the repair task. |
| Source/evidence | Original source and any preserved references required by the selected TODOs. Keep them accessible and read-only; the recorded source root must resolve on the test machine. |
| Fixed checks/options | Optional existing validation commands and build options, declared before running either variant and unchanged between them. |

Tell the agent the actual workspace, JSON and executable paths explicitly; do not rely on it discovering a case or choosing a TODO category. If there are no extra fixed checks, say so. The JSON is a scoped copy of existing report TODO objects, not a new migration-report format.

The target must retain a complete valid `migration-report.json` and honest implementation history compatible with the tool. This branch uses report schema `2.0` and history schema `4.0` at `.migration-evidence/todo-progress.json`. Unsupported older reports must not be made compatible by changing version strings. Build version-appropriate fixtures outside the measured run.

Prefer constructing the fixture with `uwp create --portable-report` so its target-root addressing survives copying to a new work directory. This is case preparation, not a command for the repair agent. Portable reports still require their recorded original source to remain accessible; do not time target/source path repair as guideline work.

Prepare bookkeeping outside the measured run using normal tool commands: unselected current TODOs have actual completed code and an `implemented` latest record; selected IDs have no previous repair events. Do not delete unselected report TODOs, fabricate records or bypass the gate to obtain a runnable benchmark.

`todo status` is a lightweight artifact check, not a per-ID listing. To check isolation, project only IDs/categories from the full report and event counts/latest outcomes from history. Do not display the full report guidance or previous repair summaries to the agent.

The selected guideline JSON does not replace the full report. Two guideline variants may intentionally differ from the guidance embedded in that frozen report. The agent therefore uses only the supplied JSON as its repair guidance and projects `todo record` responses down to bookkeeping fields; those responses otherwise include the full original TODO and could leak a different guideline.

## Keep the fixture independent

Freeze the unrepaired target as the starting snapshot. If using Git, do not seed the task as an unstaged reverse patch against a solved HEAD: inspecting that diff would reveal the answer. Do not expose solved reference patches, selected-TODO repair histories, previous agent transcripts or another variant's output in the workspace.

For each trial, copy the same frozen fixture to a new work directory and start a new agent session. Resolve target/source paths and validate the fixture before timing the agent. Do not reuse the output of one variant as the input of another.

The caller supplies the cases; this agent neither creates cases nor repairs fixture setup. An unfinished off-scope TODO, incompatible report, missing source root or unrelated build failure is an invalid/blocked trial, not another migration task.

## Measured work

The measured task is:

**Selected JSON and necessary source -> entire selected first-pass repair -> implementation records -> common build/run -> mechanical verify and fixed/minimal repair-point checks -> concise report.**

There is no mechanical `create`, full TODO replanning, source runtime baseline, UI-tree comparison, screenshot comparator, automatic business replay or full acceptance stage. Target UI inspection remains available only to confirm launch and inspect the selected repair points.

All selected repairs precede the common first build/run. Unselected repairs are already complete in the fixture; the agent must not reopen them. The normal product gate remains intact, including its one-time behavior if the fixture already has a legitimate prior development marker.

Failures attributable to selected repairs may be iterated within the host's budget. Unrelated failures stop the trial with diagnostics rather than expanding scope. Caller checks remain read-only and must not be weakened or replaced with checks derived from a more permissive guideline.

## Comparing guideline variants

Hold target code, source, selected TODO identities/detection facts, agent instructions, model, tools, prerequisites, build options and evaluation checks constant. Vary only the selected guideline. A different tool build or fixture is another experiment and must not be silently mixed into a guideline-only comparison.

Use the host's existing timing, token and command traces. First compare the actual repair against the fixed checks and resulting code; then compare elapsed time, token usage and build/repair iterations. An agent's `implemented` record or self-reported success is not an independent correctness verdict. Keep unchecked behavior explicit rather than introducing a full-app equivalence requirement.
