using Dockwright.Core.DockWake;
using Dockwright.Core.Ipc;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dockwright.Settings;

/// <summary>
/// First setup in five steps. Choices are sent only at the end; what the user says about a dock is
/// remembered at once.
/// </summary>
public sealed partial class SetupView : UserControl, IStateView
{
    readonly bool _firstTime;
    readonly DockWakeOptions _options;
    PipeState _state;
    int _step;

    public SetupView(PipeState state)
    {
        InitializeComponent();
        _state = state;
        _firstTime = !state.Settings.SetupDone;
        _options = state.Settings.DockWake.Options;
        RestartOnDock.IsOn = _options.RestartOnDock;
        RestartOnUndock.IsOn = _options.RestartOnUndock;
        StayAwake.IsOn = _options.NeverSleepsAtDock;
        StayAwakeLidClosed.IsOn = _options.StayAwakeLidClosed;
        GraceEnabled.IsOn = _options.GraceEnabled;
        Autostart.IsOn = _firstTime || state.Autostart;
        AutoUpdate.IsOn = state.Settings.AutoUpdate;
        Show(0);
    }

    public void Apply(PipeState state)
    {
        _state = state;
        var known = state.Settings.DockWake.Docks.Find(d => d.Id == state.DockId);
        var asking = known is null && state.FoundName is not null;
        Graphic.Docked = known is not null || asking;
        DockText.Text = known is not null ? S.DockFound(known.Name) : asking ? S.DockFound(state.FoundName!) : S.DockWaiting;
        DockHint.Text = known is not null ? S.DockKnownHint : !asking ? S.DockWaitingHint : state.FoundCertain ? S.DockFoundHint : S.DockUnsureHint;
        DockButtons.Visibility = Ui.Show(asking);
        Waiting.Visibility = Ui.Show(known is null && !asking);
        LearnButton.Visibility = Ui.Show(known is null);
        if (_step == Steps.Children.Count - 1) ShowSummary();
    }

    void Show(int step)
    {
        _step = step;
        for (var i = 0; i < Steps.Children.Count; i++) Steps.Children[i].Visibility = Ui.Show(i == step);
        var last = step == Steps.Children.Count - 1;
        StepText.Text = S.StepOf(step + 1, Steps.Children.Count);
        NextButton.Content = last ? S.Finish : S.Next;
        BackButton.IsEnabled = step > 0;
        SkipButton.Visibility = Ui.Show(!last);
        if (last) ShowSummary();
        Scroller.ChangeView(null, 0, null, true);
    }

    void ShowSummary()
    {
        var dock = _state.Settings.DockWake.Docks.Find(d => d.Id == _state.DockId)?.Name ?? (_state.FoundCertain ? _state.FoundName : null);
        string[] lines =
        [
            S.SummaryDock(dock),
            S.SummaryLine(S.SetupRestartDock, RestartOnDock.IsOn),
            S.SummaryLine(S.SetupRestartUndock, RestartOnUndock.IsOn),
            S.SummaryLine(S.StayAwake, StayAwake.IsOn),
            S.SummaryLine(S.StayAwakeLidClosed, StayAwakeLidClosed.IsOn),
            S.SummaryLine(S.Grace, GraceEnabled.IsOn),
            S.SummaryLine(S.Autostart, Autostart.IsOn),
            S.SummaryLine(S.AutoUpdate, AutoUpdate.IsOn),
        ];
        Summary.Children.Clear();
        foreach (var line in lines) Summary.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap });
    }

    void OnNext(object sender, RoutedEventArgs e)
    {
        if (_step < Steps.Children.Count - 1) { Show(_step + 1); return; }
        AgentLink.Send(PipeCommand.SetOptions, options: _options with
        {
            RestartOnDock = RestartOnDock.IsOn,
            RestartOnUndock = RestartOnUndock.IsOn,
            DockSleepMinutes = StayAwake.IsOn == _options.NeverSleepsAtDock ? _options.DockSleepMinutes : StayAwake.IsOn ? 0 : null,
            DockDisplayMinutes = !StayAwake.IsOn && _options.DockDisplayMinutes == 0 ? null : _options.DockDisplayMinutes,
            StayAwakeLidClosed = StayAwakeLidClosed.IsOn,
            GraceEnabled = GraceEnabled.IsOn,
        });
        AgentLink.Send(PipeCommand.SetGeneral, general: new(_state.Settings.Language, _state.Settings.Theme, _state.Settings.Notifications, AutoUpdate.IsOn));
        if (Autostart.IsOn != _state.Autostart) AgentLink.Send(PipeCommand.SetAutostart, flag: Autostart.IsOn);
        AgentLink.Send(PipeCommand.FinishSetup);
    }

    void OnBack(object sender, RoutedEventArgs e) => Show(_step - 1);

    /// <summary>First time: take the defaults. Later: leave everything as it is.</summary>
    void OnSkip(object sender, RoutedEventArgs e)
    {
        if (_firstTime) AgentLink.Send(PipeCommand.SetAutostart, flag: true);
        AgentLink.Send(PipeCommand.FinishSetup);
    }

    void OnRight(object sender, RoutedEventArgs e) => AgentLink.Send(PipeCommand.ConfirmDock);
    void OnWrong(object sender, RoutedEventArgs e) => AgentLink.Send(PipeCommand.RejectDock);
    void OnLearn(object sender, RoutedEventArgs e) => LearnDialog.Open(XamlRoot);
}
