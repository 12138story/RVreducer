param(
    [string]$AppRoot = '',
    [string]$SourceDirectory = '',
    [string]$PreviewPath = ''
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($AppRoot)) {
    $AppRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
}
if ([string]::IsNullOrWhiteSpace($SourceDirectory)) {
    $SourceDirectory = Join-Path $AppRoot 'Resource\Icons\lucide'
}
if ([string]::IsNullOrWhiteSpace($PreviewPath)) {
    $PreviewPath = Join-Path $AppRoot 'Resource\Icons\icon-contact-sheet.png'
}

$inv = [System.Globalization.CultureInfo]::InvariantCulture
function Num([double]$v) {
    if ([Math]::Abs($v) -lt 0.00005) { $v = 0.0 }
    return ([Math]::Round($v, 4)).ToString('0.####', $inv)
}
function Pt([double]$x, [double]$y) { return ((Num $x) + ',' + (Num $y)) }

function CirclePath([double]$cx, [double]$cy, [double]$r) {
    $l = $cx - $r; $rt = $cx + $r
    return ('M ' + (Pt $l $cy) + ' A ' + (Num $r) + ',' + (Num $r) + ' 0 1 1 ' + (Pt $rt $cy) + ' A ' + (Num $r) + ',' + (Num $r) + ' 0 1 1 ' + (Pt $l $cy) + ' Z')
}

function GearPath([double]$cx, [double]$cy, [double]$rootR, [double]$outerR, [int]$teeth, [double]$phaseDeg) {
    $sb = [System.Text.StringBuilder]::new()
    $pitch = 360.0 / $teeth
    $first = $true
    for ($i = 0; $i -lt $teeth; $i++) {
        $a = $phaseDeg + $i * $pitch
        $items = @(
            @($rootR, ($a - 0.38 * $pitch)),
            @($outerR, ($a - 0.20 * $pitch)),
            @($outerR, ($a + 0.20 * $pitch)),
            @($rootR, ($a + 0.38 * $pitch))
        )
        foreach ($it in $items) {
            $rad = $it[1] * [Math]::PI / 180.0
            $x = $cx + $it[0] * [Math]::Cos($rad)
            $y = $cy + $it[0] * [Math]::Sin($rad)
            if ($first) {
                [void]$sb.Append('M ' + (Pt $x $y))
                $first = $false
            } else {
                [void]$sb.Append(' L ' + (Pt $x $y))
            }
        }
    }
    [void]$sb.Append(' Z')
    return $sb.ToString()
}

function LobedDiskPath([double]$cx, [double]$cy, [double]$baseR, [double]$amp, [int]$lobes, [int]$samples) {
    $pts = New-Object System.Collections.Generic.List[object]
    for ($j = 0; $j -lt $samples; $j++) {
        $theta = 2.0 * [Math]::PI * $j / $samples
        $r = $baseR + $amp * [Math]::Cos($lobes * $theta)
        $pts.Add(@(($cx + $r * [Math]::Cos($theta)), ($cy + $r * [Math]::Sin($theta))))
    }
    $sb = [System.Text.StringBuilder]::new()
    [void]$sb.Append('M ' + (Pt $pts[0][0] $pts[0][1]))
    for ($j = 0; $j -lt $samples; $j++) {
        $p0 = $pts[($j - 1 + $samples) % $samples]
        $p1 = $pts[$j]
        $p2 = $pts[($j + 1) % $samples]
        $p3 = $pts[($j + 2) % $samples]
        $c1x = $p1[0] + ($p2[0] - $p0[0]) / 6.0
        $c1y = $p1[1] + ($p2[1] - $p0[1]) / 6.0
        $c2x = $p2[0] - ($p3[0] - $p1[0]) / 6.0
        $c2y = $p2[1] - ($p3[1] - $p1[1]) / 6.0
        [void]$sb.Append(' C ' + (Pt $c1x $c1y) + ' ' + (Pt $c2x $c2y) + ' ' + (Pt $p2[0] $p2[1]))
    }
    [void]$sb.Append(' Z')
    return $sb.ToString()
}

