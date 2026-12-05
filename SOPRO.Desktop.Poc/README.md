# SOPRO.Desktop.Poc — PoC de escritorio multiplataforma (ADR-0003)

Prototipo Avalonia que valida el ciclo **duplicar → abrir → editar → cerrar → reabrir**
sobre una **copia** de un proyecto de prueba, reutilizando los servicios existentes de
`SOPRO.Application`. No modifica la solución, no agrega persistencia propia, no referencia
`SOPRO.Reporting` (GDI) y no guarda mediante el contexto de sesión: toda escritura pasa por
los comandos ADR-0001 (`BudgetPersistenceService.ExecuteQuantityEditCommand` /
`ExecuteTextEditCommand`). Fuera de `SOPRO.Desktop.Poc/` no se modifica nada.

## Comandos

```powershell
# Restaurar y compilar (Release)
dotnet restore SOPRO.Desktop.Poc/SOPRO.Desktop.Poc.csproj --nologo
dotnet build SOPRO.Desktop.Poc/SOPRO.Desktop.Poc.csproj -c Release --no-restore --nologo

# Ciclo completo sin interfaz (14 pasos con las verificaciones 3b/4b; salida 0 = todo OK).
# --workspace evita escribir en %USERPROFILE%\Documents\SOPRO; sin él usa el workspace real.
# --cultura fuerza una cultura para validar la edición de cantidad (propone 1,5 y exige
# que se persista exactamente 1,5 tras reabrir).
dotnet run --project SOPRO.Desktop.Poc -c Release --no-build -- --selfcheck --workspace <carpeta-temporal> --limpiar-copia

# Sonda de bloqueo ENTRE PROCESOS (subproceso; lo invoca el selfcheck en el paso 3b)
SOPRO.Desktop.Poc.exe --probar-bloqueo <ruta-de-la-copia>   # 0 = rechazada (esperado), 1 = NO rechazada, 3 = error

# Interfaz gráfica
dotnet run --project SOPRO.Desktop.Poc -c Release --no-build
```

## Qué verifica el selfcheck

1. Hash SHA-256 del original antes/después del ciclo (intacto, sin sidecars).
2. Copia segura con `ProjectDuplicationService` (bloqueo exclusivo del origen, migración solo
   en el borrador, publicación sin sobrescribir). Si la apertura posterior falla, la copia
   recién publicada se elimina para no dejar huérfanos en el workspace.
3. Apertura con `ProjectLifecycleService` (candado + migración de esquema).
3. Segunda apertura en el **mismo proceso** rechazada (válida como prueba de dos ventanas en
   Windows; NO es prueba entre procesos).
3b. Sonda de bloqueo **entre procesos** real mediante subproceso (`--probar-bloqueo`).
4. Carga de grilla con `BudgetLoadService`; la visualización usa `ValuesByInternalName`
   (valores canónicos), no campos persistidos formateados por la PoC.
4b. Parseo de cantidad sin ambigüedad de cultura en la entrada de la PoC.
5. Edición de cantidad con `ExecuteQuantityEditCommand` (ADR-0001). Con `--cultura` el valor
   propuesto es 1,5 y el paso 9 exige que se persista **exactamente 1,5** tras reabrir
   (verificado bajo es-ES y es-MX; el núcleo corrigió el vaivén de cultura en a8ab2a1/#281).
6. Edición de descripción con los comandos ADR-0001 (contexto nuevo por operación, con
   transacción y bases esperadas; la descripción no transporta números).
7. Recarga en caliente de la grilla (solo lectura).
8–9. Cierre de sesión (candado liberado) y reapertura con persistencia verificada. Si la
     edición de cantidad está deshabilitada, se exige además que la cantidad quede sin
     cambios en la base.
10–12. Hash del original igual; cierre final sin residuo; copia eliminada si se pidió.

## Limitaciones documentadas (no afirmar como probadas)

- **Solo se ejecutó en Windows.** Ninguna compatibilidad Linux/macOS está demostrada hasta
  correr los mismos escenarios en los tres sistemas.
- **Riesgo de candado en Unix, sin validar:** en .NET sobre Unix la semántica de
  `FileShare` se apoya en bloqueos `fcntl` por proceso; la sonda de mismo proceso (paso 3)
  puede dar un falso negativo en Unix. La sonda entre procesos (3b) es la verificación
  válida, pero su resultado en Linux/macOS está pendiente de ejecutar.
- **Vaivén de cultura en la escritura de cantidad: corregido en el núcleo (a8ab2a1/#281).**
  Antes, `StageQuantityEdit` serializaba el decimal con cultura invariante y
  `HandleQuantityCellChange` lo reparseaba con la cultura actual, corrompiendo 1,5 → 15 en
  culturas coma (reproducido en esta PoC). El fix del núcleo pasa el `decimal` sin
  serializar; esta PoC eliminó la mitigación (columna de solo lectura / [SKIP]) y conserva
  la validación de entrada `TryParseCantidad` (sin separadores de grupo ni exponente) que
  falla cerrado ante texto malformado. El selfcheck con `--cultura es-ES` y `--cultura
  es-MX` demuestra que 1,5 se edita y se persiste exactamente tras reabrir; la corrida
  predeterminada (cultura del equipo) sigue el flujo habitual. Corresponde a `main` a
  partir de a8ab2a1; `SOPRO.Desktop.Poc` referencía esos proyectos tal cual.
- **Pegado deshabilitado:** el pegado de portapapeles se retiró de la PoC porque una
  integración fiable (multirrango con `BudgetClipboardPasteService` y asignación de columnas)
  excede el alcance del prototipo; el pegado ingenuo de una celda no era seguro.
- **Volumen y rendimiento de la grilla:** el fixture sintético tiene 11 filas; la medición
  con datos representativos queda pendiente (ADR, paso 4).
- **Fuera de alcance:** informes PDF/Excel (GDI), "Guardar como" con el proyecto abierto,
  paridad de formularios, actualizador, Gantt.
- La línea de Avalonia 11.3 está deprecada a favor de 12.x; se usó 11.3.23/11.3.13 (DataGrid)
  por ser la línea de parches que corrige la vulnerabilidad de `Tmds.DBus.Protocol`
  (CVE-2026-39959). Migrar a 12.x es una evaluación separada.
