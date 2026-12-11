# Puts the CrossCrease app together in one folder that runs on its own:
#
#   CrossCreaseApp.exe (+ the WebView2 libraries)   the window
#   php\                                            PHP, with a php.ini for the app
#   app\                                            the Laravel launcher, without development packages
#   profiles\, assets\                              the game profiles and brand images
#
# Nothing is installed or published; the folder is only written to -Out (default laravel\desktop\dist\CrossCrease).
param(
    # The PHP folder to bundle (8.4 or newer, NTS x64). Default: the folder of the php.exe on PATH.
    [string]$Php = $(if (Get-Command php -ErrorAction SilentlyContinue) { Split-Path -Parent (Get-Command php).Source } else { '' }),
    [string]$Out = (Join-Path $PSScriptRoot 'dist\CrossCrease')
)

$ErrorActionPreference = 'Stop'
$laravel = Split-Path -Parent $PSScriptRoot
$repository = Split-Path -Parent $laravel
if (-not $Php -or -not (Test-Path -LiteralPath (Join-Path $Php 'php.exe'))) { throw 'PHP not found: pass -Php <folder with php.exe>.' }
$composer = Get-Command composer -ErrorAction SilentlyContinue
if (-not $composer) { throw 'Composer not found on PATH.' }

if (Test-Path -LiteralPath $Out) { Remove-Item -Recurse -Force -LiteralPath $Out }
New-Item -ItemType Directory -Force -Path $Out | Out-Null

# The window.
& (Join-Path $PSScriptRoot 'build.ps1') -Out $Out | Out-Null

# The styles and scripts.
Push-Location $laravel
try {
    npm run build --silent
    if ($LASTEXITCODE -ne 0) { throw "npm run build failed ($LASTEXITCODE)" }
} finally { Pop-Location }

# The app: the tracked files (no tests, no desktop sources), the built assets, then production packages only.
$app = Join-Path $Out 'app'
$files = git -C $laravel ls-files
foreach ($file in $files) {
    if ($file -like 'desktop/*' -or $file -like 'tests/*' -or $file -like 'node_modules/*') { continue }
    $target = Join-Path $app $file
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
    Copy-Item -LiteralPath (Join-Path $laravel $file) -Destination $target
}
Copy-Item -Recurse -LiteralPath (Join-Path $laravel 'public\build') -Destination (Join-Path $app 'public\build')
Push-Location $app
try {
    & $composer.Source install --no-dev --optimize-autoloader --no-scripts --no-interaction --quiet
    if ($LASTEXITCODE -ne 0) { throw "composer install failed ($LASTEXITCODE)" }
} finally { Pop-Location }
Remove-Item -Force -ErrorAction SilentlyContinue -LiteralPath (Join-Path $app 'bootstrap\cache\packages.php'), (Join-Path $app 'bootstrap\cache\services.php')

# PHP: the runtime and its extensions, without development files, and a php.ini with what the app uses.
$phpOut = Join-Path $Out 'php'
New-Item -ItemType Directory -Force -Path $phpOut | Out-Null
# Left out: the ICU data (intl, 37 MB), database clients, GTK and the other programs, none of which the app loads.
$unused = '^(php-cgi|phpdbg|deplister)\.exe$|^(php8phpdbg|icu.*|libpq|libsqlite3|libenchant2|glib-2|gmodule-2|gobject-2|libsasl|libsodium)\.dll$'
Get-ChildItem -LiteralPath $Php -File | Where-Object { $_.Extension -in '.exe', '.dll' -and $_.Name -notmatch $unused } |
    Copy-Item -Destination $phpOut
New-Item -ItemType Directory -Force -Path (Join-Path $phpOut 'ext') | Out-Null
foreach ($name in 'curl', 'fileinfo', 'mbstring', 'openssl') {
    Copy-Item -LiteralPath (Join-Path $Php "ext\php_$name.dll") -Destination (Join-Path $phpOut 'ext')
}
Copy-Item -LiteralPath (Join-Path $Php 'license.txt') -Destination $phpOut -ErrorAction SilentlyContinue
@'
; PHP for the CrossCrease app: only what the launcher uses.
extension_dir = "ext"
extension=curl
extension=fileinfo
extension=mbstring
extension=openssl
opcache.enable=1
opcache.enable_cli=1
memory_limit = 256M
display_errors = Off
log_errors = On
expose_php = Off
variables_order = "EGPCS"
'@ | Set-Content -Encoding ascii -LiteralPath (Join-Path $phpOut 'php.ini')

# The game profiles and brand images the app shows.
Copy-Item -Recurse -LiteralPath (Join-Path $repository 'profiles') -Destination (Join-Path $Out 'profiles')
New-Item -ItemType Directory -Force -Path (Join-Path $Out 'assets') | Out-Null
foreach ($name in 'crosscrease-cc-logo.png', 'crosscrease-wordmark.png', 'crosscrease.ico') {
    Copy-Item -LiteralPath (Join-Path $repository "assets\$name") -Destination (Join-Path $Out 'assets')
}

$size = (Get-ChildItem -Recurse -File -LiteralPath $Out | Measure-Object -Sum Length).Sum
'{0}  ({1:N0} MB)' -f $Out, ($size / 1MB)
