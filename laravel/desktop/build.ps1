# Builds CrossCreaseApp.exe, the window around the Laravel launcher, with the C# compiler that comes
# with Windows. The WebView2 libraries come from Microsoft's NuGet package, checked by its SHA-256.
param(
    [string]$Out = (Join-Path $PSScriptRoot 'bin')
)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw "csc.exe not found at $compiler" }

$webView2Version = '1.0.4370.26'
$webView2Sha256 = '1c0dacac84b70109b3fd42f90c53a0ba942abc3a87590d7a4e0ccd86e4a06cf4'
$cache = Join-Path $PSScriptRoot ".cache\webview2-$webView2Version"
if (-not (Test-Path -LiteralPath (Join-Path $cache 'lib\net462\Microsoft.Web.WebView2.Core.dll'))) {
    New-Item -ItemType Directory -Force -Path $cache | Out-Null
    $package = Join-Path $cache 'package.nupkg'
    $url = "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$webView2Version/microsoft.web.webview2.$webView2Version.nupkg"
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $package
    $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $package).Hash.ToLowerInvariant()
    if ($hash -ne $webView2Sha256) { Remove-Item -LiteralPath $package; throw "WebView2 package checksum mismatch ($hash)" }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($package, (Join-Path $cache 'x'))
    Move-Item (Join-Path $cache 'x\lib') (Join-Path $cache 'lib')
    Move-Item (Join-Path $cache 'x\runtimes') (Join-Path $cache 'runtimes')
    Copy-Item (Join-Path $cache 'x\LICENSE.txt') (Join-Path $cache 'LICENSE.txt') -ErrorAction SilentlyContinue
    Remove-Item -Recurse -Force (Join-Path $cache 'x'), $package
}
$core = Join-Path $cache 'lib\net462\Microsoft.Web.WebView2.Core.dll'
$forms = Join-Path $cache 'lib\net462\Microsoft.Web.WebView2.WinForms.dll'
$loader = Join-Path $cache 'runtimes\win-x64\native\WebView2Loader.dll'

New-Item -ItemType Directory -Force -Path $Out | Out-Null
$output = Join-Path $Out 'CrossCreaseApp.exe'
$icon = Join-Path $PSScriptRoot '..\..\assets\crosscrease.ico'
& $compiler /nologo /target:winexe /optimize+ /platform:x64 "/out:$output" "/win32icon:$icon" `
    "/win32manifest:$(Join-Path $PSScriptRoot 'app.manifest')" `
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll "/r:$core" "/r:$forms" `
    (Join-Path $PSScriptRoot 'App.cs')
if ($LASTEXITCODE -ne 0) { throw "csc failed ($LASTEXITCODE)" }
Copy-Item -LiteralPath $core, $forms, $loader -Destination $Out -Force
Get-Item -LiteralPath $output | Select-Object FullName, Length
