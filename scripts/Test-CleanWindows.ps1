[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Msi,
    [Parameter(Mandatory=$true)][string]$Manifest,
    [Parameter(Mandatory=$true)][string]$EvidenceDirectory,
    [switch]$Execute,
    [switch]$RequireCleanMachine
)
$ErrorActionPreference='Stop'
$msiPath=(Resolve-Path -LiteralPath $Msi).Path
$manifestPath=(Resolve-Path -LiteralPath $Manifest).Path
$evidence=[IO.Path]::GetFullPath($EvidenceDirectory)
$package=Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if($package.productCode -ne '{29F7FD18-07CC-5495-A914-41A1D717E5E8}' -or $package.scope -ne 'perUser' -or -not $package.selfContained){throw 'Unexpected installer identity or scope.'}
if((Get-FileHash -LiteralPath $msiPath -Algorithm SHA256).Hash -ne $package.sha256){throw 'MSI does not match the reviewed manifest.'}
if(-not [Environment]::Is64BitOperatingSystem){throw 'This installer requires Windows x64.'}
$install=Join-Path $env:LOCALAPPDATA 'Programs\GitHubHub'
$defaultData=Join-Path $env:LOCALAPPDATA 'GitHubHub'
$shortcut=Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\GitHub Hub\GitHub Hub.lnk'
$registered=Test-Path 'HKCU:\Software\GitHubHub\Installer'
if($registered -or (Test-Path -LiteralPath $install)){throw 'An existing installation/path is present. Refusing to overwrite it during acceptance.'}
$desktopRuntimes=Join-Path $env:ProgramFiles 'dotnet\shared\Microsoft.WindowsDesktop.App'
if($RequireCleanMachine -and ((Test-Path -LiteralPath $defaultData) -or (Test-Path -LiteralPath $desktopRuntimes))){throw 'Clean-machine check failed: existing user data or globally installed Desktop Runtime.'}
if(-not $Execute){Write-Output 'Preflight passed. Add -Execute to install, start this reviewed product, uninstall, and retain its user-data evidence.';return}
New-Item -ItemType Directory -Path $evidence -Force | Out-Null
$run=Join-Path $evidence ('run-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $run | Out-Null
$data=Join-Path $run 'isolated-user-data'
if($RequireCleanMachine){$data=$defaultData}
New-Item -ItemType Directory -Path $data -Force | Out-Null
$marker=Join-Path $data 'acceptance-preserve-user-data.txt'
[IO.File]::WriteAllText($marker,'This user-owned marker must survive application uninstall.')
$result=[ordered]@{utc=[DateTimeOffset]::UtcNow.ToString('O');productCode=$package.productCode;version=$package.version;msiSha256=$package.sha256;cleanMachineChecksRequested=[bool]$RequireCleanMachine;installExitCode=$null;windowOpened=$false;bundledCoreClr=$false;uninstallExitCode=$null;filesRemoved=$false;shortcutRemoved=$false;userDataPreserved=$false;dataDirectory=$data;passed=$false}
$msiexec=Join-Path $env:SystemRoot 'System32\msiexec.exe'
$app=$null
$installed=$false
try {
    $installLog=Join-Path $run 'install.log'
    $operation=Start-Process -FilePath $msiexec -ArgumentList @('/i',('"'+$msiPath+'"'),'/qn','/norestart','/L*v',('"'+$installLog+'"')) -WindowStyle Hidden -PassThru -Wait
    $result.installExitCode=$operation.ExitCode
    if($operation.ExitCode -notin @(0,3010)){throw ('Installation failed: '+$operation.ExitCode+'; see '+$installLog)}
    $installed=$true
    $appExe=Join-Path $install 'GitHubHub.App.exe'
    if(-not (Test-Path -LiteralPath $appExe) -or -not (Test-Path -LiteralPath $shortcut)){throw 'Installed executable or Start Menu shortcut is missing.'}
    $start=New-Object Diagnostics.ProcessStartInfo
    $start.FileName=$appExe
    $start.WorkingDirectory=$install
    $start.UseShellExecute=$false
    $start.CreateNoWindow=$true
    $start.EnvironmentVariables['GITHUBHUB_DATA_HOME']=$data
    $start.EnvironmentVariables.Remove('DOTNET_ROOT')
    $start.EnvironmentVariables.Remove('DOTNET_ROOT_X64')
    $app=[Diagnostics.Process]::Start($start)
    $deadline=[DateTime]::UtcNow.AddSeconds(45)
    do {
        if($app.HasExited){throw ('Application exited before startup: '+$app.ExitCode)}
        $app.Refresh()
        $started=$false
        $logs=Join-Path $data 'logs'
        if(Test-Path -LiteralPath $logs){$started=@(Get-ChildItem -LiteralPath $logs -Filter '*.log' | Select-String -Pattern 'GitHub Hub started').Count -gt 0}
        if($app.MainWindowHandle -ne [IntPtr]::Zero -and $started){$result.windowOpened=$true;break}
        Start-Sleep -Milliseconds 200
    } while([DateTime]::UtcNow -lt $deadline)
    if(-not $result.windowOpened){throw 'Application did not show a window and finish initialization within 45 seconds.'}
    foreach($module in $app.Modules){if($module.ModuleName -eq 'coreclr.dll' -and [IO.Path]::GetDirectoryName($module.FileName).TrimEnd('\') -eq $install.TrimEnd('\')){$result.bundledCoreClr=$true}}
    if(-not $result.bundledCoreClr){throw 'Could not verify the application is using its bundled self-contained runtime.'}
    if(-not $app.CloseMainWindow()){throw 'Could not request application close.'}
    if(-not $app.WaitForExit(30000)){throw 'Application did not finish graceful shutdown.'}
    if($app.ExitCode -ne 0){throw ('Application returned '+$app.ExitCode)}
    $uninstallLog=Join-Path $run 'uninstall.log'
    $operation=Start-Process -FilePath $msiexec -ArgumentList @('/x',$package.productCode,'/qn','/norestart','/L*v',('"'+$uninstallLog+'"')) -WindowStyle Hidden -PassThru -Wait
    $result.uninstallExitCode=$operation.ExitCode
    if($operation.ExitCode -notin @(0,3010)){throw ('Uninstall failed: '+$operation.ExitCode)}
    $installed=$false
    $result.filesRemoved=-not (Test-Path -LiteralPath $install)
    $result.installerRegistryRemoved=-not (Test-Path 'HKCU:\Software\GitHubHub\Installer')
    $result.shortcutRemoved=-not (Test-Path -LiteralPath $shortcut)
    $result.userDataPreserved=(Test-Path -LiteralPath $marker) -and (Test-Path -LiteralPath (Join-Path $data 'hub.db'))
    if(-not $result.filesRemoved -or -not $result.shortcutRemoved -or -not $result.userDataPreserved -or -not $result.installerRegistryRemoved){throw 'Uninstall postconditions failed.'}
    $result.passed=$true
} catch {
    $result.error=$_.Exception.Message
    throw
} finally {
    if($app -and -not $app.HasExited){$app.Kill();$app.WaitForExit()}
    if($installed){
        $cleanupLog=Join-Path $run 'cleanup-uninstall.log'
        $cleanup=Start-Process -FilePath $msiexec -ArgumentList @('/x',$package.productCode,'/qn','/norestart','/L*v',('"'+$cleanupLog+'"')) -WindowStyle Hidden -PassThru -Wait
        $result.cleanupUninstallExitCode=$cleanup.ExitCode
    }
    $json=$result | ConvertTo-Json -Depth 6
    [IO.File]::WriteAllText((Join-Path $run 'result.json'),$json,(New-Object Text.UTF8Encoding($false)))
    [IO.File]::WriteAllText((Join-Path $evidence 'latest-result.json'),$json,(New-Object Text.UTF8Encoding($false)))
    Write-Output $json
}