function TorquePath() {
    $cx = 12.0; $cy = 12.0; $r = 6.8
    $startDeg = -35.0; $endDeg = 235.0
    $sa = $startDeg * [Math]::PI / 180.0
    $ea = $endDeg * [Math]::PI / 180.0
    $sx = $cx + $r * [Math]::Cos($sa); $sy = $cy + $r * [Math]::Sin($sa)
    $ex = $cx + $r * [Math]::Cos($ea); $ey = $cy + $r * [Math]::Sin($ea)
    $tx = -[Math]::Sin($ea); $ty = [Math]::Cos($ea)
    $nx = -$ty; $ny = $tx
    $len = 2.4; $wid = 1.15
    $b1x = $ex - $len * $tx + $wid * $nx; $b1y = $ey - $len * $ty + $wid * $ny
    $b2x = $ex - $len * $tx - $wid * $nx; $b2y = $ey - $len * $ty - $wid * $ny
    $arc = 'M ' + (Pt $sx $sy) + ' A ' + (Num $r) + ',' + (Num $r) + ' 0 1 1 ' + (Pt $ex $ey)
    $head = 'M ' + (Pt $b1x $b1y) + ' L ' + (Pt $ex $ey) + ' L ' + (Pt $b2x $b2y)
    $center = CirclePath $cx $cy 1.9
    return ($arc + ' ' + $head + ' ' + $center)
}

function PinDots([double]$cx, [double]$cy, [double]$ringR, [double]$dotR, [int]$count, [double]$phaseDeg) {
    $parts = New-Object System.Collections.Generic.List[string]
    for ($i = 0; $i -lt $count; $i++) {
        $a = ($phaseDeg + $i * 360.0 / $count) * [Math]::PI / 180.0
        $parts.Add((CirclePath ($cx + $ringR * [Math]::Cos($a)) ($cy + $ringR * [Math]::Sin($a)) $dotR))
    }
    return ($parts -join ' ')
}

