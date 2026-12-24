param(
    [switch]$Test,
    [switch]$TestMenu,
    [switch]$Setup,
    [switch]$Icons,
    [switch]$TestSetup,
    [string]$MakeNsis
)
$ErrorActionPreference = 'Stop'

function Build-HiveVolume([string]$Output) {
    $art = 'icons\HiveVolume'
    & $compiler /nologo /warnaserror /optimize+ /target:winexe "/win32icon:$art.ico" "/resource:$art-dark.ico,Tray.dark.ico" "/resource:$art-light.ico,Tray.light.ico" "/out:$Output" HiveInput.cs Audio.cs TrayMenu.cs NativeMenu.cs Program.cs
    if ($LASTEXITCODE -ne 0) { throw "Build failed. Close any running copy of $Output before rebuilding." }
    Write-Output "Built $Output"
}

function Copy-HiveRelease {
    $app = Get-Item -LiteralPath 'build\release\HiveVolume.exe'
    $version = $app.VersionInfo.ProductVersion
    if ($version -notmatch '^\d+\.\d+\.\d+$' -or $app.VersionInfo.FileVersion -ne "$version.0") {
        throw 'The app and setup versions must match.'
    }
    $installer = Get-Item -LiteralPath "HiveVolume.Setup.$version.exe"
    if ($installer.VersionInfo.FileVersion -ne $version) {
        throw 'The app and setup versions must match.'
    }
    Write-Output "Built $($installer.FullName)"
    $folder = New-Item -ItemType Directory -Force -Path "release\$version"
    Copy-Item -LiteralPath $app.FullName -Destination $folder.FullName
    Copy-Item -LiteralPath $installer.FullName -Destination $folder.FullName
    Write-Output "Packaged $($folder.FullName)"
}

function Find-NsisCompiler {
    if ($MakeNsis) { return (Resolve-Path -LiteralPath $MakeNsis).Path }
    $found = Get-Command makensis.exe -ErrorAction SilentlyContinue
    if ($found) { return $found.Source }
    foreach ($folder in @([Environment]::GetFolderPath('ProgramFilesX86'), $env:ProgramFiles)) {
        $path = Join-Path $folder 'NSIS\makensis.exe'
        if (Test-Path -LiteralPath $path) { return $path }
    }
    $cache = Get-ChildItem -Path "$env:USERPROFILE\AppData\Local\electron-builder\Cache\nsis\nsis-*\Bin\makensis.exe" -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1
    if ($cache) { return $cache.FullName }
    throw 'Set -MakeNsis to the path of makensis.exe from NSIS 3.'
}

Push-Location -LiteralPath $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (!(Test-Path -LiteralPath $compiler)) { throw 'Install .NET Framework 4.8 on Windows x64.' }
    if ($Icons) {
        [void](New-Item -ItemType Directory -Force 'build')
        $wpf = Join-Path (Split-Path -Parent $compiler) 'WPF'
        & $compiler /nologo /warnaserror /main:Release /out:build\IconGenerator.exe "/r:$wpf\WindowsBase.dll" "/r:$wpf\PresentationCore.dll" /r:System.Xaml.dll /r:System.Xml.Linq.dll icons\Draw.cs icons\Release.cs
        if ($LASTEXITCODE -ne 0) { throw 'Icon generator compilation failed.' }
        & .\build\IconGenerator.exe
        if ($LASTEXITCODE -ne 0) { throw 'Icon generation failed.' }
        Write-Output 'Generated Hive Volume app and tray icons'
    }
    if ($Test) {
        & $compiler /nologo /warnaserror /optimize+ /target:exe /out:Tests.exe HiveInput.cs Audio.cs Tests.cs
        if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
        & .\Tests.exe
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    }
    if ($TestMenu) {
        [void](New-Item -ItemType Directory -Force 'build')
        & $compiler /nologo /warnaserror /target:exe /main:HiveVolume.TrayMenu /out:build\TrayMenuTests.exe HiveInput.cs Audio.cs TrayMenu.cs NativeMenu.cs Program.cs tests\TrayMenuTests.cs
        if ($LASTEXITCODE -ne 0) { throw 'Menu test build failed.' }
        & .\build\TrayMenuTests.exe
        if ($LASTEXITCODE -ne 0) { throw 'Menu tests failed.' }
    }
    if ($Setup -or $TestSetup) {
        [void](New-Item -ItemType Directory -Force 'build\release')
        Build-HiveVolume 'build\release\HiveVolume.exe'
        $nsis = Find-NsisCompiler
        if ($Setup) {
            & $nsis /V2 setup\HiveVolume.nsi
            if ($LASTEXITCODE -ne 0) { throw 'Setup compilation failed.' }
            Copy-HiveRelease
        }
        if ($TestSetup) {
            & $nsis /V2 /DTEST setup\HiveVolume.nsi
            if ($LASTEXITCODE -ne 0) { throw 'Test setup compilation failed.' }
            Write-Output "Built $PSScriptRoot\build\HiveVolume-TestSetup.exe"
        }
    } elseif (!$Test -and !$TestMenu -and !$Icons) {
        Build-HiveVolume 'HiveVolume.exe'
    }
} finally {
    Pop-Location
}
