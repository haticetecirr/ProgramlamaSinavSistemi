using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ProgLab.Runner.Execution;

/// <summary>
/// Windows Job Object ile sınırlı çalıştırma (Tasarım 15.6):
/// süreç askıda başlatılır, job'a alınır, sonra devam ettirilir; böylece sınırların dışında tek komut bile çalışmaz.
/// Sınırlar: süreç başına bellek (JOB_OBJECT_LIMIT_PROCESS_MEMORY), CPU süresi, aktif süreç sayısı,
/// job kapanınca tüm süreçlerin öldürülmesi ve çökme penceresi açılmadan sonlanma.
/// Duvar saati aşımında tüm job sonlandırılır.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsJobSandbox : IProcessSandbox
{
    // Kalıtılabilir boru uçları ile CreateProcess arasında başka bir çalıştırmanın araya girmesini önler.
    private static readonly Lock CreateProcessLock = new();

    static WindowsJobSandbox()
    {
        // Eksik DLL veya çökme durumunda ekrana diyalog çıkmasın; çocuk süreçler bu kipi devralır.
        Native.SetErrorMode(Native.GetErrorMode() | Native.SEM_FAILCRITICALERRORS | Native.SEM_NOGPFAULTERRORBOX | Native.SEM_NOOPENFILEERRORBOX);
    }

    public Task<ExecutionResult> RunAsync(SandboxRequest request, ExecutionLimits limits, CancellationToken cancellationToken = default) =>
        Task.Run(() => Run(request, limits, cancellationToken), cancellationToken);

    private static ExecutionResult Run(SandboxRequest request, ExecutionLimits limits, CancellationToken cancellationToken)
    {
        using var job = Native.CreateJobObject(IntPtr.Zero, null);
        if (job.IsInvalid) throw new Win32Exception("CreateJobObject");

        var cpuLimitTicks = (long)(limits.TimeLimitMs + limits.WallClockGraceMs) * 10_000;
        var info = new Native.JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            BasicLimitInformation = new Native.JOBOBJECT_BASIC_LIMIT_INFORMATION
            {
                LimitFlags = Native.JOB_OBJECT_LIMIT_PROCESS_MEMORY | Native.JOB_OBJECT_LIMIT_PROCESS_TIME |
                             Native.JOB_OBJECT_LIMIT_ACTIVE_PROCESS | Native.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE |
                             Native.JOB_OBJECT_LIMIT_DIE_ON_UNHANDLED_EXCEPTION,
                PerProcessUserTimeLimit = cpuLimitTicks,
                ActiveProcessLimit = (uint)limits.MaxProcesses,
            },
            ProcessMemoryLimit = (UIntPtr)((ulong)limits.MemoryLimitKb * 1024),
        };
        if (!Native.SetInformationJobObject(job, Native.JobObjectExtendedLimitInformation, ref info, Marshal.SizeOf(info)))
            throw new Win32Exception("SetInformationJobObject");

        // Bellek ve CPU sınırı aşımları job'un tamamlama portuna mesaj olarak gelir.
        using var port = Native.CreateIoCompletionPort(new IntPtr(-1), IntPtr.Zero, UIntPtr.Zero, 1);
        if (port.IsInvalid) throw new Win32Exception("CreateIoCompletionPort");
        var association = new Native.JOBOBJECT_ASSOCIATE_COMPLETION_PORT { CompletionKey = IntPtr.Zero, CompletionPort = port.DangerousGetHandle() };
        if (!Native.SetInformationJobObject(job, Native.JobObjectAssociateCompletionPortInformation, ref association, Marshal.SizeOf(association)))
            throw new Win32Exception("SetInformationJobObject(port)");

        var (process, stdin, stdout, stderr) = Start(request, job);
        using var processHandle = process;
        var stopwatch = Stopwatch.StartNew();

        var outputExceeded = false;
        var writer = BoundedReader.WriteAndCloseAsync(stdin, request.StandardInput);
        var outReader = BoundedReader.ReadAsync(stdout, limits.MaxOutputBytes, () =>
        {
            outputExceeded = true;
            Native.TerminateJobObject(job, 1);
        });
        var errReader = BoundedReader.ReadAsync(stderr, ExecutionLimits.MaxErrorBytes, null);

        var timedOut = false;
        using (var exited = new ProcessWaitHandle(processHandle))
        {
            var wallLimit = limits.TimeLimitMs + limits.WallClockGraceMs;
            var signaled = WaitHandle.WaitAny([exited, cancellationToken.WaitHandle], wallLimit);
            if (signaled != 0)
            {
                timedOut = signaled == WaitHandle.WaitTimeout;
                Native.TerminateJobObject(job, 1);
                exited.WaitOne(5_000);
            }
        }

        stopwatch.Stop();
        Native.GetExitCodeProcess(processHandle, out var exitCode);

        var memoryExceeded = false;
        foreach (var message in DrainMessages(port))
        {
            if (message == Native.JOB_OBJECT_MSG_PROCESS_MEMORY_LIMIT) memoryExceeded = true;
            if (message == Native.JOB_OBJECT_MSG_END_OF_PROCESS_TIME) timedOut = true;
        }

        long? peakKb = null;
        if (Native.QueryInformationJobObject(job, Native.JobObjectExtendedLimitInformation, out var used, Marshal.SizeOf<Native.JOBOBJECT_EXTENDED_LIMIT_INFORMATION>(), IntPtr.Zero))
        {
            peakKb = (long)(used.PeakProcessMemoryUsed.ToUInt64() / 1024);
        }

        // Job kapanınca (KILL_ON_JOB_CLOSE) geride kalan her şey ölür, borular kapanır.
        Native.TerminateJobObject(job, 1);
        var streamsDone = Task.WaitAll([writer, outReader, errReader], 5_000);
        if (!streamsDone)
        {
            stdout.Dispose();
            stderr.Dispose();
        }

        cancellationToken.ThrowIfCancellationRequested();

        return new ExecutionResult(
            unchecked((int)exitCode),
            outReader.IsCompletedSuccessfully ? outReader.Result : [],
            errReader.IsCompletedSuccessfully ? errReader.Result : [],
            stopwatch.Elapsed.TotalMilliseconds,
            peakKb,
            timedOut || stopwatch.Elapsed.TotalMilliseconds > limits.TimeLimitMs,
            memoryExceeded,
            outputExceeded);
    }

    private static IEnumerable<uint> DrainMessages(Native.SafeKernelHandle port)
    {
        // Mesajlar süreç bittikten hemen sonra gelir; "aktif süreç kalmadı" mesajına kadar kısa süre bekle.
        var deadline = Environment.TickCount64 + 500;
        while (true)
        {
            var wait = (uint)Math.Max(0, deadline - Environment.TickCount64);
            if (!Native.GetQueuedCompletionStatus(port, out var message, out _, out _, wait)) yield break;
            yield return message;
            if (message == Native.JOB_OBJECT_MSG_ACTIVE_PROCESS_ZERO) yield break;
        }
    }

    private static (Native.SafeKernelHandle Process, Stream Stdin, Stream Stdout, Stream Stderr) Start(SandboxRequest request, Native.SafeKernelHandle job)
    {
        var commandLine = BuildCommandLine(request.ExecutablePath, request.Arguments);
        var environment = BuildEnvironment(request);

        lock (CreateProcessLock)
        {
            CreatePipe(out var stdinRead, out var stdinWrite, childEnd: 0);
            CreatePipe(out var stdoutRead, out var stdoutWrite, childEnd: 1);
            CreatePipe(out var stderrRead, out var stderrWrite, childEnd: 1);

            var handles = new[] { stdinRead.DangerousGetHandle(), stdoutWrite.DangerousGetHandle(), stderrWrite.DangerousGetHandle() };
            var handlesPin = GCHandle.Alloc(handles, GCHandleType.Pinned);
            var commandLinePtr = Marshal.StringToHGlobalUni(commandLine);
            var environmentPtr = Marshal.StringToHGlobalUni(environment);
            var attributeList = IntPtr.Zero;
            try
            {
                // Çocuk sürece yalnızca bu üç boru ucu geçer; sunucunun diğer açık tutamaçları geçmez.
                var size = IntPtr.Zero;
                Native.InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
                attributeList = Marshal.AllocHGlobal(size);
                if (!Native.InitializeProcThreadAttributeList(attributeList, 1, 0, ref size))
                    throw new Win32Exception("InitializeProcThreadAttributeList");
                if (!Native.UpdateProcThreadAttribute(attributeList, 0, Native.PROC_THREAD_ATTRIBUTE_HANDLE_LIST,
                        handlesPin.AddrOfPinnedObject(), (IntPtr)(IntPtr.Size * handles.Length), IntPtr.Zero, IntPtr.Zero))
                    throw new Win32Exception("UpdateProcThreadAttribute");

                var startup = new Native.STARTUPINFOEX();
                startup.StartupInfo.cb = Marshal.SizeOf<Native.STARTUPINFOEX>();
                startup.StartupInfo.dwFlags = Native.STARTF_USESTDHANDLES;
                startup.StartupInfo.hStdInput = handles[0];
                startup.StartupInfo.hStdOutput = handles[1];
                startup.StartupInfo.hStdError = handles[2];
                startup.lpAttributeList = attributeList;

                const uint flags = Native.CREATE_SUSPENDED | Native.DETACHED_PROCESS | Native.CREATE_UNICODE_ENVIRONMENT |
                                   Native.EXTENDED_STARTUPINFO_PRESENT;
                if (!Native.CreateProcess(null, commandLinePtr, IntPtr.Zero, IntPtr.Zero, true, flags, environmentPtr,
                        request.WorkingDirectory, ref startup, out var pi))
                    throw new Win32Exception($"CreateProcess({request.ExecutablePath})");

                var process = new Native.SafeKernelHandle(pi.hProcess, ownsHandle: true);
                using var thread = new Native.SafeKernelHandle(pi.hThread, ownsHandle: true);
                if (!Native.AssignProcessToJobObject(job, process))
                {
                    var error = new Win32Exception("AssignProcessToJobObject");
                    Native.TerminateProcess(process, 1);
                    process.Dispose();
                    throw error;
                }

                Native.ResumeThread(thread);
                return (process,
                    new FileStream(stdinWrite, FileAccess.Write, 1, isAsync: false),
                    new FileStream(stdoutRead, FileAccess.Read, 1, isAsync: false),
                    new FileStream(stderrRead, FileAccess.Read, 1, isAsync: false));
            }
            finally
            {
                if (attributeList != IntPtr.Zero)
                {
                    Native.DeleteProcThreadAttributeList(attributeList);
                    Marshal.FreeHGlobal(attributeList);
                }

                Marshal.FreeHGlobal(commandLinePtr);
                Marshal.FreeHGlobal(environmentPtr);
                handlesPin.Free();
                // Çocuğun uçları ebeveynde kapatılır; böylece program bitince boru sonu (EOF) gelir.
                stdinRead.Dispose();
                stdoutWrite.Dispose();
                stderrWrite.Dispose();
            }
        }
    }

    /// <param name="childEnd">0: çocuk okur (stdin), 1: çocuk yazar (stdout/stderr).</param>
    private static void CreatePipe(out SafeFileHandle read, out SafeFileHandle write, int childEnd)
    {
        var attributes = new Native.SECURITY_ATTRIBUTES { nLength = Marshal.SizeOf<Native.SECURITY_ATTRIBUTES>(), bInheritHandle = true };
        if (!Native.CreatePipe(out read, out write, ref attributes, 0)) throw new Win32Exception("CreatePipe");
        var parentEnd = childEnd == 0 ? write : read;
        Native.SetHandleInformation(parentEnd, Native.HANDLE_FLAG_INHERIT, 0);
    }

    /// <summary>Sunucunun ortam değişkenleri (bağlantı dizesi gibi) programa geçmez; yalnızca zorunlu olanlar verilir.</summary>
    private static string BuildEnvironment(SandboxRequest request)
    {
        var systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows";
        var path = Path.Combine(systemRoot, "System32");
        if (request.ExtraPathDirectory is not null) path = request.ExtraPathDirectory + ";" + path;

        var variables = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["PATH"] = path,
            ["SystemRoot"] = systemRoot,
            ["TEMP"] = request.WorkingDirectory,
            ["TMP"] = request.WorkingDirectory,
        };
        var sb = new StringBuilder();
        foreach (var (key, value) in variables) sb.Append(key).Append('=').Append(value).Append('\0');
        sb.Append('\0');
        return sb.ToString();
    }

    /// <summary>Windows komut satırı tırnaklama kuralları (CommandLineToArgvW ile uyumlu).</summary>
    internal static string BuildCommandLine(string executable, IReadOnlyList<string> arguments)
    {
        var sb = new StringBuilder();
        AppendQuoted(sb, executable);
        foreach (var argument in arguments)
        {
            sb.Append(' ');
            AppendQuoted(sb, argument);
        }

        return sb.ToString();
    }

    private static void AppendQuoted(StringBuilder sb, string value)
    {
        if (value.Length > 0 && value.IndexOfAny([' ', '\t', '"']) < 0)
        {
            sb.Append(value);
            return;
        }

        sb.Append('"');
        var backslashes = 0;
        foreach (var c in value)
        {
            if (c == '\\') { backslashes++; continue; }
            if (c == '"') sb.Append('\\', backslashes * 2 + 1);
            else sb.Append('\\', backslashes);
            backslashes = 0;
            sb.Append(c);
        }

        sb.Append('\\', backslashes * 2).Append('"');
    }

    /// <summary>Süreç tutamacını beklenebilir yapar; tutamacın sahibi değildir.</summary>
    private sealed class ProcessWaitHandle : WaitHandle
    {
        public ProcessWaitHandle(SafeHandle process) => SafeWaitHandle = new SafeWaitHandle(process.DangerousGetHandle(), ownsHandle: false);
    }

    private sealed class Win32Exception(string operation)
        : System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError(), $"{operation} başarısız");

    [SupportedOSPlatform("windows")]
    private static class Native
    {
        public const uint SEM_FAILCRITICALERRORS = 0x0001, SEM_NOGPFAULTERRORBOX = 0x0002, SEM_NOOPENFILEERRORBOX = 0x8000;
        public const uint JOB_OBJECT_LIMIT_PROCESS_TIME = 0x2, JOB_OBJECT_LIMIT_ACTIVE_PROCESS = 0x8,
            JOB_OBJECT_LIMIT_PROCESS_MEMORY = 0x100, JOB_OBJECT_LIMIT_DIE_ON_UNHANDLED_EXCEPTION = 0x400,
            JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;
        public const int JobObjectAssociateCompletionPortInformation = 7, JobObjectExtendedLimitInformation = 9;
        public const uint JOB_OBJECT_MSG_END_OF_PROCESS_TIME = 2, JOB_OBJECT_MSG_ACTIVE_PROCESS_ZERO = 4,
            JOB_OBJECT_MSG_PROCESS_MEMORY_LIMIT = 9;
        public const uint CREATE_SUSPENDED = 0x4, DETACHED_PROCESS = 0x8, CREATE_UNICODE_ENVIRONMENT = 0x400,
            EXTENDED_STARTUPINFO_PRESENT = 0x80000;
        public const int STARTF_USESTDHANDLES = 0x100;
        public const uint HANDLE_FLAG_INHERIT = 1;
        public static readonly IntPtr PROC_THREAD_ATTRIBUTE_HANDLE_LIST = 0x20002;

        public sealed class SafeKernelHandle : SafeHandleZeroOrMinusOneIsInvalid
        {
            public SafeKernelHandle() : base(true) { }
            public SafeKernelHandle(IntPtr handle, bool ownsHandle) : base(ownsHandle) => SetHandle(handle);
            protected override bool ReleaseHandle() => CloseHandle(handle);
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct JOBOBJECT_BASIC_LIMIT_INFORMATION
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
        public struct IO_COUNTERS
        {
            public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct JOBOBJECT_ASSOCIATE_COMPLETION_PORT
        {
            public IntPtr CompletionKey;
            public IntPtr CompletionPort;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SECURITY_ATTRIBUTES
        {
            public int nLength;
            public IntPtr lpSecurityDescriptor;
            [MarshalAs(UnmanagedType.Bool)] public bool bInheritHandle;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct STARTUPINFO
        {
            public int cb;
            public IntPtr lpReserved, lpDesktop, lpTitle;
            public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
            public short wShowWindow, cbReserved2;
            public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct STARTUPINFOEX
        {
            public STARTUPINFO StartupInfo;
            public IntPtr lpAttributeList;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROCESS_INFORMATION
        {
            public IntPtr hProcess, hThread;
            public int dwProcessId, dwThreadId;
        }

        [DllImport("kernel32.dll")] public static extern uint GetErrorMode();
        [DllImport("kernel32.dll")] public static extern uint SetErrorMode(uint mode);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern SafeKernelHandle CreateJobObject(IntPtr attributes, string? name);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetInformationJobObject(SafeKernelHandle job, int infoClass, ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION info, int length);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetInformationJobObject(SafeKernelHandle job, int infoClass, ref JOBOBJECT_ASSOCIATE_COMPLETION_PORT info, int length);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool QueryInformationJobObject(SafeKernelHandle job, int infoClass, out JOBOBJECT_EXTENDED_LIMIT_INFORMATION info, int length, IntPtr returnLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool AssignProcessToJobObject(SafeKernelHandle job, SafeKernelHandle process);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool TerminateJobObject(SafeKernelHandle job, uint exitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern SafeKernelHandle CreateIoCompletionPort(IntPtr fileHandle, IntPtr existingPort, UIntPtr key, uint threads);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetQueuedCompletionStatus(SafeKernelHandle port, out uint bytes, out UIntPtr key, out IntPtr overlapped, uint milliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, ref SECURITY_ATTRIBUTES attributes, int size);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetHandleInformation(SafeHandle handle, uint mask, uint flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, IntPtr attribute, IntPtr value, IntPtr size, IntPtr previous, IntPtr returnSize);

        [DllImport("kernel32.dll")]
        public static extern void DeleteProcThreadAttributeList(IntPtr list);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CreateProcessW")]
        public static extern bool CreateProcess(string? applicationName, IntPtr commandLine, IntPtr processAttributes, IntPtr threadAttributes,
            bool inheritHandles, uint creationFlags, IntPtr environment, string currentDirectory, ref STARTUPINFOEX startupInfo, out PROCESS_INFORMATION processInformation);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint ResumeThread(SafeKernelHandle thread);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool TerminateProcess(SafeKernelHandle process, uint exitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetExitCodeProcess(SafeKernelHandle process, out uint exitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr handle);
    }
}