# ---------- SVG conversion ----------
function Convert-SvgPathData([string]$d) {
    $matches = [regex]::Matches($d, '[MmLlHhVvCcSsQqTtAaZz]|[-+]?(?:\d*\.\d+|\d+\.?)(?:[eE][-+]?\d+)?')
    $tokens = @($matches | ForEach-Object { $_.Value })
    if ($tokens.Length -eq 0) { return '' }
    $sb = [System.Text.StringBuilder]::new()
    $st = @{ i = 0 }
    $cmd = ''
    $cx = 0.0; $cy = 0.0; $sx = 0.0; $sy = 0.0
    $isCmd = { param($t) ($t -match '^[MmLlHhVvCcSsQqTtAaZz]$') }
    # & invoked script blocks do not propagate local variable writes; keep the index in shared state
    # and verify token bounds plus forward progress on every parser iteration.
    $read = {
        param([int]$n)
        $vals = New-Object System.Collections.Generic.List[double]
        for ($k = 0; $k -lt $n; $k++) {
            $pos = $st.i
            if ($pos -ge $tokens.Length) {
                throw "Unexpected end of SVG path data while reading $n number(s)"
            }
            $tok = $tokens[$pos]
            if ($tok -match '^[MmLlHhVvCcSsQqTtAaZz]$') {
                throw "Expected number token but found command '$tok' at token $pos"
            }
            $vals.Add([double]::Parse($tok, $inv))
            $st.i = $pos + 1
        }
        return ,$vals.ToArray()
    }
    $iterations = 0
    $maxIterations = $tokens.Length * 4 + 16
    while ($st.i -lt $tokens.Length) {
        $iterations++
        if ($iterations -gt $maxIterations) {
            throw "SVG path parser exceeded finite iteration limit ($maxIterations) at token $($st.i)"
        }
        $iBefore = $st.i
        $t = $tokens[$st.i]
        if (& $isCmd $t) {
            $cmd = $t
            $st.i++
            if ($cmd -match '^[Zz]$') {
                [void]$sb.Append(' Z')
                $cx = $sx; $cy = $sy
                $cmd = ''
                if ($st.i -le $iBefore) { throw "SVG path parser made no progress at token $iBefore" }
                continue
            }
        } elseif ($cmd -eq '') {
            throw "Unexpected number token $t"
        }
        $isRelative = $cmd -cmatch '^[a-z]$'
        $cmdUpper = $cmd.ToUpperInvariant()
        if ($cmdUpper -eq 'M') {
            $v = & $read 2
            if ($isRelative) { $v[0] += $cx; $v[1] += $cy }
            $cx = $v[0]; $cy = $v[1]; $sx = $cx; $sy = $cy
            [void]$sb.Append(' M ' + (Pt $cx $cy))
            $cmd = if ($isRelative) { 'l' } else { 'L' }
        } elseif ($cmdUpper -eq 'L') {
            $v = & $read 2
            if ($isRelative) { $v[0] += $cx; $v[1] += $cy }
            $cx = $v[0]; $cy = $v[1]
            [void]$sb.Append(' L ' + (Pt $cx $cy))
        } elseif ($cmdUpper -eq 'H') {
            $v = & $read 1
            $cx = if ($isRelative) { $cx + $v[0] } else { $v[0] }
            [void]$sb.Append(' L ' + (Pt $cx $cy))
        } elseif ($cmdUpper -eq 'V') {
            $v = & $read 1
            $cy = if ($isRelative) { $cy + $v[0] } else { $v[0] }
            [void]$sb.Append(' L ' + (Pt $cx $cy))
        } elseif ($cmdUpper -eq 'C') {
            $v = & $read 6
            if ($isRelative) { $v[0] += $cx; $v[1] += $cy; $v[2] += $cx; $v[3] += $cy; $v[4] += $cx; $v[5] += $cy }
            [void]$sb.Append(' C ' + (Pt $v[0] $v[1]) + ' ' + (Pt $v[2] $v[3]) + ' ' + (Pt $v[4] $v[5]))
            $cx = $v[4]; $cy = $v[5]
        } elseif ($cmdUpper -eq 'S') {
            $v = & $read 4
            if ($isRelative) { $v[0] += $cx; $v[1] += $cy; $v[2] += $cx; $v[3] += $cy }
            [void]$sb.Append(' S ' + (Pt $v[0] $v[1]) + ' ' + (Pt $v[2] $v[3]))
            $cx = $v[2]; $cy = $v[3]
        } elseif ($cmdUpper -eq 'Q') {
            $v = & $read 4
            if ($isRelative) { $v[0] += $cx; $v[1] += $cy; $v[2] += $cx; $v[3] += $cy }
            [void]$sb.Append(' Q ' + (Pt $v[0] $v[1]) + ' ' + (Pt $v[2] $v[3]))
            $cx = $v[2]; $cy = $v[3]
        } elseif ($cmdUpper -eq 'T') {
            $v = & $read 2
            if ($isRelative) { $v[0] += $cx; $v[1] += $cy }
            [void]$sb.Append(' T ' + (Pt $v[0] $v[1]))
            $cx = $v[0]; $cy = $v[1]
        } elseif ($cmdUpper -eq 'A') {
            $v = & $read 7
            if ($isRelative) { $v[5] += $cx; $v[6] += $cy }
            $large = [int][Math]::Round($v[3]); $sweep = [int][Math]::Round($v[4])
            [void]$sb.Append(' A ' + (Num $v[0]) + ',' + (Num $v[1]) + ' ' + (Num $v[2]) + ' ' + $large + ' ' + $sweep + ' ' + (Pt $v[5] $v[6]))
            $cx = $v[5]; $cy = $v[6]
        } else {
            throw "Unsupported command $cmd"
        }
        if ($st.i -le $iBefore) {
            throw "SVG path parser made no progress at token $iBefore (cmd=$cmd, token=$t)"
        }
    }
    return $sb.ToString().Trim()
}

function Convert-SvgFile([string]$path) {
    [xml]$doc = Get-Content -Raw -Encoding UTF8 $path
    $ns = New-Object System.Xml.XmlNamespaceManager($doc.NameTable)
    $ns.AddNamespace('s', 'http://www.w3.org/2000/svg')
    $parts = New-Object System.Collections.Generic.List[string]
    foreach ($node in $doc.SelectNodes('//s:path|//s:circle|//s:ellipse', $ns)) {
        if ($node.LocalName -eq 'path') {
            $parts.Add((Convert-SvgPathData $node.GetAttribute('d')))
        } elseif ($node.LocalName -eq 'circle') {
            $parts.Add((CirclePath ([double]$node.GetAttribute('cx')) ([double]$node.GetAttribute('cy')) ([double]$node.GetAttribute('r'))))
        } elseif ($node.LocalName -eq 'ellipse') {
            $cxv = [double]$node.GetAttribute('cx'); $cyv = [double]$node.GetAttribute('cy')
            $rx = [double]$node.GetAttribute('rx'); $ry = [double]$node.GetAttribute('ry')
            $ell = 'M ' + (Pt ($cxv - $rx) $cyv) + ' A ' + (Num $rx) + ',' + (Num $ry) + ' 0 1 1 ' + (Pt ($cxv + $rx) $cyv) + ' A ' + (Num $rx) + ',' + (Num $ry) + ' 0 1 1 ' + (Pt ($cxv - $rx) $cyv) + ' Z'
            $parts.Add($ell)
        }
    }
    return ($parts -join ' ')
}

