namespace Compze.DbPool.Service.InternalSpecifications.AsALogonTask;

///<summary>Windows' priorities of a process's reads and writes, <c>IO_PRIORITY_HINT</c>.</summary>
enum DiskPriority
{
   VeryLow = 0,
   Low = 1,
   Normal = 2,
   High = 3,
   Critical = 4
}
