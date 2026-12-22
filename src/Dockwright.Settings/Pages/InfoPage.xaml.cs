using Dockwright.Core.Ipc;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dockwright.Settings.Pages;

public sealed partial class InfoPage : UserControl, IStateView
{
    public InfoPage() => InitializeComponent();

    public void Apply(PipeState s)
    {
        Version.Text = S.Version(s.Version);
        UpdateCard.Description = s.Update switch
        {
            UpdatePhase.Checking => S.UpdateChecking,
            UpdatePhase.UpToDate => S.UpdateNone,
            UpdatePhase.Available => S.UpdateAvailable(s.UpdateVersion),
            UpdatePhase.Ready => s.ForAllUsers ? S.UpdateReadyForAll(s.UpdateVersion) : S.UpdateReady(s.UpdateVersion),
            UpdatePhase.Failed => S.UpdateFailed,
            _ => S.UpdateUnknown,
        };
        Check.IsEnabled = s.Update != UpdatePhase.Checking;
        Install.Visibility = Ui.Show(s.Update == UpdatePhase.Ready);
        Download.Visibility = Ui.Show(s.Update == UpdatePhase.Available);
    }

    void OnCheck(object sender, RoutedEventArgs e) => AgentLink.Send(PipeCommand.CheckUpdate);
    void OnInstall(object sender, RoutedEventArgs e) => AgentLink.Send(PipeCommand.InstallUpdate);
    void OnSetup(object sender, RoutedEventArgs e) => AgentLink.Send(PipeCommand.ShowSetup);
    void OnLog(object sender, RoutedEventArgs e) => AgentLink.Send(PipeCommand.OpenLog);
}
