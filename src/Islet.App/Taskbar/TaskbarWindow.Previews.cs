using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using ManagedShell.WindowsTasks;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;

namespace Islet.App.Taskbar;

// Hovering a running app shows live previews of its windows (DWM thumbnails drawn into the flyout's own window).
internal sealed partial class TaskbarWindow
{
    private const double SlotWidth = 208;
    private const double SlotHeight = 124;

    private readonly List<nint> _thumbnails = [];
    private DispatcherTimer? _previewOpen;
    private DispatcherTimer? _previewClose;
    private TaskButton? _previewFor;
    private FrameworkElement? _previewAnchor;

    private void InitPreviews()
    {
        _previewOpen = new DispatcherTimer(TimeSpan.FromMilliseconds(450), DispatcherPriority.Input, (_, _) => OpenPreview(), Dispatcher) { IsEnabled = false };
        _previewClose = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Input, (_, _) => ClosePreview(), Dispatcher) { IsEnabled = false };
        Previews.Closed += (_, _) => ReleaseThumbnails();
        PreviewCard.MouseEnter += (_, _) => _previewClose?.Stop();
        PreviewCard.MouseLeave += (_, _) => _previewClose?.Start();
    }

    private void OnTaskEnter(object sender, MouseEventArgs e)
    {
        if (ButtonOf(sender) is not { Entry.IsRunning: true } button || AnyFlyoutOpen && !Previews.IsOpen)
            return;
        _previewClose?.Stop();
        _previewFor = button;
        _previewAnchor = (FrameworkElement)sender;
        if (Previews.IsOpen)
            OpenPreview();
        else
            _previewOpen?.Start();
    }

    private void OnTaskLeave(object sender, MouseEventArgs e)
    {
        _previewOpen?.Stop();
        if (Previews.IsOpen)
            _previewClose?.Start();
    }

    private void ClosePreview()
    {
        _previewOpen?.Stop();
        _previewClose?.Stop();
        Previews.IsOpen = false;
    }

    private void OpenPreview()
    {
        _previewOpen?.Stop();
        if (_previewFor is not { } button || _previewAnchor is null)
            return;
        var windows = button.Entry.Windows.Select(w => FindWindow(w.Handle)).OfType<ApplicationWindow>().Take(4).ToList();
        if (windows.Count == 0)
            return;
        ReleaseThumbnails();
        PreviewList.ItemsSource = windows;
        Previews.PlacementTarget = _previewAnchor;
        Previews.IsOpen = true;
        Dispatcher.BeginInvoke(() =>
        {
            CenterOver(Previews);
            Dispatcher.BeginInvoke(AttachThumbnails, DispatcherPriority.Loaded);
        }, DispatcherPriority.Loaded);
    }

    private unsafe void AttachThumbnails()
    {
        if (!Previews.IsOpen || PresentationSource.FromVisual(PreviewCard) is not HwndSource source)
            return;
        ReleaseThumbnails();
        var destination = new HWND(source.Handle);
        var scale = source.CompositionTarget.TransformToDevice.M11;
        var slots = FindSlots(PreviewList).ToList();
        foreach (var slot in slots)
        {
            if (slot.DataContext is not ApplicationWindow window)
                continue;
            if (PInvoke.DwmRegisterThumbnail(destination, new HWND(window.Handle), out var thumbnail).Failed)
                continue;
            _thumbnails.Add(thumbnail);
            PInvoke.DwmQueryThumbnailSourceSize(thumbnail, out var size);
            var origin = slot.TransformToAncestor(source.RootVisual).Transform(new Point(0, 0));
            var (w, h) = Fit(size.cx, size.cy, SlotWidth * scale, SlotHeight * scale);
            var left = (int)(origin.X * scale + (SlotWidth * scale - w) / 2);
            var top = (int)(origin.Y * scale + (SlotHeight * scale - h) / 2);
            var properties = new DWM_THUMBNAIL_PROPERTIES
            {
                dwFlags = 0x1 | 0x4 | 0x8 | 0x10,
                rcDestination = new RECT(left, top, left + (int)w, top + (int)h),
                opacity = 255,
                fVisible = true,
                fSourceClientAreaOnly = false,
            };
            PInvoke.DwmUpdateThumbnailProperties(thumbnail, in properties);
        }
    }

    private static (double W, double H) Fit(int sourceWidth, int sourceHeight, double maxWidth, double maxHeight)
    {
        if (sourceWidth <= 0 || sourceHeight <= 0)
            return (maxWidth, maxHeight);
        var scale = Math.Min(maxWidth / sourceWidth, maxHeight / sourceHeight);
        return (sourceWidth * scale, sourceHeight * scale);
    }

    private static IEnumerable<FrameworkElement> FindSlots(DependencyObject parent)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is FrameworkElement { Tag: "slot" } slot)
                yield return slot;
            foreach (var nested in FindSlots(child))
                yield return nested;
        }
    }

    private void ReleaseThumbnails()
    {
        foreach (var thumbnail in _thumbnails)
            PInvoke.DwmUnregisterThumbnail(thumbnail);
        _thumbnails.Clear();
    }

    private void OnPreviewClick(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is ApplicationWindow window)
        {
            ClosePreview();
            window.BringToFront();
        }
    }

    private void OnPreviewClose(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is ApplicationWindow window)
        {
            window.Close();
            ClosePreview();
        }
        e.Handled = true;
    }
}
