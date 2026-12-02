using System.Collections.Concurrent;
using Nexora.Transport;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Storage.Streams;

namespace Nexora.Windows;

/// <summary>
/// ПК как BLE-периферия (GATT-сервер): телефон находит службу NEXORA, подписывается на TX и пишет в RX.
/// Работает только если Bluetooth-адаптер поддерживает режим периферии.
/// </summary>
public sealed class BleGattServer : IAsyncDisposable
{
    public static readonly Guid ServiceUuid = new("a7c10001-4e58-4f52-8a00-6e65786f7261");
    public static readonly Guid RxUuid = new("a7c10002-4e58-4f52-8a00-6e65786f7261");
    public static readonly Guid TxUuid = new("a7c10003-4e58-4f52-8a00-6e65786f7261");

    private readonly object _gate = new();
    private readonly ConcurrentDictionary<string, BleFrameChannel> _channels = new();
    private GattServiceProvider? _provider;
    private GattLocalCharacteristic? _tx;

    public event Action<IFrameChannel>? ChannelAccepted;
    public string Status { get; private set; } = "Bluetooth LE не запущен";
    public bool IsRunning { get; private set; }

    public async Task<bool> StartAsync()
    {
        try
        {
            var adapter = await BluetoothAdapter.GetDefaultAsync();
            if (adapter == null) { Status = "Bluetooth-адаптер не найден"; return false; }
            if (!adapter.IsPeripheralRoleSupported)
            {
                Status = "Адаптер не поддерживает режим периферии (BLE). Используйте подключение по Wi-Fi.";
                return false;
            }

            var created = await GattServiceProvider.CreateAsync(ServiceUuid);
            if (created.Error != BluetoothError.Success)
            {
                Status = "Не удалось создать BLE-службу: " + created.Error;
                return false;
            }
            _provider = created.ServiceProvider;

            var rxParams = new GattLocalCharacteristicParameters
            {
                CharacteristicProperties = GattCharacteristicProperties.Write | GattCharacteristicProperties.WriteWithoutResponse,
                WriteProtectionLevel = GattProtectionLevel.Plain,
                UserDescription = "NEXORA RX"
            };
            var rx = await _provider.Service.CreateCharacteristicAsync(RxUuid, rxParams);
            if (rx.Error != BluetoothError.Success) { Status = "Не удалось создать RX: " + rx.Error; return false; }
            rx.Characteristic.WriteRequested += OnWriteRequested;

            var txParams = new GattLocalCharacteristicParameters
            {
                CharacteristicProperties = GattCharacteristicProperties.Notify,
                UserDescription = "NEXORA TX"
            };
            var tx = await _provider.Service.CreateCharacteristicAsync(TxUuid, txParams);
            if (tx.Error != BluetoothError.Success) { Status = "Не удалось создать TX: " + tx.Error; return false; }
            _tx = tx.Characteristic;

            _provider.StartAdvertising(new GattServiceProviderAdvertisingParameters
            {
                IsConnectable = true,
                IsDiscoverable = true
            });

            IsRunning = true;
            Status = "Bluetooth LE: ожидает подключения телефона";
            return true;
        }
        catch (Exception ex)
        {
            Status = "Ошибка Bluetooth: " + ex.Message;
            return false;
        }
    }

    private async void OnWriteRequested(GattLocalCharacteristic sender, GattWriteRequestedEventArgs args)
    {
        using var deferral = args.GetDeferral();
        try
        {
            var request = await args.GetRequestAsync();
            if (request == null) return;

            var data = new byte[request.Value.Length];
            DataReader.FromBuffer(request.Value).ReadBytes(data);
            if (request.Option == GattWriteOption.WriteWithResponse) request.Respond();

            var id = args.Session.DeviceId.Id;
            BleFrameChannel channel;
            bool isNew = false;
            lock (_gate)
            {
                if (!_channels.TryGetValue(id, out channel!))
                {
                    channel = CreateChannel(args.Session);
                    _channels[id] = channel;
                    isNew = true;
                }
            }
            if (isNew) ChannelAccepted?.Invoke(channel);
            channel.OnChunkReceived(data);
        }
        catch { /* единичный сбой записи не должен ронять сервер */ }
    }

    private BleFrameChannel CreateChannel(GattSession session)
    {
        var id = session.DeviceId.Id;
        var channel = new BleFrameChannel("Bluetooth LE", (chunk, _) => NotifyAsync(id, chunk), () => ChunkSize(id));
        session.MaintainConnection = true;
        session.SessionStatusChanged += (s, e) =>
        {
            if (e.Status == GattSessionStatus.Closed)
            {
                channel.Complete();
                _channels.TryRemove(id, out _);
            }
        };
        return channel;
    }

    private GattSubscribedClient? Client(string id) =>
        _tx?.SubscribedClients.FirstOrDefault(c => c.Session.DeviceId.Id == id);

    private int ChunkSize(string id) => Client(id) is { } c ? (int)c.MaxNotificationSize : 20;

    private async Task NotifyAsync(string id, byte[] chunk)
    {
        var tx = _tx ?? throw new IOException("BLE не готов.");
        for (int attempt = 0; attempt < 6; attempt++)
        {
            var client = Client(id) ?? throw new IOException("Телефон не подписан на уведомления BLE.");
            var writer = new DataWriter();
            writer.WriteBytes(chunk);
            var result = await tx.NotifyValueAsync(writer.DetachBuffer(), client);
            if (result.Status == GattCommunicationStatus.Success) return;
            await Task.Delay(30);
        }
        throw new IOException("Не удалось отправить данные по BLE.");
    }

    public ValueTask DisposeAsync()
    {
        try { _provider?.StopAdvertising(); } catch { }
        foreach (var c in _channels.Values) c.Complete();
        _channels.Clear();
        IsRunning = false;
        return ValueTask.CompletedTask;
    }
}
