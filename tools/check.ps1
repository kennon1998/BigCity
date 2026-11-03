param(
    [string]$UnityPath
)

$ErrorActionPreference = 'Stop'
$projectPath = Split-Path -Parent $PSScriptRoot
$versionFile = Join-Path $projectPath 'ProjectSettings/ProjectVersion.txt'
$versionLine = Get-Content -LiteralPath $versionFile | Where-Object { $_ -match '^m_EditorVersion: ' }
$version = $versionLine.Substring('m_EditorVersion: '.Length)
if (-not $UnityPath) {
    $UnityPath = Join-Path $env:ProgramFiles "Unity/Hub/Editor/$version/Editor/Unity.exe"
}
if (-not (Test-Path -LiteralPath $UnityPath -PathType Leaf)) {
    throw "Unity $version was not found at $UnityPath. Install it through Unity Hub or pass -UnityPath."
}
if (Test-Path -LiteralPath (Join-Path $projectPath 'Temp/UnityLockfile')) {
    throw 'Close this project in Unity before running batch checks, or use the Little City check menus in the editor.'
}

$logDirectory = Join-Path $projectPath 'Logs'
New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
$logPath = Join-Path $logDirectory ('checks-' + [guid]::NewGuid().ToString('N') + '.log')
$arguments = @(
    '-batchmode', '-nographics', '-quit',
    '-projectPath', ('"' + $projectPath + '"'),
    '-executeMethod', 'TicketSystemChecks.RunBatch',
    '-logFile', ('"' + $logPath + '"')
)
Write-Host "Running Unity $version checks. Log: $logPath"
$editor = Start-Process -FilePath $UnityPath -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
if ($editor.ExitCode -ne 0) {
    throw "Unity checks failed (exit $($editor.ExitCode)). See $logPath"
}
if (-not (Select-String -LiteralPath $logPath -SimpleMatch 'PASS: batch checks complete.' -Quiet)) {
    throw "Unity exited without completing the checks. See $logPath"
}
Select-String -LiteralPath $logPath -Pattern '^PASS:' | ForEach-Object { Write-Host $_.Line }
