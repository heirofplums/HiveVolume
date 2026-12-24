using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace HiveVolume
{
    internal sealed partial class TrayMenu
    {
        private const uint Grayed = 1, Disabled = 2, Checked = 8, ByPosition = 0x400, Separator = 0x800;
        private const uint ReturnCommand = 0x100, AlignRight = 8, AlignBottom = 0x20;
        private const int EnterIdle = 0x121, MenuFilter = 2;
        private const int LeftDown = 0x201, RightDown = 0x204, MiddleDown = 0x207;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr CreatePopupMenu();

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool AppendMenu(IntPtr menu, uint flags, UIntPtr id, string text);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool ModifyMenu(IntPtr menu, uint command, uint flags, UIntPtr id, string text);

        [DllImport("user32.dll")]
        private static extern uint TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr owner, IntPtr options);

        [DllImport("user32.dll")]
        private static extern bool DestroyMenu(IntPtr menu);

        [DllImport("user32.dll")]
        private static extern bool EndMenu();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool InvalidateRect(IntPtr window, IntPtr rect, bool erase);

        [DllImport("user32.dll")]
        private static extern int MenuItemFromPoint(IntPtr window, IntPtr menu, Point point);

        [DllImport("user32.dll")]
        private static extern uint GetMenuState(IntPtr menu, uint id, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point point);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int button);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [StructLayout(LayoutKind.Sequential)]
        private struct MenuMessage
        {
            internal IntPtr Window;
            internal int Message;
            internal IntPtr WParam, LParam;
            internal uint Time;
            internal Point Position;
        }

        private delegate IntPtr FilterProc(int code, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWindowsHookEx(int type, FilterProc filter, IntPtr module, uint threadId);

        [DllImport("user32.dll")]
        private static extern bool UnhookWindowsHookEx(IntPtr hook);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    }
}
