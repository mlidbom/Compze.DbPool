# What the scripts that start the servers GitHub's Linux image has installed share: for them to dot-source.

# Runs $Start, which starts the server that is called $Title, as the systemd service $Service, and sets it up. When it fails, prints
# what the server logged, to systemd and in its own $LogFile, and fails the action's step, saying why.
function Start-InstalledServer([string]$Title, [string]$Service, [string]$LogFile, [scriptblock]$Start) {
    try { & $Start }
    catch {
        $reason = $_
        # The reason is what fails the step, also when a log can't be read, such as one the server didn't get to create.
        $ErrorActionPreference = 'Continue'
        $PSNativeCommandUseErrorActionPreference = $false
        Write-Host "----- What systemd logged of $Service -----"
        sudo journalctl --unit $Service --no-pager --lines 100
        Write-Host "----- $Title's log, $LogFile -----"
        sudo tail --lines 200 $LogFile
        Stop-Step "The action start-dbpool-service couldn't start the $Title that the runner's image has installed. Its log is above. $reason"
    }
}

function Stop-StepWithoutServer([string]$Title) {
    Stop-Step "The action start-dbpool-service can't start $Title, as the runner's image has none installed. Run the job on an image that has it, such as ubuntu-latest, or provide a server, such as in a service container."
}

function Stop-Step([string]$Reason) {
    Write-Host "::error::$Reason"
    exit 1
}
