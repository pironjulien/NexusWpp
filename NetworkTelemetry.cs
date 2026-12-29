using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace DesktopHtmlHost
{
    // Network identity, throughput and Wi-Fi signal. Identity (adapters, addresses, link speed,
    // gateway) is enumerated only when Windows reports an address or availability change, with a
    // 30 s safety refresh; throughput comes from the shared PDH sample (about 2 ms instead of
    // about 20 ms for NetworkInterface statistics on every tick).
    internal sealed class NetworkTelemetry : IDisposable
    {
        internal const string PdhReceived = @"\Network Interface(*)\Bytes Received/sec";
        internal const string PdhSent = @"\Network Interface(*)\Bytes Sent/sec";
        const int IdentityRefreshMs = 30000;

        internal sealed class Adapter
        {
            internal required string Id, PdhInstance;
        }

        // Published values: empty / -1 when unknown, "none" when offline. Never a placeholder.
        internal long RxKBps = -1, TxKBps = -1, LinkSpeedMbps;
        internal string Ip = "", Ipv6 = "", Name = "", Type = "none";
        internal string? Gateway;

        readonly Stopwatch clock = Stopwatch.StartNew();
        volatile bool identityDirty = true;
        long lastIdentityMs;
        internal List<Adapter> adapters = new List<Adapter>();
        bool pdhAvailable;
        // Fallback when the PDH object is missing: byte counters differenced per interface Id, so
        // an adapter that reconnects never injects its whole cumulative counter.
        readonly Dictionary<string, long[]> previousBytes = new Dictionary<string, long[]>();
        long previousBytesMs = -1;
        bool errorLogged;

        readonly NetworkAddressChangedEventHandler addressChanged;
        readonly NetworkAvailabilityChangedEventHandler availabilityChanged;

        internal NetworkTelemetry()
        {
            addressChanged = (s, e) => identityDirty = true;
            availabilityChanged = (s, e) => identityDirty = true;
            try
            {
                NetworkChange.NetworkAddressChanged += addressChanged;
                NetworkChange.NetworkAvailabilityChanged += availabilityChanged;
            }
            catch (Exception ex) { Program.LogDebug("Network change notifications unavailable: " + ex.Message); }
        }

        // The events are static: without this, every collector replaced after an Explorer restart stays in memory.
        public void Dispose()
        {
            NetworkChange.NetworkAddressChanged -= addressChanged;
            NetworkChange.NetworkAvailabilityChanged -= availabilityChanged;
        }

        internal void AddCounters(PdhQuery? perf)
        {
            pdhAvailable = perf != null && perf.Add(PdhReceived) && perf.Add(PdhSent);
        }

        // PDH instance names replace characters reserved in counter paths.
        internal static string PdhInstanceName(string description)
        {
            return (description ?? "").Replace('(', '[').Replace(')', ']').Replace('#', '_').Replace('/', '_').Replace('\\', '_');
        }

        // Virtual switches, VM adapters and VPN tunnels must not pollute the displayed identity
        // or double-count traffic that also flows through the physical adapter.
        internal static bool IsCountedAdapter(NetworkInterfaceType type, string description, string name)
        {
            int ifType = (int)type;
            // 24 loopback, 131 tunnel, 53 IF_TYPE_PROP_VIRTUAL (Tailscale, WireGuard, ...).
            if (ifType == 24 || ifType == 131 || ifType == 53) return false;
            string text = ((description ?? "") + " " + (name ?? "")).ToLowerInvariant();
            return !(text.Contains("virtual") || text.Contains("vmware") || text.Contains("virtualbox") ||
                     text.Contains("vbox") || text.Contains("hyper-v") || text.Contains("vethernet") ||
                     text.Contains("tap-") || text.Contains("wintun") || text.Contains("wireguard") ||
                     text.Contains("openvpn") || text.Contains("tailscale") || text.Contains("zerotier") ||
                     text.Contains("loopback") || text.Contains("bluetooth"));
        }

        // Called on the collection thread; perfSampled tells whether the shared PDH query was
        // collected for this tick.
        internal void Update(PdhQuery? perf, bool perfSampled)
        {
            try
            {
                if (identityDirty || clock.ElapsedMilliseconds - lastIdentityMs >= IdentityRefreshMs) RefreshIdentity();

                if (pdhAvailable && perfSampled && perf != null)
                {
                    var received = perf.Instances(PdhReceived);
                    var sent = perf.Instances(PdhSent);
                    // An adapter without its own counter (a virtual switch) is read from the interface table below:
                    // no matching row is not a rate of zero.
                    var instances = adapters.ConvertAll(adapter => adapter.PdhInstance);
                    if (received != null && sent != null && SumKBps(instances, received, out long rx) && SumKBps(instances, sent, out long tx))
                    {
                        RxKBps = rx;
                        TxKBps = tx;
                        return;
                    }
                }
                UpdateFromInterfaceCounters();
            }
            catch (Exception ex)
            {
                RxKBps = TxKBps = -1;
                if (!errorLogged) { errorLogged = true; Program.LogDebug("Network telemetry error (logged once): " + ex.Message); }
            }
        }

        // New byte baselines after a long gap (pause, sleep) so the next rate is not an average over the whole pause.
        // Only where the interface table is in use: the shared PDH query has its own baseline.
        internal void Rebase()
        {
            if (previousBytesMs < 0) return;
            previousBytes.Clear();
            previousBytesMs = -1;
            UpdateFromInterfaceCounters();
        }

        // False when a counted adapter has no row: the sum of the others would miss its traffic.
        internal static bool SumKBps(IEnumerable<string> instances, List<KeyValuePair<string, double>> rows, out long kilobytes)
        {
            var wanted = new HashSet<string>(instances, StringComparer.OrdinalIgnoreCase);
            var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            double total = 0;
            foreach (var row in rows)
                if (wanted.Contains(row.Key)) { total += Math.Max(0, row.Value); matched.Add(row.Key); }
            kilobytes = (long)(total / 1024.0);
            return matched.Count == wanted.Count;
        }

        void UpdateFromInterfaceCounters()
        {
            UpdateFromInterfaceCounters(InterfaceTable.Read());
        }

        internal void UpdateFromInterfaceCounters(List<InterfaceTable.Row>? table)
        {
            if (table == null)
            {
                // Windows did not answer: unknown, and no baseline to compare the next reading with. Taken for a PC without any
                // adapter, it showed a rate of zero.
                RxKBps = TxKBps = -1;
                previousBytes.Clear();
                previousBytesMs = -1;
                return;
            }
            long now = clock.ElapsedMilliseconds;
            double seconds = previousBytesMs < 0 ? 0 : (now - previousBytesMs) / 1000.0;
            var current = new Dictionary<string, long[]>();
            long rx = 0, tx = 0;
            var counted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var adapter in adapters) counted.Add(adapter.Id);
            // Every counted adapter needs its row, and an earlier reading when it is up (one just back, after a wake, has
            // none): the sum of the others would miss its traffic.
            bool complete = true;
            foreach (var ni in table)
            {
                if (!counted.Remove(ni.Id) || !ni.Up) continue;
                var bytes = new[] { ni.BytesReceived, ni.BytesSent };
                current[ni.Id] = bytes;
                if (previousBytes.TryGetValue(ni.Id, out long[]? before))
                {
                    rx += Math.Max(0, bytes[0] - before[0]);
                    tx += Math.Max(0, bytes[1] - before[1]);
                }
                else complete = false;
            }
            bool valid = seconds > 0.1 && seconds <= 2.5 && complete && counted.Count == 0;
            RxKBps = valid ? (long)(rx / 1024.0 / seconds) : -1;
            TxKBps = valid ? (long)(tx / 1024.0 / seconds) : -1;
            previousBytes.Clear();
            foreach (var entry in current) previousBytes[entry.Key] = entry.Value;
            previousBytesMs = now;
        }

        void RefreshIdentity()
        {
            identityDirty = false;
            lastIdentityMs = clock.ElapsedMilliseconds;
            var found = new List<Candidate>();

            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                // 24 loopback, 131 tunnel: never an identity.
                if (ni.OperationalStatus != OperationalStatus.Up || (int)ni.NetworkInterfaceType is 24 or 131) continue;
                var ipProps = ni.GetIPProperties();
                string? ipv4Gateway = null;
                bool hasGateway = false;
                foreach (GatewayIPAddressInformation gw in ipProps.GatewayAddresses)
                {
                    if (gw.Address.Equals(System.Net.IPAddress.Any) || gw.Address.Equals(System.Net.IPAddress.IPv6Any)) continue;
                    hasGateway = true;
                    if (gw.Address.AddressFamily == AddressFamily.InterNetwork) { ipv4Gateway = gw.Address.ToString(); break; }
                }
                string? v4 = null, v6 = null;
                foreach (var addr in ipProps.UnicastAddresses)
                {
                    if (addr.Address.AddressFamily == AddressFamily.InterNetwork && v4 == null) v4 = addr.Address.ToString();
                    else if (addr.Address.AddressFamily == AddressFamily.InterNetworkV6 && v6 == null && !addr.Address.IsIPv6LinkLocal) v6 = addr.Address.ToString();
                }
                found.Add(new Candidate(ni.Id, ni.Description, ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211,
                    IsCountedAdapter(ni.NetworkInterfaceType, ni.Description, ni.Name), v4, v6, ipv4Gateway, hasGateway,
                    ni.Speed > 0 ? Math.Max(1, ni.Speed / 1000000L) : 0));
            }

            // Behind a Hyper-V external switch, the physical card has no address of its own and .NET does not report it as
            // connected: the interface table of Windows does.
            if (!found.Exists(a => a.Physical && a.HasAddress && a.HasGateway)) AddUplinks(found, InterfaceTable.Read() ?? []);

            Candidate? link = ChooseIdentity(found, out Candidate? addressed);
            adapters = found.Where(a => a.Physical || a == link).Select(a => new Adapter { Id = a.Id, PdhInstance = PdhInstanceName(a.Description) }).ToList();
            Ip = addressed?.Ipv4 ?? addressed?.Ipv6 ?? "";
            Ipv6 = addressed?.Ipv6 ?? "";
            Gateway = addressed?.Ipv4Gateway;
            Name = link?.Description ?? "";
            Type = link == null ? "none" : link.WiFi ? "Wi-Fi" : "Ethernet";
            if (linkId != link?.Id) lastWifiMs = -1; // another card: its signal is read at once
            linkId = link?.Id;
            LinkSpeedMbps = link?.LinkMbps ?? 0;
        }

        // Connected hardware adapters missing from the list, without address.
        internal static void AddUplinks(List<Candidate> found, IEnumerable<InterfaceTable.Row> table)
        {
            foreach (var row in table)
            {
                if (!row.Hardware || !row.Up || !row.Connected || !IsCountedAdapter((NetworkInterfaceType)row.Type, row.Description, row.Alias) ||
                    found.Exists(a => a.Id.Equals(row.Id, StringComparison.OrdinalIgnoreCase))) continue;
                found.Add(new Candidate(row.Id, row.Description, row.Type == (int)NetworkInterfaceType.Wireless80211, true, null, null, null, false,
                    row.LinkMbps));
            }
        }

        // One adapter that is up. Physical: counted in the traffic (IsCountedAdapter).
        internal sealed record Candidate(string Id, string Description, bool WiFi, bool Physical, string? Ipv4, string? Ipv6,
            string? Ipv4Gateway, bool HasGateway, long LinkMbps)
        {
            internal bool HasAddress { get { return Ipv4 != null || Ipv6 != null; } }
        }

        // The adapter to name on the card, and the one that holds the address (null: offline). They differ behind a
        // Hyper-V external switch, which moves the address of the physical card to its virtual adapter; inside a virtual
        // machine, the only adapter is a virtual one.
        internal static Candidate? ChooseIdentity(IReadOnlyCollection<Candidate> found, out Candidate? addressed)
        {
            // The interface holding the default gateway is the real internet-facing one.
            addressed = found.FirstOrDefault(a => a.Physical && a.Ipv4 != null && a.Ipv4Gateway != null)
                ?? found.FirstOrDefault(a => a.Physical && a.HasAddress && a.HasGateway);
            if (addressed != null) return addressed;
            // Before a physical card without gateway (a direct link to a NAS): the way out is what counts.
            addressed = found.FirstOrDefault(a => !a.Physical && a.HasAddress && a.HasGateway);
            if (addressed != null)
                return found.Where(a => a.Physical && !a.HasAddress).OrderByDescending(a => a.LinkMbps).FirstOrDefault() ?? addressed;
            return addressed = found.FirstOrDefault(a => a.Physical && a.Ipv4 != null) ?? found.FirstOrDefault(a => a.Physical && a.HasAddress);
        }

        // ---- Wi-Fi signal -------------------------------------------------------------------

        // wlan_intf_opcode_rssi: received signal strength in dBm. Unlike
        // wlan_intf_opcode_current_connection (SSID/BSSID), it does not reveal the location, so it
        // is not gated behind the location permission introduced in Windows 11 24H2.
        internal const int WlanOpcodeRssi = 0x10000102;
        const int ERROR_ACCESS_DENIED = 5;
        bool wlanUnavailable;
        string? linkId; // the card named on the screen, as Windows identifies it
        long lastWifiMs = -1;
        int cachedWifiSignal = -1;

        // Same scale as the Windows signal quality: -100 dBm = 0 %, -50 dBm = 100 %.
        internal static int RssiToQuality(int dbm)
        {
            return Math.Max(0, Math.Min(100, 2 * (dbm + 100)));
        }

        // Whether this Wi-Fi interface is the card named on the screen: with two cards connected, the best signal of both was
        // shown under the name of one.
        internal static bool IsLink(Guid wlanInterface, string? link)
        {
            return Guid.TryParse(link, out Guid shown) && shown == wlanInterface;
        }

        // Signal quality (0-100) of the Wi-Fi card named on the screen, or -1.
        internal int WifiSignal()
        {
            if (Type != "Wi-Fi" || wlanUnavailable) return -1;
            if (lastWifiMs >= 0 && clock.ElapsedMilliseconds - lastWifiMs < 5000) return cachedWifiSignal;
            lastWifiMs = clock.ElapsedMilliseconds;

            IntPtr handle = IntPtr.Zero, listPtr = IntPtr.Zero;
            try
            {
                uint negotiatedVersion;
                if (WlanApi.WlanOpenHandle(2, IntPtr.Zero, out negotiatedVersion, out handle) != 0 ||
                    WlanApi.WlanEnumInterfaces(handle, IntPtr.Zero, out listPtr) != 0)
                {
                    return cachedWifiSignal = -1;
                }

                // WLAN_INTERFACE_INFO_LIST: dwNumberOfItems(4) + dwIndex(4) + items of
                // GUID(16) + description WCHAR[256](512) + state(4) = 532 bytes.
                int count = Marshal.ReadInt32(listPtr, 0);
                int signal = -1;
                for (int i = 0; i < count; i++)
                {
                    IntPtr infoPtr = new IntPtr(listPtr.ToInt64() + 8 + ((long)i * 532));
                    if (Marshal.ReadInt32(infoPtr, 528) != 1) continue; // wlan_interface_state_connected

                    Guid ifaceGuid = Marshal.PtrToStructure<Guid>(infoPtr);
                    if (!IsLink(ifaceGuid, linkId)) continue;
                    uint dataSize;
                    IntPtr dataPtr;
                    int status = WlanApi.WlanQueryInterface(handle, ifaceGuid, WlanOpcodeRssi, IntPtr.Zero, out dataSize, out dataPtr, IntPtr.Zero);
                    if (status == ERROR_ACCESS_DENIED)
                    {
                        // Never ask for more: the signal stays unavailable for this session.
                        wlanUnavailable = true;
                        Program.LogDebug("Wi-Fi signal unavailable: WLAN access denied.");
                        return cachedWifiSignal = -1;
                    }
                    if (status != 0) continue;
                    try
                    {
                        if (dataSize >= 4)
                        {
                            int dbm = Marshal.ReadInt32(dataPtr);
                            if (dbm < 0 && dbm > -128) signal = RssiToQuality(dbm);
                        }
                    }
                    finally { WlanApi.WlanFreeMemory(dataPtr); }
                }
                return cachedWifiSignal = signal;
            }
            catch (Exception)
            {
                // wlanapi.dll missing (Server Core) or WLAN service broken: stop querying.
                wlanUnavailable = true;
                return cachedWifiSignal = -1;
            }
            finally
            {
                if (listPtr != IntPtr.Zero) { try { WlanApi.WlanFreeMemory(listPtr); } catch { } }
                if (handle != IntPtr.Zero) { try { _ = WlanApi.WlanCloseHandle(handle, IntPtr.Zero); } catch { } }
            }
        }
    }

    // Every network interface of Windows (GetIfTable2, about 2 ms), bound to IP or not. .NET only reports the state and the
    // traffic of the interfaces bound to IP.
    internal static unsafe partial class InterfaceTable
    {
        internal sealed record Row(string Id, string Alias, string Description, int Type, bool Hardware, bool Up, bool Connected,
            long LinkMbps, long BytesReceived, long BytesSent);

        [LibraryImport("iphlpapi.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int GetIfTable2(out byte* table);
        [LibraryImport("iphlpapi.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial void FreeMibTable(byte* memory);

        // MIB_IF_TABLE2: count (4), padding (4), then MIB_IF_ROW2 entries.
        private const int RowSize = 1352, GuidAt = 12, AliasAt = 28, DescriptionAt = 542, TextLength = 257, TypeAt = 1128, FlagsAt = 1152,
            OperStatusAt = 1156, MediaStateAt = 1164, TransmitSpeedAt = 1192, ReceivedAt = 1208, SentAt = 1280;

        // Null when Windows does not answer: not a PC without interfaces.
        internal static List<Row>? Read()
        {
            var rows = new List<Row>();
            if (GetIfTable2(out byte* table) != 0 || table == null) return null;
            try
            {
                int count = *(int*)table;
                for (int i = 0; i < count; i++)
                {
                    byte* row = table + 8 + (long)i * RowSize;
                    byte flags = row[FlagsAt]; // bit 0 hardware interface, bit 1 filter interface
                    if ((flags & 2) != 0) continue;
                    ulong speed = *(ulong*)(row + TransmitSpeedAt); // all ones when the driver does not know it
                    rows.Add(new Row((*(Guid*)(row + GuidAt)).ToString("B").ToUpperInvariant(), Text(row + AliasAt), Text(row + DescriptionAt),
                        *(int*)(row + TypeAt), (flags & 1) != 0, *(int*)(row + OperStatusAt) == 1, *(int*)(row + MediaStateAt) == 1,
                        speed == ulong.MaxValue ? 0 : (long)(speed / 1000000UL),
                        *(long*)(row + ReceivedAt), *(long*)(row + SentAt)));
                }
            }
            finally { FreeMibTable(table); }
            return rows;
        }

        private static string Text(byte* text)
        {
            var span = new ReadOnlySpan<char>(text, TextLength);
            int end = span.IndexOf('\0');
            return new string(end < 0 ? span : span.Slice(0, end));
        }
    }

    internal static partial class WlanApi
    {
        [LibraryImport("wlanapi.dll")]
        internal static partial int WlanOpenHandle(uint dwClientVersion, IntPtr pReserved, out uint pdwNegotiatedVersion, out IntPtr phClientHandle);

        [LibraryImport("wlanapi.dll")]
        internal static partial int WlanCloseHandle(IntPtr hClientHandle, IntPtr pReserved);

        [LibraryImport("wlanapi.dll")]
        internal static partial int WlanEnumInterfaces(IntPtr hClientHandle, IntPtr pReserved, out IntPtr ppInterfaceList);

        [LibraryImport("wlanapi.dll")]
        internal static partial int WlanQueryInterface(IntPtr hClientHandle, in Guid pInterfaceGuid, int opCode, IntPtr pReserved, out uint pdwDataSize, out IntPtr ppData, IntPtr pWlanOpcodeValueType);

        [LibraryImport("wlanapi.dll")]
        internal static partial void WlanFreeMemory(IntPtr pMemory);
    }
}
