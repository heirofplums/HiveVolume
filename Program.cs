using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Hive Volume")]
[assembly: AssemblyProduct("Hive Volume")]
[assembly: AssemblyCompany("heirofplums")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyInformationalVersion("1.0.1")]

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

    internal sealed class StartupEntry
    {
        private const string ValueName = "HiveVolume";
        private readonly string command;
        private readonly object original;

        internal StartupEntry(RegistryKey key, string executable)
        {
            command = "\"" + executable + "\"";
            original = Read(key);
        }

        private static object Read(RegistryKey key)
        {
            return key == null ? null : key.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        }

        internal bool IsCurrent
        {
            get { return command.Equals(original as string, StringComparison.OrdinalIgnoreCase); }
        }

        internal bool CanChange
        {
            get
            {
                // Recognize the quoted path we write even if the old file has moved.
                // Leave custom commands and arguments alone.
                return original == null || IsCurrent || Regex.IsMatch(
                    original as string ?? "", @"\A""[A-Za-z]:\\(?:[^""\\]+\\)*HiveVolume\.exe""\z",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }
        }

        internal void Toggle(RegistryKey key)
        {
            if (!CanChange || !object.Equals(original, Read(key)))
                throw new InvalidOperationException("The startup entry changed. Reopen the tray menu and try again.");
            if (IsCurrent) key.DeleteValue(ValueName, false);
            else key.SetValue(ValueName, command, RegistryValueKind.String);
        }
    }

    internal sealed class Controller : IDisposable
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private StartupEntry startup;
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
                    startup = new StartupEntry(key, Application.ExecutablePath);
                    menu.StartupChecked = startup.IsCurrent;
                    menu.StartupEnabled = startup.CanChange;
                }
            }
            catch (Exception) { menu.StartupChecked = menu.StartupEnabled = false; }
        }

        private void ToggleStartup()
        {
            // Only a user click can write this specific per-user value.
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                    startup.Toggle(key);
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
