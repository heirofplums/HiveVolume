# Hive Volume

![Hive Volume icon and tray menu showing a USB DAC at 32%](assets/hive-volume.png)

**Use the ROG Strix Hive II knob to control your default Windows audio output.**

My motherboard came with a perfectly good volume knob. My headphones are plugged into a USB DAC. Apparently that was the complicated part.

## Core Function

**The knob follows whatever you select in Windows.**

Switch from your headphones to your speakers and turn the knob. You're now adjusting the speakers. Switch back and your headphones pick up at their own volume.

- Turn the knob to adjust the volume by **2 percentage points per click**.
- Press it to mute or unmute. Turning the knob while muted keeps it muted.
- Plug your headphones into the Hive and select it in Windows. The knob works as usual.

## Installing it

If you just want the knob to work, **go to Releases on the right** and download `HiveVolume.Setup.1.0.0.exe`. You can skip Git entirely.

Check **Start Hive Volume when I sign in to Windows** if you want it to run at startup. It's off by default.

For the portable version, download `HiveVolume.exe` and run it from the folder where you plan to keep it. Turn off **Start at sign-in** before moving it.

## Using it

Right-click the dial icon next to the clock. The first line shows your current output and volume. The third shows the last turn or press and when it happened.

- **Pause forwarding** leaves the app running and gives the Hive its usual behavior.
- **Start at sign-in** changes the startup setting for your Windows account.
- **Sound settings** opens the Windows Sound page so you can switch outputs.
- **Quit** stops Hive Volume. Click outside the menu or press Esc to close just the menu.

## Notes

- Tested on Windows 11 x64 with the **ROG Strix X870-I Gaming WiFi** and **ROG Strix Hive II**.
- **Leave the Hive playback device enabled.** It may show up as `AUDIO DONGLE`. Select your DAC, speakers or headphones as the default output and turn the knob one click. The tray menu should say **Forwarded**.
- The Hive's own volume can change too. Check its level before switching back to the headphone jack.
- Apps assigned to a different output in Windows keep their own volume controls.
- To uninstall, choose **Quit** and remove Hive Volume under **Settings → Apps → Installed apps**.

## Building from source

Written in C# using .NET Framework 4.8. See [Building Hive Volume](BUILDING.md) to build the app, test the dial or package the installer.
