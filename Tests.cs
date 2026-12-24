using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HiveVolume
{
    // These calls fill byte arrays only. No input is injected or sent to USB.
    internal static class Tests
    {
        [DllImport("hid.dll")]
        private static extern int HidP_InitializeReportForID(int type, byte id, byte[] descriptor,
            [Out] byte[] report, int length);
        [DllImport("hid.dll")]
        private static extern int HidP_SetUsages(int type, ushort page, ushort link, ushort[] usages,
            ref uint count, byte[] descriptor, [In, Out] byte[] report, int length);

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        private static void Inspect(HiveDevice hive, HashSet<ActionKey> passed)
        {
            Console.WriteLine("Hive HID {0}, input size {1}", hive.Name, hive.ReportLength);
            for (int id = 0; id <= 255; id++)
            {
                var blank = new byte[hive.ReportLength];
                if (HidP_InitializeReportForID(0, (byte)id, hive.Descriptor, blank, blank.Length)
                    != HiveDevice.Success) continue;
                foreach (ActionKey key in Enum.GetValues(typeof(ActionKey)))
                {
                    var report = (byte[])blank.Clone();
                    uint count = 1;
                    if (HidP_SetUsages(0, HiveDevice.Consumer, 0, new[] { (ushort)key }, ref count,
                        hive.Descriptor, report, report.Length) != HiveDevice.Success) continue;
                    var keys = new List<ActionKey>();
                    foreach (var bytes in new[] { blank, report, report, blank, report, blank })
                        hive.Decode(bytes, keys.Add);
                    Check(keys.Count == 2 && keys[0] == key && keys[1] == key, "Decode failed: " + key);
                    Console.WriteLine("  {0} => {1} press / hold / release / repeat OK", BitConverter.ToString(report), key);
                    passed.Add(key);
                }
            }
        }

        private static void Listen()
        {
            using (var input = new HiveInput((id, key) =>
                Console.WriteLine("{0:HH:mm:ss.fff} {1} {2}", DateTime.Now, id, key), Console.Error.WriteLine))
            using (var timer = new Timer { Interval = 180000 })
            {
                timer.Tick += (s, e) => Application.ExitThread();
                timer.Start();
                Console.WriteLine("Listening to the Hive only for three minutes. No forwarding by this test.");
                Application.Run();
            }
            Console.WriteLine(Audio.Status());
        }

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                Console.WriteLine(Audio.Status());
                if (args.Length == 1 && args[0] == "--listen") { Listen(); return 0; }
                Check(HiveInput.Identify(@"\\?\HID#VID_0B05&PID_19AF&MI_02#x") == null, "Unrelated ASUS HID");
                Check(HiveInput.Identify(@"\\?\HID#VID_0B05&PID_1BC4&MI_00#x") == null, "Vendor interface");
                Check(HiveInput.Identify(@"\\?\hid#vid_0b05&pid_1bb7&mi_02#x") != null, "Hive recognition");
                var filter = new DialFilter();
                Check(filter.Accept("A", ActionKey.Up, 0), "First click");
                Check(!filter.Accept("B", ActionKey.Up, 5), "Duplicate on alternate interface");
                Check(filter.Accept("A", ActionKey.Up, 10), "Next click");
                Check(filter.Accept("A", ActionKey.Up, 15), "Fast turn");
                Check(filter.Accept("B", ActionKey.Down, 20), "Direction change");
                Check(filter.Accept("A", ActionKey.Down, 150), "Delayed click");
                Console.WriteLine("Device filtering and click handling OK");
                var detected = new HashSet<ActionKey>();
                using (new HiveInput((id, key) => {}, error => { throw error; }))
                {
                    foreach (var device in HiveInput.Connected()) Inspect(device, detected);
                }
                Check(detected.Count == 3, "Could not validate all three controls on the connected Hive.");
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
