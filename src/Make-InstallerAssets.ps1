$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$outDir = $PSScriptRoot

function New-BmpCanvas([int]$w, [int]$h) {
    $bmp = New-Object System.Drawing.Bitmap($w, $h, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::ClearTypeGridFit
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    return @{ Bmp = $bmp; G = $g }
}

function Draw-Flame([System.Drawing.Graphics]$g, [float]$cx, [float]$cy, [float]$scale, [System.Drawing.Color]$cTop, [System.Drawing.Color]$cBot, [bool]$calm) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $pts = @(
        (New-Object System.Drawing.PointF($cx, ($cy - 28 * $scale))),
        (New-Object System.Drawing.PointF(($cx + 16 * $scale), ($cy - 6 * $scale))),
        (New-Object System.Drawing.PointF(($cx + 21 * $scale), ($cy + 10 * $scale))),
        (New-Object System.Drawing.PointF(($cx + 12 * $scale), ($cy + 24 * $scale))),
        (New-Object System.Drawing.PointF($cx, ($cy + 27 * $scale))),
        (New-Object System.Drawing.PointF(($cx - 13 * $scale), ($cy + 23 * $scale))),
        (New-Object System.Drawing.PointF(($cx - 21 * $scale), ($cy + 9 * $scale))),
        (New-Object System.Drawing.PointF(($cx - 14 * $scale), ($cy - 8 * $scale))),
        (New-Object System.Drawing.PointF(($cx - 6 * $scale), ($cy - 1 * $scale))),
        (New-Object System.Drawing.PointF(($cx - 5 * $scale), ($cy - 18 * $scale)))
    )
    $path.AddClosedCurve($pts, 0.35)

    $rect = New-Object System.Drawing.RectangleF(($cx - 25 * $scale), ($cy - 30 * $scale), (50 * $scale), (60 * $scale))
    $br = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, $cTop, $cBot, 90)
    $g.FillPath($br, $path)
    $br.Dispose()

    # Inner core flame
    $inner = New-Object System.Drawing.Drawing2D.GraphicsPath
    $ipts = @(
        (New-Object System.Drawing.PointF($cx, ($cy - 7 * $scale))),
        (New-Object System.Drawing.PointF(($cx + 9 * $scale), ($cy + 8 * $scale))),
        (New-Object System.Drawing.PointF(($cx + 6 * $scale), ($cy + 19 * $scale))),
        (New-Object System.Drawing.PointF($cx, ($cy + 22 * $scale))),
        (New-Object System.Drawing.PointF(($cx - 7 * $scale), ($cy + 18 * $scale))),
        (New-Object System.Drawing.PointF(($cx - 9 * $scale), ($cy + 8 * $scale)))
    )
    $inner.AddClosedCurve($ipts, 0.35)
    $innerColor = if ($calm) { [System.Drawing.Color]::FromArgb(140, 203, 213, 225) } else { [System.Drawing.Color]::FromArgb(215, 255, 232, 240) }
    $ibr = New-Object System.Drawing.SolidBrush($innerColor)
    $g.FillPath($ibr, $inner)
    $ibr.Dispose()
    $inner.Dispose()
    $path.Dispose()
}

