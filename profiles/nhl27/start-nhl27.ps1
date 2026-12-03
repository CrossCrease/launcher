# CrossCrease NHL 27: starts NHL 27 on Faceoff (the NHL 27 runtime by Puck Peak,
# https://github.com/MatusRiedl/nhl27-pc-faceoff) and signs in to the CrossCrease online server.
#
# The CrossCrease launcher runs this script for the NHL 27 profile (profiles\nhl27.json). It uses the Faceoff
# release exactly as Puck Peak publishes it: the emulator build in builds\<id>\, its cfgGlobal.json and the
# CrossCrease trust patch that Faceoff ships (builds\<id>\assets\crosscrease\nhl27-crosscrease-trust.json).
# Nothing in the Faceoff folder is changed; saves, shader caches and logs go to the player folder.
#
#   -Faceoff          the installed Faceoff release (the folder that holds builds\)
#   -Game             the NHL 27 game folder (the one that holds eboot.bin)
#   -PlayerDirectory  saves, shader caches, logs and the online ID file
#   -OnlineId         the online ID to sign in with (3-16 letters, digits, - or _)
#   -Offline          start without the online connection
#   -Resolution       720p, 1080p, 1440p or 2160p (default: Faceoff's own setting)
#   -Display          window or fullscreen (default: Faceoff's own setting)
param(
	[Parameter(Mandatory = $true)][string]$Faceoff,
	[Parameter(Mandatory = $true)][string]$Game,
	[Parameter(Mandatory = $true)][string]$PlayerDirectory,
	[string]$OnlineId = "",
	[switch]$Offline,
	[ValidateSet("", "720p", "1080p", "1440p", "2160p")][string]$Resolution = "",
	[ValidateSet("", "window", "fullscreen")][string]$Display = ""
)

$ErrorActionPreference = "Stop"
$TitleId = "PPSA34063"
$Caption = "CrossCrease NHL 27"

function Show-Message([string]$text, [string]$icon = "Information") {
	Add-Type -AssemblyName System.Windows.Forms
	[void][System.Windows.Forms.MessageBox]::Show($text, $Caption, "OK", $icon)
}

function Stop-Start([string]$text) {
	Show-Message $text "Error"
	exit 1
}

