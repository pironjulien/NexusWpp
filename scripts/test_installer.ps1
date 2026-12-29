# Installs dist\NexusWppSetup.exe silently over a folder planted by a user, checks what it set up, installs it
# again, then uninstalls it (silently, then with its window) and checks the cleanup.
# It changes the machine (C:\nexuswpp, HKLM Run, Start menu, Installed apps):
# run it on a CI runner or a disposable machine only, never on a workstation in use.
param([switch]$OnThisMachine)
$ErrorActionPreference = 'Stop'
if (-not $env:CI -and -not $OnThisMachine) { throw 'test_installer.ps1 changes the machine: run it in CI, or pass -OnThisMachine on a disposable machine.' }

$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$setup = Join-Path $project 'dist\NexusWppSetup.exe'
$installDir = 'C:\nexuswpp'
$uninstallKey = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\NexusWpp'
$version = & (Join-Path $PSScriptRoot 'read_version.ps1')
function Check([bool]$condition, [string]$message) {
    if (-not $condition) { throw "FAIL $message" }
    Write-Host "PASS $message"
}
function Show-Log {
    foreach ($log in @((Join-Path $installDir 'install.log'), (Join-Path $env:TEMP 'NexusWppInstall.log'))) {
        if (Test-Path -LiteralPath $log) { Write-Host "--- $log"; Get-Content -LiteralPath $log -Tail 40 }
    }
}

function Install-Silently([string]$case) {
    $install = Start-Process -FilePath $setup -ArgumentList '/silent' -Wait -PassThru
    Check ($install.ExitCode -eq 0) "$case exits with 0 (got $($install.ExitCode))"
    $administrators = [Security.Principal.SecurityIdentifier]'S-1-5-32-544'
    $items = @(Get-Item -LiteralPath $installDir -Force) + @(Get-ChildItem -LiteralPath $installDir -Recurse -Force)
    $foreign = @($items | Where-Object { (Get-Acl -LiteralPath $_.FullName).GetOwner([Security.Principal.SecurityIdentifier]) -ne $administrators })
    Check ($foreign.Count -eq 0) "$case`: all $($items.Count) items owned by Administrators $($foreign.FullName)"
    $errors = @(Select-String -LiteralPath (Join-Path $installDir 'install.log') -Pattern ' failed' | Where-Object Line -notmatch 'desktop shell unavailable')
    Check ($errors.Count -eq 0) "$case`: no error in install.log $($errors.Line)"
}
function Wait-FolderRemoval {
    # The installer removes its own folder through a delayed command once it has exited.
    $deadline = (Get-Date).AddSeconds(30)
    while ((Test-Path -LiteralPath $installDir) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 500 }
    Check (-not (Test-Path -LiteralPath $installDir)) 'install folder removed'
}

