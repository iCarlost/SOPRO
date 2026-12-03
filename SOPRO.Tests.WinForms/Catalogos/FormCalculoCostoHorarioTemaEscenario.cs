using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Catalogos;

/// <summary>
/// Escenarios del tema de <see cref="FormCalculoCostoHorario"/> (issue #253):
/// proyecto SQLite temporal, paleta activa por preset y formulario REAL
/// construido sin <c>Show</c>/<c>ShowDialog</c>. El escenario cubre los tres
/// estados funcionales del diálogo: sin vínculo, con vínculo válido a
/// combustible/lubricante/operador del mismo proyecto y con IDs de vínculo que
/// ya no existen en la base (vínculo no disponible).
///
/// La costura de tema se descubre por reflexión (<c>AplicarTema</c>). Si la
/// lane de producto todavía no la expone, los tests fallan con un mensaje
/// explícito; nunca se marca el test como inconcluso ni se simula el tema.
///
/// La paleta es GLOBAL al proceso: cada instancia restaura el preset previo en
/// <see cref="Dispose"/> y en el constructor fallido, y elimina su directorio
/// temporal. NO se hace clic en ningún botón (los de vínculo/estimación abren
/// diálogos modales) ni se invoca guardar, cancelar, vincular o recalcular.
///
/// LÍMITES CONOCIDOS: la franja nativa de las pestañas y el cromo de los
/// botones +/- de un NumericUpDown deshabilitado los pinta Windows; este
/// escenario no afirma que esos píxeles queden tematizados. Sólo se valida el
/// cuerpo de cada <see cref="TabPage"/>, el estado del control y los colores
/// que el producto asigna explícitamente.
/// </summary>
internal sealed class FormCalculoCostoHorarioTemaEscenario : IDisposable
{
    public const int TotalEditores = 19;

    public static readonly IReadOnlyList<string> Editores = new[]
    {
        "nudValorAdquisicion", "nudValorLlantas", "nudValorPiezasEsp",
        "nudFactorRescate", "nudVidaEconomica", "nudTasaInteres",
        "nudHorasAnio", "nudPrimaSeguro", "nudFactorManten",
        "nudCantCombustible", "nudPrecioCombustible", "nudCantAceite",
        "nudPrecioAceite", "nudNumLlantas", "nudVidaLlantas",
        "nudVidaPiezasEsp", "nudSalarioOperador", "nudFSR", "nudHorasTurno",
    };

    public static readonly IReadOnlyList<string> ResultadosCalculados = new[]
    {
        "lblVmVal", "lblVrVal", "lblVmVrMedioVal",
        "lblDepreciacion", "lblInversion", "lblSeguros", "lblMantenimiento",
        "lblTotalCargosFijos",
        "lblCombustible", "lblLubricantes", "lblLlantas", "lblPiezasEsp",
        "lblTotalConsumos", "lblSalarioReal", "lblOperacion",
        "lblCostoTotal",
        "lblResADepVal", "lblResAInvVal", "lblResASegVal", "lblResAMntVal",
        "lblResATotVal",
        "lblResBComVal", "lblResBLubVal", "lblResBLlaVal", "lblResBPieVal",
        "lblResBTotVal", "lblResCOpeVal", "lblResTotalVal",
    };

    public static readonly IReadOnlyList<string> Formulas = new[]
    {
        "lblVmTxt", "lblVrTxt", "lblVmVrMedioTxt", "lblSalarioRealTxt",
        "lblDepreciacionTxt", "lblInversionTxt", "lblSegurosTxt",
        "lblMantenimientoTxt", "lblCombustibleTxt", "lblLubricantesTxt",
        "lblLlantasTxt", "lblPiezasEspTxt", "lblOperacionTxt",
        "lblNotaOperacion", "lblResFormula", "lblResSep",
    };

    public static readonly IReadOnlyList<string> RotulosDeCaptura = new[]
    {
        "label5", "label6", "label7", "label8", "label9",
        "label10", "label11", "label12", "label13",
        "label14", "label15", "label16", "label17", "label18", "label19",
        "label20", "label21", "label22", "label23",
    };

