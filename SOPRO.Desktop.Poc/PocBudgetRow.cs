using System.ComponentModel;
using SOPRO.Application.Models.Presupuesto;
using SOPRO.Application.Services;
using SOPRO.Core.Entities;

namespace Sopro.DesktopPoc
{
    /// <summary>
    /// Fila de la grilla de Avalonia. La visualización sale de
    /// <see cref="BudgetGridRowDisplay.ValuesByInternalName"/>, los valores
    /// canónicos que construye BudgetLoadService (misma ruta que la versión
    /// WinForms). Implementa INPC para permitir ACTUALIZACIÓN SELECTIVA: al
    /// editar, MainWindow actualiza en sitio las filas afectadas (concepto
    /// editado y agrupadores con totales recalculados) desde una recarga
    /// canónica, sin reconstruir el ItemsSource, preservando así selección,
    /// columna actual y desplazamientos. No expone setters de negocio: la única
    /// vía de escritura sigue siendo los comandos ADR-0001.
    /// </summary>
    public sealed class PocBudgetRow : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public PocBudgetRow(BudgetGridRowDisplay display)
        {
            Concepto = display.Concepto;
            ActualizarDesde(display);
        }

        public BudgetGridRowDisplay Display { get; private set; } = null!;

        public ConceptoPresupuesto Concepto { get; private set; }
        public int ConceptId => Concepto.Id;
        public bool EditableCantidad => !Concepto.EsAgrupador && Concepto.MatrizId.HasValue;
        public string GetValue(string internalName)
            => Display.ValuesByInternalName.TryGetValue(internalName, out var value)
                ? value?.ToString() ?? string.Empty
                : string.Empty;
        public string this[string internalName] => GetValue(internalName);

        private string _tipo = string.Empty;
        private string _clave = string.Empty;
        private string _descripcion = string.Empty;
        private string _unidad = string.Empty;
        private string _cantidad = string.Empty;
        private string _precioUnitario = string.Empty;
        private string _importe = string.Empty;
        private bool _isRowSelected;

        public bool IsRowSelected
        {
            get => _isRowSelected;
            private set
            {
                if (_isRowSelected == value)
                    return;
                _isRowSelected = value;
                PropertyChanged?.Invoke(this, new(nameof(IsRowSelected)));
                PropertyChanged?.Invoke(this, new(nameof(RowSelectionMarker)));
            }
        }

        public string RowSelectionMarker => IsRowSelected ? "●" : "○";

        internal void SetRowSelected(bool selected) => IsRowSelected = selected;

        public string Tipo
        {
            get => _tipo;
            private set { _tipo = value; PropertyChanged?.Invoke(this, new(nameof(Tipo))); }
        }

        public string Clave
        {
            get => _clave;
            private set { _clave = value; PropertyChanged?.Invoke(this, new(nameof(Clave))); }
        }

        public string Descripcion
        {
            get => _descripcion;
            private set { _descripcion = value; PropertyChanged?.Invoke(this, new(nameof(Descripcion))); }
        }

        public string Unidad
        {
            get => _unidad;
            private set { _unidad = value; PropertyChanged?.Invoke(this, new(nameof(Unidad))); }
        }

        public string Cantidad
        {
            get => _cantidad;
            private set { _cantidad = value; PropertyChanged?.Invoke(this, new(nameof(Cantidad))); }
        }

        public string PrecioUnitario
        {
            get => _precioUnitario;
            private set { _precioUnitario = value; PropertyChanged?.Invoke(this, new(nameof(PrecioUnitario))); }
        }

        public string Importe
        {
            get => _importe;
            private set { _importe = value; PropertyChanged?.Invoke(this, new(nameof(Importe))); }
        }

        /// <summary>
        /// Copia los valores canónicos del display cargado (y del display
        /// recalculado de agrupadores que la PoC aplica encima). Se usa para la
        /// actualización selectiva sin reconstruir la lista.
        /// </summary>
        public void ActualizarDesde(BudgetGridRowDisplay display)
        {
            Display = display;
            // Refrescar TAMBIEN la entidad base: el comando de cantidad compara las
            // bases esperadas contra Concepto (cantidad, CD unitario, matriz). Si
            // quedara la entidad de la primera carga, la segunda edicion chocaria
            // con la base vieja (Conflict) y la celda volveria al valor anterior.
            Concepto = display.Concepto;
            string Valor(string nombreInterno)
                => display.ValuesByInternalName.TryGetValue(nombreInterno, out var value)
                    ? value?.ToString() ?? string.Empty
                    : string.Empty;

            Tipo = Valor("Tipo");
            Clave = Valor("Clave");
            Descripcion = Valor("Descripcion");
            Unidad = Valor("Unidad");
            Cantidad = Valor("Cantidad");
            PrecioUnitario = Valor("PrecioUnitario");
            Importe = Valor("Importe");
            PropertyChanged?.Invoke(this, new("Item[]"));
        }

    }
}
