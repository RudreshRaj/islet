using System.Diagnostics;
using System.Runtime.InteropServices;
using Islet.Core.Controls;
using Windows.Devices.Radios;
using Windows.Networking.Connectivity;
using Windows.Win32;

namespace Islet.App.Services;

internal sealed partial class QuickControlsService(Action<Action> post, Action onChanged) : IDisposable
{
    // Windows 11 power-mode slider ("overlay") schemes.
    private static readonly Guid Efficiency = new("961cc777-2547-4f9d-8174-7d86181b8a7a");
    private static readonly Guid Balanced = Guid.Empty;
    private static readonly Guid Performance = new("ded574b5-45a0-4f42-8737-46345c09c238");

    private Radio? _wifi;
    private Radio? _bluetooth;

    public ControlsState State { get; private set; } = new();

    public async Task StartAsync()
    {
        try
        {
            if (await Radio.RequestAccessAsync() == RadioAccessStatus.Allowed)
            {
                var radios = await Radio.GetRadiosAsync();
                _wifi = radios.FirstOrDefault(r => r.Kind == RadioKind.WiFi);
                _bluetooth = radios.FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);
                foreach (var radio in new[] { _wifi, _bluetooth })
                {
                    if (radio is not null)
                        radio.StateChanged += OnRadioChanged;
                }
            }
        }
        catch (COMException)
        {
            // Radio APIs are missing on some editions and VMs; those tiles show as unavailable.
        }
        NetworkInformation.NetworkStatusChanged += OnNetworkChanged;
        post(Refresh);
    }

    public void Refresh()
    {
        State = new ControlsState(
            WifiOn: _wifi is null ? null : _wifi.State == RadioState.On,
            BluetoothOn: _bluetooth is null ? null : _bluetooth.State == RadioState.On,
            Power: ReadPowerMode(),
            Network: NetworkName());
        onChanged();
    }

    public async Task ToggleRadioAsync(QuickTile tile)
    {
        var radio = tile == QuickTile.Wifi ? _wifi : _bluetooth;
        if (radio is null)
            return;
        try
        {
            await radio.SetStateAsync(radio.State == RadioState.On ? RadioState.Off : RadioState.On);
        }
        catch (COMException)
        {
            // Airplane mode or policy can refuse the change; the tile simply stays as it is.
        }
        post(Refresh);
    }

    public void CyclePowerMode()
    {
        if (State.Power is not { } mode)
            return;
        var next = ControlsState.Next(mode) switch
        {
            PowerMode.Efficiency => Efficiency,
            PowerMode.Performance => Performance,
            _ => Balanced,
        };
        PowerSetActiveOverlayScheme(in next);
        Refresh();
    }

    public static void OpenNightLightSettings() =>
        Process.Start(new ProcessStartInfo("ms-settings:nightlight") { UseShellExecute = true });

    public static void Lock() => PInvoke.LockWorkStation();

    public static void Sleep() => SetSuspendState(false, false, false);

    public void Dispose()
    {
        NetworkInformation.NetworkStatusChanged -= OnNetworkChanged;
        foreach (var radio in new[] { _wifi, _bluetooth })
        {
            if (radio is not null)
                radio.StateChanged -= OnRadioChanged;
        }
    }

    private void OnRadioChanged(Radio sender, object args) => post(Refresh);

    private void OnNetworkChanged(object sender) => post(Refresh);

    private static PowerMode? ReadPowerMode()
    {
        // Fails when a non-Balanced power plan is active: the slider doesn't exist then.
        if (PowerGetEffectiveOverlayScheme(out var scheme) != 0)
            return null;
        if (scheme == Efficiency)
            return PowerMode.Efficiency;
        return scheme == Performance ? PowerMode.Performance : PowerMode.Balanced;
    }

    private static string? NetworkName()
    {
        try
        {
            return NetworkInformation.GetInternetConnectionProfile()?.ProfileName;
        }
        catch (COMException)
        {
            return null;
        }
    }

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerGetEffectiveOverlayScheme(out Guid overlaySchemeGuid);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerSetActiveOverlayScheme(in Guid overlaySchemeGuid);

    [LibraryImport("powrprof.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool SetSuspendState([MarshalAs(UnmanagedType.U1)] bool hibernate, [MarshalAs(UnmanagedType.U1)] bool force, [MarshalAs(UnmanagedType.U1)] bool wakeupEventsDisabled);
}
