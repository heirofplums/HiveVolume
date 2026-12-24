using System;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HiveVolume
{
    // A tray app has no main window. This invisible owner gives the system
    // popup a foreground window for keyboard input and click-away dismissal.
    internal sealed partial class TrayMenu : Form
    {
        internal event Action RefreshRequested, PauseChanged, StartupRequested, SettingsRequested, QuitRequested;
        internal bool Paused { get; private set; }
        internal bool StartupChecked, StartupEnabled = true;

        private const uint Device = 1, Forwarding = 2, LastAction = 3;
        private const uint Pause = 4, Startup = 5, Settings = 6, Quit = 7;
        private IntPtr popup, menuWindow;
        private readonly FilterProc filter;
        private Point dismissPoint;
        private int? dismissTime;
        private string output = "", level = "", mode = "", mute = "";
        private string activity = "Waiting for dial input", time = "";
        private string statusText;

        internal TrayMenu()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(1, 1);
            Opacity = 0;
            filter = FilterMenuInput;
        }

        internal void OnTrayMouseUp(MouseButtons button, Point point)
        {
            if (button != MouseButtons.Right) return;
            if (popup != IntPtr.Zero)
            {
                EndMenu();
                return;
            }
            // The press can dismiss the menu before Explorer sends mouse-up.
            if (dismissTime.HasValue && unchecked((uint)(Environment.TickCount - dismissTime.Value)) <
                SystemInformation.DoubleClickTime && Math.Abs(point.X - dismissPoint.X) <= SystemInformation.DragSize.Width &&
                Math.Abs(point.Y - dismissPoint.Y) <= SystemInformation.DragSize.Height)
            {
                dismissTime = null;
                return;
            }
            dismissTime = null;
            if (RefreshRequested != null) RefreshRequested();
            uint command = ShowMenu(point);
            Dispatch(command);
        }

        private void Append(uint id, string text, uint flags)
        {
            if (!AppendMenu(popup, flags, new UIntPtr(id), text))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        private void Populate()
        {
            Append(Device, Pair(output, level), Grayed);
            statusText = StatusText();
            Append(Forwarding, statusText, Grayed);
            Append(LastAction, Pair(activity, time), Grayed);
            Append(0, null, Separator);
            Append(Pause, "Pause forwarding", Paused ? Checked : 0);
            Append(Startup, "Start at sign-in", (StartupChecked ? Checked : 0) | (StartupEnabled ? 0 : Grayed));
            Append(Settings, "Sound settings", 0);
            Append(0, null, Separator);
            Append(Quit, "Quit", 0);
        }

        private uint ShowMenu(Point point)
        {
            popup = CreatePopupMenu();
            if (popup == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            IntPtr hook = IntPtr.Zero;
            try
            {
                Populate();
                Location = point;
                Show();
                SetForegroundWindow(Handle);
                // WH_MSGFILTER applies only to this UI thread during TrackPopupMenuEx.
                hook = SetWindowsHookEx(-1, filter, IntPtr.Zero, GetCurrentThreadId());
                uint command = TrackPopupMenuEx(popup, ReturnCommand | AlignRight | AlignBottom,
                    point.X, point.Y, Handle, IntPtr.Zero);
                if (command == 0 && GetAsyncKeyState(2) < 0)
                {
                    dismissTime = Environment.TickCount;
                    dismissPoint = Cursor.Position;
                }
                return command;
            }
            finally
            {
                if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
                menuWindow = IntPtr.Zero;
                DestroyMenu(popup);
                popup = IntPtr.Zero;
                // WM_NULL completes the tray focus handoff before the next click.
                PostMessage(Handle, 0, IntPtr.Zero, IntPtr.Zero);
                Hide();
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == EnterIdle && m.WParam.ToInt64() == MenuFilter && popup != IntPtr.Zero)
                menuWindow = m.LParam;
            base.WndProc(ref m);
        }

        private bool ShouldDismiss(int message, Point position)
        {
            if (message == RightDown || message == MiddleDown) return true;
            if (message != LeftDown) return false;
            int index = MenuItemFromPoint(IntPtr.Zero, popup, position);
            // Windows handles outside clicks and enabled commands. It normally
            // leaves a menu open when a disabled row or separator is pressed.
            if (index < 0) return menuWindow != IntPtr.Zero && WindowFromPoint(position) == menuWindow;
            return (GetMenuState(popup, (uint)index, ByPosition) & (Grayed | Disabled | Separator)) != 0;
        }

        private IntPtr FilterMenuInput(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code == MenuFilter && popup != IntPtr.Zero)
            {
                var msg = (MenuMessage)Marshal.PtrToStructure(lParam, typeof(MenuMessage));
                if (ShouldDismiss(msg.Message, msg.Position))
                {
                    EndMenu();
                    return new IntPtr(1);
                }
            }
            return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        }

        private void Dispatch(uint command)
        {
            switch (command)
            {
                case Pause:
                    Paused = !Paused;
                    if (PauseChanged != null) PauseChanged();
                    break;
                case Startup:
                    if (StartupEnabled && StartupRequested != null) StartupRequested();
                    break;
                case Settings:
                    if (SettingsRequested != null) SettingsRequested();
                    break;
                case Quit:
                    if (QuitRequested != null) QuitRequested();
                    break;
            }
        }

        internal void SetOutput(AudioState state)
        {
            string nextMode = Paused ? "Forwarding paused" : state.Mode;
            if (mode != nextMode || mute != state.MuteState) statusText = null;
            output = state.Output;
            level = state.Level;
            mode = nextMode;
            mute = state.MuteState;
            UpdateHeader();
        }

        internal void SetUnavailable(string title, string reason)
        {
            statusText = null;
            output = title;
            mode = reason;
            level = mute = "";
            UpdateHeader();
        }

        internal void Record(ActionKey key, AudioState state, DateTime when)
        {
            string command = key == ActionKey.Mute ? "Mute" : key == ActionKey.Down ? "Down" : "Up";
            if (state.Forwarding)
                command = key == ActionKey.Mute ? state.MuteState : command + " to " + state.Level;
            activity = command + (state.Forwarding ? " \u00b7 Forwarded" : " \u00b7 Native");
            time = when.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            SetOutput(state);
        }

        internal void RecordError(string error)
        {
            activity = "Last error: " + error;
            time = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            UpdateHeader();
        }

        private static string Pair(string label, string value)
        {
            // Keep device names literal and reserve tab for the system column.
            label = label.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Replace('\b', ' ').Replace('\a', ' ');
            var elements = new StringInfo(label);
            if (elements.LengthInTextElements > 48) label = elements.SubstringByTextElements(0, 47) + "\u2026";
            return label.Replace("&", "&&") + (value.Length == 0 ? "" : "\t" + value);
        }

        private string StatusText()
        {
            if (mute.Length == 0) return Pair(mode, mute);
            // Keep both native tab stops wide enough for the first dial event.
            // Reserve space on the steady status row, away from the visible
            // edges, so that the menu never jumps under the pointer.
            using (var font = SystemFonts.MenuFont)
            {
                Func<string,int> width = text => TextRenderer.MeasureText(text, font, Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
                int space = Math.Max(1, width("x x") - width("xx"));
                int left = width("Down to 100% \u00b7 Forwarded") - width(mode);
                int right = Math.Max(width("Unmuted"), width("00:00:00")) - width(mute);
                return Pair(mode + new string(' ', Math.Max(0, (left + space - 1) / space)),
                    new string(' ', Math.Max(0, right / space)) + mute);
            }
        }

        private void UpdateHeader()
        {
            if (popup == IntPtr.Zero) return;
            ModifyMenu(popup, Device, Grayed, new UIntPtr(Device), Pair(output, level));
            if (statusText == null)
            {
                statusText = StatusText();
                ModifyMenu(popup, Forwarding, Grayed, new UIntPtr(Forwarding), statusText);
            }
            ModifyMenu(popup, LastAction, Grayed, new UIntPtr(LastAction), Pair(activity, time));
            if (menuWindow != IntPtr.Zero) InvalidateRect(menuWindow, IntPtr.Zero, true);
        }
    }
}
