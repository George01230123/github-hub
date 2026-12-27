[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$OutputDirectory)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
[xml]$props=Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw
$version=[string]$props.Project.PropertyGroup.Version
if($version -notmatch '^\d+\.\d+\.\d+$'){throw 'Expected a numeric project version.'}
$output=[IO.Path]::GetFullPath($OutputDirectory)
$publish=Join-Path $root ('artifacts\publish-singlefile-builds\'+[guid]::NewGuid().ToString('N'))
$project=Join-Path $root 'src\GitHubHub.App\GitHubHub.App.csproj'
& dotnet publish $project -c Release -p:PublishProfile=SingleFile-win-x64 -p:DebugType=embedded -o $publish
if($LASTEXITCODE -ne 0){throw 'Single-file publication failed.'}
$files=@(Get-ChildItem -LiteralPath $publish -File -Recurse)
if($files.Count -ne 1 -or $files[0].Name -ne 'GitHubHub.App.exe'){throw 'Publication is not exactly one self-contained EXE.'}
New-Item -ItemType Directory -Path $output -Force | Out-Null
$name='GitHubHub-'+$version+'-win-x64.exe'
$target=Join-Path $output $name
Copy-Item -LiteralPath $files[0].FullName -Destination $target -Force
$commit=& git -C $root rev-parse HEAD
$manifest=[ordered]@{schemaVersion=1;version=$version;file=$name;bytes=(Get-Item -LiteralPath $target).Length;sha256=(Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant();runtimeIdentifier='win-x64';selfContained=$true;publishSingleFile=$true;manualExtractionRequired=$false;externalAppsettingsRequired=$false;nativeDependencies='automatically extracted by .NET to its cache';authenticodeStatus=[string](Get-AuthenticodeSignature -LiteralPath $target).Status;buildSourceCommit=[string]$commit}
[IO.File]::WriteAllText((Join-Path $output 'singlefile-manifest.json'),($manifest | ConvertTo-Json -Depth 5),(New-Object Text.UTF8Encoding($false)))
[IO.File]::WriteAllText((Join-Path $output ($name+'.sha256')),($manifest.sha256+'  '+$name+"`n"),(New-Object Text.UTF8Encoding($false)))
Write-Output ($manifest | ConvertTo-Json -Depth 5)
