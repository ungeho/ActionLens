# Copyright (C) 2026 kudryavka
# SPDX-License-Identifier: AGPL-3.0-or-later
# icon.svg から icon.png(512×512、背景は透明)を作る。Microsoft Edge を画面なしで使う。
$ErrorActionPreference = 'Stop'
$edge = "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"
$svg = Join-Path $PSScriptRoot 'icon.svg'
$png = Join-Path $PSScriptRoot 'icon.png'
$profileDir = Join-Path ([IO.Path]::GetTempPath()) "actionlens-icon-$PID"
$arguments = '--headless=new', "--user-data-dir=`"$profileDir`"", '--hide-scrollbars', '--force-device-scale-factor=1',
    '--default-background-color=00000000', '--window-size=512,512', "--screenshot=`"$png`"", ([Uri]$svg).AbsoluteUri
Start-Process $edge -ArgumentList $arguments -Wait -WindowStyle Hidden
Remove-Item -Recurse -Force $profileDir -ErrorAction SilentlyContinue
$bytes = [IO.File]::ReadAllBytes($png)
$size = { param($at) [BitConverter]::ToUInt32([byte[]]($bytes[$at + 3], $bytes[$at + 2], $bytes[$at + 1], $bytes[$at]), 0) }
if ((& $size 16) -ne 512 -or (& $size 20) -ne 512) { throw "大きさが 512×512 ではありません: $(& $size 16)×$(& $size 20)" }
Write-Output "$png ($($bytes.Length) バイト)"
