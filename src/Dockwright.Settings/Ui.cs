using Microsoft.UI.Xaml;

namespace Dockwright.Settings;

static class Ui
{
    public static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}
