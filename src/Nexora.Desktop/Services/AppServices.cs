using System.Net.Http;
using System.Windows;
using Nexora.AI;
using Nexora.Core.Actions;
using Nexora.Data;
using Nexora.Security;
using Nexora.Transport;
using Nexora.Windows;

namespace Nexora.Desktop.Services;

public sealed class ConnectionState
{
    public bool IsConnected { get; private set; }
    public string? DeviceName { get; private set; }
    public string? Transport { get; private set; }
    public int? BatteryPercent { get; set; }
    public event Action? Changed;

    public void Set(bool connected, string? name, string? transport)
    {
        IsConnected = connected;
        DeviceName = name;
        Transport = transport;
        if (!connected) BatteryPercent = null;
        Changed?.Invoke();
    }

    public void RaiseChanged() => Changed?.Invoke();
}

public static class AppServices
{
    public static string RootDir { get; private set; } = "";
    public static string LocalName => Environment.MachineName;

    public static NexoraDatabase Db { get; private set; } = null!;
    public static ActionRepository Actions { get; private set; } = null!;
    public static PanelRepository Panels { get; private set; } = null!;
    public static HistoryRepository History { get; private set; } = null!;
    public static TrustedDeviceRepository Devices { get; private set; } = null!;
    public static AiHistoryRepository AiHistory { get; private set; } = null!;
    public static SettingsService Settings { get; private set; } = null!;
    public static DpapiSecretStore Secrets { get; private set; } = null!;
    public static DeviceKeyPair Keys { get; private set; } = null!;

    public static SessionHost Host { get; private set; } = null!;
    public static LanServer Lan { get; private set; } = null!;
    public static BleGattServer Ble { get; private set; } = null!;

    public static InputInjector Input { get; private set; } = null!;
    public static SystemControl Sys { get; private set; } = null!;
    public static AppLauncher Launcher { get; private set; } = null!;
    public static ActionExecutor Executor { get; private set; } = null!;
    public static MediaService Media { get; private set; } = null!;
    public static SystemStats Stats { get; private set; } = null!;

    public static DeepSeekClient AI { get; private set; } = null!;
    public static NotificationService Notifications { get; private set; } = null!;
    public static NotificationRepository NotificationLog { get; private set; } = null!;
    public static CommandRouter Router { get; private set; } = null!;
    public static WingetService Winget { get; private set; } = null!;
    public static AutoSwitchService AutoSwitch { get; private set; } = null!;
    public static ScriptAllowList ScriptAllow { get; private set; } = null!;
    public static HotkeyService Hotkeys { get; private set; } = null!;
    public static VoiceController Voice { get; private set; } = null!;
    public static UpdateService Updates { get; private set; } = null!;
    public static ConnectionState Connection { get; } = new();

    public static void Init()
    {
        RootDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Nexora");
        Directory.CreateDirectory(RootDir);

        Db = new NexoraDatabase(Path.Combine(RootDir, "nexora.db"));
        Actions = new ActionRepository(Db);
        Panels = new PanelRepository(Db);
        History = new HistoryRepository(Db);
        Devices = new TrustedDeviceRepository(Db);
        AiHistory = new AiHistoryRepository(Db);
        NotificationLog = new NotificationRepository(Db);
        Settings = new SettingsService(new SettingsRepository(Db));

        ScriptAllow = new ScriptAllowList();
        Secrets = new DpapiSecretStore(Path.Combine(RootDir, "secrets"));
        var stored = Secrets.Load("device-key");
        if (stored != null) Keys = DeviceKeyPair.ImportPrivate(stored);
        else
        {
            Keys = DeviceKeyPair.Generate();
            Secrets.Save("device-key", Keys.ExportPrivate());
        }

        Host = new SessionHost(new PeerOptions
        {
            Keys = Keys,
            LocalName = LocalName,
            IsTrusted = key => Devices.IsTrusted(key),
            ConfirmPairing = Dialogs.ConfirmPairingAsync
        });
        Host.Log += Log.Write;
        Host.DevicePaired += (name, key) => Devices.Add(new TrustedDevice { Name = name, PublicKey = key });

        Lan = new LanServer(Host, () => LocalName);
        Ble = new BleGattServer();
        Ble.ChannelAccepted += ch => _ = Host.HandleIncomingAsync(ch);

        Input = new InputInjector();
        Sys = new SystemControl();
        Launcher = new AppLauncher();
        Executor = new ActionExecutor(Input, Sys, Launcher, Dialogs.ConfirmActionAsync, path => ScriptAllow.IsAllowed(path));
        Executor.Completed += (name, ok, msg) =>
        {
            try { History.Add(name, ok, msg); } catch { }
            if (!ok) Log.Write($"Действие «{name}» не выполнено: {msg}");
        };
        Media = new MediaService();
        Stats = new SystemStats();

        AI = new DeepSeekClient(new HttpClient { Timeout = TimeSpan.FromSeconds(60) }, () =>
        {
            try { return Secrets.LoadText("deepseek-key"); } catch { return null; }
        });

        Notifications = new NotificationService(NotificationLog);
        Router = new CommandRouter();
        Winget = new WingetService();
        AutoSwitch = new AutoSwitchService();
        Hotkeys = new HotkeyService();
        Voice = new VoiceController();
        Updates = new UpdateService();
    }

    public static async Task StartNetworkAsync()
    {
        Lan.Start();
        await Ble.StartAsync();
        await Media.InitAsync();
        Router.StartBackground();
        Winget.StartUpdateChecker();
        AutoSwitch.Start();
        Notifications.StartDownloadWatcher();
        _ = Updates.AutoCheckAsync();
    }
}
