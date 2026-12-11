param(
    [string]$Scenario = "ad-hoc",
    [int]$DurationSeconds = 60,
    [int]$Runs = 1,
    [int]$SampleMs = 500,
    [string]$ProcessName = "AgyPet",
    [string]$OutJson = ""
)

$ErrorActionPreference = "Stop"

Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;

public static class PerfNative {
    [StructLayout(LayoutKind.Sequential)]
    public struct SYSTEM_POWER_STATUS {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct FILETIME {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
        public ulong ToUInt64() { return ((ulong)dwHighDateTime << 32) | dwLowDateTime; }
    }

    [DllImport("kernel32.dll")]
    public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

    [DllImport("kernel32.dll")]
    public static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

    public static double[] ReadSystemTimes() {
        FILETIME i, k, u;
        GetSystemTimes(out i, out k, out u);
        return new double[] { i.ToUInt64(), k.ToUInt64(), u.ToUInt64() };
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MEMORY_BASIC_INFORMATION {
        public IntPtr BaseAddress;
        public IntPtr AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public IntPtr RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] public static extern UIntPtr VirtualQueryEx(IntPtr hProcess, IntPtr lpAddress, out MEMORY_BASIC_INFORMATION lpBuffer, UIntPtr dwLength);

    public static string DescribeMemory(int pid) {
        IntPtr h = OpenProcess(0x0400, false, pid);
        if (h == IntPtr.Zero) return "unavailable";
        try {
            ulong addr = 0, privCommit = 0, mappedCommit = 0, imageCommit = 0, privRes = 0, execCommit = 0;
            var big = new System.Collections.Generic.List<string>();
            MEMORY_BASIC_INFORMATION mbi;
            int szMbi = Marshal.SizeOf(typeof(MEMORY_BASIC_INFORMATION));
            while (VirtualQueryEx(h, (IntPtr)addr, out mbi, (UIntPtr)szMbi) != UIntPtr.Zero) {
                ulong sz = (ulong)mbi.RegionSize.ToInt64();
                if (mbi.State == 0x1000) {
                    if (mbi.Type == 0x20000) {
                        privCommit += sz;
                        if ((mbi.Protect & 0xF0) != 0) execCommit += sz;
                        if (sz >= 8 * 1024 * 1024) big.Add((sz / 1048576.0).ToString("F1") + "MB(p=0x" + mbi.Protect.ToString("X") + ")");
                    }
                    else if (mbi.Type == 0x40000) mappedCommit += sz;
                    else if (mbi.Type == 0x1000000) imageCommit += sz;
                } else if (mbi.State == 0x2000 && mbi.Type == 0x20000) {
                    privRes += sz;
                }
                ulong next = (ulong)mbi.BaseAddress.ToInt64() + sz;
                if (next <= addr || next >= 0x7FFFFFFFFFFF) break;
                addr = next;
            }
            return string.Format("PrivCommit={0:F1}MB PrivExec={1:F1}MB PrivReserve={2:F1}MB Mapped={3:F1}MB Image={4:F1}MB BigPriv=[{5}]",
                privCommit / 1048576.0, execCommit / 1048576.0, privRes / 1048576.0, mappedCommit / 1048576.0, imageCommit / 1048576.0, string.Join(", ", big));
        }
        finally { CloseHandle(h); }
    }
}
"@

function Get-PeArch([string]$Path) {
    if (-not $Path -or -not (Test-Path -LiteralPath $Path)) { return "unknown" }
    try {
        $fs = [System.IO.File]::OpenRead($Path)
        try {
            $br = New-Object System.IO.BinaryReader($fs)
            $fs.Seek(0x3C, [System.IO.SeekOrigin]::Begin) | Out-Null
            $peOffset = $br.ReadInt32()
            $fs.Seek($peOffset + 4, [System.IO.SeekOrigin]::Begin) | Out-Null
            $machine = $br.ReadUInt16()
            switch ($machine) {
                0x8664 { return "x64" }
                0xAA64 { return "ARM64" }
                0x014C { return "x86" }
                default { return ("0x{0:X4}" -f $machine) }
            }
        }
        finally { $fs.Dispose() }
    }
    catch { return "unknown" }
}

function Get-Median([double[]]$Values) {
    if (-not $Values -or $Values.Count -eq 0) { return 0.0 }
    $sorted = $Values | Sort-Object
    $n = $sorted.Count
    if ($n % 2 -eq 1) { return [double]$sorted[[int]($n / 2)] }
    return ([double]$sorted[$n / 2 - 1] + [double]$sorted[$n / 2]) / 2.0
}

function Measure-SingleRun([int]$RunIndex) {
    $procs = @([System.Diagnostics.Process]::GetProcessesByName($ProcessName) | Sort-Object StartTime)
    if ($procs.Count -eq 0) {
        throw "No running '$ProcessName' process found."
    }
    $mainProc = $procs[0]
    $mainPid = $mainProc.Id
    $exePath = ""
    try { $exePath = $mainProc.MainModule.FileName } catch {}
    $arch = Get-PeArch $exePath

    $hooksLog = Join-Path $env:APPDATA "AgyPet\hooks.jsonl"
    $hooksBefore = if (Test-Path -LiteralPath $hooksLog) { (Get-Content -LiteralPath $hooksLog | Measure-Object -Line).Lines } else { 0 }

    $sysStart = [PerfNative]::ReadSystemTimes()
    $mainCpuStart = $mainProc.TotalProcessorTime.TotalSeconds
    $sw = [System.Diagnostics.Stopwatch]::StartNew()

    $wsSamples = New-Object System.Collections.Generic.List[double]
    $pmSamples = New-Object System.Collections.Generic.List[double]
    $handleSamples = New-Object System.Collections.Generic.List[double]
    $threadSamples = New-Object System.Collections.Generic.List[double]

    $seenChildAgy = @{}
    $seenPowerShell = @{}

    while ($sw.Elapsed.TotalSeconds -lt $DurationSeconds) {
        try {
            $mainProc.Refresh()
            if ($mainProc.HasExited) { break }
            $wsSamples.Add($mainProc.WorkingSet64 / 1MB)
            $pmSamples.Add($mainProc.PrivateMemorySize64 / 1MB)
            $handleSamples.Add([double]$mainProc.HandleCount)
            $threadSamples.Add([double]$mainProc.Threads.Count)
        }
        catch { break }

        foreach ($p in [System.Diagnostics.Process]::GetProcessesByName($ProcessName)) {
            if ($p.Id -ne $mainPid -and -not $seenChildAgy.ContainsKey($p.Id)) {
                $cpu = 0.0; try { $cpu = $p.TotalProcessorTime.TotalSeconds } catch {}
                $seenChildAgy[$p.Id] = [pscustomobject]@{ Id = $p.Id; CpuSec = $cpu; CommandLine = "" }
                try {
                    $cim = Get-CimInstance Win32_Process -Filter "ProcessId = $($p.Id)" -ErrorAction SilentlyContinue
                    if ($cim) { $seenChildAgy[$p.Id].CommandLine = [string]$cim.CommandLine }
                } catch {}
            }
            elseif ($p.Id -ne $mainPid -and $seenChildAgy.ContainsKey($p.Id)) {
                try {
                    $c = $p.TotalProcessorTime.TotalSeconds
                    if ($c -gt $seenChildAgy[$p.Id].CpuSec) { $seenChildAgy[$p.Id].CpuSec = $c }
                } catch {}
            }
        }

        foreach ($ps in [System.Diagnostics.Process]::GetProcessesByName("powershell")) {
            if (-not $seenPowerShell.ContainsKey($ps.Id)) {
                $parentPid = 0
                try {
                    $cim = Get-CimInstance Win32_Process -Filter "ProcessId = $($ps.Id)" -ErrorAction SilentlyContinue
                    if ($cim) { $parentPid = [int]$cim.ParentProcessId }
                } catch {}
                $cpu = 0.0; try { $cpu = $ps.TotalProcessorTime.TotalSeconds } catch {}
                $seenPowerShell[$ps.Id] = [pscustomobject]@{ Id = $ps.Id; ParentPid = $parentPid; CpuSec = $cpu }
            }
            else {
                try {
                    $c = $ps.TotalProcessorTime.TotalSeconds
                    if ($c -gt $seenPowerShell[$ps.Id].CpuSec) { $seenPowerShell[$ps.Id].CpuSec = $c }
                } catch {}
            }
        }

        Start-Sleep -Milliseconds $SampleMs
    }

    $sw.Stop()
    $elapsed = [Math]::Max(0.1, $sw.Elapsed.TotalSeconds)
    $mainProc.Refresh()
    $mainCpuEnd = $mainProc.TotalProcessorTime.TotalSeconds
    $mainCpuDelta = $mainCpuEnd - $mainCpuStart
    $sysEnd = [PerfNative]::ReadSystemTimes()

    $idleDelta = $sysEnd[0] - $sysStart[0]
    $kernDelta = $sysEnd[1] - $sysStart[1]
    $userDelta = $sysEnd[2] - $sysStart[2]
    $totalSys = $kernDelta + $userDelta
    $sysCpuPct = if ($totalSys -gt 0) { (1.0 - ($idleDelta / $totalSys)) * 100.0 } else { 0.0 }

    $psChildren = @($seenPowerShell.Values | Where-Object { $_.ParentPid -eq $mainPid })
    $psChildCpu = ($psChildren | Measure-Object -Property CpuSec -Sum).Sum
    if ($null -eq $psChildCpu) { $psChildCpu = 0.0 }

    $hookSpawns = @($seenChildAgy.Values)
    $hookCpu = ($hookSpawns | Measure-Object -Property CpuSec -Sum).Sum
    if ($null -eq $hookCpu) { $hookCpu = 0.0 }

    $hooksAfter = if (Test-Path -LiteralPath $hooksLog) { (Get-Content -LiteralPath $hooksLog | Measure-Object -Line).Lines } else { 0 }
    $power = New-Object PerfNative+SYSTEM_POWER_STATUS
    [PerfNative]::GetSystemPowerStatus([ref]$power) | Out-Null
    $memDetail = [PerfNative]::DescribeMemory($mainPid)

    return [pscustomobject]@{
        Run = $RunIndex
        Scenario = $Scenario
        Timestamp = (Get-Date).ToString("o")
        ElapsedSeconds = [Math]::Round($elapsed, 2)
        MainPid = $mainPid
        Arch = $arch
        ExePath = $exePath
        Cores = [Environment]::ProcessorCount
        MainCpuSeconds = [Math]::Round($mainCpuDelta, 3)
        MainCorePct = [Math]::Round(($mainCpuDelta / $elapsed) * 100.0, 2)
        MainTotalCpuPct = [Math]::Round(($mainCpuDelta / $elapsed / [Environment]::ProcessorCount) * 100.0, 2)
        SystemCpuPct = [Math]::Round($sysCpuPct, 2)
        WorkingSetMedianMB = [Math]::Round((Get-Median $wsSamples.ToArray()), 1)
        WorkingSetMaxMB = [Math]::Round(($wsSamples | Measure-Object -Maximum).Maximum, 1)
        PrivateMemoryMedianMB = [Math]::Round((Get-Median $pmSamples.ToArray()), 1)
        PrivateMemoryMaxMB = [Math]::Round(($pmSamples | Measure-Object -Maximum).Maximum, 1)
        MemoryDetail = $memDetail
        HandlesMedian = [Math]::Round((Get-Median $handleSamples.ToArray()), 0)
        ThreadsMedian = [Math]::Round((Get-Median $threadSamples.ToArray()), 0)
        PowerShellChildCount = $psChildren.Count
        PowerShellChildCpuSeconds = [Math]::Round($psChildCpu, 3)
        HookProcessCount = $hookSpawns.Count
        HookProcessCpuSeconds = [Math]::Round($hookCpu, 3)
        HookLogLinesDelta = [Math]::Max(0, $hooksAfter - $hooksBefore)
        PowerSource = if ($power.ACLineStatus -eq 1) { "AC" } elseif ($power.ACLineStatus -eq 0) { "Battery" } else { "Unknown" }
        EnergySaver = ($power.SystemStatusFlag -eq 1)
    }
}

$results = @()
for ($i = 1; $i -le $Runs; $i++) {
    Write-Host "[$Scenario] Run $i/$Runs ($DurationSeconds s)..." -ForegroundColor Cyan
    $r = Measure-SingleRun $i
    $results += $r
    $r | Format-List
}

if ($Runs -gt 1) {
    $summary = [pscustomobject]@{
        Scenario = $Scenario
        Runs = $Runs
        MedianMainCorePct = [Math]::Round((Get-Median ($results | ForEach-Object { [double]$_.MainCorePct })), 2)
        MedianMainTotalCpuPct = [Math]::Round((Get-Median ($results | ForEach-Object { [double]$_.MainTotalCpuPct })), 2)
        MedianSystemCpuPct = [Math]::Round((Get-Median ($results | ForEach-Object { [double]$_.SystemCpuPct })), 2)
        MedianWorkingSetMB = [Math]::Round((Get-Median ($results | ForEach-Object { [double]$_.WorkingSetMedianMB })), 1)
        MedianPrivateMB = [Math]::Round((Get-Median ($results | ForEach-Object { [double]$_.PrivateMemoryMedianMB })), 1)
        MedianPowerShellChildren = [Math]::Round((Get-Median ($results | ForEach-Object { [double]$_.PowerShellChildCount })), 0)
        MedianHookSpawns = [Math]::Round((Get-Median ($results | ForEach-Object { [double]$_.HookProcessCount })), 0)
    }
    Write-Host "=== MEDIAN SUMMARY ===" -ForegroundColor Green
    $summary | Format-List
}

if ($OutJson) {
    $dir = Split-Path $OutJson -Parent
    if ($dir -and -not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    $results | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $OutJson -Encoding UTF8
}
