# NOTE: Scripts that make changes should NOT log everything they do. They should only write output if something goes wrong.
function C-Start-DbPoolService {
    <#
    .SYNOPSIS
    Starts this checkout's DbPool service in the background, for the tests of this machine to reserve their PostgreSQL, MySQL and SQL Server databases from

    .DESCRIPTION
    The PostgreSQL, MySQL and SQL Server tests reserve their databases from a DbPool service: the one each test project's build
    property CompzeDbPoolService names, as threadripper:7531, or the one on this machine at port 7531 without it. This starts
    one on this machine, from this checkout's build of Compze.DbPool.slnx (dotnet build Compze.DbPool.slnx first), and returns
    once it takes connections.
    C-Stop-DbPoolService stops it.

    It owns the SQL instances the master connection strings name, as the tests of this machine always found them: the
    environment variables COMPOSABLE_MSSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING, COMPOSABLE_PGSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING
    and COMPOSABLE_MYSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING, or the servers on this machine with the development credentials.
    On MySQL also the second server, for the pools that ask for the commit durability the first lacks, as the service's
    specifications find it: COMPOSABLE_MYSQL_SECOND_DATABASE_POOL_MASTER_CONNECTIONSTRING, or port 3307 of the first's machine,
    as C-Install-DelayedMySqlServer installs it, when it answers there.
    As it starts, it says in one line which they are: each one's server, and where its master connection string comes from. The
    environment may name another machine's servers, as on Magnus's machine, where they are threadripper's.
    Its configuration file and its log are in a folder of its own under $env:TEMP\Compze.DbPool.Service.

    It listens on this machine only (127.0.0.1) unless given -ListenOn, an address other machines can reach it at.

    With -PoolName it runs beside a service that owns the same SQL instances, such as threadripper's installed one, touching
    none of its databases: a pool of its own, whose databases' names start with the pool name, under a lock of its own. Give it
    a -Port of its own too, and point the tests at it with the build property, as through the environment:
    $env:CompzeDbPoolService = '127.0.0.1:7541'. Its databases stay on the instances when it stops: the next service of the
    pool resets them as it starts. C-Stop-DbPoolService -DropItsDatabases drops them instead, as C-Remove-DbPoolDatabases does.

    .PARAMETER Port
    The port the service listens at: 7531, where the tests find a service on their own machine, unless given

    .PARAMETER ListenOn
    The IP address of this machine the tests reach the service at: 127.0.0.1 unless given, which keeps the service to this
    machine. Any other has it listen on every address of the machine.

    .PARAMETER WebPagePort
    The port of the service's web pages, which show what it is doing, from http://<ListenOn>:<WebPagePort>/: none unless given.

    .PARAMETER PoolName
    The name of the service's pool of databases, rather than the one every installed service has: letters a-z, digits and
    underscores, starting with a letter. The service then runs through the program of its specifications' child processes,
    which names its pool.

    .PARAMETER WaitForADatabaseItsProcessKeeps
    With -PoolName: how many milliseconds a reservation waits for a database its process keeps connections to, while one is
    on its way back to ready, before the service lends it another, rather than the default every installed service waits: for
    a measurement of that wait.

    .PARAMETER KeepAnIdleSessionInADatabase
    With -PoolName: how many seconds the service keeps an idle session of its own in a PostgreSQL database it worked in, rather
    than the default every installed service keeps: for a measurement of that time.

    .EXAMPLE
    C-Start-DbPoolService; $env:CompzeDbPoolService = '127.0.0.1:7531'; dotnet test Compze.DbPool.slnx; C-Stop-DbPoolService

    .EXAMPLE
    C-Start-DbPoolService -Port 7541 -PoolName schema_lending; $env:CompzeDbPoolService = '127.0.0.1:7541'; dotnet test Compze.DbPool.slnx; C-Stop-DbPoolService
    #>
    [CmdletBinding()]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseApprovedVerbs', '')]
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseShouldProcessForStateChangingFunctions', '', Justification = 'Starts a development process that C-Stop-DbPoolService stops')]
    param(
        [int]$Port = 7531,
        [string]$ListenOn = '127.0.0.1',
        [Nullable[int]]$WebPagePort,
        [string]$PoolName,
        [Nullable[int]]$WaitForADatabaseItsProcessKeeps,
        [Nullable[int]]$KeepAnIdleSessionInADatabase
    )

    $service = Get-DbPoolServiceOfThisCheckout
    if (Test-Path $service.ProcessIdFile) {
        $running = Get-Process -Id (Get-Content $service.ProcessIdFile) -ErrorAction SilentlyContinue
        if ($running) { throw "This checkout's DbPool service already runs, as process $($running.Id). C-Stop-DbPoolService stops it." }
    }
    if ($null -ne $WaitForADatabaseItsProcessKeeps -and -not $PoolName) { throw "-WaitForADatabaseItsProcessKeeps needs -PoolName: only the program that names a pool sets the wait." }
    if ($null -ne $KeepAnIdleSessionInADatabase -and -not $PoolName) { throw "-KeepAnIdleSessionInADatabase needs -PoolName: only the program that names a pool sets how long." }
    if (Test-DbPoolServiceTakesConnections -Port $Port) { throw "Something listens at port $Port already, such as another DbPool service: give this one a -Port of its own." }
    $program = if ($PoolName) { $service.ProgramNamingItsPool } else { $service.Program }
    if (-not (Test-Path $program)) { throw "There is no build of the DbPool service at $($program): run dotnet build Compze.DbPool.slnx first." }

    New-Item -ItemType Directory -Force $service.Folder | Out-Null
    $instances = Get-SqlInstancesOfAServiceOfThisCheckout
    Set-DbPoolServiceConfigurationFile $service.ConfigurationFile -Instances $instances -ListenOn $ListenOn -Port $Port -WebPagePort $WebPagePort
    Write-Host "This checkout's DbPool service, at ${ListenOn}:$Port$(if ($PoolName) { ", for the pool $PoolName" }), owns $(Format-SqlInstances $instances)."
    if ($PoolName) { Set-Content $service.PoolNameFile $PoolName } else { Remove-Item $service.PoolNameFile -ErrorAction SilentlyContinue }

    # No window: a console program started without one to inherit gets a terminal window of its own here.
    $startInfo = [Diagnostics.ProcessStartInfo]::new('pwsh')
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $itsPool = if ($PoolName) { "'$PoolName' " } else { '' }
    if ($null -ne $WaitForADatabaseItsProcessKeeps) { $itsPool += "--wait-for-a-database-its-process-keeps $WaitForADatabaseItsProcessKeeps " }
    if ($null -ne $KeepAnIdleSessionInADatabase) { $itsPool += "--keep-an-idle-session-in-a-database $KeepAnIdleSessionInADatabase " }
    $runTheService = "& dotnet '$program' $($itsPool)run --configuration '$($service.ConfigurationFile)' *> '$($service.LogFile)'"
    foreach ($argument in @('-NoProfile', '-NonInteractive', '-Command', $runTheService)) { $startInfo.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::Start($startInfo)
    Set-Content $service.ProcessIdFile $process.Id

    $deadline = (Get-Date).AddSeconds(60)
    while (-not (Test-DbPoolServiceTakesConnections -Port $Port)) {
        if ($process.HasExited) { throw "The DbPool service ended before it took connections. Its log, $($service.LogFile):`n$(Get-Content $service.LogFile -Raw)" }
        if ((Get-Date) -gt $deadline) { throw "The DbPool service took no connections at port $Port within 60 seconds. Its log: $($service.LogFile)" }
        Start-Sleep -Milliseconds 250
    }
}

# The SQL instances a service of this checkout owns, as the tests of this machine always found them: each engine's server that
# its master connection string names, in the environment variable COMPOSABLE_*_DATABASE_POOL_MASTER_CONNECTIONSTRING, or else this
# machine's, with the development credentials. On MySQL also the second server, when there is one (Get-TheSecondMySqlServerBeside).
# Each is its Engine, its ConnectionString, where that comes from, its Source, and the Address of its server.
function Get-SqlInstancesOfAServiceOfThisCheckout {
    $mySql = New-SqlInstanceFromTheEnvironment 'MySQL' 'COMPOSABLE_MYSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING' 'Server=localhost;Database=mysql;Uid=root;Pwd=Development!1;'
    @(
        New-SqlInstanceFromTheEnvironment 'PostgreSQL' 'COMPOSABLE_PGSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING' 'Host=localhost;Database=postgres;Username=postgres;Password=Development!1;'
        $mySql
        Get-TheSecondMySqlServerBeside $mySql.ConnectionString
        New-SqlInstanceFromTheEnvironment 'SQL Server' 'COMPOSABLE_MSSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING' 'Data Source=localhost;Initial Catalog=master;Integrated Security=True;TrustServerCertificate=True;'
    )
}

# The SQL instance of $Engine whose master connection string the environment variable $Variable holds, or else this machine's,
# $OfThisMachine.
function New-SqlInstanceFromTheEnvironment([string]$Engine, [string]$Variable, [string]$OfThisMachine) {
    $named = [Environment]::GetEnvironmentVariable($Variable)
    if ($named) { New-SqlInstance $Engine $named "from the environment variable $Variable" }
    else { New-SqlInstance $Engine $OfThisMachine "this machine's, as the environment names none" }
}

function New-SqlInstance([string]$Engine, [string]$ConnectionString, [string]$Source) {
    [PSCustomObject]@{ Engine = $Engine; ConnectionString = $ConnectionString; Source = $Source; Address = Get-ServerAddressIn $Engine $ConnectionString }
}

# The address of the server a master connection string names, as the service's log names it: host:port for PostgreSQL and MySQL,
# SQL Server's data source. Never its credentials.
function Get-ServerAddressIn([string]$Engine, [string]$ConnectionString) {
    # Before its use: PowerShell knows a function only once its definition has run.
    function ValueOfTheFirstKeyIn([string[]]$keys) {
        foreach ($key in $keys) { if ($builder.ContainsKey($key)) { return $builder.get_Item($key) } }
    }

    # Through the builder's methods: PowerShell takes a property or an index of a dictionary, which the builder is, for a key of it.
    $builder = [Data.Common.DbConnectionStringBuilder]::new()
    $builder.set_ConnectionString($ConnectionString)
    switch ($Engine) {
        'PostgreSQL' { "$(ValueOfTheFirstKeyIn 'Host', 'Server'):$((ValueOfTheFirstKeyIn 'Port') ?? 5432)" }
        'MySQL' { "$(ValueOfTheFirstKeyIn 'Server', 'Host', 'Data Source'):$((ValueOfTheFirstKeyIn 'Port') ?? 3306)" }
        'SQL Server' { ValueOfTheFirstKeyIn 'Data Source', 'Server', 'Address' }
    }
}

# The SQL instances, in one line for a person: each one's engine and the address of its server, and where its master connection
# string comes from.
function Format-SqlInstances([object[]]$Instances) {
    ($Instances | ForEach-Object { "$($_.Engine) at $($_.Address), $($_.Source)" }) -join '; '
}

# Writes the configuration file of a service that owns the SQL instances $Instances.
function Set-DbPoolServiceConfigurationFile([string]$Path, [object[]]$Instances, [string]$ListenOn, [int]$Port, [Nullable[int]]$WebPagePort) {
    $configuration = [ordered]@{
        ListenOn     = $ListenOn
        Port         = $Port
        PostgreSql   = ($Instances | Where-Object Engine -eq 'PostgreSQL').ConnectionString
        MySql        = @(($Instances | Where-Object Engine -eq 'MySQL').ConnectionString)
        MicrosoftSql = ($Instances | Where-Object Engine -eq 'SQL Server').ConnectionString
    }
    if ($null -ne $WebPagePort) { $configuration.WebPagePort = $WebPagePort }
    $configuration | ConvertTo-Json | Set-Content $Path -Encoding utf8
}

# The second MySQL server, set up to wait for the disk otherwise than the first, beside the one $firstMySql names:
# COMPOSABLE_MYSQL_SECOND_DATABASE_POOL_MASTER_CONNECTIONSTRING, else port 3307 of the first's machine when something answers there.
# Nothing when neither.
function Get-TheSecondMySqlServerBeside([string]$firstMySql) {
    $variable = 'COMPOSABLE_MYSQL_SECOND_DATABASE_POOL_MASTER_CONNECTIONSTRING'
    $named = [Environment]::GetEnvironmentVariable($variable)
    if ($named) { return New-SqlInstance 'MySQL' $named "from the environment variable $variable" }
    # Through the builder's methods: PowerShell takes a property or an index of a dictionary, which the builder is, for a key of it.
    $second = [Data.Common.DbConnectionStringBuilder]::new()
    $second.set_ConnectionString($firstMySql)
    $second.set_Item('Port', 3307)
    $client = [Net.Sockets.TcpClient]::new()
    try { if ($client.ConnectAsync($second.get_Item('Server'), 3307).Wait(1000) -and $client.Connected) { New-SqlInstance 'MySQL' $second.get_ConnectionString() 'beside the first, as the environment names none' } }
    catch { } # Refused, or no such host: no second server answers there.
    finally { $client.Dispose() }
}

# Where this checkout's DbPool service runs from, and keeps its configuration, log, process id and, for a pool of its
# own, the pool's name.
function Get-DbPoolServiceOfThisCheckout {
    $checkoutId = [BitConverter]::ToString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($script:RepositoryRoot.ToLowerInvariant()))).Replace('-', '').Substring(0, 12)
    $folder = Join-Path ([IO.Path]::GetTempPath()) "Compze.DbPool.Service\$checkoutId"
    [PSCustomObject]@{
        Program           = Join-Path $script:RepositoryRoot 'src\Compze.DbPool.Service\bin\Debug\net11.0\Compze.DbPool.Service.dll'
        ProgramNamingItsPool = Join-Path $script:RepositoryRoot 'test\Compze.Tests.DbPoolService.ChildProcess.Internals\bin\Debug\net11.0\Compze.Tests.DbPoolService.ChildProcess.Internals.dll'
        Folder            = $folder
        ConfigurationFile = Join-Path $folder 'configuration.json'
        LogFile           = Join-Path $folder 'service.log'
        ProcessIdFile     = Join-Path $folder 'process.id'
        PoolNameFile      = Join-Path $folder 'pool.name'
    }
}

function Test-DbPoolServiceTakesConnections([int]$Port) {
    $client = [Net.Sockets.TcpClient]::new()
    try { $client.ConnectAsync('127.0.0.1', $Port).Wait(500) -and $client.Connected }
    catch { $false }
    finally { $client.Dispose() }
}
