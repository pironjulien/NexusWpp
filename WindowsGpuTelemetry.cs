using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace DesktopHtmlHost
{
    // One process on one engine: rounded only once summed, many small clients would count for nothing.
    internal sealed class GpuEngineReading { internal string Name = ""; internal double Utilization; }
    internal sealed class WindowsGpuSample
    {
        internal int Utilization=-1, Decode=-1, Encode=-1;
        internal long SharedBytes=-1, DedicatedBytes=-1;
        internal int TopPid=-1, TopPct; // busiest process on this adapter
    }
    internal static class WindowsGpuTelemetry
    {
        internal static int BusiestEngine(IEnumerable<GpuEngineReading> rows,string luid,string kind) {
            if(string.IsNullOrEmpty(luid))return -1;
            var totals=new Dictionary<string,double>();
            foreach(var row in rows) {
                int adapter=row.Name.IndexOf(luid,StringComparison.OrdinalIgnoreCase);
                if(adapter<0 || row.Name.IndexOf("engtype_"+kind,StringComparison.OrdinalIgnoreCase)<0)continue;
                string engine=row.Name.Substring(adapter);
                double old;totals.TryGetValue(engine,out old);totals[engine]=old+Math.Max(0,row.Utilization);
            }
            return totals.Count==0?0:(int)Math.Round(Math.Min(100,totals.Values.Max()));
        }
        // Busiest process on an adapter: per process, its busiest engine of the given kinds
        // (instances are "pid_<pid>_luid_..._engtype_<kind>"). pid -1 when nothing runs.
        internal static void TopProcess(IEnumerable<GpuEngineReading> rows,string luid,string[] kinds,out int pid,out int pct) {
            pid=-1;pct=0;
            if(string.IsNullOrEmpty(luid))return;
            var perEngine=new Dictionary<string,double>();
            foreach(var row in rows) {
                if(row.Name==null||row.Name.IndexOf(luid,StringComparison.OrdinalIgnoreCase)<0)continue;
                bool kindMatch=false;
                foreach(var kind in kinds) if(row.Name.Contains("engtype_"+kind,StringComparison.OrdinalIgnoreCase)) kindMatch=true;
                if(!kindMatch||!row.Name.StartsWith("pid_",StringComparison.OrdinalIgnoreCase))continue;
                int end=row.Name.IndexOf('_',4);
                int p;
                if(end<0||!int.TryParse(row.Name.AsSpan(4,end-4),out p))continue;
                string key=p+"|"+row.Name.Substring(row.Name.IndexOf(luid,StringComparison.OrdinalIgnoreCase));
                double old;perEngine.TryGetValue(key,out old);perEngine[key]=old+Math.Max(0,row.Utilization);
            }
            double busiest=0;
            foreach(var entry in perEngine) {
                int p=int.Parse(entry.Key.AsSpan(0,entry.Key.IndexOf('|')),CultureInfo.InvariantCulture);
                if(entry.Value>busiest){busiest=entry.Value;pid=p;}
            }
            pct=(int)Math.Round(Math.Min(100,busiest));
            if(pct<1){pid=-1;pct=0;}
        }

        internal static int BusiestNpuEngine(IEnumerable<GpuEngineReading> rows,string luid) {
            // Intel exposes Neural engines; other NPU drivers expose Compute engines.
            // Separate engines run concurrently, so retain the busiest, not their sum.
            return Math.Max(BusiestEngine(rows,luid,"Neural"),BusiestEngine(rows,luid,"Compute"));
        }
        // A GPU is as busy as its busiest engine, as in Task Manager: a local AI model, a render or a video encode
        // loads the Compute or Video engines and leaves 3D at rest.
        internal static int BusiestGraphicsEngine(IEnumerable<GpuEngineReading> rows,string luid) {
            return GraphicsKinds.Max(kind=>BusiestEngine(rows,luid,kind));
        }
        internal const string EngineUtilization=@"\GPU Engine(*)\Utilization Percentage";
        const string SharedUsage=@"\GPU Adapter Memory(*)\Shared Usage";
        const string DedicatedUsage=@"\GPU Adapter Memory(*)\Dedicated Usage";
        // "Video": every video engine (decode, encode, processing, and the codec engine that does both on recent AMD GPUs).
        static readonly string[] GraphicsKinds={"3D","Compute","Video"}, NpuKinds={"Neural","Compute"};
        static readonly string[] CodecKinds={"VideoCodec","Video Codec","Video_Codec"};
        internal static int VideoEngine(IEnumerable<GpuEngineReading> rows,string luid,string kind) {
            return Math.Max(BusiestEngine(rows,luid,kind),CodecKinds.Max(codec=>BusiestEngine(rows,luid,codec)));
        }
        internal static void AddCounters(PdhQuery perf) {
            perf.Add(EngineUtilization);perf.Add(SharedUsage);perf.Add(DedicatedUsage);
        }
        // All adapters from the collection's PDH sample (instances follow processes as they come and go).
        internal static WindowsGpuSample[] Read(PdhQuery perf,string igpu,string dgpu,string npu) {
            string[] luids={igpu,dgpu,npu};var result=new[]{new WindowsGpuSample(),new WindowsGpuSample(),new WindowsGpuSample()};
            var engines=perf.Instances(EngineUtilization);
            if(engines!=null) {
                var rows=new List<GpuEngineReading>(engines.Count);
                foreach(var engine in engines) rows.Add(new GpuEngineReading {Name=engine.Key,Utilization=engine.Value});
                for(int i=0;i<3;i++) {result[i].Utilization=i==2?BusiestNpuEngine(rows,luids[i]):BusiestGraphicsEngine(rows,luids[i]);result[i].Decode=VideoEngine(rows,luids[i],"VideoDecode");result[i].Encode=VideoEngine(rows,luids[i],"VideoEncode");}
                // Copy engines are left out: every desktop app (and dwm) uses them at a trickle.
                TopProcess(rows,luids[0],GraphicsKinds,out result[0].TopPid,out result[0].TopPct);
                TopProcess(rows,luids[1],GraphicsKinds,out result[1].TopPid,out result[1].TopPct);
                TopProcess(rows,luids[2],NpuKinds,out result[2].TopPid,out result[2].TopPct);
            }
            var shared=perf.Instances(SharedUsage);var dedicated=perf.Instances(DedicatedUsage);
            for(int i=0;i<3;i++) {
                if(string.IsNullOrEmpty(luids[i]))continue;
                if(shared!=null) foreach(var row in shared) if(row.Key.Contains(luids[i],StringComparison.OrdinalIgnoreCase)) result[i].SharedBytes=(long)Math.Max(0,row.Value);
                if(dedicated!=null) foreach(var row in dedicated) if(row.Key.Contains(luids[i],StringComparison.OrdinalIgnoreCase)) result[i].DedicatedBytes=(long)Math.Max(0,row.Value);
            }
            return result;
        }
    }

    // One DirectX adapter as Windows registers it (SOFTWARE\Microsoft\DirectX).
    internal sealed class GpuAdapterInfo
    {
        internal string Name = "", Luid = "", Kind = "";
        internal long LuidValue { get; init; }
        internal long DedicatedBytes { get; init; }
        internal long SharedBytes { get; init; }
    }

    internal static class GpuClassifier
    {
        // Integrated GPUs only reserve a small carve-out (128 MiB on an Intel Arc iGPU); every
        // discrete board has at least 1 GiB of its own memory.
        internal const long DiscreteVramThreshold = 1L << 30;

        // "dgpu", "igpu", or "" for software and remote adapters.
        internal static string ClassifyGpu(string description, long dedicatedVideoMemory)
        {
            if (string.IsNullOrWhiteSpace(description)) return "";
            string n = description.ToLowerInvariant();
            if (n.Contains("microsoft basic") || n.Contains("remote display") || n.Contains("indirect display") ||
                n.Contains("virtual display") || n.Contains("hyper-v")) return "";
            if (n.Contains("nvidia")) return "dgpu";
            // AMD APUs can reserve a large UMA carve-out in firmware: their name decides first.
            if (IsIntegratedAmdName(n) || n.Contains("qualcomm") || n.Contains("adreno")) return "igpu";
            if (dedicatedVideoMemory >= DiscreteVramThreshold) return "dgpu";
            if (dedicatedVideoMemory > 0) return "igpu";
            // Size unknown: fall back to model names.
            if (Regex.IsMatch(n, @"\barc(\(tm\))?\s+(pro\s+)?[ab]\d{2,3}")) return "dgpu";
            if (n.Contains("intel")) return "igpu";
            if (n.Contains("radeon") || n.Contains("amd")) return "dgpu";
            return "";
        }

        // "AMD Radeon(TM) Graphics", "AMD Radeon(TM) 780M Graphics", "Radeon Vega 8 Graphics";
        // discrete boards carry a model number such as "AMD Radeon RX 7800 XT". Ryzen 2000/3000 APUs are named
        // "AMD Radeon(TM) RX Vega 11 Graphics": their core count sets them apart from the discrete "RX Vega M GH Graphics".
        internal static bool IsIntegratedAmdName(string lowerName)
        {
            return (lowerName.Contains("radeon") || lowerName.Contains("amd")) &&
                   lowerName.EndsWith("graphics", StringComparison.Ordinal) && !lowerName.Contains(" pro ") &&
                   (!lowerName.Contains(" rx") || Regex.IsMatch(lowerName, @"\bvega \d{1,2} graphics$"));
        }

        // The discrete adapter with the most memory, and the first integrated adapter.
        internal static void Select(IEnumerable<GpuAdapterInfo> adapters, out GpuAdapterInfo? igpu, out GpuAdapterInfo? dgpu)
        {
            igpu = null; dgpu = null;
            foreach (var adapter in adapters)
            {
                adapter.Kind = ClassifyGpu(adapter.Name, adapter.DedicatedBytes);
                if (adapter.Kind == "dgpu" && (dgpu == null || adapter.DedicatedBytes > dgpu.DedicatedBytes)) dgpu = adapter;
                else if (adapter.Kind == "igpu" && igpu == null) igpu = adapter;
            }
        }

        // "0x00000000_0x000152a4", as in the GPU counter instances; 0 when malformed.
        internal static long ParseLuid(string text)
        {
            string[] parts = (text ?? "").Split('_');
            return parts.Length == 2 && parts[0].StartsWith("0x", StringComparison.OrdinalIgnoreCase) && parts[1].StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
                uint.TryParse(parts[0].AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint high) &&
                uint.TryParse(parts[1].AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint low)
                ? (long)(((ulong)high << 32) | low) : 0;
        }

        internal static string FormatLuid(long luid)
        {
            return string.Format(CultureInfo.InvariantCulture, "0x{0:x8}_0x{1:x8}", (uint)((luid >> 32) & 0xFFFFFFFF), (uint)(luid & 0xFFFFFFFF));
        }
    }

    // Driver-reported adapter sensors through the WDDM 2.4+ kernel thunks, the same source as
    // Task Manager: no vendor tool, no administrator rights. Zero means "not reported".
    internal sealed class WddmGpuSample
    {
        internal double? TemperatureC, MemoryClockMhz, PowerPercent;
        internal int? FanRpm;

        internal static WddmGpuSample? Parse(ulong memoryFrequencyHz, uint fanRpm, uint powerTenthsPercent, uint temperatureDeciC, uint maxFanRpm)
        {
            var sample = new WddmGpuSample();
            if (temperatureDeciC > 0 && temperatureDeciC < 1500) sample.TemperatureC = Math.Round(temperatureDeciC / 10.0, 1);
            if (memoryFrequencyHz > 0 && memoryFrequencyHz < 100000000000UL) sample.MemoryClockMhz = Math.Round(memoryFrequencyHz / 1000000.0);
            if (powerTenthsPercent > 0 && powerTenthsPercent <= 10000) sample.PowerPercent = powerTenthsPercent / 10.0;
            // A stopped fan reads 0 RPM: only trusted when the driver declares a fan.
            if (maxFanRpm > 0 && fanRpm <= 50000) sample.FanRpm = (int)fanRpm;
            return sample.TemperatureC.HasValue || sample.MemoryClockMhz.HasValue || sample.PowerPercent.HasValue || sample.FanRpm.HasValue ? sample : null;
        }
    }

    internal static partial class WddmGpuSensors
    {
        const int KMTQAITYPE_ADAPTERPERFDATA = 62;
        const int KMTQAITYPE_ADAPTERPERFDATA_CAPS = 63;

        [StructLayout(LayoutKind.Sequential)]
        struct D3DKMT_OPENADAPTERFROMLUID { public uint LowPart; public int HighPart; public uint hAdapter; }
        [StructLayout(LayoutKind.Sequential)]
        struct D3DKMT_QUERYADAPTERINFO { public uint hAdapter; public int Type; public IntPtr pPrivateDriverData; public uint PrivateDriverDataSize; }
        [StructLayout(LayoutKind.Sequential)]
        struct D3DKMT_CLOSEADAPTER { public uint hAdapter; }
        // D3DKMT_ADAPTER_PERFDATA (64 bytes on x64).
        [StructLayout(LayoutKind.Sequential)]
        struct ADAPTER_PERFDATA
        {
            public uint PhysicalAdapterIndex;
            public ulong MemoryFrequency, MaxMemoryFrequency, MaxMemoryFrequencyOC, MemoryBandwidth, PCIEBandwidth;
            public uint FanRPM, Power, Temperature;
            public byte PowerStateOverride;
        }
        // D3DKMT_ADAPTER_PERFDATACAPS (40 bytes on x64).
        [StructLayout(LayoutKind.Sequential)]
        struct ADAPTER_PERFDATACAPS
        {
            public uint PhysicalAdapterIndex;
            public ulong MaxMemoryBandwidth, MaxPCIEBandwidth;
            public uint MaxFanRPM, TemperatureMax, TemperatureWarning;
        }

        [LibraryImport("gdi32.dll")] private static partial int D3DKMTOpenAdapterFromLuid(ref D3DKMT_OPENADAPTERFROMLUID args);
        [LibraryImport("gdi32.dll")] private static partial int D3DKMTQueryAdapterInfo(in D3DKMT_QUERYADAPTERINFO args);
        [LibraryImport("gdi32.dll")] private static partial int D3DKMTCloseAdapter(in D3DKMT_CLOSEADAPTER args);

        internal static unsafe int PerfDataSize { get { return sizeof(ADAPTER_PERFDATA); } }
        internal static unsafe int PerfCapsSize { get { return sizeof(ADAPTER_PERFDATACAPS); } }
        internal static unsafe int QueryInfoSize { get { return sizeof(D3DKMT_QUERYADAPTERINFO); } }

        static volatile bool unsupported;

        // True when the LUID belongs to an adapter present in this boot (stale DirectX registry
        // entries keep old LUIDs); null when the thunks are missing.
        internal static bool? AdapterExists(long luid)
        {
            uint handle;
            int status = Open(luid, out handle);
            if (status == int.MinValue) return null;
            if (status != 0) return false;
            Close(handle);
            return true;
        }

        internal static WddmGpuSample? Read(long luid)
        {
            uint handle;
            if (luid == 0 || Open(luid, out handle) != 0) return null;
            try
            {
                var data = new ADAPTER_PERFDATA();
                var caps = new ADAPTER_PERFDATACAPS();
                if (!Query(handle, KMTQAITYPE_ADAPTERPERFDATA, ref data)) return null;
                Query(handle, KMTQAITYPE_ADAPTERPERFDATA_CAPS, ref caps);
                return WddmGpuSample.Parse(data.MemoryFrequency, data.FanRPM, data.Power, data.Temperature, caps.MaxFanRPM);
            }
            finally { Close(handle); }
        }

        // int.MinValue when gdi32 lacks the thunks (very old Windows).
        static int Open(long luid, out uint handle)
        {
            handle = 0;
            if (unsupported) return int.MinValue;
            try
            {
                var open = new D3DKMT_OPENADAPTERFROMLUID { LowPart = (uint)(luid & 0xFFFFFFFF), HighPart = (int)(luid >> 32) };
                int status = D3DKMTOpenAdapterFromLuid(ref open);
                handle = open.hAdapter;
                return status;
            }
            catch (Exception) { unsupported = true; return int.MinValue; }
        }

        static void Close(uint handle)
        {
            try { var close = new D3DKMT_CLOSEADAPTER { hAdapter = handle }; D3DKMTCloseAdapter(close); } catch { }
        }

        // The driver fills a copy on the stack; the caller's value changes only on success.
        static unsafe bool Query<T>(uint adapter, int type, ref T value) where T : unmanaged
        {
            T buffer = value;
            var query = new D3DKMT_QUERYADAPTERINFO { hAdapter = adapter, Type = type, pPrivateDriverData = (IntPtr)(&buffer), PrivateDriverDataSize = (uint)sizeof(T) };
            if (D3DKMTQueryAdapterInfo(query) != 0) return false;
            value = buffer;
            return true;
        }
    }

    // Current device power state from Plug and Play. A discrete GPU in D3 is runtime-suspended:
    // polling it can wake it up and drain the battery.
    internal static partial class DevicePower
    {
        [StructLayout(LayoutKind.Sequential)]
        struct DEVPROPKEY { public Guid fmtid; public uint pid; }
        [LibraryImport("cfgmgr32.dll", StringMarshalling = StringMarshalling.Utf16)]
        private static partial int CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);
        [LibraryImport("cfgmgr32.dll")]
        private static unsafe partial int CM_Get_DevNode_PropertyW(uint devInst, in DEVPROPKEY key, out uint type, byte* buffer, ref uint size, uint flags);

        // 0 = unknown, 1 = D0 (on) ... 4 = D3 (off).
        internal static unsafe int State(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId)) return 0;
            try
            {
                uint devInst;
                if (CM_Locate_DevNodeW(out devInst, instanceId, 0) != 0) return 0;
                // DEVPKEY_Device_PowerData -> CM_POWER_DATA.PD_MostRecentPowerState
                var key = new DEVPROPKEY { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 32 };
                Span<byte> buffer = stackalloc byte[64];
                uint size = (uint)buffer.Length, type;
                fixed (byte* data = buffer)
                {
                    if (CM_Get_DevNode_PropertyW(devInst, key, out type, data, ref size, 0) != 0 || size < 8) return 0;
                }
                int state = BitConverter.ToInt32(buffer.Slice(4));
                return state >= 1 && state <= 4 ? state : 0;
            }
            catch (Exception) { return 0; }
        }

        internal static bool IsSuspended(string instanceId) { return State(instanceId) >= 2; }

        [LibraryImport("cfgmgr32.dll")]
        private static partial int CM_Get_DevNode_Status(out uint status, out uint problem, uint devInst, uint flags);
        const uint DN_STARTED = 0x8;
        static readonly Guid DeviceDriverProperties = new Guid("a8b865dd-2e3d-4094-ad97-e593a70c75d6");
        static readonly Guid DeviceDates = new Guid("83da6326-97a6-4088-9453-a1923f573b29");

        // Identity of the driver now running the device: driver version (DEVPKEY_Device_DriverVersion),
        // install date and last start (DEVPKEY_Device_InstallDate, LastArrivalDate), so it changes when a
        // driver is installed, updated or the device restarts. "" while the device is not started
        // (driver being replaced, disabled, problem code); null when unknown (no device id, lookup failed).
        internal static unsafe string? DriverInstance(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId)) return null;
            try
            {
                uint devInst, status, problem;
                if (CM_Locate_DevNodeW(out devInst, instanceId, 0) != 0) return "";
                if (CM_Get_DevNode_Status(out status, out problem, devInst, 0) != 0) return null;
                if ((status & DN_STARTED) == 0 || problem != 0) return "";
                return Property(devInst, DeviceDriverProperties, 3) + "|" + Property(devInst, DeviceDates, 100) + "|" + Property(devInst, DeviceDates, 102);
            }
            catch (Exception) { return null; }
        }

        static unsafe string Property(uint devInst, Guid fmtid, uint pid)
        {
            var key = new DEVPROPKEY { fmtid = fmtid, pid = pid };
            Span<byte> buffer = stackalloc byte[256];
            uint size = (uint)buffer.Length, type;
            fixed (byte* data = buffer)
            {
                if (CM_Get_DevNode_PropertyW(devInst, key, out type, data, ref size, 0) != 0) return "";
            }
            return Convert.ToHexString(buffer.Slice(0, (int)Math.Min(size, (uint)buffer.Length)));
        }
    }
}
