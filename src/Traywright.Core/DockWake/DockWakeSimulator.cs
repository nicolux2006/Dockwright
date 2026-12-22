namespace Traywright.Core.DockWake;

/// <summary>Runs the real state machine with virtual time; effects are logged, never executed.</summary>
public static class DockWakeSimulator
{
    public static bool Run(string scenario, DockWakeOptions options, Action<string> log)
    {
        if (scenario is not ("dock" or "undock")) return false;
        var machine = new DockWakeMachine();
        var timers = new Dictionary<TimerId, TimeSpan>();
        var now = TimeSpan.Zero;

        void Feed(DockWakeEvent e)
        {
            log($"{now:mm\\:ss\\.f} <- {e}");
            foreach (var effect in machine.Handle(e))
            {
                log($"{now:mm\\:ss\\.f} {effect}");
                if (effect is StartTimer start) timers[start.Timer] = now + start.Delay;
                if (effect is CancelTimer cancel) timers.Remove(cancel.Timer);
            }
        }

        var docking = scenario == "dock";
        Feed(new Started(options, Docked: !docking, LidClosed: false, OnBattery: false, BatteryPercent: 80));
        Feed(new DockObserved(docking));
        while (timers.Count > 0)
        {
            var next = timers.MinBy(t => t.Value);
            timers.Remove(next.Key);
            now = next.Value;
            Feed(new TimerElapsed(next.Key));
        }
        return true;
    }
}