    public static readonly IReadOnlyList<string> Grupos = new[]
    {
        "grpDepreciacion", "grpInversion", "grpSeguros", "grpMantenimiento",
        "grpTotalCF",
        "grpCombustible", "grpLubricantes", "grpLlantas", "grpPiezasEsp",
        "grpTotalCon",
        "grpOperacion",
    };

    public static readonly IReadOnlyList<string> BotonesSecundarios = new[]
    {
        "btnRestaurarDefecto", "btnCancelar", "btnEstimarCombustible",
        "btnVincularCombustible", "btnQuitarCombustible",
        "btnVincularAceite", "btnQuitarAceite",
        "btnVincularOperador", "btnQuitarOperador",
    };

    public static readonly IReadOnlyList<string> EtiquetasVinculo = new[]
    {
        "lblVinculoCombustible", "lblVinculoAceite", "lblVinculoOperador",
    };

    public static readonly IReadOnlyList<string> BotonesVinculo = new[]
    {
        "btnVincularCombustible", "btnQuitarCombustible",
        "btnVincularAceite", "btnQuitarAceite",
        "btnVincularOperador", "btnQuitarOperador",
    };

    public static readonly IReadOnlyList<string> CamposPendientes = new[]
    {
        "_materialCombustibleIdPendiente", "_materialAceiteIdPendiente",
        "_operadorIdPendiente",
    };

    private static readonly string[] NombresMetodoTema =
    {
        "AplicarTema",
        "AplicarTemaCostoHorario",
        "AplicarTemaFormulario",
        "AplicarTemaDialogo",
        "AplicarTheme",
    };

    private static readonly MethodInfo? SeamAplicarTema = BuscarSeamAplicarTema();

    private readonly string _root;
    private readonly SoproTemaPreset _presetPrevio;
    private readonly Dictionary<string, int> _valueChanged = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextBox> _textosInternos = new(StringComparer.Ordinal);

