using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Models.Presupuesto;
using SOPRO.Application.Services;
using SOPRO.Data.Context;
using SOPRO.Data.Factories;
using SOPRO.Tests.TestInfrastructure;

namespace SOPRO.Tests.Services.Persistencia;

/// <summary>
/// Regresión del defecto de cultura en la edición de cantidad por comando
/// (#280): la UI entrega un decimal ya convertido con SU cultura y el comando
/// debe persistirlo sin volver a reinterpretar su representación de texto.
/// </summary>
[TestClass]
public class BudgetQuantityEditCultureTests
{
    [TestMethod]
    [DataRow("es-ES", "1,5")]
    [DataRow("es-MX", "1.5")]
    public void ExecuteQuantityEditCommand_CantidadDecimalEnCulturaDelUsuario_PersisteValorExactoYRecalculaImportes(
        string nombreCultura,
        string textoUi)
    {
        var culturaOriginal = CultureInfo.CurrentCulture;
        var culturaUiOriginal = CultureInfo.CurrentUICulture;
        var dbPath = TestDbFactory.CreateTempDbPath();

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(nombreCultura);
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(nombreCultura);

            // Misma conversión que hace la pantalla (FormPresupuesto.TryParseCantidadPropuesta)
            // antes de construir el comando: el decimal ya no depende de la cultura.
            Assert.IsTrue(
                decimal.TryParse(textoUi, NumberStyles.Any, CultureInfo.CurrentCulture, out decimal cantidadPropuesta),
                $"El texto de UI '{textoUi}' debe ser válido en {nombreCultura}.");
            Assert.AreEqual(1.5m, cantidadPropuesta);

            int proyectoId;
            int conceptoId;

            using (var context = TestDbFactory.CreateContextAt(dbPath))
            {
                var scenario = SoproCalculationScenarioBuilder.CreateBaseBudgetScenario(context);
                proyectoId = scenario.Proyecto.Id;
                conceptoId = scenario.Concepto.Id;

                var command = new BudgetQuantityEditCommand(
                    proyectoId,
                    conceptoId,
                    BudgetProjectCalculationBase.FromProyecto(scenario.Proyecto),
                    BudgetConceptQuantityBase.FromConcepto(scenario.Concepto),
                    cantidadPropuesta);

                var result = BudgetPersistenceService.ExecuteQuantityEditCommand(
                    new ProjectDbContextFactory(), dbPath, command);

                Assert.AreEqual(BudgetOperationStatus.Committed, result.Status, result.Message);
                Assert.IsNotNull(result.Confirmed);
                Assert.AreEqual(1.5m, result.Confirmed!.Concept.Cantidad,
                    "La instantánea confirmada debe conservar la cantidad decimal, no 15.");
                Assert.AreEqual(100m, result.Confirmed.Concept.PrecioUnitario);
                Assert.AreEqual(150m, result.Confirmed.Concept.ImporteTotal);
            }

            // Reapertura real del archivo: el valor persistido no depende de la cultura viva.
            using (var lectura = new ProjectDbContextFactory().Create(dbPath))
            {
                var persistido = lectura.ConceptosPresupuesto
                    .Single(c => c.Id == conceptoId && c.ProyectoId == proyectoId);

                Assert.AreEqual(1.5m, persistido.Cantidad,
                    $"En {nombreCultura} la cantidad 1,5 debe persistirse como 1.5, no como 15.");
                Assert.AreEqual(100m, persistido.CostoDirectoUnitario);
                Assert.AreEqual(150m, persistido.CostoDirectoTotal,
                    "El costo directo total debe calcularse con la cantidad decimal.");
                Assert.AreEqual(100m, persistido.PrecioUnitario);
                Assert.AreEqual(150m, persistido.ImporteTotal,
                    "El importe debe calcularse con la cantidad decimal.");
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = culturaOriginal;
            CultureInfo.CurrentUICulture = culturaUiOriginal;
            DeleteQuietly(dbPath);
        }
    }

    private static void DeleteQuietly(string dbPath)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        for (var intento = 0; intento < 3; intento++)
        {
            try
            {
                if (File.Exists(dbPath)) File.Delete(dbPath);
                return;
            }
            catch (IOException)
            {
                Thread.Sleep(150);
            }
        }
    }
}
