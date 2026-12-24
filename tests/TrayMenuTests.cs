using Microsoft.Win32;
using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace HiveVolume
{
    internal sealed partial class TrayMenu
    {
        private const string SampleDevice = "\uD5E4\uB4DC\uD3F0 (USB DAC)";

        [DllImport("user32.dll", CharSet=CharSet.Unicode)]
        private static extern int GetMenuString(IntPtr handle, uint id, StringBuilder text, int size, uint flags);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)]
        private static extern bool CallMsgFilter(ref MenuMessage message, int code);
        [DllImport("user32.dll")]
        private static extern bool GetMenuItemRect(IntPtr window, IntPtr menu, uint index, out NativeRect bounds);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out NativeRect bounds);
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, int msg, IntPtr wp, IntPtr lp);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr process);
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left, Top, Right, Bottom;
            public int Height { get { return Bottom - Top; } }
            public Point Center { get { return new Point((Left + Right) / 2, (Top + Bottom) / 2); } }
        }

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        private string Caption(uint id)
        {
            var sb = new StringBuilder(512);
            GetMenuString(popup, id, sb, sb.Capacity, 0);
            return sb.ToString();
        }

        private NativeRect BoundsOf(uint index)
        {
            NativeRect rect;
            Check(GetMenuItemRect(IntPtr.Zero, popup, index, out rect), "Missing menu row " + index);
            return rect;
        }

        private void Snapshot(string name)
        {
            NativeRect frame;
            Check(menuWindow != IntPtr.Zero && GetWindowThreadProcessId(menuWindow, IntPtr.Zero) == GetCurrentThreadId(),
                "Expected this test's own menu window");
            Check(GetWindowRect(menuWindow, out frame), "No frame");
            using (var bmp = new Bitmap(frame.Right - frame.Left, frame.Bottom - frame.Top))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    var dc = g.GetHdc();
                    try { SendMessage(menuWindow, 0x0317, dc, new IntPtr(0x1e)); } // WM_PRINT
                    finally { g.ReleaseHdc(dc); }
                }
                bmp.Save(Path.Combine("build", "Native-" + name + ".png"));
                Console.WriteLine("{0}: {1} x {2}, row {3}, left {4}, top {5}", name, bmp.Width, bmp.Height, BoundsOf(0).Height, frame.Left, frame.Top);
            }
        }

        // The timer runs inside Windows' own menu loop, without touching
        // global mouse/keyboard input, the real startup entry or live audio.
        private void InMenu(Action show, params Action[] steps)
        {
            RunLoop(show, false, steps);
        }

        private void RunLoop(Action show, bool mustClose, params Action[] steps)
        {
            Application.DoEvents();
            System.Threading.Thread.Sleep(45);
            Application.DoEvents();
            int step = 0;
            int wait = 0;
            Exception error = null;
            using (var timer = new Timer { Interval = 125 })
            {
                timer.Tick += (s,e) => {
                    try
                    {
                        // WM_ENTERIDLE supplies the popup handle. On a cold
                        // start the first timer message can arrive before it.
                        if (step == 0 && menuWindow == IntPtr.Zero)
                        {
                            if (++wait < 16) return;
                            throw new InvalidOperationException("Waiting for the native menu timed out.");
                        }
                        if (step == 0) wait = 0;
                        if (step == steps.Length)
                        {
                            if (mustClose && ++wait < 5) return;
                            if (mustClose) throw new InvalidOperationException("Popup failed to close");
                            EndMenu();
                            return;
                        }
                        steps[step++]();
                    }
                    catch (Exception ex) { error = ex; EndMenu(); }
                };
                timer.Start();
                show();
                timer.Stop();
            }
            if (error != null) throw error;
            Check(step == steps.Length, "Menu unexpectedly closed at step " + step);
            Check(!Visible && popup == IntPtr.Zero && menuWindow == IntPtr.Zero, "Popup leaked");
        }

        private void ExpectClose(Action open, Action input)
        {
            RunLoop(open, true, input);
        }

        private void TestStartup()
        {
            const string exe = @"C:\Programs\Hive Volume\HiveVolume.exe";
            const string portable = @"""D:\Old Folder\HiveVolume.exe""";
            string path = @"Software\HiveVolume-Menu-Test-" + Guid.NewGuid().ToString("N");
            using (var key = Registry.CurrentUser.CreateSubKey(path))
            try
            {
                StartupEntry entry = null;
                Action refresh = () => {
                    entry = new StartupEntry(key, exe);
                    StartupChecked = entry.IsCurrent;
                    StartupEnabled = entry.CanChange;
                };
                Action toggle = () => entry.Toggle(key);
                StartupRequested += toggle;
                refresh();
                Check(StartupEnabled && !StartupChecked, "First install should allow startup");
                Dispatch(Startup);
                refresh();
                Check(StartupEnabled && StartupChecked, "Startup check missing");
                Dispatch(Startup);
                Check(key.GetValue("HiveVolume") == null, "Could not turn off startup");
                key.SetValue("HiveVolume", portable);
                refresh();
                Check(StartupEnabled && !StartupChecked, "Moved portable path locked the menu");
                Dispatch(Startup);
                Check((string)key.GetValue("HiveVolume") == "\"" + exe + "\"", "Startup transfer failed");
                refresh();
                key.SetValue("HiveVolume", portable);
                bool changed = false;
                try { Dispatch(Startup); }
                catch (InvalidOperationException) { changed = true; }
                Check(changed && (string)key.GetValue("HiveVolume") == portable, "Overwrote a newer setting");
                foreach (var custom in new[] { portable + " --custom", @"""D:\Other.exe""", @"""relative\HiveVolume.exe""" })
                {
                    key.SetValue("HiveVolume", custom);
                    refresh();
                    Check(!StartupEnabled && !StartupChecked, "Unexpected command accepted");
                    Dispatch(Startup);
                    Check((string)key.GetValue("HiveVolume") == custom, "Unexpected command overwritten");
                }
                StartupRequested -= toggle;
                StartupEnabled = true;
                Console.WriteLine("Startup toggle, path transfer and custom command checks passed.");
            }
            finally { Registry.CurrentUser.DeleteSubKey(path); }
        }

        private void Test()
        {
            TestStartup();
            var point = new Point(600, 480);
            var when = new DateTime(2026, 12, 24, 21, 20, 0);
            int opened = 0, commands = 0, quits = 0;
            RefreshRequested += () => { opened++; SetOutput(new AudioState(SampleDevice, .17f, false, false, true)); };
            PauseChanged += () => commands++;
            StartupRequested += () => commands++;
            SettingsRequested += () => commands++;
            QuitRequested += () => { commands++; quits++; };
            foreach (var button in new[] { MouseButtons.Left, MouseButtons.Middle, MouseButtons.XButton1, MouseButtons.XButton2 })
                OnTrayMouseUp(button, point);
            Check(opened == 0 && commands == 0 && !Visible, "Unexpected tray action");
            StartupChecked = true;
            Action open = () => OnTrayMouseUp(MouseButtons.Right, point);
            int initialWidth = 0;
            InMenu(open, () => {
                Check(Visible && opened == 1, "Right click did not open");
                Check(Caption(Device) == Pair(SampleDevice,"17%") && Caption(Quit) == "Quit", "Menu labels");
                Check((GetMenuState(popup, Startup, 0) & Checked) != 0, "Missing startup check");
                Check((GetMenuState(popup, Device, 0) & Grayed) != 0, "Status is actionable");
                Snapshot("First");
                initialWidth = BoundsOf(0).Right - BoundsOf(0).Left;
                for (uint i = 0; i < 9; i++)
                {
                    var center = BoundsOf(i).Center;
                    Check(ShouldDismiss(LeftDown, center) == (i < 4 || i == 7), "Hit test on row " + i);
                    Check(ShouldDismiss(RightDown, center), "Secondary button on row " + i);
                }
                Record(ActionKey.Down, new AudioState(SampleDevice, .04f, false, false, true), when);
            }, () => {
                Check(Caption(LastAction).Contains("21:20:00") && Caption(Device).EndsWith("4%"), "Live update");
                Snapshot("Live");
                Check(BoundsOf(0).Right - BoundsOf(0).Left == initialWidth, "First turn resized the menu");
                Record(ActionKey.Mute, new AudioState(SampleDevice, 1f, true, false, true), when);
            }, () => {
                Snapshot("Muted");
                Check(BoundsOf(0).Right - BoundsOf(0).Left == initialWidth, "Mute resized the menu");
                Record(ActionKey.Down, new AudioState("Headphones (USB DAC)", .32f, false, false, true), when);
            }, () => {
                Snapshot("Readme");
                Record(ActionKey.Down, new AudioState(SampleDevice, .04f, false, false, true), when);
                OnTrayMouseUp(MouseButtons.Right, point);
            });
            Check(commands == 0, "Repeat tray click dispatched a command");
            ExpectClose(open, () => {
                Snapshot("Menu");
                Check(Caption(Device).EndsWith("17%") && Caption(LastAction).Contains("4%"), "Lost current or prior level");
                PostMessage(menuWindow, 0x100, new IntPtr((int)Keys.Escape), new IntPtr(1));
            });
            Check(commands == 0, "Escape dispatched a command");
            Console.WriteLine("Escape passed");
            ExpectClose(open, () => {
                PostMessage(menuWindow, 0x100, new IntPtr((int)Keys.Up), new IntPtr(1));
                PostMessage(menuWindow, 0x100, new IntPtr((int)Keys.Return), new IntPtr(1));
            });
            Check(commands == 1 && quits == 1, "Keyboard command did not run");
            Console.WriteLine("Keyboard command passed");
            commands = 0;
            ExpectClose(open, () => {
                var message = new MenuMessage { Window = menuWindow, Message = LeftDown, Position = BoundsOf(0).Center };
                Check(CallMsgFilter(ref message, MenuFilter), "Status click not handled");
            });
            foreach (var id in new[] { Device, Forwarding, LastAction, 0u }) Dispatch(id);
            Check(commands == 0, "Non-command activated");
            foreach (var id in new[] { Pause, Startup, Settings, Quit }) Dispatch(id);
            Check(commands == 4 && Paused, "Unexpected command dispatch");
            StartupEnabled = false;
            ExpectClose(open, () => {
                Check(ShouldDismiss(LeftDown, BoundsOf(5).Center), "Disabled startup did not dismiss");
                var message = new MenuMessage { Window = menuWindow, Message = LeftDown, Position = BoundsOf(3).Center };
                Check(CallMsgFilter(ref message, MenuFilter), "Separator click not handled");
            });
            Dispatch(Startup);
            Check(commands == 4, "Disabled startup changed");
            SetOutput(new AudioState("Speakers & Microphone", 1f, true, false, true));
            Check(mode == "Forwarding paused" && Pair(output, level).Contains("&&"), "Paused state or device escaping");
            Console.WriteLine("Native popup, right-click only, live status, hit tests and command dispatch passed.");
        }

        [STAThread]
        public static int Main(string[] args)
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                using (var menu = new TrayMenu()) menu.Test();
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
                return 1;
            }
        }
    }
}
