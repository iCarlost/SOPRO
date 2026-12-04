# Changelog

Todos los cambios notables en SOPRO se documentan en este archivo.

El formato se basa en [Keep a Changelog](https://keepachangelog.com/es/1.1.0/).

## [No publicado]

## [1.25.0] - 2026-12-04

### Cambiado
- Se extiende la tematización visual a las tablas de matrices, al autocompletado con vista previa APU y a los diálogos de trabajo que quedaban pendientes, aplicando los tokens de las tres paletas.
- Se conservan sin cambios el cálculo, la edición y selección de datos, el copiado, los formatos de usuario, la navegación y los contratos modales.
- Algunas superficies secundarias continúan con estilo pendiente de revisión; la tematización integral sigue abierta fuera de esta entrega.

## [1.24.0] - 2026-12-03

### Cambiado
- Se extiende la tematización visual con tres paletas seleccionables (Azul claro, Grafito y Verde claro) por los módulos de presupuesto, catálogos, programación, reportes, importación y diálogos de trabajo.
- Se unifican superficies, jerarquía tipográfica, contraste y estados interactivos en controles compartidos y ventanas de búsqueda, selección, cálculo y edición.
- Grafito adopta una paleta clara neutra, manteniendo diferenciadas las tres opciones visuales.

## [1.23.2] - 2026-11-27

### Corregido
- Los botones del ribbon ya no conservan líneas borrosas al abrir o cambiar módulos; el fondo se pinta por completo antes de aplicar el suavizado, sin introducir parpadeo.
- La activación de módulos sincroniza el contexto del ribbon una sola vez después del layout y el foco, y no repite el repintado al pulsar nuevamente el módulo activo.

## [1.23.1] - 2026-11-26

### Corregido
- Se repinta la banda del ribbon al cambiar de módulo y al terminar el recálculo para evitar trazos residuales en los botones.

## [1.21.0] - 2026-11-23

### Cambiado
- La aplicación y sus componentes se compilan sobre .NET 10; el acceso a datos utiliza EF Core 10, sin cambios en el esquema de base de datos.
- El arranque activa la compatibilidad de fechas anterior de Microsoft.Data.Sqlite (`Pre10TimeZoneHandling`) para preservar el comportamiento existente al leer fechas.
- El paquete NuGet `SOPRO.Calculation` se mantiene dirigido a net8.0 para conservar la compatibilidad de consumo existente.

## [1.20.1] - 2026-11-20

### Cambiado
- Formularios de registros locales y aviso de privacidad del diagnóstico reestilizados con el tema visual de la aplicación.

### Corregido
- El registro de diagnóstico local conserva eventos en una cola acotada durante la contención del bloqueo de escritura y los vuelca en orden al liberarse, en lugar de descartarlos inmediatamente.

## [1.20.0] - 2026-11-18

### Agregado
- Diagnóstico local persistente para fallos de la aplicación, con rotación y retención acotadas, sin envío automático por red.
- Hooks globales para fallos de UI, excepciones no controladas y tareas no observadas, con diálogo fatal cuando no es seguro continuar.
- Controles de privacidad y soporte para revisar, exportar y borrar los registros locales; aviso informativo en la primera ejecución.

### Cambiado
- Las rutas críticas de apertura y migración de proyectos, updater, recálculo, FSR y matrices registran eventos estructurados para soporte.
- Las cargas de Materiales, Mano de Obra, Maquinaria y Matrices se serializan por formulario, descartan resultados obsoletos y no publican sobre ventanas cerradas.

### Corregido
- Excepciones y tareas no observadas en operaciones asíncronas de Programa de Obra, catálogos y eliminación de matrices.
- Reentrada entre Calcular y Guardar en el editor de maquinaria, y apertura de la calculadora después de cerrar el formulario.

## [1.17.0] - 2026-11-09

### Agregado
- Migración M015 (esquema `2026.04.5`): columnas `MaterialCombustibleId`, `MaterialAceiteId` y `ManoDeObraOperadorId` en `Maquinaria` para vincular insumos locales del costo horario.
- Selectores de combustible, lubricante y operador en el cálculo de costo horario, con cambio o desvinculación sin perder el último valor efectivo.

### Cambiado
- Los cambios de precio de materiales y salario/FSR de mano de obra actualizan de forma atómica la maquinaria vinculada, sus matrices y el presupuesto.
- Eliminación, depuración, consolidación y «Dónde se usa» reconocen los vínculos de costo horario e identifican la maquinaria y el rol afectados.
- Las importaciones de maquinaria conservan sus valores efectivos, pero descartan IDs de vínculos locales; explosión y programación mantienen los consumos internos fuera del desglose para evitar doble conteo.

### Corregido
- Los grids de maquinaria y matrices reflejan inmediatamente los costos propagados al guardar el cálculo horario, sin requerir cambiar de pestaña ni recalcular la matriz.

## [1.10.0] - 2026-10-21

### Agregado
- Botón «Apoyar» en el selector de proyectos que abre la página Ko-fi del proyecto en el navegador.
- Formato de celdas estilo Excel en todos los reportes: desde el ribbon se puede formatear una columna completa (clic en el encabezado) o una seleccion de celdas (rango contiguo con Shift, celdas o rangos discontinuos con Ctrl), con indicador de destino ("selección de N celda(s)"), aviso de estado mixto y deshacer/rehacer (Ctrl+Z / Ctrl+Y) donde un rango aplicado es UNA sola accion. Disponible en Presupuesto, Indirectos, APU/Matrices, Explosion de Insumos, Programas de Obra/Insumos, Financiamiento y los catalogos de Materiales, Mano de Obra, Herramientas y Maquinaria.
- Formato por celda y por rol de fila persistido en el proyecto, con precedencia override de celda > estilo de rol > estilo de columna > fila alterna > estilo de tabla, aplicado de forma identica en pantalla, PDF y Excel via snapshot neutral de reporte (los generadores no leen el grid).
- Migracion M014 (esquema `2026.04.4`): tablas `FormatosCeldaReporte` (override por celda) y `ConfiguracionesEstiloFilaReporte` (estilo por rol), con indices unicos, `ClaveVista` "" como vista por defecto y borrado en cascada con el proyecto.
- Guia de la feature en [docs/formato-celdas-reportes.md](docs/formato-celdas-reportes.md) y documentacion de M014 en [SCHEMA_MANTENIMIENTO.md](SCHEMA_MANTENIMIENTO.md).
- Politica de soporte (best-effort, ultima version estable).
- Canal de reporte de vulnerabilidades via Private Vulnerability Reporting.
- Codigo de Conducta para contribuyentes.
- Documentacion de gobernanza del proyecto.
- Templates de Issues y Pull Requests.
- CODEOWNERS para revision automatica.
- CHANGELOG.md.

### Cambiado
- README actualizado con documentacion publica del proyecto.
- CONTRIBUTING.md actualizado con modelo Issues-first.
- LICENSE actualizado con copyright CEPM.
- THIRD-PARTY-NOTICES.md actualizado con alcance de la licencia.

## [1.9.1] - 2026-10-14

### Corregido
- Conversión de números a letras siempre en mayúsculas (VEINTINUEVE, DIECISEIS).
- Redondeo de centavos con acarreo correcto en la conversión a letras.
- Paridad PDF↔Excel del Importe de filas agrupadoras.
- Ortografía "CÁLCULO" en el Excel FSR.
- Undo/redo del formato por celdas en catálogos y Explosión.
- Factor P.U. del panel de matrices delega en el servicio canónico.

### Cambiado
- Conversor número-a-letra unificado en `BudgetPricingService` (fuente única).
- Excepciones antes silenciosas ahora registran diagnóstico.

### Eliminado
- Código muerto: `NumeroALetrasHelper`, conversores duplicados de `BudgetLoadService`, `CargoAdicional.CalcularMonto`, `FormPresupuesto.CalcularColumnaCalculada`, `GeneradorExcelPresupuesto.AgregarRecursivo`/`EsDescendiente`.

## [1.8.0] - 2026

### Añadido
- Extension de proyecto propia `.soproproj`: los proyectos nuevos se crean con esta extension, con compatibilidad `.db` (los existentes siguen abriéndose y `.sopro` se acepta como alias) y apertura de proyectos por doble clic mediante asociacion por usuario (per-user, sin permisos de administrador).

### Corregido
- Icono del tipo de archivo `.soproproj`: se corrige el registro `DefaultIcon` para que la ruta del ejecutable y el indice de icono queden entrecomillados correctamente, mostrando el icono de la aplicacion en el Explorador.
- Parpadeo del selector al abrir un proyecto por doble clic: el proyecto se abre antes de mostrar cualquier ventana, evitando el parpadeo de la pantalla de seleccion.

## [1.7.2] - 2026

### Corregido
- Saneo de tipos de dependencia inválidos en el Programa de obra: los valores fuera de rango (p. ej. 0, procedentes de proyectos externos) se normalizan a "Fin → Inicio" (FS) al cargar, evitando el error que impedía abrir el programa de obra. La normalización es en memoria y no reescribe los datos históricos.

## [1.7.1] - 2026

### Corregido
- Restaurado el icono de marca en el ejecutable (`SOPRO.WinForms.exe`) y en el instalador. El icono se referencia como asset local (fuera del repositorio publico) y solo se embebe en build cuando esta presente.

## [1.7.0] - 2026

### Mejorado
- Panel APU embebido responsivo: layout declarativo (TableLayoutPanel/FlowLayoutPanel) sin solapes ni controles encimados en laptop.
- Botones (Agregar / Guardar / Cancelar) con altura natural y textos alineados.
- Etiqueta "Agregar:" alineada con los botones.

### Cambiado
- Estilo de selección unificado en los grids (fila azul claro + contorno azul de la celda activa) en presupuesto, matriz embebida y selector APU.
- Descripciones de matriz y concepto ampliadas hasta 2000 caracteres.

## [1.6.0] - 2026

### Nota
- Version actual del instalador disponible en `SOPRO-Releases`.

### Cambiado
- Motor de calculo desacoplado en `SOPRO.Calculation`.
- Frontera de Application con casos de uso headless.
- Persistencia encapsulada con contexto por operacion.
- Consumidores migrados al motor y casos de uso.

### Integrado
- M modulos avanzados extraidos individualmente (N7).
