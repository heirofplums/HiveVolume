using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Hive Volume")]
[assembly: AssemblyProduct("Hive Volume")]
[assembly: AssemblyCompany("heirofplums")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]

namespace HiveVolume
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main()
        {
            bool first;
            using (var instance = new Mutex(true, @"Local\HiveVolume.5f262bef", out first))
            {
                SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if (!first)
                {
                    MessageBox.Show("Hive Volume is already running. Right-click the Hive Volume icon in the notification area for controls.",
                                    "Hive Volume", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                try
                {
                    using (var controller = new Controller()) Application.Run();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "Hive Volume", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }

    internal sealed class Controller : IDisposable
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppName = "HiveVolume";
        private static readonly string Command = "\"" + Application.ExecutablePath + "\"";
        private readonly NotifyIcon tray = new NotifyIcon();
        private readonly TrayMenu menu;
        private readonly HiveInput input;
        // Load the tray artwork directly to avoid stale shell icons after an upgrade.
        private readonly Stream darkStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Tray.dark.ico");
        private readonly Stream lightStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Tray.light.ico");
        private readonly Icon darkIcon;
        private readonly Icon lightIcon;

        internal Controller()
        {
            menu = new TrayMenu();
            darkIcon = new Icon(darkStream, SystemInformation.SmallIconSize);
            lightIcon = new Icon(lightStream, SystemInformation.SmallIconSize);
            input = new HiveInput(Forward, ShowError);
            menu.PauseChanged += () => tray.Text = menu.Paused ? "Hive Volume - paused" : "Hive Volume";
            menu.StartupRequested += ToggleStartup;
            menu.SettingsRequested += () => Process.Start("ms-settings:sound");
            menu.QuitRequested += Application.ExitThread;
            menu.RefreshRequested += Refresh;
            tray.Text = "Hive Volume";
            UpdateTrayIcon();
            SystemEvents.UserPreferenceChanged += PreferencesChanged;
            tray.MouseUp += (s, e) => menu.OnTrayMouseUp(e.Button, Cursor.Position);
            tray.Visible = true;
        }

        private void PreferencesChanged(object sender, UserPreferenceChangedEventArgs args)
        {
            UpdateTrayIcon();
        }

        private void UpdateTrayIcon()
        {
            tray.Icon = IsLightTheme() ? lightIcon : darkIcon;
        }

        private static bool IsLightTheme()
        {
            const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
            bool light = SystemColors.Window.GetBrightness() > 0.5f;
            if (!SystemInformation.HighContrast)
            {
                try { light = object.Equals(Registry.GetValue(key, "SystemUsesLightTheme", 0), 1); }
                catch (UnauthorizedAccessException) { }
                catch (System.Security.SecurityException) { }
                catch (IOException) { }
            }
            return light;
        }

        private void Refresh()
        {
            try
            {
                bool connected = false;
                foreach (var device in HiveInput.Connected()) { connected = true; break; }
                if (connected) menu.SetOutput(Audio.Status());
                else menu.SetUnavailable("Hive II disconnected", "No input device");
            }
            catch (Exception ex) { menu.SetUnavailable("Audio unavailable", ex.Message); }
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    var value = key == null ? null : key.GetValue(AppName);
                    menu.StartupChecked = Command.Equals(value as string, StringComparison.OrdinalIgnoreCase);
                    menu.StartupEnabled = value == null || menu.StartupChecked;
                }
            }
            catch (Exception) { menu.StartupEnabled = false; }
        }

        private void ToggleStartup()
        {
            // Only a user click can write this specific per-user value.
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    object current = key.GetValue(AppName);
                    if (current == null) key.SetValue(AppName, Command);
                    else if (Command.Equals(current as string, StringComparison.OrdinalIgnoreCase))
                        key.DeleteValue(AppName, false);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Cannot change startup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void Forward(string source, ActionKey action)
        {
            if (menu.Paused) return;
            AudioState result = Audio.Apply(action);
            menu.Record(action, result, DateTime.Now);
            string text = string.Format("Hive Volume - {0} {1} {2}", result.Output, result.Level, result.MuteState);
            tray.Text = text.Length <= 63 ? text : text.Substring(0, 60) + "...";
        }

        private void ShowError(Exception error)
        {
            menu.RecordError(error.Message);
            tray.Text = "Hive Volume - check the tray menu";
        }

        public void Dispose()
        {
            SystemEvents.UserPreferenceChanged -= PreferencesChanged;
            tray.Visible = false;
            input.Dispose();
            tray.Dispose();
            menu.Dispose();
            darkIcon.Dispose();
            lightIcon.Dispose();
            darkStream.Dispose();
            lightStream.Dispose();
        }
    }
}
