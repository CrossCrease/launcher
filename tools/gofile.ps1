param(
    [switch]$Setup,
    [switch]$Scan,
    [switch]$Review,
    [switch]$Forget,
    [string]$Title,
    [string]$FileId,
    [string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$folder = Join-Path $env:LOCALAPPDATA 'CrossCrease-Operator'
$path = Join-Path $folder 'gofile.dpapi'
if ($Review) {
    if ($Setup -or $Scan -or $Forget -or $Title -or $FileId -or $OutputDirectory) {
        throw 'Run -Review by itself.'
    }
    python -B (Join-Path $PSScriptRoot 'gofile_inventory.py') --review
    if ($LASTEXITCODE) { throw 'Cannot review saved inventory. Run -Scan first.' }
    return
}
if ($Scan -and ($Setup -or $Forget -or $Title -or $FileId -or $OutputDirectory)) {
    throw 'Run -Scan by itself.'
}
if ($Forget) {
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    return
}
if ($Setup) {
    Add-Type -AssemblyName System.Windows.Forms
    $dialog = New-Object Windows.Forms.Form
    $dialog.Text = 'CrossCrease - GoFile API setup'
    $dialog.StartPosition = 'CenterScreen'
    $dialog.AutoScaleMode = 'Dpi'
    $dialog.ClientSize = New-Object Drawing.Size(480, 145)
    $dialog.TopMost = $true
    $label = New-Object Windows.Forms.Label
    $label.SetBounds(14, 14, 450, 41)
    $label.Text = "Enter your GoFile API token to check your packages. Once verified, it will be saved encrypted for this Windows account."
    $box = New-Object Windows.Forms.TextBox
    $box.UseSystemPasswordChar = $true
    $box.SetBounds(14, 60, 450, 25)
    $ok = New-Object Windows.Forms.Button
    $ok.Text = 'Verify and save'
    $ok.SetBounds(324, 98, 140, 32)
    $ok.DialogResult = 'OK'
    $dialog.AcceptButton = $ok
    $dialog.Controls.AddRange(@($label, $box, $ok))
    try {
        if ($dialog.ShowDialog() -ne 'OK' -or !$box.Text.Trim()) { throw 'Setup cancelled.' }
        $secret = ConvertTo-SecureString $box.Text.Trim() -AsPlainText -Force
    } finally { $box.Clear(); $dialog.Dispose() }
} else {
    $secret = Get-Content -LiteralPath $path | ConvertTo-SecureString
}
$previous = $env:GOFILE_TOKEN
try {
    $env:GOFILE_TOKEN = [Net.NetworkCredential]::new('', $secret).Password
    if ($Setup) {
        python -B (Join-Path $PSScriptRoot 'gofile_inventory.py') --verify
        if ($LASTEXITCODE) { throw 'GoFile verification failed. Credential unchanged.' }
        New-Item -ItemType Directory -Force -Path $folder | Out-Null
        ConvertFrom-SecureString $secret | Set-Content -LiteralPath $path -Encoding Ascii
    }
    if ($Scan) {
        python -B (Join-Path $PSScriptRoot 'gofile_inventory.py') --scan
    } elseif ($Title -or $FileId -or $OutputDirectory) {
        if (!$Title -or !$FileId -or !$OutputDirectory -or $Setup) { throw 'Supply all three link parameters separately from setup.' }
        python -B (Join-Path $PSScriptRoot 'gofile_link.py') $Title $FileId $OutputDirectory
    } else {
        python -B (Join-Path $PSScriptRoot 'gofile_inventory.py')
    }
    if ($LASTEXITCODE) { throw 'GoFile request failed.' }
} finally {
    $env:GOFILE_TOKEN = $previous
    $secret.Dispose()
}
