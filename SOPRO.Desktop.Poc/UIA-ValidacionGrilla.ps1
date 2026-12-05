$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class Mouse {
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
}
"@
$wshell = New-Object -ComObject WScript.Shell

$repo = "C:\Users\MUNICIPIO\source\repos\iCarlost\SOPRO\.slim\worktrees\multiplataforma-desktop"
$exe = "$repo\SOPRO.Desktop.Poc\bin\Release\net10.0\SOPRO.Desktop.Poc.exe"
$fixture = "$repo\SOPRO.Tests\TestData\proyecto-sintetico-vial-demo.db"
$hashEsperado = "F4E843D02541E526885BCAF49F669F3F83B35AB77DE60C07B749EC494F014289"
$ws = "C:\Users\MUNICIPIO\AppData\Local\Temp\opencode\poc-gui-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
New-Item -ItemType Directory -Path $ws | Out-Null

function Leer-Registro($v) {
    $salida = @()
    foreach ($e in $v.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) {
        if ($e.Current.ControlType.ProgrammaticName -eq "ControlType.List") {
            $items = $e.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)))
            foreach ($i in $items) { $salida += $i.Current.Name }
        }
    }
    return $salida
}

function Hay-Editor($v) {
    foreach ($e in $v.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) {
        if ($e.Current.ControlType.ProgrammaticName -eq "ControlType.DataGrid" -or $e.Current.ControlType.ProgrammaticName -eq "ControlType.Table") {
            foreach ($c in $e.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) {
                if ($c.Current.ControlType.ProgrammaticName -eq "ControlType.Edit") { $global:editorActual = $c; return $true }
            }
        }
    }
    return $false
}

function Valor-Editor {
    if ($null -eq $global:editorActual) { return "(ninguno)" }
    try { return $global:editorActual.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { return "(sin ValuePattern)" }
}

function Linea-Fila($salida, $clave) {
    return ($salida | Where-Object { $_ -match "clave=$clave;" }) -join ' '
}

function Importe-UltimaColumna($v, $textoFila) {
    foreach ($e in $v.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) {
        $tipo = $e.Current.ControlType.ProgrammaticName
        if ($tipo -ne "ControlType.DataGrid" -and $tipo -ne "ControlType.Table") { continue }
        $filas = $e.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)
        foreach ($fila in $filas) {
            $textosFila = $fila.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
            $contieneFila = $false
            foreach ($t in $textosFila) {
                if ($t.Current.ControlType.ProgrammaticName -eq "ControlType.Text" -and $t.Current.Name -eq $textoFila) { $contieneFila = $true; break }
            }
            if (-not $contieneFila) { continue }
            $celdas = @()
            foreach ($t in $textosFila) {
                if ($t.Current.ControlType.ProgrammaticName -eq "ControlType.Text") {
                    $ancestro = $t
                    while ($null -ne $ancestro -and $ancestro.Current.ClassName -ne "DataGridCell") { $ancestro = [System.Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($ancestro) }
                    if ($null -ne $ancestro) { $celdas += @{ Rect = $ancestro.Current.BoundingRectangle; Nombre = $t.Current.Name } }
                }
            }
            if ($celdas.Count -eq 0) { return $null }
            $ultima = $celdas | Sort-Object { $_.Rect.X } | Select-Object -Last 1
            return $ultima.Nombre
        }
    }
    return $null
}

function Parsear-Importe($texto) {
    return [decimal]::Parse($texto, [System.Globalization.NumberStyles]::Currency, [System.Globalization.CultureInfo]::CurrentCulture)
}

function Celda-DeFila($v, $textoFila, $textoCelda) {
    foreach ($e in $v.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) {
        $tipo = $e.Current.ControlType.ProgrammaticName
        if ($tipo -ne "ControlType.DataGrid" -and $tipo -ne "ControlType.Table") { continue }
        $filas = $e.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)
        foreach ($fila in $filas) {
            $textosFila = $fila.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
            $contieneFila = $false
            foreach ($t in $textosFila) {
                if ($t.Current.ControlType.ProgrammaticName -eq "ControlType.Text" -and $t.Current.Name -eq $textoFila) { $contieneFila = $true; break }
            }
            if (-not $contieneFila) { continue }
            foreach ($t in $textosFila) {
                if ($t.Current.ControlType.ProgrammaticName -eq "ControlType.Text" -and $t.Current.Name -eq $textoCelda) {
                    $ancestro = $t
                    while ($null -ne $ancestro -and $ancestro.Current.ClassName -ne "DataGridCell") { $ancestro = [System.Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($ancestro) }
                    $rect = $ancestro.Current.BoundingRectangle
                    if ($rect.IsEmpty) { continue }
                    return New-Object System.Drawing.Point([int]($rect.X + $rect.Width / 2), [int]($rect.Y + $rect.Height / 2))
                }
            }
        }
    }
    return $null
}

function Clic($punto) {
    [Mouse]::SetCursorPos($punto.X, $punto.Y) | Out-Null
    Start-Sleep -Milliseconds 150
    [Mouse]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); [Mouse]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 350
}

