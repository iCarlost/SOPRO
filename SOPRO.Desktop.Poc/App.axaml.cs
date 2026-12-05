using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using SOPRO.Application.Services;

namespace Sopro.DesktopPoc
{
    public class App : Application
    {
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                var workspace = ObtenerOpcion(desktop.Args, "--workspace");
                desktop.MainWindow = workspace is null
                    ? new MainWindow()
                    : new MainWindow(new PocProjectController(new ProjectWorkspaceService(
                        workspace,
                        System.IO.Path.Combine(workspace, "DatosLocales"))));
            }

            base.OnFrameworkInitializationCompleted();
        }

        private static string? ObtenerOpcion(string?[]? args, string optionName)
        {
            if (args is null)
            {
                return null;
            }

            for (var i = 0; i < args.Length - 1; i++)
            {
                if (args[i].Equals(optionName, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }

            return null;
        }
    }
}
