using System;
using System.Globalization;
using System.IO;
using System.Linq;
using DesktopHtmlHost;

namespace NexusWpp.Tests;

// Sensor, telemetry and alert rules of the host (telemetry sources compiled here), plus live readings on this PC.
public sealed class FeatureRegressionTests
{
    static readonly string[] NpuKinds={"Neural","Compute"}, NeuralKind={"Neural"}, GraphicsKinds={"3D","Compute","VideoDecode","VideoEncode"};

    static TelemetryCollector.NpuCandidate Device(string name,string classGuid="")=>new(){Name=name,ClassGuid=classGuid};

    // An NPU is found by its Windows device class, whatever its maker calls it; names only serve older drivers.
    [Theory]
    [InlineData("Intel(R) AI Boost")]
    [InlineData("NPU Compute Accelerator Device")]
    [InlineData("Snapdragon(R) X Elite - X1E80100 - Qualcomm(R) Hexagon(TM) NPU")]
    [InlineData("A maker's next chip")]
    public void NpuIsFoundByItsDeviceClass(string name)
    {
        var devices=new[]{Device("USB Input Device","{745a17a0-74d3-11d0-b6fe-00a0c90f57da}"),Device(name,TelemetryCollector.ComputeAcceleratorClass.ToUpperInvariant())};
        Assert.Equal(name,TelemetryCollector.ChooseNpu(devices)?.Name);
    }

    [Fact]
    public void NpuFallsBackToNamesAndIgnoresOtherDevices()
    {
        Assert.Equal("Intel(R) AI Boost",TelemetryCollector.ChooseNpu([Device("USB Input Device"),Device("Intel(R) AI Boost")])?.Name);
        Assert.Equal("X NPU",TelemetryCollector.ChooseNpu([Device("Other accelerator",TelemetryCollector.ComputeAcceleratorClass),Device("X NPU",TelemetryCollector.ComputeAcceleratorClass)])?.Name);
        Assert.Null(TelemetryCollector.ChooseNpu([Device("USB Input Device"),Device("",TelemetryCollector.ComputeAcceleratorClass),Device("HID-compliant input")]));
        // The real queries run on this PC (syntax and fields); what they return depends on its hardware.
        Assert.NotNull(TelemetryCollector.QueryNpuCandidates("Win32_PnPSignedDriver","DeviceName"));
        Assert.NotNull(TelemetryCollector.QueryNpuCandidates("Win32_PnPEntity","Name"));
    }

