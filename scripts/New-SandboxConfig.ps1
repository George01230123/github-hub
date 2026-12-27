[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$PackageDirectory,[Parameter(Mandatory=$true)][string]$EvidenceDirectory)
$ErrorActionPreference='Stop'
$package=(Resolve-Path -LiteralPath $PackageDirectory).Path
if(-not (Test-Path -LiteralPath (Join-Path $package 'Test-CleanWindows.ps1'))){throw 'Acceptance script missing from package directory.'}
$evidence=[IO.Path]::GetFullPath($EvidenceDirectory)
if($evidence.TrimEnd('\') -eq $package.TrimEnd('\')){throw 'Use a separate evidence directory.'}
New-Item -ItemType Directory -Path $evidence -Force | Out-Null
$hostPackage=[Security.SecurityElement]::Escape($package)
$hostEvidence=[Security.SecurityElement]::Escape($evidence)
$command='powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\GitHubHubAcceptance\Test-CleanWindows.ps1 -Msi C:\GitHubHubAcceptance\GitHubHub-0.10.0-win-x64.msi -Manifest C:\GitHubHubAcceptance\installer-manifest.json -EvidenceDirectory C:\GitHubHubEvidence -Execute -RequireCleanMachine'
$escapedCommand=[Security.SecurityElement]::Escape($command)
$config=@"
<Configuration>
  <Networking>Disable</Networking>
  <ClipboardRedirection>Disable</ClipboardRedirection>
  <VGpu>Disable</VGpu>
  <MappedFolders>
    <MappedFolder><HostFolder>$hostPackage</HostFolder><SandboxFolder>C:\GitHubHubAcceptance</SandboxFolder><ReadOnly>true</ReadOnly></MappedFolder>
    <MappedFolder><HostFolder>$hostEvidence</HostFolder><SandboxFolder>C:\GitHubHubEvidence</SandboxFolder><ReadOnly>false</ReadOnly></MappedFolder>
  </MappedFolders>
  <LogonCommand><Command>$escapedCommand</Command></LogonCommand>
</Configuration>
"@
$target=Join-Path $package 'GitHubHub-CleanWindows.wsb'
[IO.File]::WriteAllText($target,$config,(New-Object Text.UTF8Encoding($false)))
Write-Output ('Created '+$target+'. Open it on a Windows machine with Windows Sandbox already enabled. This script does not enable Windows features.')