function LucideGeom([string]$name, [string]$srcDir) {
    return ('M 0,0 M 24,24 ' + (Convert-SvgFile (Join-Path $srcDir ($name + '.svg'))))
}

function MechanicalGeom([string]$figures) {
    return ('M 0,0 M 24,24 ' + $figures)
}

$srcDir = $SourceDirectory

# ---------- Lucide ----------
$iconDefs = [ordered]@{}
$iconDefs['ShellIconSearchGeometry'] = @{ Kind = 'lucide'; Name = 'search' }
$iconDefs['ShellIconOpenGeometry'] = @{ Kind = 'lucide'; Name = 'folder-open' }
$iconDefs['ShellIconSaveGeometry'] = @{ Kind = 'lucide'; Name = 'save' }
$iconDefs['ShellIconExitGeometry'] = @{ Kind = 'lucide'; Name = 'log-out' }
$iconDefs['ShellIconHelpGeometry'] = @{ Kind = 'lucide'; Name = 'circle-question-mark' }
$iconDefs['ShellIconChatGeometry'] = @{ Kind = 'lucide'; Name = 'message-square-text' }
$iconDefs['ShellIconDatabaseGeometry'] = @{ Kind = 'lucide'; Name = 'database' }
$iconDefs['ShellIconSettingsGeometry'] = @{ Kind = 'lucide'; Name = 'settings-2' }
$iconDefs['ShellIconFileGeometry'] = @{ Kind = 'lucide'; Name = 'file-text' }
# 兼容旧键：旧 ShellIconLayersGeometry 用于“轴承数据库”入口，改为同一 database 几何，不再保留图层图形。
$iconDefs['ShellIconLayersGeometry'] = @{ Kind = 'lucide'; Name = 'database' }
# 兼容旧键：旧 ShellIconGearGeometry 用于外观设置入口，改为同一 settings-2 几何。
$iconDefs['ShellIconGearGeometry'] = @{ Kind = 'lucide'; Name = 'settings-2' }

# ---------- Original mechanical icons (24x24 linear) ----------
# 整机 / 减速箱壳体及输入输出轴
$gearbox = @()
$gearbox += 'M 8,6.5 L 16,6.5 A 2,2 0 0 1 18,8.5 L 18,15.5 A 2,2 0 0 1 16,17.5 L 8,17.5 A 2,2 0 0 1 6,15.5 L 6,8.5 A 2,2 0 0 1 8,6.5 Z'
$gearbox += 'M 2,10 L 6,10'
$gearbox += 'M 18,14 L 22,14'
$gearbox += 'M 8,17.5 L 8,20 L 10,20'
$gearbox += 'M 16,17.5 L 16,20 L 14,20'
$iconDefs['ShellIconSystemGeometry'] = @{ Kind = 'mech'; Figures = (MechanicalGeom ($gearbox -join ' ')) }
$iconDefs['ShellIconGearboxGeometry'] = @{ Kind = 'mech'; Figures = (MechanicalGeom ($gearbox -join ' ')) }

# 齿轮副：两只啮合有齿齿轮（6 齿、低齿高，保证 18/16DIP 可分辨两轮与轴孔）
$g1cx = 8.35; $g1cy = 9.2; $g2cx = 15.65; $g2cy = 14.8
$dirDeg = [Math]::Atan2(($g2cy - $g1cy), ($g2cx - $g1cx)) * 180.0 / [Math]::PI
$pairTeeth = 6
$pitchDeg = 360.0 / $pairTeeth
$pairParts = @(
    (GearPath $g1cx $g1cy 4.25 5.0 $pairTeeth $dirDeg),
    (GearPath $g2cx $g2cy 4.25 5.0 $pairTeeth ($dirDeg + 180.0 - $pitchDeg / 2.0)),
    (CirclePath $g1cx $g1cy 2.0),
    (CirclePath $g2cx $g2cy 2.0)
)
$iconDefs['ShellIconPairGeometry'] = @{ Kind = 'mech'; Figures = (MechanicalGeom ($pairParts -join ' ')) }

