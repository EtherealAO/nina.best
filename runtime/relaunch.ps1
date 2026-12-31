param([int]$WaitPid, [string]$Url)
$ErrorActionPreference = 'SilentlyContinue'
$log = Join-Path $PSScriptRoot 'relaunch.log'
try { Add-Content -LiteralPath $log -Value ("{0} waiting pid={1}" -f (Get-Date -Format 'HH:mm:ss'), $WaitPid) } catch {}
try { Wait-Process -Id $WaitPid -Timeout 30 } catch {}
Start-Sleep -Milliseconds 800
try { Start-Process -FilePath $Url; Add-Content -LiteralPath $log -Value ("{0} launch requested {1}" -f (Get-Date -Format 'HH:mm:ss'), $Url) } catch { Add-Content -LiteralPath $log -Value ("{0} launch failed: {1}" -f (Get-Date -Format 'HH:mm:ss'), $_.Exception.Message) }
