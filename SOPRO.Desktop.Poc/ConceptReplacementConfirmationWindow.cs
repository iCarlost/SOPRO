using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Sopro.DesktopPoc;

internal sealed class ConceptReplacementConfirmationWindow : Window
{
    public ConceptReplacementConfirmationWindow(PocConceptReplacementPreview preview)
    {
        Title = "Confirmar cambio de clave";
        Width = 520;
        SizeToContent = SizeToContent.Height;
        MinWidth = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var replace = new Button { Content = preview.Action, Classes = { "poc-primary" } };
        var cancel = new Button { Content = "Cancelar" };
        replace.Click += (_, _) => Close(true);
        cancel.Click += (_, _) => Close(false);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { cancel, replace }
        };
        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                new TextBlock
                {
                    Text = $"Confirma el cambio para la clave «{preview.Key}».",
                    FontWeight = FontWeight.Bold,
                    TextWrapping = TextWrapping.Wrap
                },
                new TextBlock
                {
                    Text = $"Destino: {preview.TargetDescription}\nOrigen: {preview.SourceDescription}",
                    TextWrapping = TextWrapping.Wrap
                },
                new TextBlock
                {
                    Text = preview.Effect + " Cancelar no escribe nada.",
                    TextWrapping = TextWrapping.Wrap
                },
                buttons
            }
        };
    }
}
