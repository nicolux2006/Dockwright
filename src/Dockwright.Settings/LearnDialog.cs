using Dockwright.Core.DockWake;
using Dockwright.Core.Ipc;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Dockwright.Settings;

/// <summary>Learning wizard. The agent does the work and says which step is next.</summary>
sealed class LearnDialog
{
    readonly ContentDialog _dialog;
    readonly DispatcherQueue _ui = DispatcherQueue.GetForCurrentThread();
    readonly TextBox _name = new() { Header = S.Name, MaxLength = 80 };
    readonly List<(CheckBox Box, DockFingerprint Device)> _choices = [];
    LearnPhase _phase = LearnPhase.None;
    bool _finished;

    LearnDialog(XamlRoot root) => _dialog = new() { XamlRoot = root, RequestedTheme = ((FrameworkElement)root.Content).ActualTheme, Title = S.LearnTitle, CloseButtonText = S.Cancel, DefaultButton = ContentDialogButton.Primary };

    public static async void Open(XamlRoot root)
    {
        var d = new LearnDialog(root);
        AgentLink.StateReceived += d.OnState;
        AgentLink.Send(PipeCommand.LearnStart);
        d._dialog.PrimaryButtonClick += d.OnPrimary;
        try { await d._dialog.ShowAsync(); }
        finally
        {
            AgentLink.StateReceived -= d.OnState;
            if (!d._finished) AgentLink.Send(PipeCommand.LearnCancel);
        }
    }

    void OnState(PipeState s) => _ui.TryEnqueue(() =>
    {
        if (s.Learn == _phase) return;
        _phase = s.Learn;
        switch (_phase)
        {
            case LearnPhase.WaitUndocked:
                (_dialog.Content, _dialog.PrimaryButtonText) = (Text(S.LearnStep1), S.LearnStep1Done);
                break;
            case LearnPhase.WaitDocked:
                _dialog.Content = new StackPanel { Spacing = 16, Children = { Text(S.LearnStep2), new ProgressBar { IsIndeterminate = true } } };
                _dialog.PrimaryButtonText = "";
                break;
            case LearnPhase.Choose:
                ShowChoices(s.Candidates);
                break;
        }
    });

    void ShowChoices(List<DockCandidate> candidates)
    {
        var list = new StackPanel();
        foreach (var c in candidates)
        {
            var box = new CheckBox { Content = new TextBlock { Text = $"{c.Fingerprint.Name} ({c.Fingerprint.HardwareId})", TextWrapping = TextWrapping.Wrap }, IsChecked = c.Suggested };
            AutomationProperties.SetName(box, c.Fingerprint.Name);
            box.Click += (_, _) => UpdateSave();
            _choices.Add((box, c.Fingerprint));
            list.Children.Add(box);
        }
        _name.Text = candidates.Where(c => c.Fingerprint.Name.Contains("dock", StringComparison.OrdinalIgnoreCase)).Select(c => c.Fingerprint.Name).FirstOrDefault("");
        _dialog.Content = new ScrollViewer { Content = new StackPanel { Spacing = 16, Children = { _name, Text(S.LearnStep3), list } } };
        _dialog.PrimaryButtonText = S.Save;
        UpdateSave();
    }

    void UpdateSave() => _dialog.IsPrimaryButtonEnabled = _choices.Exists(c => c.Box.IsChecked == true);

    void OnPrimary(ContentDialog sender, ContentDialogButtonClickEventArgs e)
    {
        if (_phase == LearnPhase.Choose)
        {
            _finished = true;
            AgentLink.Send(PipeCommand.LearnSave, text: _name.Text, devices: [.. _choices.Where(c => c.Box.IsChecked == true).Select(c => c.Device)]);
            return;
        }
        // Stay open for the next step.
        e.Cancel = true;
        AgentLink.Send(PipeCommand.LearnUndocked);
    }

    static TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
}
