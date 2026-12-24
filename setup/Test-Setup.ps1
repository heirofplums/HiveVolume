# Run after Build.ps1 -TestSetup. The TEST installer redirects all registration
# into its own HKCU subtree and places the shortcut inside the test directory.
$ErrorActionPreference = 'Stop'
if (![Environment]::Is64BitProcess) { throw 'Run the setup tests in 64-bit PowerShell.' }
$build = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\build'))
$setup = Join-Path $build 'HiveVolume-TestSetup.exe'
$folder = Join-Path $build 'HiveVolume-Test'
$app = Join-Path $folder 'HiveVolume.exe'
$remove = Join-Path $folder 'Uninstall.exe'
$root = 'HKCU:\Software\HiveVolume-Setup-Test'
$product = 'Hive Volume (setup test)'
$publisher = 'heirofplums'

function Test-HiveMetadata([string]$File, [string]$Name, [string]$Title) {
    $info = (Get-Item -LiteralPath $File).VersionInfo
    if ($info.FileDescription -cne $Title -or $info.ProductName -cne $Name -or
        $info.CompanyName -cne $publisher -or ![string]::IsNullOrWhiteSpace($info.Comments)) {
        throw "Unexpected file title, product, publisher or comments in $File."
    }
}

function Read-LiveStartup {
    [Microsoft.Win32.Registry]::GetValue(
        'HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run', 'HiveVolume', $null)
}

function Invoke-HiveTestBinary([string]$File, [string[]]$Options = @()) {
    $binary = Get-Item -LiteralPath $File
    if ($binary.VersionInfo.ProductName -cne $product -or
        ($binary.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Refusing to run anything except the isolated test product. Check $File"
    }
    $process = Start-Process -FilePath $File -ArgumentList (@('/S') + $Options) -WorkingDirectory $build -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0) { throw "$File exited with code $($process.ExitCode)." }
    if ((Read-LiveStartup) -cne $originalStartup) { throw 'The live HiveVolume startup value changed.' }
}

function Test-HiveInstall([bool]$Startup, [string[]]$Options = @()) {
    Invoke-HiveTestBinary $setup $Options
    $registration = Get-ItemProperty -LiteralPath "$root\Uninstall"
    if ($registration.DisplayName -cne $product -or $registration.Publisher -cne $publisher -or
        $registration.DisplayVersion -cne $version -or
        $registration.InstallLocation -ne $folder -or
        $registration.UninstallString -ne ('"' + $remove + '"') -or $registration.PSObject.Properties['HiveVolumeIcon'] -or
        !(Test-Path -LiteralPath "$folder\Hive Volume.lnk" -PathType Leaf)) {
        throw 'Unexpected install metadata or shortcut.'
    }
    if ((Get-FileHash -LiteralPath $app).Hash -ne (Get-FileHash -LiteralPath "$build\release\HiveVolume.exe").Hash) {
        throw 'Installed executable does not match the release build.'
    }
    $actual = [Microsoft.Win32.Registry]::GetValue('HKEY_CURRENT_USER\Software\HiveVolume-Setup-Test\Run', 'HiveVolume', $null)
    $expected = if ($Startup) { '"' + $app + '"' } else { $null }
    if ($actual -cne $expected) { throw 'Unexpected startup command.' }
    Write-Output "Verified Hive Volume with startup set to $Startup."
}

if ((Test-Path -LiteralPath $folder) -or (Test-Path -LiteralPath $root)) {
    throw 'Existing setup test files or registry keys found. Refusing to overwrite them.'
}
$originalStartup = Read-LiveStartup
Test-HiveMetadata $setup $product "$product Setup"
Test-HiveMetadata "$build\release\HiveVolume.exe" 'Hive Volume' 'Hive Volume'
$setupInfo = (Get-Item -LiteralPath $setup).VersionInfo
$appInfo = (Get-Item -LiteralPath "$build\release\HiveVolume.exe").VersionInfo
$version = $setupInfo.ProductVersion
if ($version -notmatch '^\d+\.\d+\.\d+$' -or $setupInfo.FileVersion -cne $version -or
    $appInfo.ProductVersion -cne $version -or $appInfo.FileVersion -cne "$version.0") {
    throw 'The app and installer versions do not match.'
}
Write-Output "Verified app and installer version $version."
Write-Output 'Verified name-only file titles, product names, publisher and empty comments.'
try {
    Test-HiveInstall $false
    # Reinstalling should clear any unused icon setting.
    Set-ItemProperty -LiteralPath "$root\Uninstall" -Name HiveVolumeIcon -Value 'test-value'
    Test-HiveInstall $true @('/STARTUP=1')
    Test-HiveInstall $true
    Test-HiveInstall $false @('/STARTUP=0')
    Test-HiveInstall $false
    Test-HiveInstall $true @('/STARTUP=1')
} finally {
    if ((Test-Path -LiteralPath $remove -PathType Leaf) -and (Test-Path -LiteralPath "$root\Uninstall")) {
        Invoke-HiveTestBinary $remove
    }
}
if ((Test-Path -LiteralPath $folder) -or (Test-Path -LiteralPath $root)) {
    throw 'The test uninstall left files or registration behind.'
}
Write-Output 'Install, legacy icon cleanup, startup changes, upgrade and uninstall passed.'
