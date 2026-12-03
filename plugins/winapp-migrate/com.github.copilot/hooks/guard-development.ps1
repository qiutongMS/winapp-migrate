# Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
# Licensed under the MIT License.

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

try {
    $payload = [Console]::In.ReadToEnd() | ConvertFrom-Json -AsHashtable
    if ($payload -isnot [System.Collections.IDictionary]) {
        throw 'The preToolUse payload must be a JSON object.'
    }
    $sessionId = $payload['sessionId'] ?? $payload['session_id']
    $cwd = $payload['cwd']
    if ([string]::IsNullOrWhiteSpace($sessionId) -or [string]::IsNullOrWhiteSpace($cwd)) {
        throw 'The preToolUse payload requires sessionId and cwd.'
    }

    $active = $false
    $directory = [IO.DirectoryInfo]::new([IO.Path]::GetFullPath($cwd))
    while ($null -ne $directory) {
        $reportPath = [IO.Path]::Combine($directory.FullName, 'migration-report.json')
        if ([IO.File]::Exists($reportPath)) {
            $report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json -AsHashtable
            if ($report['schemaVersion'] -ne '2.0' -or
                [string]::IsNullOrWhiteSpace($report['source']['root']) -or
                [string]::IsNullOrWhiteSpace($report['target']['root'])) {
                throw 'The migration workspace requires a current migration-report.json.'
            }
            $active = $true
            break
        }
        $directory = $directory.Parent
    }

    $dataRoot = $env:COPILOT_PLUGIN_DATA
    if ([string]::IsNullOrWhiteSpace($dataRoot)) { $dataRoot = $env:PLUGIN_DATA }
    if (-not [string]::IsNullOrWhiteSpace($dataRoot)) {
        $stateDirectory = [IO.Path]::Combine($dataRoot, 'uwp-development')
        $safeId = [regex]::Replace($sessionId, '[^A-Za-z0-9_.-]', '_')
        $statePath = [IO.Path]::Combine($stateDirectory, "$safeId.active")
        if ($active) {
            [IO.Directory]::CreateDirectory($stateDirectory) | Out-Null
            $marker = [IO.FileStream]::new($statePath, [IO.FileMode]::OpenOrCreate,
                [IO.FileAccess]::Write, ([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
            $marker.Dispose()
        }
        else { $active = [IO.File]::Exists($statePath) }
    }

    $toolName = $payload['toolName'] ?? $payload['tool_name']
    if ($active -and $toolName -match '^(?i:powershell|bash)$') {
        $arguments = $payload['toolArgs'] ?? $payload['tool_input']
        if ($arguments -is [string]) { $arguments = $arguments | ConvertFrom-Json -AsHashtable }
        if ($arguments -isnot [System.Collections.IDictionary] -or
            [string]::IsNullOrWhiteSpace($arguments['command'])) {
            throw 'The shell tool payload requires a command.'
        }
        $tokens = $null
        $errors = $null
        $ast = [System.Management.Automation.Language.Parser]::ParseInput(
            $arguments['command'], [ref]$tokens, [ref]$errors)
        if ($errors.Count -gt 0) { throw 'The development hook cannot parse this shell command.' }
        foreach ($command in $ast.FindAll({
            param($node)
            $node -is [System.Management.Automation.Language.CommandAst]
        }, $true)) {
            $name = $command.GetCommandName()
            $leaf = if ($null -eq $name) { '' } else { [IO.Path]::GetFileNameWithoutExtension($name) }
            $values = @($command.CommandElements | ForEach-Object { $_.Extent.Text.Trim("'`"") })
            $winApp = $leaf -eq 'winapp' -or $values[0] -eq '$env:WINAPP_MIGRATE_WINAPP_PATH'
            $reason = $null
            if ($winApp) {
                $verb = $values | Select-Object -Skip 1 | Where-Object { -not $_.StartsWith('-') } | Select-Object -First 1
                $separator = [array]::IndexOf($values, '--')
                $helpIndex = [array]::IndexOf($values, '--help')
                $help = $helpIndex -ge 0 -and ($separator -lt 0 -or $helpIndex -lt $separator)
                if ($verb -in @('run', 'build') -and -not $help) {
                    $reason = 'Raw WinApp build/run is not permitted in a migration session. Use winapp-migrate uwp dev build/run to preserve the first-pass ordering.'
                }
            }
            elseif (($command.InvocationOperator -in @(
                [System.Management.Automation.Language.TokenKind]::Ampersand,
                [System.Management.Automation.Language.TokenKind]::Dot) -and
                [string]::IsNullOrWhiteSpace($name)) -or
                $leaf -in @('cmd', 'powershell', 'pwsh', 'bash', 'sh', 'Start-Process', 'saps', 'start', 'Invoke-Expression', 'iex')) {
                $reason = 'Opaque shell launchers are not permitted in a migration session. Invoke literal tools directly and use uwp dev for target build/run.'
            }
            if ($null -ne $reason) {
                [Console]::Out.WriteLine((@{
                    permissionDecision = 'deny'
                    permissionDecisionReason = $reason
                } | ConvertTo-Json -Compress))
                exit 0
            }
        }
    }
    [Console]::Out.WriteLine('{}')
}
catch {
    [Console]::Error.WriteLine("The UWP development hook failed: $($_.Exception.Message)")
    exit 2
}
