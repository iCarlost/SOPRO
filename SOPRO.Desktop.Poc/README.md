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

# Ciclo completo sin interfaz (15 pasos con las verificaciones 3b/4b/4c; salida 0 = todo OK).
# --workspace evita escribir en %USERPROFILE%\Documents\SOPRO; sin él usa el workspace real.
# --cultura fuerza una cultura para validar la edición de cantidad (propone 1,5 y exige
# que se persista exactamente 1,5 tras reabrir).
dotnet run --project SOPRO.Desktop.Poc -c Release --no-build -- --selfcheck --workspace <carpeta-temporal> --limpiar-copia

# Sonda de bloqueo ENTRE PROCESOS (subproceso; lo invoca el selfcheck en el paso 3b)
SOPRO.Desktop.Poc.exe --probar-bloqueo <ruta-de-la-copia>   # 0 = rechazada (esperado), 1 = NO rechazada, 3 = error

# Sonda del diseño VIGENTE #282 (interprocesos reales): duplica desde copia temporal del
# fixture, abre sesión en el padre y verifica con subprocesos el rechazo con sesión activa
# y la readquisición tras cerrar. Validación canónica del candado en cada OS.
SOPRO.Desktop.Poc.exe --probar-candado-actual --workspace <carpeta-temporal>

# Sonda de interacción headless (incluye flechas/Tab/Enter/Esc y eventos C/V con
# portapapeles falso; no ejercita gestos de ratón ni integración con el sistema)
dotnet run --project SOPRO.Desktop.Poc -c Release --no-build -- --probar-interaccion --workspace <carpeta-temporal>

# Modelo lógico headless de selección (celda, rectángulo Shift, toggle Ctrl,
# TSV con huecos/orden visual y reconciliación de datos). No valida integración visual.
dotnet run --project SOPRO.Desktop.Poc -c Release --no-build -- --probar-seleccion-celdas

# Preservación de estado al editar con 1000 filas (headless): siembra 1000 conceptos con el
# comando canónico, posiciona en la fila 500 y verifica que confirmar/rechazar/cancelar
# preservan fila, columna y desplazamiento
dotnet run --project SOPRO.Desktop.Poc -c Release --no-build -- --probar-desplazamiento --workspace <carpeta-temporal>

# Prueba de volumen sintético (HEADLESS). Siembra una jerarquía sobre una copia
# temporal del fixture con los comandos ADR-0001, mide carga/edición/totales y
# verifica valores/precisión. No mide la GUI ni el desplazamiento visual.
dotnet run --project SOPRO.Desktop.Poc -c Release --no-build -- --probar-volumen --workspace <carpeta-temporal>

# Verificación de edición con interacción real del SO (UIA + teclado/ratón): lanza la GUI
# con workspace temporal, edita cantidad (doble clic + Enter), cancela (Esc), edita
# descripción y cierra con Alt+F4; verifica la base con --verificar-cantidad
powershell -ExecutionPolicy Bypass -File SOPRO.Desktop.Poc\UIA-ValidacionGrilla.ps1

# Lectura de solo verificación de una copia (cantidad y descripción por fila, cultura invariante)
SOPRO.Desktop.Poc.exe --verificar-cantidad <ruta-de-la-copia>

