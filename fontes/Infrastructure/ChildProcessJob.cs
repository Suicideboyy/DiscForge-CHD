
/// <summary>
/// Assigns native helper processes to a Windows Job Object with
/// KILL_ON_JOB_CLOSE so abrupt application termination cannot leave
/// abandoned converter processes running.
/// </summary>
static class ChildProcessJob
{
    const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;
    const int JobObjectExtendedLimitInformation = 9;
    static readonly object Gate = new();
    static IntPtr jobHandle = IntPtr.Zero;
    static bool jobUnavailable;

    [StructLayout(LayoutKind.Sequential)]
    struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateJobObjectW(IntPtr attributes, string name);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetInformationJobObject(IntPtr job, int infoClass,
        ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION info, uint length);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool TerminateJobObject(IntPtr job, uint exitCode);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);

    /// <summary>Per-invocation job so Stop Now can terminate the helper and any
    /// descendants even if the direct helper process already exited.</summary>
    public sealed class Invocation : IDisposable
    {
        IntPtr handle;

        Invocation(IntPtr handle) { this.handle = handle; }

        public static Invocation Create()
        {
            try
            {
                IntPtr created = CreateJobObjectW(IntPtr.Zero, null);
                if (created == IntPtr.Zero) return null;
                var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
                if (!SetInformationJobObject(created, JobObjectExtendedLimitInformation, ref info,
                    (uint)Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>()))
                {
                    CloseHandle(created);
                    return null;
                }
                return new Invocation(created);
            }
            catch (Exception) { return null; }
        }

        public bool Assign(Process process)
        {
            if (process == null || handle == IntPtr.Zero) return false;
            try
            {
                return AssignProcessToJobObject(handle, process.Handle);
            }
            catch (Exception) { return false; }
        }

        public void Terminate()
        {
            IntPtr current = handle;
            if (current == IntPtr.Zero) return;
            try { TerminateJobObject(current, 0); } catch (Exception) { }
        }

        public void Dispose()
        {
            IntPtr current = handle;
            handle = IntPtr.Zero;
            if (current != IntPtr.Zero)
            {
                try { CloseHandle(current); } catch (Exception) { }
            }
        }
    }

    public static bool Assign(Process process)
    {
        if (process == null) return false;
        try
        {
            if (process.HasExited) return false;
        }
        catch (Exception) { return false; }
        lock (Gate)
        {
            if (jobUnavailable) return false;
            try
            {
                if (jobHandle == IntPtr.Zero)
                {
                    IntPtr created = CreateJobObjectW(IntPtr.Zero, null);
                    if (created == IntPtr.Zero) { jobUnavailable = true; return false; }
                    var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                    info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
                    if (!SetInformationJobObject(created, JobObjectExtendedLimitInformation, ref info,
                        (uint)Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>()))
                    {
                        CloseHandle(created);
                        jobUnavailable = true;
                        return false;
                    }
                    jobHandle = created;
                }
                return AssignProcessToJobObject(jobHandle, process.Handle);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
