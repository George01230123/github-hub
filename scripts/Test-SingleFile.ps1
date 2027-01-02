[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Executable,
    [Parameter(Mandatory=$true)][string]$EvidenceDirectory,
    [switch]$UseDefaultBundleCache
)
$ErrorActionPreference='Stop'
# ProcessModule.FileName can contain DOS aliases while TEMP uses the long profile path.
if (-not ('HubSmoke.LongPath' -as [type])) {
    Add-Type -TypeDefinition @"
using System.Runtime.InteropServices;
using System.Text;
namespace HubSmoke {
    public static class LongPath {
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        public static extern uint GetLongPathName(string path, StringBuilder buffer, uint capacity);
    }
}
"@
}
function Resolve-HubSmokePath([string]$Path) {
    $buffer=[Text.StringBuilder]::new(32768)
    $length=[HubSmoke.LongPath]::GetLongPathName([IO.Path]::GetFullPath($Path),$buffer,$buffer.Capacity)
    if ($length -eq 0 -or $length -ge $buffer.Capacity) { throw "Cannot resolve existing path $Path" }
    return $buffer.ToString()
}
$source=(Resolve-Path -LiteralPath $Executable).Path
if([IO.Path]::GetExtension($source) -ne '.exe'){throw 'Expected an executable built from this project.'}
$evidence=[IO.Path]::GetFullPath($EvidenceDirectory)
New-Item -ItemType Directory -Path $evidence -Force | Out-Null
$run=Join-Path $evidence ('run-'+[guid]::NewGuid().ToString('N'))
$exeDirectory=Join-Path $run '单个 EXE 测试目录'
$cwd=Join-Path $run 'empty-working-directory'
$data=Join-Path $run 'isolated-user-data'
$cache=Join-Path $run 'runtime-cache'
if($UseDefaultBundleCache){$cache=Join-Path ([IO.Path]::GetTempPath()) '.net'}
$invalidRoot=Join-Path $run 'empty-dotnet-root'
foreach($directory in @($run,$exeDirectory,$cwd,$cache,$invalidRoot)){New-Item -ItemType Directory -Path $directory -Force | Out-Null}
$cache=Resolve-HubSmokePath $cache
$exe=Join-Path $exeDirectory ([IO.Path]::GetFileName($source))
Copy-Item -LiteralPath $source -Destination $exe
if(@(Get-ChildItem -LiteralPath $exeDirectory -Force).Count -ne 1){throw 'Probe directory must contain exactly one EXE.'}
$variables=@('GITHUBHUB_DATA_HOME','DOTNET_BUNDLE_EXTRACT_BASE_DIR','DOTNET_ROOT','DOTNET_ROOT_X64','DOTNET_ROOT_X86','DOTNET_ROOT_ARM64','DOTNET_MULTILEVEL_LOOKUP','DOTNET_STARTUP_HOOKS','DOTNET_SHARED_STORE','DOTNET_ADDITIONAL_DEPS')
$saved=@{}
foreach($name in $variables){$saved[$name]=[Environment]::GetEnvironmentVariable($name,'Process')}
$result=[ordered]@{utc=[DateTimeOffset]::UtcNow.ToString('O');executable=[IO.Path]::GetFileName($source);sha256=(Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash;bytes=(Get-Item -LiteralPath $source).Length;launchMode='Windows shell-open';usingDefaultBundleCache=[bool]$UseDefaultBundleCache;sidecarFilesRequired=$false;dataDirectory=$data;cacheDirectory=$cache;runs=@();passed=$false;cleanWindowsVerified=$false}
$app=$null
function Count-CompletedStarts {
    $logs=Join-Path $data 'logs'
    if(-not (Test-Path -LiteralPath $logs)){return 0}
    return @(Get-ChildItem -LiteralPath $logs -Filter '*.log' | Select-String -Pattern 'GitHub Hub started').Count
}
function Test-StaticRuntimeHost([string]$path) {
    $stream=[IO.File]::OpenRead($path)
    $reader=New-Object IO.BinaryReader($stream)
    try {
        if($stream.Length -lt 256){return $false}
        $stream.Position=60;$pe=$reader.ReadUInt32()
        if($pe -lt 64 -or $pe+24 -ge $stream.Length){return $false}
        $stream.Position=$pe;if($reader.ReadUInt32() -ne 17744){return $false}
        $stream.Position=$pe+6;$count=$reader.ReadUInt16()
        $stream.Position=$pe+20;$optional=$reader.ReadUInt16()
        $stream.Position=$pe+24;$magic=$reader.ReadUInt16()
        if($count -lt 1 -or $count -gt 96){return $false}
        if($magic -eq 523){$dataOffset=112}elseif($magic -eq 267){$dataOffset=96}else{return $false}
        $stream.Position=$pe+24+$dataOffset;$exportRva=$reader.ReadUInt32()
        $sections=@()
        for($i=0;$i -lt $count;$i++){
            $stream.Position=$pe+24+$optional+40*$i+8
            $sections+=,@{virtualSize=$reader.ReadUInt32();rva=$reader.ReadUInt32();rawSize=$reader.ReadUInt32();raw=$reader.ReadUInt32()}
        }
        function Map-FileOffset([long]$rva) {
            foreach($section in $sections){if($rva -ge $section.rva -and $rva -lt $section.rva+[Math]::Max($section.virtualSize,$section.rawSize)){
                $offset=[long]$section.raw+$rva-$section.rva
                if($offset -lt 0 -or $offset -ge $stream.Length){throw 'PE offset out of range.'}
                return $offset
            }}
            throw 'PE RVA not in a section.'
        }
        $directory=Map-FileOffset $exportRva
        $stream.Position=$directory+24;$names=$reader.ReadUInt32()
        if($names -gt 4096){return $false}
        $stream.Position=$directory+32;$table=Map-FileOffset ($reader.ReadUInt32())
        for($i=0;$i -lt $names;$i++){
            $stream.Position=$table+4*$i;$nameOffset=Map-FileOffset ($reader.ReadUInt32())
            $stream.Position=$nameOffset
            $name=[Text.Encoding]::ASCII.GetString($reader.ReadBytes(128)).Split([char]0)[0]
            if($name -eq 'DotNetRuntimeInfo'){return $true}
        }
        return $false
    } finally {$reader.Dispose();$stream.Dispose()}
}
try {
    [Environment]::SetEnvironmentVariable('GITHUBHUB_DATA_HOME',$data,'Process')
    if($UseDefaultBundleCache){[Environment]::SetEnvironmentVariable('DOTNET_BUNDLE_EXTRACT_BASE_DIR',$null,'Process')}else{[Environment]::SetEnvironmentVariable('DOTNET_BUNDLE_EXTRACT_BASE_DIR',$cache,'Process')}
    foreach($name in @('DOTNET_ROOT','DOTNET_ROOT_X64','DOTNET_ROOT_X86','DOTNET_ROOT_ARM64')){[Environment]::SetEnvironmentVariable($name,$invalidRoot,'Process')}
    [Environment]::SetEnvironmentVariable('DOTNET_MULTILEVEL_LOOKUP','0','Process')
    foreach($name in @('DOTNET_STARTUP_HOOKS','DOTNET_SHARED_STORE','DOTNET_ADDITIONAL_DEPS')){[Environment]::SetEnvironmentVariable($name,$null,'Process')}
    foreach($phase in @('cold','warm')) {
        $baseline=Count-CompletedStarts
        $watch=[Diagnostics.Stopwatch]::StartNew()
        $start=New-Object Diagnostics.ProcessStartInfo
        $start.FileName=$exe
        $start.WorkingDirectory=$cwd
        $start.UseShellExecute=$true
        $app=[Diagnostics.Process]::Start($start)
        $deadline=[DateTime]::UtcNow.AddSeconds(90)
        $ready=$false
        do {
            if($app.HasExited){throw ('Application exited during '+$phase+' startup: '+$app.ExitCode)}
            $app.Refresh()
            if($app.MainWindowHandle -ne [IntPtr]::Zero -and (Count-CompletedStarts) -gt $baseline){$ready=$true;break}
            Start-Sleep -Milliseconds 200
        } while([DateTime]::UtcNow -lt $deadline)
        if(-not $ready){throw ($phase+' startup did not show a window and finish initialization.')}
        $watch.Stop()
        $modules=@{}
        foreach($module in $app.Modules){if($module.ModuleName -in @('coreclr.dll','e_sqlite3.dll','wpfgfx_cor3.dll')){$modules[$module.ModuleName]=Resolve-HubSmokePath $module.FileName}}
        $result['observedModules']=$modules
        foreach($required in @('e_sqlite3.dll','wpfgfx_cor3.dll')){
            if(-not $modules.ContainsKey($required) -or -not $modules[$required].StartsWith($cache+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw ('Bundled native module not verified: '+$required)}
        }
        if(-not (Resolve-HubSmokePath $app.MainModule.FileName).Equals((Resolve-HubSmokePath $exe),[StringComparison]::OrdinalIgnoreCase)){throw 'Unexpected application executable.'}
        if($modules.ContainsKey('coreclr.dll')){
            if(-not $modules['coreclr.dll'].StartsWith($cache+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Runtime loaded outside the bundle cache.'}
            $runtimeMode='bundle-cache-coreclr'
        }else{
            if(-not (Test-StaticRuntimeHost $exe)){throw 'Static .NET runtime host export not verified.'}
            $runtimeMode='static-singlefilehost-DotNetRuntimeInfo-export'
        }
        if(@(Get-ChildItem -LiteralPath $exeDirectory -Force).Count -ne 1){throw 'The application required or created sidecar files next to its EXE.'}
        if(-not (Test-Path -LiteralPath (Join-Path $data 'hub.db'))){throw 'Application database was not initialized.'}
        $row=[ordered]@{phase=$phase;startupMilliseconds=$watch.ElapsedMilliseconds;windowOpened=$ready;windowTitle=$app.MainWindowTitle;workingSetBytes=$app.WorkingSet64;privateMemoryBytes=$app.PrivateMemorySize64;bundledModules=$modules;coreRuntimeMode=$runtimeMode;gracefulExit=$false;exitCode=$null}
        if(-not $app.CloseMainWindow() -or -not $app.WaitForExit(30000)){throw ($phase+' shutdown failed.')}
        $row.exitCode=$app.ExitCode
        if($app.ExitCode -ne 0){throw ($phase+' returned a nonzero exit code.')}
        $row.gracefulExit=$true
        $result.runs+=,$row
        $app.Dispose();$app=$null
    }
    $result.passed=$true
} catch {
    $result.error=$_.Exception.Message
    throw
} finally {
    if($app){if(-not $app.HasExited){$null=$app.CloseMainWindow();if(-not $app.WaitForExit(10000)){$app.Kill();$app.WaitForExit()}};$app.Dispose()}
    foreach($name in $variables){[Environment]::SetEnvironmentVariable($name,$saved[$name],'Process')}
    $json=$result | ConvertTo-Json -Depth 10
    [IO.File]::WriteAllText((Join-Path $run 'result.json'),$json,(New-Object Text.UTF8Encoding($false)))
    [IO.File]::WriteAllText((Join-Path $evidence 'singlefile-smoke-result.json'),$json,(New-Object Text.UTF8Encoding($false)))
    Write-Output $json
}

