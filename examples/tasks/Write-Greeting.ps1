param(
    [Parameter(Mandatory)]
    [string]$Name,

    [bool]$Enabled
)

if (-not $Enabled) {
    Write-Error 'Greeting task was disabled.'
    exit 1
}

"Hello, $Name from PowerShell"
