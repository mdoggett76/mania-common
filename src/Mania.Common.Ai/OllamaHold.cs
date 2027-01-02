using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Mania.Common.Ai;

/// <summary>
/// What keeps the shared Ollama running until the last Mania program that uses it has closed, however it closed. It is a
/// Windows job object with a name, which every one of them holds open and the Ollama any of them starts is put into.
/// Windows itself stops what is in the job when the last program lets go of it, so there is no list of programs to
/// keep, a crash leaves nothing behind, and it makes no difference which of them runs as administrator.
/// On other systems there are no jobs, and nothing is held.
/// </summary>
internal sealed class OllamaHold : IDisposable
{
    private readonly JobHandle? _job;

    private OllamaHold(JobHandle? job) => _job = job;

    /// <summary>The name of the job for the Ollama in a folder. Part of the suite contract: every version must make the same one.</summary>
    internal static string NameFor(string folder)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)).ToUpperInvariant();
        return @"Local\Mania.Ollama." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(full)))[..16];
    }

    /// <summary>Takes hold of the Ollama in a folder, whether or not it is running yet.</summary>
    public static OllamaHold Take(string folder) => new(OperatingSystem.IsWindows() ? Open(NameFor(folder)) : null);

    /// <summary>Puts the Ollama just started under the hold. False when it can't be: then whoever started it has to stop it.</summary>
    public bool Add(Process process)
    {
        try
        {
            return _job is not null && AssignProcessToJobObject(_job, process.SafeHandle);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>True when something started by a Mania program is still running.</summary>
    public bool InUse => _job is not null
        && QueryInformationJobObject(_job, BasicAccounting, out Accounting now, Marshal.SizeOf<Accounting>(), IntPtr.Zero) && now.ActiveProcesses > 0;

    /// <summary>Stops the shared Ollama for every program, for replacing its files.</summary>
    public void StopAll()
    {
        if (_job is not null)
            TerminateJobObject(_job, 0);
    }

    /// <summary>Lets go. The last one to do so stops Ollama.</summary>
    public void Dispose() => _job?.Dispose();

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static JobHandle? Open(string name)
    {
        // This user's programs may all use it, with administrator rights or without: an object made by an administrator's
        // program would otherwise be closed to the others.
        using var me = WindowsIdentity.GetCurrent();
        if (me.User is not { } user
            || !ConvertStringSecurityDescriptorToSecurityDescriptorW($"D:(A;;GA;;;{user.Value})(A;;GA;;;SY)S:(ML;;NW;;;ME)", 1, out var descriptor, IntPtr.Zero))
            return null;
        JobHandle job;
        try
        {
            // Never inherited: a program started from this one would go on holding Ollama after this one had closed.
            var security = new SecurityAttributes { Length = Marshal.SizeOf<SecurityAttributes>(), Descriptor = descriptor, Inherit = 0 };
            job = CreateJobObjectW(ref security, name);
        }
        finally
        {
            LocalFree(descriptor);
        }
        var limits = new ExtendedLimits { Basic = { LimitFlags = KillOnJobClose } };
        if (!job.IsInvalid && SetInformationJobObject(job, ExtendedLimitInformation, ref limits, Marshal.SizeOf<ExtendedLimits>()))
            return job;
        job.Dispose();
        return null;
    }

    private sealed class JobHandle() : SafeHandleZeroOrMinusOneIsInvalid(true)
    {
        protected override bool ReleaseHandle() => CloseHandle(handle);
    }

    private const int BasicAccounting = 1, ExtendedLimitInformation = 9;
    private const uint KillOnJobClose = 0x2000;

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public int Length;
        public IntPtr Descriptor;
        public int Inherit;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Accounting
    {
        public long UserTime, KernelTime, PeriodUserTime, PeriodKernelTime;
        public uint PageFaults, TotalProcesses, ActiveProcesses, TerminatedProcesses;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long ProcessTime, JobTime;
        public uint LimitFlags;
        public nuint MinimumWorkingSet, MaximumWorkingSet;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public BasicLimits Basic;
        public ulong Reads, Writes, Others, ReadBytes, WrittenBytes, OtherBytes;
        public nuint ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern JobHandle CreateJobObjectW(ref SecurityAttributes security, string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(JobHandle job, int kind, ref ExtendedLimits limits, int length);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryInformationJobObject(JobHandle job, int kind, out Accounting accounting, int length, IntPtr returned);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(JobHandle job, SafeProcessHandle process);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateJobObject(JobHandle job, uint exitCode);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string text, uint revision, out IntPtr descriptor, IntPtr size);
}