    [Fact]
    public void NvidiaSamplesGpuEnginesAndProcessAverages()
    {
        var sample=NvidiaSample.Create(53,64,1785,null,3.87,16376,900);
        Assert.True(sample!=null && sample.PowerWatts==3.87 && sample.MemoryClock==null && sample.Utilization==53,"unsupported field preserves other NVIDIA readings");
        Assert.True(NvidiaSample.Create(null,null,null,null,null,null,null)==null,"fully unavailable NVIDIA sample");
        sample=NvidiaSample.Create(101,-2,1200,500,double.NaN,8192,9000);
        Assert.True(sample!=null && sample.Utilization==null && sample.Temperature==null && sample.PowerWatts==null && sample.UsedMiB==null,"non-finite, invalid ranges and inconsistent VRAM rejected");
        var nv=new NvidiaTelemetry();nv.Accept(NvidiaSample.Create(0,31,210,405,3.8,16384,256),0);
        Assert.True(nv.Current!=null && nv.Status=="fresh","successful sensor sample cached");
        nv.Accept(null,10);Assert.True(nv.Current==null && nv.Status=="stale","failed read invalidates all previous live values immediately");
        nv.Accept(NvidiaSample.Create(1,32,null,null,4.1,null,null),20);
        Assert.True(nv.Current!=null && nv.Current.PowerWatts==4.1 && nv.Current.CoreClock==null,"recovery never revives old unsupported fields");
        var engines=new[]{new GpuEngineReading{Name="pid_1_luid_A_phys_0_eng_0_engtype_3D",Utilization=30},new GpuEngineReading{Name="pid_2_luid_A_phys_0_eng_0_engtype_3D",Utilization=40},new GpuEngineReading{Name="pid_1_luid_A_phys_0_eng_1_engtype_3D",Utilization=50},new GpuEngineReading{Name="pid_1_luid_B_phys_0_eng_0_engtype_3D",Utilization=99}};
        Assert.True(WindowsGpuTelemetry.BusiestEngine(engines,"luid_A","3D")==70,"GPU processes aggregate within each engine, separate engines and adapters stay distinct");
        Assert.True(WindowsGpuTelemetry.BusiestEngine(engines,"","3D")==-1,"missing adapter is unavailable instead of idle");
        var npuEngines=new[]{
            new GpuEngineReading{Name="pid_1_luid_NPU_phys_0_eng_0_engtype_Neural",Utilization=30},
            new GpuEngineReading{Name="pid_2_luid_NPU_phys_0_eng_0_engtype_Neural",Utilization=40},
            new GpuEngineReading{Name="pid_1_luid_NPU_phys_0_eng_1_engtype_Neural",Utilization=50},
            new GpuEngineReading{Name="pid_1_luid_NPU_phys_0_eng_2_engtype_Compute",Utilization=65},
            new GpuEngineReading{Name="pid_1_luid_OTHER_phys_0_eng_0_engtype_Neural",Utilization=99}
        };
        Assert.True(WindowsGpuTelemetry.BusiestNpuEngine(npuEngines,"luid_NPU")==70,"Neural processes aggregate per engine without adding distinct engines or adapters");
        var computeOnly=new[]{new GpuEngineReading{Name="pid_1_luid_NPU_phys_0_eng_0_engtype_Compute",Utilization=42}};
        Assert.True(WindowsGpuTelemetry.BusiestNpuEngine(computeOnly,"luid_NPU")==42,"Compute-only NPU drivers remain supported");
        var idleNpu=new[]{new GpuEngineReading{Name="pid_1_luid_NPU_phys_0_eng_0_engtype_nEuRaL",Utilization=0}};
        Assert.True(WindowsGpuTelemetry.BusiestNpuEngine(idleNpu,"luid_NPU")==0,"measured idle Neural engine is zero");
        idleNpu[0].Utilization=18;
        Assert.True(WindowsGpuTelemetry.BusiestNpuEngine(idleNpu,"luid_NPU")==18,"Neural engine names are case insensitive");
        Assert.True(WindowsGpuTelemetry.BusiestNpuEngine(npuEngines,"")==-1,"missing NPU adapter remains unavailable");

        // Busiest NPU client process.
        var npuClients=new[]{
            new GpuEngineReading{Name="pid_10_luid_0x0_0xNPU_phys_0_eng_0_engtype_Neural",Utilization=20},
            new GpuEngineReading{Name="pid_10_luid_0x0_0xNPU_phys_0_eng_0_engtype_Neural",Utilization=15},
            new GpuEngineReading{Name="pid_22_luid_0x0_0xNPU_phys_0_eng_1_engtype_Compute",Utilization=30},
            new GpuEngineReading{Name="pid_33_luid_0x0_0xGPU_phys_0_eng_0_engtype_3D",Utilization=90}};
        int topPid,topPct;
        WindowsGpuTelemetry.TopProcess(npuClients,"luid_0x0_0xNPU",NpuKinds,out topPid,out topPct);
        Assert.True(topPid==10 && topPct==35,"top NPU process sums one process's instances on an engine and ignores other adapters");
        WindowsGpuTelemetry.TopProcess(new[]{new GpuEngineReading{Name="pid_10_luid_0x0_0xNPU_phys_0_eng_0_engtype_Neural",Utilization=0}},"luid_0x0_0xNPU",NeuralKind,out topPid,out topPct);
        Assert.True(topPid==-1 && topPct==0,"idle NPU has no top process");
        WindowsGpuTelemetry.TopProcess(npuClients,"",NeuralKind,out topPid,out _);
        Assert.True(topPid==-1,"no NPU adapter, no top process");
        var gpuClients=new[]{
            new GpuEngineReading{Name="pid_40_luid_0x0_0xGPU_phys_0_eng_0_engtype_3D",Utilization=12},
            new GpuEngineReading{Name="pid_41_luid_0x0_0xGPU_phys_0_eng_0_engtype_3D",Utilization=1},
            new GpuEngineReading{Name="pid_42_luid_0x0_0xGPU_phys_0_eng_0_engtype_3D",Utilization=0},
            new GpuEngineReading{Name="pid_43_luid_0x0_0xGPU_phys_0_eng_3_engtype_Copy",Utilization=5},
            new GpuEngineReading{Name="pid_44_luid_0x0_0xIGPU_phys_0_eng_0_engtype_3D",Utilization=30}};
        WindowsGpuTelemetry.TopProcess(gpuClients,"luid_0x0_0xGPU",GraphicsKinds,out topPid,out topPct);
        Assert.True(topPid==40 && topPct==12,"top GPU process ignores copy engines and other adapters");
        var averages=new System.Collections.Generic.Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
        var ramSample=new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string,double>>{new("chrome:1",600L<<20),new("chrome:2",600L<<20),new("game:3",1000L<<20),new("Memory Compression:4",4000L<<20)};
        double observed=0;
        var first=ProcessRanking.UpdateAverages(averages,ramSample,4,ref observed);
        Assert.True(first!=null && first.Name=="chrome" && first.RamMb==1200,"an application's processes count together, the compressed store left out");
        ramSample.RemoveAt(0);ramSample.RemoveAt(0);
        observed=600;
        ProcessRanking.UpdateAverages(averages,ramSample,4,ref observed);
        Assert.True(averages["chrome"]<1200 && averages["chrome"]>1150,"an application that closes fades out over about 10 minutes");
        Assert.Equal(98,WindowsGpuTelemetry.BusiestGraphicsEngine([new GpuEngineReading{Name="pid_1_luid_A_phys_0_eng_0_engtype_3D",Utilization=2},new GpuEngineReading{Name="pid_9_luid_A_phys_0_eng_4_engtype_Compute",Utilization=98},new GpuEngineReading{Name="pid_9_luid_A_phys_0_eng_5_engtype_Copy",Utilization=100}],"luid_A"));
        Assert.Equal(77,WindowsGpuTelemetry.BusiestGraphicsEngine([new GpuEngineReading{Name="pid_1_luid_A_phys_0_eng_3_engtype_Video Codec 0",Utilization=77}],"luid_A"));
        Assert.Equal(77,WindowsGpuTelemetry.VideoEngine([new GpuEngineReading{Name="pid_1_luid_A_phys_0_eng_3_engtype_Video Codec 0",Utilization=77}],"luid_A","VideoEncode"));
        Assert.Equal(-1,WindowsGpuTelemetry.BusiestGraphicsEngine(engines,""));
        // Ten small clients (browsers, WebView2, dwm) add up; each one rounded first gave 0 %, or 10 % at 0.6 % each.
        var small=Enumerable.Range(1,10).Select(p=>new GpuEngineReading{Name="pid_"+p+"_luid_A_phys_0_eng_0_engtype_3D",Utilization=0.49}).ToList();
        Assert.Equal(5,WindowsGpuTelemetry.BusiestGraphicsEngine(small,"luid_A"));
        WindowsGpuTelemetry.TopProcess(small,"luid_A",GraphicsKinds,out topPid,out topPct);
        Assert.True(topPid==-1 && topPct==0,"no top GPU process under 1 %");
        small.Add(new GpuEngineReading{Name="pid_50_luid_A_phys_0_eng_1_engtype_3D",Utilization=2.1});
        small.Add(new GpuEngineReading{Name="pid_51_luid_A_phys_0_eng_1_engtype_3D",Utilization=2.4});
        WindowsGpuTelemetry.TopProcess(small,"luid_A",GraphicsKinds,out topPid,out topPct);
        Assert.True(topPid==51 && topPct==2,"top GPU process is ranked before rounding");
    }

    static System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string,double>> Memory(params (string Name,long Mb)[] rows)=>
        [..System.Linq.Enumerable.Select(rows,row=>new System.Collections.Generic.KeyValuePair<string,double>(row.Name,row.Mb<<20))];

    // "Top over 10 min": a program alive for a few seconds is not ten minutes of memory, and a pause ages the entries.
    [Fact]
    public void MemoryAverageIgnoresShortLivedProgramsAndAgesOverAPause()
    {
        var averages=new System.Collections.Generic.Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
        double observed=0;
        for(int i=0;i<200;i++) Assert.Equal("chrome",ProcessRanking.UpdateAverages(averages,Memory(("chrome:1",2048)),4,ref observed)!.Name);
        for(int i=0;i<2;i++) Assert.Equal("chrome",ProcessRanking.UpdateAverages(averages,Memory(("chrome:1",2048),("setup:2",6144)),4,ref observed)!.Name);
        Assert.InRange(averages["setup"],40,120);
        for(int i=0;i<300;i++) ProcessRanking.UpdateAverages(averages,Memory(("chrome:1",2048),("game:3",8192)),4,ref observed);
        Assert.Equal("game",ProcessRanking.UpdateAverages(averages,Memory(("chrome:1",2048),("game:3",8192)),4,ref observed)!.Name);
        var back=ProcessRanking.UpdateAverages(averages,Memory(("chrome:1",2048)),3*3600,ref observed);
        Assert.True(back!.Name=="chrome" && back.RamMb==2048,"an application closed during a three-hour pause is forgotten");
        // An installer still there on the first sample after a one-hour pause does not stay for ten minutes.
        ProcessRanking.UpdateAverages(averages,Memory(("chrome:1",2048),("setup:2",6144)),3600,ref observed);
        for(int i=0;i<15;i++) back=ProcessRanking.UpdateAverages(averages,Memory(("chrome:1",2048)),4,ref observed);
        Assert.Equal("chrome",back!.Name);
        // Just after the start, the average covers the time seen so far.
        averages.Clear();observed=0;
        ProcessRanking.UpdateAverages(averages,Memory(("a:1",1000)),4,ref observed);
        ProcessRanking.UpdateAverages(averages,Memory(("a:1",1000),("b:2",1000)),4,ref observed);
        Assert.True(Math.Round(averages["a"])==1000 && Math.Round(averages["b"])==500,"a plain average until ten minutes have passed");
    }