# 太阳轮 / 行星轮：有齿外轮廓及轴孔；行星轮另有小定位孔标识
$sunParts = @(
    (GearPath 12 12 7.0 9.2 12 0),
    (CirclePath 12 12 2.4)
)
$iconDefs['ShellIconSunGeometry'] = @{ Kind = 'mech'; Figures = (MechanicalGeom ($sunParts -join ' ')) }
$planetParts = @(
    (GearPath 12 12 7.0 9.2 10 0),
    (CirclePath 12 12 2.4),
    (CirclePath 12 6.8 0.9)
)
$iconDefs['ShellIconPlanetGeometry'] = @{ Kind = 'mech'; Figures = (MechanicalGeom ($planetParts -join ' ')) }

# 针轮：外圈 + 有序针齿点环
$pinwheelParts = @(
    (CirclePath 12 12 9.4),
    (PinDots 12 12 7.3 0.62 10 0)
)
$iconDefs['ShellIconPinwheelGeometry'] = @{ Kind = 'mech'; Figures = (MechanicalGeom ($pinwheelParts -join ' ')) }

# 摆线轮 A/B：平滑多瓣盘 + 偏心孔
$cycloidWheelParts = @(
    (LobedDiskPath 12 12 7.2 0.72 6 48),
    (CirclePath 13.1 12.8 1.85)
)
$iconDefs['ShellIconCycloidWheelGeometry'] = @{ Kind = 'mech'; Figures = (MechanicalGeom ($cycloidWheelParts -join ' ')) }

# 摆线副：针齿环内偏心多瓣盘
$cycloidPairParts = @(
    (CirclePath 12 12 9.5),
    (PinDots 12 12 7.9 0.48 10 18),
    (LobedDiskPath 12 12 5.45 0.55 6 48),
    (CirclePath 12.9 12.7 1.35)
)
$iconDefs['ShellIconCycloidGeometry'] = @{ Kind = 'mech'; Figures = (MechanicalGeom ($cycloidPairParts -join ' ')) }
$iconDefs['ShellIconCycloidPairGeometry'] = @{ Kind = 'mech'; Figures = (MechanicalGeom ($cycloidPairParts -join ' ')) }

# 曲轴侧视示意：左右同轴主轴颈轮廓 + 两片竖向曲柄腹板 + 上方偏心连杆轴颈轮廓
$crankParts = @(
    'M 2,15.5 A 1.8,1.8 0 0 1 3.8,13.7 L 5.6,13.7 A 1.8,1.8 0 0 1 7.4,15.5 A 1.8,1.8 0 0 1 5.6,17.3 L 3.8,17.3 A 1.8,1.8 0 0 1 2,15.5 Z',
    'M 16.6,15.5 A 1.8,1.8 0 0 1 18.4,13.7 L 20.2,13.7 A 1.8,1.8 0 0 1 22,15.5 A 1.8,1.8 0 0 1 20.2,17.3 L 18.4,17.3 A 1.8,1.8 0 0 1 16.6,15.5 Z',
    'M 7.4,8.4 L 7.4,15.5',
    'M 16.6,8.4 L 16.6,15.5',
    'M 7.4,8.4 A 1.8,1.8 0 0 1 9.2,6.6 L 14.8,6.6 A 1.8,1.8 0 0 1 16.6,8.4 A 1.8,1.8 0 0 1 14.8,10.2 L 9.2,10.2 A 1.8,1.8 0 0 1 7.4,8.4 Z'
)
$shaft = ($crankParts -join ' ')
$iconDefs['ShellIconCrankshaftGeometry'] = @{ Kind = 'mech'; Figures = (MechanicalGeom $shaft) }
# Compatibility alias: existing callers may still reference the legacy shaft key.
$iconDefs['ShellIconShaftGeometry'] = @{ Kind = 'mech'; Figures = (MechanicalGeom $shaft) }

# 轴承 / 支承：内外圈 + 滚动体
$bearingParts = @(
    (CirclePath 12 12 9.6),
    (CirclePath 12 12 2.9),
    (PinDots 12 12 6.25 0.95 8 0)
)
$iconDefs['ShellIconBearingGeometry'] = @{ Kind = 'mech'; Figures = (MechanicalGeom ($bearingParts -join ' ')) }

# 载荷：扭矩箭头
$iconDefs['ShellIconTorqueGeometry'] = @{ Kind = 'mech'; Figures = (MechanicalGeom (TorquePath)) }

