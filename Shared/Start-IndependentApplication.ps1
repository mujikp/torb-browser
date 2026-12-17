param(
    [Parameter(Mandatory=$true)][string]$ExecutablePath,
    [string]$Arguments = '',
    [switch]$StartHidden
)
$ErrorActionPreference = 'Stop'
$executable = (Get-Item -LiteralPath $ExecutablePath -ErrorAction Stop).FullName
if ([IO.Path]::GetExtension($executable) -ne '.exe') { throw 'An application executable is required.' }
$processName = [IO.Path]::GetFileName($executable)
$sessionId = [Diagnostics.Process]::GetCurrentProcess().SessionId

if (-not ('ConvenienceAppProcess' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class ConvenienceAppProcess {
    [DllImport("kernel32.dll", SetLastError=true)]
    public static extern bool IsProcessInJob(IntPtr process, IntPtr job, out bool inJob);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    public static extern IntPtr FindWindow(string className, string caption);
    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll", SetLastError=true)]
    public static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
}
'@
}

$mutexName = 'Local\ConvenienceApps.Launch.' + [IO.Path]::GetFileNameWithoutExtension($executable)
$launchMutex = [Threading.Mutex]::new($false, $mutexName)
$ownsLaunch = $false
try {
    try { $ownsLaunch = $launchMutex.WaitOne(10000) } catch [Threading.AbandonedMutexException] { $ownsLaunch = $true }
    if (!$ownsLaunch) { throw 'Another launch is in progress.' }
    $escapedName = $processName.Replace("'", "''")
    $resident = @(Get-CimInstance Win32_Process -Filter "name='$escapedName'" | Where-Object {
        $_.SessionId -eq $sessionId -and $_.ExecutablePath -eq $executable
    })
    if ($resident.Count -gt 1) { throw 'Multiple matching processes exist; no process was stopped.' }
    $reused = $resident.Count -eq 1
    if ($reused) { $residentId = [int]$resident[0].ProcessId }
    else {
        $startup = New-CimInstance -ClassName Win32_ProcessStartup -ClientOnly -Property @{
            ShowWindow = [uint16]$(if ($StartHidden) { 0 } else { 1 })
            WinstationDesktop = 'WinSta0\Default'
        }
        $command = '"' + $executable + '"'
        if ($Arguments.Length -gt 0) { $command += ' ' + $Arguments }
        $created = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{
            CommandLine = $command
            CurrentDirectory = (Split-Path -Parent $executable)
            ProcessStartupInformation = $startup
        }
        if ($created.ReturnValue -ne 0) { throw "Independent launch failed: $($created.ReturnValue)" }
        $residentId = [int]$created.ProcessId
    }
    $process = Get-Process -Id $residentId -ErrorAction Stop
    $inJob = $true
    if (![ConvenienceAppProcess]::IsProcessInJob($process.Handle, [IntPtr]::Zero, [ref]$inJob)) {
        throw 'Could not verify the launched process.'
    }
    if ($inJob) { throw 'The process belongs to a launcher job; no process was stopped.' }
    [pscustomobject]@{ ProcessId = $residentId; InJob = $false; Reused = $reused; ExecutablePath = $executable }
} finally {
    if ($ownsLaunch) { $launchMutex.ReleaseMutex() }
    $launchMutex.Dispose()
}
