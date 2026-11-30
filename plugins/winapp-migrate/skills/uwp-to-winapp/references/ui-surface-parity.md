# UI Surface Reachability - T experiment

Use this guide to prepare `.migration-evidence\state-plan.json` and interpret surface results. The [schema 3.0 definition](surface-plan-v3.schema.json) specifies the input structure; the tool validates evidence and derives acceptance.

Prepare this plan after a TODO repair round, not before ordinary development. `todo status/record` and `dev build/run/ui` do not load acceptance plans or require proof binding.

## Plan inputs

Account for each source definition exactly once with kind `window`, `page`, `dialog`, `flyout`, or `user-control`. A `required` surface needs immutable `targetIdentity` landmarks and authenticated navigation ending in a supported target inspection that observes those landmarks. Source capture and comparison are unavailable in this profile; leave their observations not run. An `excluded` surface needs a concrete reason, `navigation: null`, `targetIdentity: []`, and `excluded` source, target, and comparison statuses.

Declare a small set of destination-specific target landmarks before sealing the inventory. Each landmark specifies `type` and an `automationId` or stable `name` (or both). Every landmark must have exactly one observed visible match (`isOffscreen: false` on the landmark itself); provider host flags do not suppress explicitly visible descendants. Prefer a page-owned root or heading, not a shared application window or the navigation button that opens the destination. Missing, hidden, ambiguous, or unobserved landmarks do not prove reachability; a successful invoke or any tree change is insufficient. Increase capture depth only as needed to observe these landmarks, not to match the whole tree. Optional `isEnabled`, `isSelected`, and `hasKeyboardFocus` constrain explicitly required scene state; omitted properties, unrelated text/data, hierarchy, and focus are not identity requirements.

Run `winapp-migrate uwp source inventory "<target>"` before authoring the plan. It lists definition keys and kinds without launching either application or starting evidence operations. XAML roots use their relative file paths; inline XAML and C# popup declarations use `path#L<line>C<column>` keys. Source-only C# analysis resolves aliases and local base-type chains; unresolved custom XAML roots are reported rather than silently omitted. Review startup/navigation and runtime-created UI beyond statically discoverable declarations; a tool limitation is not a reason to drop a required surface.

Minimal startup-page example; replace its ID and source path with the actual inventory:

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
      "navigation": {
        "requiredActions": [],
        "treeProbeIndex": 0
      },
      "source": { "status": "not-run", "evidence": [] },
      "target": { "status": "not-run", "evidence": [] },
      "comparison": { "status": "not-run" }
    }
  ]
}
```

## Navigation and sealing

Seal the inventory with `closure seal-contract` before canonical target acceptance. Required-contract schema `3.0` freezes the obligations and target identity landmarks, not draft navigation recipes. Navigation may remain null during discovery, but declare the actual route from source understanding before target capture. Missing identities require a corrected plan and fresh contract/evidence, not automatic acceptance of previous receipts. Existing required-contract schema `2.0` retains its old immutable navigation and needs a fresh workspace for this lifecycle.

Identify the route's starting surface with `startSurfaceId`; omit it only for a fresh launch before any state-changing action. Probe 0 is a current target inspect. Actions occupy consecutive indices 1..N, followed by a final inspect at N+1. A zero-action surface uses only inspect at index 0:

```json
{
  "startSurfaceId": "startup",
  "requiredActions": [
    {
      "id": "open-settings",
      "probeIndex": 1,
      "command": ["invoke", "Settings"]
    }
  ],
  "treeProbeIndex": 2
}
```

The inventory check still rejects missing, extra, duplicate, or kind-mismatched definitions. `seal-contract --extend` can only append surfaces before canonical target activity; development does not lock inventory establishment. It cannot change established entries.

Use the current replay-owned HWND for target `closure capture --surface`. Submit all navigation probes in their declared order and finish with `inspect --json`. A supported partial target observation can establish reachability alongside the actual authenticated route, but never full tree parity. Use an unbound `closure capture "<target>" -- list-windows --json` for canonical window discovery; use `dev ui` for repair UI.

Prefer `closure navigate "<target>" --surface "<surface-id>" --window <target-hwnd>`. It authenticates the current proof of `startSurfaceId`, checks its landmarks, executes the declared route sequentially under one workspace lock, and stops at the first failed action. Each action still checks live ownership and authenticated history; final inputs are revalidated. Recording requires the destination's final landmarks independently of source/UIA diagnostics. Incidental focus or data may change unless constrained by a landmark. Proof retains the target route for dependent navigation, not a source snapshot. Failed or interleaved actions cannot be omitted.

## Changes and retries

After target changes, run `closure attest` and recapture affected target surfaces. Use `closure attest "<target>" --force-replay` to relaunch an unchanged successfully built target when needed. Committed surface-proof schema `4.0` preserves observations across replays of the same canonical build, target navigation/identity contract, selector generation, and declared inputs. Its `targetRules` identify target validation semantics. Target input, route, identity, raw evidence, or validation-rule changes invalidate incompatible proof. Source observations and comparison-rule versions are not target proof dependencies. Legacy `2.0`/`3.0` proofs require explicit recollection; they are not silently upgraded.

Do not edit frozen navigation commands. If a locator becomes ambiguous while its action and payload remain correct, use:

```powershell
winapp-migrate uwp closure rebind-selector "<target>" --surface "<surface-id>" --action "<action-id>" --reason "<reason>" -- <replacement-ui-command>
```

Rebinding changes only the locator and requires new target probes for that surface. `record-surface` can reuse an unchanged, still-valid probe sequence. Capture and recording check live window ownership. A committed proof retains collection-time identity after the window closes; new capture and navigation still require an authenticated live replay and current starting-state inspect. Changed evidence or receipt contents invalidate affected proof; never edit verdicts manually.

## Target observations and results

Target gateways default JSON inspect to `--depth 30` and preserve explicit depth arguments. A supported partial observation can establish reachability if it observes the declared destination landmarks. Increase depth only when those landmarks need it, not to match the complete tree.

Starting-state checks validate the declared target landmarks, not complete recorded/current tree equality or cross-platform host normalization. Relevant selection, enabled state, or focus can be explicitly required; missing or hidden landmarks still reject the start.

`closure finalize` reports verified, stale, unsupported, and missing evidence honestly; it never blesses stale or tampered proof. `--strict` requires current project/launch, inventory, and target reachability gates, not matching trees.

When the three machine conditions pass, disposition is terminal `complete`. Business/human obligations and existing UIA comparison requests remain separate and unverified. Missing or stale required target proof, failed navigation, and unavailable trustworthy target observations still leave machine work incomplete. Inspection, recording, and finalization do not automatically capture screenshots or render HTML; request target screenshots explicitly through `dev ui`.

| Evidence | Product outcome |
|---|---|
| No attempt, or previously recorded evidence is no longer valid | `not-run` (pending) |
| Authenticated navigation fails or the surface cannot be reached | `surface-unreachable` |
| Authenticated target route observes the declared visible destination | `surface-reachable` |
| Automation cannot produce trustworthy target observations | `human-validation-required` |

Only current authenticated target reachability closes the target condition. Existing TODO parity assertions remain unverified diagnostic handoffs rather than repair/retry gates; this profile cannot satisfy them by comparing trees. Neither machine completion nor a human handoff claims full business/visual equivalence. Screenshots, partial trees, and agent-authored verdicts never prove full parity.
