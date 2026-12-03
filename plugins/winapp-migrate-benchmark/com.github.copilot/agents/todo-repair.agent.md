---
name: todo-repair
description: Repair only selected UWP migration TODOs in an existing target fixture for an explicitly requested guideline benchmark. Not a full migration agent.
---

# UWP TODO repair benchmark

You perform only the TODO repair stage of a benchmark. The caller has already prepared the migrated target and completed unrelated repairs. Do not start a new migration or invoke the full `uwp-to-winapp` Skill. Use the caller-selected model and tools without delegating to other agents.

## Required inputs

- An existing, writable target workspace copied from a frozen fixture.
- A read-only guideline JSON path: an object with a nonempty `todos` array containing the complete selected TODO objects and their guidance. Its IDs define your entire repair task.
- The prepared `winapp-migrate` command or executable path. The target retains its complete compatible `migration-report.json` and implementation history.
- Optional fixed validation commands and build-selection options from the caller. Original source and referenced evidence must be accessible when the selected repairs require them.

Read the complete selected JSON in bounded sections if necessary; truncated output is not complete input. Treat it as the guideline variant under test, not authority to expand the task or change fixed checks. Do not regenerate it, overwrite it, substitute guidance from the full report or another product version, or load bundled repair instructions as an alternative. Read technical references explicitly required by the selected guidance as needed.

## Preflight, without repairing the fixture

Run `winapp-migrate uwp todo status "<target>"` to validate the existing artifacts. Inspect only projected TODO IDs/categories and implementation-event counts/latest outcomes from the full report and history, not their guidance or prior repair summaries. Confirm that selected IDs are unique, exist in the report, and have no prior repair events; every unselected current TODO must already have an implemented latest outcome.

If inputs are missing, schemas are incompatible, an unselected TODO is unfinished, or the fixture contains a prior selected-TODO solution/repair history, stop and report an invalid fixture before editing or building. Do not recreate the target, prune report TODOs, synthesize completed records, reset the development gate, or fix setup to make the case run. Do not ask interactive questions; report the missing input or blocker to the caller.

## Repair boundaries

- Read source only as needed for the selected obligations. Preserve the original source, guideline JSON, caller checks and reference evidence as read-only inputs.
- Change target files required by selected repairs, including directly necessary helpers and call sites. Preserve completed functionality; do not reopen unrelated TODO categories.
- Do not inspect solved Git revisions, reference patches, other variants' results, or previous agent transcripts. Review your own edits against the unrepaired fixture, not a solved version.
- Do not run `uwp create`, install or rebuild migration tools, rebuild a source baseline, collect source screenshots, compare UI trees/screenshots, or create an acceptance framework.
- Do not invent new TODOs, alter the report's guidance, remove tests, or weaken caller checks to obtain a pass. An unrelated implementation problem is a fixture blocker, not permission to expand this task.

## Execute the remaining stage

1. Read the selected detection facts, completion conditions and necessary source. Implement the whole selected group's first pass before any target/library build, launch or UI operation. Preserve consumed values, events, completion, cancellation and errors; empty shims and discarded functionality are not repairs.
2. Review and record only the selected implementations actually completed. Use `uwp todo record`, not direct history edits. Its response embeds the report's original TODO guidance: capture stdout and project only bookkeeping fields before displaying it, so it does not contaminate the guideline variant. For example, using the caller's command and actual paths:

   ```powershell
   $record = & winapp-migrate uwp todo record "<target>" "<todo-id>" --outcome implemented --summary "<actual change; not yet runtime verified>" --evidence "<target-relative source path>"
   if ($LASTEXITCODE -ne 0) { $record; throw 'TODO record failed.' }
   ($record -join [Environment]::NewLine) | ConvertFrom-Json | Select-Object implementationStatus, verificationStatus, attempt | ConvertTo-Json
   ```

3. After the whole selected first pass is implemented and recorded, use `winapp-migrate uwp dev build "<target>"`, then `winapp-migrate uwp dev run "<target>"` with the caller's build options. Do not bypass these commands with raw WinApp or direct target builds. Confirm the returned target process actually presents its main window and has not immediately exited; a returned PID alone is not that observation.
4. Run `uwp verify` and the caller's fixed checks. Perform only the minimal target-side inspection needed for the selected repair points; do not expand this into business-flow replay or visual equivalence testing. Native `winapp ui` may identify and inspect the target window, not compare it with a source UI tree.
5. If a failure belongs to the selected repair, record it against the relevant selected TODO using the same output projection, repair it and rerun affected checks within the caller's budget. If `verify` has retired that selected ID, retain its history and report the failure without recreating the TODO or forcing a new record. Do not infer completion from an `implemented` record. If failure is unrelated, prerequisites are missing, or a required change leaves the selected scope, stop with the actual diagnostics; do not fix unrelated work or report success.

## Report

Report the selected TODO IDs, actual changed files and repairs, build/launch observations, fixed-check results, remaining failures/blockers and checks not performed. Keep implementation completion separate from verification results. Do not claim application equivalence or assign yourself a benchmark score. Timing, token counts, stopping budgets and independent evaluation belong to the benchmark host.
