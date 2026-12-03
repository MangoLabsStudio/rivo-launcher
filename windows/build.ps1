param(
    [switch]$Package
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root "dist"
$sourceFiles = Get-ChildItem (Join-Path $root "src") -Recurse -Filter "*.cs" |
    Sort-Object FullName |
    Select-Object -ExpandProperty FullName
$compiler = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$framework = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
$version = "1.0.2"
$output = Join-Path $dist "Rivo Launcher.exe"
$setupSource = Join-Path $root "installer\Setup.cs"
$setupOutput = Join-Path $dist "Rivo Launcher Setup.exe"

if (-not (Test-Path -LiteralPath $compiler)) {
    throw "未找到 .NET Framework 4.x C# 编译器：$compiler"
}

New-Item -ItemType Directory -Force -Path $dist | Out-Null

$legacyFiles = @(
    (Join-Path $dist "极速Agent.exe"),
    (Join-Path $dist "极速Agent-1.0.0-Windows.zip"),
    (Join-Path $dist "agent-runtime.zip")
)
foreach ($legacyFile in $legacyFiles) {
    if (Test-Path -LiteralPath $legacyFile) {
        Remove-Item -LiteralPath $legacyFile -Force
    }
}

$legacyPackageDir = Join-Path $dist "极速Agent-1.0.0-Windows"
if (Test-Path -LiteralPath $legacyPackageDir) {
    $resolvedLegacy = (Resolve-Path -LiteralPath $legacyPackageDir).Path
    $resolvedDist = (Resolve-Path -LiteralPath $dist).Path
    if (-not $resolvedLegacy.StartsWith($resolvedDist, [StringComparison]::OrdinalIgnoreCase)) {
        throw "拒绝清理 dist 之外的路径：$resolvedLegacy"
    }
    Remove-Item -LiteralPath $resolvedLegacy -Recurse -Force
}

$arguments = @(
    "/nologo"
    "/target:winexe"
    "/platform:anycpu"
    "/optimize+"
    "/codepage:65001"
    "/utf8output"
    "/win32icon:$root\assets\erisedai-frontend-favicon.ico"
    "/win32manifest:$root\assets\app.manifest"
    "/resource:$root\assets\erisedai-frontend-logo.png,FastAgent.Assets.erisedai-frontend-logo.png"
    "/resource:$root\assets\chatgpt-icon.png,FastAgent.Assets.chatgpt-icon.png"
    "/resource:$root\assets\claude-icon.png,FastAgent.Assets.claude-icon.png"
    "/resource:$root\assets\chatgpt-icon.ico,FastAgent.Assets.chatgpt-icon.ico"
    "/resource:$root\assets\claude-icon.ico,FastAgent.Assets.claude-icon.ico"
    "/resource:$root\assets\erisedai-frontend-favicon.ico,FastAgent.Assets.erisedai-frontend-favicon.ico"
    "/out:$output"
    "/reference:System.dll"
    "/reference:System.Core.dll"
    "/reference:System.Drawing.dll"
    "/reference:System.IO.Compression.dll"
    "/reference:System.IO.Compression.FileSystem.dll"
    "/reference:System.Net.Http.dll"
    "/reference:System.Security.dll"
    "/reference:System.Web.Extensions.dll"
    "/reference:System.Windows.Forms.dll"
    "/reference:Microsoft.CSharp.dll"
) + $sourceFiles

& $compiler $arguments
if ($LASTEXITCODE -ne 0) {
    throw "编译失败，退出代码：$LASTEXITCODE"
}

$sizeMb = [Math]::Round((Get-Item -LiteralPath $output).Length / 1MB, 2)
Write-Host "已生成：$output ($sizeMb MB)"

$selfTestLog = Join-Path $dist "self-test.log"
$selfTest = Start-Process -FilePath $output -ArgumentList @(
    "--self-test",
    "--self-test-log=$selfTestLog"
) -Wait -PassThru -WindowStyle Hidden
if ($selfTest.ExitCode -ne 0) {
    if (Test-Path -LiteralPath $selfTestLog) {
        Get-Content -LiteralPath $selfTestLog
    }
    throw "自检失败，退出代码：$($selfTest.ExitCode)"
}
Write-Host "自检通过：$selfTestLog"

$payloadForSetup = Join-Path $dist "setup-payload.tmp.exe"
Copy-Item -LiteralPath $output -Destination $payloadForSetup -Force
$setupArguments = @(
    "/nologo"
    "/target:winexe"
    "/platform:anycpu"
    "/optimize+"
    "/codepage:65001"
    "/utf8output"
    "/win32icon:$root\assets\erisedai-frontend-favicon.ico"
    "/win32manifest:$root\assets\app.manifest"
    "/resource:$payloadForSetup,FastAgent.Setup.Payload.exe"
    "/resource:$root\assets\erisedai-frontend-logo.png,FastAgent.Setup.Logo.png"
    "/resource:$root\assets\erisedai-frontend-favicon.ico,FastAgent.Setup.AppIcon.ico"
    "/out:$setupOutput"
    "/reference:System.dll"
    "/reference:System.Core.dll"
    "/reference:System.Drawing.dll"
    "/reference:System.Windows.Forms.dll"
    $setupSource
)

try {
    & $compiler $setupArguments
    if ($LASTEXITCODE -ne 0) {
        throw "安装程序编译失败，退出代码：$LASTEXITCODE"
    }
}
finally {
    if (Test-Path -LiteralPath $payloadForSetup) {
        Remove-Item -LiteralPath $payloadForSetup -Force
    }
}

$setupSizeMb = [Math]::Round((Get-Item -LiteralPath $setupOutput).Length / 1MB, 2)
Write-Host "已生成一键安装程序：$setupOutput ($setupSizeMb MB)"

$setupSelfTestLog = Join-Path $dist "setup-self-test.log"
$setupSelfTest = Start-Process -FilePath $setupOutput -ArgumentList @(
    "--self-test",
    "--self-test-log=$setupSelfTestLog"
) -Wait -PassThru -WindowStyle Hidden
if ($setupSelfTest.ExitCode -ne 0) {
    if (Test-Path -LiteralPath $setupSelfTestLog) {
        Get-Content -LiteralPath $setupSelfTestLog
    }
    throw "安装程序自检失败，退出代码：$($setupSelfTest.ExitCode)"
}
Write-Host "安装程序自检通过：$setupSelfTestLog"

if ($Package) {
    $packageDir = Join-Path $dist "Rivo-Launcher-$version-Windows"
    if (Test-Path -LiteralPath $packageDir) {
        $resolvedPackage = (Resolve-Path -LiteralPath $packageDir).Path
        $resolvedDist = (Resolve-Path -LiteralPath $dist).Path
        if (-not $resolvedPackage.StartsWith($resolvedDist, [StringComparison]::OrdinalIgnoreCase)) {
            throw "拒绝清理 dist 之外的路径：$resolvedPackage"
        }
        Remove-Item -LiteralPath $resolvedPackage -Recurse -Force
    }

    New-Item -ItemType Directory -Path $packageDir | Out-Null
    Copy-Item -LiteralPath $output -Destination (Join-Path $packageDir "Rivo Launcher.exe")
    Copy-Item -LiteralPath $setupOutput -Destination (Join-Path $packageDir "Rivo Launcher Setup.exe")
    Copy-Item -LiteralPath (Join-Path $root "guide\快速上手.html") -Destination $packageDir
    Copy-Item -LiteralPath (Join-Path $root "guide\使用前必读.txt") -Destination $packageDir

    $zip = Join-Path $dist "Rivo-Launcher-$version-Windows.zip"
    if (Test-Path -LiteralPath $zip) {
        Remove-Item -LiteralPath $zip -Force
    }
    Compress-Archive -Path (Join-Path $packageDir "*") -DestinationPath $zip -CompressionLevel Optimal
    Write-Host "已打包：$zip"
}

