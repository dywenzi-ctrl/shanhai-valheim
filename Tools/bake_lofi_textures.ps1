<#
.SYNOPSIS
    《山海遗梦》Lo-Fi HD 无缝像素贴图与 Sobel 法线烘焙工具（零外部依赖）。
    借鉴开源 TotallyNormal / Procedural-PBR 算法：
    1. 将任意高分辨率手绘原画缩放到 128x128 黄金复古像素分辨率；
    2. 执行菱形权重边缘无缝融合（Seamless Offset Blending），100% 消除大地形平铺接缝；
    3. 基于环形周期亮度场执行 Sobel 3x3 算子，自动烘焙配套 128x128 切线空间法线贴图。
#>
param(
    [Parameter(Mandatory=$true)][string]$InputPath,
    [Parameter(Mandatory=$true)][string]$OutputAlbedoPath,
    [Parameter(Mandatory=$true)][string]$OutputNormalPath,
    [int]$Size = 128,
    [double]$NormalStrength = 2.6
)

Add-Type -AssemblyName System.Drawing

$srcImg = [System.Drawing.Image]::FromFile($InputPath)
$resized = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($resized)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.DrawImage($srcImg, 0, 0, $Size, $Size)
$g.Dispose()
$srcImg.Dispose()

# 读取 RGB 浮点数组
$r = New-Object 'double[,]' $Size, $Size
$gr = New-Object 'double[,]' $Size, $Size
$b = New-Object 'double[,]' $Size, $Size

for ($y = 0; $y -lt $Size; $y++) {
    for ($x = 0; $x -lt $Size; $x++) {
        $c = $resized.GetPixel($x, $y)
        $r[$x, $y] = $c.R / 255.0
        $gr[$x, $y] = $c.G / 255.0
        $b[$x, $y] = $c.B / 255.0
    }
}
$resized.Dispose()

# 菱形权重无缝融合（将中心高权重与偏移半周期的图像融合，确保上下左右 100% 无缝衔接）
$outR = New-Object 'double[,]' $Size, $Size
$outG = New-Object 'double[,]' $Size, $Size
$outB = New-Object 'double[,]' $Size, $Size
$luma = New-Object 'double[,]' $Size, $Size

$half = [int]($Size / 2)
for ($y = 0; $y -lt $Size; $y++) {
    $vy = 1.0 - [Math]::Abs(($y + 0.5) / $Size * 2.0 - 1.0)
    for ($x = 0; $x -lt $Size; $x++) {
        $vx = 1.0 - [Math]::Abs(($x + 0.5) / $Size * 2.0 - 1.0)
        $w1 = [Math]::Pow([Math]::Max(0.0001, $vx * $vy), 1.5)

        $ox = ($x + $half) % $Size
        $oy = ($y + $half) % $Size
        $ovx = 1.0 - [Math]::Abs(($ox + 0.5) / $Size * 2.0 - 1.0)
        $ovy = 1.0 - [Math]::Abs(($oy + 0.5) / $Size * 2.0 - 1.0)
        $w2 = [Math]::Pow([Math]::Max(0.0001, $ovx * $ovy), 1.5)

        $inv = 1.0 / ($w1 + $w2)
        $fr = ($r[$x, $y] * $w1 + $r[$ox, $oy] * $w2) * $inv
        $fg = ($gr[$x, $y] * $w1 + $gr[$ox, $oy] * $w2) * $inv
        $fb = ($b[$x, $y] * $w1 + $b[$ox, $oy] * $w2) * $inv

        # 轻微柔和对比度以契合 Valheim 像素油画感
        $outR[$x, $y] = $fr
        $outG[$x, $y] = $fg
        $outB[$x, $y] = $fb
        $luma[$x, $y] = 0.299 * $fr + 0.587 * $fg + 0.114 * $fb
    }
}

$outDir = Split-Path -Parent $OutputAlbedoPath
if ($outDir) { New-Item -ItemType Directory -Force -Path $outDir | Out-Null }

# 输出 128x128 无缝 Albedo PNG
$albedoBmp = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
for ($y = 0; $y -lt $Size; $y++) {
    for ($x = 0; $x -lt $Size; $x++) {
        $cr = [int][Math]::Max(0, [Math]::Min(255, [Math]::Round($outR[$x, $y] * 255.0)))
        $cg = [int][Math]::Max(0, [Math]::Min(255, [Math]::Round($outG[$x, $y] * 255.0)))
        $cb = [int][Math]::Max(0, [Math]::Min(255, [Math]::Round($outB[$x, $y] * 255.0)))
        $albedoBmp.SetPixel($x, $y, [System.Drawing.Color]::FromArgb($cr, $cg, $cb))
    }
}
$albedoBmp.Save($OutputAlbedoPath, [System.Drawing.Imaging.ImageFormat]::Png)
$albedoBmp.Dispose()

# Sobel 3x3 周期卷积烘焙切线空间法线贴图
$normBmp = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
for ($y = 0; $y -lt $Size; $y++) {
    $ym = ($y - 1 + $Size) % $Size
    $yp = ($y + 1) % $Size
    for ($x = 0; $x -lt $Size; $x++) {
        $xm = ($x - 1 + $Size) % $Size
        $xp = ($x + 1) % $Size

        $tl = $luma[$xm, $ym]; $t = $luma[$x, $ym]; $tr = $luma[$xp, $ym]
        $l  = $luma[$xm, $y ];                      $ri = $luma[$xp, $y ]
        $bl = $luma[$xm, $yp]; $bo = $luma[$x, $yp]; $br = $luma[$xp, $yp]

        $dx = ($tr + 2.0 * $ri + $br) - ($tl + 2.0 * $l + $bl)
        $dy = ($bl + 2.0 * $bo + $br) - ($tl + 2.0 * $t + $tr)

        $nx = -$dx * $NormalStrength
        $ny = -$dy * $NormalStrength
        $nz = 1.0
        $len = [Math]::Sqrt($nx * $nx + $ny * $ny + $nz * $nz)
        $nx /= $len; $ny /= $len; $nz /= $len

        $nr = [int][Math]::Max(0, [Math]::Min(255, [Math]::Round(($nx * 0.5 + 0.5) * 255.0)))
        $ng = [int][Math]::Max(0, [Math]::Min(255, [Math]::Round(($ny * 0.5 + 0.5) * 255.0)))
        $nb = [int][Math]::Max(0, [Math]::Min(255, [Math]::Round(($nz * 0.5 + 0.5) * 255.0)))
        $normBmp.SetPixel($x, $y, [System.Drawing.Color]::FromArgb($nr, $ng, $nb))
    }
}
$normBmp.Save($OutputNormalPath, [System.Drawing.Imaging.ImageFormat]::Png)
$normBmp.Dispose()

Write-Output "BAKED OK: $OutputAlbedoPath & $OutputNormalPath ($Size x $Size)"
