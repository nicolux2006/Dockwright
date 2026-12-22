using Dockwright.Core.DockWake;
using Dockwright.Core.Ipc;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Dockwright.Settings.Pages;

public sealed partial class DockWakePage : UserControl, IStateView
{
    DockWakeOptions? _options;
    bool _enabled, _applying;

    public DockWakePage()
    {
        InitializeComponent();
        _applying = true;
        MinutesBox.Fill(DisplayMinutes, withWindows: true);
        MinutesBox.Fill(SleepMinutes, withWindows: true);
        MinutesBox.Fill(LockMinutes, withWindows: false);
    }

    public void Apply(PipeState s)
    {
        _applying = true;
        _enabled = s.Settings.DockWake.Enabled;
        var o = _options = s.Settings.DockWake.Options;
        Module.IsOn = _enabled;
        foreach (var card in Details.Children.OfType<Control>()) card.IsEnabled = _enabled;
        RestartOnDock.IsOn = o.RestartOnDock;
        RestartOnUndock.IsOn = o.RestartOnUndock;
        ReopenFolders.IsOn = o.ReopenFolders;
        TimeoutPolicyBar.IsOpen = s.TimeoutsManaged;
        MinutesBox.Set(DisplayMinutes, o.DockDisplayMinutes);
        MinutesBox.Set(SleepMinutes, o.NeverSleepsAtDock ? 0 : o.DockSleepMinutes);
        SleepMinutes.IsEnabled = o.DockDisplayMinutes != 0;
        MinutesBox.Set(LockMinutes, o.DockLockMinutes);
        StayAwakeLidClosed.IsOn = o.StayAwakeLidClosed;
        GraceEnabled.IsOn = o.GraceEnabled;
        GraceMinutes.Value = o.GraceMinutes;
        GraceMinutes.IsEnabled = LockOnLidClose.IsEnabled = o.GraceEnabled;
        LockOnLidClose.IsOn = o.LockOnLidClose;
        UndockDelaySeconds.Value = o.UndockDelaySeconds;
        DebounceSeconds.Value = o.DebounceSeconds;
        _applying = false;
    }

    void OnModule(object sender, RoutedEventArgs e)
    {
        if (!_applying && Module.IsOn != _enabled) AgentLink.Send(PipeCommand.SetModuleEnabled, flag: Module.IsOn);
    }

    void OnTime(object sender, SelectionChangedEventArgs e) => Save();
    void OnChanged(object sender, RoutedEventArgs e) => Save();

    void OnNumber(NumberBox sender, NumberBoxValueChangedEventArgs e)
    {
        // An emptied box goes back to the old value.
        if (double.IsNaN(sender.Value)) sender.Value = double.IsNaN(e.OldValue) ? sender.Minimum : e.OldValue;
        else Save();
    }

    void Save()
    {
        if (_applying || _options is null) return;
        var o = _options with
        {
            RestartOnDock = RestartOnDock.IsOn,
            RestartOnUndock = RestartOnUndock.IsOn,
            ReopenFolders = ReopenFolders.IsOn,
            DockDisplayMinutes = MinutesBox.Get(DisplayMinutes),
            // While disabled the box shows "never"; the own choice comes back afterwards.
            DockSleepMinutes = _options.DockDisplayMinutes == 0 ? _options.DockSleepMinutes : MinutesBox.Get(SleepMinutes),
            DockLockMinutes = MinutesBox.Get(LockMinutes) ?? 0,
            StayAwakeLidClosed = StayAwakeLidClosed.IsOn,
            GraceEnabled = GraceEnabled.IsOn,
            GraceMinutes = (int)GraceMinutes.Value,
            LockOnLidClose = LockOnLidClose.IsOn,
            UndockDelaySeconds = (int)UndockDelaySeconds.Value,
            DebounceSeconds = (int)DebounceSeconds.Value,
        };
        if (o != _options) AgentLink.Send(PipeCommand.SetOptions, options: _options = o);
    }
}
