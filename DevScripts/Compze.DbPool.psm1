# DbPool's development commands: a DbPool service of this checkout's own, the one installed on a machine, and a watch on
# how full a pool gets.
#   Import-Module ./DevScripts/Compze.DbPool.psm1 -DisableNameChecking

$script:RepositoryRoot = Split-Path -Parent $PSScriptRoot

foreach ($file in Get-ChildItem -Path (Join-Path $PSScriptRoot 'Functions') -Filter '*.ps1') {
    . $file.FullName
}

Export-ModuleMember -Function (Get-ChildItem -Path (Join-Path $PSScriptRoot 'Functions') -Filter 'C-*.ps1').BaseName
