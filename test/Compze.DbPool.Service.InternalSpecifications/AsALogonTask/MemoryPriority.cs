namespace Compze.DbPool.Service.InternalSpecifications.AsALogonTask;

///<summary>Windows' memory priorities of a process's pages, <c>MEMORY_PRIORITY_VERY_LOW</c> to <c>MEMORY_PRIORITY_NORMAL</c>.</summary>
enum MemoryPriority
{
   VeryLow = 1,
   Low = 2,
   Medium = 3,
   BelowNormal = 4,
   Normal = 5
}