$witness = Join-Path ([IO.Path]::GetTempPath()) "nexuswpp-witness-$PID"
try {
    # A folder owned by the user, as an unelevated program (or an old installation) may leave it, with a junction inside.
    if (Test-Path -LiteralPath $installDir) { throw "$installDir already exists." }
    New-Item -ItemType Directory -Path $witness, $installDir | Out-Null
    Set-Content -LiteralPath (Join-Path $witness 'keep.txt') -Value 'keep'
    Set-Content -LiteralPath (Join-Path $installDir 'planted.dll') -Value 'planted'
    New-Item -ItemType Junction -Path (Join-Path $installDir 'link') -Target $witness | Out-Null
    $acl = Get-Acl -LiteralPath $installDir
    $acl.SetOwner([Security.Principal.WindowsIdentity]::GetCurrent().User)
    Set-Acl -LiteralPath $installDir -AclObject $acl
    $witnessAcl = (Get-Acl -LiteralPath $witness).Sddl

    Install-Silently 'silent install over a user folder'
    Check (-not (Test-Path -LiteralPath (Join-Path $installDir 'planted.dll'))) 'the planted file is gone'
    Check ((Test-Path -LiteralPath (Join-Path $witness 'keep.txt')) -and (Get-Acl -LiteralPath $witness).Sddl -eq $witnessAcl) 'the target of the junction is untouched'
    Check (Test-Path -LiteralPath (Join-Path $installDir 'nexuswpp.exe')) 'nexuswpp.exe is installed'
    Check (Test-Path -LiteralPath (Join-Path $installDir 'index.html')) 'the page is installed'
    Check ((Get-Item -LiteralPath (Join-Path $installDir 'THIRD-PARTY-NOTICES.txt')).Length -gt 50000 -and (Test-Path -LiteralPath (Join-Path $installDir 'LICENSE.txt'))) 'the licences are installed'
    Check (Test-Path -LiteralPath (Join-Path $installDir 'WebView2Loader.dll')) 'the WebView2 loader is installed'
    Check ((Get-Item -LiteralPath (Join-Path $installDir 'nexuswpp.exe')).VersionInfo.FileVersion -eq $version) "installed host is version $version"
    Check (Test-Path -LiteralPath (Join-Path $installDir 'NexusWppSetup.exe')) 'the installer is kept for uninstallation'
    $run = Get-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run' -Name NexusWpp -ErrorAction SilentlyContinue
    Check ($run.NexusWpp -eq '"C:\nexuswpp\nexuswpp.exe"') 'one HKLM Run startup entry'
    Check ((Get-ItemProperty -Path $uninstallKey).DisplayVersion -eq $version) 'Installed apps entry carries the version'
    Install-Silently 'silent upgrade'

    # Another installation is running: this one leaves everything alone, before stopping or preparing anything.
    $lock = [Threading.Mutex]::new($true, 'Global\NexusWppInstaller')
    try {
        $marker = New-Item -ItemType Directory -Path (Join-Path $installDir 'update')
        $second = Start-Process -FilePath $setup -ArgumentList '/silent' -Wait -PassThru
        Check ($second.ExitCode -eq 1) "a second installation at the same time exits with 1 (got $($second.ExitCode))"
        Check (Test-Path -LiteralPath $marker.FullName) 'the folder of the first installation is untouched'
        Remove-Item -LiteralPath $marker.FullName
    } finally { $lock.ReleaseMutex(); $lock.Dispose() }

    # A folder whose security changed since (a file owned by someone else): removed whole once the uninstaller has closed, its
    # Installed apps entry with it, never before.
    $foreign = Join-Path $installDir 'foreign.txt'
    Set-Content -LiteralPath $foreign -Value 'x'
    $acl = Get-Acl -LiteralPath $foreign
    $acl.SetOwner([Security.Principal.WindowsIdentity]::GetCurrent().User)
    Set-Acl -LiteralPath $foreign -AclObject $acl
    $held = [IO.File]::Open((Join-Path $installDir 'LICENSE.txt'), 'Open', 'Read', 'None')
    try {
        $later = Start-Process -FilePath (Join-Path $installDir 'NexusWppSetup.exe') -ArgumentList '/uninstall', '/silent' -Wait -PassThru
        Check ($later.ExitCode -eq 1) "silent uninstall of a folder others may write to, with a file in use, exits with 1 (got $($later.ExitCode))"
        Check ((Test-Path -LiteralPath $uninstallKey) -and (Test-Path -LiteralPath (Join-Path $installDir 'NexusWppSetup.exe'))) 'while a file is held, the entry and the uninstaller stay'
    } finally { $held.Dispose() }
    $later = Start-Process -FilePath (Join-Path $installDir 'NexusWppSetup.exe') -ArgumentList '/uninstall', '/silent' -Wait -PassThru
    Check ($later.ExitCode -eq 0) "silent uninstall of a folder others may write to exits with 0 (got $($later.ExitCode))"
    Wait-FolderRemoval
    Start-Sleep -Seconds 2
    Check (-not (Test-Path -LiteralPath $uninstallKey)) 'the entry goes with the folder'
    Install-Silently 'silent install after it'

    # A file another program keeps open: the uninstall fails and can be started again, never a success with files left.
    $held = [IO.File]::Open((Join-Path $installDir 'LICENSE.txt'), 'Open', 'Read', 'None')
    try {
        $refused = Start-Process -FilePath (Join-Path $installDir 'NexusWppSetup.exe') -ArgumentList '/uninstall', '/silent' -Wait -PassThru
        Check ($refused.ExitCode -eq 1) "silent uninstall with a file in use exits with 1 (got $($refused.ExitCode))"
        Check (Test-Path -LiteralPath $uninstallKey) 'the Installed apps entry stays to try again'
        Check (Test-Path -LiteralPath (Join-Path $installDir 'NexusWppSetup.exe')) 'the uninstaller stays to try again'
    } finally { $held.Dispose() }

    $uninstall = Start-Process -FilePath (Join-Path $installDir 'NexusWppSetup.exe') -ArgumentList '/uninstall', '/silent' -Wait -PassThru
    Check ($uninstall.ExitCode -eq 0) "silent uninstall exits with 0 (got $($uninstall.ExitCode))"
    Wait-FolderRemoval
    Check (-not (Get-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run' -Name NexusWpp -ErrorAction SilentlyContinue)) 'startup entry removed'
    Check (-not (Test-Path -LiteralPath $uninstallKey)) 'Installed apps entry removed'

    # With the window: only the running uninstaller stays until the window is closed, then the folder goes away.
    Install-Silently 'silent install'
    $window = Start-Process -FilePath (Join-Path $installDir 'NexusWppSetup.exe') -ArgumentList '/uninstall' -PassThru
    $null = $window.Handle # keeps the exit code readable
    $deadline = (Get-Date).AddSeconds(90)
    while ((Test-Path -LiteralPath $uninstallKey) -and -not $window.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 500 }
    Start-Sleep -Seconds 5
    $left = @(Get-ChildItem -LiteralPath $installDir -Recurse -Force | ForEach-Object Name)
    Check (-not $window.HasExited -and "$left" -eq 'NexusWppSetup.exe') "only the uninstaller stays while its window is open ($left)"
    $deadline = (Get-Date).AddSeconds(60)
    while (-not $window.HasExited -and (Get-Date) -lt $deadline) {
        $window.Refresh()
        $null = $window.CloseMainWindow()
        $null = $window.WaitForExit(1000)
    }
    Check ($window.HasExited -and $window.ExitCode -eq 0) 'the uninstall window closes with 0'
    Wait-FolderRemoval
    Write-Host 'RESULT installer regressions passed'
} catch {
    Show-Log
    throw
} finally {
    # The folder set aside is deleted through the desktop shell, which a runner may not have.
    Get-ChildItem -Path "$installDir.old-*" -Directory | ForEach-Object { cmd /d /c rmdir /s /q $_.FullName }
    if (Test-Path -LiteralPath $witness) { Remove-Item -LiteralPath $witness -Recurse -Force }
}
