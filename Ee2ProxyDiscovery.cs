using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

namespace AutoHustler;

/// <summary>
/// Discovers Exiled Exchange 2's localhost HTTP server (ephemeral port) and verifies /config.
/// EE2 attaches PoE session cookies via Electron useSessionCookies on /proxy/*.
/// </summary>
public static class Ee2ProxyDiscovery
{
    private const string ProcessName = "Exiled Exchange 2";
    private static readonly HttpClient ProbeHttp = CreateProbeClient();

    private static int? _cachedPort;
    private static DateTime _cacheUntil = DateTime.MinValue;

    private static HttpClient CreateProbeClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        c.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
        return c;
    }

    public static bool TryResolve(int manualPort, out int port, out string detail)
    {
        port = 0;
        detail = null;

        if (manualPort > 0)
        {
            if (VerifyPort(manualPort))
            {
                port = manualPort;
                detail = $"EE2 proxy :{manualPort} (manual)";
                Cache(port);
                return true;
            }

            detail = $"Manual EE2 port {manualPort} did not respond to /config.";
            return false;
        }

        if (_cachedPort is int cached && DateTime.UtcNow < _cacheUntil && VerifyPort(cached))
        {
            port = cached;
            detail = $"EE2 proxy :{port} (cached)";
            return true;
        }

        var pids = FindEe2Pids();
        if (pids.Count == 0)
        {
            detail = "Exiled Exchange 2 is not running.";
            return false;
        }

        // 1) Ports owned by EE2 process(es)
        foreach (var candidate in GetCandidatePorts(pids))
        {
            if (!VerifyPort(candidate))
                continue;

            port = candidate;
            detail = $"EE2 proxy :{port}";
            Cache(port);
            return true;
        }

        // 2) Fallback: any loopback/any listener whose /config looks like EE2
        //    (covers odd PID ownership / Electron child processes).
        foreach (var candidate in GetCandidatePorts(pids: null))
        {
            if (!VerifyPort(candidate))
                continue;

            port = candidate;
            detail = $"EE2 proxy :{port} (scan)";
            Cache(port);
            return true;
        }

        detail = "Exiled Exchange 2 is running but its HTTP port was not found. Set EE2 proxy port manually (tray → Open in Browser shows localhost:PORT).";
        return false;
    }

    public static string ProxyUrl(int port, string pathAndQuery)
    {
        var trimmed = pathAndQuery.TrimStart('/');
        if (trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed["https://".Length..];
        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed["http://".Length..];

        return $"http://127.0.0.1:{port}/proxy/{trimmed}";
    }

    private static void Cache(int port)
    {
        _cachedPort = port;
        _cacheUntil = DateTime.UtcNow.AddSeconds(30);
    }

    private static HashSet<int> FindEe2Pids()
    {
        var pids = new HashSet<int>();
        foreach (var proc in Process.GetProcessesByName(ProcessName))
        {
            try { pids.Add(proc.Id); }
            finally { proc.Dispose(); }
        }

        return pids;
    }

    private static bool VerifyPort(int port)
    {
        if (port <= 0 || port > 65535)
            return false;

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            var task = ProbeHttp.GetAsync($"http://127.0.0.1:{port}/config", cts.Token);
            if (!task.Wait(2500))
                return false;

            using var response = task.Result;
            if (!response.IsSuccessStatusCode)
                return false;

            var body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            return body.Contains("\"version\"", StringComparison.Ordinal)
                   && (body.Contains("configVersion", StringComparison.Ordinal)
                       || body.Contains("overlayKey", StringComparison.Ordinal)
                       || body.Contains("updater", StringComparison.Ordinal));
        }
        catch
        {
            return false;
        }
    }

    /// <param name="pids">If null, return all loopback/any listeners (fallback scan).</param>
    private static IEnumerable<int> GetCandidatePorts(HashSet<int> pids)
    {
        var seen = new HashSet<int>();

        // TCP_TABLE_OWNER_PID_LISTENER = 3 (was wrongly set to 4 = CONNECTIONS)
        foreach (var row in GetTcpRows(TcpTableClass.OwnerPidListener))
        {
            if (!TryAcceptRow(row, pids, requireListenState: false, out var port))
                continue;
            if (seen.Add(port))
                yield return port;
        }

        foreach (var row in GetTcpRows(TcpTableClass.OwnerPidAll))
        {
            if (!TryAcceptRow(row, pids, requireListenState: true, out var port))
                continue;
            if (seen.Add(port))
                yield return port;
        }
    }

    private static bool TryAcceptRow(TcpRow row, HashSet<int> pids, bool requireListenState, out int port)
    {
        port = 0;

        if (requireListenState && row.State != 2 /* MIB_TCP_STATE_LISTEN */)
            return false;

        // 0.0.0.0 or 127.0.0.1 only
        if (row.LocalAddr != 0 && row.LocalAddr != 0x0100007F)
            return false;

        if (pids != null && !pids.Contains((int)row.OwningPid))
            return false;

        port = (int)row.LocalPortHostOrder;
        return port > 0;
    }

    private static List<TcpRow> GetTcpRows(TcpTableClass tableClass)
    {
        var result = new List<TcpRow>();
        var af = (int)AddressFamily.InterNetwork;
        var size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, true, af, tableClass, 0);
        if (size <= 0)
            return result;

        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (GetExtendedTcpTable(buffer, ref size, true, af, tableClass, 0) != 0)
                return result;

            var count = Marshal.ReadInt32(buffer);
            var rowPtr = IntPtr.Add(buffer, 4);
            var rowSize = Marshal.SizeOf<TcpRow>();
            for (var i = 0; i < count; i++)
            {
                result.Add(Marshal.PtrToStructure<TcpRow>(rowPtr));
                rowPtr = IntPtr.Add(rowPtr, rowSize);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }

        return result;
    }

    /// <summary>
    /// Values from WinAPI TCP_TABLE_CLASS.
    /// </summary>
    private enum TcpTableClass
    {
        OwnerPidListener = 3,
        OwnerPidAll = 5,
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TcpRow
    {
        public uint State;
        public uint LocalAddr;
        private uint _localPort;
        public uint RemoteAddr;
        private uint _remotePort;
        public uint OwningPid;

        // dwLocalPort is in network byte order; only low 16 bits are valid.
        public uint LocalPortHostOrder =>
            (uint)(((_localPort & 0xFF) << 8) | ((_localPort >> 8) & 0xFF));
    }

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(
        IntPtr pTcpTable,
        ref int dwOutBufLen,
        bool sort,
        int ipVersion,
        TcpTableClass tblClass,
        uint reserved);
}