try {
	# ----- Faceoff build -----------------------------------------------------------------------------------
	$builds = Join-Path $Faceoff "builds"
	$buildDir = $null
	if (Test-Path -LiteralPath $builds) {
		$buildDir = (Get-ChildItem -LiteralPath $builds -Directory |
			Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName "kyty_emulator.exe") } |
			Sort-Object { [int]("0" + ($_.Name -replace '[^0-9]', '')) } | Select-Object -Last 1).FullName
	}
	if (-not $buildDir) {
		Stop-Start "The Faceoff download has no emulator build.`n`nOpen Game settings for NHL 27 and choose Remove downloads, then Set up again."
	}
	$exe = Join-Path $buildDir "kyty_emulator.exe"

	# ----- Game folder -------------------------------------------------------------------------------------
	if ((Split-Path -Leaf $Game) -eq "eboot.bin") { $Game = Split-Path -Parent $Game }
	if (-not (Test-Path -LiteralPath (Join-Path $Game "eboot.bin"))) {
		Stop-Start "No eboot.bin in $Game.`n`nIn Game settings, select the NHL 27 folder that holds eboot.bin."
	}
	$gameVersion = $null
	$paramFile = Join-Path $Game "sce_sys\param.json"
	if (Test-Path -LiteralPath $paramFile) {
		$param = Get-Content -LiteralPath $paramFile -Raw | ConvertFrom-Json
		if ($param.titleId -and $param.titleId -ne $TitleId) {
			Stop-Start "This is not NHL 27 ($TitleId): the game folder holds $($param.titleId)."
		}
		$gameVersion = [string]$param.contentVersion
	}

	New-Item -ItemType Directory -Force -Path $PlayerDirectory | Out-Null
	$player = (Resolve-Path -LiteralPath $PlayerDirectory).Path

	# ----- Emulator settings from the Faceoff build ---------------------------------------------------------
	$screens = @{ R1280X720 = @(1280, 720); R1920X1080 = @(1920, 1080); R2560X1440 = @(2560, 1440); R3840X2160 = @(3840, 2160) }
	$picked = @{ "720p" = @(1280, 720); "1080p" = @(1920, 1080); "1440p" = @(2560, 1440); "2160p" = @(3840, 2160) }
	$size = $null
	$fullscreen = $false
	$extra = @()
	foreach ($name in "cfgGlobal.json", "cfg$TitleId.json") {
		$file = Join-Path $buildDir $name
		if (-not (Test-Path -LiteralPath $file)) { continue }
		$emu = (Get-Content -LiteralPath $file -Raw | ConvertFrom-Json).emu
		if (-not $emu) { continue }
		if ($emu.env) {
			foreach ($setting in $emu.env.PSObject.Properties) {
				[Environment]::SetEnvironmentVariable($setting.Name, [string]$setting.Value, "Process")
			}
		}
		if ($screens.ContainsKey([string]$emu.screen_resolution)) { $size = $screens[[string]$emu.screen_resolution] }
		if ($null -ne $emu.fullscreen_enabled) { $fullscreen = [bool]$emu.fullscreen_enabled }
		if ($emu.extra_args) { $extra += $emu.extra_args }
	}
	if ($Resolution) { $size = $picked[$Resolution] }
	if ($Display) { $fullscreen = $Display -eq "fullscreen" }
	# The emulator maximizes its window by default; a chosen window keeps its size.
	if ($Display -eq "window") { $env:KYTY_WINDOW_MAXIMIZED = "0" }

	$arguments = @("--game", "`"$Game`"")
	if ($size) { $arguments += @("--screen-width", $size[0], "--screen-height", $size[1]) }
	if ($fullscreen) { $arguments += "--fullscreen" }
	$arguments += $extra

	# ----- Online ------------------------------------------------------------------------------------------
	$offlineReason = $null
	$trust = Join-Path $buildDir "assets\crosscrease\nhl27-crosscrease-trust.json"
	if ($Offline) {
		$offlineReason = ""
	} elseif (-not (Test-Path -LiteralPath $trust)) {
		$offlineReason = "This Faceoff version has no CrossCrease online files. Update Faceoff in Game settings."
	} else {
		$patchVersion = [string](Get-Content -LiteralPath $trust -Raw | ConvertFrom-Json).version
		if ($gameVersion -and $patchVersion -and -not $gameVersion.StartsWith($patchVersion)) {
			$offlineReason = "Online play needs NHL 27 update $patchVersion; your game is $gameVersion."
		}
	}
	if ($null -eq $offlineReason -and $OnlineId -notmatch '^[A-Za-z0-9_-]{3,16}$') {
		$offlineReason = "Choose an online ID (3 to 16 letters, digits, - or _) in Game settings."
	}

	if ($null -eq $offlineReason) {
		# The online ID file: the name and a secret, made at the first start. The server binds the name to the
		# secret at the first sign-in, so the file proves that the name is yours. Faceoff uses the same file
		# (crosscrease-identity.json), so a player can bring the one from a Faceoff folder.
		$identityPath = Join-Path $player "crosscrease-identity.json"
		$identity = $null
		if (Test-Path -LiteralPath $identityPath) {
			try { $identity = Get-Content -LiteralPath $identityPath -Raw | ConvertFrom-Json } catch { $identity = $null }
		}
		if ($identity -and $identity.online_id -ne $OnlineId) {
			# Another name was used before: keep its file next to this one, and take back a file kept for this name.
			$kept = Join-Path $player "crosscrease-identity.$($identity.online_id).json"
			if (-not (Test-Path -LiteralPath $kept)) { Copy-Item -LiteralPath $identityPath -Destination $kept }
			$identity = $null
			$mine = Join-Path $player "crosscrease-identity.$OnlineId.json"
			if (Test-Path -LiteralPath $mine) {
				Copy-Item -LiteralPath $mine -Destination $identityPath -Force
				$identity = Get-Content -LiteralPath $identityPath -Raw | ConvertFrom-Json
			}
		}
		if (-not $identity) {
			$bytes = New-Object byte[] 24
			[System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
			$secret = [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')
			$identity = [pscustomobject]@{ online_id = $OnlineId; secret = $secret }
			$identity | ConvertTo-Json | Set-Content -LiteralPath $identityPath -Encoding UTF8
		}

		# Per-start configuration: host names resolved to IPv4 (the emulator's host map takes addresses).
		$template = Get-Content -LiteralPath (Join-Path $PSScriptRoot "crosscrease-online.json") -Raw | ConvertFrom-Json
		function Resolve-Ipv4([string]$name) {
			$ip = $null
			if ([System.Net.IPAddress]::TryParse($name, [ref]$ip)) { return $name }
			$found = [System.Net.Dns]::GetHostAddresses($name) | Where-Object { $_.AddressFamily -eq "InterNetwork" } | Select-Object -First 1
			if (-not $found) { throw "no IPv4 address for $name" }
			return $found.IPAddressToString
		}
		try {
			$address = Resolve-Ipv4 ([string]$template.server)
			$hosts = [ordered]@{}
			foreach ($suffix in $template.host_suffixes) { $hosts[[string]$suffix] = $address }
			$ports = [ordered]@{}
			foreach ($entry in $template.port_map.PSObject.Properties) { $ports[$entry.Name] = [int]$entry.Value }
			# Account id: 2000000000 + the first four bytes of SHA-256(lower-case online ID), as the server computes it.
			$hash = [System.Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::ASCII.GetBytes($identity.online_id.ToLowerInvariant()))
			$accountId = [uint64]2000000000 + ([uint64]$hash[0] -shl 24) + ([uint64]$hash[1] -shl 16) + ([uint64]$hash[2] -shl 8) + [uint64]$hash[3]
			$config = [ordered]@{
				schema               = 1
				game                 = "nhl27"
				server               = [string]$template.server
				hosts                = $hosts
				block_unlisted_hosts = $true
				http_gateway         = "${address}:$([int]$template.http_gateway_port)"
				port_map             = $ports
				trace_file           = Join-Path $player "crosscrease-online.log"
				trace_call_limit     = 0
				online_id            = [string]$identity.online_id
				account_id           = $accountId
				auth_code            = "$($identity.online_id):$($identity.secret)"
			}
			# Holds the sign-in secret: rewritten at every start, next to the ID file.
			$configPath = Join-Path $player "crosscrease-session.json"
			$config | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $configPath -Encoding UTF8
			$env:CROSSCREASE_ONLINE_CONFIG = $configPath
			$arguments += @("--network-connected", "--user-name", $identity.online_id, "--game-patch", "`"$trust`"")
		} catch {
			$offlineReason = "Could not reach the CrossCrease server ($($template.server)): $($_.Exception.Message). Check your Internet connection."
		}
	}
	if ($offlineReason) {
		Show-Message "NHL 27 starts offline this time.`n`n$offlineReason" "Warning"
	}

	# ----- Start -------------------------------------------------------------------------------------------
	$log = Join-Path $player "play_log.txt"
	if (Test-Path -LiteralPath $log) { Move-Item -LiteralPath $log -Destination (Join-Path $player "play_log_previous.txt") -Force }
	$process = Start-Process -FilePath $exe -ArgumentList ($arguments -join " ") -WorkingDirectory $player `
		-RedirectStandardOutput $log -RedirectStandardError (Join-Path $player "play_log_errors.txt") `
		-NoNewWindow -PassThru
	# Windows PowerShell keeps the exit code only when the handle is opened before the process ends.
	$null = $process.Handle
	$process.WaitForExit()
	if ($process.ExitCode -ne 0) {
		Show-Message ("NHL 27 stopped unexpectedly (code $($process.ExitCode)).`n`nThe log is play_log.txt in`n$player`n`n" +
			"Use Report a problem in the CrossCrease launcher to send it.") "Warning"
		exit 1
	}
} catch {
	Stop-Start "NHL 27 could not start: $($_.Exception.Message)"
}
