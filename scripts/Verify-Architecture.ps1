$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$projects = @(Get-ChildItem "$root/src","$root/tests" -Recurse -Filter *.csproj)
$graph = @{}
foreach ($project in $projects) {
    [xml]$xml = Get-Content -LiteralPath $project.FullName
    $refs = @($xml.SelectNodes('//ProjectReference') | ForEach-Object {
        [IO.Path]::GetFileNameWithoutExtension($_.Include.Replace('/', [IO.Path]::DirectorySeparatorChar))
    })
    $graph[$project.BaseName] = $refs
}
$allowed = @{
    'GitHubHub.Core' = @()
    'GitHubHub.Application' = @('GitHubHub.Core')
    'GitHubHub.Infrastructure' = @('GitHubHub.Core','GitHubHub.Application')
    'GitHubHub.App' = @('GitHubHub.Application','GitHubHub.Infrastructure')
    'GitHubHub.Tests' = @('GitHubHub.Core','GitHubHub.Application','GitHubHub.Infrastructure','GitHubHub.App')
}
if ($graph.Count -ne 5) { throw 'Expected five projects' }
foreach ($name in $graph.Keys) {
    if (-not $allowed.ContainsKey($name)) { throw "Unknown project: $name" }
    foreach ($reference in $graph[$name]) {
        if ($reference -notin $allowed[$name]) { throw "Invalid dependency: $name -> $reference" }
    }
}
function Visit([string]$name, [string[]]$trail) {
    if ($name -in $trail) { throw "Dependency cycle: $trail -> $name" }
    foreach ($next in $graph[$name]) { Visit $next ($trail + $name) }
}
foreach ($name in $graph.Keys) { Visit $name @() }
$graph.GetEnumerator() | Sort-Object Name | ForEach-Object { "$($_.Key) -> $($_.Value -join ', ')" }
'PASS: five projects; dependency directions valid; no cycles.'
# The C# compiler verifies duplicate fully-qualified type declarations.
