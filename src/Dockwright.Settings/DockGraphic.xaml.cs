using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dockwright.Settings;

/// <summary>The laptop of the program icon, with or without its dock.</summary>
public sealed partial class DockGraphic : UserControl
{
    public DockGraphic() => InitializeComponent();

    public bool Docked
    {
        get => Dock.Visibility == Visibility.Visible;
        set
        {
            Dock.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            // Without a dock the laptop sits in the middle.
            Canvas.SetTop(Laptop, value ? 0 : 32);
        }
    }
}
