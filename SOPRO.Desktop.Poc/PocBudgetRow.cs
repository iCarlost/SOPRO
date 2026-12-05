using SOPRO.Application.Models.Presupuesto;
using SOPRO.Core.Entities;

namespace Sopro.DesktopPoc
{
    /// <summary>
    /// Fila de solo lectura para la grilla de Avalonia. Toda la visualización sale
    /// de <see cref="BudgetGridRowDisplay.ValuesByInternalName"/>, los valores
    /// canónicos que construye BudgetLoadService (misma ruta que la versión
    /// WinForms); la PoC no formatea campos persistidos por su cuenta. Se
    /// reconstruye completa en cada recarga (sin PropertyChanged).
    /// </summary>
    public sealed class PocBudgetRow
    {
        public PocBudgetRow(BudgetGridRowDisplay display)
        {
            Display = display;
            Tipo = Valor("Tipo");
            Clave = Valor("Clave");
            Descripcion = Valor("Descripcion");
            Unidad = Valor("Unidad");
            Cantidad = Valor("Cantidad");
            PrecioUnitario = Valor("PrecioUnitario");
            Importe = Valor("Importe");
        }

        public BudgetGridRowDisplay Display { get; }

        private string Valor(string nombreInterno)
            => Display.ValuesByInternalName.TryGetValue(nombreInterno, out var value)
                ? value?.ToString() ?? string.Empty
                : string.Empty;

        public ConceptoPresupuesto Concepto => Display.Concepto;
        public int ConceptId => Concepto.Id;
        public string Tipo { get; }
        public string Clave { get; }
        public string Descripcion { get; }
        public string Unidad { get; }
        public string Cantidad { get; }
        public string PrecioUnitario { get; }
        public string Importe { get; }
        public bool EditableCantidad => !Concepto.EsAgrupador && Concepto.MatrizId.HasValue;
    }
}
