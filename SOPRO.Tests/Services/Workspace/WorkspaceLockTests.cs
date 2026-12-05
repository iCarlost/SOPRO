using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Services;
using SOPRO.Core.Entities;
using SOPRO.Data.Factories;
using SOPRO.Tests.TestInfrastructure;

namespace SOPRO.Tests.Services.Workspace;

/// <summary>
/// Gate N4-2: candado exclusivo de workspace (.lock + FileShare.None).
/// El conflicto de uso compartido lo impone el sistema operativo, de modo que
/// estos tests son deterministas sin necesidad de procesos auxiliares: dos
/// adquisiciones cooperativas simultáneas sobre el mismo proyecto chocan.
/// Al liberar, el .lock se conserva (no se borra) y una adquisición posterior
/// reutiliza el archivo: borrarlo reintroduciría la carrera liberar→borrar.
/// </summary>
[TestClass]
public class WorkspaceLockTests
{
    private static ProjectLifecycleService CrearServicio()
        => new(new ProjectWorkspaceService(), new ProjectDbContextFactory());

    private static string CrearDbConProyecto()
    {
        var dbPath = TestDbFactory.CreateTempDbPath();
        using (var contexto = TestDbFactory.CreateContextAt(dbPath))
        {
            contexto.Proyectos.Add(new Proyecto
            {
                Nombre = "Proyecto bloqueo",
                Descripcion = string.Empty,
                Ubicacion = string.Empty,
                Convocante = string.Empty,
                Contratista = string.Empty,
                ApoderadoLegal = string.Empty,
                FechaInicio = new DateTime(2026, 1, 1),
                FechaTermino = new DateTime(2026, 1, 31),
                PlazoEjecucion = 31
            });
            contexto.SaveChanges();
        }

        return dbPath;
    }

    [TestMethod]
    public void Acquire_CreaArchivoLock_JuntoALaBase()
    {
        var dbPath = CrearDbConProyecto();

        using var candado = WorkspaceLock.Acquire(dbPath);

        Assert.AreEqual(dbPath + ".lock", candado.LockFilePath);
        Assert.IsTrue(File.Exists(dbPath + ".lock"), "el archivo .lock debe crearse junto a la base");
    }

    [TestMethod]
    public void Acquire_SegundaAdquisicion_DelMismoProyecto_FallaConBloqueo()
    {
        var dbPath = CrearDbConProyecto();

        using var candado = WorkspaceLock.Acquire(dbPath);

        var ex = Assert.ThrowsExactly<WorkspaceLockedException>(
            () => WorkspaceLock.Acquire(dbPath));
        StringAssert.Contains(ex.Message, dbPath + ".lock",
            "el error debe identificar el archivo de bloqueo");
        StringAssert.Contains(ex.Message, "una ventana o instancia de SOPRO",
            "el mensaje no debe asumir que el titular es otra ventana o instancia");
        Assert.IsFalse(ex.Message.Contains("otra ventana", StringComparison.Ordinal),
            "la misma ventana/instancia también puede retener el candado.");
    }

    [TestMethod]
    public void Dispose_LiberaElCandado_ConservaElArchivo_YPermiteReAdquirir()
    {
        var dbPath = CrearDbConProyecto();

        using (var candado = WorkspaceLock.Acquire(dbPath))
        {
            Assert.ThrowsExactly<WorkspaceLockedException>(() => WorkspaceLock.Acquire(dbPath));
        }

        Assert.IsTrue(
            File.Exists(dbPath + ".lock"),
            "al liberar el candado el archivo .lock se conserva para evitar la carrera liberar→borrar");

        using var reintento = WorkspaceLock.Acquire(dbPath);
        Assert.IsTrue(File.Exists(dbPath + ".lock"));
    }

    [TestMethod]
    public void Dispose_Doble_EsIdempotente_YConservaElArchivo()
    {
        var dbPath = CrearDbConProyecto();

        var candado = WorkspaceLock.Acquire(dbPath);
        candado.Dispose();
        candado.Dispose();

        Assert.IsTrue(File.Exists(dbPath + ".lock"), "el .lock persistente no se borra en un doble Dispose");

        using var nuevo = WorkspaceLock.Acquire(dbPath);
    }

    [TestMethod]
    public void Acquire_ArchivoLockHuerfanoExistente_NoBloqueaYSeReutiliza()
    {
        var dbPath = CrearDbConProyecto();
        File.WriteAllText(dbPath + ".lock", "residuo de una sesión abortada");

        using var candado = WorkspaceLock.Acquire(dbPath);

        Assert.AreEqual(dbPath + ".lock", candado.LockFilePath);
        Assert.IsTrue(File.Exists(dbPath + ".lock"),
            "un .lock sobrante no debe borrarse al adquirir el candado");
    }

    [TestMethod]
    public void OpenProject_MientrasOtraSesionAbierta_Rechazada_YReabreAlCerrar()
    {
        var dbPath = CrearDbConProyecto();
        var servicio = CrearServicio();

        var sesion = servicio.OpenProject(dbPath);
        Assert.ThrowsExactly<WorkspaceLockedException>(() => servicio.OpenProject(dbPath));

        servicio.CloseProjectSession(sesion);

        using var reabierta = servicio.OpenProject(dbPath);
        Assert.AreEqual("Proyecto bloqueo", reabierta.Project.Nombre);
    }

    [TestMethod]
    public void OpenProject_SinProyectoValido_NoDejaCandadoRetenido()
    {
        var dbPath = TestDbFactory.CreateTempDbPath();
        using (TestDbFactory.CreateContextAt(dbPath))
        {
        }

        var servicio = CrearServicio();

        Assert.ThrowsExactly<InvalidOperationException>(() => servicio.OpenProject(dbPath));
        Assert.IsTrue(File.Exists(dbPath + ".lock"),
            "el .lock se conserva, pero una apertura fallida no debe dejar el candado retenido");
        using var liberado = WorkspaceLock.Acquire(dbPath);
    }

    [TestMethod]
    public void CloseProjectSession_SesionNula_NoFalla()
    {
        var servicio = CrearServicio();

        servicio.CloseProjectSession(null);
    }
}