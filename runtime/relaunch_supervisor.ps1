param(
    [int]$WaitPid,
    [string]$Url,
    [string]$GameExePath,
    [string]$StatePath,
    [int]$Failure = 0,
    [string]$Reason = "normal"
)

$ErrorActionPreference = "SilentlyContinue"
$env:ELECTRON_RUN_AS_NODE = $null
$log = Join-Path $PSScriptRoot "relaunch.log"
$stopFlag = Join-Path $PSScriptRoot "game_stop.flag"
$maxAttempts = 6

function Write-Log {
    param([string]$message)
    try {
        Add-Content -LiteralPath $log -Value ("{0} {1}" -f (Get-Date -Format "HH:mm:ss"), $message)
    } catch { }
}

function Read-Attempts {
    param([string]$path)
    $n = 0
    try {
        if ($path -and (Test-Path -LiteralPath $path)) {
            $state = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($null -ne $state.attempts) { $n = [int]$state.attempts }
        }
    } catch { $n = 0 }
    if ($n -lt 0) { $n = 0 }
    return $n
}

function Save-Attempts {
    param([string]$path, [int]$attempts)
    if (-not $path) { return }
    try {
        $state = @{
            attempts = $attempts
            lastReason = $Reason
            updatedAt = (Get-Date).ToString("o")
        }
        $state | ConvertTo-Json -Compress | Set-Content -LiteralPath $path -Encoding UTF8
    } catch { }
}

function Get-BackoffSeconds {
    param([int]$attempt)
    $base = 300
    switch ($attempt) {
        1 { $base = 30 }
        2 { $base = 60 }
        3 { $base = 120 }
        default { $base = 300 }
    }
    $factor = Get-Random -Minimum 0.8 -Maximum 1.2
    return [int][Math]::Round($base * $factor)
}

function Get-GameProcess {
    param([string]$exePath, [int]$oldPid)
    try {
        $name = [IO.Path]::GetFileNameWithoutExtension($exePath)
        if ([string]::IsNullOrWhiteSpace($name)) { return $null }
        return Get-Process -Name $name -ErrorAction SilentlyContinue |
            Where-Object { $_.Id -ne $oldPid } |
            Select-Object -First 1
    } catch {
        return $null
    }
}

function Wait-WithStop {
    param([int]$seconds)
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        if (Test-Path -LiteralPath $stopFlag) { return $false }
        Start-Sleep -Milliseconds 500
    }
    return $true
}

Write-Log ("supervisor start waitPid={0} reason={1} failure={2} exe={3}" -f $WaitPid, $Reason, $Failure, $GameExePath)
if (Test-Path -LiteralPath $stopFlag) {
    Write-Log "supervisor stopped by game_stop.flag before wait"
    return
}
try { Wait-Process -Id $WaitPid -Timeout 30 } catch { }
Start-Sleep -Milliseconds 800
if (Test-Path -LiteralPath $stopFlag) {
    Write-Log "supervisor stopped by game_stop.flag after wait"
    return
}

$attempts = Read-Attempts $StatePath
if ($Failure -ne 0) {
    $attempts = [int]$attempts + 1
    Save-Attempts $StatePath $attempts
    if ($attempts -gt $maxAttempts) {
        Write-Log ("supervisor stop max-attempts={0} reason={1}" -f $attempts, $Reason)
        return
    }
    $wait = Get-BackoffSeconds $attempts
    Write-Log ("supervisor pre-wait seconds={0} attempts={1} reason={2}" -f $wait, $attempts, $Reason)
    if (-not (Wait-WithStop $wait)) {
        Write-Log "supervisor stopped by game_stop.flag during pre-wait"
        return
    }
}

while ($true) {
    if (Test-Path -LiteralPath $stopFlag) {
        Write-Log "supervisor stopped by game_stop.flag before launch"
        break
    }
    Write-Log ("supervisor launch attempts={0} reason={1}" -f $attempts, $Reason)
    try {
        Start-Process -FilePath $Url
    } catch {
        Write-Log ("supervisor launch-failed {0}" -f $_.Exception.Message)
    }

    $game = $null
    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-Date) -lt $deadline) {
        if (Test-Path -LiteralPath $stopFlag) {
            Write-Log "supervisor stopped by game_stop.flag while waiting game"
            return
        }
        $game = Get-GameProcess $GameExePath $WaitPid
        if ($null -ne $game) { break }
        Start-Sleep -Milliseconds 500
    }

    if ($null -ne $game) {
        Write-Log ("supervisor game-started pid={0} attempts={1}" -f $game.Id, $attempts)
        break
    }

    $attempts = [int]$attempts + 1
    Save-Attempts $StatePath $attempts
    if ($attempts -gt $maxAttempts) {
        Write-Log ("supervisor stop max-attempts={0} reason={1}" -f $attempts, $Reason)
        break
    }

    $wait = Get-BackoffSeconds $attempts
    Write-Log ("supervisor no-game wait={0} attempts={1} reason={2}" -f $wait, $attempts, $Reason)
    if (-not (Wait-WithStop $wait)) {
        Write-Log "supervisor stopped by game_stop.flag during retry wait"
        return
    }
}

