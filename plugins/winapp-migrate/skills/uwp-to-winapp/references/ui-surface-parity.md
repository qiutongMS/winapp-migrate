# Target surface reachability experiment

Use this guide to prepare `.migration-evidence\state-plan.json`. The
[schema 3.0 definition](surface-plan-v3.schema.json) specifies the input
structure. Source runtime, source tree binding and cross-framework UIA
comparison are unavailable in this profile.

## Inventory and identities

Run `winapp-migrate uwp source inventory "<target>"`. Account for each source
definition exactly once with kind `window`, `page`, `dialog`, `flyout` or
`user-control`. Review startup/navigation and runtime-created UI beyond static
discovery; a tool limitation is not a reason to drop a required surface.

Each required surface needs destination-specific `targetIdentity` landmarks.
Specify `type` and `automationId` or stable `name` (or both). Each landmark must
have exactly one observed visible match (`isOffscreen: false` on the landmark
itself). Offscreen provider hosts do not suppress explicitly visible descendants.
Use a page-owned root or heading, not a shared window or navigation button.
Missing, hidden, ambiguous or unobserved landmarks cannot prove arrival.
Successful invoke or any tree change is insufficient.

Optional `isEnabled`, `isSelected` and `hasKeyboardFocus` constrain explicitly
required scene state. Omitted properties, unrelated data, hierarchy and incidental
focus are not identity requirements. Increase capture depth only as needed to
observe landmarks, not to reconstruct a complete matching tree.

Replace this example with the actual inventory and target identities:

```json
{
  "schemaVersion": "3.0",
  "surfaces": [
    {
      "id": "startup",
      "kind": "page",
      "disposition": "required",
      "sourceDefinitions": ["Views/MainPage.xaml"],
      "criticality": "required",
      "targetIdentity": [
        { "type": "Pane", "automationId": "MainPageRoot" }
      ],
      "navigation": { "requiredActions": [], "treeProbeIndex": 0 },
      "source": { "status": "not-run", "evidence": [] },
      "target": { "status": "not-run", "evidence": [] },
      "comparison": { "status": "not-run" }
    }
  ]
}
```

Excluded surfaces need a concrete reason, `navigation: null`,
`targetIdentity: []`, and excluded source, target and comparison statuses.

## Seal and navigate

Seal with `closure seal-contract` before workflow/target operations. Schema 3.0
freezes obligations and identity landmarks, not draft navigation recipes.
Missing, duplicate, extra or kind-mismatched definitions fail inventory.
`seal-contract --extend` only appends entries before workflow activity.

Declare each actual route from source understanding before target capture.
Set `startSurfaceId` for a previously reached parent; omit it only for a fresh
launch before state-changing actions. Initial inspect is probe 0, actions are
consecutive probes 1..N, and final inspect is N+1. Zero-action startup uses only
inspect at 0.

```json
{
  "startSurfaceId": "startup",
  "requiredActions": [
    { "id": "open-settings", "probeIndex": 1, "command": ["invoke", "Settings"] }
  ],
  "treeProbeIndex": 2
}
```

Run `closure attest` for a current canonical build and stable replay. Prefer
`closure navigate "<target>" --surface "<surface-id>" --window <target-hwnd>`.
It authenticates the parent's current proof, checks its landmarks, executes
ordered actions, stops on failure, and requires destination landmarks in the
final observation. Complete recorded/current tree equality is not required.

Manual `closure capture --surface` and `record-surface` require the full ordered
trace with initial inspect. A supported partial observation can establish
reachability if it observes all required landmarks. Failed or interleaved actions,
stale evidence, changed receipts and foreign window ownership cannot be omitted.

## Changes and completion

After target changes, attest and recapture. Use `attest --force-replay` to relaunch
an unchanged valid build. Current proofs preserve collection-time identity after
window closure, but new capture/navigation needs a live authenticated replay.
New build, changed inputs, contracts, selectors, evidence or rule identity can
invalidate proof. This experiment uses a distinct rule identity; do not reuse
full-profile proof or any other group's workspace.

Use `closure rebind-selector` only to correct a locator while preserving the
declared action and payload; collect new target probes. Do not edit verdicts,
signatures or evidence manually.

`closure finalize --strict` requires current project/launch, inventory and
authenticated reachability for every required target. Source/comparison stay
not assessed and may produce human-validation handoffs, never parity success.
Target screenshots are supporting target evidence, not source comparison.
Machine completion does not establish full behavioral, visual or business
equivalence. Repair independently confirmed defects, not absent comparison
evidence or framework tree differences.
