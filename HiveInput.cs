using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace HiveVolume
{
    internal enum ActionKey : ushort { Up = 0xE9, Down = 0xEA, Mute = 0xE2 }

    // Coalesce a matching pair across interfaces without slowing a fast turn
    // that produces many consecutive clicks on the same interface.
    internal sealed class DialFilter
    {
        private string previous;
        private ActionKey key;
        private int time;

        internal bool Accept(string source, ActionKey action, int timestamp)
        {
            if (previous != null && source != previous && key == action &&
                unchecked((uint)(timestamp - time)) <= 25)
            {
                previous = null;
                return false;
            }
            previous = source;
            time = timestamp;
            key = action;
            return true;
        }
    }

    // Use the HID parser supplied by Windows. The two consumer-control
    // collections in the Hive II USB container have different report formats.
    internal sealed class HiveDevice
    {
        internal const ushort Consumer = 0x0C;
        internal const int Success = 0x00110000;
        internal readonly string Name;
        internal readonly byte[] Descriptor;
        internal readonly ushort ReportLength;
        private readonly HashSet<ushort> pressed = new HashSet<ushort>();

        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(byte[] data, [Out] ushort[] caps);
        [DllImport("hid.dll")]
        private static extern int HidP_GetUsages(int type, ushort page, ushort link,
            [Out] ushort[] usages, ref uint count, byte[] data, byte[] report, uint length);

        internal HiveDevice(string name, byte[] data)
        {
            Name = name;
            Descriptor = data;
            var caps = new ushort[32]; // HIDP_CAPS
            if (HidP_GetCaps(data, caps) != Success || caps[0] != 1 || caps[1] != Consumer)
                throw new ArgumentException("Expected a Consumer Control HID collection.");
            ReportLength = caps[2];
        }

        internal void Decode(byte[] report, Action<ActionKey> onPress)
        {
            if (report.Length != ReportLength) return;
            var usages = new ushort[32];
            uint count = (uint)usages.Length;
            if (HidP_GetUsages(0, Consumer, 0, usages, ref count, Descriptor, report,
                               (uint)report.Length) != Success) return;

            foreach (ActionKey key in Enum.GetValues(typeof(ActionKey)))
            {
                ushort usage = (ushort)key;
                if (Array.IndexOf(usages, usage, 0, (int)count) < 0) pressed.Remove(usage);
                else if (pressed.Add(usage)) onPress(key);
            }
        }
    }

    internal sealed class HiveInput : NativeWindow, IDisposable
    {
        private const int Input = 0xFF, DeviceChange = 0xFE;
        private const uint Hid = 2, DeviceName = 0x20000007, PreparsedData = 0x20000005;
        private const uint RawInput = 0x10000003, InputSink = 0x100, Notify = 0x2000;
        private static readonly int HeaderLength = 8 + 2 * IntPtr.Size;
        private readonly Dictionary<IntPtr, HiveDevice> devices = new Dictionary<IntPtr, HiveDevice>();
        private readonly Action<string, ActionKey> onPress;
        private readonly Action<Exception> onError;
        private readonly DialFilter filter = new DialFilter();

        [DllImport("user32.dll")]
        private static extern int GetMessageTime();

        [StructLayout(LayoutKind.Sequential)]
        private struct Registration
        {
            internal ushort Page, Usage;
            internal uint Flags;
            internal IntPtr Target;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Device
        {
            internal IntPtr Handle;
            internal uint Type;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterRawInputDevices(ref Registration device, uint count, int size);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetRawInputDeviceList([Out] Device[] list, ref uint count, int size);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetRawInputDeviceInfoW(IntPtr device, uint command, [Out] byte[] buffer, ref uint size);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetRawInputData(IntPtr handle, uint command, [Out] byte[] buffer, ref uint size, int header);

        internal HiveInput(Action<string, ActionKey> onPress, Action<Exception> onError)
        {
            this.onPress = onPress;
            this.onError = onError;
            CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE
            var reg = new Registration { Page = HiveDevice.Consumer, Usage = 1,
                Flags = InputSink | Notify, Target = Handle };
            if (!RegisterRawInputDevices(ref reg, 1, Marshal.SizeOf(reg)))
                throw new Win32Exception();
        }

        internal static string Identify(string path)
        {
            foreach (string id in new[] { "1BB7&MI_02", "1BC4&MI_01" })
                if (path.StartsWith(@"\\?\HID#VID_0B05&PID_" + id + "#", StringComparison.OrdinalIgnoreCase))
                    return id;
            return null;
        }

        private static byte[] Info(IntPtr handle, uint command)
        {
            uint size = 0;
            if (GetRawInputDeviceInfoW(handle, command, null, ref size) < 0 || size == 0) return null;
            var bytes = new byte[command == DeviceName ? size * 2 : size];
            return GetRawInputDeviceInfoW(handle, command, bytes, ref size) < 0 ? null : bytes;
        }

        private static HiveDevice Open(IntPtr handle)
        {
            var bytes = Info(handle, DeviceName);
            if (bytes == null) return null;
            string id = Identify(Encoding.Unicode.GetString(bytes).TrimEnd('\0'));
            if (id == null) return null;
            var descriptor = Info(handle, PreparsedData);
            return descriptor == null ? null : new HiveDevice(id, descriptor);
        }

        internal static IEnumerable<HiveDevice> Connected()
        {
            uint count = 0;
            int size = Marshal.SizeOf(typeof(Device));
            if (GetRawInputDeviceList(null, ref count, size) < 0) throw new Win32Exception();
            var devices = new Device[count + 8];
            count = (uint)devices.Length;
            int found = GetRawInputDeviceList(devices, ref count, size);
            if (found < 0) throw new Win32Exception();
            for (int i = 0; i < found; ++i)
            {
                if (devices[i].Type != Hid) continue;
                var hive = Open(devices[i].Handle);
                if (hive != null) yield return hive;
            }
        }

        private void Read(IntPtr handle)
        {
            uint size = 0;
            if (GetRawInputData(handle, RawInput, null, ref size, HeaderLength) < 0 ||
                size < HeaderLength + 8 || size > 65536) return;
            var data = new byte[size];
            int read = GetRawInputData(handle, RawInput, data, ref size, HeaderLength);
            if (read < HeaderLength + 8 || BitConverter.ToUInt32(data, 0) != Hid) return;
            IntPtr source = IntPtr.Size == 8 ? new IntPtr(BitConverter.ToInt64(data, 8))
                                             : new IntPtr(BitConverter.ToInt32(data, 8));
            HiveDevice hive;
            if (!devices.TryGetValue(source, out hive))
            {
                hive = Open(source);
                if (hive == null) return;
                devices[source] = hive;
            }

            int length = BitConverter.ToInt32(data, HeaderLength);
            int count = BitConverter.ToInt32(data, HeaderLength + 4);
            int offset = HeaderLength + 8;
            if (length <= 0 || length != hive.ReportLength || count > (read - offset) / length) return;
            int timestamp = GetMessageTime();
            var report = new byte[length];
            for (int i = 0; i < count; ++i, offset += length)
            {
                Buffer.BlockCopy(data, offset, report, 0, length);
                hive.Decode(report, key => {
                    if (filter.Accept(hive.Name, key, timestamp)) onPress(hive.Name, key);
                });
            }
        }

        protected override void WndProc(ref Message message)
        {
            try
            {
                if (message.Msg == DeviceChange) devices.Remove(message.LParam);
                if (message.Msg == Input) Read(message.LParam);
            }
            catch (Exception error) { onError(error); }
            base.WndProc(ref message);
        }

        public void Dispose()
        {
            var remove = new Registration { Page = HiveDevice.Consumer, Usage = 1, Flags = 1 };
            RegisterRawInputDevices(ref remove, 1, Marshal.SizeOf(remove));
            DestroyHandle();
        }
    }
}
