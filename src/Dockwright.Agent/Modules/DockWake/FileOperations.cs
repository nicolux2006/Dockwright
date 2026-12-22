using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;

namespace Dockwright.Agent.Modules.DockWake;

/// <summary>
/// Explorer has no API to ask for running copies. Its progress window is the only sign; it appears
/// about a second after an operation starts.
/// </summary>
static unsafe class FileOperations
{
    const string ProgressWindowClass = "OperationStatusWindow";
    static HWINEVENTHOOK _hook;
    static Action? _finished;

    public static bool Running()
    {
        var found = false;
        PInvoke.EnumWindows(&Visit, (LPARAM)(nint)(&found));
        return found;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static BOOL Visit(HWND window, LPARAM result)
    {
        var name = stackalloc char[64];
        var length = PInvoke.GetClassName(window, name, 64);
        if (!new ReadOnlySpan<char>(name, length).SequenceEqual(ProgressWindowClass)) return true;
        *(bool*)result.Value = true;
        return false;
    }

    /// <summary>Calls back once, on this thread, when no progress window is left. Event based.</summary>
    public static void NotifyWhenFinished(Action finished)
    {
        StopWatching();
        _finished = finished;
        _hook = PInvoke.SetWinEventHook(PInvoke.EVENT_OBJECT_DESTROY, PInvoke.EVENT_OBJECT_DESTROY, HMODULE.Null, &OnEvent, 0, 0, PInvoke.WINEVENT_OUTOFCONTEXT);
        Check();
    }

    public static void StopWatching()
    {
        if (!_hook.IsNull) PInvoke.UnhookWinEvent(_hook);
        (_hook, _finished) = (default, null);
    }

    static void Check()
    {
        if (_finished is not { } finished || Running()) return;
        StopWatching();
        finished();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static void OnEvent(HWINEVENTHOOK hook, uint e, HWND window, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0) return;
        try { Check(); }
        catch (Exception x) { Log.Write($"file operation watch: {x}"); }
    }
}
