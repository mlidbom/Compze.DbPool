# Starts the MySQL server that GitHub's Linux image has installed, for the job's DbPool service to own.

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
. "$PSScriptRoot/InstalledServerOnLinux.ps1"

if (!(Get-Command mysqld -ErrorAction Ignore)) { Stop-StepWithoutServer MySQL }

Start-InstalledServer MySQL mysql.service /var/log/mysql/error.log {
    sudo systemctl start mysql.service
    # The image installs MySQL with the password root for its login root. The tests' and the DbPool service's connection strings have
    # the development password.
    # max_connections: each test process keeps its idle connections to the databases it returned last (Compze.DbPool.MySql's
    # MySqlDriverPools), which the default of 151 leaves no room for.
    mysql --user=root --password=root --execute "ALTER USER 'root'@'localhost' IDENTIFIED BY 'Development!1'; SET PERSIST max_connections = 2000"
    # Over TCP, as the DbPool service and the tests reach it.
    mysql --protocol=TCP --host=localhost --user=root '--password=Development!1' --batch --skip-column-names --execute "SELECT CONCAT('MySQL ', VERSION(), ' runs, with room for ', @@GLOBAL.max_connections, ' connections.')"
}
