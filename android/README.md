# GitHub Hub Android

v0.13.5。使用 Android SDK 35、Build Tools 35.0.0、Gradle 8.10.2、AGP 8.8.2、JDK 21。配置 ANDROID_HOME、JAVA_HOME 和 PATH。在本目录运行以下命令。首次构建需要获取依赖。

    gradle testReleaseUnitTest lintRelease assembleRelease

Gradle 生成器读取 ../src/GitHubHub.Core/Distribution/ApkRules.cs，共享区使用兼容 Java 的语法，构建时只转换基础类型并提供字符串和正则适配。修改后同时运行 Android 单测和 Windows 的 dotnet test GitHubHub.sln -c Release --filter "Category!=Live"。

## 正式签名与密钥保管

本机 PowerShell 7 可运行 ./Publish-Android.ps1 -OutputDirectory <交付目录>。此脚本使用 %LOCALAPPDATA%\GitHubHubSigning\Android 下 hub.p12 及当前 Windows 用户 DPAPI 保护的 release.dpapi。源码不含私钥。不要把密码或密钥提交到仓库或发给测试者。仅复制 DPAPI 文件到其他电脑无法恢复密码。

请在更换系统前，由密钥持有人在当前 Windows 用户下单独导出使用自选强密码加密的 PKCS12 备份并离线保管。下面的命令提示输入新备份密码，不显示原密码。将目标替换为可信离线介质的全新文件名，切勿覆盖原密钥。

    $dir = Join-Path $env:LOCALAPPDATA 'GitHubHubSigning\Android'
    $secret = Get-Content "$dir\release.dpapi" | ConvertTo-SecureString
    try {
        $env:HUB_SIGN = [Net.NetworkCredential]::new('', $secret).Password
        keytool -importkeystore -srckeystore "$dir\hub.p12" -srcstoretype PKCS12 -srcstorepass:env HUB_SIGN -srcalias hub -destkeystore "X:\hub-backup.p12" -deststoretype PKCS12
    } finally { Remove-Item Env:HUB_SIGN -ErrorAction SilentlyContinue }

另行验证备份可读，并核对证书指纹。原密钥不可丢失。后续更新必须沿用包名 io.github.george01230123.githubhub 和同一签名，递增 build.gradle 中的 versionCode 和 versionName，并同步更新输出文件名及 UI。-UpgradeFixture 仅用于本地回归，不应分发。
