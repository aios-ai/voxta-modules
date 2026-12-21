# Tools foundation and migration contract

## Current boundary

OpenWeather exposes only the opt-in `openweather_tools` augmentation after user acceptance of its tools.
Hue exposes only the opt-in
`hue_tools` augmentation after user acceptance of its tools. Spotify exposes only the opt-in
`spotify_tools` augmentation and uses the shared catalog and native agent loop. Its legacy actions, wake word,
connection/playing flags, connect alias, automatic search ranking, and action feedback have been removed after
user verification of tools. Existing chats configured only for the removed `spotify` augmentation must select
**Spotify Control**. Obsolete action settings are ignored; saved tool choices and styles remain compatible.

The shared foundation is compiled privately into all three modules, and all three register native tools.

## OpenWeather integration

- **OpenWeather** (`openweather_tools`) is the only weather augmentation: opt-in, excluded from catch-all
  activation and requiring no ActionInference service. The legacy `openweather` augmentation, action handler,
  action definitions, filters and action settings have been removed after user acceptance. Existing chats using
  only the removed key must select OpenWeather. The tools key is unchanged for existing tool-enabled chats.
- `OpenWeatherToolCatalog` defines five read-only tools: `get_weather`, `get_air_pollution`,
  `get_air_pollution_history`, `get_sun_times` and `get_weather_map`. Weather and air quality combine current
  observations and forecasts; omitted `when` or `now` selects current data, any accepted period selects forecasts.
  Both combined tools expose only location, when and details. Old forecast tools are no longer registered.
  `OpenWeatherToolHandler` calls `IOpenWeatherClient` directly through `ModuleToolsAugmentation`; it never
  dispatches actions or triggers replies. All tools mark provider content as external.
- `OpenWeatherToolCards` provides per-tool disable switches and editable descriptions. All five tools default
  enabled in Assistant and Companion chats. Saved cards with beta.1's `openweather_` prefixes retain switches
  and descriptions under the short names; an explicitly saved short-name card takes precedence. Obsolete
  action settings are ignored. On merging old current/forecast cards, either disabled switch disables the
  combined tool; the settings UI explains how to re-enable it. Current custom descriptions take precedence,
  otherwise forecast custom descriptions migrate. Known unchanged beta.9 descriptions upgrade to the short
  defaults; user-written descriptions remain. Saving cards emits only the five current names.
  `MapTargetType` is a client-owned type independent of action code.
- Tools use My Location when city arguments are omitted, preserve punctuation for geocoding and request
  clarification when neither a city nor a default is present. Units, selected details and the expanded map-cache
  path remain configurable. Maps accept a country, continent or global target; omitted location means global.
  Invalid map targets/layers are rejected rather than silently producing a different map.
- Map PNGs return through `ChatToolCallResult.Images` for the model AND `SendNoteAttachmentAsync` for the chat
  display, following Voxta's built-in MCP image-tool path. Result images alone reach the model but are not
  rendered as transcript attachments by the inspected host. The attachment is queued once, marked with
  `ComputerVisionSource.Tool`, and does not trigger another reply. Attachment failures/cancellation do not
  produce a successful tool result when reported by the attachment API. No separate feedback note or follow-up
  generation is sent. In the inspected Voxta host, `SendNoteAttachmentAsync` enqueues a foreground message and
  returns immediately; it does not wait for display. That queue waits behind the active reply/speech, so the user
  may see the map after narration. The module already calls it before returning the tool result, with speech
  synchronization off. The public SDK exposes no immediate-attachment option: earlier display requires a host
  change to send a silent image note during the tool call. Awaiting this queue-based API cannot establish that
  the image is visible. Tool output therefore says attachment queued.
