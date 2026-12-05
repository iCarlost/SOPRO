# ADR 0003: escritorio multiplataforma con proyectos locales

Estado: **aprobada como base de la prueba de concepto**.
Issue: [#279](https://github.com/iCarlost/SOPRO/issues/279).

## Contexto

SOPRO funciona como aplicación WinForms en Windows. Se busca ampliar su uso a
Linux y macOS sin retirar la versión estable ni obligar a los usuarios a alojar
sus proyectos en un servidor.

El motor `SOPRO.Calculation` y las capas `Core`, `Data` y `Application` son
bibliotecas .NET sin destino exclusivo de Windows. La interfaz WinForms y
`SOPRO.Reporting` sí están ligados a Windows. Parte de la generación de
informes permanece dentro de WinForms.

Los proyectos son archivos SQLite `.soproproj`. Abrir un proyecto puede
actualizar su esquema; por ello, las pruebas exploratorias deben utilizar
únicamente copias o datos sintéticos, nunca los originales del usuario.

## Decisión propuesta

Evaluar Avalonia como interfaz de escritorio para Windows, Linux y macOS
mediante un prototipo limitado. La aprobación de este ADR autorizaría la
exploración, no declararía alcanzada la paridad ni obligaría a sustituir
WinForms.

- Mantener WinForms como versión estable durante la transición.
- Conservar el motor de cálculo único y los servicios existentes; no crear
  rutas paralelas de cálculo o persistencia.
- Mantener los archivos locales como modelo principal, sin exigir conexión.
- Reutilizar el ciclo de vida, el bloqueo, las migraciones y las operaciones
  de persistencia existentes. No guardar cambios mediante el contexto
  compartido de sesión.
- No modificar el esquema o formato de proyecto para el prototipo salvo
  aprobación específica y aplicación del proceso de migración existente.
- No referenciar la capa de informes dependiente de Windows desde el
  prototipo multiplataforma.

## Primera prueba de concepto

Tras la aprobación del issue y de este ADR:

1. Preparar una copia de un proyecto de prueba antes de abrirla.
2. Abrirla mediante el ciclo de vida existente, mostrar información y ejecutar
   una edición acotada mediante un servicio de persistencia existente.
3. Cerrar y reabrir la copia para comprobar la persistencia y liberar el
   bloqueo correctamente.
4. Evaluar una grilla representativa de presupuesto: edición, teclado, selección
   y pegado. Definir datos y volumen representativos antes de medir rendimiento.
5. Ejecutar y registrar los mismos escenarios en Windows, Linux y macOS.

El servicio actual de duplicación exige cerrar la sesión de origen antes de
duplicar. La prueba no promete «Guardar como» con el proyecto abierto; esa
capacidad requeriría una decisión y validación separadas.

## Fuera del alcance inicial

- Sustituir la versión WinForms o modificar `main`.
- Paridad de todos los formularios, Gantt, informes y actualizador.
- Servidor, acceso web, colaboración multiusuario o conversión a otra base
  de datos.
- Publicación de instaladores o compromisos de compatibilidad no verificados.

## Alternativas

- **Mantener solo WinForms:** conserva la aplicación actual, pero no alcanza
  Linux ni macOS.
- **Aplicación web:** amplía el acceso desde navegadores, pero introduce
  decisiones de alojamiento y operación que no son necesarias para la meta
  actual de archivos locales.
- **.NET MAUI:** contempla Windows y macOS, pero Linux de escritorio no figura
  entre sus plataformas oficiales.

Avalonia es una candidata, no una elección definitiva: la viabilidad de la
grilla, las plataformas soportadas y las dependencias se confirmarán en la
prueba.

## Puertas de verificación

- Las pruebas existentes del núcleo y de persistencia relevantes siguen
  pasando; se registran comandos, plataforma y resultados.
- La copia abierta conserva los datos esperados tras editar, cerrar y
  reabrir; el original permanece intacto.
- Se verifican errores, liberación de recursos y bloqueo entre procesos en
  cada sistema, sin asumir idéntica semántica entre plataformas.
- Se compara el cálculo con la ruta estable y se comprueba la precisión de
  pantalla.
- Se registran los resultados y limitaciones de la grilla en cada plataforma.
- Ninguna afirmación de compatibilidad multiplataforma se considera probada
  hasta ejecutar los escenarios correspondientes en los tres sistemas.

Los informes PDF y Excel requieren una evaluación posterior de GDI, fuentes,
licencias y fidelidad visual antes de declararse portables.

## Consecuencias

La migración será incremental y puede exigir mantener dos interfaces durante
un tiempo. Se prioriza una prueba capaz de refutar la viabilidad antes de
comprometer una reescritura completa. El diseño definitivo, el alcance de
paridad y el calendario quedan pendientes de los resultados.
