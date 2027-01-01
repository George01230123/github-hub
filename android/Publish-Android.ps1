param([Parameter(Mandatory)][string]$OutputDirectory, [switch]$UpgradeFixture, [switch]$Offline)
$ErrorActionPreference='Stop'
$keys=Join-Path $env:LOCALAPPDATA 'GitHubHubSigning\Android'
$signer=Join-Path $env:ANDROID_HOME 'build-tools\35.0.0\lib\apksigner.jar'
$dest=[IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Force $dest | Out-Null
Push-Location $PSScriptRoot
try {
    $options=@('assembleRelease')
    if($Offline){ $options+='--offline' }
    $name='GitHubHub-0.13.5-universal.apk'
    if($UpgradeFixture){
        $options+=@('-PhubCode=1199','-PhubVersion=0.12.0-rc')
        $name='upgrade-fixture.apk'
    }
    & gradle.bat @options
    if($LASTEXITCODE){throw 'Gradle failed'}
    $file=Join-Path $dest $name
    $secret=Get-Content "$keys\release.dpapi" | ConvertTo-SecureString
    $env:HUB_SIGN=[Net.NetworkCredential]::new('', $secret).Password
    & java.exe -jar $signer sign --ks "$keys\hub.p12" --ks-key-alias hub --ks-pass env:HUB_SIGN --v4-signing-enabled false --out $file 'build\outputs\apk\release\GitHubHub-release-unsigned.apk'
    if($LASTEXITCODE){throw 'Signing failed'}
    & java.exe -jar $signer verify --verbose --print-certs $file
    if($LASTEXITCODE){throw 'Verification failed'}
    "$((Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant())  $name" | Set-Content "$file.sha256" -Encoding ascii
} finally {
    Remove-Item Env:HUB_SIGN -ErrorAction SilentlyContinue
    Pop-Location
}
