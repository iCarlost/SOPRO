using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Data.Context;
using SOPRO.Data.Factories;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Presupuesto;

/// <summary>
/// Issue #237 — el tema de <see cref="FormColumnasPersonalizadas"/> bajo el
/// protocolo de resultado incierto: no puede reactivar la superficie mutante
/// bloqueada de forma irreversible ni la del padre cuando la reconciliación
/// falló, y no altera las banderas cuando la incertidumbre sí se reconcilió.
///
/// Reutiliza el diseño ya cubierto por FormPresupuestoColumnasPersonalizadasTests
/// (fábrica que confirma y falla al cerrar el contexto) sin modificar esos tests.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormColumnasPersonalizadasTemaBloqueoTests
{
    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de Columnas construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [Timeout(60000)]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tema_ConBloqueoIrreversible_NoReactivaDialogoNiPadre(string presetId)
    {
        FormColumnasPersonalizadasTemaEscenario.RequerirTemaDisponible();
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FormColumnasPersonalizadasTemaEscenario(
            preset, construirDialogo: false);

        var fabrica = new FactoryConResultadoInciertoColumnas(escenario.DbPath);
        var mensajes = new List<string>();

        using var dialogo = new FormColumnasPersonalizadas(
            fabrica,
            escenario.DbPath,
            escenario.Proyecto.Id,
            ColumnasPresupuestoHelper.CrearDefinicionesPredeterminadas(),
            -1,
            _ => true);
        dialogo.MostrarMensajeParaPrueba = mensajes.Add;
        dialogo.Show();
        System.Windows.Forms.Application.DoEvents();

        using var parent = new FormPresupuesto(
            escenario.Contexto, escenario.Proyecto, escenario.CrearWorkspace());
        parent.MostrarMensajeColumnasParaPrueba = mensajes.Add;

        // Próxima escritura: confirma y falla al cerrar el contexto. La lectura
        // fresca posterior también falla: la reconciliación no es posible.
        fabrica.FallarAlCerrarProximoContexto = true;
        fabrica.FallarLecturasDespues = true;

        FormColumnasPersonalizadasTemaEscenario.InvocarHandler(dialogo, "btnEliminar_Click");

        Assert.IsTrue(dialogo.RequiereBloqueoParent,
            $"{presetId}: sin lectura fresca el diálogo debe bloquear al padre.");
        Assert.IsTrue(dialogo.MutacionesBloqueadas,
            $"{presetId}: el bloqueo del diálogo es irreversible dentro de su ciclo.");

        // El contexto compartido tampoco puede recargar: el padre queda bloqueado.
        escenario.Contexto.Dispose();
        Assert.IsFalse(
            parent.AplicarResultadoDialogoColumnas(dialogo, DialogResult.Cancel),
            $"{presetId}: sin reconciliación la vista del padre no puede quedar consistente.");
        Assert.IsTrue(parent.ColumnasBloqueadasPorResultadoIncierto,
            $"{presetId}: el padre conserva el bloqueo de columnas.");

        int intentosAntes = fabrica.IntentosDeCreacion;
        string baseAntes = escenario.CapturarBase();
        string modeloAntes = FormColumnasPersonalizadasTemaEscenario.CapturarModeloColumnas(dialogo);

        // Reaplicar el tema (diálogo y padre) no puede revivir controles ni
        // crear contextos o escribir.
        FormColumnasPersonalizadasTemaEscenario.AplicarTemaDosVeces(dialogo);
        parent.AplicarTema();
        parent.AplicarTemaGrids();

        AssertBlocked(dialogo, presetId);
        Assert.IsTrue(parent.ColumnasBloqueadasPorResultadoIncierto,
            $"{presetId}: el tema del padre no libera el bloqueo de columnas.");
        Assert.AreEqual(intentosAntes, fabrica.IntentosDeCreacion,
            $"{presetId}: el tema no crea contextos con el bloqueo activo.");
        Assert.AreEqual(baseAntes, escenario.CapturarBase(),
            $"{presetId}: el tema no escribe con el bloqueo activo.");
        Assert.AreEqual(modeloAntes,
            FormColumnasPersonalizadasTemaEscenario.CapturarModeloColumnas(dialogo),
            $"{presetId}: el tema no sustituye el modelo bloqueado.");

        // Escape real: cambiar la selección después del tema no reactiva el panel.
        DataGridView grid = FormColumnasPersonalizadasTemaEscenario.Buscar<DataGridView>(dialogo, "dgvColumnas");
        Assert.IsTrue(grid.Rows.Count > 1,
            $"{presetId}: debe haber más de una fila para probar el cambio de selección.");
        grid.ClearSelection();
        grid.Rows[1].Selected = true;
        System.Windows.Forms.Application.DoEvents();

        AssertBlocked(dialogo, presetId);

        // Handlers programáticos/tardíos tampoco llegan al servicio.
        foreach (string handler in new[]
                 {
                     "btnAplicarATodas_Click", "btnRestaurarFormato_Click", "btnEliminar_Click",
                     "btnPredeterminadas_Click", "btnNueva_Click", "btnColorFondo_Click",
                     "btnColorTexto_Click",
                 })
        {
            FormColumnasPersonalizadasTemaEscenario.InvocarHandler(dialogo, handler);
        }

        Assert.AreEqual(intentosAntes, fabrica.IntentosDeCreacion,
            $"{presetId}: con el bloqueo activo ningún intento crea un contexto de escritura.");
        Assert.AreEqual(baseAntes, escenario.CapturarBase(),
            $"{presetId}: con el bloqueo activo ningún intento escribe en la base.");
        AssertBlocked(dialogo, presetId);

        Assert.IsFalse(parent.GuardarOrdenPrevioADialogoColumnas(),
            $"{presetId}: el padre bloqueado no persiste el orden con IDs potencialmente viejos.");
        Assert.IsTrue(parent.ColumnasBloqueadasPorResultadoIncierto,
            $"{presetId}: el guard rechazado no libera el bloqueo del padre.");

        using var verificacion = new SOPROContext(escenario.DbPath);
        Assert.AreEqual(22, verificacion.ColumnasPersonalizadas.AsNoTracking()
                .Count(c => c.ProyectoId == escenario.Proyecto.Id),
            $"{presetId}: solo el borrado incierto llegó a la base (22 columnas).");
        Assert.IsTrue(
            mensajes.Any(m => m.Contains("resultado incierto", StringComparison.OrdinalIgnoreCase)
                              || m.Contains("no se pudo confirmar", StringComparison.OrdinalIgnoreCase)),
            $"{presetId}: el usuario debe ver que el resultado quedó incierto.");
    }

    [TestMethod]
    [Timeout(60000)]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tema_ConIncertidumbreReconciliada_ConservaBanderasYNoBloquea(string presetId)
    {
        FormColumnasPersonalizadasTemaEscenario.RequerirTemaDisponible();
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FormColumnasPersonalizadasTemaEscenario(
            preset, construirDialogo: false);

        var fabrica = new FactoryConResultadoInciertoColumnas(escenario.DbPath);
        var mensajes = new List<string>();

        using var dialogo = new FormColumnasPersonalizadas(
            fabrica,
            escenario.DbPath,
            escenario.Proyecto.Id,
            ColumnasPresupuestoHelper.CrearDefinicionesPredeterminadas(),
            -1,
            _ => true);
        dialogo.MostrarMensajeParaPrueba = mensajes.Add;
        dialogo.Show();
        System.Windows.Forms.Application.DoEvents();

        using var parent = new FormPresupuesto(
            escenario.Contexto, escenario.Proyecto, escenario.CrearWorkspace());
        parent.MostrarMensajeColumnasParaPrueba = mensajes.Add;

        // La escritura confirma y falla al cerrar; la lectura fresca SÍ funciona:
        // el diálogo se reconcilia y el padre debe recargar al cerrar.
        fabrica.FallarAlCerrarProximoContexto = true;
        FormColumnasPersonalizadasTemaEscenario.InvocarHandler(dialogo, "btnEliminar_Click");

        Assert.IsFalse(dialogo.CambiosRealizados,
            $"{presetId}: un resultado incierto no se anuncia como cambio confirmado.");
        Assert.IsTrue(dialogo.RequiereRecargaAlCerrar,
            $"{presetId}: la lectura fresca marca la recarga del padre.");
        Assert.IsFalse(dialogo.RequiereBloqueoParent,
            $"{presetId}: una reconciliación completa no exige bloquear al padre.");
        Assert.IsFalse(dialogo.MutacionesBloqueadas,
            $"{presetId}: el diálogo reconciliado sigue utilizable.");
        Assert.IsTrue(FormColumnasPersonalizadasTemaEscenario.Buscar<Panel>(dialogo, "panelFormato").Enabled,
            $"{presetId}: el panel de formato queda habilitado tras reconciliar.");

        DataGridView grid = FormColumnasPersonalizadasTemaEscenario.Buscar<DataGridView>(dialogo, "dgvColumnas");
        Assert.AreEqual(22, grid.Rows.Count,
            $"{presetId}: la lista reconciliada refleja el borrado confirmado.");

        int intentosAntes = fabrica.IntentosDeCreacion;
        string baseAntes = escenario.CapturarBase();

        FormColumnasPersonalizadasTemaEscenario.AplicarTemaDosVeces(dialogo);

        Assert.IsFalse(dialogo.CambiosRealizados,
            $"{presetId}: el tema no anuncia cambios.");
        Assert.IsTrue(dialogo.RequiereRecargaAlCerrar,
            $"{presetId}: el tema conserva la bandera de recarga.");
        Assert.IsFalse(dialogo.RequiereBloqueoParent,
            $"{presetId}: el tema no inventa un bloqueo del padre.");
        Assert.IsFalse(dialogo.MutacionesBloqueadas);
        Assert.IsTrue(FormColumnasPersonalizadasTemaEscenario.Buscar<Panel>(dialogo, "panelFormato").Enabled,
            $"{presetId}: el tema no deshabilita un diálogo reconciliado.");
        Assert.AreEqual(intentosAntes, fabrica.IntentosDeCreacion,
            $"{presetId}: el tema no crea contextos tras reconciliar.");
        Assert.AreEqual(baseAntes, escenario.CapturarBase(),
            $"{presetId}: el tema no reescribe la base tras reconciliar.");

        // El padre recarga y queda consistente: el tema no lo vuelve a bloquear.
        Assert.IsTrue(parent.AplicarResultadoDialogoColumnas(dialogo, DialogResult.Cancel),
            $"{presetId}: el padre debe recargar con los IDs reconciliados.");
        Assert.IsFalse(parent.ColumnasBloqueadasPorResultadoIncierto,
            $"{presetId}: una recarga confirmada libera el bloqueo del padre.");
        Assert.AreEqual(22, parent.GridPrincipal.Columns.Cast<DataGridViewColumn>()
                .Count(c => c.Tag is SOPRO.Core.Entities.ColumnaPersonalizada),
            $"{presetId}: el grid del padre queda con las 22 columnas vigentes.");

        parent.AplicarTema();
        parent.AplicarTemaGrids();

        Assert.IsFalse(parent.ColumnasBloqueadasPorResultadoIncierto,
            $"{presetId}: el tema no bloquea un padre ya consistente.");
        Assert.IsTrue(parent.GuardarOrdenPrevioADialogoColumnas(),
            $"{presetId}: con IDs vigentes el padre sigue pudiendo persistir el orden.");
    }

    private static void AssertBlocked(FormColumnasPersonalizadas dialogo, string preset)
    {
        Assert.IsTrue(dialogo.MutacionesBloqueadas,
            $"{preset}: el bloqueo irreversible se conserva.");

        var panelFormato = FormColumnasPersonalizadasTemaEscenario.Buscar<Panel>(dialogo, "panelFormato");
        var grid = FormColumnasPersonalizadasTemaEscenario.Buscar<DataGridView>(dialogo, "dgvColumnas");

        Assert.IsFalse(panelFormato.Enabled,
            $"{preset}: el panel de formato no se reactiva.");
        Assert.IsFalse(grid.Enabled,
            $"{preset}: el grid no se reactiva.");
        Assert.IsTrue(grid.ReadOnly,
            $"{preset}: el grid sigue en solo lectura.");

        foreach (string nombre in new[]
                 {
                     "btnAplicarATodas", "btnRestaurarFormato", "btnEliminar",
                     "btnPredeterminadas", "btnNueva", "btnColorFondo", "btnColorTexto",
                 })
        {
            Button boton = FormColumnasPersonalizadasTemaEscenario.Buscar<Button>(dialogo, nombre);
            Assert.IsFalse(boton.Enabled,
                $"{preset}: '{nombre}' no se reactiva con el bloqueo activo.");
        }
    }

    /// <summary>
    /// Fábrica por instancia que permite inducir un commit confirmado que falla
    /// al cerrar el contexto (OutcomeUnknown real) y lecturas posteriores
    /// fallidas para probar la rama sin reconciliación.
    /// </summary>
    private sealed class FactoryConResultadoInciertoColumnas : IProjectDbContextFactory
    {
        private readonly string _dbPath;

        public FactoryConResultadoInciertoColumnas(string dbPath) => _dbPath = dbPath;

        public bool FallarAlCerrarProximoContexto { get; set; }

        public bool FallarLecturasDespues { get; set; }

        public int IntentosDeCreacion { get; private set; }

        public SOPROContext Create(string databasePath)
        {
            IntentosDeCreacion++;

            if (FallarLecturasDespues && !FallarAlCerrarProximoContexto)
                throw new InvalidOperationException("lectura_simulada_fallida");

            return new ContextoConCierreInciertoColumnas(_dbPath, this);
        }

        public Task<SOPROContext> CreateAsync(
            string databasePath,
            CancellationToken cancellationToken = default)
            => Task.FromResult(Create(databasePath));

        public bool ConsumirFalloDeCierre()
        {
            if (!FallarAlCerrarProximoContexto)
                return false;

            FallarAlCerrarProximoContexto = false;
            return true;
        }
    }

    private sealed class ContextoConCierreInciertoColumnas : SOPROContext
    {
        private readonly FactoryConResultadoInciertoColumnas _dueno;

        public ContextoConCierreInciertoColumnas(
            string dbPath,
            FactoryConResultadoInciertoColumnas dueno)
            : base(dbPath)
            => _dueno = dueno;

        public override void Dispose()
        {
            base.Dispose();

            if (_dueno.ConsumirFalloDeCierre())
                throw new InvalidOperationException("dispose_simulado_columnas");
        }
    }
}
