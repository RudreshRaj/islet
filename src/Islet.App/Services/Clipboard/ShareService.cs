using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Win32.Foundation;

namespace Islet.App.Services;

// Opens the Windows share sheet for one file or folder. Desktop windows reach it through IDataTransferManagerInterop:
// the manager for our window raises DataRequested when the sheet opens, and the item is filled in then.
internal static class ShareService
{
    private static readonly HashSet<nint> Hooked = [];
    private static string? s_path;
    private static Action? s_failed;

    public static void Share(HWND hwnd, string path, Action failed)
    {
        s_path = path;
        s_failed = failed;
        try
        {
            if (Hooked.Add(hwnd))
                DataTransferManagerInterop.GetForWindow(hwnd).DataRequested += OnDataRequested;
            DataTransferManagerInterop.ShowShareUIForWindow(hwnd);
        }
        catch (COMException e)
        {
            CrashLog.Write("share", e.Message);
            failed();
        }
    }

    private static async void OnDataRequested(DataTransferManager sender, DataRequestedEventArgs args)
    {
        var deferral = args.Request.GetDeferral();
        try
        {
            if (s_path is not { } path)
                return;
            IStorageItem item = Directory.Exists(path)
                ? await StorageFolder.GetFolderFromPathAsync(path)
                : await StorageFile.GetFileFromPathAsync(path);
            args.Request.Data.Properties.Title = Path.GetFileName(path);
            args.Request.Data.SetStorageItems([item]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException or ArgumentException)
        {
            CrashLog.Write("share", e.Message);
            args.Request.FailWithDisplayText(e.Message);
            s_failed?.Invoke();
        }
        finally
        {
            deferral.Complete();
        }
    }
}