- `WeatherMapImage` carries PNG bytes, the actual stitched Web Mercator viewport, pixel dimensions, zoom and
  composite-cache reuse from the existing tile plan. `WeatherMapPresentation` adds a local text color legend
  from [OpenWeather's published default styles](https://openweathermap.org/api/map_legend), layer units and
  qualitative vision guidance to the same tool result. Output is compact and self-contained: no legend source
  URL or fetch instruction is sent to the agent. The source link remains developer documentation only.
  No extra provider requests, images or tools are added.
  Bounds cover the full tile rectangle (including neighboring territory); wrapped viewports explicitly identify
  the antimeridian. Map units are fixed by the layer, independently of configured weather-report units. The
  result distinguishes cached composition from unknown provider observation time and does not claim live radar.
  Reference colors blend with the base map and are not extracted measurements. Vision guidance asks for a brief
  visible pattern only when the model can inspect the image; it prohibits invented exact values and cross-layer
  claims such as clear skies from a precipitation map. The user-facing attachment retains a short caption.
- Configured weather/pollution selections are defaults, not restrictions. Optional comma-separated `details`
  replaces defaults per call, including unchecked fields; unknown fields fail before provider requests.
  Both weather modes accept the complete weather/forecast field list. For current requests only,
  PrecipitationProbability deterministically substitutes Precipitation (rain/snow amounts), with an explicit
  result note that the amounts are not a probability or a future forecast. No forecast fetch, time change,
  inferred percentage or settings mutation occurs. Forecast probabilities retain their original meaning.
  Current results identify observations and data timestamps, independently of selected details. Weather
  settings expose every supported detail, including Condition for current and forecast weather. Generated
  per-tool argument documentation lists the same accepted selections. New settings default to Condition, Temp,
  CloudCover, PrecipitationProbability, Precipitation and Wind; existing saved choices remain unchanged. Weather
  models include humidity, sea/ground pressure, gusts and UTC timestamps. Current sun times apply only to their
  displayed date; forecast results omit today's city sun metadata and redirect to `get_sun_times`. Weather summaries
  group destination-local periods and respect selected fields; pollution summaries explicitly use UTC.
- Location resolution preserves full city/state names, uses `/geo/1.0/zip` for `zip:postal-code,country` and
  `/geo/1.0/reverse` for `latitude,longitude`. Reverse lookup retains the exact requested weather coordinates.
  All data/geocoding calls use HTTPS and invariant decimal coordinates. Postal countries and coordinate ranges
  are validated before requesting geocoding. These formats also work in My Location; maps retain their own targets.
- `WeatherWhen` parses a bounded, case-insensitive English notation; it never invokes another model.
  Spaces/underscores and extra whitespace normalize before parsing. Supported forecast forms include today,
  tomorrow, day after tomorrow, weekdays, this/next weekend or week, next N hours/days, next N afternoons
  (also mornings/evenings/nights), N days from a named day, exact YYYY-MM-DD, and inclusive calendar-date
  ranges written YYYY-MM-DD to YYYY-MM-DD. Day/calendar selections accept morning (06-12), afternoon
  (12-18), evening (18-22), night (22-06 next day), all day or HH:mm-HH:mm. Period alone means today;
  an earlier end clock advances to the next civil day. Explicit ISO-start/ISO-end intervals remain an
  advanced continuous-range notation within when. Omitted when/now means current conditions; forecast or
  next few days means summaries of all returned forecast dates. Unsupported expressions and removed
  date/period/range/count/start/end arguments fail before provider calls rather than silently selecting current data.
- Parsed expressions compile to `ForecastSelectionRequest`, which owns deterministic destination-local
  calendar selection. A weekday means its first occurrence on/after today; next weekday adds seven days.
  Weekends mean upcoming Sat/Sun or the remaining current weekend; next weekend advances that chosen
  weekend seven days. This week means remaining days through Sunday; next week is following Mon-Sun.
  Calendar days are not 24-hour intervals. Periods filter each selected date separately, never including
  intervening nights. Elapsed time is clipped without advancing the chosen dates; all-elapsed selections
  return a clear error. Local civil boundaries follow DST; next N hours measures elapsed hours. Counts are
  bounded to 1-31 calendar days or 1-744 hours, independently of the shorter provider horizon. Calendar dates
  support 1901-2099. Ambiguous/skipped local boundaries require offset-qualified ISO intervals in when.
  Internal ends remain exclusive, including after inclusive calendar end dates are expanded by one day.
  The client retains resolved coordinates in JSON-ignored metadata, so time-zone resolution and multiple
  selected periods add no provider requests. Broad weather summaries also group each timestamp using the
  destination's actual time-zone rules, including future DST changes; pollution summaries explicitly use UTC.
- Forecast horizons are approximately [five days at three-hour steps for weather](https://openweathermap.org/api/forecast5)
  and [four days at hourly steps for pollution](https://openweathermap.org/api/air-pollution); actual returned
  timestamps are authoritative. Both generated argument help and default tool descriptions state these limits,
  independently of saved description overrides. Selecting a weekend/week does not extend provider coverage.
  `ForecastWindowFormatter` reports actual available timestamps and each resolved requested period. A wholly
  unavailable selection fails with the requested and available dates, without substitute weather or retries.
  Partial selections retain available periods and explicitly identify unavailable ones; partial boundaries,
  missing entries and context-only narrow windows are identified. The agent is instructed to report missing
  dates and never extrapolate or change dates to work around the horizon. Each `ForecastWindow` selects real
  entries plus one context sample per side, labelled outside its period. Values are never interpolated.
  Weather output preserves selected fields/units and labels precipitation as three-hour accumulations ending
  at each valid time, not window totals. `ForecastSelectionChecks` covers calendar/weekday semantics, clipping,
  custom/overnight periods and DST; `ForecastWindowChecks` covers actual tool dispatch, input validation,
  context, no extra requests, Monday weekends beyond the horizon, partial weeks/weekends and defaults.
- `get_sun_times` resolves locations through the existing free geocoder and calculates events locally using pinned
  Astronomy Engine and GeoTimeZone packages. `SunTimes` owns date validation,
  and a half-open destination civil-day search (23/24/25 hours), using system time-zone rules at each event.
  Omitted date defaults to today. `today`/`tomorrow` use the destination's current date, never the host date or today's fixed API offset.
  Explicit dates support 1901-2099. Missing system zones, skipped civil dates and invalid coordinates return clear
  errors; absent rise/set events return an explicit no-event result. Results identify astronomical sea-level,
  unobstructed-horizon estimates, not provider observations. License notices ship under `Licenses/`.
  `SunTimesChecks` covers an independent USNO Berlin reference, DST, polar day/night, international date-line
  dates, relative dates near UTC midnight, one-request dispatch and honest routing from weather/forecast tools.
- `get_air_pollution_history` shares forecast transport through `FetchPollutionSeriesData`, using the free
  `/data/2.5/air_pollution/history` endpoint. The handler requires offset-qualified ISO start/end timestamps,
  start >= 2020-11-27 UTC, exclusive end <= now, and a positive range no longer than 31 days. It filters returned
  samples to that range before UTC day/night averaging. Empty ranges return an error; dates remain in summaries.
- `WeatherReportFormatter` formats tool weather and pollution results; forecasts reuse the existing summarizers.
  Wind labels follow configured units and current precipitation honors its detail selector. The manually entered
  API key remains a host-encrypted password field, decrypted with `ILocalEncryptionProvider` when creating the
  client. No OAuth or extra token-store record is needed. Calls link tool and session cancellation.

Run `dotnet run --project tests/OpenWeather.Tools.Tests -c Release -p:RestoreLockedMode=true` for all five
tools and both current/forecast routes, settings migration, input validation, metadata, provider failures, cancellation and attachment dispatch.
Real map composition is checked using fake HTTP tiles: PNG decoding, grid dimensions, overlay pixels, composite
cache, actual global/country/date-line viewport metadata, all five legends, no additional requests, tile errors
and cancellation. The user verified map display and visual descriptions; delayed attachment delivery is the
known host limitation above. Compact output still requires live acceptance after this version.

## Philips Hue integration

- `hue_tools` is the only Hue plan: opt-in, excluded from catch-all activation, using the SDK tools-service
  marker and shared catalog. Legacy `hue`, action definitions, filters, flags, note feedback and action-only
  matching have been removed after user verification. Existing chats selecting only `hue` must choose
  **Philips Hue**. Obsolete action and inventory-note settings are ignored.
- `Tools/HueToolCatalog.cs` defines six tools: `hue_toggle_lights`, color, brightness, scenes, inventory and
  emotion. Toggle requires `state` (`on` or `off`); it never guesses the desired state. A missing target means
  all lights, excluding smart plugs. Exact unique inventory names are required for explicit targets.
  Brightness is an integer from 1 to 100. Scenes resolve native room/zone or grouped-light ownership and
  send the scene resource ID. Inventory is Read; mutations are Act; bridge names are external content.
- `HueToolsSettings` owns editable description cards and switches, with Assistant/Companion defaults.
  All tools except emotion default enabled; emotion also requires `CharacterControlledLight`.
  Cards use only the current `HueToolCards` setting, with current tool names and built-in defaults.
- `HueToolsSession` publishes **Philips Hue Status** only while disconnected and masks all definitions while
  startup connection/inventory initialization is incomplete or unsuccessful, or a command reports transport loss. It preserves saved disable switches
  and checks connection again before dispatch. Context asks the user to check the bridge and restart the chat
  to retry startup pairing; there is no connect tool or background reconnect loop. Context is refreshed during
  discovery and after tool calls, without duplicate unchanged writes. A stable **Philips Hue Basic Inventory**
  context adds exact light, smart-plug, room, zone and group names from the existing startup inventory.
  Connected sessions publish only this inventory context; available tools indicate successful connection.
  Grouped-light aliases already represented by a room/zone are omitted. Scenes remain in the inventory tool.
  Basic context needs no extra bridge request, is present even with the inventory tool disabled, and is removed
  while disconnected. It is a startup snapshot, refreshed by restarting the chat. Results return to the agent loop.
- `HueToolHandler` serializes session calls. Commands are sent once, and results distinguish bridge acceptance
  from physical verification, retaining partial all-light failure warnings. HueApi command methods expose no
  transport cancellation parameter: cancellation is checked before dispatch, between all-light commands and
  after inventory initialization; in-flight mutations are awaited under the session gate.
- Local link-button pairing remains a startup/setup concern. Both chat pairing and module-test requests use
  the SDK ImageUrl field with the bundled Hue PNG as a data URL. No OAuth login or cloud account is needed.
  `HueVoxtaCredentialStore` uses the same `IModuleOAuthTokenStore` and `ILocalEncryptionProvider` as Spotify,
  with a `HueBridge` entry scoped to user and module. It encrypts the bridge address and complete local pairing
  result, loads by module/field and verifies a newly saved record by its host-issued token ID. Local keys do
  not expire or refresh, so storage uses a nonexpiring token representation without an OAuth provider.
  Credentials are read and written only through Voxta. Hue supports fresh installations with current settings;
  there is no credential file path or old-setting import. Inventory initialization accepts valid empty collections, including
  bridges without zones or scenes, but keeps provider failures distinct and preserves their error.

Run `dotnet run --project tests/Hue.Tools.Tests -c Release -p:RestoreLockedMode=true` for operation, input,
scene, current settings, basic context, cancellation, permissions, availability, failed startup, pairing image,
encrypted credential storage, readback failures and isolation checks. The user verified the Hue tools, startup
inventory and native storage in Voxta. Disconnected-only status behavior still needs live acceptance for this version.

## Spotify integration

- `Tools/SpotifyToolCatalog.cs` owns 16 native definitions and SDK schemas, permissions, choices, and bindings.
  `SpotifyToolHandler` validates and executes through `ISpotifyManager`; it never
  references the action handler or sends notes, cancels replies, or triggers generation. Mutating calls are
  serialized within the session and return immediate tool results; command summaries are not persisted in context.
- `spotify_search` is a read-only catalog query. It returns up to ten candidates of one requested type in
  Spotify order with identifying metadata and a human-readable `Selection`; it never selects or starts music.
  Track results include their album edition's release date; album and episode results also carry their dates.
  `ReleaseDatePrecision` preserves Spotify's year/month/day precision without inventing missing components.
  A track's album date is not necessarily the song's original release date. Artists, playlists and shows have
  no fabricated release dates. The agent passes the exact `Selection` to `spotify_play_music` or, for a track,
  `spotify_queue_track`. The host's approval displays this argument, including title, artist, album and date
  where available. `SpotifyToolSelections` privately binds each selection to one URI within the chat, retaining
  up to 200 items. Duplicate titles receive distinct numbers; retained results reuse their selection and
  expired labels are never rebound. Unknown/expired selections fail before any playback command and require
  another search. Search results omit internal URIs. A raw URI remains accepted in `selection` when supplied
  directly by the user. Separate `uri` and name/type arguments are no longer supported. Artist selections ask Spotify to select
  music in that artist's context; a specific song requires selecting a track result. Genre requests use
  playlist searches or Spotify's genre filter for tracks. There is no background candidate ranking or automatic selection.
- `ISpotifyManager.PlayWithResult` distinguishes command rejection, accepted-but-unconfirmed playback, and
  observed playback. Tools return these states plus the observed item/device rather than marking an
  acknowledged command as failed. Polling is bounded and never repeats the play mutation. Artist playback
  can be confirmed by the playing track's artist URI when context is missing or different. Exact track/episode
  requests still require the requested item; paused or unrelated playback is not confirmation.
- `SpotifyToolsSettings` exposes `SpotifyTools` through the same `FormArrayOfObjectsField` card editor used
  by actions, with fixed names, per-tool disable switches, and editable descriptions. It reads existing nonempty
  SDK `Tools` selections as a migration fallback until cards are saved; an empty beta.1 selection adopts the new
  current defaults (device discovery and transfer off, other tools on). Saved card switches take precedence.
  Card parsing accepts property names without case sensitivity and both string and boolean disable switches. `ToolChatStyles` retains the SDK setting key and
  choices, with module-local Assistant and Companion defaults; explicitly saved styles remain intact.
  Obsolete `Actions` settings are ignored. `SpotifyChatAugmentationsService` implements the
  SDK tools-service marker and plans tools separately as opt-in, excluded from catch-all activation.
- `spotify_skip` requires `direction` (`next` or `previous`) and replaces both directional skip tools.
  Old card settings migrate conservatively: disabling either old direction disables the combined tool;
  an explicit combined-tool card takes precedence. An old explicit `Tools` selection enables the combined
  tool only if both directions were selected. Direction-specific description overrides are not copied.
  Before skipping, `spotify_skip` checks fresh playback state: when Spotify repeat mode is `track`
  (single-track repeat), it blocks the skip instead of silently changing repeat mode or restarting the same
  song, and guides the assistant to change repeat mode (`off`/`context`) or ask the user first (or use
  `spotify_seek_playback` to restart the current track). When `spotify_queue_track` succeeds while repeat
  mode is `track`, it appends a note that the queued track will not start automatically until repeat mode
  changes. `SpotifyPlaybackMonitor` also publishes `Spotify Playback Modes` (repeat mode and shuffle state)
  from the polled `CurrentlyPlayingContext` with no extra API calls.
- Shuffle commands are sent once, then confirmed by up to five playback-state reads at 400 ms intervals.
  Success requires an active device and the requested shuffle state. Accepted but unchanged or missing-player
  observations return explicit unconfirmed feedback. Tools must not claim success, retry automatically, or
  start different music to enable shuffle.
  Liked Songs resolves the current track automatically and checks `/me/library/contains` through the SDK first.
  An already saved track returns `AlreadySaved` without a write; a failed or malformed membership check stops
  before saving. The handler distinguishes already present, newly saved, and failed outcomes.
  Its library save uses the authenticated SDK connector
  with `uris` in the query string and no body, matching Spotify's `/me/library` contract; SDK 7.4.2's
  `Library.SaveItems` incorrectly places `uris` in the body. Revisit this workaround when upgrading the SDK.
- `SpotifyToolsSession` owns one `SpotifyPlaybackSession`, which starts/stops the playback monitor and
  forwards speech/transcription events to `SpotifySpeechDucking`. Ducking preserves desired volume across
  overlapping events and tool volume changes. Fixed mode retains the saved `SpeechDuckingVolumePercent` ceiling
  and remains the default. Relative mode uses `SpeechDuckingReductionPercent` (default 25): 60 becomes 45,
  rounded to the nearest integer. Both modes only lower volume and restore the desired unducked volume once
  overlapping events finish. A volume tool call during ducking updates that desired volume before applying
  the selected reduction. Fixed 100 or relative 0 disables ducking. Session disposal stops monitoring before
  releasing its cancellation source.
- Voxta asks `IToolsChatAugmentation.GetToolsAsync` for definitions per generation and filters disabled tools.
  The session combines saved switches with the monitored active-player state: selected tools
  are offered only with an active device, including paused playback. Without a player, context asks the assistant
  to guide manual startup on the user's preferred device and continue the original request once available.
  No status/connect tool is registered; the background monitor restores availability. All definitions remain discoverable; a
  state change never enables a saved disabled tool or changes permissions. There is no connect gate or flag.
  The one-second monitor makes changes visible on a subsequent generation; this does not replace a running
  generation's tool list. Calls already offered are validated against fresh provider state by their handlers.
  One `Spotify Status` context reports authorization, errors, manual startup, or playing/paused state.
  Device, volume, and current-track metadata remain separate contexts.
- OAuth remains a setup/session concern. Search/profile requests receive both call and session cancellation.
  Fresh provider playback state is used for commands that depend on current playback; passive contexts update
  through the monitor. SDK pagination has no transport cancellation parameter; cancellation stops waiting for
  subsequent read-only playlist pages.

In Voxta, review **Spotify Tools** cards and **Offer Tools In**, then select **Spotify Control** for a new chat
with a tool-capable model. Check playback/search, playlists, queue, seek/volume, library changes, transfer,
multiple calls, cancellation, and speech ducking. Without an active player, verify no Spotify tools are offered
and context provides manual-start guidance without requiring a tool call;
start playback manually and verify playback tools appear on the next generation, including after pausing.
Saved disabled tools must stay disabled. Results should appear in the current reply without extra notes or
another generation. Runtime/provider behavior and automatic visibility remain manual acceptance steps.

## Spotify authorization boundary

### Why the original route stopped working

The original module used `AddControllers().PartManager.ApplicationParts.Add(...)` and an anonymous
`SpotifyController` at `/api/extensions/spotify/oauth2/callback`. It already exchanged the received code for
access/refresh tokens. This was a real pipeline through Voxta's existing web server.

Comparison of the locally available server builds established the registration change:

| Server build | Owning implementation | Effect on the original module |
| --- | --- | --- |
| 1.12.0 + `165a82d` | `Microsoft.Extensions.DependencyInjection.VoxtaModuleBuilder(IServiceCollection services, ...)` retains the host collection; the host initializes it with its own `services`. | Module-added MVC application parts can be seen by the host's `MapControllers`. |
| 1.13.0 + `34ff5a1` and + `a0c46bd` | `Voxta.Core.Modules.ModuleBuilder.Services` returns `LoadedModule.Services`, a separate collection. `LoadedModule` builds a module-owned container. | The same MVC registration remains private to the module and no longer exposes a host route. |

The exact upstream change commit has not been identified; these are inspected build snapshots. No old server
was launched or installation modified during this comparison. Module commit `601615f` also moved the configured
redirect from `/api/extensions/...` to `/extensions/...`; that path did not establish a host route. The current
`ModuleEndpointsController` dispatches `IModuleHttpEndpoints` under `/api/extensions/{prefix}/...`, with Voxta
login required. It cannot replace the old anonymous controller simply by restoring that controller's attributes.
Spotify still accepts HTTP loopback IP redirect URIs and authorization-code flow. The reported failure already
contained an authorization code; the receiving route was the failure, rather than Spotify rejecting the login.

### One Spotify OAuth flow with automatic callback selection

`SpotifyModuleAuthorizationProvider` implements the SDK's `IOAuth2ModuleAuthorizationProvider`, registered by
`AuthProviderType`. `Spotify Account` is a native `FormAuthorizeField`. Users enter Client ID and Client Secret,
register both callback URLs shown in the documentation field in Spotify, save, and sign in. There is no auth-mode
selector, redirect setting, token-file path, or module-owned HTTP listener. `ModuleConfigurationProvider` reads the
active `IHttpContextAccessor` request to show redirect URIs matching the server's actual origin and port, warn when
Voxta is opened via `localhost` or plain remote/LAN HTTP (which Spotify blocks), and prompt the user to click
**Sign in** when credentials are saved without an authorized account token. Callback validation errors report the
actual rejected URL and port-accurate remediation steps without hardcoding port `5384`.

Voxta owns the account UI, OAuth state validation, callback handling, `ModulesAuthController`, and encrypted
token persistence. The module owns the Spotify consent URL, scopes, token exchange, and refresh adapter.
`GetOAuth2AuthorizationUrlAsync` receives the actual `returnUrl` selected by the initiating client:

| Client starting sign-in | Callback URI for the local server |
| --- | --- |
| Desktop app | `http://127.0.0.1:5384/oauth-native-bounce.html` |
| Web browser | `http://127.0.0.1:5384/auth/modules/callback` |

The desktop frontend opens authorization externally; the host's existing bounce page normalizes code/state into
`voxta://oauth-callback`. `Voxta.DesktopApp.MainWindow.HandleOAuthCallback` navigates its WebView to the local
`/auth/modules/callback` page, where the original OAuth state is available and the native token exchange runs.
The module adds no routes or deep-link handlers. For browser sign-in, finish in the initiating browser.

Both SDK alpha.10 and alpha.11 supply `returnUrl` on authorization start, but do not supply it (or state) to
`ExchangeCodeForTokenAsync`. `SpotifyOAuthFlows` is a module-owned singleton that bridges these two provider calls.
The provider uses the authenticated user ID and the existing module auth endpoint's `moduleId` route value from
the host's standard `IHttpContextAccessor` to isolate each pending flow. That accessor is already registered by
Voxta; no host configuration or routing is modified. The callback must use the current request's origin, one
of the two supported paths, HTTPS or HTTP on an explicit loopback IP, and no query/fragment/user information.

Pending records contain only the selected URI, a credentials fingerprint, and a five-minute expiry. They are
consumed once before code exchange, cleared on sign-out, and expired records are pruned on subsequent sign-in.
The fingerprint rejects credential changes between consent and exchange. Another module or user cannot consume
the record. Same-client restarts retain an unambiguous URI; a pending sign-in from a different client for the
same module must finish or expire before switching clients. Without state in the exchange contract, accepting
both at once could pair a code with the wrong URI. A server restart during consent requires restarting sign-in.
No alternate URI is guessed or retried on failure. Voxta continues to own browser state/nonce validation.

`SpotifyVoxtaTokenStore` adapts only `IModuleOAuthTokenStore`: decrypt reads and encrypt refresh updates, scoped
by the current user and saved `SpotifyAccount` token reference. `SpotifyManager` uses that store for every
provider request, serializes refresh within each manager to avoid duplicate rotations, and recreates the API client for a changed
access token. Missing or rejected credentials produce account-field instructions; they never start another
browser flow. `ModulesAuthController.SignOut` owns token deletion and clearing the account field. The provider
also cancels pending consent and logs a diagnostic. The manager drops its cached client on observing removal.

### Settings authorization recovery

Spotify and Hue expose a native SDK `FormInvokeActionField` labeled **Re-authenticate**.
`ModuleAuthorizationReset` uses `IUnitOfWorkFactory.CreateUnitOfWork(auth.UserId)` to load the current module,
verify its service name, delete only token rows with the account field identifier, and remove that field's
configuration pointer in one save. This also removes duplicate rows from previous Hue pairings. The SDK token
store's list API returns values without row IDs, so this recovery uses the SDK repositories. It never decrypts
old credentials, allowing recovery from damaged ciphertext; other accounts, modules and settings are preserved.

Spotify recovery also cancels pending OAuth flows. Reopen settings after clearing authorization, then use
**Spotify Account → Sign in** to start the host's normal OAuth flow with client-owned state and callback
selection. Settings actions cannot launch that client flow. Client ID and encrypted Client Secret are retained.
Hue recovery immediately starts the existing discovery/link-button pairing flow with a fresh credential store
read, and saves the replacement through `IModuleOAuthTokenStore` and `ILocalEncryptionProvider` as before.
Failed pairing leaves the account cleared and can be retried with the same button. Restart active chats after
either recovery to replace session-held credentials and clients.

The listener, callback manager, manual redirect/mode fields, token-file helpers, and interaction-request wrappers
have been removed following user acceptance of native authorization. Existing `SpotifyAccount` references remain
compatible. Obsolete persisted settings are ignored. Old local token files are neither read nor deleted; they
are no longer part of the module's authorization pipeline.

## SDK contract

The owning API is the installed `Voxta.Sdk.Modules` / `Voxta.Abstractions` **1.13.0-alpha.10** package,
which is already the manifest compatibility floor. The foundation compiles against that version:

- `IToolsChatAugmentation` provides `GetToolsAsync` and `CallToolAsync` without requiring action inference.
- `IToolsChatAugmentationsService` is the SDK's tools-capable service marker, to apply when integrating tools.
- `ChatTool` owns name, description, JSON input schema, source, augmentation key, enabled state, chat styles,
  permission class, display mode, speech synchronization, and external-content metadata.
- `ChatToolSchema.FromArguments` builds schemas from SDK `FunctionArgumentDefinition` objects. Tool argument
  definitions must live in tool files; do not obtain them by calling the old action builders.
- `ChatToolSettingsContributions` supplies legacy tool-selection compatibility. Per-tool configuration uses
  the SDK's object card editor. `ModuleToolChatStyles` owns the chat-style form definition, retaining the
  `ToolChatStyles` key and Assistant/Companion defaults without referencing the SDK's static form field,
  which may be absent in newer hosts. Tool settings must not read legacy `Actions` settings.
- `ChatToolCallResult` returns text, errors, images, and other SDK result metadata directly to the agent loop.

The SDK and host own tool permissions, grants, model visibility, and the agent loop. The catalog does not
provide permission authorization. In particular, `Enabled` checks are an availability guard, not a substitute
for the host permission gate. Persistent permission grants are not implemented by the module. The module does not customize the host's
approval rendering; play/queue expose readable selection arguments and leave permission decisions to the host.

Voxta's [Assistant Tools documentation](https://doc.voxta.ai/docs/server/services/chat-augmentations/basic-tools)
also describes tools running during a reply and requiring a model that supports tool calling.

## Shared implementation

`Shared/Tools/Tools.projitems` is imported by each module project. Its internal classes are compiled privately
into each module, avoiding an additional shared DLL, installation dependency, or installable module manifest.
The test executable imports the same source.

| Component | Responsibility |
| --- | --- |
| `ModuleTool` | Pair one native `ChatTool` with one session-bound execution delegate. |
| `ModuleToolCatalog` | Reject duplicate names; snapshot discovery metadata; dispatch exact names; reject disabled/unknown tools and non-object arguments; preserve native results and cancellation; log unexpected failures and return a safe error. |
| `ModuleToolInputException` | Return a deliberately safe, actionable argument validation error to the model. |
| `ModuleToolsAugmentation` | Adapt a catalog to `IToolsChatAugmentation`, with no action-inference service dependency. |

Construct one catalog per session with handlers bound to that session's clients and domain settings. Definitions
are a snapshot; rebuild the instance when settings change. Disabled definitions stay discoverable for the host's
settings UI but cannot execute. Names use ordinal matching. Every tool must have a nonempty source and description.
Spotify and Hue use module-prefixed names (`spotify_play_music`, `hue_change_color`). OpenWeather uses
the user-requested short names (`get_weather`, etc.); the host owns collision handling when other modules
offer the same names. Set `Source` to the module's `VoxtaModule.ServiceName` and set the
tool-specific `AugmentationKey` explicitly at integration time.

Model guidance limits Hue, Spotify and OpenWeather tool use to fulfilling a user request or an established
user instruction; startup inventory, a player or a configured location alone is not a reason to call tools.
Hue's dedicated character emotion tool remains available for spontaneous expression when enabled.
Hue and Spotify publish this guidance in session context; OpenWeather appends it to each effective tool description.

The catalog checks only the JSON envelope, not arbitrary JSON Schema constraints. Each handler must validate
required fields, types, enum values, and ranges before invoking a client. Return expected provider/domain failures
as `ChatToolCallResult(IsError: true)`; throw `ModuleToolInputException` for safe input guidance. Pass cancellation
through all calls and never retry side effects automatically. Avoid including secrets in error text or logs.

The adapter does not own or dispose clients and monitors. The module's session owner must dispose them exactly
once and stop background work before disposing their dependencies. Mutable handler state needs its own synchronization;
the catalog does not serialize independent calls or assume the host always calls sequentially.

## Repeated integration pattern

For each module, add these module-owned files alongside the shared foundation:

```text
Tools/<Module>ToolCatalog.cs       native definitions, SDK schemas, settings choices, handler bindings
Tools/<Module>ToolHandler.cs       validation and execution, returning ChatToolCallResult
Tools/<Module>ToolsSettings.cs     tool-specific settings, independent of legacy action configuration
```

All three modules now use native tools without legacy action registrations. Tools must never dispatch through
an action handler or construct synthetic action messages. Keep transport and data operations independent of
presentation. The augmentation labels are **OpenWeather**, **Philips Hue** and **Spotify Control**, while stable internal
keys retain their `_tools` suffix. Spotify's augmentation label matches its module label so Voxta's selector
shows a single Spotify Control name instead of Spotify Control: Spotify. Tool cards remain labeled as tools
because they configure individual tools. Each selected tool card displays its own **Arguments** field below
Description. `ModuleToolDocumentation` generates the text from the same `FunctionArgumentDefinition`
arrays used for agent schemas (names, types, required/optional status and full descriptions). An advanced,
default-on boolean uses the SDK's native disable dependency to keep this reference field read-only; the
card editor hides advanced fields. Argument text and this UI dependency never configure agent behavior.
The combined Arguments text is only a display format: the agent receives each argument as a separate
property in the tool input schema, with its own type, description and required status.
The `WithArguments` card fields read legacy cards as a fallback and generate argument text when migrating,
so saved switches and custom descriptions survive without requiring Reset. Future changes to argument
metadata must refresh saved card reference text as well as the defaults.

For future migrations, expose a separate opt-in tools augmentation during comparison and remove the old path
after acceptance. Spotify tools default enabled except device discovery and transfer, which require explicit
opt-in; the augmentation itself remains opt-in.

Use `Read` for queries and `Act` for changes to playback, libraries, or lights. Do not force `AlwaysAllowed`.
Mark results containing third-party text with the SDK's external-content metadata as appropriate. Describe results
as facts/data for the model, without instructions to trigger another reply. Tool execution must not call action
feedback helpers, `SendNoteAsync`, cancel a reply, or trigger another generation to report its result.
Weather maps are the explicit image-presentation exception: use `SendNoteAttachmentAsync` once for visible
chat output as well as `ChatToolCallResult.Images` for the model; the attachment API does not trigger a reply.

## Migration coverage

All three migrations are complete after user acceptance. OpenWeather map attachment display still needs live
acceptance. Tool naming follows each module's contract above.

| Module | Operations to cover | Migration-specific behavior |
| --- | --- | --- |
| OpenWeather (5, completed) | `get_weather`, `get_air_pollution`, `get_air_pollution_history`, `get_sun_times`, `get_weather_map` | Tools only, with short names and preserved saved tool cards. Reuse `IOpenWeatherClient`, configured location/units/details/cache and summarizers. Map images reach both the model and a visible chat attachment. |
| Hue (6, completed) | `toggle_lights`, `change_color`, `show_emotion`, `change_brightness`, `activate_scene`, `show_hue_inventory` | Tools only; startup pairing, disconnected availability/status and conservative toggle-setting migration are described above. |
| Spotify (16, completed) | `toggle_playback`, `search`, `play_random_music`, `play_special_playlist`, `play_music`, `queue_track`, `volume`, `seek_playback`, `skip`, `repeat_mode`, `shuffle_mode`, `add_to_favorites`, `get_playlists`, `add_to_playlist`, `list_devices`, `transfer_to_device` | Native tools use neutral manager operations. Search and playlist/device listing are Read; mutations are Act. Configured playlists, playback context, and speech ducking remain independent of tool dispatch. OAuth and passive monitoring remain session/setup concerns. |

Spotify speech events use `SpotifyPlaybackSession` and `SpotifySpeechDucking`, independently of tool dispatch.
Spotify playback tools use the active player shown in context, including an active paused player. When Spotify
reports no active player, the assistant asks the user to open Spotify on the intended device, select a track or
playlist and start playback manually, then waits for confirmation that playback has started. Discovery and transfer
serve explicit user requests to change destination; they are not missing-player recovery steps. Shared behavioral guidance is published once as **Spotify Tool Guidance**, built by `SpotifyToolGuidance`
from saved enabled tools and included by `SpotifyPlaybackMonitor` only while a player is active. It covers
pause/resume, exact selections and user-supplied URIs, accepted versus confirmed results, no automatic mutation
retries, and explicit destination changes only where the respective tools are enabled. With search disabled,
play/queue guidance asks for a retained selection, user-supplied URI, or enabling search. Editable descriptions
contain selection/argument semantics; overrides do not remove shared policies. No-player startup guidance
remains in Spotify Status. Explicit no-active-player errors
produce manual-start guidance; generic 404 or device errors are not assumed to mean there is no active player.
The tools session awaits a read-only player-state preflight before activation completes. The existing
`SpotifyPlaybackMonitor` owns stable status, active-device, volume and track contexts, refreshed every second.
It does not discover devices at startup or in the background. No active player is distinct from a provider failure,
missing authorization, or an active paused player. Full context comparison detects device switches and track removal
without republishing unchanged ticks. Context contains current state only; tool results report command outcomes
without a persistent last-command context.
Seeking distinguishes relative seconds (`forward`/`backward`), relative percentages of the total duration
(`forward_percent`/`backward_percent`, measured from the current position), and absolute positions from the
beginning (`to_time`/`to_percent`). Percentage values are integers from 0 to 100; targets are clamped to the
track or episode boundaries. For example, at 3:00 in a ten-minute track,
forward by 10% reaches 4:00, whereas go to 10% reaches 1:00.
On a requested destination change, `spotify_list_devices` reports names, types, active status and control availability.
Transfer accepts device names and resolves current internal IDs privately. Neither discovery output nor playback
context exposes IDs, so approval arguments use names. Duplicate or ambiguous names require clarification or renaming
in Spotify. Restricted devices and devices without IDs are rejected. Transfer success means Spotify accepted the
transfer, not that playback is ready; it preserves the playing/paused state. No tool silently transfers or retries a
mutation.
`SpotifyManager.PlayWithResult` starts individual tracks through their album context with a track offset,
avoiding desktop clients that accept a bare `uris` request but clear the player. Album lookup must succeed
before changing playback; Spotify may continue with later album tracks after the selected song. After one
play command, up to five playback-state reads at 400 ms intervals confirm the requested track/episode or
context is playing. Acceptance without confirmation is reported explicitly as unconfirmed; no play command is retried.
Spotify playback monitoring and Hue startup connection/status belong to their tool sessions, independently of dispatch.

## Validation and completion

Build all modules with locked packages:

```powershell
dotnet build Voxta.Modules.slnx -c Release -p:RestoreLockedMode=true -m:1
dotnet run --project tests/Tools.Tests -c Release -p:RestoreLockedMode=true
dotnet run --project tests/OpenWeather.Tools.Tests -c Release -p:RestoreLockedMode=true
dotnet run --project tests/Spotify.Tools.Tests -c Release -p:RestoreLockedMode=true
```

`Tools.Tests` is a standalone executable: assertions fail the process and successful checks print their names.
It covers SDK dispatch, metadata ownership, disabled/unknown tools, invalid argument envelopes, safe failures,
cancellation, and no automatic retry. It does not test live providers or host registration. `Spotify.Tools.Tests` exercises the compiled Spotify
catalog/handler against a fake manager: all 16 operations, mutation failures, input validation, missing state,
ambiguous devices, cancellation, metadata/settings defaults, ducking overlap and volume changes, session dispatch,
playback-only preflight, manual-start recovery guidance, paused/playing states, private name-to-ID resolution,
stable context identities, device switches, provider failures and recovery,
tools-only registration, dynamic availability, saved disable switches, no flag writes, disposal, tool-card settings, description overrides, defaults/migration, redirect validation, and
single-flow authentication settings. `SpotifyVoxtaOAuthChecks` covers automatic browser/desktop callbacks,
exact consent/exchange URI matching across transient provider instances, request-origin/path validation,
user/module isolation, expiry, changed credentials, overlapping-client guards, sign-out, cancellation, no retry,
encrypted storage, missing tokens, serialized refresh, and invalid grants. `SpotifyPlaybackChecks` uses the real SDK
with a fake HTTP transport to cover shuffle confirmation and ignored commands, library-save query serialization,
album-context requests, resolved track URIs, delayed confirmation, empty or
wrong playback, lookup failures, playlist contexts and cancellation without replaying commands. These checks make no Spotify network
calls and do not replace live browser/desktop acceptance testing. The user verified native desktop sign-in before
listener removal; automatic client switching still requires runtime acceptance after this change.

For each migration, add handler checks with fake domain clients for all operations, invalid inputs, provider failure,
and cancellation. Then test in Voxta with tools selected and legacy actions deselected: discovery/settings, host
permissions, successful and failed calls, multiple calls in one reply, cancellation, and results in the same agent
response. Verify no ActionInference requirement, duplicate notes, follow-up generation, or repeated side effects.
Test real map attachment display, Hue devices and emotion control,
Spotify playback and ducking against their providers before declaring behavioral parity.

Each externally visible migration increments the affected module's manifest version (use a prerelease while testing),
then follows `AGENTS.md`'s locked build, commit, push, publish, workflow, and release-asset verification flow. Update
the SDK reference and lockfile with the manifest range only if a newer API is required. Delete legacy files only
after the tools have been verified and the user authorizes removal.
