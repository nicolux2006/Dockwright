using Dockwright.Core.DockWake;

namespace Dockwright.Core.Tests;

public class ShellRestartTests
{
    static readonly ShellSnapshot Untouched = new(OldAlive: true, OldHasTaskbar: true, NewShellResponds: false, Copying: false);
    static readonly ShellSnapshot Leftover = Untouched with { OldHasTaskbar = false };
    static readonly ShellSnapshot Gone = Leftover with { OldAlive = false };
    static readonly ShellSnapshot Back = Gone with { NewShellResponds = true };

    readonly ShellRestartPolicy _p = new();
    ShellStep At(double seconds, ShellSnapshot s) => _p.Next(TimeSpan.FromSeconds(seconds), s);

    [Fact]
    public void Clean_exit_starts_the_shell_at_once_and_waits_until_it_is_steady()
    {
        Assert.Equal(ShellStep.Wait, At(0, Untouched));
        Assert.Equal(ShellStep.StartShell, At(0.5, Gone));
        Assert.Equal(ShellStep.Wait, At(1, Gone));
        Assert.Equal(ShellStep.Wait, At(2, Back));
        Assert.Equal(ShellStep.Done, At(3, Back));
    }

    /// <summary>Seen on a real machine: desktop and taskbar were gone, but the process never ended and froze every new shell.</summary>
    [Fact]
    public void Leftover_process_is_ended_before_a_new_shell_starts()
    {
        At(0, Untouched);
        Assert.Equal(ShellStep.Wait, At(1, Leftover));
        Assert.Equal(ShellStep.Wait, At(2.4, Leftover));
        Assert.Equal(ShellStep.EndOld, At(2.5, Leftover));
        // Windows may restart the shell itself after a hard end.
        Assert.Equal(ShellStep.Wait, At(2.6, Gone));
        Assert.Equal(ShellStep.StartShell, At(4.1, Gone));
    }

    [Fact]
    public void Shell_restarted_by_windows_is_not_started_twice()
    {
        At(1, Leftover);
        At(2.5, Leftover);
        Assert.Equal(ShellStep.Wait, At(3, Back));
        Assert.Equal(ShellStep.Done, At(4, Back));
    }

    [Fact]
    public void Leftover_is_ended_even_if_a_new_shell_already_responds()
    {
        At(1, Leftover with { NewShellResponds = true });
        Assert.Equal(ShellStep.EndOld, At(2.5, Leftover with { NewShellResponds = true }));
    }

    [Fact]
    public void Shell_that_ignores_the_request_is_ended_after_five_seconds()
    {
        At(0, Untouched);
        Assert.Equal(ShellStep.Wait, At(4.9, Untouched));
        Assert.Equal(ShellStep.EndOld, At(5, Untouched));
    }

    [Fact]
    public void Copy_started_meanwhile_calls_the_restart_off()
        => Assert.Equal(ShellStep.Busy, At(6, Untouched with { Copying = true }));

    [Fact]
    public void Copying_leftover_is_not_ended_until_it_is_finished_but_the_user_gets_a_shell()
    {
        Assert.Equal(ShellStep.StartShell, At(1, Leftover with { Copying = true }));
        Assert.Equal(ShellStep.Wait, At(60, Leftover with { Copying = true }));
        Assert.Equal(ShellStep.EndOld, At(61, Leftover));
    }

    [Fact]
    public void Starting_is_retried_and_finally_reported()
    {
        Assert.Equal(ShellStep.StartShell, At(0, Gone));
        Assert.Equal(ShellStep.StartShell, At(5, Gone));
        Assert.Equal(ShellStep.StartShell, At(10, Gone));
        Assert.Equal(ShellStep.Failed, At(15, Gone));
    }

    [Fact]
    public void Unkillable_leftover_does_not_block_the_shell_forever()
    {
        At(0, Leftover);
        Assert.Equal(ShellStep.EndOld, At(1.5, Leftover));
        Assert.Equal(ShellStep.EndOld, At(3.5, Leftover));
        Assert.Equal(ShellStep.StartShell, At(5.5, Leftover));
    }

    [Fact]
    public void Briefly_responding_shell_is_not_done()
    {
        At(0, Gone);
        At(1, Back);
        At(1.5, Gone);
        Assert.Equal(ShellStep.Wait, At(2.2, Back));
    }
}
