using Windows.Media.Control;

namespace Nexora.Windows;

public sealed record MediaInfo(string Title, string Artist, string App, bool Playing, string? CoverBase64);

/// <summary>Управление медиаплеерами Windows (системный механизм GSMTC: Spotify, браузеры, Groove и др.).</summary>
public sealed class MediaService
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _hooked;

    public event Action? Changed;
    public bool IsAvailable => _manager != null;

    public async Task InitAsync()
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += OnChanged;
            Hook();
        }
        catch { _manager = null; }
    }

    private void OnChanged(object? sender, object? args)
    {
        Hook();
        Changed?.Invoke();
    }

    private void Hook()
    {
        var s = _manager?.GetCurrentSession();
        if (ReferenceEquals(s, _hooked)) return;
        if (_hooked != null)
        {
            _hooked.MediaPropertiesChanged -= OnChanged;
            _hooked.PlaybackInfoChanged -= OnChanged;
        }
        _hooked = s;
        if (s != null)
        {
            s.MediaPropertiesChanged += OnChanged;
            s.PlaybackInfoChanged += OnChanged;
        }
    }

    public async Task<MediaInfo?> GetCurrentAsync()
    {
        var s = _manager?.GetCurrentSession();
        if (s == null) return null;
        try
        {
            var props = await s.TryGetMediaPropertiesAsync();
            var playback = s.GetPlaybackInfo();
            string? cover = null;
            if (props.Thumbnail != null)
            {
                try
                {
                    using var stream = await props.Thumbnail.OpenReadAsync();
                    using var net = stream.AsStreamForRead();
                    using var ms = new MemoryStream();
                    await net.CopyToAsync(ms);
                    if (ms.Length is > 0 and < 200_000) cover = Convert.ToBase64String(ms.ToArray());
                }
                catch { /* обложка необязательна */ }
            }
            return new MediaInfo(props.Title ?? "", props.Artist ?? "", s.SourceAppUserModelId ?? "",
                playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing, cover);
        }
        catch { return null; }
    }

    public async Task<bool> TogglePlayPauseAsync() => _manager?.GetCurrentSession() is { } s && await s.TryTogglePlayPauseAsync();
    public async Task<bool> NextAsync() => _manager?.GetCurrentSession() is { } s && await s.TrySkipNextAsync();
    public async Task<bool> PreviousAsync() => _manager?.GetCurrentSession() is { } s && await s.TrySkipPreviousAsync();
}
