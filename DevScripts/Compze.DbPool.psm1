# DbPool's development commands for a service of this checkout's own and the one installed on a machine.
#   Import-Module ./DevScripts/Compze.DbPool.psm1 -DisableNameChecking

$script:RepositoryRoot = Split-Path -Parent $PSScriptRoot

foreach ($file in Get-ChildItem -Path (Join-Path $PSScriptRoot 'Functions') -Filter '*.ps1') {
    . $file.FullName
}

Export-ModuleMember -Function (Get-ChildItem -Path (Join-Path $PSScriptRoot 'Functions') -Filter 'C-*.ps1').BaseName
