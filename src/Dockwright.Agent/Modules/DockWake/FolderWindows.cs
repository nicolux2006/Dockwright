using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Variant;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.Shell.Common;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Dockwright.Agent.Modules.DockWake;

/// <summary>Remembers open folder windows and opens them again. Tabs come back as separate windows.</summary>
static unsafe class FolderWindows
{
    static readonly Guid TopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");

    /// <summary>Parsing names, either file system paths or "::{guid}" for places like This PC.</summary>
    public static List<string> Capture()
    {
        var result = new List<string>();
        PInvoke.CoInitializeEx(null, COINIT.COINIT_APARTMENTTHREADED);
        IShellWindows* windows = null;
        try
        {
            Guid clsid = typeof(ShellWindows).GUID, iid = typeof(IShellWindows).GUID;
            if (PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_ALL, &iid, (void**)&windows).Failed) return result;
            var count = windows->Count;
            for (var i = 0; i < count; i++)
            {
                var index = new VARIANT();
                index.Anonymous.Anonymous.vt = VARENUM.VT_I4;
                index.Anonymous.Anonymous.Anonymous.lVal = i;
                IDispatch* window = null;
                // Throws for windows that closed in the meantime.
                try { window = windows->Item(index); } catch (COMException) { }
                if (window == null) continue;
                try { if (PathOf(window) is { } path) result.Add(path); }
                finally { window->Release(); }
            }
        }
        catch (Exception e) { Log.Write($"folder windows: {e.Message}"); }
        finally
        {
            if (windows != null) windows->Release();
            PInvoke.CoUninitialize();
        }
        return result;
    }

    public static void Reopen(List<string> folders)
    {
        if (folders.Count == 0) return;
        var open = Capture();
        foreach (var folder in folders)
        {
            // Explorer may have restored some itself.
            if (open.Remove(folder)) continue;
            fixed (char* p = folder.StartsWith("::", StringComparison.Ordinal) ? "shell:" + folder : folder)
            fixed (char* verb = "open")
                PInvoke.ShellExecute(HWND.Null, verb, p, null, null, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
        }
    }

    static string? PathOf(IDispatch* window)
    {
        Windows.Win32.System.Com.IServiceProvider* services = null;
        IShellBrowser* browser = null;
        IShellView* view = null;
        IFolderView* folderView = null;
        IPersistFolder2* folder = null;
        ITEMIDLIST* pidl = null;
        PWSTR name = default;
        try
        {
            Guid iidServices = typeof(Windows.Win32.System.Com.IServiceProvider).GUID, iidBrowser = typeof(IShellBrowser).GUID,
                iidFolderView = typeof(IFolderView).GUID, iidFolder = typeof(IPersistFolder2).GUID, service = TopLevelBrowser;
            if (window->QueryInterface(&iidServices, (void**)&services).Failed) return null;
            services->QueryService(&service, &iidBrowser, (void**)&browser);
            if (browser == null) return null;
            browser->QueryActiveShellView(&view);
            if (view == null || view->QueryInterface(&iidFolderView, (void**)&folderView).Failed) return null;
            folderView->GetFolder(&iidFolder, (void**)&folder);
            if (folder == null) return null;
            folder->GetCurFolder(&pidl);
            if (PInvoke.SHGetNameFromIDList(pidl, SIGDN.SIGDN_DESKTOPABSOLUTEPARSING, &name).Failed) return null;
            return name.ToString();
        }
        finally
        {
            if (name.Value != null) PInvoke.CoTaskMemFree(name.Value);
            if (pidl != null) PInvoke.CoTaskMemFree(pidl);
            if (folder != null) folder->Release();
            if (folderView != null) folderView->Release();
            if (view != null) view->Release();
            if (browser != null) browser->Release();
            if (services != null) services->Release();
        }
    }
}
