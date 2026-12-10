using System.Linq;
using Avalonia;
using Sopro.DesktopPoc;

internal static class Program
{
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Any(a => a.Equals("--probar-carrera-candado", StringComparison.OrdinalIgnoreCase)))
        {
            return LockRaceProbe.RunParent(args);
        }

        if (args.Any(a => a.Equals("--probar-candado-actual", StringComparison.OrdinalIgnoreCase)))
        {
            return CurrentDesignLockProbe.Run(args);
        }

        if (args.Any(a => a.Equals("--actor-candado", StringComparison.OrdinalIgnoreCase)))
        {
            return LockRaceProbe.RunActor(args);
        }

        if (args.Any(a => a.Equals("--probar-duplicacion-abierta", StringComparison.OrdinalIgnoreCase)))
        {
            return OpenSourceDuplicationProbe.RunParent(args);
        }

        if (args.Any(a => a.Equals("--actor-duplicacion", StringComparison.OrdinalIgnoreCase)))
        {
            return OpenSourceDuplicationProbe.RunActor(args);
        }

        if (TryGetOption(args, "--probar-bloqueo", out var rutaBloqueo))
        {
            return LockProbe.Run(rutaBloqueo);
        }

        if (TryGetOption(args, "--verificar-cantidad", out var rutaCopia))
        {
            return CopyQuantityProbe.Run(rutaCopia);
        }

        if (args.Any(a => a.Equals("--probar-interaccion", StringComparison.OrdinalIgnoreCase)))
        {
            return HeadlessInteractionChecks.Run(args);
        }

        if (args.Any(a => a.Equals("--probar-seleccion-celdas", StringComparison.OrdinalIgnoreCase)))
        {
            return CellSelectionChecks.Run();
        }

        if (args.Any(a => a.Equals("--probar-desplazamiento", StringComparison.OrdinalIgnoreCase)))
        {
            return DesplazamientoChecks.Run(args);
        }

        if (args.Any(a => a.Equals("--probar-volumen", StringComparison.OrdinalIgnoreCase)))
        {
            return SyntheticVolumeProbe.Run(args);
        }

        if (args.Any(a => a.Equals("--selfcheck", StringComparison.OrdinalIgnoreCase)))
        {
            return SelfCheckRunner.Run(args);
        }

        if (args.Any(a => a.Equals("--probar-alta-concepto", StringComparison.OrdinalIgnoreCase)))
        {
            return ConceptAddProbe.Run(args);
        }

        if (args.Any(a => a.Equals("--probar-reordenamiento-filas", StringComparison.OrdinalIgnoreCase)))
        {
            return RowReorderProbe.Run(args);
        }

        if (args.Any(a => a.Equals("--probar-limites-reordenamiento", StringComparison.OrdinalIgnoreCase)))
        {
            return RowReorderBoundaryProbe.Run();
        }

        if (args.Any(a => a.Equals("--probar-reordenamiento-ui", StringComparison.OrdinalIgnoreCase)))
        {
            return RowReorderUiProbe.Run(args);
        }

        if (args.Any(a => a.Equals("--inspeccionar-caso-cambio-tipo", StringComparison.OrdinalIgnoreCase)))
        {
            return TypeChangeScenarioProbe.Inspect(args);
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    private static bool TryGetOption(string[] args, string optionName, out string value)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(optionName, StringComparison.OrdinalIgnoreCase))
            {
                value = args[i + 1];
                return true;
            }
        }

        value = string.Empty;
        return false;
    }
}