    [Fact]
    public void BusiestProcessIsRankedBeforeRounding()
    {
        var cpu=new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string,double>>{new("idleapp:1",0.1),new("worker:2",9)};
        ProcessRanking.Rank(cpu,Memory(("idleapp:1",1),("worker:2",1)),28,out var top,out _,null);
        Assert.True(top[0].Name=="worker" && top[0].CpuPercent==0,"both round to 0 %, the one really using the processor is named");
    }

    // The NPU adapter: Windows' compute-only type decides, so the iGPU is never taken for it at sign-in.
    [Fact]
    public void NpuAdapterIsChosenByItsType()
    {
        const string gpu="0x00000000_0x0000aaaa", npu="0x00000000_0x0000bbbb";
        string[] engines=["pid_1_luid_"+gpu+"_phys_0_eng_1_engtype_Compute","pid_1_luid_"+npu+"_phys_0_eng_0_engtype_Compute"];
        Assert.Equal(0xbbbbL,GpuClassifier.ParseLuid(npu));
        Assert.Equal(unchecked((long)0x8000000100000002),GpuClassifier.ParseLuid("0x80000001_0x00000002"));
        Assert.Equal(GpuClassifier.FormatLuid(0x152a4),GpuClassifier.FormatLuid(GpuClassifier.ParseLuid(GpuClassifier.FormatLuid(0x152a4))));
        Assert.Equal(0,GpuClassifier.ParseLuid("nothing"));
        long Types(long luid)=>luid==0xbbbb?1L<<11:0x232B;
        Assert.Equal(npu,TelemetryCollector.ChooseNpuLuid(engines,[],Types));
        Assert.Equal(npu,TelemetryCollector.ChooseNpuLuid(engines,[gpu],Types));
        Assert.Equal("",TelemetryCollector.ChooseNpuLuid([engines[0]],[],Types));
        Assert.Equal("",TelemetryCollector.ChooseNpuLuid(engines,[],_=>-1)); // type unknown and no GPU known yet: wait
        Assert.Equal(npu,TelemetryCollector.ChooseNpuLuid(engines,[gpu],_=>-1));
        Assert.Equal("",TelemetryCollector.ChooseNpuLuid(["pid_1_luid_"+npu+"_phys_0_eng_0_engtype_3D"],[gpu],Types));
    }

    // One hardware query that fails costs only its own readings and is asked again.
    [Fact]
    public void FailedInventoryQueryIsKeptForLater()
    {
        int board=0,cpu=0;bool ready=false;
        var pending=new System.Collections.Generic.List<(string Name,Action Read)>{("board",()=>{board++;if(!ready)throw new System.Management.ManagementException("not ready");}),("cpu",()=>cpu++)};
        TelemetryCollector.RunInventory(pending);
        Assert.True(cpu==1 && pending.Count==1 && pending[0].Name=="board");
        ready=true;TelemetryCollector.RunInventory(pending);
        Assert.True(board==2 && cpu==1 && pending.Count==0);
    }

    // Hyper-V external switch, virtual machine, IPv6-only network: connected, with the right identity.
    [Fact]
    public void NetworkIdentityBehindVirtualAdapters()
    {
        static NetworkTelemetry.Candidate Card(string id,bool physical,string? v4,string? v6=null,string? gateway=null,bool hasGateway=false,long mbps=1000)=>
            new(id,id,false,physical,v4,v6,gateway,hasGateway||gateway!=null,mbps);
        NetworkTelemetry.Candidate physicalBare=Card("card",true,null,mbps:2500),external=Card("vEthernet",false,"192.168.1.5",gateway:"192.168.1.1"),wsl=Card("wsl",false,"172.20.0.1");
        Assert.Equal(physicalBare,NetworkTelemetry.ChooseIdentity([wsl,physicalBare,external],out var addressed));
        Assert.Equal(external,addressed);
        Assert.Equal(external,NetworkTelemetry.ChooseIdentity([external],out addressed));
        Assert.Equal(external,addressed);
        var normal=Card("ethernet",true,"192.168.1.9",gateway:"192.168.1.1");var second=Card("lab",true,"10.0.0.2");
        Assert.Equal(normal,NetworkTelemetry.ChooseIdentity([second,external,normal],out addressed));
        Assert.Equal(normal,addressed);
        Assert.Equal(physicalBare,NetworkTelemetry.ChooseIdentity([second,physicalBare,external],out addressed));
        Assert.Equal(external,addressed);
        Assert.Equal(second,NetworkTelemetry.ChooseIdentity([wsl,second],out _));
        // The same through the interface table, as the host builds the list: .NET leaves the enslaved Wi-Fi card out.
        static InterfaceTable.Row Hardware(string id,int type,bool connected)=>new(id,id,id,type,true,connected,connected,2402,0,0);
        var listed=new System.Collections.Generic.List<NetworkTelemetry.Candidate>{external,wsl};
        NetworkTelemetry.AddUplinks(listed,[Hardware("wifi card",71,true),Hardware("unplugged",6,false),Hardware("Bluetooth Device",6,true),new("filter","x","Hyper-V Virtual Switch Extension Adapter",6,false,true,true,10000,0,0)]);
        var uplink=NetworkTelemetry.ChooseIdentity(listed,out addressed);
        Assert.True(listed.Count==3 && uplink!.Id=="wifi card" && uplink.WiFi && uplink.LinkMbps==2402 && addressed==external);
        var ipv6=Card("ipv6",true,null,"2001:db8::5",hasGateway:true);
        Assert.Equal(ipv6,NetworkTelemetry.ChooseIdentity([ipv6],out _));
        Assert.Null(NetworkTelemetry.ChooseIdentity([physicalBare,wsl],out addressed));
        Assert.Null(addressed);
    }

