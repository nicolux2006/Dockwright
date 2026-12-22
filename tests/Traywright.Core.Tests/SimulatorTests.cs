using Traywright.Core.DockWake;

namespace Traywright.Core.Tests;

public class SimulatorTests
{
    [Fact]
    public void Dock_and_undock_log_the_real_sequence()
    {
        var log = new List<string>();
        Assert.True(DockWakeSimulator.Run("dock", new(), log.Add));
        Assert.Equal("00:02.0 RestartExplorer { }", log.First(l => l.Contains("RestartExplorer")));
        Assert.Contains("00:02.0 KeepAwake { System = True, Display = False }", log);
        log.Clear();
        Assert.True(DockWakeSimulator.Run("undock", new(), log.Add));
        Assert.Contains("00:02.0 KeepAwake { System = False, Display = False }", log);
    }

    [Fact]
    public void Unknown_scenario_is_rejected()
        => Assert.False(DockWakeSimulator.Run("fly", new(), _ => { }));
}