# Interfaz gráfica
dotnet run --project SOPRO.Desktop.Poc -c Release --no-build
```

La sonda headless valida que Derecha/Abajo cambian celda/fila y que Tab avanza a
la siguiente columna editable. Enter y Esc se envían por el pipeline de Avalonia,
pero la edición inline y su cancelación no se consideran verificadas por esta prueba.
El movimiento de Tab es local a las columnas editables visibles; al llegar al extremo
se conserva el comportamiento de foco predeterminado del control.

La grilla consume las definiciones de `BudgetLoadService`, usando el ID de la columna
como identidad estable (y `NombreInterno` para acceder a los valores); conserva orden,
encabezados, anchos y visibilidad recibidos. Al terminar un reordenamiento visual,
la PoC persiste la permutación completa mediante `UpdateOrderIfUnchanged`: recoloca
las columnas visibles en sus slots previos y deja las ocultas en sus posiciones,
sin actualizar sus demás propiedades. Si la configuración cambió concurrentemente,
no se sobrescribe: se recarga la confirmada y se informa el conflicto/resultado incierto.
No se guarda el fallback temporal ni columnas sin identidad de origen.

Si el proyecto no tiene ninguna columna visible,
`BudgetLoadService` devuelve sus columnas base temporales y la PoC muestra ese
fallback sin cambiar la configuración ni escribir en la base. Solo se pueden editar
las rutas ya implementadas (Clave, Descripción, Unidad y Cantidad); las demás
columnas configuradas como de solo lectura bloquean también los pegados que las
cruzarían. El soporte de datos de columnas personalizadas es limitado: `BudgetLoadService`
solo mapea las columnas actualmente implementadas; que una definición personalizada
aparezca no implica que sus valores estén cargados o sean persistibles desde esta PoC.
Ctrl+C conserva la selección discontinua como TSV con huecos en su orden visual
(incluyendo identidades distintas aunque sus encabezados se repitan). Esos huecos
se serializan como celdas vacías: un Ctrl+V rectangular posterior puede pegar esos
vacíos en las celdas correspondientes. La PoC no puede distinguir con fiabilidad
un TSV propio de otro texto del portapapeles y no bloquea ese pegado; revisa el
bloque antes de pegar para evitar vaciar valores accidentalmente.

**Consultar APU…** abre un catálogo de solo lectura de las matrices APU del proyecto
de la sesión abierta. Muestra sus componentes ordenados, el costo directo persistido
de la matriz y los importes guardados de cada componente; no recalcula ni escribe.
La carga usa `AsNoTracking`, filtra por `ProyectoId` y tipo APU, y sigue la selección
de referencias por tipo indicada por `MatrixCatalogSourceMapper`. Si una referencia
no está disponible, se identifica en pantalla en vez de inventar valores. Esta vista
no sustituye ni invoca el flujo separado **Elegir matriz APU…**.

## Alta limitada de un concepto

La acción **Agregar concepto al final** usa una sola vez `BudgetTypeChangeCommand` /
`ExecuteTypeChangeCommand`, el mismo comando de alta de fila nueva usado por WinForms.
La fila se crea al final (`Orden = max + 1`) con tipo `Concepto` y descripción/unidad
vacías. No crea ni asigna una matriz; esos datos deberán completarse después. Si el
resultado no se confirma, la PoC recarga y advierte que se verifique el resultado antes
de volver a actuar. No hay reintento automático ni garantía contra duplicados si el
resultado del primer intento fue incierto.

Prueba de persistencia headless sobre copia temporal del fixture (sin GUI ni entrada del
sistema):

```powershell
dotnet run --project SOPRO.Desktop.Poc -c Release --no-build -- --probar-alta-concepto
```

Comprueba una sola inserción, `Orden = max + 1`, reapertura, totales visuales y hash
intacto del fixture. No prueba selección/scroll visual de la grilla ni los campos que
el usuario complete después.

En la fila de concepto también se puede editar **Clave** para asignar una matriz APU
existente. La PoC vuelve a resolver la clave contra una lectura nueva mediante
`BudgetConceptAssignmentService.ResolveByKey` y persiste solo con
`ExecuteMatrixAssignmentCommand`. Acepta únicamente una APU inequívoca sin conflicto;
rechaza claves desconocidas, no-APU, duplicadas en el presupuesto o ambiguas en el
catálogo, sin reemplazar conceptos ni crear matrices. Una fila con cantidad cero recibe
cantidad inicial 1; si ya tenía cantidad positiva, se conserva. Descripción, unidad e
importes se obtienen de la APU y el servicio recalcula los agrupadores. No hay reintento
automático; tras resultado no confirmado se recarga y se debe inspeccionar antes de
volver a actuar.

Una clave sin coincidencia en el catálogo se guarda sola mediante un `BudgetPasteCommand`
de una fila (`KeyTarget.None`): conserva matriz, descripción, unidad, cantidad y costos,
también si el concepto no tenía matriz. No se crea una matriz. Si la clave resuelve a
otra APU, se pide confirmación antes de cambiar la asignación; una clave ya asociada a la
misma APU pide confirmación para cambiar solo el texto de clave. Reemplazar por un
concepto duplicado conserva su confirmación explícita y copia sus datos solo si su
matriz coincide con la única APU de la clave. No se guarda un lote de presupuesto
completo.

El botón **Elegir matriz APU…** ofrece un selector de solo lectura para el concepto
seleccionado, con filtro por clave/descripción. Solo lista claves sin colisiones en el
catálogo ni asignaciones duplicadas/conflictivas en el presupuesto. La selección vuelve
a pasar por `AssignApuByKey`; el listado no es una ruta de escritura ni una garantía
contra cambios concurrentes, que el comando vuelve a validar.

Si se teclea una clave ya asignada a otro concepto, la PoC muestra una confirmación
explícita con el origen y el destino. Aceptar usa el mismo comando atómico de asignación
con instantáneas esperadas de ambos conceptos y del proyecto; cancelar no escribe.
Solo se ofrece reemplazo si el origen tiene una APU válida y cantidad positiva. Claves
desconocidas, matrices no APU y orígenes no compatibles se rechazan; no se guarda una
clave desconocida como edición simple.

La sonda lógica prueba identidades, rectángulos, alternancia, TSV y reconciliación. La sonda
`--probar-interaccion` también envía eventos de puntero al pipeline headless de Avalonia contra
celdas realizadas de la ventana de la PoC y comprueba clase visual marcada para clic, rango Shift
2×2, Ctrl discontinuo y el texto copiado por Ctrl+C. El adaptador resuelve columna por posición
horizontal contra los encabezados visibles, conserva solo IDs lógicos, y vuelve a aplicar clases
a las celdas realizadas al cambiar selección, al cambiar celda actual o al desplazarse.
El arrastre captura el puntero mientras se mantiene pulsado; al salir por arriba/abajo del
viewport el `DispatcherTimer` usa `DataGrid.ScrollIntoView` con identidad de fila y recalcula
el destino sobre las filas realmente visibles. Las zonas se validan antes de mostrar el
indicador; se rechazan destinos no-op, ciclos, cambios de padres fuera del bloque, destinos
interiores incompatibles y niveles de agrupador fuera del catálogo. El arrastre conserva el
plan exacto que mostró el indicador; si la vista/dataset cambia, se invalida en vez de
replanear al soltar. El hit-test se limita al viewport horizontal/vertical; una liberación
tras autoscroll usa solo la posición proyectada que sigue visible. Soltar, perder captura o
dejar de detectar el botón detiene el temporizador y libera la captura; un clic Ctrl alterna celdas sin iniciar un arrastre que
borre la selección discontinua. La actualización de celda actual no reemplaza la selección
mientras un editor de texto tiene foco.
También valida el reordenamiento de `DisplayIndex` al copiar/pegar TSV y un bloque
Descripción–Unidad–Cantidad con separadores de miles de `es-MX` y `es-ES`, verificando escritura
persistida, totales recalculados y rechazo atómico de lotes inválidos mediante el portapapeles
simulado. No usa ventana visible ni entrada del sistema operativo.

**Límites no demostrados:** el headless no es una ventana del sistema y no valida el aspecto final
del renderizador ni la cadencia automática del `DispatcherTimer`: Avalonia.Headless no avanzó
expiraciones temporizadas (0 ticks automáticos incluso tras `ForceRenderTimerTick(4)`). El probe
genera los eventos reales de puntero del framework, activa el timer, bombea varias veces el
callback de autoscroll y verifica desplazamiento, reciclaje/destino, zonas y cancelaciones; no
demuestra que el reloj temporizado de producción despache esos ticks en tiempo real. Tampoco se
demuestra coordinación de doble clic/F2/tecleo con una selección extendida.
DataGrid aún conserva su selección de filas subyacente; la selección de celdas es una capa visual
separada. El pegado no se amplió: Ctrl+V sigue aceptando únicamente la ruta existente de una
columna compatible y rechaza bloques TSV incompatibles de forma atómica. No se debe afirmar
paridad completa con WinForms hasta esas verificaciones pendientes.

## Prueba de volumen sintético (headless)

`--probar-volumen` construye una copia temporal del fixture (o de `--origen`),
siembra una jerarquía sintética de **capítulos → subcapítulos → nivel 1 →
conceptos** con los comandos canónicos ADR-0001 (`ExecuteImportCommand` y el
pegado atómico con `ExecutePasteCommand`) y mide, en proceso:

- carga de filas por `BudgetLoadService` (con los totales visuales de la PoC),
- cálculo aislado de totales anidados por `BudgetHierarchyService`,
- edición de cantidad por `ExecuteQuantityEditCommand` y una edición de texto.

La siembra (importación + pegado de matrices) ocurre **antes** de medir y no
forma parte de los tiempos reportados.

Después verifica, con el motor canónico y la precisión del proyecto:

- que cada hoja visible es editable y que su cantidad/importe visible coincide
  con la cantidad redondeada y el importe recalculado;
- que cada agrupador sintético (y los del fixture) muestra exactamente la suma
  de las hojas visibles de su bloque, en varios niveles;
- que los valores persistidos (P.U., importe, CD total y totales de
  agrupadores) se corresponden con el motor tras editar y reabrir;
- que el importe visible de una hoja editada mueve exactamente por su delta a
  todos sus agrupadores ancestros;
- que el fixture original conserva su hash SHA-256 y no gana sidecars.

```powershell
dotnet run --project SOPRO.Desktop.Poc -c Release --no-build -- `
  --probar-volumen --workspace "$env:TEMP\sopro-volumen" --conceptos 25
```

