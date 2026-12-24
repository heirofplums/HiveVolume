# Building Hive Volume

Use 64-bit PowerShell on Windows 11 x64. The build uses the C# compiler included with .NET Framework 4.8. Run the commands from the repository root.

## Run the app

```powershell
.\Build.ps1
.\HiveVolume.exe
```

The first command builds the portable executable. The second starts it in the notification area. Only one copy can run per Windows session. Right-click the tray icon and choose **Quit** before rebuilding a running copy.

## Check the dial

Connect a ROG Strix Hive II and select a playback device in Windows.

```powershell
.\Build.ps1 -Test
.\Tests.exe --listen
```

The first command checks device filtering and duplicate input handling. It uses the connected Hive's HID descriptors to test volume up, volume down and mute with in-memory reports.

The listener prints the Hive's inputs for three minutes. It does no volume forwarding. Windows and any running copy of Hive Volume can still respond to physical turns and presses.

For an end-to-end check, leave the Hive playback device enabled, select another output in Windows and run Hive Volume. Turn the dial down one click and check for **Forwarded** in the tray menu. Select the Hive itself and check for **Native (Hive default)**.

## Check the tray menu

```powershell
.\Build.ps1 -TestMenu
```

Run this test in an interactive Windows session. It opens temporary menus with sample data and checks right-click opening, live status updates, keyboard selection, dismissal and command handling. It leaves audio and startup settings alone.

The [README image](assets/hive-volume.png) pairs [the app icon](icons/HiveVolume.svg) on the left with `build\Native-Readme.png` on the right. Both are 178 pixels tall with a 12-pixel gap.

## Build the Windows installer

Install NSIS 3 and put `makensis.exe` on PATH or supply its path with `-MakeNsis`. The build also checks the default NSIS installation folders and the local electron-builder cache.

```powershell
.\Build.ps1 -Setup
```

The build writes `HiveVolume-Setup.exe` to the repository root and places both release files in `release\<version>\`.

- `HiveVolume.Setup.<version>.exe` installs the app for the current Windows account.
- `HiveVolume.exe` runs directly from its folder.

To regenerate the app and tray icons from [HiveVolume.svg](icons/HiveVolume.svg), run `.\Build.ps1 -Icons` before building. The three ICO files are already included for a normal build.

## Test the installer

```powershell
.\Build.ps1 -TestSetup
.\setup\Test-Setup.ps1
```

The test installer uses `build\HiveVolume-Test\` and `HKCU\Software\HiveVolume-Setup-Test`. The script checks installation, upgrades, startup choices, file metadata and removal. It also verifies that the real startup entry stays unchanged.

## How it works

- [HiveInput.cs](HiveInput.cs) reads Windows Raw Input reports from the Hive II consumer controls (`0B05:1BC4 MI_01` and `0B05:1BB7 MI_02`). Matching events on the other interface within 25 ms count as a single action.
- [Audio.cs](Audio.cs) checks the default multimedia playback device on every action. It uses Windows Core Audio to adjust that device only when the Hive playback endpoint (`0B05:1BB7 MI_00`) is active and a different device is the default.
- [Program.cs](Program.cs) manages the tray icon and the optional `HiveVolume` entry in the current user's Windows Run key. Turn off **Start at sign-in** before moving the portable executable or switching to the installed copy.
- [TrayMenu.cs](TrayMenu.cs) and [NativeMenu.cs](NativeMenu.cs) use a standard Win32 popup menu. The app runs locally without a service, extra drivers or a network connection.
