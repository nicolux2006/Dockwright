using CommunityToolkit.WinUI.Controls;
using Dockwright.Core.DockWake;
using Dockwright.Core.Ipc;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Dockwright.Settings.Pages;

public sealed partial class DocksPage : UserControl, IStateView
{
    bool _detect, _applying;
    string _shown = "";

    public DocksPage() => InitializeComponent();

    public void Apply(PipeState s)
    {
        _applying = true;
        var w = s.Settings.DockWake;
        Detect.IsOn = _detect = w.DetectDocks;
        Detect.IsEnabled = LearnCard.IsEnabled = w.Enabled;
        _applying = false;

        // Rebuilding would close expanders and drop the focus, so only when something changed.
        var key = $"{s.DockId}|{w.Enabled}|{string.Join('|', w.Docks.Select(d => $"{d.Id},{d.Name},{d.Enabled},{d.Origin}"))}";
        if (key == _shown) return;
        _shown = key;
        var open = Known.Children.OfType<SettingsExpander>().Where(e => e.IsExpanded).Select(e => (string)e.Tag).ToHashSet();
        Known.Children.Clear();
        Rejected.Children.Clear();
        foreach (var dock in w.Docks)
        {
            if (dock.Origin == DockOrigin.Rejected) Rejected.Children.Add(RejectedCard(dock));
            else if (dock.Origin == DockOrigin.Undecided) Known.Children.Add(UndecidedCard(dock));
            else Known.Children.Add(DockExpander(dock, dock.Id == s.DockId, open.Contains(dock.Id)));
        }
        foreach (var card in Known.Children.Concat(Rejected.Children).OfType<Control>()) card.IsEnabled = w.Enabled;
        Empty.Visibility = Ui.Show(Known.Children.Count == 0);
        RejectedTitle.Visibility = Ui.Show(Rejected.Children.Count > 0);
    }

    static SettingsExpander DockExpander(DockProfile dock, bool attached, bool expanded)
    {
        var use = new ToggleSwitch { IsOn = dock.Enabled, OnContent = S.OnLabel, OffContent = S.OffLabel };
        AutomationProperties.SetName(use, S.UseDock(dock.Name));
        use.Toggled += (_, _) => AgentLink.Send(PipeCommand.EnableDock, dock.Id, flag: use.IsOn);

        var name = new TextBox { Text = dock.Name, MinWidth = 240, MaxLength = 80 };
        AutomationProperties.SetName(name, S.Rename);
        void Rename()
        {
            var text = name.Text.Trim();
            if (text.Length == 0) name.Text = dock.Name;
            else if (text != dock.Name) AgentLink.Send(PipeCommand.RenameDock, dock.Id, text);
        }
        name.LostFocus += (_, _) => Rename();
        name.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) Rename(); };

        var reject = Button(S.NotADock, () => AgentLink.Send(PipeCommand.RejectDock, dock.Id));
        var expander = new SettingsExpander
        {
            Tag = dock.Id,
            Header = dock.Name,
            Description = attached ? $"{S.Origin(dock.Origin)}, {S.Attached}" : S.Origin(dock.Origin),
            HeaderIcon = new FontIcon { Glyph = "\uE88E" },
            Content = use,
            IsExpanded = expanded,
        };
        expander.Items.Add(new SettingsCard { Header = S.Name, Description = S.RecognizedBy(dock.Devices.Count), Content = name });
        expander.Items.Add(new SettingsCard { Header = S.NotADock, Description = S.NotADockHint, Content = reject });
        // An attached dock would be detected again at once.
        if (!attached) expander.Items.Add(new SettingsCard { Header = S.Remove, Description = S.RemoveHint, Content = Button(S.Remove, () => AgentLink.Send(PipeCommand.RemoveDock, dock.Id)) });
        return expander;
    }

    static SettingsCard UndecidedCard(DockProfile dock)
    {
        var yes = Button(S.Yes, () => AgentLink.Send(PipeCommand.ConfirmDock, dock.Id));
        yes.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        var no = Button(S.No, () => AgentLink.Send(PipeCommand.RejectDock, dock.Id));
        return new()
        {
            Header = S.Question(dock.Name),
            Description = S.QuestionHint,
            HeaderIcon = new FontIcon { Glyph = "\uE9CE" },
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { yes, no } },
        };
    }

    static SettingsCard RejectedCard(DockProfile dock) => new()
    {
        Header = dock.Name,
        Description = S.Origin(dock.Origin),
        // Forgetting the answer lets the detection decide again.
        Content = Button(S.AllowAgain, () => AgentLink.Send(PipeCommand.RemoveDock, dock.Id)),
    };

    static Button Button(string text, Action click)
    {
        var button = new Button { Content = text };
        button.Click += (_, _) => click();
        return button;
    }

    void OnDetect(object sender, RoutedEventArgs e)
    {
        if (!_applying && Detect.IsOn != _detect) AgentLink.Send(PipeCommand.SetDetectDocks, flag: Detect.IsOn);
    }

    void OnLearn(object sender, RoutedEventArgs e) => LearnDialog.Open(XamlRoot);
}