Opciones: `--origen`, `--workspace`, `--conservar-workspace`, `--cultura`,
`--capitulos` (5 por omisión), `--subcapitulos` (4), `--niveles1` (2),
`--conceptos` (25), `--iteraciones` (3) y `--ediciones` (5). El tamaño por
omisión es 1.000 conceptos hoja + 65 agrupadores, deliberadamente configurable:
**no se afirma que sea representativo** de un proyecto real.

**Advertencia de alcance:** es una medición **HEADLESS**. No crea ventana
Avalonia, no renderiza la grilla y no mide desplazamiento, virtualización,
pintado ni interacción. Los tiempos son observaciones de los servicios de datos
y cálculo en proceso; **no son un benchmark de la GUI**. No se aplican umbrales
de rendimiento ni se declara una conclusión sin un baseline medido en la misma
máquina y condiciones; la salida imprime el entorno para que una corrida futura
pueda compararse.

Códigos de salida: `0` = verificaciones de valores/precisión correctas; `1` =
alguna verificación falló o la corrida abortó; `2` = no se pudo sembrar de forma
segura (por ejemplo, el proyecto no tiene matrices APU) o los parámetros son
inválidos. La siembra nunca escribe junto al fixture rastreado: primero copia el
origen al workspace temporal y solo esa copia se duplica y modifica. Con
`--workspace` se crea una subcarpeta única y no se borra nada del usuario; sin
él, el workspace temporal propio se elimina al terminar salvo
`--conservar-workspace`.

