# NOTE: Scripts that make changes should NOT log everything they do. They should only write output if something goes wrong.
function C-Measure-SqlServerCost {
    <#
    .SYNOPSIS
    What a command, such as a run of a test suite, costs a SQL Server instance: how long it ran, the instance's logins, its
    processor time, and the DbPool service's looks for sessions holding locks in a returned database

    .DESCRIPTION
    Reads the instance's counters before and after it runs the command, and returns the differences. They are the whole
    instance's: what else it did meanwhile counts too, so a measurement is as rough as the instance is busy with other work.

    - Logins: SQL Server's Logins/sec counter, a running total, in sys.dm_os_performance_counters.
    - Processor time: that of the sqlservr processes, by the operating system, on the machine of -Session, else this one.
    - Looks: the executions of the DbPool service's query that lists the sessions holding locks in a database, and their
      processor time, by sys.dm_exec_query_stats. A plan the instance evicts from its cache meanwhile takes its numbers with it.

    The command's output goes to the host.

    .PARAMETER Command
    What to measure, such as a run of a test suite.

    .PARAMETER MasterConnectionString
    A connection string to the instance whose login may read its server state: the DbPool service's master connection string,
    by default the one the environment variable COMPOSABLE_MSSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING holds.

    .PARAMETER Session
    An open PowerShell remoting session on the instance's machine, for the processor time of its sqlservr: without it, this
    machine's. The caller opens and closes the session.

    .EXAMPLE
    ssh threadripper 'Import-Module C:/Dev/AgentTMP/runs/Compze.DbPool/<branch>/DevScripts/Compze.DbPool.psm1 -DisableNameChecking -ErrorAction Stop; C-Measure-SqlServerCost { sqlcmd -S localhost -E -Q "SELECT 1" } -MasterConnectionString "Data Source=localhost;Initial Catalog=master;Integrated Security=true;TrustServerCertificate=true"'
    Use the prepared DbPool checkout from the running-on-threadripper skill in place of <branch>.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][scriptblock]$Command,
        [string]$MasterConnectionString = $env:COMPOSABLE_MSSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING,
        [System.Management.Automation.Runspaces.PSSession]$Session
    )

    if (-not $MasterConnectionString) { throw 'Give -MasterConnectionString, or set COMPOSABLE_MSSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING.' }

    $before = Read-SqlServerCounters $MasterConnectionString $Session
    $ran = [System.Diagnostics.Stopwatch]::StartNew()
    & $Command | Out-Host
    $ran.Stop()
    $after = Read-SqlServerCounters $MasterConnectionString $Session

    [pscustomobject]@{
        Duration              = $ran.Elapsed
        Logins                = $after.Logins - $before.Logins
        SqlServerProcessorTime = $after.ProcessorTime - $before.ProcessorTime
        Looks                 = $after.Looks - $before.Looks
        LooksProcessorTime    = [timespan]::FromTicks(($after.LooksWorkerMicroseconds - $before.LooksWorkerMicroseconds) * 10)
    }
}

# The running totals C-Measure-SqlServerCost takes the differences of.
function Read-SqlServerCounters([string]$MasterConnectionString, [System.Management.Automation.Runspaces.PSSession]$Session) {
    # The text the service's look runs, split so that this query's own text doesn't match it.
    $sql = @"
SELECT (SELECT cntr_value FROM sys.dm_os_performance_counters WHERE counter_name = 'Logins/sec' AND object_name LIKE '%General Statistics%'),
       COALESCE(SUM(stats.execution_count), 0),
       COALESCE(SUM(stats.total_worker_time), 0)
FROM sys.dm_exec_query_stats stats CROSS APPLY sys.dm_exec_sql_text(stats.sql_handle) query
WHERE query.text LIKE '%INSERT INTO @holding SELECT DISTINCT ' + 'locks.request_session_id%'
"@
    $connection = [System.Data.SqlClient.SqlConnection]::new($MasterConnectionString)
    try {
        $connection.Open()
        $command = $connection.CreateCommand()
        $command.CommandText = $sql
        $reader = $command.ExecuteReader()
        $null = $reader.Read()
        $logins = [long]$reader.GetValue(0)
        $looks = [long]$reader.GetValue(1)
        $looksWorkerMicroseconds = [long]$reader.GetValue(2)
        $reader.Dispose()
    } finally {
        $connection.Dispose()
    }

    # In ticks: a TimeSpan comes back from a remoting session as a deserialized copy.
    $readProcessorTicks = {
        $ticks = [long]0
        foreach ($process in Get-Process sqlservr) { $ticks += $process.TotalProcessorTime.Ticks }
        $ticks
    }
    $processorTicks = if ($Session) { Invoke-Command -Session $Session -ScriptBlock $readProcessorTicks } else { & $readProcessorTicks }

    [pscustomobject]@{
        Logins                  = $logins
        ProcessorTime           = [timespan]::FromTicks([long]$processorTicks)
        Looks                   = $looks
        LooksWorkerMicroseconds = $looksWorkerMicroseconds
    }
}
