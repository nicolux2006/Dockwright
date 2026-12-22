using Microsoft.UI.Xaml.Controls;

namespace Dockwright.Settings;

/// <summary>Fills a ComboBox with times. Tags are minutes: null for "as in Windows", 0 for never.</summary>
static class MinutesBox
{
    static readonly int[] Times = [1, 2, 3, 5, 10, 15, 20, 30, 45, 60, 120, 180, 240, 480];

    public static void Fill(ComboBox box, bool withWindows)
    {
        if (withWindows) box.Items.Add(new ComboBoxItem { Content = S.LanguageWindows });
        box.Items.Add(new ComboBoxItem { Content = S.Never, Tag = 0 });
        foreach (var m in Times) box.Items.Add(new ComboBoxItem { Content = S.After(m), Tag = m });
    }

    public static int? Get(ComboBox box) => (box.SelectedItem as ComboBoxItem)?.Tag as int?;

    public static void Set(ComboBox box, int? minutes)
    {
        var item = box.Items.Cast<ComboBoxItem>().FirstOrDefault(i => i.Tag as int? == minutes);
        // A time written into the settings file by hand.
        if (item is null) box.Items.Add(item = new ComboBoxItem { Content = S.After(minutes ?? 0), Tag = minutes });
        box.SelectedItem = item;
    }
}
