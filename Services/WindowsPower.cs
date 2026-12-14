using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace KillerShell.Services
{
    /// <summary>The power plans through powrprof, which lets a standard user change the plan in use and its times.</summary>
    internal sealed class WindowsPower : IPowerStore
    {
        private const uint AccessScheme = 16;
        private static readonly Guid VideoGroup = new("7516b95f-f776-4464-8c53-06167f40cc99");
        private static readonly Guid VideoIdle = new("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e");
        private static readonly Guid SleepGroup = new("238c9fa8-0aad-41ed-83f4-97be242c8f20");
        private static readonly Guid SleepIdle = new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");

        private static readonly Guid HibernateIdle = new("9d7815a6-7ee4-497e-8888-515a05f02364");
        private static readonly Guid ButtonGroup = new("4f971e89-eebd-4455-a8de-9e59040e7347");
        private static readonly Guid PowerButtonAction = new("7648efa3-dd9c-4e3e-b566-50f929386280");
        private static readonly Guid SleepButtonAction = new("96996bc0-ad50-47ec-923b-6f41874dd9eb");
        private static readonly Guid LidAction = new("5ca83367-6e45-459f-a27b-476b1d01c936");

        // SYSTEM_POWER_CAPABILITIES is 76 bytes, and the ones read here are all single bytes.
        private const int PowerButton = 0, SleepButton = 1, Lid = 2, S1 = 3, S2 = 4, S3 = 5, S4 = 6, HibernateFile = 8, ModernStandby = 20, Batteries = 30;
        private readonly byte[] _capabilities = new byte[76];

        internal WindowsPower()
        {
            if (!GetPwrCapabilities(_capabilities)) Array.Clear(_capabilities, 0, _capabilities.Length);
        }

        public bool HasBattery => _capabilities[Batteries] != 0;
        public bool CanSleep => (_capabilities[S1] | _capabilities[S2] | _capabilities[S3] | _capabilities[ModernStandby]) != 0;

        public bool CanHibernate => _capabilities[S4] != 0 && _capabilities[HibernateFile] != 0;
        public bool Has(PowerTime button) => _capabilities[button switch { PowerTime.PowerButton => PowerButton, PowerTime.SleepButton => SleepButton, _ => Lid }] != 0;

        public IReadOnlyList<PowerPlan> Plans()
        {
            var plans = new List<PowerPlan>();
            for (uint index = 0; ; index++)
            {
                uint size = 16;
                if (PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, AccessScheme, index, out var plan, ref size) != 0) return plans;
                plans.Add(new PowerPlan(plan, Name(plan)));
            }
        }

        public Guid? Active()
        {
            if (PowerGetActiveScheme(IntPtr.Zero, out var found) != 0) return null;
            try { return Marshal.PtrToStructure<Guid>(found); }
            finally { LocalFree(found); }
        }

        public bool Activate(Guid plan) => PowerSetActiveScheme(IntPtr.Zero, ref plan) == 0;

        public bool Allowed(PowerTime time, bool onBattery)
        {
            var (_, setting) = Ids(time);
            return PowerSettingAccessCheck(onBattery ? 1u : 0u, ref setting) == 0;
        }

        public uint? Read(Guid plan, PowerTime time, bool onBattery)
        {
            var (group, setting) = Ids(time);
            uint seconds;
            uint error = onBattery
                ? PowerReadDCValueIndex(IntPtr.Zero, ref plan, ref group, ref setting, out seconds)
                : PowerReadACValueIndex(IntPtr.Zero, ref plan, ref group, ref setting, out seconds);
            return error == 0 ? seconds : null;
        }

        public bool Write(Guid plan, PowerTime time, bool onBattery, uint seconds)
        {
            var (group, setting) = Ids(time);
            return (onBattery
                ? PowerWriteDCValueIndex(IntPtr.Zero, ref plan, ref group, ref setting, seconds)
                : PowerWriteACValueIndex(IntPtr.Zero, ref plan, ref group, ref setting, seconds)) == 0;
        }

        private static (Guid Group, Guid Setting) Ids(PowerTime time) => time switch
        {
            PowerTime.Screen => (VideoGroup, VideoIdle),
            PowerTime.Sleep => (SleepGroup, SleepIdle),
            PowerTime.Hibernate => (SleepGroup, HibernateIdle),
            PowerTime.PowerButton => (ButtonGroup, PowerButtonAction),
            PowerTime.SleepButton => (ButtonGroup, SleepButtonAction),
            _ => (ButtonGroup, LidAction),
        };

        private static string Name(Guid plan)
        {
            uint size = 0;
            if (PowerReadFriendlyName(IntPtr.Zero, ref plan, IntPtr.Zero, IntPtr.Zero, null, ref size) is not (0 or 234) || size == 0) return plan.ToString();   // 234: more data
            var name = new byte[size];
            return PowerReadFriendlyName(IntPtr.Zero, ref plan, IntPtr.Zero, IntPtr.Zero, name, ref size) == 0
                ? System.Text.Encoding.Unicode.GetString(name).TrimEnd('\0') : plan.ToString();
        }

        [DllImport("powrprof.dll")] [return: MarshalAs(UnmanagedType.U1)] private static extern bool GetPwrCapabilities([Out] byte[] capabilities);
        [DllImport("powrprof.dll")] private static extern uint PowerEnumerate(IntPtr root, IntPtr scheme, IntPtr group, uint access, uint index, out Guid found, ref uint size);
        [DllImport("powrprof.dll")] private static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
        [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
        [DllImport("powrprof.dll")] private static extern uint PowerSettingAccessCheck(uint access, ref Guid setting);
        [DllImport("powrprof.dll")] private static extern uint PowerReadFriendlyName(IntPtr root, ref Guid scheme, IntPtr group, IntPtr setting, [Out] byte[]? name, ref uint size);
        [DllImport("powrprof.dll")] private static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")] private static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")] private static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, uint value);
        [DllImport("powrprof.dll")] private static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, uint value);
        [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
    }
}