# ---------- Write XAML ----------
$xamlPath = Join-Path $AppRoot 'Styles\ShellIcons.xaml'
$sb = [System.Text.StringBuilder]::new()
[void]$sb.AppendLine('<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"')
[void]$sb.AppendLine('                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">')
[void]$sb.AppendLine('    <!--')
[void]$sb.AppendLine('        M2-ICONS-1R 壳体图标几何（统一 24x24 画布，圆端/圆角由使用处 Path 设置）。')
[void]$sb.AppendLine('        所有几何均以 M 0,0 M 24,24 固定透明画布边界，配合 Path Stretch="Uniform" 使用，')
[void]$sb.AppendLine('        避免不同轮廓因自身包围盒差异被拉伸变形。')
[void]$sb.AppendLine('')
[void]$sb.AppendLine('        Lucide 图标（search / folder-open / save / log-out / circle-question-mark /')
[void]$sb.AppendLine('        message-square-text / database / settings-2 / file-text）来自')
[void]$sb.AppendLine('        https://github.com/lucide-icons/lucide')
[void]$sb.AppendLine('        commit d12716834ef2abe45c351e72f023ab69b6738fe2，ISC License；')
[void]$sb.AppendLine('        完整版权许可与来源清单见 Resource/Icons/LICENSE-lucide.txt 与 Resource/Icons/SOURCES.md。')
[void]$sb.AppendLine('')
[void]$sb.AppendLine('        机械对象图标（整机/齿轮副/太阳轮/行星轮/针轮/摆线轮/摆线副/轴/轴承/载荷）')
[void]$sb.AppendLine('        为同风格 24x24 原创线性结构图标，不来自 Lucide，也不使用天体或花朵符号。')
[void]$sb.AppendLine('    -->')
foreach ($key in $iconDefs.Keys) {
    $def = $iconDefs[$key]
    if ($def.Kind -eq 'lucide') {
        $fig = LucideGeom $def.Name $srcDir
    } else {
        $fig = $def.Figures
    }
    $escaped = $fig.Replace('&', '&amp;').Replace('"', '&quot;').Replace('<', '&lt;').Replace('>', '&gt;')
    [void]$sb.AppendLine('    <PathGeometry x:Key="' + $key + '" Figures="' + $escaped + '"/>')
}
[void]$sb.AppendLine('</ResourceDictionary>')
[System.IO.File]::WriteAllText($xamlPath, $sb.ToString(), [System.Text.UTF8Encoding]::new($false))

# ---------- Validate parse & bounds ----------
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase
$parsed = @{}
foreach ($key in $iconDefs.Keys) {
    $fig = if ($iconDefs[$key].Kind -eq 'lucide') { LucideGeom $iconDefs[$key].Name $srcDir } else { $iconDefs[$key].Figures }
    try {
        $g = [System.Windows.Media.Geometry]::Parse($fig)
    } catch {
        Write-Host "PARSE FAIL $key : $_"
        throw
    }
    $b = $g.Bounds
    if ([Math]::Abs($b.X) -gt 0.001 -or [Math]::Abs($b.Y) -gt 0.001 -or [Math]::Abs($b.Width - 24) -gt 0.001 -or [Math]::Abs($b.Height - 24) -gt 0.001) {
        Write-Host "BOUNDS WARN $key : $($b.X),$($b.Y),$($b.Width),$($b.Height)"
    }
    $parsed[$key] = $g
    Write-Host ("OK {0,-32} bounds={1},{2},{3},{4}" -f $key, $b.X, $b.Y, $b.Width, $b.Height)
}

# ---------- Render contact sheet ----------
function Render-Icon($geom, [double]$size, [double]$thickness, [System.Windows.Media.Brush]$stroke) {
    $p = New-Object System.Windows.Shapes.Path
    $p.Data = $geom
    $p.Width = $size; $p.Height = $size
    $p.Stretch = [System.Windows.Media.Stretch]::Uniform
    $p.Stroke = $stroke
    $p.StrokeThickness = $thickness
    $p.StrokeStartLineCap = [System.Windows.Media.PenLineCap]::Round
    $p.StrokeEndLineCap = [System.Windows.Media.PenLineCap]::Round
    $p.StrokeLineJoin = [System.Windows.Media.PenLineJoin]::Round
    $p.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Center
    $p.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
    $p.Measure([System.Windows.Size]::new($size, $size))
    $p.Arrange([System.Windows.Rect]::new(0, 0, $size, $size))
    $p.UpdateLayout()
    return $p
}

