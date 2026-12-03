# UWP development ordering

`guard-development.ps1` is a UWP-specific `preToolUse` hook. It recognizes a schema `2.0` migration report and routes WinApp build/run through `winapp-migrate uwp dev`, where the first-pass TODO requirement is checked. Native `winapp ui` and informational `--help` remain available.

When plugin data is available, an empty per-session marker remembers that the session entered a migration workspace, so changing directories does not drop the boundary. Concurrent hooks can open the same marker without a policy document, mutable session JSON or mutex. Non-migration sessions are unaffected.

Opaque nested shell launchers and dynamic executable invocations remain denied in an active migration session; invoke literal tools directly. Malformed payloads and I/O failures produce an explicit stderr error and exit code 2. A normal policy denial returns a JSON reason with exit code zero.

This is workflow assistance, not a security sandbox: unrestricted code and file mutation are not isolated, and the hook does not prove that the agent read guidance or preserved application behavior.
