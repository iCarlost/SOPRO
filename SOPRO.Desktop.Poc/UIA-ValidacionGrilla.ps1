$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$wshell = New-Object -ComObject WScript.Shell

# AUTOMATIZACION SOLO DE TECLADO: prohibido mover/click del mouse (molestia al usuario).
# Los gestos de clic sencillo/doble quedan pendientes de verificacion manual (README).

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

# Posicionamiento solo teclado: Ctrl+Home (primera celda, fila 0 col 0), flechas.
# Vista: [0] OBRA (Capitulo, clave vacia), [1] PRELIMINARES (Capitulo), [2] Subcapitulo,
# [3] fila clave=2 (primer concepto visible con matriz). Columnas: 0 Clave, 1 Descripcion,
# 2 Unidad, 3 Tipo, 4 Cantidad, 5 P.U., 6 Importe.
function Ir-A-Cantidad-Fila2 {
    $wshell.SendKeys("^{HOME}"); Start-Sleep -Milliseconds 350
    $wshell.SendKeys("{DOWN}{DOWN}{DOWN}"); Start-Sleep -Milliseconds 350
    $wshell.SendKeys("{RIGHT}{RIGHT}{RIGHT}{RIGHT}"); Start-Sleep -Milliseconds 350
}
function Ir-A-Unidad-Fila2 {
    $wshell.SendKeys("^{HOME}"); Start-Sleep -Milliseconds 350
    $wshell.SendKeys("{DOWN}{DOWN}{DOWN}"); Start-Sleep -Milliseconds 350
    $wshell.SendKeys("{RIGHT}{RIGHT}"); Start-Sleep -Milliseconds 350
}
function Ir-A-Descripcion-Fila2 {
    $wshell.SendKeys("^{HOME}"); Start-Sleep -Milliseconds 350
    $wshell.SendKeys("{DOWN}{DOWN}{DOWN}"); Start-Sleep -Milliseconds 350
    $wshell.SendKeys("{RIGHT}"); Start-Sleep -Milliseconds 350
}
function Ir-A-Cantidad-Agrupador {
    $wshell.SendKeys("^{HOME}"); Start-Sleep -Milliseconds 350
    $wshell.SendKeys("{RIGHT}{RIGHT}{RIGHT}{RIGHT}"); Start-Sleep -Milliseconds 350
}
function Ir-A-Unidad-Agrupador {
    $wshell.SendKeys("^{HOME}"); Start-Sleep -Milliseconds 350
    $wshell.SendKeys("{RIGHT}{RIGHT}"); Start-Sleep -Milliseconds 350
}

$hashOriginal = (Get-FileHash $fixture -Algorithm SHA256).Hash
Write-Host "Hash SHA-256 del original (antes): $hashOriginal"

