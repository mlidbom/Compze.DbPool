using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Compze.DbPool.Service.InternalSpecifications.AsALogonTask;

///<summary>How Windows ranks a process against the others: for the processor, for memory, and for the disk. A process started from a console<br/>
/// is normal for each; Task Scheduler starts a task's process lower, unless the task names its priority.</summary>
sealed partial class PrioritiesOfAProcess
{
   PrioritiesOfAProcess(ProcessPriorityClass processor, MemoryPriority memory, DiskPriority disk)
   {
      Processor = processor;
      Memory = memory;
      Disk = disk;
   }

   ///<summary>The priority class of the process's threads, which the processor runs first the higher it is.</summary>
   public ProcessPriorityClass Processor { get; }

   ///<summary>The priority of the process's pages: when memory is wanted, Windows takes it from the pages of the lowest first.</summary>
   public MemoryPriority Memory { get; }

   ///<summary>The priority of the process's reads and writes, the reads of its pages back from the pagefile included: the disk serves<br/>
   /// those of the highest first.</summary>
   public DiskPriority Disk { get; }

   ///<summary>Whether each is normal, as for a process started from a console.</summary>
   public bool AreNormalForEach => Processor == ProcessPriorityClass.Normal && Memory == MemoryPriority.Normal && Disk == DiskPriority.Normal;

   ///<summary>The priorities of the running process with the id <paramref name="processId"/>.</summary>
   internal static PrioritiesOfAProcess Of(int processId)
   {
      using var process = Process.GetProcessById(processId);
      return new PrioritiesOfAProcess(process.PriorityClass, MemoryPriorityOf(process.SafeHandle), DiskPriorityOf(process.SafeHandle));
   }

   static MemoryPriority MemoryPriorityOf(SafeProcessHandle process) =>
      GetProcessInformation(process, ProcessMemoryPriority, out var priority, sizeof(uint))
         ? (MemoryPriority)priority
         : throw new InvalidOperationException($"GetProcessInformation failed to tell the memory priority of a process, with error {Marshal.GetLastPInvokeError()}.");

   static DiskPriority DiskPriorityOf(SafeProcessHandle process)
   {
      var status = NtQueryInformationProcess(process, ProcessIoPriority, out var priority, sizeof(uint), out _);
      return status == 0
                ? (DiskPriority)priority
                : throw new InvalidOperationException($"NtQueryInformationProcess failed to tell the I/O priority of a process, with status 0x{status:X8}.");
   }

   ///<summary><c>PROCESS_INFORMATION_CLASS.ProcessMemoryPriority</c>, whose information is a <c>MEMORY_PRIORITY_INFORMATION</c>: one 32-bit number.</summary>
   const int ProcessMemoryPriority = 0;

   ///<summary><c>PROCESSINFOCLASS.ProcessIoPriority</c> of <c>NtQueryInformationProcess</c>, whose information is an <c>IO_PRIORITY_HINT</c>.</summary>
   const int ProcessIoPriority = 33;

   [LibraryImport("kernel32.dll", SetLastError = true)]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   [return: MarshalAs(UnmanagedType.Bool)]
   private static partial bool GetProcessInformation(SafeProcessHandle process, int informationClass, out uint information, uint informationSize);

   [LibraryImport("ntdll.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int NtQueryInformationProcess(SafeProcessHandle process, int informationClass, out uint information, uint informationLength, out uint returnLength);
}