## Sondas diagnósticas de bloqueo y duplicación

Dos sondas independientes (no forman parte del selfcheck y no cambian su veredicto)
investigan el riesgo del candado en Unix. **No modifican el núcleo y no deben leerse como
una corrección**: cada una reporta lo observado en el sistema operativo donde se ejecuta.

- `--probar-carrera-candado`: reproduce de forma determinista el interleaving
  **liberar → borrar** del `WorkspaceLock` con actores en procesos separados.
  - Escena 1 (determinista): el titular usa el mismo `FileStream`
    (`OpenOrCreate`/`ReadWrite`/`FileShare.None`) que `WorkspaceLock.Acquire` y ejecuta
    por separado las dos operaciones de `Dispose` —cerrar el handle y borrar el `.lock`—
    con un handshake entre ambas. El retador y el intruso usan `WorkspaceLock.Acquire`
    real.
  - Escena 2 (control): `Dispose` literal completo. No hay punto observable entre sus
    dos operaciones, así que no puede fijar la carrera; solo verifica el bloqueo básico
    y el traspaso normal.
- `--probar-duplicacion-abierta`: intenta duplicar con la fuente abierta en **otro
  proceso** y, en sentido inverso, con la **sesión en este proceso** y el duplicador en
  otro. En ambos casos mantiene una conexión SQLite realmente abierta y una transacción
  de escritura sin confirmar. El fixture se copia **solo** a un workspace temporal y se
  hashea el original antes/después.

```powershell
# Windows (desde la raíz del repo; compilar antes con el comando de arriba)
SOPRO.Desktop.Poc\bin\Release\net10.0\SOPRO.Desktop.Poc.exe `
  --probar-carrera-candado --workspace "$env:TEMP\sopro-poc-carrera"
SOPRO.Desktop.Poc\bin\Release\net10.0\SOPRO.Desktop.Poc.exe `
  --probar-duplicacion-abierta --workspace "$env:TEMP\sopro-poc-duplicacion"

# Variante con `dotnet run` (equivale a lo anterior)
dotnet run --project SOPRO.Desktop.Poc -c Release --no-build -- `
  --probar-carrera-candado --workspace "$env:TEMP\sopro-poc-carrera"
```

```bash
# Linux/macOS (desde la raíz del repo). El SDK debe satisfacer global.json (10.0.400).
dotnet restore SOPRO.Desktop.Poc/SOPRO.Desktop.Poc.csproj
dotnet build SOPRO.Desktop.Poc/SOPRO.Desktop.Poc.csproj -c Release --no-restore

dotnet run --project SOPRO.Desktop.Poc -c Release --no-build -- \
  --probar-carrera-candado --workspace /tmp/sopro-poc-carrera
echo "salida carrera: $?"

dotnet run --project SOPRO.Desktop.Poc -c Release --no-build -- \
  --probar-duplicacion-abierta --workspace /tmp/sopro-poc-duplicacion