    [Fact]
    public void BatteryPowerFlow()
    {
        // Battery power flow (CallNtPowerInformation SystemBatteryState).
        Assert.True(System.Runtime.InteropServices.Marshal.SizeOf<BatteryState.SYSTEM_BATTERY_STATE>()==32,"SYSTEM_BATTERY_STATE is 32 bytes");
        var battery=BatteryState.FromRaw(new BatteryState.SYSTEM_BATTERY_STATE{BatteryPresent=1,Rate=unchecked((uint)-12400),EstimatedTime=5400});
        Assert.True(battery.RateMilliwatts==-12400 && battery.EstimatedSeconds==5400,"discharge rate is negative milliwatts with Windows' estimate");
        battery=BatteryState.FromRaw(new BatteryState.SYSTEM_BATTERY_STATE{BatteryPresent=1,Rate=0x80000000,EstimatedTime=0xFFFFFFFF});
        Assert.True(battery.RateMilliwatts==int.MinValue && battery.EstimatedSeconds==-1,"unknown battery rate and time stay unknown");
        BatteryState live;
        Console.WriteLine("INFO battery state readable on this machine: "+BatteryState.TryRead(out live)+(live.RateMilliwatts!=int.MinValue?" rate "+live.RateMilliwatts+" mW":""));
    }

    [Fact]
    public void NativePerformanceCounters()
    {
        // Native performance counters (PDH) replacing WMI formatted-data queries.
        using(var perf=new PdhQuery()) {
            Assert.True(perf.IsOpen,"PDH query opens");
            Assert.True(perf.Add(@"\System\Processes") && perf.Add(@"\Memory\Cache Bytes") && perf.Add(@"\Memory\Page Faults/sec"),"English counter paths resolve on this Windows language");
            Assert.True(!perf.Add(@"\NexusWpp Missing\Nothing"),"missing counter is reported, not fabricated");
            Assert.True(perf.Value(@"\NexusWpp Missing\Nothing")==null,"missing counter has no value");
            Assert.True(perf.Add(@"\Processor(*)\% Processor Time"),"wildcard counter resolves");
            perf.Collect();System.Threading.Thread.Sleep(250);
            // Cost measured in this thread's CPU time, not wall-clock time: under a loaded CPU (other tests, builds)
            // the wait for a core is not PDH's cost, and the wall-clock threshold failed while the sample was cheap.
            long before=ThreadCpu.Microseconds();
            Assert.True(perf.Collect(),"PDH sample succeeds");
            long cpuMs=(ThreadCpu.Microseconds()-before)/1000;
            Assert.True(perf.Value(@"\System\Processes")>10 && perf.Value(@"\Memory\Cache Bytes")>0,"live system values are real");
            Assert.True(perf.Value(@"\Memory\Page Faults/sec")>=0,"rate counter is valid after two samples");
            var cpus=perf.Instances(@"\Processor(*)\% Processor Time");
            Assert.True(cpus!=null && cpus.Count>=2 && cpus.Exists(c=>c.Key=="_Total"),"wildcard returns every instance with names");
            Assert.True(cpuMs<200,"PDH sample stays cheap ("+cpuMs+" ms of CPU)");
        }
    }

    [Fact]
    public void GpuClassification()
    {
        // GPU classification by dedicated memory (DirectX registry), one function for every vendor.
        Assert.True(GpuClassifier.ClassifyGpu("Intel(R) Arc(TM) Graphics",134217728)=="igpu","Intel Arc iGPU (128 MiB carve-out) is integrated");
        Assert.True(GpuClassifier.ClassifyGpu("Intel(R) Arc(TM) A770 Graphics",16L<<30)=="dgpu","Intel Arc A770 with 16 GiB is discrete");
        Assert.True(GpuClassifier.ClassifyGpu("Intel(R) Arc(TM) B580 Graphics",0)=="dgpu","Intel Arc B580 without a size is discrete by model");
        Assert.True(GpuClassifier.ClassifyGpu("Intel(R) UHD Graphics 770",0)=="igpu","Intel UHD without a size is integrated");
        Assert.True(GpuClassifier.ClassifyGpu("NVIDIA GeForce RTX 4070 Laptop GPU",8334082048)=="dgpu","NVIDIA laptop GPU is discrete");
        Assert.True(GpuClassifier.ClassifyGpu("AMD Radeon(TM) Graphics",2L<<30)=="igpu","AMD APU with a 2 GiB UMA carve-out stays integrated");
        Assert.True(GpuClassifier.ClassifyGpu("AMD Radeon(TM) 780M Graphics",512L<<20)=="igpu","Radeon 780M APU is integrated");
        Assert.True(GpuClassifier.ClassifyGpu("AMD Radeon(TM) RX Vega 11 Graphics",2L<<30)=="igpu" && GpuClassifier.ClassifyGpu("AMD Radeon(TM) RX Vega 11 Graphics",0)=="igpu","RX Vega 11 of a Ryzen APU is integrated whatever its carve-out");
        Assert.True(GpuClassifier.ClassifyGpu("Radeon RX Vega M GH Graphics",4L<<30)=="dgpu" && GpuClassifier.ClassifyGpu("Radeon RX Vega 64",8L<<30)=="dgpu","discrete RX Vega boards stay discrete");
        Assert.True(GpuClassifier.ClassifyGpu("AMD Radeon RX 7800 XT",16L<<30)=="dgpu","Radeon RX board is discrete");
        Assert.True(GpuClassifier.ClassifyGpu("Qualcomm(R) Adreno(TM) X1-85 GPU",0)=="igpu","Snapdragon Adreno is integrated");
        Assert.True(GpuClassifier.ClassifyGpu("Microsoft Basic Render Driver",0)=="" && GpuClassifier.ClassifyGpu("",0)=="","software adapters are ignored");
        var adapters=new[]{
            new GpuAdapterInfo{Name="Intel(R) Arc(TM) Graphics",DedicatedBytes=134217728},
            new GpuAdapterInfo{Name="Microsoft Basic Render Driver"},
            new GpuAdapterInfo{Name="Intel(R) Arc(TM) A380 Graphics",DedicatedBytes=6L<<30},
            new GpuAdapterInfo{Name="NVIDIA GeForce RTX 4070 Laptop GPU",DedicatedBytes=8334082048}};
        GpuAdapterInfo? igpu,dgpu;GpuClassifier.Select(adapters,out igpu,out dgpu);
        Assert.True(igpu==adapters[0] && dgpu==adapters[3],"selection keeps the first iGPU and the discrete GPU with the most memory");
        Assert.True(GpuClassifier.FormatLuid(0x152a4)=="0x00000000_0x000152a4","LUID formatted like GPU counter instances");
    }