$keys = @($iconDefs.Keys)
$cellW = 150; $cellH = 170
$cols = 6
$rows = [Math]::Ceiling($keys.Count / $cols)
$canvasW = $cols * $cellW; $canvasH = $rows * $cellH
$canvas = New-Object System.Windows.Controls.Canvas
$canvas.Width = $canvasW; $canvas.Height = $canvasH
$canvas.Background = [System.Windows.Media.Brushes]::White
$ink = [System.Windows.Media.Brushes]::Black
for ($idx = 0; $idx -lt $keys.Count; $idx++) {
    $key = $keys[$idx]
    $col = $idx % $cols; $row = [Math]::Floor($idx / $cols)
    $x0 = $col * $cellW; $y0 = $row * $cellH
    $label = New-Object System.Windows.Controls.TextBlock
    $label.Text = $key.Replace('ShellIcon', '').Replace('Geometry', '')
    $label.FontSize = 11
    $label.Foreground = $ink
    $label.Width = $cellW - 10
    $label.TextAlignment = [System.Windows.TextAlignment]::Center
    [System.Windows.Controls.Canvas]::SetLeft($label, $x0 + 5)
    [System.Windows.Controls.Canvas]::SetTop($label, $y0 + 4)
    $canvas.Children.Add($label) | Out-Null
    $sizes = @(
        @{ S = 22; X = 20; Y = 30; Label = '22' },
        @{ S = 20; X = 62; Y = 30; Label = '20' },
        @{ S = 18; X = 100; Y = 30; Label = '18' }
    )
    $pos = 0
    foreach ($sz in $sizes) {
        $el = Render-Icon $parsed[$key] $sz.S 1.75 $ink
        [System.Windows.Controls.Canvas]::SetLeft($el, $x0 + $sz.X)
        [System.Windows.Controls.Canvas]::SetTop($el, $y0 + $sz.Y)
        $canvas.Children.Add($el) | Out-Null
        $pos++
    }
    # 16 DIP chip preview with 1.5 stroke (current code-behind values)
    $chipWrapper = New-Object System.Windows.Controls.Border
    $chipWrapper.Width = 16; $chipWrapper.Height = 16
    $chipEl = Render-Icon $parsed[$key] 16 1.75 $ink
    $chipWrapper.Child = $chipEl
    [System.Windows.Controls.Canvas]::SetLeft($chipWrapper, $x0 + 20)
    [System.Windows.Controls.Canvas]::SetTop($chipWrapper, $y0 + 66)
    $canvas.Children.Add($chipWrapper) | Out-Null
    $chipLbl = New-Object System.Windows.Controls.TextBlock
    $chipLbl.Text = '16'
    $chipLbl.FontSize = 10
    $chipLbl.Foreground = $ink
    [System.Windows.Controls.Canvas]::SetLeft($chipLbl, $x0 + 40)
    [System.Windows.Controls.Canvas]::SetTop($chipLbl, $y0 + 65)
    $canvas.Children.Add($chipLbl) | Out-Null
    # large preview 64 DIP
    $big = Render-Icon $parsed[$key] 64 1.75 $ink
    [System.Windows.Controls.Canvas]::SetLeft($big, $x0 + 60)
    [System.Windows.Controls.Canvas]::SetTop($big, $y0 + 82)
    $canvas.Children.Add($big) | Out-Null
}
$canvas.Measure([System.Windows.Size]::new($canvasW, $canvasH))
$canvas.Arrange([System.Windows.Rect]::new(0, 0, $canvasW, $canvasH))
$canvas.UpdateLayout()
$rtb = New-Object System.Windows.Media.Imaging.RenderTargetBitmap($canvasW, $canvasH, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
$rtb.Render($canvas)
$enc = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
$enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($rtb))
$previewPath = $PreviewPath
$previewDir = Split-Path -Parent $previewPath
if (-not [string]::IsNullOrWhiteSpace($previewDir) -and -not (Test-Path -LiteralPath $previewDir)) {
    New-Item -ItemType Directory -Force -Path $previewDir | Out-Null
}
$fs = [System.IO.File]::Open($previewPath, [System.IO.FileMode]::Create)
$enc.Save($fs)
$fs.Close()
Write-Host "WROTE $xamlPath"
Write-Host "WROTE $previewPath"
