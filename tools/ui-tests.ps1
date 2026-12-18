<#
.SYNOPSIS
  Runs the UI tests (Tabnesia.UITests) against a Release build on an emulator.
.DESCRIPTION
  Builds the app, starts the TabnesiaTest emulator (created on first use), and runs the tests.
  Only ever touches that emulator, never a phone. Needs the .NET SDK with the Android workload,
  the Android SDK (with its emulator and an Android 15 x86_64 system image), a JDK and Node.js.
  Failed tests leave a screenshot and a log in Tabnesia.UITests/results.
.EXAMPLE
  tools/ui-tests.ps1 -KeepEmulator -Filter LockTests
#>
param(
    # Only tests whose full name contains this, e.g. LockTests or a test's name.
    [string]$Filter,
    # Use the Release APK from the last build.
    [switch]$NoBuild,
    # Leave the emulator running afterwards, for a quicker next run.
    [switch]$KeepEmulator,
    # Show the emulator's window.
    [switch]$Show
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$project = Join-Path $repo 'Tabnesia.UITests'
$avd = 'TabnesiaTest'

function Find-Folder([string]$what, [string[]]$candidates) {
    foreach ($c in $candidates) { if ($c -and (Test-Path $c)) { return (Get-Item $c | Select-Object -Last 1).FullName } }
    throw "$what not found. Looked in: $($candidates -join ', ')"
}
$sdk = Find-Folder 'The Android SDK (set ANDROID_HOME)' @($env:ANDROID_HOME, "$env:LOCALAPPDATA\Android\Sdk", "${env:ProgramFiles(x86)}\Android\android-sdk")
$jdk = Find-Folder 'A JDK (set JAVA_HOME)' @($env:JAVA_HOME, "$env:LOCALAPPDATA\Android\openjdk", "$env:ProgramFiles\Android\openjdk\jdk-*")
$env:ANDROID_HOME = $sdk
$env:JAVA_HOME = $jdk
$adb = "$sdk\platform-tools\adb.exe"
$emulator = "$sdk\emulator\emulator.exe"

if (-not $NoBuild) {
    Write-Host 'Building the app (Release)...'
    dotnet build "$repo\Tabnesia\Tabnesia.csproj" -c Release -v quiet --nologo
    if ($LASTEXITCODE) { throw 'The app did not build.' }
}
$apk = "$repo\Tabnesia\bin\Release\net11.0-android\app.tabnesia.browser-Signed.apk"
if (-not (Test-Path $apk)) { throw "No Release APK at ${apk}: run without -NoBuild." }

$lock = "$project\package-lock.json"
$installed = "$project\node_modules\.package-lock.json"
if (-not (Test-Path $installed) -or (Get-Item $lock).LastWriteTime -gt (Get-Item $installed).LastWriteTime) {
    Write-Host 'Installing Appium (into Tabnesia.UITests/node_modules)...'
    Push-Location $project
    try { npm ci --no-fund --no-audit; if ($LASTEXITCODE) { throw 'npm ci failed.' } } finally { Pop-Location }
}

# The serial of our emulator if it runs already (maybe among other emulators).
function Find-Emulator {
    foreach ($line in (& $adb devices)) {
        if ($line -match '^(emulator-\d+)\s+device') {
            $serial = $Matches[1]
            if ((& $adb -s $serial emu avd name | Select-Object -First 1) -eq $avd) { return $serial }
        }
    }
}

& $adb start-server
$serial = Find-Emulator
$started = $false
if (-not $serial) {
    if ((& $emulator -list-avds) -notcontains $avd) {
        Write-Host "Creating the $avd emulator..."
        $image = Get-ChildItem "$sdk\system-images\android-35\*\x86_64" -Directory | Select-Object -First 1
        if (-not $image) { throw 'No Android 15 (android-35) x86_64 system image in the Android SDK.' }
        $avdmanager = Get-ChildItem "$sdk\cmdline-tools\*\bin\avdmanager.bat" | Select-Object -First 1
        'no' | & $avdmanager.FullName create avd -n $avd -d pixel_6 -k "system-images;android-35;$($image.Parent.Name);x86_64"
        if ($LASTEXITCODE) { throw 'The emulator could not be created.' }
    }
    Write-Host 'Starting the emulator...'
    $options = @('-avd', $avd, '-no-snapshot', '-no-boot-anim', '-no-audio', '-memory', '4096', '-cores', '4')
    if (-not $Show) { $options += '-no-window' }
    Start-Process $emulator $options -WindowStyle Hidden
    $started = $true
    $deadline = (Get-Date).AddMinutes(4)
    do {
        if ((Get-Date) -gt $deadline) { throw 'The emulator did not start in 4 minutes.' }
        Start-Sleep 2
        $serial = Find-Emulator
    } until ($serial -and ((& $adb -s $serial shell getprop sys.boot_completed) -eq '1'))
}

try {
    $env:TABNESIA_UI_DEVICE = $serial
    $env:TABNESIA_UI_APK = $apk
    $env:TABNESIA_UI_PROJECT = $project
    $options = @('test', $project, '--nologo', '--logger', 'console;verbosity=normal')
    if ($Filter) { $options += @('--filter', "FullyQualifiedName~$Filter") }
    dotnet @options
    $result = $LASTEXITCODE
}
finally {
    Remove-Item Env:TABNESIA_UI_DEVICE, Env:TABNESIA_UI_APK, Env:TABNESIA_UI_PROJECT -ErrorAction SilentlyContinue
    if ($started -and -not $KeepEmulator) { & $adb -s $serial emu kill | Out-Null }
}
exit $result
