using Dockwright.Core.DockWake;
using Dockwright.Core.Ipc;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dockwright.Settings.Pages;

public sealed partial class OverviewPage : UserControl, IStateView
{
    const int ShownActions = 8;
    DockProfile? _question;
    List<RecentAction> _shown = [];

    public OverviewPage() => InitializeComponent();

    public void Apply(PipeState s)
    {
        DryRunBar.IsOpen = s.DryRun;
        PolicyBar.IsOpen = s.PolicyManaged;
        _question = s.Settings.DockWake.Docks.Find(d => d.Origin == DockOrigin.Undecided);
        QuestionBar.IsOpen = _question is not null;
        if (_question is not null) QuestionBar.Title = S.Question(_question.Name);
        Graphic.Docked = s.Docked;
        if (Status.Text != s.Status) Status.Text = s.Status;

        RestartCard.IsEnabled = PauseCard.IsEnabled = s.Settings.DockWake.Enabled;
        PauseCard.Header = s.Paused ? S.PausedNow : S.PauseTitle;
        PauseButton.Visibility = Ui.Show(!s.Paused);
        ResumeButton.Visibility = Ui.Show(s.Paused);

        Empty.Visibility = Ui.Show(s.Recent.Count == 0);
        if (s.Recent.SequenceEqual(_shown)) return;
        _shown = s.Recent;
        RecentList.Children.Clear();
        foreach (var action in s.Recent.Take(ShownActions))
        {
            var time = action.Time.LocalDateTime;
            RecentList.Children.Add(new TextBlock
            {
                Text = $"{(time.Date == DateTime.Today ? time.ToString("HH:mm") : time.ToString("g"))}   {action.Text}",
                TextWrapping = TextWrapping.Wrap,
            });
        }
    }

    void OnYes(object sender, RoutedEventArgs e) => AgentLink.Send(PipeCommand.ConfirmDock, _question?.Id);
    void OnNo(object sender, RoutedEventArgs e) => AgentLink.Send(PipeCommand.RejectDock, _question?.Id);
    void OnRestart(object sender, RoutedEventArgs e) => AgentLink.Send(PipeCommand.RestartExplorer);
    void OnPauseHour(object sender, RoutedEventArgs e) => AgentLink.Send(PipeCommand.Pause, minutes: 60);
    void OnPauseLong(object sender, RoutedEventArgs e) => AgentLink.Send(PipeCommand.Pause);
    void OnResume(object sender, RoutedEventArgs e) => AgentLink.Send(PipeCommand.Unpause);
}
