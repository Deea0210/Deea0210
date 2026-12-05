# Start BladeBoost at logon, straight into the notification area.
#
# Deployed next to the BladeBoost folder and run at logon by a scheduled task:
#   wscript.exe "<profile>\bin\run-hidden.vbs" "<this script>"
# wscript is used because it is a GUI-subsystem host, so nothing flashes a console
# window at logon; powershell.exe -WindowStyle Hidden still creates one first.
#
# WHAT THIS REPLACED, and why it matters. The old version started the exe with a
# minimised STARTUPINFO, then enumerated every window for up to 60 seconds looking
# for BladeBoost's own, and called ShowWindow(SW_SHOWMINNOACTIVE) on it. That was
# written in September 2026 and its own header explained the reason: the app had
# no tray icon and no command-line switches of its own.
#
# IT HAS BOTH NOW. The app takes --tray and simply never creates a visible window.
#
# The old approach also caused the fault it was meant to prevent: a window born
# minimised never raised WPF's StateChanged, so the handler that hides it to the
# tray never ran. The result was a minimised taskbar window WPF had never laid
# out, which drew BLANK when clicked until the app was opened from the tray icon.

# Resolved at run time, never hardcoded: GetFolderPath finds the real Desktop even
# when it has been redirected into OneDrive.
$desktop = [Environment]::GetFolderPath('Desktop')
$exe = Join-Path $desktop 'BladeBoost.exe'
if (-not (Test-Path $exe)) {
    # Fallback: a copy sitting beside this script.
    $beside = Join-Path $PSScriptRoot 'BladeBoost.exe'
    if (Test-Path $beside) { $exe = $beside }
}

$log = Join-Path $PSScriptRoot 'launcher.log'

function Write-LauncherLog([string]$Message) {
    Add-Content -Path $log -Value ("{0}  {1}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Message) -Encoding utf8
}

if (-not (Test-Path $exe)) {
    Write-LauncherLog "FAILED: BladeBoost.exe not found on the Desktop or beside this script"
    exit 1
}

# Only one copy may talk to the fan controller. The app enforces this with a mutex
# as well, but starting a second one would pop its "already running" box at logon.
$existing = Get-Process -Name 'BladeBoost' -ErrorAction SilentlyContinue
if ($existing) {
    Write-LauncherLog "already running (pid $($existing[0].Id)) - nothing to do"
    exit 0
}

try {
    $p = Start-Process -FilePath $exe -ArgumentList '--tray' -PassThru -ErrorAction Stop
    Write-LauncherLog "started pid $($p.Id) with --tray"
} catch {
    Write-LauncherLog "FAILED to start: $($_.Exception.Message)"
    exit 1
}

exit 0
