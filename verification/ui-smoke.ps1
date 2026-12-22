# UI smoke test for FireDrop 1.2.7: empty-state layout and persistent favorites.
param([string]$Exe = "")

if ([string]::IsNullOrWhiteSpace($Exe)) {
    $Exe = Join-Path (Split-Path -Parent $PSScriptRoot) "dist\FireDrop.exe"
}
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing

function Find-ById($Root, [string]$Id) {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Id)
    return $Root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
}

function Invoke-Element($Element) {
    $pattern = $Element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
    $pattern.Invoke()
}

function Set-Value($Element, [string]$Value) {
    $pattern = $Element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    $pattern.SetValue($Value)
}

function Save-Window($ProcessId, [string]$Path) {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $ProcessId)
    $window = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
        [System.Windows.Automation.TreeScope]::Children, $condition)
    $bounds = $window.Current.BoundingRectangle
    $bitmap = New-Object System.Drawing.Bitmap([int]$bounds.Width, [int]$bounds.Height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.CopyFromScreen([int]$bounds.X, [int]$bounds.Y, 0, 0, $bitmap.Size)
        $bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    } finally {
        $graphics.Dispose()
        $bitmap.Dispose()
    }
}

$proc = $null
$testEndpoint = "127.0.0.1:47820"
try {
    $originalAppData = $env:APPDATA
    $testRoot = Join-Path $PSScriptRoot "runtime-ui"
    Remove-Item $testRoot -Recurse -Force -ErrorAction SilentlyContinue
    $env:APPDATA = Join-Path $testRoot "Roaming"
    $settingsDir = Join-Path $testRoot "Data"
    $env:FIREDROP_DATA_DIR = $settingsDir
    $settingsPath = Join-Path $settingsDir "settings.json"
    $save = Join-Path $testRoot "Downloads\FireDrop"
    New-Item -ItemType Directory -Force -Path $settingsDir,$save | Out-Null
    @{ saveFolder = $save; port = 47820; deviceName = "FireDrop-test"; language = "ru" } |
        ConvertTo-Json | Set-Content $settingsPath -Encoding UTF8

    $stdout = Join-Path $PSScriptRoot "ui-smoke.stdout.log"
    $stderr = Join-Path $PSScriptRoot "ui-smoke.stderr.log"
    $proc = Start-Process -FilePath $Exe -PassThru -RedirectStandardOutput $stdout -RedirectStandardError $stderr

    $win = $null
    for ($i = 0; $i -lt 50 -and $null -eq $win; $i++) {
        Start-Sleep -Milliseconds 250
        $condition = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
        $win = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
            [System.Windows.Automation.TreeScope]::Children, $condition)
    }
    if ($null -eq $win) { throw "Main window did not appear" }

    Start-Sleep -Milliseconds 1000
    $search = Find-ById $win "SearchBox"
    $empty = Find-ById $win "EmptyTitleText"
    if ($null -eq $search -or $null -eq $empty) { throw "Search or empty state not found" }
    if ($empty.Current.BoundingRectangle.Top -lt $search.Current.BoundingRectangle.Bottom - 1) {
        throw "Empty state overlaps the search row"
    }
    Write-Host "PASS: empty state is below the search row"
    Save-Window $proc.Id (Join-Path $PSScriptRoot "release-1.2.7-window.png")

    Invoke-Element (Find-ById $win "SendToPhoneButton")
    Start-Sleep -Milliseconds 500
    Set-Value (Find-ById $win "SendAddressBox") $testEndpoint
    Start-Sleep -Milliseconds 200
    $toggle = Find-ById $win "FavoriteToggleButton"
    Write-Host "Favorite toggle enabled=$($toggle.Current.IsEnabled) name=$($toggle.Current.Name)"
    Invoke-Element $toggle
    Start-Sleep -Milliseconds 400
    Write-Host "Favorite toggle after click=$($toggle.Current.Name)"

    $settings = Get-Content $settingsPath -Raw | ConvertFrom-Json
    $saved = @($settings.favoriteDevices | Where-Object { $_.host -eq "127.0.0.1" -and $_.port -eq 47820 })
    if ($saved.Count -ne 1) { throw "Favorite was not persisted" }
    if ($saved[0].PSObject.Properties.Name -contains "pin") { throw "PIN must not be stored in a favorite" }
    Write-Host "PASS: favorite saved without a PIN"
    Save-Window $proc.Id (Join-Path $PSScriptRoot "release-1.2.7-favorites.png")

    Invoke-Element (Find-ById $win "CloseSendButton")
    Start-Sleep -Milliseconds 300
    Invoke-Element (Find-ById $win "SendToPhoneButton")
    Start-Sleep -Milliseconds 400
    $favorites = Find-ById $win "FavoriteDevicesList"
    if ($null -eq $favorites) { throw "Favorites list not found after reopening" }
    $all = $favorites.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.Condition]::TrueCondition)
    $found = $false
    foreach ($element in $all) {
        if ($element.Current.Name.Contains($testEndpoint)) { $found = $true; break }
    }
    if (-not $found) { throw "Saved favorite not visible after reopening" }
    Write-Host "PASS: favorite restored in the send panel"

    Invoke-Element (Find-ById $win "FavoriteToggleButton")
    Start-Sleep -Milliseconds 300
    $settings = Get-Content $settingsPath -Raw | ConvertFrom-Json
    $remaining = @($settings.favoriteDevices | Where-Object { $_.host -eq "127.0.0.1" -and $_.port -eq 47820 })
    if ($remaining.Count -ne 0) { throw "Favorite was not removed" }
    Write-Host "PASS: favorite removal persisted"

    Invoke-Element (Find-ById $win "CloseSendButton")
    Start-Sleep -Milliseconds 300
    Invoke-Element (Find-ById $win "AboutButton")
    Start-Sleep -Milliseconds 400
    $updateButton = Find-ById $win "CheckUpdateButton"
    if ($null -eq $updateButton) { throw "Update button not found" }
    Invoke-Element $updateButton
    $updateStatus = Find-ById $win "UpdateStatusText"
    if ($null -eq $updateStatus) { throw "Update status did not appear" }
    $latestMarker = -join ([char[]](0x0430,0x043A,0x0442,0x0443,0x0430,0x043B,0x044C,0x043D,0x0430,0x044F,0x0020,0x0432,0x0435,0x0440,0x0441,0x0438,0x044F))
    $latest = $false
    for ($i = 0; $i -lt 60 -and -not $latest; $i++) {
        Start-Sleep -Milliseconds 500
        $latest = $updateStatus.Current.Name.Contains($latestMarker)
    }
    if (-not $latest) { throw "Latest-version state not shown: $($updateStatus.Current.Name)" }
    Write-Host "PASS: GitHub update check reports the current version"
    Save-Window $proc.Id (Join-Path $PSScriptRoot "release-1.2.7-about.png")
} finally {
    if ($null -ne $proc -and -not $proc.HasExited) {
        $proc.CloseMainWindow() | Out-Null
        if (-not $proc.WaitForExit(5000)) { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue }
    }
    if (Test-Path $settingsPath) {
        $settings = Get-Content $settingsPath -Raw | ConvertFrom-Json
        if ($settings.PSObject.Properties.Name -contains "favoriteDevices") {
            $settings.favoriteDevices = @($settings.favoriteDevices | Where-Object {
                -not ($_.host -eq "127.0.0.1" -and $_.port -eq 47820) })
            $settings | ConvertTo-Json -Depth 10 | Set-Content $settingsPath -Encoding UTF8
        }
    }
    $env:APPDATA = $originalAppData
}