echo "salida duplicación: $?"
```

Si la detección automática del fixture falla (por ejemplo, al ejecutar fuera del árbol del
repo), agregar `--origen /ruta/a/SOPRO.Tests/TestData/proyecto-sintetico-vial-demo.db`.
Sin `--workspace` la sonda crea una carpeta propia bajo el temporal del sistema y la
elimina al terminar; con `--workspace` crea una subcarpeta única y **no borra nada del
usuario**. Nunca usa `%USERPROFILE%\Documents\SOPRO` ni escribe junto al fixture
versionado. `--conservar-workspace` conserva la carpeta temporal propia para inspección.

Códigos de salida:

| Sonda | 0 | 2 | 3 |
| --- | --- | --- | --- |
| `--probar-carrera-candado` | sin carrera observada en ese SO/interleaving | carrera reproducida (o bloqueo básico no rechazado) | instrumentación incompleta |
| `--probar-duplicacion-abierta` | duplicación rechazada en ambas escenas | instantánea exclusiva no impuesta (publicó o avanzó a otra validación) | instrumentación incompleta |

Resultado observado en **Windows 10.0.26300 (x64), .NET 10.0.15** (corrida del 2026-12-05):

- Carrera: escena 1 → el borrado del titular falló con `IOException`, el `.lock` siguió
  existiendo y el intruso fue rechazado; escena 2 → bloqueo básico rechazado y traspaso
  normal. **Salida 0 (sin carrera observada)**.
- Duplicación: ambas escenas rechazadas con `InvalidOperationException`
  ("No se pudo bloquear exclusivamente un archivo del proyecto de origen…").
  **Salida 0**.
- Fixture original: hash SHA-256 igual antes/después y sin sidecars nuevos.

Estos resultados son de Windows y **no se extrapolan**: en Linux/macOS el mismo binario
debe ejecutarse y reportar su propio código de salida. El diseño del `WorkspaceLock` no
se tocó. La hipótesis del riesgo en Unix se apoya en comportamiento documentado del
runtime, no en una corrida local: `FileShare.None` se emula con `flock` advisory
(solo coordina con otros procesos .NET) y `File.Delete`/`File.Move` no respetan ese
`flock` (dotnet/runtime#52700); SQLite usa su propio mecanismo de locking. Por eso la
sonda espera, en Unix, que el borrado del `.lock` se complete y que un tercer proceso
adquiera un segundo candado, y que la duplicación en caliente no sea rechazada. Eso es
un hallazgo a confirmar por corrida; no una corrección.

## Qué verifica el selfcheck

1. Hash SHA-256 del original antes/después del ciclo (intacto, sin sidecars).
2. Copia segura con `ProjectDuplicationService` (bloqueo exclusivo del origen, migración solo
   en el borrador, publicación sin sobrescribir). Si la apertura posterior falla, la copia
   recién publicada se elimina para no dejar huérfanos en el workspace.
3. Apertura con `ProjectLifecycleService` (candado + migración de esquema).
3. Segunda apertura en el **mismo proceso** rechazada (válida como prueba de dos ventanas en
   Windows; NO es prueba entre procesos).
3b. Sonda de bloqueo **entre procesos** real mediante subproceso (`--probar-bloqueo`).
    Exigida en TODOS los sistemas: si falla, el selfcheck reporta FAIL en ese sistema
    (un pase en Windows no declara resuelto el riesgo en Linux/macOS).
4. Carga de grilla con `BudgetLoadService`; la visualización usa `ValuesByInternalName`
   (valores canónicos), no campos persistidos formateados por la PoC.
4b. Parseo de cantidad sin ambigüedad de cultura en la entrada de la PoC, verificado con
    8 casos fijos en es-ES, es-MX y en-US (decimal simple aceptado en su cultura; texto de
    otra cultura y con separadores de grupo rechazados) — repetible en cualquier equipo.
4c. Validación de descripción en la PoC: vacía o de solo espacios se rechaza (fallo
    cerrado) y no se guarda nada.
5. Edición de cantidad con `ExecuteQuantityEditCommand` (ADR-0001). Con `--cultura` el valor
   propuesto es 1,5 y el paso 9 exige que se persista **exactamente 1,5** tras reabrir
   (verificado bajo es-ES y es-MX; el núcleo corrigió el vaivén de cultura en a8ab2a1/#281).
6. Edición de descripción con los comandos ADR-0001 (contexto nuevo por operación, con
   transacción y bases esperadas; la descripción no transporta números).
7. Recarga en caliente de la grilla (solo lectura).
8–9. Cierre de sesión (candado liberado) y reapertura con persistencia verificada.
10–12. Hash del original igual; cierre final sin residuo; copia eliminada si se pidió.

## Robustez de la edición en la grilla (mejoras acotadas)

- La edición usa **columnas de plantilla** (CellEditingTemplate con TextBox): el editor se
  materializa siempre al abrir la celda y el binding solo entrega el valor inicial; no hay
  escritura del control hacia los objetos de fila (sin setter) y la única vía de escritura
  es la confirmación de la celda hacia los comandos ADR-0001. Las columnas de texto
  (`DataGridTextColumn`) no garantizan edición con propiedades get-only: fue la causa del
  reporte "no se puede editar nada de la grilla".
- **Gestos alineados con la versión estable**: doble clic y F2 editan; un clic sencillo
  **solo selecciona** (el DataGrid entra en edición al hacer clic sobre la celda ya
  actual; se cancela en `BeginningEdit` cuando `ClickCount==1`); **teclear sobre la celda
  actual inicia la edición conservando el carácter** (`KeySymbol` + `BeginEdit(e)`,
  comportamiento que Avalonia 11.3 no trae). La automatización `UIA-ValidacionGrilla.ps1`
  es **solo de teclado** (prohibido mover/click del mouse); los gestos de clic quedan
   pendientes de verificación manual, mientras que F2, teclear, Esc y las flechas sí están
   verificados de forma automatizada.
- **Arrastre explícito de filas desde la columna Fila**: el indicador marca antes/después
  usando los límites reales de cada `DataGridRow` realizada (no la altura nominal).
  En agrupadores, las zonas son antes, dentro (primer hijo, solo si el nivel del destino
  es menor) y después del bloque jerárquico completo. La liberación usa solo el destino
  válido cuya línea sigue visible; una transición a zona inválida/oculta borra ese destino
  y no escribe. Se conservan el tipo y los padres internos del bloque; no se reparentan
  filas fuera del bloque efectivo. Se cancela con Esc o al perder captura y se bloquea el
  inicio si el orden requiere reconciliación. El autoscroll de filas solo se activa cuando
  el puntero rebasa por arriba/abajo el viewport realizado; dentro del viewport no se
  desplaza automáticamente, para que las zonas de drop sigan correspondiendo a la fila
  apuntada. Para alcanzar el final, mantén el arrastre fuera del borde inferior hasta
  desplazar la última fila a la vista.
- **Unidad editable con el mismo criterio que la cantidad**: solo filas concepto con
  matriz; en agrupadores se rechaza con mensaje y sin escritura (mismo comando canónico
  `BudgetTextEditField.Unidad`).
- **Totales de agrupadores con paridad visual de la versión estable**: BudgetLoadService
  presenta el CostoDirectoTotal persistido, mientras WinForms recalcula las sumas visibles
  al cargar (`RecalcularTodosLosTotales` con `sincronizarEntidades: false`) usando
  `BudgetHierarchyService.CalculateAggregatorTotals` sobre los importes visibles de los
  conceptos hoja. La PoC replica ese cálculo al abrir y tras cada edición: usa el servicio
  canónico, maneja jerarquía anidada (solo hojas suman, sin doble conteo) y precisión de
  pantalla; **un importe hoja ausente o no interpretable falla explícitamente con la fila
  identificada** (`ImporteVisibleDeConcepto`): nunca se sustituye por cero en silencio; la
  interpretación se cubre con pruebas en es-ES y es-MX (paso 4e del selfcheck). Es **solo
  visual** (no toca entidades ni la base; la persistencia de totales sigue siendo la del
  comando canónico). Verificación repetible: pasos 4d/4e/7b del selfcheck (5 agrupadores
  en 2 niveles en el fixture, igualdad exacta al abrir y tras editar) y en la GUI
  (UIA-ValidacionGrilla.ps1): tras editar una hoja, el Importe visible de OBRA cambia y
  equivale exactamente a la suma de los conceptos visibles.
- **Cantidad se edita con los separadores que muestra la grilla** (y que el usuario teclea
  en su cultura): el parseo de cantidad usa la cultura de la vista con separadores de
  grupo (`TryParseCantidad`, semántica leniente de .NET **igual que la versión estable**);
  el decimal viaja al comando sin serialización (fix #281), así que lo confirmado es lo
  persistido. Verificado headless: confirmar el texto visible "34,581.3000" persiste
  34581.3, y teclear "35,000.5000" persiste 35000.5 (paso 4b del selfcheck: 10 casos en
  es-ES/es-MX/en-US). Un grupo mal ubicado o un decimal
  de otra cultura se RECHAZAN ("1,5" en es-MX y "1.5" en es-ES ya no se interpretan
  15): validado en el paso 4b del selfcheck (13 casos, negativos y grupos grandes
  incluidos).
- **Al editar en una grilla con muchas filas la posición se conserva**: el refresco tras
  confirmar/rechazar (y la ruta de cancelación) usa **actualización selectiva a nivel VM**
  (`RefrescarFilasPreservandoEstado`): recarga canónica completa (BudgetLoadService +
  totales de agrupadores) y fusión por `ConceptId` con INPC sobre las filas existentes,
  sin reconstruir el `ItemsSource`; así la selección, la columna actual y el
  desplazamiento vertical/horizontal se preservan por construcción. Se prefirió esta vía
  a restaurar offsets tras una recarga porque `DataGridRowsPresenter` no expone
  `ILogicalScrollable` accesible en Avalonia 11.3 (el mecanismo de desplazamiento del
  control no es público). Verificado headless con 1000 filas sembradas vía
  `ExecuteTypeChangeCommand` (`--probar-desplazamiento`); **la apariencia visual del
  desplazamiento en pantalla no está demostrada** (solo el estado del control).
- El texto editado se captura **dentro del evento** `CellEditEnding` y el refresco de la
  grilla se agenda con prioridad `Background`: leerlo más tarde devuelve `null` (Avalonia
  retira/recicla el TextBox) y reconstruir el `ItemsSource` durante el pipeline de commit
  del control dejaba un editor huérfano que bloqueaba F2/teclear. Ambos defectos se
  observaron con la automatización y se corrigieron.
- Se corrigió el binding roto de la columna Importe (`ImporteTotal` no existía; el valor
  canónico es `Importe`).
- El enrutado de la celda editada se hace por **encabezado** ("Cantidad", "Descripción") y
  no por índice; `CanUserReorderColumns="False"` evita que el usuario invalide el mapa.
- La grilla queda deshabilitada mientras no hay sesión abierta (nada que guardar) y
  durante la preparación de una copia.
- La descripción vacía o de solo espacios se rechaza con mensaje y sin escritura.
- El cierre de la ventana cierra la sesión (contexto + candado) y una copia huérfana
  producto de una apertura fallida se elimina automáticamente.

## Limitaciones documentadas (no afirmar como probadas)

- **Solo se ejecutó en Windows.** Ninguna compatibilidad Linux/macOS está demostrada hasta
  correr los mismos escenarios en los tres sistemas.
- **Adaptación al diseño de candado de #282 (cambio de núcleo presente en el worktree y
  validado contra él):** el diseño vigente deja el archivo `.lock` persistente tras
  liberar (el candado es el handle) y la duplicación toma el candado del origen antes del
  snapshot. Consecuencias en esta PoC: las verificaciones 8 y 11 del selfcheck y el cierre
  de la GUI validan la **READQUISICIÓN** del candado tras cerrar (nunca la ausencia del
  archivo); el fixture rastreado (y cualquier origen) se **copia al workspace temporal
  antes de duplicar** para no crear sidecars (`.lock`/wal/shm/journal) junto al archivo
  versionado (el selfcheck paso 10 y el script UIA lo comprueban). La carrera
  liberar→borrar que describían las sondas históricas queda **sustituida por el diseño**
  (ya no se borra el `.lock` al liberar); las limitaciones reales vigentes son: la
  coordinación solo cubre procesos cooperativos de esta versión sobre archivos locales
  (no protege frente a procesos no cooperativos, redes ni versiones anteriores), y la
  verificación entre procesos en Linux/macOS sigue pendiente de corrida en cada sistema.
- **Sondas de investigación previas (`--probar-carrera-candado`, `--probar-duplicacion-abierta`):**
  fueron escritas para el diseño anterior (carrera release→delete y duplicación con origen
  abierto); **no corresponden al diseño nuevo de #282** y no deben usarse como validación
  del comportamiento actual. Se conservan sin borrar nada ajeno; sus resultados son
  históricos/diagnóstico. La simulación de carrera tampoco borra archivos candado ajenos
  (opera solo en su workspace temporal).
- **Riesgo de candado en Unix, sin validar:** la sonda de bloqueo entre procesos (3b) es
  una exigencia en todos los sistemas — si un subproceso abre la copia con la sesión
  activa, el selfcheck falla en ese sistema en lugar de reportar OK. Su resultado todavía
  no se ha ejecutado en Linux/macOS, así que el comportamiento del candado allí es
  desconocido, no "probado" ni "descartado". Limitación adicional conocida del diseño de
  `WorkspaceLock`: el candado es el handle y el archivo `.lock` se borra después de
  liberarlo, lo que deja una ventana de carrera entre instancias cooperativas sobre
  archivos locales. La sonda `--probar-carrera-candado` reproduce esa ventana de forma
  determinista por sistema operativo (en Windows no se reprodujo; Linux/macOS queda
  pendiente de corrida) y `--probar-duplicacion-abierta` verifica si la instantánea
  exclusiva de la duplicación se impone con la fuente abierta. Ninguna de las dos corrige
  el núcleo; aplica al workspace local y no hay validación de escenarios de red ni de
  varias máquinas.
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
- **Portapapeles acotado:** `Ctrl+C` en la grilla copia el valor visible de la celda activa;
  al editar, `Ctrl+C` y `Ctrl+V` siguen siendo del editor nativo. La API del DataGrid Avalonia
  11.3.13 expone selección Single/Extended de filas, no selección independiente de celdas,
  por lo que la PoC no ofrece multiselección de celdas ni pretende equipararla a WinForms.
  `Ctrl+V` en la grilla admite únicamente bloques multirrenglón de
  una columna de Descripción, Unidad o Cantidad, sobre filas ya persistidas. Se valida el lote completo
  con `BuildPlan`/`BuildOperations` y se escribe con un único `BudgetPasteCommand` atómico;
  no se aceptan tabs, filas destino incompatibles ni celdas omitidas. Si la normalización
  existente cambiaría el texto (espacios en bordes), se rechaza el bloque entero. Cantidad usa
  `TryParseCantidad` con la cultura de la vista; se rechazan vacíos, valores malformados, tabs,
  filas agrupadoras/sin matriz y cualquier lote con una fila no válida. El decimal confirmado
  no se toma del normalizador de `BuildOperations`: se envía directamente al comando atómico.
  Descripción puede vaciarse; Unidad vacía se rechaza. Clave y pegado de varias columnas siguen
  fuera de alcance. `Ctrl+V` dentro del editor nativo se deja a Avalonia.
- **Interacción de grilla: verificada en Windows con automatización real del SO, solo
  teclado** (script
  `UIA-ValidacionGrilla.ps1`, UIA y teclado reales sobre la GUI lanzada con
  `--workspace` temporal, con comprobación del hash del original antes/después). Gestos y
  resultados observados: clic sencillo no edita; doble clic abre el editor con el valor
  canónico y Enter persiste (cantidad 2.0 → 25.0); F2 sobre la celda actual edita y
  persiste (25.0 → 26.0); teclear "8" inicia la edición conservando el carácter y persiste
  (8.0); Esc cancela sin escribir; unidad y descripción de la fila concepto se editan y
  persisten (M3, POC-UI); en el agrupador (tipo Capitulo) la edición de cantidad y de
  unidad se rechaza con mensaje y sin escritura; Alt+F4 cierra la app y el candado queda
  liberado. **No verificado:** Tab como confirmación, multiselección, rendimiento, ni
  ninguna corrida en Linux/macOS. La sonda `--probar-interaccion` (headless) cubre
  ventana/sesión/carga/navegación, C/V con fake clipboard y el enrutamiento de C/V en un
  editor creado programáticamente; no verifica los gestos de ratón ni el portapapeles del SO.
- **Cálculo intacto:** la edición de cantidad usa los mismos servicios del núcleo que la
  versión estable (recalcula P.U./Importe y agrupadores); la PoC no agrega ni altera
  aritmética. La comparación pantalla a pantalla con WinForms sobre la misma copia sigue
  siendo un escenario manual pendiente.
- **Volumen y rendimiento de la grilla:** el fixture sintético tiene 11 filas.
  `--probar-volumen` mide carga, edición y totales anidados **headless** con un
  tamaño configurable (por omisión 1.000 hojas), pero no mide renderizado,
  desplazamiento ni interacción visual; la medición con datos representativos de
  la GUI y su comparación con WinForms siguen pendientes (ADR, paso 4).
- **Fuera de alcance:** informes PDF/Excel (GDI), "Guardar como" con el proyecto abierto,
  paridad de formularios, actualizador, Gantt.
- La línea de Avalonia 11.3 está deprecada a favor de 12.x; se usó 11.3.23/11.3.13 (DataGrid)
  por ser la línea de parches que corrige la vulnerabilidad de `Tmds.DBus.Protocol`
  (CVE-2026-39959). Migrar a 12.x es una evaluación separada.
