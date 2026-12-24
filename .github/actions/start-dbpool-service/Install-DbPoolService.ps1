# Installs the DbPool service of this action's own release, the .NET tool Compze.DbPool.Service, in the job's temporary folder: the
# version that Directory.Build.props of the action's repository names, as it is at the tag the job uses the action at. So a job
# names one version, the tag, and needs no tool manifest.
#
# In DbPool's own CI, the action is in a checkout of DbPool, and the service is the one built there, in the Debug configuration:
# packed and installed as a release is, so that each CI run tests what a consumer's job does. A checkout is told by its .git, which
# the action's repository lacks where GitHub downloaded it for a job that names it by a tag.

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$repository = (Resolve-Path "$PSScriptRoot/../../..").Path
$folder = "$env:RUNNER_TEMP/dbpool-service"
$version = ([xml](Get-Content -Raw "$repository/Directory.Build.props")).SelectSingleNode('/Project/PropertyGroup/Version').InnerText

if (Test-Path "$repository/.git") {
    dotnet pack "$repository/src/Compze.DbPool.Service" --no-build --configuration Debug --output "$folder/packages"
    $from = '--source', "$folder/packages"
} else {
    # The feeds DbPool itself restores from, whichever the repository that uses the action does.
    $from = '--configfile', "$repository/nuget.config"
}
dotnet tool install Compze.DbPool.Service --version $version --tool-path "$folder/tool" @from