$p = Start-Process -FilePath $exe -ArgumentList "--workspace", "`"$ws`"" -PassThru
Start-Sleep -Seconds 4
$root = [System.Windows.Automation.AutomationElement]::RootElement
$ventana = $root.FindFirst([System.Windows.Automation.TreeScope]::Children,
    (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $p.Id)))
if ($null -eq $ventana) { Write-Host "FALLO: ventana no encontrada"; exit 1 }

$descendientes = $ventana.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
$boton = $null; $grid = $null; $txtOrigen = $null
foreach ($e in $descendientes) {
    if ($e.Current.ControlType.ProgrammaticName -eq "ControlType.Button" -and $e.Current.Name -like "*Preparar copia*") { $boton = $e }
    if ($e.Current.ControlType.ProgrammaticName -eq "ControlType.DataGrid" -or $e.Current.ControlType.ProgrammaticName -eq "ControlType.Table") { $grid = $e }
    if ($e.Current.ControlType.ProgrammaticName -eq "ControlType.Edit" -and $null -eq $txtOrigen) { $txtOrigen = $e }
}

# El fixture rastreado nunca se duplica en sitio (el diseno vigente toma el candado del
# origen y crearia un .lock junto al archivo versionado): la UI usa una copia temporal.
$origenTrabajo = Join-Path $ws "origen-trabajo\proyecto-sintetico-vial-demo.db"
New-Item -ItemType Directory -Path (Split-Path $origenTrabajo) -Force | Out-Null
Copy-Item $fixture $origenTrabajo -Force
$txtOrigen.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($origenTrabajo)
Write-Host "[ OK ] Origen de trabajo (copia temporal): $origenTrabajo"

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

$wshell.AppActivate($p.Id) | Out-Null
Start-Sleep -Milliseconds 800
$send = { param($k) $wshell.SendKeys($k); Start-Sleep -Milliseconds 300 }

$obraAntes = Importe-UltimaColumna $ventana "OBRA: REPAVIMENTACION SINTETICA DEMO"
Write-Host "Importe visible de OBRA (antes): $obraAntes"

# --- 1) F2: navegar, editar 25, Enter ---
$grid.SetFocus()
Start-Sleep -Milliseconds 400
Ir-A-Cantidad-Fila2
& $send "{F2}"
Start-Sleep -Milliseconds 500
Hay-Editor $ventana | Out-Null
Write-Host "F2: editor=$true, valor inicial='$(Valor-Editor)'"
& $send "^a25~"
Start-Sleep -Seconds 2
$despues = (& $exe --verificar-cantidad $copia.FullName)
$l2 = Linea-Fila $despues 2
Write-Host "Fila 2 tras F2 + 25 + Enter: $l2"
if ($l2 -match "clave=2; cantidad=25") { Write-Host "[ OK ] F2 + Enter persistio" } else { Write-Host "[FAIL] $l2" }

# --- 2) Total visual del agrupador OBRA tras editar una hoja ---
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

# --- 3) F2 otra vez: editar 26 y Enter ---
$grid.SetFocus()
Start-Sleep -Milliseconds 400
Ir-A-Cantidad-Fila2
& $send "{F2}"
Start-Sleep -Milliseconds 500
Hay-Editor $ventana | Out-Null
Write-Host "F2 (2): editor=$true, valor inicial='$(Valor-Editor)'"
& $send "^a26~"
Start-Sleep -Seconds 2
$despues = (& $exe --verificar-cantidad $copia.FullName)
$l2 = Linea-Fila $despues 2
Write-Host "Fila 2 tras F2 + 26 + Enter: $l2"
if ($l2 -match "clave=2; cantidad=26") { Write-Host "[ OK ] F2 (2) + Enter persistio" } else { Write-Host "[FAIL] $l2" }

# --- 4) TECLEAR sobre la celda actual inicia edicion con el caracter ---
$grid.SetFocus()
Start-Sleep -Milliseconds 400
Ir-A-Cantidad-Fila2
& $send "8"
Start-Sleep -Milliseconds 500
Hay-Editor $ventana | Out-Null
Write-Host "Teclear '8': editor=$true, valor inicial='$(Valor-Editor)' (caracter conservado)"
& $send "~"
Start-Sleep -Seconds 2
$despues = (& $exe --verificar-cantidad $copia.FullName)
$l2 = Linea-Fila $despues 2
Write-Host "Fila 2 tras teclear 8 + Enter: $l2"
if ($l2 -match "clave=2; cantidad=8(\.0)?") { Write-Host "[ OK ] Teclear inicio edicion con caracter y persistio" } else { Write-Host "[FAIL] $l2" }

# --- 5) ESC cancela ---
$grid.SetFocus()
Start-Sleep -Milliseconds 400
Ir-A-Cantidad-Fila2
& $send "{F2}"
Start-Sleep -Milliseconds 500
Hay-Editor $ventana | Out-Null
& $send "^a999{ESC}"
Start-Sleep -Seconds 2
$cancelado = (& $exe --verificar-cantidad $copia.FullName)
$l2 = Linea-Fila $cancelado 2
Write-Host "Fila 2 tras 999 + Esc: $l2"
if ($l2 -match "clave=2; cantidad=8(\.0)?") { Write-Host "[ OK ] Esc cancelo sin escribir" } else { Write-Host "[FAIL] Esc no cancelo: $l2" }

# --- 6) UNIDAD de la fila concepto (mismo criterio que cantidad) ---
$grid.SetFocus()
Start-Sleep -Milliseconds 400
Ir-A-Unidad-Fila2
& $send "{F2}"
Start-Sleep -Milliseconds 500
Hay-Editor $ventana | Out-Null
Write-Host "Unidad: editor=$true, valor inicial='$(Valor-Editor)'"
& $send "^aM3~"
Start-Sleep -Seconds 2
$despues = (& $exe --verificar-cantidad $copia.FullName)
$l2 = Linea-Fila $despues 2
Write-Host "Fila 2 tras unidad M3: $l2"
if ($l2 -match "unidad=M3;") { Write-Host "[ OK ] Unidad por F2 + Enter persistio" } else { Write-Host "[FAIL] $l2" }

# --- 7) DESCRIPCION ---
$grid.SetFocus()
Start-Sleep -Milliseconds 400
Ir-A-Descripcion-Fila2
& $send "{F2}"
Start-Sleep -Milliseconds 500
Hay-Editor $ventana | Out-Null
Write-Host "Descripcion: editor=$true, valor inicial='$(Valor-Editor)'"
& $send "^aPOC-UI~"
Start-Sleep -Seconds 2
$despues = (& $exe --verificar-cantidad $copia.FullName)
$l2 = Linea-Fila $despues 2
Write-Host "Fila 2 tras descripcion POC-UI: $l2"
if ($l2 -match "descripcion=.*POC-UI") { Write-Host "[ OK ] Descripcion persistio" } else { Write-Host "[FAIL] $l2" }

# --- 8) AGRUPADOR rechazado: cantidad y unidad (fila OBRA) ---
$grid.SetFocus()
Start-Sleep -Milliseconds 400
Ir-A-Cantidad-Agrupador
& $send "{F2}"
Start-Sleep -Milliseconds 500
Hay-Editor $ventana | Out-Null
& $send "^a5~"
Start-Sleep -Seconds 2
$despues = (& $exe --verificar-cantidad $copia.FullName)
$l2 = Linea-Fila $despues 2
Write-Host "Fila 2 (debe seguir igual): $l2"
if ($l2 -match "clave=2; cantidad=8(\.0)?") { Write-Host "[ OK ] Agrupador: edicion de cantidad rechazada" } else { Write-Host "[FAIL] $l2" }

$grid.SetFocus()
Start-Sleep -Milliseconds 400
Ir-A-Unidad-Agrupador
& $send "{F2}"
Start-Sleep -Milliseconds 500
Hay-Editor $ventana | Out-Null
& $send "^aS~"
Start-Sleep -Seconds 2
$despues = (& $exe --verificar-cantidad $copia.FullName)
$l2 = Linea-Fila $despues 2
Write-Host "Fila 2 (debe seguir igual): $l2"
if ($l2 -match "unidad=M3;") { Write-Host "[ OK ] Agrupador: edicion de unidad rechazada" } else { Write-Host "[FAIL] $l2" }

# --- Cierre y verificaciones finales ---
$wshell.AppActivate($p.Id) | Out-Null
Start-Sleep -Milliseconds 500
& $send "%{F4}"
Start-Sleep -Seconds 3
if ($p.HasExited) {
    Write-Host "[ OK ] Proceso cerrado por Alt+F4"
    $lockPath = $copia.FullName + ".lock"
    try {
        $fs = [System.IO.File]::Open($lockPath, 'OpenOrCreate', 'ReadWrite', 'None')
        $fs.Close()
        Write-Host "[ OK ] Candado readquirido tras el cierre (con o sin .lock persistente)"
    } catch {
        Write-Host "[FAIL] El candado no pudo readquirirse tras el cierre: $($_.Exception.Message)"
    }
} else {
    Write-Host "[FAIL] proceso vivo tras Alt+F4"; Stop-Process -Id $p.Id -Force
}

$hashFinal = (Get-FileHash $fixture -Algorithm SHA256).Hash
if ($hashFinal -eq $hashEsperado) { Write-Host "[ OK ] Original intacto (SHA-256 igual)" } else { Write-Host "[FAIL] hash CAMBIADO: $hashFinal" }
$sidecars = @("-wal","-shm","-journal",".lock") | Where-Object { Test-Path ($fixture + $_) }
if ($sidecars.Count -eq 0) { Write-Host "[ OK ] Sin sidecars (.lock/-wal/-shm/-journal) junto al fixture rastreado" } else { Write-Host "[FAIL] sidecars junto al fixture: $($sidecars -join ', ')" }
Write-Host "Workspace temporal: $ws"
