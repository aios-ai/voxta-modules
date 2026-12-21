using Microsoft.AspNetCore.Http;
using Voxta.Abstractions.Services.Agents;
using Voxta.Modules.Spotify.Tools;
using Voxta.Abstractions.Registration;
using Voxta.Abstractions.Security;
using Voxta.Model.Shared.Forms;
using Voxta.Model.ApiMessages.Requests;
using Voxta.Model.ApiMessages.Responses;
using Voxta.Abstractions.Repositories;
using Voxta.Modules.Tools;

namespace Voxta.Modules.Spotify.Configuration;

public class ModuleConfigurationProvider(
    IUnitOfWorkFactory unitOfWorkFactory,
    SpotifyOAuthFlows flows,
    IHttpContextAccessor? requestContext = null) : ModuleConfigurationProviderBase, IModuleConfigurationProvider
{
    public static readonly FormInvokeActionField Reauthenticate = new()
    {
        Name = "ReauthenticateSpotify",
        Label = "Spotify Authorization Recovery",
        ButtonText = "Re-authenticate",
        Text = "If Spotify authorization fails, clear the saved authorization here. Then reopen settings and sign in using Spotify Account. Your Client ID and Client Secret are kept. Restart active chats after signing in.",
    };

    public override async Task<FormInvokeActionResponse> InvokeAction(IAuthenticationContext auth, Guid moduleId,
        StaticSettingsSource settings, FormInvokeActionRequest request, CancellationToken cancellationToken)
    {
        if (request.FieldName != Reauthenticate.Name)
            throw new NotSupportedException("Unknown Spotify settings action.");
        await ModuleAuthorizationReset.ClearAsync(unitOfWorkFactory, auth.UserId, moduleId,
            VoxtaModule.ServiceName, SpotifyAccount.Name, cancellationToken);
        flows.Cancel(auth.UserId, moduleId);
        return new() { Text = "Spotify authorization cleared. Reopen these settings, then click **Sign in** under **Spotify Account** to authorize again. Restart active chats after signing in." };
    }
    public static string[] FieldsRequiringReload => [ClientId.Name, ClientSecret.Name, SpotifyAccount.Name, "Tools", "SpotifyTools", "SpotifyToolsWithArguments", SpotifyToolsSettings.CardsFieldName, ModuleToolChatStyles.FieldName, SpeechDuckingMode.Name, SpeechDuckingVolumePercent.Name, SpeechDuckingReductionPercent.Name, SpecialPlaylists.Name];
    public static readonly FormAuthorizeField SpotifyAccount = new()
    {
        Name = "SpotifyAccount",
        Label = "Spotify Account",
        Method = AuthorizationMethod.OAuth2,
        Text = "Save your Client ID and Client Secret first, then click Sign in here to connect your Spotify account.",
    };

    public static readonly FormTextField ClientId = new()
    {
        Name = "ClientId",
        Label = "Client ID",
        Required = true,
        //language=markdown
        Text = "Get your Client ID from your Spotify Developer Dashboard at [developer.spotify.com](https://developer.spotify.com/dashboard/).",
    };

    public static readonly FormPasswordField ClientSecret = new()
    {
        Name = "ClientSecret",
        Label = "Client Secret",
        Required = true,
        //language=markdown
        Text = "Get your Client Secret from your Spotify Developer Dashboard at [developer.spotify.com](https://developer.spotify.com/dashboard/).",
    };

    public static readonly FormChoicesField SpeechDuckingMode = new()
    {
        Name = "SpeechDuckingMode",
        Label = "Speech Ducking Mode",
        Choices =
        [
            new FormChoice { Value = "fixed", Label = "Fixed volume limit" },
            new FormChoice { Value = "relative", Label = "Reduce current volume by a percentage" },
        ],
        DefaultValue = "fixed",
        Text = "Temporarily lower Spotify during speech or transcription, then restore it. Neither mode raises a quieter player.",
    };

    public static readonly FormIntSliderField SpeechDuckingReductionPercent = new()
    {
        Name = "SpeechDuckingReductionPercent",
        Label = "Speech Ducking Reduction (%)",
        Text = "Used in percentage reduction mode. 25 reduces a volume of 60% to 45%. Set to 0 to disable ducking in this mode.",
        Min = 0, Max = 100, SoftMin = 0, SoftMax = 100, Step = 1, DefaultValue = 25,
    };

    public static readonly FormIntSliderField SpeechDuckingVolumePercent = new()
    {
        Name = "SpeechDuckingVolumePercent",
        Label = "Speech Ducking Volume Limit (%)",
        Text = "Used in fixed volume limit mode. Limits Spotify to this volume during speech or transcription; quieter playback is unchanged. Set to 100 to disable ducking in this mode.",
        Min = 0,
        Max = 100,
        SoftMin = 0,
        SoftMax = 100,
        Step = 1,
        DefaultValue = 60
    };

    public static readonly FormMultilineField SpecialPlaylists = new()
    {
        Name = "SpecialPlaylists",
        Label = "Special Spotify Playlists",
        Required = false,
        Text = "You can map your algorithmic Spotify playlists here. Add one entry per line in the format: Name=PlaylistId (e.g. Release Radar=123abc).",
        Rows = 8,
        DefaultValue =
            @"Release Radar=
Discover Weekly=
Daily Mix 1=
Daily Mix 2=
Daily Mix 3=
Daily Mix 4=
Daily Mix 5=
Daily Mix 6="
    };

    public Task<FormField[]> GetModuleConfigurationFieldsAsync(
        IAuthenticationContext auth,
        ISettingsSource settings,
        CancellationToken cancellationToken
    )
    {
        var hasCredentials = !string.IsNullOrWhiteSpace(settings.GetOptional(ClientId))
            && !string.IsNullOrWhiteSpace(settings.GetOptional(ClientSecret));
        var isAuthorized = Guid.TryParse(settings.GetOptional(SpotifyAccount), out var tokenId) && tokenId != Guid.Empty;
        var server = SpotifyRedirectUri.Describe(requestContext?.HttpContext?.Request);

        var fields = FormBuilder.Build(
            BuildSetupDocumentation(server, hasCredentials, isAuthorized),
            ClientId,
            ClientSecret,
            BuildSpotifyAccountField(server, hasCredentials, isAuthorized),
            Reauthenticate,
            SpeechDuckingMode,
            SpeechDuckingVolumePercent,
            SpeechDuckingReductionPercent,
            SpecialPlaylists,
            SpotifyToolsSettings.ConfigurationField(settings),
            SpotifyToolsSettings.Styles.AsField()
        );
        return Task.FromResult(fields);
    }

    private static FormDocumentationField BuildSetupDocumentation(
        SpotifyServerCallbacks server, bool hasCredentials, bool isAuthorized)
    {
        var sections = new List<string>();

        if (hasCredentials && !isAuthorized)
        {
            sections.Add(
                """
                **Next step: Sign in to Spotify before closing.**

                Your Client ID and Client Secret are saved, but your Spotify account is not connected yet. Click **Sign in** under **Spotify Account** below before clicking **Save & Close**.
                """);
        }

        if (server.AddressIssue == SpotifyServerAddressIssue.Localhost)
        {
            sections.Add(
                $"**Address warning:** You opened Voxta at `{server.CurrentOrigin}`, which Spotify blocks for sign-in. Open Voxta at `{server.SuggestedLocalOrigin}` instead before clicking **Sign in**.");
        }
        else if (server.AddressIssue == SpotifyServerAddressIssue.RemoteHttp)
        {
            sections.Add(
                $"**Address warning:** You opened Voxta over plain HTTP at `{server.CurrentOrigin}`. Spotify blocks plain HTTP sign-in on remote or LAN addresses. To sign in, either open Voxta directly on the server machine at `{server.SuggestedLocalOrigin}`, or access Voxta over HTTPS and register your HTTPS Redirect URIs in Spotify.");
        }

        var originNote = server.AddressIssue switch
        {
            SpotifyServerAddressIssue.None when server.IsDetectedFromRequest =>
                $"These URLs match your current Voxta server address (`{server.CurrentOrigin}`). Voxta automatically uses the right one depending on whether you sign in from the desktop app or a web browser.",
            SpotifyServerAddressIssue.Localhost =>
                $"These URLs use your server's current port with `127.0.0.1` because Spotify does not allow `localhost`.",
            SpotifyServerAddressIssue.RemoteHttp =>
                $"Use the `127.0.0.1` URLs above when signing in on the server machine, or replace `{server.SuggestedLocalOrigin}` with your HTTPS Voxta address when signing in remotely.",
            _ =>
                "If your Voxta server runs on a different port or address, replace `http://127.0.0.1:5384` with your server's address (use `127.0.0.1` or `[::1]` for local HTTP, or `https://` for remote addresses).",
        };

        var redirectList =
            $"- `{server.DesktopCallback}` (Voxta Desktop app)\n" +
            $"- `{server.BrowserCallback}` (web browser)";

        if (!hasCredentials)
        {
            sections.Add(
                $"""
                **1. Configure your Spotify Developer app**
                Create or open an app in the [Spotify Developer Dashboard](https://developer.spotify.com/dashboard/) and add **both** of these under **Redirect URIs**:

                {redirectList}

                {originNote}

                **2. Save your credentials**
                Enter your **Client ID** and **Client Secret** below, then click **Save & Install** (or **Save**). Voxta requires credentials to be saved before signing in.

                **3. Sign in to Spotify**
                After saving, stay on this page and click **Sign in** under **Spotify Account** below before clicking **Save & Close**.
                """);
        }
        else if (!isAuthorized)
        {
            sections.Add(
                $"""
                Make sure **both** of these **Redirect URIs** are added in your [Spotify Developer Dashboard](https://developer.spotify.com/dashboard/):

                {redirectList}

                {originNote}
                """);
        }
        else
        {
            sections.Add(
                $"""
                Your application in the [Spotify Developer Dashboard](https://developer.spotify.com/dashboard/) should include **both** of these **Redirect URIs**:

                {redirectList}

                {originNote}
                """);
        }

        return FormDocumentationField.Create(string.Join("\n\n", sections));
    }

    private static FormAuthorizeField BuildSpotifyAccountField(
        SpotifyServerCallbacks server, bool hasCredentials, bool isAuthorized)
    {
        var text = (hasCredentials, isAuthorized, server.AddressIssue) switch
        {
            (false, _, _) =>
                "Enter your Client ID and Client Secret above and click Save & Install (or Save) first. Once saved, click Sign in here.",
            (true, false, SpotifyServerAddressIssue.Localhost) =>
                $"Not connected yet. Open Voxta at {server.SuggestedLocalOrigin} instead of {server.CurrentOrigin} (Spotify blocks localhost), then click Sign in here before closing.",
            (true, false, SpotifyServerAddressIssue.RemoteHttp) =>
                $"Not connected yet. Open Voxta over HTTPS (or at {server.SuggestedLocalOrigin} on the server machine), then click Sign in here before closing.",
            (true, false, _) =>
                "Your credentials are saved, but Spotify is not connected yet. Click Sign in here before clicking Save & Close.",
            (true, true, _) =>
                "Manage your connected Spotify account here. You can sign out or sign in again at any time.",
        };

        return new FormAuthorizeField
        {
            Name = SpotifyAccount.Name,
            Label = SpotifyAccount.Label,
            Method = SpotifyAccount.Method,
            Text = text,
        };
    }
}