function Draw-Sidebar([string]$bmpPath, [bool]$isUninstall) {
    $c = New-BmpCanvas 164 314
    $g = $c.G

    $bgTop = if ($isUninstall) { [System.Drawing.Color]::FromArgb(15, 20, 32) } else { [System.Drawing.Color]::FromArgb(14, 18, 29) }
    $bgBot = if ($isUninstall) { [System.Drawing.Color]::FromArgb(24, 33, 49) } else { [System.Drawing.Color]::FromArgb(26, 22, 42) }
    $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.Rectangle(0, 0, 164, 314)), $bgTop, $bgBot, 65)
    $g.FillRectangle($bgBrush, 0, 0, 164, 314)
    $bgBrush.Dispose()

    # Subtle ambient glow behind emblem
    $glowPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glowPath.AddEllipse(-10, 14, 184, 160)
    $pgb = New-Object System.Drawing.Drawing2D.PathGradientBrush($glowPath)
    $pgb.CenterColor = if ($isUninstall) { [System.Drawing.Color]::FromArgb(52, 56, 189, 248) } else { [System.Drawing.Color]::FromArgb(72, 225, 29, 72) }
    $pgb.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 14, 18, 29))
    $g.FillPath($pgb, $glowPath)
    $pgb.Dispose()
    $glowPath.Dispose()

    # Subtle lower glow
    $glow2 = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glow2.AddEllipse(20, 210, 170, 140)
    $pgb2 = New-Object System.Drawing.Drawing2D.PathGradientBrush($glow2)
    $pgb2.CenterColor = if ($isUninstall) { [System.Drawing.Color]::FromArgb(32, 99, 102, 241) } else { [System.Drawing.Color]::FromArgb(48, 124, 58, 237) }
    $pgb2.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 14, 18, 29))
    $g.FillPath($pgb2, $glow2)
    $pgb2.Dispose()
    $glow2.Dispose()

    # Top accent bar
    $acc1 = if ($isUninstall) { [System.Drawing.Color]::FromArgb(56, 189, 248) } else { [System.Drawing.Color]::FromArgb(225, 29, 72) }
    $acc2 = if ($isUninstall) { [System.Drawing.Color]::FromArgb(99, 102, 241) } else { [System.Drawing.Color]::FromArgb(124, 58, 237) }
    $barBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.Rectangle(0, 0, 164, 4)), $acc1, $acc2, 0)
    $g.FillRectangle($barBrush, 0, 0, 164, 4)
    $barBrush.Dispose()

    # Emblem dark glass badge
    $badgeBg = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(190, 22, 29, 44))
    $badgePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(95, 148, 163, 184), 1.2)
    $g.FillEllipse($badgeBg, 48, 38, 68, 68)
    $g.DrawEllipse($badgePen, 48, 38, 68, 68)
    $badgeBg.Dispose()
    $badgePen.Dispose()

    # Flame Icon
    if ($isUninstall) {
        Draw-Flame $g 82 72 0.85 ([System.Drawing.Color]::FromArgb(125, 211, 252)) ([System.Drawing.Color]::FromArgb(99, 102, 241)) $true
    } else {
        Draw-Flame $g 82 72 0.90 ([System.Drawing.Color]::FromArgb(244, 63, 94)) ([System.Drawing.Color]::FromArgb(124, 58, 237)) $false
    }

    # Typography
    $sf = New-Object System.Drawing.StringFormat
    $sf.Alignment = [System.Drawing.StringAlignment]::Center

    $fTitle = New-Object System.Drawing.Font("Segoe UI", 13.5, [System.Drawing.FontStyle]::Bold)
    $fSub = New-Object System.Drawing.Font("Segoe UI", 8.5, [System.Drawing.FontStyle]::Regular)
    $fPill = New-Object System.Drawing.Font("Segoe UI", 7.8, [System.Drawing.FontStyle]::Bold)
    $fFoot = New-Object System.Drawing.Font("Segoe UI", 7.5, [System.Drawing.FontStyle]::Regular)

    $brWhite = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(248, 250, 252))
    $brMut = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(165, 179, 200))
    $brDim = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(120, 136, 162))

    $g.DrawString("Ignite Pro", $fTitle, $brWhite, (New-Object System.Drawing.RectangleF(8, 118, 148, 26)), $sf)

    # Version / Mode pill
    $pillBg = if ($isUninstall) { [System.Drawing.Color]::FromArgb(46, 56, 189, 248) } else { [System.Drawing.Color]::FromArgb(52, 225, 29, 72) }
    $pillPenC = if ($isUninstall) { [System.Drawing.Color]::FromArgb(120, 56, 189, 248) } else { [System.Drawing.Color]::FromArgb(135, 244, 63, 94) }
    $pillTextC = if ($isUninstall) { [System.Drawing.Color]::FromArgb(186, 230, 253) } else { [System.Drawing.Color]::FromArgb(254, 205, 211) }
    $pBr = New-Object System.Drawing.SolidBrush($pillBg)
    $pPen = New-Object System.Drawing.Pen($pillPenC, 1)
    $g.FillRectangle($pBr, 26, 148, 112, 20)
    $g.DrawRectangle($pPen, 26, 148, 112, 20)
    $pTxtBr = New-Object System.Drawing.SolidBrush($pillTextC)
    $pillLabel = if ($isUninstall) { "DESINSTALAÇÃO" } else { "VERSÃO 7.0 • x64" }
    $g.DrawString($pillLabel, $fPill, $pTxtBr, (New-Object System.Drawing.RectangleF(26, 151, 112, 16)), $sf)
    $pBr.Dispose(); $pPen.Dispose(); $pTxtBr.Dispose()

    # Subtle divider
    $divPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(55, 148, 163, 184), 1)
    $g.DrawLine($divPen, 24, 184, 140, 184)
    $divPen.Dispose()

    if ($isUninstall) {
        $g.DrawString("Remoção tranquila`ne transparente.", $fSub, $brMut, (New-Object System.Drawing.RectangleF(12, 196, 140, 38)), $sf)
        $g.DrawString("• Sem arquivos ocultos`n• Preserva ou limpa dados`n• Controle total (LGPD)", $fFoot, $brDim, (New-Object System.Drawing.RectangleF(12, 244, 140, 52)), $sf)
    } else {
        $g.DrawString("Otimizador nativo para`nWindows 10 e 11.", $fSub, $brMut, (New-Object System.Drawing.RectangleF(12, 196, 140, 38)), $sf)
        $g.DrawString("• Telemetria sem driver`n• Reversão segura (v2)`n• Zero telemetria externa", $fFoot, $brDim, (New-Object System.Drawing.RectangleF(12, 244, 140, 52)), $sf)
    }

    # Right border subtle hairline
    $edgePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(70, 51, 65, 85), 1)
    $g.DrawLine($edgePen, 163, 0, 163, 314)
    $edgePen.Dispose()

    $fTitle.Dispose(); $fSub.Dispose(); $fPill.Dispose(); $fFoot.Dispose()
    $brWhite.Dispose(); $brMut.Dispose(); $brDim.Dispose(); $sf.Dispose()
    $g.Dispose()
    $c.Bmp.Save($bmpPath, [System.Drawing.Imaging.ImageFormat]::Bmp)
    $c.Bmp.Dispose()
}

