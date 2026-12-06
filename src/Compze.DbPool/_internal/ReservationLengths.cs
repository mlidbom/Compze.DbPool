namespace Compze.DbPool._internal;

///<summary>How long a pool's reservations last unless its creator says otherwise.</summary>
static class ReservationLengths
{
   ///<summary>65 seconds, or 10 minutes when a debugger is attached as the pool is created, so that a test stopped at a breakpoint keeps its databases.</summary>
   internal static TimeSpan Default => System.Diagnostics.Debugger.IsAttached ? TimeSpan.FromMinutes(10) : TimeSpan.FromSeconds(65);
}
