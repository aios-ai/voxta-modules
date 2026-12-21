using System.Net;
using Microsoft.AspNetCore.Http;

namespace Voxta.Modules.Spotify.Configuration;

internal enum SpotifyServerAddressIssue
{
    None,
    Localhost,
    RemoteHttp,
    UnsupportedScheme,
}

internal sealed record SpotifyServerCallbacks(
    string DesktopCallback,
    string BrowserCallback,
    string? CurrentOrigin,
    string? SuggestedLocalOrigin,
    bool IsDetectedFromRequest,
    SpotifyServerAddressIssue AddressIssue);

internal static class SpotifyRedirectUri
{
    public const string VoxtaCallbackPath = "/auth/modules/callback";
    public const string VoxtaDefault = "http://127.0.0.1:5384/auth/modules/callback";
    public const string DesktopCallbackPath = "/oauth-native-bounce.html";
    public const string DesktopDefault = "http://127.0.0.1:5384/oauth-native-bounce.html";

    public static SpotifyServerCallbacks Describe(HttpRequest? request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Scheme) || !request.Host.HasValue ||
            !Uri.TryCreate($"{request.Scheme}://{request.Host}/", UriKind.Absolute, out var originUri))
        {
            return new(DesktopDefault, VoxtaDefault, null, null, false, SpotifyServerAddressIssue.None);
        }

        var currentOrigin = OriginWithoutUserInfo(originUri);
        if (originUri.Scheme == "https" || (originUri.Scheme == "http" && IsLoopbackIp(originUri)))
        {
            return new(currentOrigin + DesktopCallbackPath, currentOrigin + VoxtaCallbackPath,
                currentOrigin, null, true, SpotifyServerAddressIssue.None);
        }

        if (originUri.Scheme == "http")
        {
            var localOrigin = LoopbackOrigin(originUri);
            var issue = IsLocalhost(originUri)
                ? SpotifyServerAddressIssue.Localhost
                : SpotifyServerAddressIssue.RemoteHttp;
            return new(localOrigin + DesktopCallbackPath, localOrigin + VoxtaCallbackPath,
                currentOrigin, localOrigin, true, issue);
        }

        return new(DesktopDefault, VoxtaDefault, currentOrigin, null, true, SpotifyServerAddressIssue.UnsupportedScheme);
    }

    public static string? GetError(Uri uri)
    {
        if (!uri.IsAbsoluteUri)
        {
            return "Voxta provided an invalid Spotify sign-in callback URL. Open Voxta over HTTPS, or locally at http://127.0.0.1:<port> (not localhost), and click Sign in again.";
        }

        var currentOrigin = OriginWithoutUserInfo(uri);
        if (uri.Scheme == "http")
        {
            if (IsLocalhost(uri))
            {
                var localOrigin = LoopbackOrigin(uri);
                return $"Spotify does not allow 'localhost' for sign-in (Voxta is currently open at {currentOrigin}, callback {uri.AbsoluteUri}). " +
                       $"Open Voxta at {localOrigin} instead, make sure {localOrigin}{DesktopCallbackPath} (desktop app) and " +
                       $"{localOrigin}{VoxtaCallbackPath} (web browser) are added under Redirect URIs in your Spotify Developer Dashboard, then click Sign in again.";
            }

            if (!IsLoopbackIp(uri))
            {
                var localOrigin = LoopbackOrigin(uri);
                return $"Spotify does not allow plain HTTP sign-in from {currentOrigin} (callback {uri.AbsoluteUri}). " +
                       "Spotify only allows plain HTTP on 127.0.0.1 or [::1]; remote or LAN addresses must use HTTPS. " +
                       $"Either open Voxta on the server machine at {localOrigin} or access Voxta over HTTPS, " +
                       $"add the matching Redirect URIs ({DesktopCallbackPath} for desktop app and {VoxtaCallbackPath} for web browser) in your Spotify Developer Dashboard, then click Sign in again.";
            }
        }
        else if (uri.Scheme != "https")
        {
            return $"Spotify sign-in requires HTTPS, or HTTP on 127.0.0.1 or [::1] for local access (Voxta sent {uri.AbsoluteUri}). Open Voxta using a supported address and click Sign in again.";
        }

        if (uri.AbsolutePath is not (VoxtaCallbackPath or DesktopCallbackPath) ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) || !string.IsNullOrEmpty(uri.UserInfo))
        {
            var sanitized = !string.IsNullOrEmpty(uri.UserInfo)
                ? $"{currentOrigin}{uri.PathAndQuery}{uri.Fragment} (contains unexpected user info)"
                : uri.AbsoluteUri;
            return $"Voxta sent an unexpected Spotify sign-in callback URL ({sanitized}). " +
                   $"Expected {currentOrigin}{DesktopCallbackPath} (desktop app) or {currentOrigin}{VoxtaCallbackPath} (web browser) with no extra query parameters.";
        }

        return null;
    }

    private static bool IsLocalhost(Uri uri) =>
        string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase);

    private static bool IsLoopbackIp(Uri uri) =>
        IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip) && IPAddress.IsLoopback(ip);

    private static string LoopbackOrigin(Uri uri) =>
        uri.IsDefaultPort ? "http://127.0.0.1" : $"http://127.0.0.1:{uri.Port}";

    private static string OriginWithoutUserInfo(Uri uri) =>
        uri.IsDefaultPort ? $"{uri.Scheme}://{uri.Host}" : $"{uri.Scheme}://{uri.Host}:{uri.Port}";
}