function Draw-Header([string]$bmpPath, [bool]$isUninstall) {
    $c = New-BmpCanvas 150 57
    $g = $c.G

    $bgLeft = if ($isUninstall) { [System.Drawing.Color]::FromArgb(18, 24, 38) } else { [System.Drawing.Color]::FromArgb(16, 20, 33) }
    $bgRight = if ($isUninstall) { [System.Drawing.Color]::FromArgb(26, 36, 54) } else { [System.Drawing.Color]::FromArgb(30, 23, 47) }
    $bgBr = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.Rectangle(0, 0, 150, 57)), $bgLeft, $bgRight, 0)
    $g.FillRectangle($bgBr, 0, 0, 150, 57)
    $bgBr.Dispose()

    $acc1 = if ($isUninstall) { [System.Drawing.Color]::FromArgb(56, 189, 248) } else { [System.Drawing.Color]::FromArgb(225, 29, 72) }
    $acc2 = if ($isUninstall) { [System.Drawing.Color]::FromArgb(99, 102, 241) } else { [System.Drawing.Color]::FromArgb(124, 58, 237) }
    $lineBr = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.Rectangle(0, 54, 150, 3)), $acc1, $acc2, 0)
    $g.FillRectangle($lineBr, 0, 54, 150, 3)
    $lineBr.Dispose()

    if ($isUninstall) {
        Draw-Flame $g 26 27 0.56 ([System.Drawing.Color]::FromArgb(125, 211, 252)) ([System.Drawing.Color]::FromArgb(99, 102, 241)) $true
    } else {
        Draw-Flame $g 26 27 0.58 ([System.Drawing.Color]::FromArgb(244, 63, 94)) ([System.Drawing.Color]::FromArgb(124, 58, 237)) $false
    }

    $f1 = New-Object System.Drawing.Font("Segoe UI", 9.5, [System.Drawing.FontStyle]::Bold)
    $f2 = New-Object System.Drawing.Font("Segoe UI", 7.2, [System.Drawing.FontStyle]::Regular)
    $b1 = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(248, 250, 252))
    $b2 = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(165, 180, 203))
    $g.DrawString("Ignite Pro", $f1, $b1, 46, 13)
    $sub = if ($isUninstall) { "Desinstalação Segura" } else { "PC System Optimizer" }
    $g.DrawString($sub, $f2, $b2, 46, 30)

    $f1.Dispose(); $f2.Dispose(); $b1.Dispose(); $b2.Dispose()
    $g.Dispose()
    $c.Bmp.Save($bmpPath, [System.Drawing.Imaging.ImageFormat]::Bmp)
    $c.Bmp.Dispose()
}

Draw-Sidebar (Join-Path $outDir "install_sidebar.bmp") $false
Draw-Header  (Join-Path $outDir "install_header.bmp")  $false
Draw-Sidebar (Join-Path $outDir "uninstall_sidebar.bmp") $true
Draw-Header  (Join-Path $outDir "uninstall_header.bmp")  $true

Write-Host "OK: 4 BMPs 24-bit gerados em $outDir"
Get-Item (Join-Path $outDir "*_sidebar.bmp"), (Join-Path $outDir "*_header.bmp") | Select-Object Name, Length
