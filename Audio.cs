using System;
using System.Runtime.InteropServices;

namespace HiveVolume
{
    internal sealed class AudioState
    {
        internal readonly string Output, Level, Mode;
        internal readonly bool Muted, Forwarding;

        internal AudioState(string output, float level, bool muted, bool native, bool forward)
        {
            Output = output;
            Level = string.Format("{0:0}%", level * 100);
            Muted = muted;
            Forwarding = forward;
            Mode = native ? "Native (Hive default)" :
                forward ? "Ready to forward" : "Native (Hive output inactive)";
        }

        internal string MuteState { get { return Muted ? "Muted" : "Unmuted"; } }

        public override string ToString()
        {
            return string.Format("{0} - {1} {2} {3}", Mode, Output, Level, MuteState);
        }
    }

    internal static class Audio
    {
        // The Hive's audio function is MI_00. Match the USB identity, independent
        // of the localized endpoint name and the USB port's instance suffix.
        private const string HiveAudioId = @"USB\VID_0B05&PID_1BB7&MI_00\";
        private static readonly PropertyKey AdapterId =
            new PropertyKey("b3f8fa53-0004-438e-9003-51a46e139bfc", 2);
        private static readonly PropertyKey FriendlyName =
            new PropertyKey("a45c254e-df1c-4efd-8020-67d146a850e0", 14);

        public static AudioState Status() { return Route(null); }
        public static AudioState Apply(ActionKey action) { return Route(action); }

        private static AudioState Route(ActionKey? action)
        {
            const int render = 0, console = 0, clsctxAll = 23;
            var devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDevice target = null;
            IAudioEndpointVolume volume = null;
            try
            {
                // Re-resolve for each detent, including after a USB or Bluetooth switch.
                devices.GetDefaultAudioEndpoint(render, console, out target);
                IPropertyStore properties;
                target.OpenPropertyStore(0, out properties);
                string name;
                bool native;
                try
                {
                    name = ReadString(properties, FriendlyName) ?? "Default output";
                    native = IsHive(properties);
                }
                finally { Marshal.ReleaseComObject(properties); }

                bool forward = !native && HasActiveHive(devices);
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                target.Activate(ref iid, clsctxAll, IntPtr.Zero, out volume);
                float level;
                bool muted;
                volume.GetMasterVolumeLevelScalar(out level);
                volume.GetMute(out muted);

                if (forward && action.HasValue)
                {
                    if (action == ActionKey.Mute)
                    {
                        volume.SetMute(!muted, IntPtr.Zero);
                        volume.GetMute(out muted);
                    }
                    else
                    {
                        // A relative change keeps the selected output's own level
                        // and mute state. Never copy the Hive's absolute volume.
                        float delta = action == ActionKey.Up ? 0.02f : -0.02f;
                        float next = Math.Max(0f, Math.Min(1f, level + delta));
                        if (next != level)
                        {
                            volume.SetMasterVolumeLevelScalar(next, IntPtr.Zero);
                            volume.GetMasterVolumeLevelScalar(out level);
                        }
                    }
                }

                return new AudioState(name, level, muted, native, forward);
            }
            finally
            {
                if (volume != null) Marshal.ReleaseComObject(volume);
                if (target != null) Marshal.ReleaseComObject(target);
                Marshal.ReleaseComObject(devices);
            }
        }

        private static bool HasActiveHive(IMMDeviceEnumerator devices)
        {
            const int render = 0, active = 1;
            IMMDeviceCollection outputs;
            devices.EnumAudioEndpoints(render, active, out outputs);
            try
            {
                uint count;
                outputs.GetCount(out count);
                for (uint i = 0; i < count; ++i)
                {
                    IMMDevice output;
                    outputs.Item(i, out output);
                    try
                    {
                        IPropertyStore properties;
                        output.OpenPropertyStore(0, out properties);
                        try { if (IsHive(properties)) return true; }
                        finally { Marshal.ReleaseComObject(properties); }
                    }
                    finally { Marshal.ReleaseComObject(output); }
                }
                return false;
            }
            finally { Marshal.ReleaseComObject(outputs); }
        }

        private static bool IsHive(IPropertyStore properties)
        {
            string id = ReadString(properties, AdapterId);
            return id != null && id.IndexOf(HiveAudioId, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string ReadString(IPropertyStore properties, PropertyKey key)
        {
            PropVariant value;
            properties.GetValue(ref key, out value);
            try
            {
                return value.Type == (ushort)VarEnum.VT_LPWSTR
                    ? Marshal.PtrToStringUni(value.Data) : null;
            }
            finally { PropVariantClear(ref value); }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct PropertyKey
        {
            public Guid Format;
            public int Id;
            public PropertyKey(string format, int id) { Format = new Guid(format); Id = id; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropVariant
        {
            public ushort Type, Reserved1, Reserved2, Reserved3;
            public IntPtr Data, Padding; // Full PROPVARIANT union on x86 and x64.
        }

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PropVariant value);

        // Core Audio COM declarations in vtable order. The CLR translates failed
        // HRESULTs to exceptions so callers can report and recover on the next event.
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection devices);
            void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            void GetCount(out uint count);
            void Item(uint index, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            void Activate(ref Guid iid, int context, IntPtr parameters, out IAudioEndpointVolume volume);
            void OpenPropertyStore(int access, out IPropertyStore store);
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            void GetCount(out uint count);
            void GetAt(uint index, out PropertyKey key);
            void GetValue(ref PropertyKey key, out PropVariant value);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            void RegisterControlChangeNotify(IntPtr callback);
            void UnregisterControlChangeNotify(IntPtr callback);
            void GetChannelCount(out uint count);
            void SetMasterVolumeLevel(float db, IntPtr context);
            void SetMasterVolumeLevelScalar(float level, IntPtr context);
            void GetMasterVolumeLevel(out float db);
            void GetMasterVolumeLevelScalar(out float level);
            void SetChannelVolumeLevel(uint index, float db, IntPtr context);
            void SetChannelVolumeLevelScalar(uint index, float level, IntPtr context);
            void GetChannelVolumeLevel(uint index, out float db);
            void GetChannelVolumeLevelScalar(uint index, out float level);
            void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr context);
            void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }
    }
}