    [Fact]
    public void WddmSensors()
    {
        // Driver-reported WDDM sensors (D3DKMT): struct layout and value rules.
        Assert.True(WddmGpuSensors.PerfDataSize==64 && WddmGpuSensors.PerfCapsSize==40 && WddmGpuSensors.QueryInfoSize==24,"D3DKMT structures match the x64 layout");
        var wddm=WddmGpuSample.Parse(8001000000UL,0,0,524,0);
        Assert.True(wddm!=null && wddm.TemperatureC==52.4 && wddm.MemoryClockMhz==8001 && wddm.FanRpm==null && wddm.PowerPercent==null,"deci-Celsius and Hz converted, unreported fan and power stay unavailable");
        Assert.True(WddmGpuSample.Parse(0,0,0,0,0)==null,"driver without sensors reports nothing instead of zeros");
        wddm=WddmGpuSample.Parse(0,0,355,0,3200);
        Assert.True(wddm!=null && wddm.FanRpm==0 && wddm.PowerPercent==35.5,"stopped fan is real only when the driver declares a fan");
        using(var dx=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\DirectX")) {
            if(dx!=null) foreach(var key in dx.GetSubKeyNames()) using(var sub=dx.OpenSubKey(key)) {
                if(sub==null)continue;
                object? luid=sub.GetValue("AdapterLuid");if(luid==null||sub.GetValue("Description")==null)continue;
                var read=WddmGpuSensors.Read(Convert.ToInt64(luid,CultureInfo.InvariantCulture));
                Console.WriteLine("INFO D3DKMT {0} [{1}]: {2}",sub.GetValue("Description"),GpuClassifier.ClassifyGpu(Convert.ToString(sub.GetValue("Description"),CultureInfo.InvariantCulture)??"",Convert.ToInt64(sub.GetValue("DedicatedVideoMemory")??0L,CultureInfo.InvariantCulture)),
                    read==null?"no sensor":string.Format(CultureInfo.InvariantCulture,"temp={0} memClock={1} fan={2} power%={3}",read.TemperatureC,read.MemoryClockMhz,read.FanRpm,read.PowerPercent));
                Assert.True(read==null || read.TemperatureC==null || (read.TemperatureC>0 && read.TemperatureC<150),"live D3DKMT reading is plausible or absent");
            }
        }
    }

