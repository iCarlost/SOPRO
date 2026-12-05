using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SOPRO.Application.Services;

namespace Sopro.DesktopPoc
{
    /// <summary>
    /// Comprobación de interacción a nivel de framework (Avalonia.Headless):
    /// crea la ventana real de la PoC, abre la sesión con el flujo de la UI sobre
    /// un workspace temporal y conduce la selección/navegación con el pipeline de
    /// entrada de Avalonia. No es una prueba de la GUI del sistema operativo ni
    /// sustituye la verificación manual; LA EDICIÓN INLINE DE CELDAS NO SE PUDO
    /// EJERCITAR aquí (ver README: limitación de la API headless 11.3) y su
    /// verificación manual queda pendiente.
    /// </summary>
    public static class HeadlessInteractionChecks
    {
        public static int Run(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            var workspace = GetOption(args, "--workspace");
            workspace ??= Path.Combine(Path.GetTempPath(), "opencode", $"poc-hl-{DateTime.Now:yyyyMMdd-HHmmss}");
            workspace = Path.GetFullPath(workspace);
            Directory.CreateDirectory(workspace);
            Console.WriteLine($"Workspace temporal: {workspace}");

            AppBuilder.Configure<App>()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions())
                .SetupWithoutStarting();

            var passed = true;
            var controller = new PocProjectController(new ProjectWorkspaceService(
                workspace,
                Path.Combine(workspace, "DatosLocales")));
            var window = new MainWindow(controller);
            window.Show();
            window.Activate();
            Dispatcher.UIThread.RunJobs();

            Check(ref passed, "1. Ventana headless creada y grilla deshabilitada sin sesión", () =>
            {
                return window.GridPresupuesto.IsEnabled
                    ? "FALLO: la grilla está habilitada sin sesión abierta"
                    : "Grilla deshabilitada antes de abrir sesión";
            });

            Step(ref passed, "2. Preparar copia y abrir mediante el flujo de la UI", () =>
            {
                // El fixture rastreado nunca se duplica en sitio (el diseño vigente
                // de duplicación toma el candado del origen): se copia al workspace
                // temporal y la UI usa esa copia como origen.
                var origenTrabajo = Path.Combine(workspace, "origen-trabajo", "proyecto-sintetico-vial-demo.db");
                Directory.CreateDirectory(Path.GetDirectoryName(origenTrabajo)!);
                File.Copy(PocProjectController.FindDefaultFixturePath(), origenTrabajo, overwrite: true);
                window.TxtOrigen.Text = origenTrabajo;
                window.BtnPreparar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!EsperarHasta(
                        () => controller.IsSessionOpen
                            && FilasVisibles(window) > 0
                            && window.GridPresupuesto.IsEnabled,
                        20_000))
                {
                    return "FALLO: la sesión no abrió con filas visibles y grilla habilitada en 20 s "
                    + $"(sesión={controller.IsSessionOpen}, filas={FilasVisibles(window)}, "
                    + $"grilla={window.GridPresupuesto.IsEnabled})";
                }

                return $"Sesión abierta, {FilasVisibles(window)} filas visibles y grilla habilitada";
            });

            Step(ref passed, "3. Selección y navegación por teclado (flechas)", () =>
            {
                window.GridPresupuesto.Focus();
                window.GridPresupuesto.SelectedIndex = 0;
                Dispatcher.UIThread.RunJobs();
                window.KeyPress(Key.Down, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                return window.GridPresupuesto.SelectedIndex == 1
                    ? "Flecha Abajo movió la selección de 0 a 1"
                    : $"FALLO: SelectedIndex={window.GridPresupuesto.SelectedIndex} tras Flecha Abajo";
            });

            Step(ref passed, "4. Cerrar sesión por la UI y limpiar la copia", () =>
            {
                window.BtnCerrar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!EsperarHasta(() => !controller.IsSessionOpen, 15_000))
                {
                    return "FALLO: la sesión no se cerró con el botón";
                }

                return window.GridPresupuesto.IsEnabled
                    ? "FALLO: la grilla sigue habilitada tras cerrar la sesión"
                    : "Sesión cerrada y grilla deshabilitada";
            });

            Console.WriteLine("Nota: la edición inline de celdas (F2/Enter/Esc/doble clic) NO se pudo "
                + "ejercitar en headless con la API pública de Avalonia 11.3.23; queda pendiente de "
                + "verificación manual (ver README).");

            try
            {
                controller.DeleteCopy();
            }
            catch
            {
                // Best-effort: la carpeta temporal completa se elimina al final.
            }

            try
            {
                Directory.Delete(workspace, recursive: true);
            }
            catch
            {
                Console.WriteLine($"Aviso: no se pudo eliminar el workspace temporal {workspace}");
            }

            Console.WriteLine(passed
                ? "RESULTADO: OK — interacción acotada headless correcta (sin edición inline)."
                : "RESULTADO: FAIL — hay interacciones fallidas arriba.");
            return passed ? 0 : 1;
        }

        private static int FilasVisibles(MainWindow window)
            => window.GridPresupuesto.ItemsSource is System.Collections.IEnumerable items
                ? items.Cast<object>().Count()
                : 0;

        private static bool EsperarHasta(Func<bool> condicion, int timeoutMilisegundos)
        {
            var inicio = Environment.TickCount64;
            while (Environment.TickCount64 - inicio < timeoutMilisegundos)
            {
                Dispatcher.UIThread.RunJobs();
                if (condicion())
                {
                    return true;
                }

                Thread.Sleep(25);
            }

            Dispatcher.UIThread.RunJobs();
            return condicion();
        }

        private static void Check(ref bool passed, string title, Func<string> action)
        {
            try
            {
                var detail = action();
                var failed = detail.Contains("FALLO", StringComparison.Ordinal);
                Console.WriteLine($"{(failed ? "[FAIL]" : "[ OK ]")} {title}: {detail}");
                if (failed)
                {
                    passed = false;
                }
            }
            catch (Exception ex)
            {
                passed = false;
                Console.WriteLine($"[FAIL] {title}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private static void Step(ref bool passed, string title, Func<string> action)
            => Check(ref passed, title, action);

        private static string? GetOption(string[] args, string optionName)
        {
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
