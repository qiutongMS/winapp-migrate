# Skill execution contracts

`guard-skill-execution.ps1` is a contract-driven `preToolUse` policy engine.
It is independent of the UWP migration state machine and can be reused by
another Skill by supplying a different schema `1.0` contract.

A contract declares:

- how to recognize its active workspace from a marker and JSON requirements;
- shell executable and verb combinations that must be denied;
- opaque or dynamic process launchers that cannot be inspected safely.

The UWP policy is
`skills/uwp-to-winapp/skill-execution-contract.json`. Plugin `hooks.json`
passes that file to the generic guard. The guard persists workspace identity
per contract and session so changing the shell working directory cannot bypass
the boundary.

Use `uwp dev build/run/ui` for ordinary target repair, `uwp closure` for
explicit machine acceptance, and `uwp source` for optional diagnostics.
The hook does not require an acceptance plan or checkpoint to use development
tools. Raw WinApp and opaque/dynamic launchers remain denied.

Session identity is replaced atomically with overwrite support so concurrent
tool hooks can share a session safely. Invalid payloads and internal write
failures remain fail-closed and include a concrete stderr explanation;
normal policy denial returns its reason with exit code zero.

This layer constrains observable tool side effects; it does not prove that a
model read or understood Skill prose. Outcome correctness remains the
migration closure's responsibility. A Skill that requires stronger isolation
must also remove unrestricted mutation capabilities or run workers in a
sandbox where only issued workspaces are writable.
Concurrent session state access uses a bounded per-path mutex around reads and atomic writes. Contention does not relax policy checks; a timeout or state error remains fail-closed with its path and underlying error.