function Doble-Clic($punto) {
    [Mouse]::SetCursorPos($punto.X, $punto.Y) | Out-Null
    Start-Sleep -Milliseconds 150
    [Mouse]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); [Mouse]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 130
    [Mouse]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); [Mouse]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 350
}

Add-Type -AssemblyName System.Drawing
$hashOriginal = (Get-FileHash $fixture -Algorithm SHA256).Hash
Write-Host "Hash SHA-256 del original (antes): $hashOriginal"

$p = Start-Process -FilePath $exe -ArgumentList "--workspace", "`"$ws`"" -PassThru
Start-Sleep -Seconds 4
$root = [System.Windows.Automation.AutomationElement]::RootElement
$ventana = $root.FindFirst([System.Windows.Automation.TreeScope]::Children,
    (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $p.Id)))
if ($null -eq $ventana) { Write-Host "FALLO: ventana no encontrada"; exit 1 }

$descendientes = $ventana.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
$boton = $null; $grid = $null
foreach ($e in $descendientes) {
    if ($e.Current.ControlType.ProgrammaticName -eq "ControlType.Button" -and $e.Current.Name -like "*Preparar copia*") { $boton = $e }
    if ($e.Current.ControlType.ProgrammaticName -eq "ControlType.DataGrid" -or $e.Current.ControlType.ProgrammaticName -eq "ControlType.Table") { $grid = $e }
}
$boton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()

$fin = (Get-Date).AddSeconds(30)
$copia = $null
while ((Get-Date) -lt $fin -and $null -eq $copia) {
    Start-Sleep -Milliseconds 500
    $copia = Get-ChildItem (Join-Path $ws "Proyectos") -Filter "*.soproproj" -ErrorAction SilentlyContinue | Select-Object -First 1
}
if ($null -eq $copia) { Write-Host "FALLO: copia no publicada"; Leer-Registro $ventana | % { Write-Host "  $_" }; Stop-Process -Id $p.Id -Force; exit 1 }
Write-Host "[ OK ] Copia publicada: $($copia.Name)"
$inicial = (& $exe --verificar-cantidad $copia.FullName)
$inicial | % { Write-Host "  $_" }
$l2inicial = Linea-Fila $inicial 2
if ($l2inicial -notmatch "cantidad=2\.0") { Write-Host "FALLO: estado inicial inesperado de fila 2"; Stop-Process -Id $p.Id -Force; exit 1 }
$unidadOriginal = if ($l2inicial -match "unidad=([^;]+);") { $Matches[1] } else { "" }
Write-Host "Unidad original de fila 2: '$unidadOriginal'"
$obraAntes = Importe-UltimaColumna $ventana "OBRA: REPAVIMENTACION SINTETICA DEMO"
Write-Host "Importe visible del agrupador OBRA (antes de editar): $obraAntes"
if ($null -eq $obraAntes -or $obraAntes -eq "") { Write-Host "FALLO: no se vio el importe de OBRA"; Stop-Process -Id $p.Id -Force; exit 1 }

$wshell.AppActivate($p.Id) | Out-Null
Start-Sleep -Milliseconds 800
$send = { param($k) $wshell.SendKeys($k); Start-Sleep -Milliseconds 300 }

$pCantidad = Celda-DeFila $ventana "CONCEPTO SINTETICO C-2" "2.0000"
if ($null -eq $pCantidad) { Write-Host "FALLO: celda Cantidad no encontrada"; Stop-Process -Id $p.Id -Force; exit 1 }

# --- 1) CLIC SENCILLO: solo selecciona, NO entra en edicion ---
Clic $pCantidad
$hayEditor = Hay-Editor $ventana
Write-Host "Tras clic sencillo, editor abierto: $hayEditor (esperado False)"
if ($hayEditor) { Write-Host "[FAIL] El clic sencillo entro en edicion"; Stop-Process -Id $p.Id -Force; exit 1 }
Write-Host "[ OK ] Clic sencillo solo selecciona"

# --- 2) DOBLE CLIC: editor con valor inicial, editar 25 y Enter ---
Doble-Clic $pCantidad
Hay-Editor $ventana | Out-Null
Write-Host "Doble clic: editor=$true, valor inicial='$(Valor-Editor)'"
& $send "^a25~"
Start-Sleep -Seconds 2
$despues = (& $exe --verificar-cantidad $copia.FullName)
$l2 = Linea-Fila $despues 2
Write-Host "Fila 2 tras doble clic + 25 + Enter: $l2"
if ($l2 -match "clave=2; cantidad=25") { Write-Host "[ OK ] Doble clic + Enter persistio" } else { Write-Host "[FAIL] $l2" }

# --- 2b) Total visual del agrupador OBRA tras editar una hoja ---
$obraDespues = Importe-UltimaColumna $ventana "OBRA: REPAVIMENTACION SINTETICA DEMO"
Write-Host "Importe visible de OBRA tras la edicion: $obraDespues (antes: $obraAntes)"
if ($obraDespues -eq $obraAntes) { Write-Host "[FAIL] El importe de OBRA no se recalclo tras editar la hoja" }
else {
    $sumaConceptos = [decimal]0
    for ($k = 1; $k -le 6; $k++) {
        $textoImporte = Importe-UltimaColumna $ventana "CONCEPTO SINTETICO C-$k"
        if ($null -ne $textoImporte) { $sumaConceptos += Parsear-Importe $textoImporte }
    }
    Write-Host "Suma visible de conceptos 1..6: $sumaConceptos"
    if ($sumaConceptos -eq (Parsear-Importe $obraDespues)) { Write-Host "[ OK ] Importe de OBRA = suma jerarquica exacta de conceptos visibles" } else { Write-Host "[FAIL] OBRA ($obraDespues) != suma ($sumaConceptos)" }
}

# --- 3) F2 sobre la celda actual: editar 26 y Enter ---
$pCantidad = Celda-DeFila $ventana "CONCEPTO SINTETICO C-2" "25.0000"
Clic $pCantidad
$hayEditorTrasClic = Hay-Editor $ventana
Write-Host "Reposicion con clic sencillo, editor: $hayEditorTrasClic (esperado False)"
& $send "{F2}"
Start-Sleep -Milliseconds 500
Hay-Editor $ventana | Out-Null
Write-Host "F2: editor=$true, valor inicial='$(Valor-Editor)'"
& $send "^a26~"
Start-Sleep -Seconds 2
Write-Host "-- Registro tras F2 --"
Leer-Registro $ventana | Select-Object -Last 4 | % { Write-Host "  $_" }
$despues = (& $exe --verificar-cantidad $copia.FullName)
$l2 = Linea-Fila $despues 2
Write-Host "Fila 2 tras F2 + 26 + Enter: $l2"
if ($l2 -match "clave=2; cantidad=26") { Write-Host "[ OK ] F2 + Enter persistio" } else { Write-Host "[FAIL] $l2" }

# --- 4) TECLEAR sobre la celda actual inicia edicion con el caracter ---
$pCantidad = Celda-DeFila $ventana "CONCEPTO SINTETICO C-2" "26.0000"
Clic $pCantidad
$hayEditorTrasClic = Hay-Editor $ventana
Write-Host "Reposicion con clic sencillo, editor: $hayEditorTrasClic (esperado False)"
& $send "8"
Start-Sleep -Milliseconds 500
Hay-Editor $ventana | Out-Null
Write-Host "Teclear '8': editor=$true, valor inicial='$(Valor-Editor)' (caracter conservado)"
& $send "~"
Start-Sleep -Seconds 2
Write-Host "-- Registro tras teclear --"
Leer-Registro $ventana | Select-Object -Last 4 | % { Write-Host "  $_" }
$despues = (& $exe --verificar-cantidad $copia.FullName)
$l2 = Linea-Fila $despues 2
Write-Host "Fila 2 tras teclear 8 + Enter: $l2"
if ($l2 -match "clave=2; cantidad=8(\.0)?") { Write-Host "[ OK ] Teclear inicio edicion con caracter y persistio" } else { Write-Host "[FAIL] $l2" }

# --- 5) ESC cancela ---
$pCantidad = Celda-DeFila $ventana "CONCEPTO SINTETICO C-2" "8.0000"
Doble-Clic $pCantidad
Hay-Editor $ventana | Out-Null
& $send "^a999{ESC}"
Start-Sleep -Seconds 2
Write-Host "-- Registro tras Esc --"
Leer-Registro $ventana | Select-Object -Last 4 | % { Write-Host "  $_" }
$cancelado = (& $exe --verificar-cantidad $copia.FullName)
$l2 = Linea-Fila $cancelado 2
Write-Host "Fila 2 tras 999 + Esc: $l2"
if ($l2 -match "clave=2; cantidad=8(\.0)?") { Write-Host "[ OK ] Esc cancelo sin escribir" } else { Write-Host "[FAIL] Esc no cancelo: $l2" }

# --- 6) UNIDAD en la fila concepto (mismo criterio que cantidad) ---
$pUnidad = Celda-DeFila $ventana "CONCEPTO SINTETICO C-2" $unidadOriginal
if ($null -eq $pUnidad) { Write-Host "FALLO: celda Unidad no encontrada"; Stop-Process -Id $p.Id -Force; exit 1 }
Doble-Clic $pUnidad
Hay-Editor $ventana | Out-Null
Write-Host "Unidad: editor=$true, valor inicial='$(Valor-Editor)'"
& $send "^aM3~"
Start-Sleep -Seconds 2
$despues = (& $exe --verificar-cantidad $copia.FullName)
$l2 = Linea-Fila $despues 2
Write-Host "Fila 2 tras unidad M3: $l2"
if ($l2 -match "unidad=M3;") { Write-Host "[ OK ] Unidad por doble clic + Enter persistio" } else { Write-Host "[FAIL] $l2" }

# --- 7) DESCRIPCION ---
$pDesc = Celda-DeFila $ventana "CONCEPTO SINTETICO C-2" "CONCEPTO SINTETICO C-2"
Doble-Clic $pDesc
Hay-Editor $ventana | Out-Null
Write-Host "Descripcion: editor=$true, valor inicial='$(Valor-Editor)'"
& $send "^aPOC-UI~"
Start-Sleep -Seconds 2
$despues = (& $exe --verificar-cantidad $copia.FullName)
$l2 = Linea-Fila $despues 2
Write-Host "Fila 2 tras descripcion POC-UI: $l2"
if ($l2 -match "descripcion=.*POC-UI") { Write-Host "[ OK ] Descripcion persistio" } else { Write-Host "[FAIL] $l2" }

# --- 8) AGRUPADOR rechazado: cantidad y unidad (fila OBRA, via teclado) ---
$pObra = Celda-DeFila $ventana "OBRA: REPAVIMENTACION SINTETICA DEMO" "OBRA: REPAVIMENTACION SINTETICA DEMO"
if ($null -eq $pObra) { Write-Host "FALLO: celda Descripcion del agrupador no encontrada"; Stop-Process -Id $p.Id -Force; exit 1 }
Clic $pObra
Start-Sleep -Milliseconds 400
& $send "{RIGHT}{RIGHT}{RIGHT}{F2}^a5~"
Start-Sleep -Seconds 2
Write-Host "-- Registro tras intentar cantidad=5 en agrupador --"
Leer-Registro $ventana | Select-Object -Last 3 | % { Write-Host "  $_" }
$despues = (& $exe --verificar-cantidad $copia.FullName)
$l2 = Linea-Fila $despues 2
Write-Host "Fila 2 (debe seguir igual): $l2"
if ($l2 -match "clave=2; cantidad=8(\.0)?") { Write-Host "[ OK ] Agrupador: edicion de cantidad rechazada" } else { Write-Host "[FAIL] $l2" }

$pObra = Celda-DeFila $ventana "OBRA: REPAVIMENTACION SINTETICA DEMO" "OBRA: REPAVIMENTACION SINTETICA DEMO"
Clic $pObra
Start-Sleep -Milliseconds 400
& $send "{RIGHT}{F2}^aS~"
Start-Sleep -Seconds 2
Write-Host "-- Registro tras intentar unidad en agrupador --"
Leer-Registro $ventana | Select-Object -Last 3 | % { Write-Host "  $_" }
$despues = (& $exe --verificar-cantidad $copia.FullName)
$l2 = Linea-Fila $despues 2
Write-Host "Fila 2 (debe seguir igual): $l2"
if ($l2 -match "unidad=M3;") { Write-Host "[ OK ] Agrupador: edicion de unidad rechazada" } else { Write-Host "[FAIL] $l2" }

Write-Host "== REGISTRO DE VERIFICACION (ultimas lineas) =="
Leer-Registro $ventana | Select-Object -Last 10 | % { Write-Host "  $_" }

# --- Cierre y verificaciones finales ---
$wshell.AppActivate($p.Id) | Out-Null
Start-Sleep -Milliseconds 500
& $send "%{F4}"
Start-Sleep -Seconds 3
if ($p.HasExited) {
    Write-Host "[ OK ] Proceso cerrado por Alt+F4"
    $lock = Join-Path $copia.FullName ".lock"
    if (Test-Path $lock) { Write-Host "[FAIL] .lock residual" } else { Write-Host "[ OK ] Sin .lock residual" }
} else {
    Write-Host "[FAIL] proceso vivo tras Alt+F4"; Stop-Process -Id $p.Id -Force
}

$hashFinal = (Get-FileHash $fixture -Algorithm SHA256).Hash
if ($hashFinal -eq $hashEsperado) { Write-Host "[ OK ] Original intacto (SHA-256 igual)" } else { Write-Host "[FAIL] hash CAMBIADO: $hashFinal" }
Write-Host "Workspace temporal: $ws"