    public FormCalculoCostoHorarioTemaEscenario(
        SoproTemaPreset preset,
        EscenarioVinculoCostoHorario escenario)
    {
        Escenario = escenario;
        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        _root = Path.Combine(
            Path.GetTempPath(),
            $"sopro_costo_horario_tema_{preset}_{escenario}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        SoproTheme.InitializePalette(preset);

        try
        {
            DbPath = Path.Combine(_root, "proyecto-temporal.soproproj");
            Contexto = new SOPROContext(DbPath);
            Contexto.Database.EnsureDeleted();
            Contexto.Database.EnsureCreated();

            Proyecto = CrearProyecto(Contexto);
            SembrarCatalogo(Contexto, Proyecto.Id, escenario);
            Maquinaria = CrearMaquinaria(Contexto, Proyecto.Id, escenario);
            Contexto.SaveChanges();

            Form = new FormCalculoCostoHorario(Contexto, Maquinaria);

            // Sin Show/ShowDialog: se crea el handle para que layout y controles
            // nativos (TextBox interno del NumericUpDown, tablas de pestañas)
            // se resuelvan como en producción.
            Form.CreateControl();
            Form.PerformLayout();
            System.Windows.Forms.Application.DoEvents();

            SuscribirContadoresSinMutacion();
            CapturarIdentidadTextosInternos();
        }
        catch
        {
            try
            {
                if (Form is { IsDisposed: false })
                    Form.Dispose();
            }
            catch (ObjectDisposedException)
            {
            }

            try
            {
                Contexto?.Dispose();
            }
            catch (ObjectDisposedException)
            {
            }

            SoproTheme.InitializePalette(_presetPrevio);
            LimpiarDirectorio();
            throw;
        }
    }

    public FormCalculoCostoHorario Form { get; } = null!;

    public SOPROContext Contexto { get; } = null!;

    public Proyecto Proyecto { get; } = null!;

    public Maquinaria Maquinaria { get; } = null!;

    public string DbPath { get; } = string.Empty;

    public EscenarioVinculoCostoHorario Escenario { get; }

    public static bool TemaDisponible => SeamAplicarTema is not null;

    public static void RequerirTemaDisponible()
    {
        if (!TemaDisponible)
        {
            throw new AssertFailedException(
                "FormCalculoCostoHorario debe exponer AplicarTema() (costura de tema del " +
                "producto); sin ella el tema no puede validarse.");
        }
    }

    /// <summary>Reaplica el tema dos veces por el seam real del producto.</summary>
    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    public void AplicarTema()
    {
        MethodInfo metodo = SeamAplicarTema
            ?? throw new AssertFailedException(
                "FormCalculoCostoHorario debe exponer AplicarTema() (costura de tema del " +
                "producto); sin ella el tema no puede validarse.");

        try
        {
            metodo.Invoke(Form, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
        }
    }

    // ═════════════════════════ Acceso al árbol real ═════════════════════════

    public Control Buscar(string nombre)
        => Form.Controls.Find(nombre, searchAllChildren: true).FirstOrDefault()
           ?? CampoPrivadoComoControl(nombre)
           ?? throw new AssertFailedException($"No se encontró el control '{nombre}'.");

    public NumericUpDown Editor(string nombre) => (NumericUpDown)Buscar(nombre);

    public Label Etiqueta(string nombre) => (Label)Buscar(nombre);

    public Button Boton(string nombre) => (Button)Buscar(nombre);

    public TextBox EdicionInterna(NumericUpDown editor)
        => editor.Controls.OfType<TextBox>().FirstOrDefault()
           ?? throw new AssertFailedException(
               $"El editor '{editor.Name}' no expone su TextBox interno.");

    public static bool SeleccionTotalRegistrada(NumericUpDown editor)
    {
        FieldInfo? campoEstados = typeof(SeleccionTotalNumericUpDown).GetField(
            "_estados",
            BindingFlags.Static | BindingFlags.NonPublic);
        object? estados = campoEstados?.GetValue(null);
        if (estados == null)
            return false;

        MethodInfo? intentar = estados.GetType().GetMethod("TryGetValue");
        object?[] argumentos =
        {
            editor.Controls.OfType<TextBox>().FirstOrDefault(),
            null,
        };
        return intentar != null && (bool)intentar.Invoke(estados, argumentos)!;
    }

    public IReadOnlyDictionary<string, int> ContadoresValueChanged => _valueChanged;

    public IReadOnlyDictionary<string, TextBox> TextosInternos => _textosInternos;

    private void SuscribirContadoresSinMutacion()
    {
        foreach (string nombre in Editores)
        {
            NumericUpDown editor = Editor(nombre);
            _valueChanged[nombre] = 0;
            editor.ValueChanged += (_, _) => _valueChanged[nombre]++;
        }
    }

    private void CapturarIdentidadTextosInternos()
    {
        foreach (string nombre in Editores)
            _textosInternos[nombre] = EdicionInterna(Editor(nombre));
    }

    // ═════════════════════════ Snapshots de estado ═════════════════════════

    /// <summary>
    /// Estado funcional completo de los 19 editores: Value, Text, Enabled,
    /// Minimum, Maximum, DecimalPlaces, Increment, ThousandsSeparator,
    /// TextAlign, ReadOnly, bounds y tabulación.
    /// </summary>
    public string CapturarEditores()
    {
        var lineas = new List<string>();
        foreach (string nombre in Editores)
        {
            NumericUpDown nud = Editor(nombre);
            lineas.Add(
                $"{nombre}|value={nud.Value.ToString(CultureInfo.InvariantCulture)}" +
                $"|text={Texto(nud.Text)}" +
                $"|innertext={Texto(EdicionInterna(nud).Text)}" +
                $"|enabled={nud.Enabled}" +
                $"|min={nud.Minimum.ToString(CultureInfo.InvariantCulture)}" +
                $"|max={nud.Maximum.ToString(CultureInfo.InvariantCulture)}" +
                $"|decimals={nud.DecimalPlaces.ToString(CultureInfo.InvariantCulture)}" +
                $"|increment={nud.Increment.ToString(CultureInfo.InvariantCulture)}" +
                $"|thousands={nud.ThousandsSeparator}" +
                $"|align={nud.TextAlign}" +
                $"|readonly={nud.ReadOnly}" +
                $"|bounds={BoundsTexto(nud.Bounds)}" +
                $"|tab={nud.TabIndex}|tabstop={nud.TabStop}");
        }

        return string.Join("\n", lineas);
    }

    /// <summary>Texto, fuente, bounds y visibilidad de TODAS las etiquetas.</summary>
    public string CapturarEtiquetas()
    {
        var lineas = new List<string>();
        foreach (Label etiqueta in TodasLasEtiquetas().OrderBy(e => e.Name, StringComparer.Ordinal))
        {
            lineas.Add(
                $"{etiqueta.Name}|text={Texto(etiqueta.Text)}" +
                $"|font={FirmaFuente(etiqueta.Font)}" +
                $"|bounds={BoundsTexto(etiqueta.Bounds)}" +
                $"|visible={etiqueta.Visible}|autosize={etiqueta.AutoSize}");
        }

        return string.Join("\n", lineas);
    }

    /// <summary>
    /// Textos de todos los resultados calculados y el valor real del campo
    /// privado <c>_costoHorarioTotal</c>.
    /// </summary>
    public string CapturarResultados()
    {
        var lineas = new List<string>();
        foreach (string nombre in ResultadosCalculados)
            lineas.Add($"{nombre}|text={Texto(Etiqueta(nombre).Text)}");

        decimal total = (decimal)(CampoPrivado("_costoHorarioTotal") ?? 0m);
        lineas.Add($"_costoHorarioTotal|{total.ToString(CultureInfo.InvariantCulture)}");
        return string.Join("\n", lineas);
    }

    /// <summary>IDs pendientes, etiquetas de vínculo y botones runtime.</summary>
    public string CapturarVinculos()
    {
        var lineas = new List<string>();
        foreach (string campo in CamposPendientes)
        {
            object? valor = CampoPrivado(campo);
            lineas.Add($"{campo}|{(valor is null ? "<null>" : valor.ToString())}");
        }

        foreach (string nombre in EtiquetasVinculo)
            lineas.Add($"{nombre}|text={Texto(Etiqueta(nombre).Text)}");

        foreach (string nombre in BotonesVinculo)
        {
            Button boton = Boton(nombre);
            lineas.Add(
                $"{nombre}|text={Texto(boton.Text)}|enabled={boton.Enabled}" +
                $"|dialog={boton.DialogResult}|tab={boton.TabIndex}");
        }

        return string.Join("\n", lineas);
    }

    /// <summary>
    /// Tras el constructor: referencia de cada TextBox interno, registro en el
    /// helper de selección total, DialogResult/AcceptButton/CancelButton del
    /// formulario y contadores de ValueChanged (deben quedar en cero).
    /// </summary>
    public string CapturarSeleccionYFormulario()
    {
        var lineas = new List<string>();
        foreach (string nombre in Editores)
        {
            TextBox edicion = EdicionInterna(Editor(nombre));
            lineas.Add(
                $"{nombre}|misma_instancia={ReferenceEquals(edicion, _textosInternos[nombre])}" +
                $"|registrada={SeleccionTotalRegistrada(Editor(nombre))}" +
                $"|valuechanged={_valueChanged[nombre]}");
        }

        lineas.Add($"form|dialog={Form.DialogResult}" +
                   $"|accept={(Form.AcceptButton as Control)?.Name ?? "<null>"}" +
                   $"|cancel={(Form.CancelButton as Control)?.Name ?? "<null>"}");
        return string.Join("\n", lineas);
    }

    /// <summary>
    /// Snapshot del contexto/entidad DESPUÉS de construir. Se compara contra el
    /// mismo snapshot tras reaplicar el tema; no se afirma que el fixture no
    /// haya escrito durante la siembra ni la construcción.
    /// </summary>
    public string CapturarContextoYEntidad()
    {
        var lineas = new List<string>
        {
            $"hasser={Contexto.ChangeTracker.HasChanges()}",
        };

        foreach (var entrada in Contexto.ChangeTracker.Entries()
                     .Select(e => $"{e.Entity.GetType().Name}|{e.State}")
                     .OrderBy(linea => linea, StringComparer.Ordinal))
        {
            lineas.Add($"tracked|{entrada}");
        }

        lineas.Add($"maquinaria|clave={Maquinaria.Clave}" +
                   $"|desc={Maquinaria.Descripcion}" +
                   $"|proyecto={Maquinaria.ProyectoId}" +
                   $"|calculado={Maquinaria.EsCostoCalculado}" +
                   $"|costo={Maquinaria.CostoHorario.ToString(CultureInfo.InvariantCulture)}" +
                   $"|combustible_id={Maquinaria.MaterialCombustibleId}" +
                   $"|aceite_id={Maquinaria.MaterialAceiteId}" +
                   $"|operador_id={Maquinaria.ManoDeObraOperadorId}" +
                   $"|precio_combustible={Maquinaria.PrecioCombustible.ToString(CultureInfo.InvariantCulture)}" +
                   $"|precio_aceite={Maquinaria.PrecioAceite.ToString(CultureInfo.InvariantCulture)}" +
                   $"|salario={Maquinaria.SalarioOperador.ToString(CultureInfo.InvariantCulture)}" +
                   $"|fsr={Maquinaria.FactorSalarioReal.ToString(CultureInfo.InvariantCulture)}" +
                   $"|fecha_calculo={Maquinaria.FechaCalculoCosto?.ToString("O", CultureInfo.InvariantCulture) ?? "<null>"}");
        lineas.Add($"proyecto|id={Proyecto.Id}|nombre={Proyecto.Nombre}");
        return string.Join("\n", lineas);
    }

    /// <summary>
    /// Hash del archivo SQLite y de cualquier archivo auxiliar (journal/WAL) del
    /// directorio temporal. Se toma después de construir y se compara después
    /// de reaplicar el tema: si el tema es sólo pintura, no cambia el contenido.
    /// </summary>
    public string CapturarArchivosBaseDatos()
    {
        if (!Directory.Exists(_root))
            return "<sin directorio>";

        var lineas = new List<string>();
        foreach (string ruta in Directory.EnumerateFiles(_root)
                     .OrderBy(ruta => ruta, StringComparer.Ordinal))
        {
            lineas.Add($"{Path.GetFileName(ruta)}|{HashArchivo(ruta)}");
        }

        return string.Join("\n", lineas);
    }

    public static List<string> CapturarVentanas()
        => System.Windows.Forms.Application.OpenForms
            .Cast<Form>()
            .Select(form =>
                $"{form.GetType().FullName}|{Texto(form.Text)}|{form.Visible}|{form.IsDisposed}")
            .OrderBy(linea => linea, StringComparer.Ordinal)
            .ToList();

    public int ContarControles() => ContarControles(Form);

    // ═════════════════════════ Infraestructura de aserción ═════════════════════════

    public static void AssertarContraste(Color frente, Color fondo, double minimo, string contexto)
    {
        double contraste = Contraste(frente, fondo);
        Assert.IsTrue(
            contraste >= minimo,
            $"{contexto}: {contraste:F2}:1 (mínimo {minimo:F1}:1)");
    }

    public static double Contraste(Color frente, Color fondo)
    {
        double la = Luminancia(frente);
        double lb = Luminancia(fondo);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    public static string Argb(Color color)
        => color.IsEmpty ? "<empty>" : color.ToArgb().ToString(CultureInfo.InvariantCulture);

    public static string FirmaFuente(Font? fuente)
        => fuente is null
            ? string.Empty
            : $"{fuente.Name}|{fuente.Size.ToString(CultureInfo.InvariantCulture)}|" +
              $"{fuente.Style}|{fuente.Unit}|{fuente.GdiCharSet}";

    public static string BoundsTexto(Rectangle bounds)
        => $"{bounds.X},{bounds.Y},{bounds.Width},{bounds.Height}";

    public static string Texto(string? texto)
        => (texto ?? string.Empty)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    public void Dispose()
    {
        try
        {
            if (Form is { IsDisposed: false })
                Form.Dispose();
        }
        catch (ObjectDisposedException)
        {
        }
        finally
        {
            try
            {
                Contexto?.Dispose();
            }
            catch (ObjectDisposedException)
            {
            }

            SoproTheme.InitializePalette(_presetPrevio);
            LimpiarDirectorio();
        }
    }

    // ═════════════════════════ Sembrado ═════════════════════════

    private static Proyecto CrearProyecto(SOPROContext contexto)
    {
        var proyecto = new Proyecto
        {
            Nombre = "Proyecto tema costo horario",
            Descripcion = "Proyecto temporal para el tema del cálculo horario",
            Ubicacion = "Local",
            Convocante = string.Empty,
            Contratista = string.Empty,
            ApoderadoLegal = string.Empty,
            FechaInicio = new DateTime(2026, 1, 1),
            FechaTermino = new DateTime(2026, 1, 31),
            PlazoEjecucion = 31,
            PorcentajeIndirectosCentral = 0m,
            PorcentajeIndirectosCampo = 0m,
            PorcentajeFinanciamiento = 0m,
            PorcentajeUtilidad = 0m,
            PorcentajeCargosAdicionales = 0m,
            PorcentajeIVA = 0m,
            ModoCalculoPorcentajes = "Acumulable",
            DecimalesCantidad = 2,
            DecimalesImporte = 2,
            DecimalesPorcentaje = 4,
            FechaCreacion = new DateTime(2026, 1, 1),
            FechaModificacion = new DateTime(2026, 1, 1),
        };
        contexto.Proyectos.Add(proyecto);
        contexto.SaveChanges();
        return proyecto;
    }

    private static void SembrarCatalogo(
        SOPROContext contexto,
        int proyectoId,
        EscenarioVinculoCostoHorario escenario)
    {
        contexto.Materiales.Add(new Material
        {
            Clave = "DIE-01",
            Descripcion = "Diésel del proyecto",
            Unidad = "lt",
            PrecioUnitario = 31.75m,
            ProyectoId = proyectoId,
            Notas = string.Empty,
        });
        contexto.Materiales.Add(new Material
        {
            Clave = "ACE-01",
            Descripcion = "Aceite del proyecto",
            Unidad = "lt",
            PrecioUnitario = 92.50m,
            ProyectoId = proyectoId,
            Notas = string.Empty,
        });
        contexto.ManoDeObra.Add(new ManoDeObra
        {
            Clave = "OP-01",
            Descripcion = "Operador del proyecto",
            Unidad = "jor",
            SalarioBase = 512.34m,
            FactorSalarioReal = 1.9234m,
            ProyectoId = proyectoId,
            Notas = string.Empty,
        });

        // Un material y un operador ajenos: los IDs de "vínculo no disponible"
        // no deben resolverse contra otro proyecto ni contra el maestro.
        contexto.Materiales.Add(new Material
        {
            Clave = "DIE-AJENO",
            Descripcion = "Diésel de otro proyecto",
            Unidad = "lt",
            PrecioUnitario = 77.77m,
            ProyectoId = null,
            Notas = string.Empty,
        });
        contexto.ManoDeObra.Add(new ManoDeObra
        {
            Clave = "OP-AJENO",
            Descripcion = "Operador de otro proyecto",
            Unidad = "jor",
            SalarioBase = 999m,
            FactorSalarioReal = 4.5m,
            ProyectoId = null,
            Notas = string.Empty,
        });

        contexto.SaveChanges();
    }

    private static Maquinaria CrearMaquinaria(
        SOPROContext contexto,
        int proyectoId,
        EscenarioVinculoCostoHorario escenario)
    {
        int? combustibleId = null;
        int? aceiteId = null;
        int? operadorId = null;

        if (escenario == EscenarioVinculoCostoHorario.VinculoValido)
        {
            combustibleId = contexto.Materiales.Single(m => m.Clave == "DIE-01").Id;
            aceiteId = contexto.Materiales.Single(m => m.Clave == "ACE-01").Id;
            operadorId = contexto.ManoDeObra.Single(m => m.Clave == "OP-01").Id;
        }
        else if (escenario == EscenarioVinculoCostoHorario.VinculoNoDisponible)
        {
            // IDs inexistentes (la base sólo tiene los insumos sembrados arriba).
            combustibleId = 900_001;
            aceiteId = 900_002;
            operadorId = 900_003;
        }

        return new Maquinaria
        {
            Clave = "MAQ-0253",
            Descripcion = "Maquinaria de prueba para el tema de costo horario",
            ProyectoId = proyectoId,
            PotenciaNominal = 150m,
            TipoCombustible = TipoCombustible.Diesel,
            ValorAdquisicion = 1_500_000m,
            ValorLlantas = 120_000m,
            ValorPiezasEspeciales = 45_000m,
            FactorRescate = 0.10m,
            VidaEconomica = 10_000m,
            TasaInteres = 21.24m,
            HorasEfectivasAnio = 1_600m,
            PrimaSeguro = 3m,
            FactorMantenimiento = 0.20m,
            CantidadCombustible = 18.5m,
            PrecioCombustible = 24.5m,
            CantidadAceite = 0.5m,
            PrecioAceite = 80m,
            NumeroLlantas = 4,
            VidaEconomicaLlantas = 5_000m,
            VidaPiezasEspeciales = 5_000m,
            SalarioOperador = 450m,
            FactorSalarioReal = 1.6543m,
            HorasEfectivasTurno = 8m,
            CostoHorario = 0m,
            EsCostoCalculado = escenario != EscenarioVinculoCostoHorario.SinVinculo,
            MaterialCombustibleId = combustibleId,
            MaterialAceiteId = aceiteId,
            ManoDeObraOperadorId = operadorId,
            Origen = OrigenInsumo.Proyecto,
            Notas = string.Empty,
        };
    }

    // ═════════════════════════ Helpers privados ═════════════════════════

    /// <summary>
    /// Los botones y etiquetas de vínculo se crean en campos de instancia SIN
    /// <c>Name</c>, así que <see cref="Control.Controls"/> no los encuentra por
    /// nombre; se leen del campo real del formulario (misma vía que usan los
    /// tests de vínculos existentes).
    /// </summary>
    public object? LeerCampoPrivado(string nombre) => CampoPrivado(nombre);

    private object? CampoPrivado(string nombre)
    {
        FieldInfo? campo = typeof(FormCalculoCostoHorario).GetField(
            nombre,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (campo == null)
            throw new AssertFailedException(
                $"No existe el campo '{nombre}' en {nameof(FormCalculoCostoHorario)}.");
        return campo.GetValue(Form);
    }

    private Control? CampoPrivadoComoControl(string nombre)
    {
        FieldInfo? campo = typeof(FormCalculoCostoHorario).GetField(
            nombre,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        return campo?.GetValue(Form) as Control;
    }

    private IEnumerable<Label> TodasLasEtiquetas() => TodasLasEtiquetas(Form);

    private static IEnumerable<Label> TodasLasEtiquetas(Control padre)
    {
        foreach (Control hijo in padre.Controls)
        {
            if (hijo is Label etiqueta)
                yield return etiqueta;

            foreach (Label anidada in TodasLasEtiquetas(hijo))
                yield return anidada;
        }
    }

    private static int ContarControles(Control padre)
        => padre.Controls.Cast<Control>().Sum(hijo => 1 + ContarControles(hijo));

    private static MethodInfo? BuscarSeamAplicarTema()
    {
        MethodInfo[] metodos = typeof(FormCalculoCostoHorario)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(metodo => metodo.GetParameters().Length == 0
                             && metodo.ReturnType == typeof(void))
            .ToArray();

        foreach (string nombre in NombresMetodoTema)
        {
            MethodInfo? metodo = metodos.FirstOrDefault(m =>
                string.Equals(m.Name, nombre, StringComparison.Ordinal));
            if (metodo is not null)
                return metodo;
        }

        return null;
    }

    private static string HashArchivo(string ruta)
    {
        try
        {
            using FileStream flujo = new(
                ruta,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            byte[] hash = SHA256.HashData(flujo);
            return $"{flujo.Length}|{Convert.ToHexString(hash)}";
        }
        catch (IOException)
        {
            return "<no legible>";
        }
        catch (UnauthorizedAccessException)
        {
            return "<sin acceso>";
        }
    }

    private static double Luminancia(Color color)
    {
        static double Canal(int valor)
        {
            double s = valor / 255d;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Canal(color.R) + 0.7152 * Canal(color.G) + 0.0722 * Canal(color.B);
    }

    private void LimpiarDirectorio()
    {
        for (int intento = 0; intento < 5; intento++)
        {
            try
            {
                SqliteConnection.ClearAllPools();
                if (Directory.Exists(_root))
                    Directory.Delete(_root, recursive: true);
                return;
            }
            catch (IOException) when (intento < 4)
            {
                Thread.Sleep(200);
            }
            catch (UnauthorizedAccessException) when (intento < 4)
            {
                Thread.Sleep(200);
            }
        }
    }
}

internal enum EscenarioVinculoCostoHorario
{
    SinVinculo,
    VinculoValido,
    VinculoNoDisponible,
}
