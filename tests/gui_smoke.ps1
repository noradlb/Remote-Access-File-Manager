param(
    [string]$Dist = (Join-Path $PSScriptRoot '..\dist'),
    [switch]$KeepArtifacts
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
. (Join-Path $PSScriptRoot 'gui_helpers.ps1')

Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class RfmSmokeNative {
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
}
"@

$script:passed = 0
$script:failed = 0

function Check([string]$Name, [bool]$Condition) {
    if ($Condition) {
        $script:passed++
        Write-Host "[PASS] $Name"
    } else {
        $script:failed++
        Write-Host "[FAIL] $Name"
    }
}

function Stop-RfmProcesses {
    Get-Process -Name FileManagerServer, FileManagerAgent -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 500
}

function Find-Control([IntPtr]$Root, [string]$Text, [string]$ClassLike = '', [bool]$VisibleOnly = $true) {
    foreach ($h in [RfmGui]::Descendants($Root)) {
        if ($VisibleOnly -and -not [RfmGui]::IsWindowVisible($h)) { continue }
        if ($ClassLike -and ([RfmGui]::Class($h) -notlike $ClassLike)) { continue }
        if ([RfmGui]::Text($h) -eq $Text) { return $h }
    }
    return [IntPtr]::Zero
}

function Find-LabelContaining([IntPtr]$Root, [string]$Part, [bool]$VisibleOnly = $true) {
    foreach ($h in [RfmGui]::Descendants($Root)) {
        if ($VisibleOnly -and -not [RfmGui]::IsWindowVisible($h)) { continue }
        if ([RfmGui]::Class($h) -like '*STATIC*' -and ([RfmGui]::Text($h)).Contains($Part)) { return $h }
    }
    return [IntPtr]::Zero
}

function Click-Custom([IntPtr]$Handle) {
    if ($Handle -eq [IntPtr]::Zero) { throw 'Attempted to click a missing control.' }
    if ([RfmGui]::Class($Handle) -like '*BUTTON*') {
        [RfmGui]::PostMessage($Handle, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
        Start-Sleep -Milliseconds 450
        return
    }
    $size = [RfmGui]::ClientSize($Handle)
    $cx = [int]($size[0] / 2)
    $cy = [int]($size[1] / 2)
    # Move the real cursor over the control so MonsterMcGui hover/click tracking is active,
    # then deliver the click messages directly to that control's window.
    $pt = New-Object RfmGui+POINT
    $pt.X = $cx
    $pt.Y = $cy
    [RfmGui]::ClientToScreen($Handle, [ref]$pt) | Out-Null
    [RfmGui]::SetCursorPos($pt.X, $pt.Y) | Out-Null
    Start-Sleep -Milliseconds 450
    [RfmGui]::ClickAt($Handle, $cx, $cy)
    Start-Sleep -Milliseconds 500
}

function Click-WithRetry([IntPtr]$Main, [IntPtr]$Handle, [scriptblock]$Condition, [int]$Attempts = 3) {
    for ($i = 0; $i -lt $Attempts; $i++) {
        [RfmSmokeNative]::SetWindowPos($Main, [IntPtr](-1), 24, 24, 0, 0, 0x0001 -bor 0x0002 -bor 0x0040) | Out-Null
        [RfmSmokeNative]::SetForegroundWindow($Main) | Out-Null
        Start-Sleep -Milliseconds 350
        Click-Custom $Handle
        if (& $Condition) { return $true }
        Start-Sleep -Milliseconds 500
    }
    return $false
}

function Get-VisibleEdits([IntPtr]$Root) {
    $result = @()
    foreach ($h in [RfmGui]::Descendants($Root)) {
        if (-not [RfmGui]::IsWindowVisible($h)) { continue }
        if ([RfmGui]::Class($h) -like '*EDIT*') {
            $result += New-Object psobject -Property @{ Handle = $h; Text = [RfmGui]::EditText($h) }
        }
    }
    return $result
}

function Wait-ForLabel([IntPtr]$Root, [string]$Part, [int]$TimeoutMs = 10000) {
    return [bool](Wait-For { if ((Find-LabelContaining $Root $Part $true) -ne [IntPtr]::Zero) { return $true }; return $false } $TimeoutMs)
}

function Find-FileListView([IntPtr]$MainWindow) {
    $best = [IntPtr]::Zero
    $bestArea = 0
    foreach ($h in [RfmGui]::Descendants($MainWindow)) {
        if (-not [RfmGui]::IsWindowVisible($h)) { continue }
        if ([RfmGui]::Class($h) -notlike '*Window*') { continue }
        $text = [RfmGui]::Text($h)
        if ($text -ne '') { continue }
        $size = [RfmGui]::ClientSize($h)
        if ($size[0] -gt 500 -and $size[0] -lt 1150 -and $size[1] -gt 220 -and $size[1] -lt 600) {
            $area = $size[0] * $size[1]
            if ($area -gt $bestArea) { $bestArea = $area; $best = $h }
        }
    }
    return $best
}

function New-TestPdf([string]$Path) {
    $content = 'BT /F1 18 Tf 24 100 Td (Preview Test PDF) Tj ET'
    $objs = @(
        '<< /Type /Catalog /Pages 2 0 R >>',
        '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
        '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>',
        ("<< /Length " + $content.Length + " >>`nstream`n" + $content + "`nendstream"),
        '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>'
    )
    $enc = [System.Text.Encoding]::ASCII
    $ms = New-Object System.IO.MemoryStream
    $head = $enc.GetBytes("%PDF-1.4`n%....`n")
    $ms.Write($head, 0, $head.Length)
    $offsets = @()
    for ($i = 0; $i -lt $objs.Count; $i++) {
        $offsets += $ms.Position
        $bytes = $enc.GetBytes(("" + ($i + 1) + " 0 obj`n" + $objs[$i] + "`nendobj`n"))
        $ms.Write($bytes, 0, $bytes.Length)
    }
    $xrefPos = $ms.Position
    $xref = "xref`n0 " + ($objs.Count + 1) + "`n0000000000 65535 f `n"
    foreach ($off in $offsets) { $xref += ('{0:D10} 00000 n ' -f $off) + "`n" }
    $xref += "trailer`n<< /Size " + ($objs.Count + 1) + " /Root 1 0 R >>`nstartxref`n" + $xrefPos + "`n%%EOF`n"
    $tail = $enc.GetBytes($xref)
    $ms.Write($tail, 0, $tail.Length)
    [System.IO.File]::WriteAllBytes($Path, $ms.ToArray())
    $ms.Dispose()
}

function Get-IniValue([string]$Path, [string]$Key) {
    foreach ($line in (Get-Content -LiteralPath $Path -Encoding UTF8)) {
        if ($line -match ('^\s*' + [regex]::Escape($Key) + '\s*=(.*)$')) { return $Matches[1].Trim() }
    }
    return $null
}

$distFull = (Resolve-Path -LiteralPath $Dist).Path
$prodServer = @{}
foreach ($line in (Get-Content -LiteralPath (Join-Path $distFull 'server.ini') -Encoding UTF8)) {
    if ($line -match '^\s*([^#;=\s][^=]*?)\s*=(.*)$') { $prodServer[$Matches[1].Trim()] = $Matches[2].Trim() }
}
$prodAgent = @{}
foreach ($line in (Get-Content -LiteralPath (Join-Path $distFull 'agent.ini') -Encoding UTF8)) {
    if ($line -match '^\s*([^#;=\s][^=]*?)\s*=(.*)$') { $prodAgent[$Matches[1].Trim()] = $Matches[2].Trim() }
}
$suffix = [Guid]::NewGuid().ToString('N').Substring(0, 8)
$testRoot = Join-Path $PSScriptRoot ('bin\gui-' + $suffix)
$shared = Join-Path $testRoot 'shared'
$remoteFolderName = '0_gui_' + $suffix
$remoteFolderPath = Join-Path $shared $remoteFolderName
$previewFolderName = '0_prev_' + $suffix
$previewFolderPath = Join-Path $shared $previewFolderName
$buildRoot = Join-Path $testRoot 'builds'
$appDir = Join-Path $testRoot 'app'
$server = $null
$originalAgent = $null
$generatedAgent = $null

try {
    Stop-RfmProcesses
    New-Item -ItemType Directory -Force -Path $buildRoot, $shared, $previewFolderPath | Out-Null
    # Safe preview fixtures: text, PNG image and a minimal single-page PDF.
    [System.IO.File]::WriteAllText((Join-Path $previewFolderPath 'a-preview-note.txt'),
        "RFM preview text marker PREVIEW-MARKER-12345`r`nسطر عربي للمعاينة.`r`n", (New-Object System.Text.UTF8Encoding($false)))
    $previewBmp = New-Object System.Drawing.Bitmap 320, 200
    $previewG = [System.Drawing.Graphics]::FromImage($previewBmp)
    $previewG.Clear([System.Drawing.Color]::FromArgb(15, 23, 42))
    $previewBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(34, 211, 238))
    $previewG.FillEllipse($previewBrush, 100, 40, 120, 120)
    $previewBrush.Dispose()
    $previewG.Dispose()
    $previewBmp.Save((Join-Path $previewFolderPath 'b-preview-image.png'), [System.Drawing.Imaging.ImageFormat]::Png)
    $previewBmp.Dispose()
    New-TestPdf (Join-Path $previewFolderPath 'c-preview-doc.pdf')
    # Run against a private copy of dist so changing server.ini during the test never touches the real build.
    New-Item -ItemType Directory -Force -Path $appDir | Out-Null
    Copy-Item -Path (Join-Path $distFull '*') -Destination $appDir -Recurse -Force
    Remove-Item -LiteralPath (Join-Path $appDir 'server.log'), (Join-Path $appDir 'agent.log') -Force -ErrorAction SilentlyContinue
    # Force deterministic defaults in the private copy, even if the user changed the live dist settings.
    $appServerIni = Join-Path $appDir 'server.ini'
    $serverLines = @(Get-Content -LiteralPath $appServerIni -Encoding UTF8 | ForEach-Object {
        if ($_ -match '^\s*ListenAddress=') { 'ListenAddress=0.0.0.0' }
        elseif ($_ -match '^\s*Port=') { 'Port=4545' }
        else { $_ }
    })
    Set-Content -LiteralPath $appServerIni -Value $serverLines -Encoding UTF8
    $appAgentIni = Join-Path $appDir 'agent.ini'
    $agentLines = @(Get-Content -LiteralPath $appAgentIni -Encoding UTF8 | ForEach-Object {
        if ($_ -match '^\s*Host=') { 'Host=127.0.0.1' }
        elseif ($_ -match '^\s*Port=') { 'Port=4545' }
        elseif ($_ -match '^\s*SharedFolder=') { 'SharedFolder=' + $shared }
        else { $_ }
    })
    Set-Content -LiteralPath $appAgentIni -Value $agentLines -Encoding UTF8

    $server = Start-Process -FilePath (Join-Path $appDir 'FileManagerServer.exe') -WorkingDirectory $appDir -PassThru
    $procId = [uint32]$server.Id
    $mainRaw = Wait-For {
        $p = Get-Process -Id $procId -ErrorAction SilentlyContinue
        if ($p -and $p.MainWindowHandle -ne [IntPtr]::Zero) { return $p.MainWindowHandle }
        return $null
    } 10000
    if ($null -eq $mainRaw) { throw 'Server window did not appear.' }
    $main = [IntPtr]$mainRaw
    # A real user activates the window before clicking; do the same for reliable custom-button clicks.
    [RfmSmokeNative]::SetWindowPos($main, [IntPtr](-1), 24, 24, 0, 0, 0x0001 -bor 0x0002 -bor 0x0040) | Out-Null
    [RfmSmokeNative]::SetForegroundWindow($main) | Out-Null
    Start-Sleep -Milliseconds 700

    $originalAgent = Start-Process -FilePath (Join-Path $appDir 'FileManagerAgent.exe') -WorkingDirectory $appDir -PassThru
    $connected = Wait-For { if ((Get-AgentCount $main) -ge 1) { return $true }; return $false } 15000
    Check 'agent connects and appears in the devices list' ([bool]$connected)
    if (-not $connected) { throw 'The agent did not connect.' }
    $filesLoaded = Wait-ForLabel $main 'جاهز' 10000
    Check 'files page loads the shared folder (status ready)' $filesLoaded

    # ---- Quick system paths --------------------------------------------------
    $quickTempRaw = Wait-For {
        $b = Find-Control $main 'الملفات المؤقتة'
        if ($b -ne [IntPtr]::Zero -and [RfmGui]::IsWindowEnabled($b)) { return $b }
        return $null
    } 10000
    Check 'quick paths include the Temp location' ($null -ne $quickTempRaw)
    if ($null -ne $quickTempRaw) {
        Click-Custom ([IntPtr]$quickTempRaw)
        $tempRoot = [System.IO.Path]::GetTempPath().TrimEnd('\')
        $onTemp = Wait-For {
            $pathOk = $false
            foreach ($h in [RfmGui]::Descendants($main)) {
                if ([RfmGui]::IsWindowVisible($h) -and [RfmGui]::Class($h) -like '*EDIT*' -and [RfmGui]::EditText($h) -eq $tempRoot) { $pathOk = $true }
            }
            $refresh = Find-Control $main 'تحديث'
            if ($pathOk -and $refresh -ne [IntPtr]::Zero -and [RfmGui]::IsWindowEnabled($refresh) -and (Find-LabelContaining $main 'جاهز' $true) -ne [IntPtr]::Zero) { return $true }
            return $false
        } 15000
        Check 'quick Temp buttons navigate directly to the Temp folder' ([bool]$onTemp)

        $quickShared = Find-Control $main 'المجلد المشترك'
        if ($quickShared -ne [IntPtr]::Zero) {
            Click-Custom $quickShared
            $sharedRoot = $shared.TrimEnd('\')
            $backShared = Wait-For {
                $pathOk = $false
                foreach ($h in [RfmGui]::Descendants($main)) {
                    if ([RfmGui]::IsWindowVisible($h) -and [RfmGui]::Class($h) -like '*EDIT*' -and [RfmGui]::EditText($h) -eq $sharedRoot) { $pathOk = $true }
                }
                $refresh = Find-Control $main 'تحديث'
                if ($pathOk -and $refresh -ne [IntPtr]::Zero -and [RfmGui]::IsWindowEnabled($refresh) -and (Find-LabelContaining $main 'جاهز' $true) -ne [IntPtr]::Zero) { return $true }
                return $false
            } 10000
            Check 'quick Shared Folder buttons return to the shared folder' ([bool]$backShared)
        } else {
            Check 'quick Shared Folder buttons return to the shared folder' $false
        }
    }

    # ---- Safe read-only preview: text, image and PDF -------------------------
    $previewDialogTitle = 'معاينة آمنة'
    $fileList = Find-FileListView $main
    Check 'file list control is available' ($fileList -ne [IntPtr]::Zero)
    $previewFolderOpened = $false
    if ($fileList -ne [IntPtr]::Zero) {
        $inPreviewFolder = {
            $target = $previewFolderPath.TrimEnd('\')
            $pathOk = $false
            foreach ($h in [RfmGui]::Descendants($main)) {
                if ([RfmGui]::IsWindowVisible($h) -and [RfmGui]::Class($h) -like '*EDIT*' -and [RfmGui]::EditText($h) -eq $target) { $pathOk = $true }
            }
            return ($pathOk -and (Find-LabelContaining $main 'جاهز' $true) -ne [IntPtr]::Zero)
        }
        Start-Sleep -Milliseconds 300
        for ($attempt = 0; $attempt -lt 4; $attempt++) {
            if (& $inPreviewFolder) { $previewFolderOpened = $true; break }
            [RfmGui]::ClickAt($fileList, 120, 59)
            Start-Sleep -Milliseconds 300
            if ($attempt -eq 0 -or $attempt -eq 2) {
                [RfmGui]::DoubleClickAt($fileList, 120, 59)
            } else {
                [RfmGui]::PostMessage($fileList, 0x0100, [IntPtr]0x0D, [IntPtr]::Zero) | Out-Null
                [RfmGui]::PostMessage($fileList, 0x0101, [IntPtr]0x0D, [IntPtr]::Zero) | Out-Null
            }
            $previewFolderOpened = Wait-For { & $inPreviewFolder } 2500
        }
    }
    Check 'preview test folder opens in the file list' ([bool]$previewFolderOpened)

    if ($previewFolderOpened) {
        # Row 0: text file. Select it and open the preview from the toolbar button.
        [RfmGui]::ClickAt($fileList, 120, 59)
        Start-Sleep -Milliseconds 450
        $previewEnabled = Wait-For {
            $b = Find-Control $main 'معاينة'
            if ($b -ne [IntPtr]::Zero -and [RfmGui]::IsWindowEnabled($b)) { return $true }
            return $false
        } 4000
        Check 'Preview button enables for a selected file' ([bool]$previewEnabled)
        $previewButton = Find-Control $main 'معاينة'
        if ($previewButton -eq [IntPtr]::Zero) { throw 'Preview button not found.' }

        Click-Custom $previewButton
        $textDlgRaw = Wait-For {
            $d = [RfmGui]::FindTop($procId, $previewDialogTitle, $main)
            if ($d -ne [IntPtr]::Zero) { return $d }
            return $null
        } 10000
        Check 'text preview opens the dark preview dialog' ($null -ne $textDlgRaw)
        if ($null -ne $textDlgRaw) {
            $textDlg = [IntPtr]$textDlgRaw
            Start-Sleep -Milliseconds 500
            $markerFound = $false
            foreach ($h in [RfmGui]::Descendants($textDlg)) {
                if ([RfmGui]::Class($h) -like '*RICHEDIT*') {
                    $content = [RfmGui]::EditText($h)
                    if ($content -like '*PREVIEW-MARKER-12345*') { $markerFound = $true }
                }
            }
            Check 'text preview shows the file content read-only' $markerFound
            $closePreview = Find-Control $textDlg 'إغلاق'
            if ($closePreview -ne [IntPtr]::Zero) { Click-Custom $closePreview }
            $textDlgClosed = Wait-For { if (-not [RfmGui]::IsWindow($textDlg)) { return $true }; return $false } 5000
            Check 'preview dialog closes with the Close button' ([bool]$textDlgClosed)
        }

        # Row 1: PNG image.
        [RfmGui]::ClickAt($fileList, 120, 97)
        Start-Sleep -Milliseconds 450
        $previewButton = Find-Control $main 'معاينة'
        Click-Custom $previewButton
        $imageDlgRaw = Wait-For {
            $d = [RfmGui]::FindTop($procId, $previewDialogTitle, $main)
            if ($d -ne [IntPtr]::Zero) { return $d }
            return $null
        } 10000
        Check 'image preview opens the dark preview dialog' ($null -ne $imageDlgRaw)
        if ($null -ne $imageDlgRaw) {
            $imageDlg = [IntPtr]$imageDlgRaw
            $imageInfoShown = Wait-For {
                $label = Find-LabelContaining $imageDlg 'بكسل' $true
                $zoom = Find-Control $imageDlg 'الحجم الفعلي'
                if ($label -ne [IntPtr]::Zero -and $zoom -ne [IntPtr]::Zero) { return $true }
                return $false
            } 6000
            Check 'image preview shows decoded dimensions and zoom control' ([bool]$imageInfoShown)
            $closePreview = Find-Control $imageDlg 'إغلاق'
            if ($closePreview -ne [IntPtr]::Zero) { Click-Custom $closePreview }
            [void](Wait-For { if (-not [RfmGui]::IsWindow($imageDlg)) { return $true }; return $false } 5000)
        }

        # Row 2: single-page PDF rendered by the built-in Windows.Data.Pdf engine.
        [RfmGui]::ClickAt($fileList, 120, 135)
        Start-Sleep -Milliseconds 450
        $previewButton = Find-Control $main 'معاينة'
        Click-Custom $previewButton
        $pdfDlgRaw = Wait-For {
            $d = [RfmGui]::FindTop($procId, $previewDialogTitle, $main)
            if ($d -ne [IntPtr]::Zero) { return $d }
            return $null
        } 10000
        Check 'PDF preview opens the dark preview dialog' ($null -ne $pdfDlgRaw)
        if ($null -ne $pdfDlgRaw) {
            $pdfDlg = [IntPtr]$pdfDlgRaw
            $pdfRendered = Wait-For {
                if ((Find-LabelContaining $pdfDlg 'صفحة 1 من 1' $true) -ne [IntPtr]::Zero) { return $true }
                return $false
            } 20000
            Check 'PDF preview renders the first page entirely in-app' ([bool]$pdfRendered)
            if (-not $pdfRendered) {
                foreach ($h in [RfmGui]::Descendants($pdfDlg)) {
                    if ([RfmGui]::Class($h) -like '*STATIC*') {
                        $t = [RfmGui]::Text($h)
                        if ($t -ne '') { Write-Host ("  preview dialog label: " + $t) }
                    }
                }
            }
            $closePreview = Find-Control $pdfDlg 'إغلاق'
            if ($closePreview -ne [IntPtr]::Zero) { Click-Custom $closePreview }
            [void](Wait-For { if (-not [RfmGui]::IsWindow($pdfDlg)) { return $true }; return $false } 5000)
        }

        # Return to the shared folder root for the remaining Builder tests.
        $quickShared = Find-Control $main 'المجلد المشترك'
        if ($quickShared -ne [IntPtr]::Zero) { Click-Custom $quickShared }
        $sharedRoot = $shared.TrimEnd('\')
        $backSharedAfterPreview = Wait-For {
            $pathOk = $false
            foreach ($h in [RfmGui]::Descendants($main)) {
                if ([RfmGui]::IsWindowVisible($h) -and [RfmGui]::Class($h) -like '*EDIT*' -and [RfmGui]::EditText($h) -eq $sharedRoot) { $pathOk = $true }
            }
            $refresh = Find-Control $main 'تحديث'
            return ($pathOk -and $refresh -ne [IntPtr]::Zero -and [RfmGui]::IsWindowEnabled($refresh) -and
                (Find-LabelContaining $main 'جاهز' $true) -ne [IntPtr]::Zero)
        } 10000
        Check 'files page returns to the shared folder after preview' ([bool]$backSharedAfterPreview)
    }

    # ---- Builder tab ---------------------------------------------------------
    $tabBuilder = Find-Control $main 'Builder'
    if ($tabBuilder -eq [IntPtr]::Zero) { throw 'Builder tab not found.' }
    $builderVisible = Click-WithRetry $main $tabBuilder {
        foreach ($e in @(Get-VisibleEdits $main)) { if ($e.Text -match '^\d{1,3}(\.\d{1,3}){3}$') { return $true } }
        return $false
    }
    Check 'Builder tab opens the builder page' ([bool]$builderVisible)
    if (-not $builderVisible) { throw 'The builder page did not become visible.' }

    $visibleEdits = @(Get-VisibleEdits $main)
    $hostEdit = [IntPtr]::Zero
    $portEdit = [IntPtr]::Zero
    $displayEdit = [IntPtr]::Zero
    $sharedEdit = [IntPtr]::Zero
    $outputEdit = [IntPtr]::Zero
    foreach ($e in $visibleEdits) {
        if ($e.Text -eq '4545' -and $portEdit -eq [IntPtr]::Zero) { $portEdit = $e.Handle }
        elseif ($e.Text -like '%USERPROFILE%*') { $sharedEdit = $e.Handle }
        elseif ($e.Text -like '*RemoteFileManager-Builds*') { $outputEdit = $e.Handle }
        elseif ($e.Text -eq '') { $displayEdit = $e.Handle }
        elseif ($e.Text -match '^\d{1,3}(\.\d{1,3}){3}$') { $hostEdit = $e.Handle }
    }
    Check 'builder fields and IP chips are present' ($hostEdit -ne [IntPtr]::Zero -and $portEdit -ne [IntPtr]::Zero -and
        $displayEdit -ne [IntPtr]::Zero -and $sharedEdit -ne [IntPtr]::Zero -and $outputEdit -ne [IntPtr]::Zero)
    if ($hostEdit -eq [IntPtr]::Zero -or $portEdit -eq [IntPtr]::Zero -or $displayEdit -eq [IntPtr]::Zero -or
        $sharedEdit -eq [IntPtr]::Zero -or $outputEdit -eq [IntPtr]::Zero) { throw 'Not all builder fields could be located.' }

    $loopbackChip = Find-Control $main '127.0.0.1'
    if ($loopbackChip -ne [IntPtr]::Zero) {
        Click-Custom $loopbackChip
        Check 'local IP chip fills the host field' ([RfmGui]::EditText($hostEdit) -eq '127.0.0.1')
    } else {
        Check 'local IP chip fills the host field' $false
    }

    # Invalid host must be refused before creating files.
    [RfmGui]::SetText($hostEdit, 'http://bad')
    Start-Sleep -Milliseconds 250
    $buildButton = Find-Control $main 'إنشاء حزمة الوكيل'
    if ($buildButton -eq [IntPtr]::Zero) { throw 'Build button not found.' }
    Click-Custom $buildButton
    $errorShown = Wait-ForLabel $main 'تعذر الإنشاء' 5000
    Check 'builder rejects an invalid host with an inline error' ($errorShown -and @(Get-ChildItem -LiteralPath $buildRoot -Directory).Count -eq 0)

    # ---- Valid build ---------------------------------------------------------
    [RfmGui]::SetText($hostEdit, '127.0.0.1')
    [RfmGui]::SetText($portEdit, '4545')
    [RfmGui]::SetText($displayEdit, 'GUI Builder Test')
    [RfmGui]::SetText($sharedEdit, $shared)
    [RfmGui]::SetText($outputEdit, $buildRoot)
    Start-Sleep -Milliseconds 350
    Click-Custom $buildButton
    $built = Wait-ForLabel $main 'تم إنشاء الحزمة بنجاح' 12000
    Check 'Build button reports success' ([bool]$built)
    if (-not $built) { throw 'The build did not report success.' }

    $packages = @(Get-ChildItem -LiteralPath $buildRoot -Directory)
    $zips = @(Get-ChildItem -LiteralPath $buildRoot -Filter *.zip -File)
    Check 'builder creates one package folder and one zip' ($packages.Count -eq 1 -and $zips.Count -eq 1)
    if ($packages.Count -ne 1) { throw 'Expected exactly one package folder.' }
    $pkgDir = $packages[0].FullName
    $pkgName = $packages[0].Name
    $zipPath = $zips[0].FullName
    $required = @('FileManagerAgent.exe', 'agent.ini', 'agent.bat', 'agent.vbs', 'README.txt')
    $allThere = $true
    foreach ($file in $required) {
        if (-not (Test-Path -LiteralPath (Join-Path $pkgDir $file) -PathType Leaf)) { $allThere = $false }
    }
    Check 'package contains the five expected files' $allThere

    $builtIni = Join-Path $pkgDir 'agent.ini'
    Check 'generated agent.ini has the chosen IP, port and device name' (
        (Get-IniValue $builtIni 'Host') -eq '127.0.0.1' -and
        (Get-IniValue $builtIni 'Port') -eq '4545' -and
        (Get-IniValue $builtIni 'DisplayName') -eq 'GUI Builder Test' -and
        (Get-IniValue $builtIni 'SharedFolder') -eq $shared)
    Check 'generated agent.ini inherits the server token and certificate pin' (
        (Get-IniValue $builtIni 'Token') -eq $prodServer['Token'] -and
        (Get-IniValue $builtIni 'CertSha256') -eq $prodAgent['CertSha256'])
    Check 'generated agent executable matches the shipped agent' (
        (Get-FileHash -LiteralPath (Join-Path $pkgDir 'FileManagerAgent.exe') -Algorithm SHA256).Hash -eq
        (Get-FileHash -LiteralPath (Join-Path $appDir 'FileManagerAgent.exe') -Algorithm SHA256).Hash)

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
    try {
        $zipNames = @($zip.Entries | ForEach-Object { $_.FullName })
        Check 'generated zip contains the package files' ($zip.Entries.Count -eq 5 -and
            ($zipNames -contains 'agent.ini') -and ($zipNames -contains 'FileManagerAgent.exe'))
    } finally { $zip.Dispose() }

    $openButton = Find-Control $main 'فتح المجلد'
    $copyButton = Find-Control $main 'نسخ المسار'
    Check 'result actions become enabled after a successful build' (
        $openButton -ne [IntPtr]::Zero -and [RfmGui]::IsWindowEnabled($openButton) -and
        $copyButton -ne [IntPtr]::Zero -and [RfmGui]::IsWindowEnabled($copyButton))
    Check 'result card shows the generated package path' ((Find-LabelContaining $main 'تم إنشاء الحزمة بنجاح' $true) -ne [IntPtr]::Zero)

    # ---- Listen settings: choose the address and port the server listens on ---
    $probeListener = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, 0)
    $probeListener.Start()
    $newPort = ([System.Net.IPEndPoint]$probeListener.LocalEndpoint).Port
    $probeListener.Stop()
    $newPortText = $newPort.ToString()

    $settingsButton = Find-Control $main 'إعدادات الاستماع'
    Check 'Builder exposes the listen settings button' ($settingsButton -ne [IntPtr]::Zero -and [RfmGui]::IsWindowEnabled($settingsButton))
    if ($settingsButton -eq [IntPtr]::Zero) { throw 'Listen settings button not found.' }
    $listenDialogOpened = Click-WithRetry $main $settingsButton {
        $d = [RfmGui]::FindTop($procId, 'إعدادات استماع الخادم', $main)
        return ($d -ne [IntPtr]::Zero)
    }
    Check 'listen settings dialog opens' ([bool]$listenDialogOpened)
    if (-not $listenDialogOpened) { throw 'Listen settings dialog did not open.' }
    $listenDlg = [RfmGui]::FindTop($procId, 'إعدادات استماع الخادم', $main)
    $addrEdit = [IntPtr]::Zero
    $listenPortEdit = [IntPtr]::Zero
    foreach ($e in @(Get-VisibleEdits $listenDlg)) {
        if ($e.Text -eq '0.0.0.0' -and $addrEdit -eq [IntPtr]::Zero) { $addrEdit = $e.Handle }
        elseif ($e.Text -eq '4545' -and $listenPortEdit -eq [IntPtr]::Zero) { $listenPortEdit = $e.Handle }
    }
    if ($addrEdit -eq [IntPtr]::Zero -or $listenPortEdit -eq [IntPtr]::Zero) { throw 'Listen dialog fields were not found.' }
    [RfmGui]::SetText($addrEdit, '127.0.0.1')
    [RfmGui]::SetText($listenPortEdit, $newPortText)
    Start-Sleep -Milliseconds 250
    $applyListenButton = Find-Control $listenDlg 'تطبيق وإعادة التشغيل'
    if ($applyListenButton -eq [IntPtr]::Zero) { throw 'Apply listen button not found.' }
    Click-Custom $applyListenButton

    $appLogPath = Join-Path $appDir 'server.log'
    $listenApplied = Wait-For {
        $s = ''
        if (Test-Path -LiteralPath $appLogPath) { $s = (Get-Content -LiteralPath $appLogPath -Tail 8 -Encoding UTF8) -join "`n" }
        if ($s -match 'listener restarted' -and $s.Contains('127.0.0.1:' + $newPortText)) { return $true }
        return $false
    } 10000
    Check 'server restarts listening on the chosen IP and port' ([bool]$listenApplied)
    $listenDialogClosed = Wait-For { if (-not [RfmGui]::IsWindow($listenDlg)) { return $true }; return $false } 4000
    Check 'listen settings dialog closes after applying' ([bool]$listenDialogClosed)

    $appIniPath = Join-Path $appDir 'server.ini'
    Check 'server.ini is updated with the chosen listen address and port' (
        (Get-IniValue $appIniPath 'ListenAddress') -eq '127.0.0.1' -and
        (Get-IniValue $appIniPath 'Port') -eq $newPortText)
    Check 'server.ini still keeps its token and certificate password' (
        (Get-IniValue $appIniPath 'Token') -eq $prodServer['Token'] -and
        (Get-IniValue $appIniPath 'CertificatePassword') -eq $prodServer['CertificatePassword'])
    $portSynced = Wait-For { if ([RfmGui]::EditText($portEdit) -eq $newPortText) { return $true }; return $false } 4000
    Check 'Builder connection port is synchronized with the new listen port' ([bool]$portSynced)
    $infoSynced = Wait-For {
        foreach ($h in [RfmGui]::Descendants($main)) {
            if ([RfmGui]::Class($h) -like '*STATIC*' -and ([RfmGui]::Text($h)).Contains('127.0.0.1:' + $newPortText)) { return $true }
        }
        return $false
    } 4000
    Check 'connection info card shows the new listening endpoint' ([bool]$infoSynced)

    # Build a second package; its agent.ini must carry the new port.
    Click-Custom $buildButton
    $secondBuild = Wait-For {
        $found = $false
        foreach ($d in @(Get-ChildItem -LiteralPath $buildRoot -Directory)) {
            if ((Get-IniValue (Join-Path $d.FullName 'agent.ini') 'Port') -eq $newPortText) { $found = $true }
        }
        return $found
    } 10000
    Check 'second build succeeds and uses the new listen port in agent.ini' ([bool]$secondBuild)
    $pkgDir = $null
    foreach ($d in @(Get-ChildItem -LiteralPath $buildRoot -Directory)) {
        if ((Get-IniValue (Join-Path $d.FullName 'agent.ini') 'Port') -eq $newPortText) { $pkgDir = $d.FullName }
    }
    if ($null -eq $pkgDir) { throw 'Second package was not found.' }
    Check 'second package points to the loopback host with the new port' (
        (Get-IniValue (Join-Path $pkgDir 'agent.ini') 'Host') -eq '127.0.0.1' -and
        (Get-IniValue (Join-Path $pkgDir 'agent.ini') 'Port') -eq $newPortText)

    # ---- Generated agent connects on the new port -----------------------------
    Stop-Process -Name FileManagerAgent -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 800
    $generatedAgent = Start-Process -FilePath (Join-Path $pkgDir 'FileManagerAgent.exe') -WorkingDirectory $pkgDir -PassThru
    $generatedLog = Join-Path $pkgDir 'agent.log'
    $connectedGenerated = Wait-For {
        $s = ''
        $a = ''
        if (Test-Path -LiteralPath $appLogPath) { $s = (Get-Content -LiteralPath $appLogPath -Tail 12 -Encoding UTF8) -join "`n" }
        if (Test-Path -LiteralPath $generatedLog) { $a = (Get-Content -LiteralPath $generatedLog -Tail 12 -Encoding UTF8) -join "`n" }
        if ($s -match 'Agent connected: GUI Builder Test' -and $a -match 'Authenticated\. Serving shared folder') { return $true }
        return $false
    } 15000
    Check 'generated agent from Builder connects on the new listening port' ([bool]$connectedGenerated)

    # ---- Files page: generated agent, then new folder through PromptDialog ----
    $tabFiles = Find-Control $main 'إدارة الملفات'
    if ($tabFiles -eq [IntPtr]::Zero) { throw 'Files tab not found.' }
    $filesTabOpened = Click-WithRetry $main $tabFiles {
        $pathLabel = Find-Control $main 'المسار الحالي:'
        return ($pathLabel -ne [IntPtr]::Zero -and [RfmGui]::IsWindowVisible($pathLabel))
    }
    if (-not $filesTabOpened) { throw 'Files tab did not open.' }
    $agentVisible = Wait-For {
        foreach ($h in [RfmGui]::Descendants($main)) {
            if ([RfmGui]::Class($h) -like '*STATIC*' -and ([RfmGui]::Text($h)) -like '*الأجهزة المتصلة (1)*') { return $true }
        }
        return $false
    } 8000
    Check 'generated agent appears in the connected devices list' ([bool]$agentVisible)
    $readyAfterChange = Wait-ForLabel $main 'جاهز' 10000
    Check 'files page loads through the generated agent' $readyAfterChange

    $newFolderButton = Find-Control $main 'مجلد جديد'
    if ($newFolderButton -eq [IntPtr]::Zero) { throw 'New Folder button not found.' }
    Click-Custom $newFolderButton
    $dialogRaw = Wait-For {
        $d = [RfmGui]::FindTop($procId, 'مجلد جديد', $main)
        if ($d -ne [IntPtr]::Zero) { return $d }
        return $null
    } 6000
    Check 'New Folder opens the dark prompt dialog' ($null -ne $dialogRaw)
    if ($null -eq $dialogRaw) { throw 'Prompt dialog did not open.' }
    $dialog = [IntPtr]$dialogRaw
    $nameEdit = [IntPtr]::Zero
    foreach ($e in @(Get-VisibleEdits $dialog)) { if ($e.Text -eq 'مجلد جديد') { $nameEdit = $e.Handle } }
    if ($nameEdit -eq [IntPtr]::Zero) { throw 'Prompt input field not found.' }
    [RfmGui]::SetText($nameEdit, $remoteFolderName)
    Start-Sleep -Milliseconds 150
    $okButton = Find-Control $dialog 'موافق'
    if ($okButton -eq [IntPtr]::Zero) { throw 'Prompt OK button not found.' }
    Click-Custom $okButton
    $folderCreated = Wait-For { if (Test-Path -LiteralPath $remoteFolderPath -PathType Container) { return $true }; return $false } 8000
    Check 'prompt dialog creates a remote folder through the agent' ([bool]$folderCreated)
}
catch {
    $script:failed++
    Write-Host ("[FAIL] exception: " + $_.Exception.Message)
    Write-Host $_.ScriptStackTrace
}
finally {
    foreach ($p in @($generatedAgent, $originalAgent)) {
        if ($p) { try { if (-not $p.HasExited) { $p.Kill() } } catch { } }
    }
    Get-Process -Name FileManagerAgent -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    if ($server) {
        try {
            if (-not $server.HasExited -and $server.CloseMainWindow()) { [void]$server.WaitForExit(4000) }
            if (-not $server.HasExited) { $server.Kill() }
        } catch { }
    }
    Start-Sleep -Milliseconds 300
    try { if (Test-Path -LiteralPath $remoteFolderPath) { Remove-Item -LiteralPath $remoteFolderPath -Recurse -Force } } catch { Write-Host "Cleanup warning (remote folder): $($_.Exception.Message)" }
    if (-not $KeepArtifacts) {
        try { if (Test-Path -LiteralPath $testRoot) { Remove-Item -LiteralPath $testRoot -Recurse -Force } } catch { Write-Host "Cleanup warning (test root): $($_.Exception.Message)" }
    } else {
        Write-Host "Artifacts kept at: $testRoot"
    }
}

Write-Host ''
Write-Host ("GUI checks passed: {0}, failed: {1}" -f $script:passed, $script:failed)
if ($script:failed -gt 0) { exit 1 }
exit 0