    [Fact]
    public void NvmlBackOffDriverSwapAndLiveReading()
    {
        // NVML back-off.
        Assert.True(NvidiaTelemetry.NextIntervalMs(0,false)==5000 && NvidiaTelemetry.NextIntervalMs(0,true)==15000,"NVML read every 5 s on mains, 15 s on battery or energy saver");
        Assert.True(NvidiaTelemetry.NextIntervalMs(1,false)==10000 && NvidiaTelemetry.NextIntervalMs(9,false)==60000,"failed NVML reads back off up to 60 s");
        var other=new NvidiaTelemetry();
        Assert.True(!other.IsAvailable("AMD Radeon RX 7800 XT") && other.Read("AMD Radeon RX 7800 XT",false,false)==null && other.Status=="unavailable","NVML is never loaded for another vendor");
        Assert.True(NvidiaTelemetry.Provider=="nvml","the page is told the real sensor provider");
        // GPU gauge as a share of capacity: 70 % busy at 210 MHz out of 2640 MHz is about 7 % (07/11/2026).
        Assert.True(NvidiaSample.CapacityUtilization(99,2700,3150)==99 && NvidiaSample.CapacityUtilization(100,2520,3150)==100,"a saturated card at its sustained clock reads its busy time");
        Assert.True(NvidiaSample.CapacityUtilization(98,1500,3105,true)==98 && NvidiaSample.CapacityUtilization(98,1500,3105)<65,"a laptop card held by its power limit is at full load");
        Assert.True(NvidiaSample.CapacityUtilization(70,210,3150,true)<8,"an idle card is never taken for a limited one");
        Assert.True(Math.Round(NvidiaSample.CapacityUtilization(70,210,2640)!.Value)==7,"an idle GPU at its lowest clock reads a few percent, not 70 %");
        Assert.True(NvidiaSample.CapacityUtilization(100,2640,2640)==100 && NvidiaSample.CapacityUtilization(100,2800,2640)==100,"a GPU at or above its maximum clock reads its busy time, capped at 100 %");
        Assert.True(NvidiaSample.CapacityUtilization(70,null,2640)==null && NvidiaSample.CapacityUtilization(70,210,null)==null && NvidiaSample.CapacityUtilization(70,210,0)==null,"a missing clock falls back to the raw busy time");
        Assert.True(NvidiaSample.Create(70,40,210,405,7,16376,1500,0,2640)!.MaxCoreClock==2640,"the maximum graphics clock is kept with the sample");
        // Driver swapped under an open NVML session (Windows Update, 06/11/2026): drop it, wait for the new one.
        var swap=new NvidiaTelemetry();
        Assert.True(swap.DriverReady(null,0) && swap.DriverReady("v1",0),"NVML reads the driver found at startup at once, and when its identity is unknown");
        swap.Accept(NvidiaSample.Create(10,40,300,405,5,8192,512),1000);
        Assert.True(!swap.DriverReady("v2",2000) && swap.Current==null && swap.Status=="stale","a driver change drops the NVML session and its last values");
        Assert.True(!swap.DriverReady("",3000) && !swap.DriverReady("v3",4000) && !swap.DriverReady("v3",4000+NvidiaTelemetry.DriverSettleMs-1),"a stopped or restarting driver is not read before it has stayed up 30 s");
        Assert.True(swap.DriverReady("v3",4000+NvidiaTelemetry.DriverSettleMs),"the new driver is read once it has stayed up 30 s");
        using(var vc=new System.Management.ManagementObjectSearcher("SELECT Name,PNPDeviceID FROM Win32_VideoController"))
            foreach(System.Management.ManagementObject o in vc.Get()) {
                string vcName=Convert.ToString(o["Name"],CultureInfo.InvariantCulture)??"";
                if(vcName.IndexOf("NVIDIA",StringComparison.OrdinalIgnoreCase)<0)continue;
                string? id=DevicePower.DriverInstance(Convert.ToString(o["PNPDeviceID"],CultureInfo.InvariantCulture)??"");
                Assert.True(!string.IsNullOrEmpty(id) && id==DevicePower.DriverInstance(Convert.ToString(o["PNPDeviceID"],CultureInfo.InvariantCulture)??""),"the running driver of "+vcName+" has a stable identity");
            }
        // Live NVML reading on this PC (an NVIDIA adapter with its driver), or nothing at all.
        using(var dx=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\DirectX")) {
            if(dx!=null) foreach(var key in dx.GetSubKeyNames()) using(var sub=dx.OpenSubKey(key)) {
                if(sub==null)continue;
                string? adapter=Convert.ToString(sub.GetValue("Description"),CultureInfo.InvariantCulture);
                if(string.IsNullOrEmpty(adapter)||adapter.IndexOf("NVIDIA",StringComparison.OrdinalIgnoreCase)<0)continue;
                var nvLive=new NvidiaTelemetry();
                if(!nvLive.IsAvailable(adapter)){Console.WriteLine("INFO NVML absent for "+adapter);continue;}
                var nvRead=nvLive.Read(adapter,false,false);
                Console.WriteLine("INFO NVML {0}: {1}",adapter,nvRead==null?"no reading ("+nvLive.Status+")":string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "util={0} temp={1} core={2} mem={3} power={4} vram={5}/{6} MiB",nvRead.Utilization,nvRead.Temperature,nvRead.CoreClock,nvRead.MemoryClock,nvRead.PowerWatts,nvRead.UsedMiB,nvRead.TotalMiB));
                Assert.True(nvRead!=null && nvLive.Status=="fresh" && nvRead.Temperature>0 && nvRead.TotalMiB>0 && nvRead.UsedMiB<=nvRead.TotalMiB,"live NVML reading of "+adapter);
            }
        }
    }

    // A clock set back (end of daylight saving time, a correction) must not hold the temperature and the ping.
    [Fact]
    public void ThrottlesIgnoreTheSystemClock()
    {
        Assert.True(TelemetryCollector.Elapsed(0, -1, 5000), "a reading never taken is due");
        Assert.False(TelemetryCollector.Elapsed(4999, 0, 5000));
        Assert.True(TelemetryCollector.Elapsed(5000, 0, 5000));
        Assert.DoesNotContain("DateTime.Now", File.ReadAllText(Path.Combine(Repository.Root, "TelemetryCollector.cs")), StringComparison.Ordinal);
    }

    // The form recreated after an Explorer restart makes a new collector: the old one must not stay in memory behind
    // the static network events, nor keep its NVML session open.
    [Fact]
    public void ReplacedCollectorLeavesNothingBehind()
    {
        WeakReference network = DisposedNetworkTelemetry();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(network.IsAlive, "a disposed NetworkTelemetry is no longer held by NetworkChange");
        Assert.Matches(@"network\.Dispose\(\);\s*nvidiaTelemetry\.Close\(\);", File.ReadAllText(Path.Combine(Repository.Root, "TelemetryCollector.cs")));
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static WeakReference DisposedNetworkTelemetry()
    {
        var network = new NetworkTelemetry();
        network.Dispose();
        return new WeakReference(network);
    }

    // Windows can refuse to delete the logon task: "off" was announced all the same.
    [Fact]
    public void PriorityStartupIsOffOnlyOnceItsTaskIsGone()
    {
        bool there = true;
        PriorityStartup.RemoveTask(() => there = false, () => there);
        Assert.False(there);
        PriorityStartup.RemoveTask(() => throw new FileNotFoundException(), () => false); // it was not there
        Assert.Throws<InvalidOperationException>(() => PriorityStartup.RemoveTask(() => { }, () => true));
        Assert.Throws<UnauthorizedAccessException>(() => PriorityStartup.RemoveTask(() => throw new UnauthorizedAccessException(), () => true));
    }

    // A table Windows does not give is not a PC without adapters: the rate is unknown, never zero.
    [Fact]
    public void AnUnreadableInterfaceTableIsNoZeroRate()
    {
        using var network = new NetworkTelemetry();
        network.UpdateFromInterfaceCounters([]);
        System.Threading.Thread.Sleep(150);
        network.UpdateFromInterfaceCounters([]);
        Assert.Equal((0L, 0L), (network.RxKBps, network.TxKBps)); // really none
        network.UpdateFromInterfaceCounters((System.Collections.Generic.List<InterfaceTable.Row>?)null);
        Assert.Equal((-1L, -1L), (network.RxKBps, network.TxKBps));
        network.UpdateFromInterfaceCounters([]); // the next reading has nothing to be compared with
        Assert.Equal((-1L, -1L), (network.RxKBps, network.TxKBps));
    }

    // One card has its counter, the other does not (behind a virtual switch, or just plugged in): the traffic of the second
    // was missing from the total. The interface table is then read instead.
    [Fact]
    public void ARateMissingOneCardIsNotATotal()
    {
        var rows = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, double>> { new("wifi card", 2048), new("Other", 4096) };
        Assert.True(NetworkTelemetry.SumKBps(["Wifi card"], rows, out long kilobytes));
        Assert.Equal(2, kilobytes);
        Assert.False(NetworkTelemetry.SumKBps(["Wifi card", "Ethernet card"], rows, out _));
        Assert.False(NetworkTelemetry.SumKBps(["Ethernet card"], rows, out _));
        Assert.True(NetworkTelemetry.SumKBps([], rows, out kilobytes)); // no adapter: really no traffic
        Assert.Equal(0, kilobytes);
    }

    // Same rule for the interface table: a card just back, or without a row, makes the total unknown.
    [Fact]
    public void AnInterfaceTableMissingOneCardIsNotATotal()
    {
        static InterfaceTable.Row Row(string id, long received, bool up = true) => new(id, id, id, 6, true, up, up, 1000, received, 0);
        using var network = new NetworkTelemetry { adapters = [new() { Id = "a", PdhInstance = "a" }, new() { Id = "b", PdhInstance = "b" }] };
        long Read(params InterfaceTable.Row[] table)
        {
            System.Threading.Thread.Sleep(150);
            network.UpdateFromInterfaceCounters([.. table]);
            return network.RxKBps;
        }
        Read(Row("a", 0), Row("b", 0, up: false));
        Assert.Equal(0, Read(Row("a", 0), Row("b", 0, up: false))); // a card that is down has no traffic
        Assert.Equal(-1, Read(Row("a", 0), Row("b", 90_000_000))); // just back: its traffic is not known yet
        Assert.True(Read(Row("a", 0), Row("b", 99_000_000)) > 0);
        Assert.Equal(-1, Read(Row("a", 0))); // no row
    }

    // A volume that cannot be read (locked by BitLocker) leaves the use of its disk unknown, not the one of its other volumes.
    [Fact]
    public void ADiskWithAnUnreadableVolumeHasNoPartialUse()
    {
        static (long, long)? Read(string letter) => letter switch
        {
            "C:" => (100, 40), "D:" => (300, 60), "E:" => null, _ => throw new System.IO.IOException()
        };
        Assert.Equal((400L, 100L), TelemetryCollector.DiskSpace(["C:", "D:"], Read));
        Assert.Null(TelemetryCollector.DiskSpace(["C:", "E:"], Read));
        Assert.Null(TelemetryCollector.DiskSpace(["C:", "F:"], Read));
        Assert.Null(TelemetryCollector.DiskSpace([], Read));
    }

    // Two Wi-Fi cards connected: the signal is the one of the card named on the screen.
    [Fact]
    public void WifiSignalIsReadFromTheCardShown()
    {
        var card = Guid.NewGuid();
        Assert.True(NetworkTelemetry.IsLink(card, card.ToString("B").ToUpperInvariant()));
        Assert.False(NetworkTelemetry.IsLink(Guid.NewGuid(), card.ToString("B")));
        Assert.False(NetworkTelemetry.IsLink(card, null));
    }

    [Fact]
    public void Network()
    {
        // Network: identity filter, PDH instance names, Wi-Fi signal without location consent.
        Assert.True(NetworkTelemetry.PdhInstanceName("Intel(R) Wi-Fi 6E AX211 160MHz")=="Intel[R] Wi-Fi 6E AX211 160MHz" && NetworkTelemetry.PdhInstanceName("Realtek PCIe GbE #2")=="Realtek PCIe GbE _2","adapter descriptions map to PDH instance names");
        Assert.True(!NetworkTelemetry.IsCountedAdapter((System.Net.NetworkInformation.NetworkInterfaceType)53,"Tailscale Tunnel","Tailscale") && !NetworkTelemetry.IsCountedAdapter(System.Net.NetworkInformation.NetworkInterfaceType.Tunnel,"x","y") && !NetworkTelemetry.IsCountedAdapter(System.Net.NetworkInformation.NetworkInterfaceType.Ethernet,"Hyper-V Virtual Ethernet Adapter","vEthernet (WSL)"),"virtual and tunnel adapters are not counted");
        Assert.True(NetworkTelemetry.IsCountedAdapter(System.Net.NetworkInformation.NetworkInterfaceType.Ethernet,"Realtek PCIe GbE Family Controller","Ethernet"),"physical Ethernet is counted");
        Assert.True(NetworkTelemetry.RssiToQuality(-100)==0 && NetworkTelemetry.RssiToQuality(-75)==50 && NetworkTelemetry.RssiToQuality(-50)==100 && NetworkTelemetry.RssiToQuality(-30)==100 && NetworkTelemetry.RssiToQuality(-120)==0,"RSSI dBm converted to the Windows 0-100 quality scale");
        {
            // Windows 11 24H2 gates wlan_intf_opcode_current_connection (7) behind location consent.
            var calls=new System.Collections.Generic.List<string>();
            foreach(var file in System.IO.Directory.GetFiles(Repository.Root,"*.cs"))
                foreach(System.Text.RegularExpressions.Match call in System.Text.RegularExpressions.Regex.Matches(System.IO.File.ReadAllText(file),@"WlanQueryInterface\s*\(([^;]*)\)\s*;"))
                    if(!call.Groups[1].Value.Contains("IntPtr ")) calls.Add(call.Groups[1].Value); // skip the P/Invoke declaration
            Assert.True(calls.Count>0 && calls.TrueForAll(c=>{var parts=c.Split(',');return parts.Length>=3 && parts[2].Trim()=="WlanOpcodeRssi";}),"every WLAN query uses wlan_intf_opcode_rssi, never the location-gated opcode 7");
            Assert.True(System.Text.RegularExpressions.Regex.IsMatch(System.IO.File.ReadAllText(System.IO.Path.Combine(Repository.Root,"NetworkTelemetry.cs")),@"WlanOpcodeRssi\s*=\s*0x10000102;"),"RSSI opcode value");
        }
        Assert.True(NetworkTelemetry.WlanOpcodeRssi==0x10000102,"RSSI opcode constant");
        using(var perf=new PdhQuery()) {
            using var net=new NetworkTelemetry();net.AddCounters(perf);perf.Collect();System.Threading.Thread.Sleep(300);
            bool sampled=perf.Collect();net.Update(perf,sampled);
            Console.WriteLine("INFO network type={0} name={1} rx={2} KiB/s tx={3} KiB/s link={4} Mb/s",net.Type,net.Name,net.RxKBps,net.TxKBps,net.LinkSpeedMbps);
            Assert.True(net.Type=="none" ? net.Name=="" && net.Ip=="" && net.LinkSpeedMbps==0 : net.Name!="" && net.Ip!="","offline network has no invented identity");
            Assert.True(net.RxKBps>=0 && net.TxKBps>=0,"network throughput from PDH is measured");
        }
    }

    // Traffic read from the interface table (a Hyper-V switch, no PDH counter): the first reading after a pause was missing.
    [Fact]
    public void NetworkRateIsReadRightAfterAPause()
    {
        using var net=new NetworkTelemetry();
        net.Update(null,false);
        Assert.Equal(-1,net.RxKBps);
        System.Threading.Thread.Sleep(250);
        net.Update(null,false);
        Assert.True(net.RxKBps>=0 && net.TxKBps>=0,"rates come from two readings of the interface table");
        // What RebaseRateCounters does on resume.
        net.Rebase();
        System.Threading.Thread.Sleep(250);
        net.Update(null,false);
        Assert.True(net.RxKBps>=0 && net.TxKBps>=0,"the first reading after a pause is measured, not missing");
    }

    // An adapter that is back just after the wake has nothing to be compared with: unknown, not a rate of zero.
    [Fact]
    public void AnAdapterWithoutAnEarlierReadingIsNotAZeroRate()
    {
        using var net=new NetworkTelemetry();
        net.Update(null,false);
        System.Threading.Thread.Sleep(250);
        net.Update(null,false);
        Assert.True(net.RxKBps>=0,"rates come from two readings of the interface table");
        var before=(System.Collections.IDictionary)typeof(NetworkTelemetry).GetField("previousBytes",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(net)!;
        net.Rebase();
        before.Clear();
        System.Threading.Thread.Sleep(250);
        net.Update(null,false);
        Assert.Equal(-1,net.RxKBps);
        Assert.Equal(-1,net.TxKBps);
        System.Threading.Thread.Sleep(250);
        net.Update(null,false);
        Assert.True(net.RxKBps>=0 && net.TxKBps>=0,"measured again at the next reading");
    }

    // Offsets of MIB_IF_ROW2, checked against what .NET reports for the same interfaces of this PC.
    [Fact]
    public void InterfaceTableMatchesDotNet()
    {
        var rows=InterfaceTable.Read()!;
        Assert.NotEmpty(rows);
        int compared=0;
        foreach(var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()) {
            if(ni.OperationalStatus!=System.Net.NetworkInformation.OperationalStatus.Up)continue;
            var row=rows.Find(r=>r.Id.Equals(ni.Id,StringComparison.OrdinalIgnoreCase));
            Assert.True(row!=null && row.Up && row.Description==ni.Description && row.Alias==ni.Name && row.Type==(int)ni.NetworkInterfaceType,"same identity for "+ni.Description);
            var stats=ni.GetIPStatistics();
            Assert.InRange(stats.BytesReceived-row.BytesReceived,0,1L<<30);
            Assert.InRange(stats.BytesSent-row.BytesSent,0,1L<<30);
            compared++;
        }
        Assert.True(compared>0,"at least the loopback interface is compared");
    }

    [Fact]
    public void ProcessRankingRules()
    {
        // Process ranking: the legacy "Process" object repeats a name for each instance; "Process V2" adds the pid.
        var kv=new Func<string,double,System.Collections.Generic.KeyValuePair<string,double>>((k,v)=>new System.Collections.Generic.KeyValuePair<string,double>(k,v));
        var v1Cpu=new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string,double>>{kv("chrome",80),kv("chrome",4),kv("Idle",2000),kv("_Total",2400),kv("dwm",40)};
        var v1Ram=new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string,double>>{kv("chrome",3L<<30),kv("chrome",50L<<20),kv("Idle",0),kv("_Total",8L<<30),kv("dwm",100L<<20)};
        ProcessRanking.Rank(v1Cpu,v1Ram,8,out var top,out var topRam,new System.Collections.Generic.Dictionary<int,string>());
        Assert.True(top.Length==3 && top[0].Name=="chrome" && top[0].CpuPercent==10 && top[0].RamMb==3072 && top[2].RamMb==50,"each repeated legacy instance keeps its own private memory");
        Assert.True(topRam!=null && topRam.Name=="chrome" && topRam.RamMb==3072,"largest process found among repeated instance names");
        var pidNames=new System.Collections.Generic.Dictionary<int,string>();
        var v2Cpu=new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string,double>>{kv("chrome:120",8),kv("chrome:340",16),kv("Idle:0",700),kv("_Total",800),kv("my:app:77",8)};
        var v2Ram=new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string,double>>{kv("chrome:340",2L<<20),kv("chrome:120",9L<<20),kv("my:app:77",1L<<20)};
        ProcessRanking.Rank(v2Cpu,v2Ram,8,out top,out topRam,pidNames);
        Assert.True(top[0].Name=="chrome" && top[0].CpuPercent==2 && top[0].RamMb==2 && topRam!=null && topRam.RamMb==9 && pidNames[340]=="chrome" && pidNames[77]=="my:app" && !pidNames.ContainsKey(0),"Process V2 instances pair by name:pid, the pid names GPU clients");
        v2Cpu.Add(kv("Memory Compression:2500",0));v2Ram.Add(kv("Memory Compression:2500",1536L<<20));
        ProcessRanking.Rank(v2Cpu,v2Ram,8,out top,out topRam,pidNames,out long compressed);
        Assert.True(compressed==1536 && topRam!=null && topRam.Name=="chrome","the compressed memory store is reported apart, not as the busiest RAM process");
        using(var processQuery=new PdhQuery()) if(processQuery.Add(ProcessRanking.CpuV2)) {
            processQuery.Collect();System.Threading.Thread.Sleep(200);processQuery.Collect(); // a rate needs two samples
            var rows=processQuery.Instances(ProcessRanking.CpuV2);
            Assert.True(rows!=null && rows.Count>10 && System.Linq.Enumerable.Count(System.Linq.Enumerable.Distinct(System.Linq.Enumerable.Select(rows,r=>r.Key)))==rows.Count,"live Process V2 instance names are unique ("+rows.Count+")");
        } else Console.WriteLine("INFO Process V2 counters unavailable (Windows 10): legacy Process object used");
    }

    [Fact]
    public void PowerPanel()
    {
        // Power panel: kinds from GUIDs and personality, overlays for single-plan PCs.
        Assert.True(PowerSchemes.KindFromGuid("A1841308-3541-4fab-bc81-f71556f20b4a")=="eco" && PowerSchemes.KindFromGuid("e9a42b02-d5df-448d-aa00-03f14749eb61")=="performance" && PowerSchemes.KindFromGuid(PowerSchemes.OverlayBalanced)=="balanced" && PowerSchemes.KindFromGuid("db1209e5-2442-4354-9127-ce97b5e306cd")==null,"known plan and mode GUIDs");
        Assert.True(PowerSchemes.KindFromPersonality(0)=="performance" && PowerSchemes.KindFromPersonality(1)=="eco" && PowerSchemes.KindFromPersonality(2)=="balanced","plan personality");
        Assert.True(PowerSchemes.KindFromName("Économies d’énergie")=="eco" && PowerSchemes.KindFromName("MSI Recommended")=="balanced" && PowerSchemes.KindFromName("Performances élevées")=="performance" && PowerSchemes.KindFromName("Utilisation normale")=="balanced" && PowerSchemes.KindFromName("Performances extremes")=="performance" && PowerSchemes.KindFromName("Mon plan")==null,"explicit words of localized names, accents removed; silent names defer to the personality");
        var sorted=PowerSchemes.Sort(new[]{new PowerPlanInfo{Guid="c",Name="Turbo",Kind="performance"},new PowerPlanInfo{Guid="b",Name="Normal",Kind="balanced"},new PowerPlanInfo{Guid="a",Name="Silence",Kind="eco"}});
        Assert.True(sorted[0].Kind=="eco" && sorted[1].Kind=="balanced" && sorted[2].Kind=="performance","buttons ordered by kind, not by localized name");
        var modes=PowerSchemes.OverlayModes("DED574B5-45A0-4F42-8737-46345C09C238",new System.Globalization.CultureInfo("fr-FR"));
        Assert.True(modes.Count==3 && modes.TrueForAll(m=>m.Overlay) && modes[2].Active && !modes[0].Active && modes[1].Guid==PowerSchemes.OverlayBalanced && modes[1].Name=="Équilibré","Windows power modes with the active overlay marked");
        var plans=PowerSchemes.EnumeratePlans();
        int planCount=plans==null?0:plans.Count;
        Assert.True(plans!=null && plans.Count>0 && plans.TrueForAll(p=>p.Name!="" && (p.Kind=="eco"||p.Kind=="balanced"||p.Kind=="performance")),"powrprof enumerates the installed plans ("+planCount+")");
        foreach(var plan in plans) Console.WriteLine("INFO plan {0} {1} [{2}]",plan.Guid,plan.Name,plan.Kind);
        string? overlay=PowerSchemes.EffectiveOverlay();
        Console.WriteLine("INFO effective power mode overlay: "+(overlay??"unavailable"));
        Assert.True(overlay==null || Guid.TryParse(overlay,out _),"effective overlay is a GUID or unavailable");
    }

    [Fact]
    public void DefaultPageIsTheOneShippedNextToTheExe()
    {
        string dir=Path.Combine(Path.GetTempPath(),"nexuswpp-html-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Assert.Throws<FileNotFoundException>(()=>Program.GetDefaultHtmlPath(dir));
            File.WriteAllText(Path.Combine(dir,"index.html"),"<!doctype html>");
            Assert.Equal(Path.Combine(dir,"index.html"),Program.GetDefaultHtmlPath(dir));
        }
        finally { Directory.Delete(dir,true); }
    }
}
