
static class MachineInfo
{
    public static readonly int LogicalProcessors = DetectProcessors();
    public static readonly long TotalPhysicalMemoryBytes = DetectRamBytes();

    static long DetectRamBytes()
    {
        try
        {
            var status = new MemoryStatusEx();
            status.Length = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MemoryStatusEx>();
            if (GlobalMemoryStatusEx(ref status) && status.TotalPhys > 0)
                return (long)status.TotalPhys;
        }
        catch (Exception) { }
        try
        {
            long total = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
            if (total > 0) return total;
        }
        catch (Exception) { }
        return 0;
    }

    static int DetectProcessors()
    {
        try
        {
            uint count = GetActiveProcessorCount(0xffff);
            if (count > 0 && count <= Int32.MaxValue)
            {
                return (int)count;
            }
        }
        catch (EntryPointNotFoundException)
        {
            // Windows sem a API de grupos de processadores.
        }

        return Math.Max(1, Environment.ProcessorCount);
    }

    [DllImport("kernel32.dll")]
    static extern uint GetActiveProcessorCount(ushort groupNumber);

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);
}
