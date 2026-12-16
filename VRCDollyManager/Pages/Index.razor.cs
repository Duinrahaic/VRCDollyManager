using Blazicons;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using VRCDollyManager.Components;
using VRCDollyManager.Models;
using VRCDollyManager.Services;
using VRCDollyManager.Services.OSC;

namespace VRCDollyManager.Pages;

public partial class Index : ComponentBase, IDisposable
{
    private List<Dolly> _dollies = new();
    private string? _selectedName;
    private SidePanel? _panel = SidePanel.Dollies;
    private int _chainCount;
    private bool _delayIncPressed;
    private bool _delayDecPressed;

    private DirectorPanel Director { get; set; } = null!;
    private SelectionBar Selection { get; set; } = null!;
    private SettingsModal Settings { get; set; } = null!;

    private Dolly? SelectedDolly => FindDolly(_selectedName);

    private IEnumerable<string> KnownTags => _dollies.SelectMany(d => d.Tags).Distinct(StringComparer.OrdinalIgnoreCase);

    private string ConnectionLabel => OSC.IsConnected ? "VRChat is connected" : "VRChat isn't connected";

    private string? NowLoaded => OSC.IsConnected ? FindDolly(Player.LoadedName)?.GetDisplayName() : ConnectionLabel;

    protected override async Task OnInitializedAsync()
    {
        _dollies = await DollyService.GetAllDolliesAsync();
        DollyService.DollyChanged += OnDollyChanged;
        OSC.OnOscMessageReceived += OnOscMessageReceived;
        OSC.OnConnectionStateChanged += OnConnectionStateChanged;
        Hotkeys.Pressed += OnHotkeyPressed;
        Player.StateChanged += OnPlayerStateChanged;
    }

    private Dolly? FindDolly(string? name) => _dollies.FirstOrDefault(d => d.Name == name);

    private void TogglePanel(SidePanel panel) => _panel = _panel == panel ? null : panel;

    private string IsOpen(SidePanel panel) => _panel == panel ? "true" : "false";

    private string GetPanelClass(SidePanel panel) => _panel == panel ? "on" : "";

    private void OpenDollyMenu(Dolly dolly, MouseEventArgs e)
    {
        _selectedName = dolly.Name;
        Selection.OpenMenuAt(e.ClientX, e.ClientY);
    }

    private void OnPlayerStateChanged(object? sender, EventArgs e) => InvokeAsync(StateHasChanged);

    private void OnConnectionStateChanged(object? sender, OSCServiceConnectionEvent e) => InvokeAsync(StateHasChanged);

    private void OnHotkeyPressed(object? sender, HotkeyTarget target) => InvokeAsync(async () =>
    {
        await RunHotkeyAsync(target);
        StateHasChanged();
    });

    private async Task RunHotkeyAsync(HotkeyTarget target)
    {
        switch (target.Action)
        {
            case HotkeyAction.Relative:
                Player.Relative = !Player.Relative;
                return;
            case HotkeyAction.MoreDelay:
                Player.Delay++;
                return;
            case HotkeyAction.LessDelay:
                Player.Delay--;
                return;
            case HotkeyAction.Shuffle:
                ChainPlayer.ToggleShuffle();
                return;
            case HotkeyAction.Loop:
                ChainPlayer.CycleLoop();
                return;
            case HotkeyAction.LookAtMe:
                await Director.ToggleLookAtMe();
                return;
        }

        if (!OSC.IsConnected)
        {
            Notifications.ShowNotification("VRChat isn't connected", Lucide.CircleAlert, NotificationType.Error);
            return;
        }

        switch (target.Action)
        {
            case HotkeyAction.Play:
                Player.Play();
                break;
            case HotkeyAction.Stop:
                Stop();
                break;
            case HotkeyAction.Load when SelectedDolly is { } dolly:
                await LoadDolly(dolly);
                break;
            case HotkeyAction.PlayChain:
                await Director.TogglePlayAsync();
                break;
            case HotkeyAction.Previous:
                ChainPlayer.Previous();
                break;
            case HotkeyAction.Next:
                ChainPlayer.Next();
                break;
            case HotkeyAction.PlayDolly when FindDolly(target.Dolly) is { } dolly:
                await ChainPlayer.StopAsync();
                await Player.LoadAndPlayAsync(dolly);
                break;
        }
    }

    private void OnOscMessageReceived(object? sender, OscSubscriptionEvent e)
    {
        if (e.Message.Address.Contains("VDM"))
        {
            if (e.Message.Address.Contains("VDM_Delay_Inc"))
            {
                if (e.Message.Arguments[0] is bool value)
                {
                    if (value && !_delayIncPressed)
                        Player.Delay++;

                    _delayIncPressed = value;
                }
            }
            else if (e.Message.Address.Contains("VDM_Delay_Dec"))
            {
                if (e.Message.Arguments[0] is bool value)
                {
                    if (value && !_delayDecPressed)
                        Player.Delay--;

                    _delayDecPressed = value;
                }
            }
            else if (e.Message.Address.Contains("VDM_Play"))
            {
                Player.Play();
            }
            else if (e.Message.Address.Contains("VDM_Stop"))
            {
                Stop();
            }
        }
    }

    private void Stop()
    {
        ChainPlayer.Stop();
        Player.Stop();
    }

    private Task LoadDolly(Dolly dolly) => Player.ImportAsync(dolly);

    private async Task RefreshAsync()
    {
        await DollyService.SyncFileSystemWithDatabaseAsync();
        _dollies = await DollyService.GetAllDolliesAsync();
    }

    private void OnDollyChanged(object? sender, DollyChangedEventArgs e) => InvokeAsync(async () =>
    {
        if (e.ChangeType == DollyChangeType.Deleted)
            Hotkeys.ClearHotkey(new HotkeyTarget(HotkeyAction.PlayDolly, e.FileName));

        await RefreshAsync();
        StateHasChanged();
    });

    public void Dispose()
    {
        Hotkeys.Pressed -= OnHotkeyPressed;
        Player.StateChanged -= OnPlayerStateChanged;
        DollyService.DollyChanged -= OnDollyChanged;
        OSC.OnOscMessageReceived -= OnOscMessageReceived;
        OSC.OnConnectionStateChanged -= OnConnectionStateChanged;
    }
}
