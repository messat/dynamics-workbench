param(
    [Parameter(Mandatory = $true)]
    [string]$SourceZipPath,

    [Parameter(Mandatory = $true)]
    [string]$AlmRepoPath,

    [Parameter(Mandatory = $true)]
    [string]$ExternalScriptPath,

    [string]$CommitMessage = ""
)

$ErrorActionPreference = "Stop"

if (!(Test-Path $SourceZipPath)) {
    throw "Source zip not found: $SourceZipPath"
}

if (!(Test-Path $AlmRepoPath)) {
    throw "ALM repo path not found: $AlmRepoPath"
}

if (!(Test-Path $ExternalScriptPath)) {
    throw "External unpack script not found: $ExternalScriptPath"
}

$invokeParams = @{
    RepoPath      = $AlmRepoPath
    ZipPath       = $SourceZipPath
    CommitMessage = $CommitMessage
}

& $ExternalScriptPath @invokeParams
exit $LASTEXITCODE
