using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using SpotifyAPI.Web;
using Voxta.Abstractions.Chats.Sessions;
using Voxta.Model.Shared;
using Voxta.Modules.Spotify.Tools;

namespace Voxta.Modules.Spotify.Clients.Services;

public class SpotifyPlaybackMonitor(
    ISpotifyManager spotifyManager,
    IChatSessionChatAugmentationApi session,
    ILogger<SpotifyPlaybackMonitor> logger)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _playbackError;
    private bool _authorizationRequired;
    private string? _lastPublished;
    internal string ToolGuidance { get; init; } = "";
    public CurrentlyPlayingContext? PlaybackState { get; private set; }

    public async Task MonitorSpotifyPlayback(CancellationToken cancellationToken, bool initialRefresh = true)
    {
        try
        {
            if (initialRefresh) await RefreshAsync(cancellationToken);
            while (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(1000, cancellationToken);
                try { await RefreshAsync(cancellationToken); }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception ex) { logger.LogWarning(ex, "Spotify context refresh failed; monitoring will continue."); }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation("Spotify playback monitoring stopped by request.");
        }
    }

    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            try
            {
                PlaybackState = await spotifyManager.GetCurrentPlaybackState(cancellationToken);
                _playbackError = spotifyManager.LastUserVisibleError;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Spotify playback status refresh failed.");
                PlaybackState = null;
                _playbackError = "Spotify playback state could not be retrieved.";
            }
            _authorizationRequired = spotifyManager.IsAuthorizationRequired;
            if (_playbackError != null) PlaybackState = null;
            if (_authorizationRequired) PlaybackState = null;

            await PublishContextsAsync(cancellationToken);
        }
        finally { _gate.Release(); }
    }

    private async Task PublishContextsAsync(CancellationToken cancellationToken)
    {
        var contexts = BuildContextDefinitions(PlaybackState);
        var signature = System.Text.Json.JsonSerializer.Serialize(contexts);
        if (_lastPublished == signature) return;
        await session.SetContexts(VoxtaModule.ServiceName, contexts, cancellationToken);
        _lastPublished = signature;
    }

    private ContextDefinition[] BuildContextDefinitions(CurrentlyPlayingContext? playbackState)
    {
        var contexts = new List<ContextDefinition>();
        var isConnected = playbackState?.Device?.IsActive == true;

        AddContext(
            contexts,
            "status",
            "Spotify Status",
            _authorizationRequired
                ? _playbackError ?? "Spotify authorization is required."
                : _playbackError != null
                    ? "Spotify player status is unavailable. " + _playbackError
                : isConnected
                    ? playbackState?.IsPlaying == true ? "Spotify has an active player and is currently playing." : "Spotify has an active player and is currently paused."
                    : "Spotify has no active player, so all Spotify tools are temporarily unavailable. If the user requests Spotify playback or control, ask them to open Spotify on their preferred device, choose any track or playlist and start playback manually. Wait for the user to confirm playback has started. Explain that you can continue their original request once Spotify becomes available. Do not try searching or transferring devices to establish a connection. Player availability is checked automatically in the background; no status or connect tool needs to be called.");

        if (isConnected && playbackState?.Device != null)
        {
            if (!string.IsNullOrWhiteSpace(ToolGuidance))
                AddContext(contexts, "tool_guidance", "Spotify Tool Guidance", ToolGuidance);
            var device = playbackState.Device;
            AddContext(
                contexts,
                "device",
                "Spotify Active Device",
                $"Active Spotify device: {device.Name ?? "Unknown device"} ({device.Type ?? "unknown type"}).");

            if (device.VolumePercent.HasValue)
            {
                AddContext(
                    contexts,
                    "volume",
                    "Spotify Volume",
                    $"Spotify volume: {device.VolumePercent.Value}%.");
            }

            var repeatMode = playbackState.RepeatState?.Trim().ToLowerInvariant();
            if (repeatMode is "track" or "context" or "off")
            {
                var repeatText = repeatMode switch
                {
                    "track" => "track (repeating the current track; skipping next or previous will only restart the current track instead of changing songs, and queued tracks will not start automatically until repeat mode changes)",
                    "context" => "context (repeating the current album or playlist)",
                    _ => "off",
                };
                AddContext(
                    contexts,
                    "playback_modes",
                    "Spotify Playback Modes",
                    $"Spotify repeat mode: {repeatText}. Shuffle: {(playbackState.ShuffleState ? "on" : "off")}.");
            }
        }

        if (playbackState?.Item is FullTrack track)
        {
            var trackName = track.Name ?? "Unknown Track";
            var artistName = string.Join(", ", track.Artists.Select(a => a.Name));
            if (string.IsNullOrWhiteSpace(artistName))
                artistName = "Unknown Artist";

            AddContext(
                contexts,
                "currently_playing",
                "Spotify Currently Playing",
                $"Current Spotify track: {trackName} by {artistName}.");

            if (!string.IsNullOrWhiteSpace(track.Album?.Name))
            {
                var albumText = $"Current Spotify album: {track.Album.Name}.";
                if (!string.IsNullOrWhiteSpace(track.Album.ReleaseDate))
                    albumText += $" Released in {track.Album.ReleaseDate.Split('-')[0]}.";

                AddContext(contexts, "album", "Spotify Album", albumText);
            }
        }

        return contexts.ToArray();
    }

    private static void AddContext(List<ContextDefinition> contexts, string key, string name, string text)
    {
        contexts.Add(new ContextDefinition
        {
            Id = CreateStableContextId(key),
            Name = name,
            Text = text
        });
    }

    private static Guid CreateStableContextId(string key)
    {
        var bytes = MD5.HashData(Encoding.UTF8.GetBytes($"{VoxtaModule.ServiceName}.{key}"));
        return new Guid(bytes);
    }

}
