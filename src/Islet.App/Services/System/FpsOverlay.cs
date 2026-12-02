using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Islet.App.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Islet.App.Services;

// A small click-through counter in the top-left corner while the foreground app presents frames.
// Shows over windowed and borderless games; exclusive full-screen games draw over everything.
internal sealed class FpsOverlay
{
    private System.Windows.Window? _window;
    private TextBlock? _text;

    public void Show(FpsReading? reading) => WpfHost.Dispatcher.BeginInvoke(() =>
    {
        if (reading is not { } r)
        {
            _window?.Hide();
            return;
        }
        Ensure();
        _text!.Text = $"{r.Fps} fps";
        if (!_window!.IsVisible)
            _window.Show();
    });

    public void Close() => WpfHost.Dispatcher.BeginInvoke(() =>
    {
        _window?.Close();
        _window = null;
    });

    private void Ensure()
    {
        if (_window is not null)
            return;
        _text = new TextBlock
        {
            Foreground = new SolidColorBrush(Color.FromRgb(0x5E, 0xE0, 0xA8)),
            FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"),
            FontWeight = FontWeights.SemiBold,
            FontSize = 13,
        };
        _window = new System.Windows.Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = true,
            SizeToContent = SizeToContent.WidthAndHeight,
            Left = SystemParameters.WorkArea.Left + 12,
            Top = SystemParameters.WorkArea.Top + 12,
            Content = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xB3, 0x10, 0x10, 0x14)),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(9, 4, 9, 5),
                Child = _text,
            },
        };
        var hwnd = new HWND(new WindowInteropHelper(_window).EnsureHandle());
        var style = PInvoke.GetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        PInvoke.SetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE,
            style | (nint)(WINDOW_EX_STYLE.WS_EX_TRANSPARENT | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOACTIVATE));
    }
}
