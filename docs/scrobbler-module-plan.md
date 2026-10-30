# Scrobbler module: implementation plan

21 October 2026. S0–S3 implemented in the working tree (notes below); not yet run against Last.fm or seen in the running app. Sources:
- `main` at `6a4eda4` plus the uncommitted Music module (U0–U2) in the working tree, whose media source this module reuses
- [music-module-plan.md](music-module-plan.md), [downloads-module-plan.md](downloads-module-plan.md), [generic-pod-visual-spec.md](generic-pod-visual-spec.md)
- the owner's brief on 21 October 2026: a Last.fm scrobbler that reads the same Windows API as the quick-settings media flyout (like the Android scrobblers that watch whatever is playing), with the user entering their own Last.fm API key in Settings
- the owner's answers on 21 October 2026: its own card that is hidden except for a **2-second flash** when a song is logged, showing "Scrobbled" and the song title, with **no icon and no logo** (S-01, S-02); **every app** scrobbles, with an ignore list (S-03); v1 is **scrobbling only**: no offline queue, no "now playing" status, no ListenBrainz, no Love button (S-04)
- the owner's second round on 21 October 2026: every remaining recommendation accepted (S-06–S-14). Every decision is now closed (§13).
- the Last.fm API docs (`last.fm/api`: desktop auth, `track.scrobble`, the scrobbling rules) [A: re-read at implementation time; the values below are from memory of those pages]

**S0 notes (21 October 2026)**
- In: `Modules/Scrobbler/ScrobbleModels.cs`, `ScrobbleMetadata.cs` and `ScrobbleTracker.cs`; `Tests/ScrobblerTests.cs` (default suite) and the `--scrobble-probe [seconds]` dry run. The only edit outside new files is two lines in `Tests/Program.cs`. No Music file was changed (the Music module is being built in parallel); the tracker only reads `MediaSessionSnapshot`, `MediaTrack`, `MediaTimeline` and `GsmtcMediaSource`.
- Nothing is registered or visible yet, and nothing talks to the network.
- Choices made while implementing:
  - **Only short bursts are backdated.** If a session had no usable song (empty title or artist) for longer than the 1.5 s settle, a song that then appears starts at that moment, not when the empty stretch began.
  - **Every play is orphaned when its session goes, including scrobbled ones,** so a scrobbled song whose session comes back is adopted and never sent again.
  - **The YouTube split needs an empty album:** a browser title `X - Y` becomes artist `X`, title `Y` only when the session reports no album. YouTube Music reports albums, so `Song - Remastered 2011` there is kept.
  - **Dropped rule:** "drop an album equal to the title or the artist" is gone. Singles and self-titled albums are real.
  - The Apple Music split (S-14) isn't written yet; it waits for a probe with Apple Music.
- Checks: tracker and metadata tests, including a 50-seed noise test (duplicate events, empty glitches, half-updated song changes, sessions re-created mid-song over ten songs) that asserts no song is scrobbled twice. The full suite passes in a separate copy of the repo, built away from the Music session's output folders.
- Live probe on 21 October 2026, 35 s: a YouTube video in an app with the **hashed AUMID** `F0DC299D809B9700` (the same one Music's U0 saw) reported title `Vachindamma Video Song | Geetha Govindam Songs | …`, artist `Aditya Music` (the label's channel), no album and **no duration**. A paused Brave live stream reported no duration either. Both committed as plays needing 4:00.
  - **Problem for S-07:** hashed AUMIDs weren't treated as browsers, and this title has no ` - ` anyway, so it would have scrobbled as artist "Aditya Music" with the full video title. **Resolved by the owner (S-15):** hashed AUMIDs get the browser rules, and a browser or hashed session with no album is skipped unless its title splits as `Artist - Song`. That also keeps live streams and reaction videos out.
- Not yet observed: Spotify, Apple Music, a natural song change, repeat one.

**S1 notes (21 October 2026)**
- In: S-15 in `ScrobbleMetadata`, and `Modules/Scrobbler/LastFm/LastFmCredentials.cs`, `LastFmClient.cs`, `LastFmAuth.cs`. Still nothing registered or visible.
- `LastFmClient.CallAsync` signs and posts any method. `ScrobbleAsync` maps replies to `Accepted / Ignored(reason) / Transient / ReconnectNeeded / BadKey / BadRequest` (§3.4). Network failures, timeouts and non-JSON replies are `Transient`; only the caller's own cancellation throws.
- `LastFmAuth.SignInAsync` follows §3.6: a wrong secret (error 13) fails before the browser opens; error 14 keeps polling; network blips while waiting keep polling; 4/15 → expired; 100 polls (5 minutes) → timed out. `Describe` gives the user-facing sentence for each failure.
- Choices made while implementing:
  - **` - Topic` channels are kept** even with no album: the artist is the real one and the title is the song, so they count as a successful cleanup under S-15.
  - **Error 8 (operation failed) is transient**, like 11/16/29. Any other unknown error drops the play (`BadRequest`), so nothing loops.
  - **Validation** accepts upper- or lower-case hex, trims pasted whitespace, and catches the key pasted into both boxes.
- Checks (default suite): validation messages; save/load/corrupt/delete against an in-memory store; redacted `ToString`; signatures against two vectors computed independently with Python's `hashlib` (one with non-ASCII artist and title); the full `track.scrobble` body; accepted / ignored (string and array forms) / every mapped error / non-JSON / offline / timeout / caller cancel; sign-in approved on the third poll, the exact approval URL, bad secret, bad key, offline, expired, blip, timeout and cancel.
- **Live check:** `--scrobble-probe [seconds] --send` asks for the key and secret on the console the first time, opens the approval page, keeps both in Credential Manager and then scrobbles for real. `--scrobble-probe --forget` deletes them. Not yet run against Last.fm: that needs the owner's API account.

**S2 notes (21 October 2026)**
- In: `Modules/Scrobbler/ScrobblerModule.cs` (`ScrobblerServices`, states, sending, retries, status, account, flash card, demo), `Controls/ScrobbleFlashView.cs`, `Config/ScrobblerSettings.cs`.
- Edits to shared files, each a few added lines next to the Music entries, with nothing of Music's changed: `Config/PetConfig.cs` (`Scrobbler` + load default), `Config/SettingsService.cs` (`ScrobblerEnabled`, `Scrobbler`, `UpdateScrobbler`, kept on reset, notified on load), `Modules/ModuleRegistry.cs` (after Music), `Modules/PodModuleAccess.cs` (`IPodDrawerHidden`), `State/PodLauncherController.cs` (the filter), `Tests/Program.cs` (`--ui-scrobbler`).
- Still no Settings page (S3): the module is off by default. In the real app it can only be turned on with `"Scrobbler": { "Enabled": true }` in `%APPDATA%\agPod\config.json`, after connecting once with `--scrobble-probe --send` (both use the same Credential Manager entries).
- Choices made while implementing:
  - **`ConnectAsync` stores the key and secret only after Last.fm approves**, so a wrong secret never gets saved. `Disconnect(forgetKey)` deletes the session, or everything.
  - **Account problems stop the module** (`ReconnectNeeded`, `CheckKey`): the source is dropped until the account changes. They're kept in memory only, so a restart tries once more and lands in the same state.
  - **The status line shows the latest outcome:** a problem ("ignored", "rejected", "n plays lost") until the next accepted scrobble replaces it with "Last scrobble: <title> · <time>".
  - Sends go one at a time from an outbox; a retry re-enters the outbox when its time comes.
  - On sleep the tracker pauses; on resume only the source is rebuilt, so plays carry over through adoption.
- Checks:
  - default suite: not connected → no source; connect (browser, both entries stored, listening); a rejected secret stores nothing; disconnect; accepted → 2 s flash then hidden; new content key per scrobble; hover hold, 1 s after leaving, click ends it; ignored → no flash with the reason; offline → retries at +1 and +5 min, then lost, no fourth try; a successful retry flashes and replaces the lost status; error 9 → Reconnect needed; error 26 → Check your API key; disabling mid-song sends nothing and stops the timer; the ignore list; drawer exclusion and registry order
  - `--ui-scrobbler`: hidden at rest; flash is 150 × 40 beside Antigravity's Mini (shell 199); two lines inside 134 DIP; no icon; long titles ellipsise; hides after 2 s; not in the drawer. Previews in `obj/scrobbler-flash.png` and `obj/scrobbler-long.png`.
  - `--ui-launcher`, `--ui-host`, `--ui-downloads` and `--ui-music` still pass with the sixth card module.
- Not yet seen: the flash in the running app, and whether its appearance nudges the Music card sideways (§7).

**S3 notes (21 October 2026)**
- In: `Views/SettingsWindow.Scrobbler.cs` (Modules card with toggle and ⚙, the Scrobbler page, two Demo buttons), the `purge-scrobbler-data` command in `App.xaml.cs` and its `[UninstallRun]` line in `installer.iss`, and README feature and privacy lines. `ScrobblerModule` gained `SavedApp` and `StopDemo`.
- Edits to shared files: one-line hooks in `Views/SettingsWindow.xaml.cs` (initialise, dispose, load, the `scrobbler` page in `NavigateTo`, stop demo), next to Music's; nothing of Music's changed.
- The page:
  - **Not connected:** step 1 with a **Create API account** button (opens `last.fm/api/account/create`), step 2 with the **API key** box and a **Shared secret** password box, and **Connect to Last.fm**. Pasted values are validated before anything is sent; Last.fm's own failures show `LastFmAuth.Describe`'s sentence.
  - **Waiting:** "Waiting for you to approve agPod in the browser…" with **Cancel**.
  - **Connected:** "Connected as @username", **Disconnect** and **Disconnect and forget the key**, and the note about revoking on last.fm.
  - **Reconnect needed / Check your API key:** back to the setup view with the saved key filled in. An empty secret box reuses the saved secret for the same key, and the button reads **Reconnect to Last.fm** after an invalid session.
  - Connecting also turns the module on.
  - **Apps:** one row per app seen this session or already excluded; the toggle means "scrobble it". The note explains the browser rule (S-15).
  - The module's status line, then the privacy note.
- Checks:
  - `--ui-scrobbler` now also drives the page: setup shown while not connected; a bad key is rejected with the 32-character message; connect against a fake Last.fm; connected view, secret box cleared, session stored, status line follows the module, Modules card and Demo section present; disconnect-and-forget empties the store. Screenshots: `obj/scrobbler-settings-setup.png`, `obj/scrobbler-settings-connected.png`.
  - Default suite, `--ui-music`, `--ui-downloads`, `--ui-launcher` and `--ui-host` still pass (the Music and Downloads UI tests open the Settings window, which now builds this page too).
  - `purge-scrobbler-data` itself isn't run by a test (it exits the process); it only calls `LastFmCredentials.DeleteAll`, which the suite covers.
- **Resource check** (§6, partial): the `--scrobble-probe` dry run on real sessions used **78 ms of CPU over 60 s (0.13 % of one core)** for the whole test process, including its 30-second status printout and the .NET runtime. That bounds the tracker's cost; the module itself adds no polling. The in-app "module on vs off" memory comparison and the hour of Spotify in §6 are still to do.
  - The same probe showed S-15 working: a hashed-AUMID YouTube video (`LYRICAL: Kaise Hua | Kabir Singh | …` by `T-Series`, no album) and the paused Brave stream never became plays.
- Still to do before calling v1 done: a real connect and scrobble with the owner's API account, the flash in the running app (and §7's nudge question), the §9 manual matrix, and the in-app resource comparison.

**Legend**
- **[V]**: verified in the repo.
- **[A]**: an assumption to check during implementation.
- **[S-nn]**: a decision. §13 lists them all.

---

## 1. Summary

A background module that **scrobbles to Last.fm whatever Windows' media controls report as playing**: Spotify, Apple Music, Media Player, browsers (YouTube, YouTube Music, SoundCloud…), VLC with the SMTC plugin, anything in the flyout.

- **Source:** Windows' Global System Media Transport Controls (GSMTC), through the Music module's existing `IMediaSource` / `GsmtcMediaSource`. It works whether or not the Music card is on.
- **Rules:** Last.fm's own. A song counts once it has been **listened to for half its length or 4 minutes, whichever comes first**, and only if it is **longer than 30 seconds**.
- **Account:** the user creates their own Last.fm API account, pastes the **API key and shared secret** into Settings, then approves Pod once on last.fm in the browser. Pod never sees the Last.fm password. The session key it gets back doesn't expire.
- **UI:** an M (150 DIP) card that is **hidden all the time** except for **2 seconds** after each accepted scrobble, when it reads `Scrobbled` over the song title. No icon, no logo, no expanded state [S-01, S-02].
- **Not in v1** [S-04]: offline queue (a play that can't be sent is lost), "Scrobbling now" status on the profile, ListenBrainz, loving tracks, scrobble history.

## 2. What exists in the repo

| # | Finding | Evidence |
|---|---|---|
| R1 | `IMediaSource` exposes immutable `MediaSessionSnapshot`s (session id, AUMID, cleaned title/artist/album, state, kind, rate, timeline) and raises `Changed` on the UI thread. No WinRT types leak out. | [V] `Modules/Music/IMediaSource.cs`, `MediaModels.cs` |
| R2 | `GsmtcMediaSource.CreateAsync(dispatcher)` can be created more than once; each instance owns its own session manager and event subscriptions. | [V] `Modules/Music/GsmtcMediaSource.cs:41-60` |
| R3 | A session that disappears and comes back gets a **new** `SessionId` (`"s" + ++_nextId`). Plays must not be keyed by session id alone. | [V] `GsmtcMediaSource.cs:110` |
| R4 | Timelines are unreliable: one app's timeline reset to `0:00 of unknown` mid-song and stayed that way. A YouTube live stream reported no duration. | [V] Music plan, U0 notes |
| R5 | `MediaText.Clean` strips format/control characters, collapses whitespace and caps text at 200 characters with an ellipsis. | [V] `MediaModels.cs:54-75` |
| R6 | `MusicModule.AppName(appId)` turns an AUMID into a readable name; hashed AUMIDs become "Media". | [V] `MusicModule.cs:279-291` |
| R7 | Secrets go through `ISecretStore` / `CredentialManagerStore` (Windows Credential Manager, local machine, never roaming). Calendar already stores a **user-supplied** OAuth client there (`OAuthClientStore`, target `agPod/google-client`) with a `Validate` method for pasted values. | [V] `Security/SecretStore.cs`, `Modules/Calendar/Google/OAuthClient.cs` |
| R8 | Calendar's sign-in opens the system browser and waits up to 5 minutes; it never logs tokens or the provider's raw error text. | [V] `GoogleAuthService.cs` |
| R9 | Services pattern: a `…Services` class of replaceable delegates (`Clock`, `WallClock`, `CreateSource`…), swapped with `UseServices` before `Start`. | [V] `MusicServices` |
| R10 | Settings pattern: `AppConfigData.<Module>`, `SettingsService.<Module>Enabled` + `Update<Module>`, kept on reset; pages are `Views/SettingsWindow.<Module>.cs`. | [V] `Config/SettingsService.cs:173-183`, Music plan R6 |
| R11 | The "All modules" drawer lists **every enabled `IPodCardModule`**, and a module without `IPodModuleAccess` gets the `Today` (calendar) glyph. A module with no icon needs a way to stay out of the drawer. | [V] `State/PodLauncherController.cs:18`, `Controls/PodLauncherView.cs:98-109` |
| R12 | Uninstall cleanup runs `agPod.exe purge-calendar-data` from the installer. | [V] `installer.iss:52`, `App.xaml.cs:57` |
| R13 | Normal M card: 150 × 40, padding 8/5, text stack 13-high subtitle (SemiBold 10) + 1 + 16-high title (SemiBold 12). | [V] generic spec lines 23–37 |
| R14 | Test harness: default suite plus `--ui-<module>` preview modes and `--music-probe` for live GSMTC dumps. | [V] `Tests/Program.cs:39-51` |

## 3. Behaviour

### 3.1 What gets scrobbled [S-03]

- **Every session**, except:
  - apps on the Scrobbler's own **ignore list** (by AUMID, case-insensitive; separate from the Music card's list, because hiding an app from the card and not scrobbling it are different wishes)
  - `MediaKind.Image` sessions
  - songs with an empty title or artist after cleanup (§5.3)
- Several apps playing at once each scrobble independently.
- **Threshold:** let `d` be the song's duration.
  - `d` known and `d ≤ 30 s` → never scrobbled.
  - `d` known and `d > 30 s` → scrobbled once **listened time ≥ min(d / 2, 4 min)**.
  - `d` unknown (live streams, apps with no timeline) → scrobbled once listened time ≥ **4 min** [S-08]. If a duration arrives later in the play, the real rule takes over.
- **Listened time** is monotonic time spent in the `Playing` state, not position changes. Pausing stops the clock. Seeking doesn't add time. Playback rate is ignored (1.5× still counts wall time) [A: Last.fm doesn't define this].
- **When it's sent:** the moment the threshold is crossed, mid-song, like the Android scrobblers. The timestamp is the play's **start**, in UTC.

### 3.2 Life of one play

Plays are tracked per live session. A play's identity is `normalize(artist) + normalize(title)`, where `normalize` trims, lower-cases (invariant culture) and collapses whitespace. The album and duration are **details**: they can change during a play without restarting it.

| State | Entered when | Leaves when |
|---|---|---|
| **Candidate** | The session's identity differs from its current play's identity (or there is no play) | Identity stable for **1.5 s** with title and artist non-empty → **Playing/Paused play**; identity changes again → new candidate |
| **Play (counting)** | Committed from a candidate. Start time = the moment the identity first changed (§3.3), so the settle wait costs no listened time | Threshold crossed → **Scrobbled**; identity changes → ends unsent; session gone for longer than the grace period → ends unsent |
| **Scrobbled** | The request was handed to the sender (§3.4) | Identity changes, a repeat is detected (§3.3), or the session is gone past the grace period → ends |

- A play's `Scrobbled` flag flips **once** and never resets. Nothing in this module can send the same play twice.
- A play that ends before its threshold is simply dropped. Nothing is sent for it.

### 3.3 Event noise ("double events")

GSMTC fires several events per real change, and some carry half-updated data (Music plan §3.3, R3, R4). The rules:

| Noise | Example | Handling |
|---|---|---|
| **Burst at a song change** | `title=B artist=A` (new title, old artist), then `artist=B`, then album, then timeline | 1.5 s settle (§3.2): the mixed state never lasts long enough to commit. Start time is backdated to the first changed snapshot. |
| **Repeats with nothing new** | Playback info, timeline or thumbnail events for the same song | Identity unchanged → only state, duration and album are updated. |
| **Late details** | Album arrives after the commit, duration arrives at 0:20, casing changes | Details update the play in place. The album and duration sent are the latest ones at scrobble time. |
| **Session drops and returns** | Between songs or around Spotify ads the session is removed and re-added under a new `SessionId` (R3), or reports `Stopped`/`Changing` briefly | A play whose session vanished is **orphaned**, not ended, for a **10 s grace period**. A new session from the **same AUMID with the same identity** within the grace adopts it and keeps counting. `Stopped`/`Closed` for longer than 10 s ends the play. `Changing` counts as paused. |
| **Timeline that resets or vanishes** | The R4 app: position jumps to `0:00` and the duration disappears mid-song | Not a repeat: the duration known earlier in the play is kept, and a position reset that loses the duration is ignored. |

**Repeat one** (same song again, identity unchanged): a **new play** starts when the reported position drops by at least 10 s to under 5 s, the duration is known before and after the drop, **and** the current play has already been scrobbled or has at least 30 s listened. Its start time is `now − reported position`. A backward seek that doesn't meet all three conditions stays in the same play. [A: some apps send no timeline event on a repeat; then the repeat is missed. Acceptable for v1.]

**Sleep:** on `PowerModes.Suspend` every counting play is treated as paused, so time asleep never counts. On resume the source is rebuilt (as Music does) and plays are adopted by the grace rule.

### 3.4 Sending and results

One `track.scrobble` request per scrobbled play (v1 has no batching; S-04). Outcomes:

| Result | What happens | Shown |
|---|---|---|
| Accepted (`accepted = 1`) | Done | **The flash** (§3.5); status "Last scrobble: <title> · just now" |
| Ignored by Last.fm (`ignored = 1`, e.g. artist/track filtered, daily limit) | Done, no retry | No flash; status "Last.fm ignored <title>: <reason>" (mapped from the ignore code, never the raw text) |
| Network error, timeout, Last.fm error 11 (offline), 16 (temporary), 29 (rate limit) | **Short in-memory retry**: 1 min, then 5 min, then dropped [S-06]. Nothing is written to disk; quitting Pod drops it | No flash; after the last try, status "Couldn't reach Last.fm · 1 play lost this session" |
| Error 9 (invalid session key) or 4 (auth failed) | Stop sending; module state **Reconnect needed** | Settings status and a "Reconnect" button |
| Error 10 (invalid API key), 26 (suspended key), 13 (invalid signature, i.e. wrong secret) | Stop sending; module state **Check your API key** | Settings status |
| Error 6 (invalid parameters) | Drop this play | Status shows the title that failed |

There is **no "now playing" call** in v1 (S-04).

### 3.5 The flash card [S-01, S-02]

- Hidden at all times except after an **accepted** scrobble.
- On acceptance: the card appears (the host's normal 300 ms morph), stays **2 s**, then hides.
- **Another acceptance during a flash** (two apps, or a short song): the card switches to the newer song with a cross-fade and the 2 s restart.
- **Hover** holds the flash. On leaving, it hides after **1 s** if the 2 s have already passed.
- **Click** ends the flash at once. Nothing opens [S-12].
- No expanded state: hover never grows the card.
- Not listed in the "All modules" drawer: it has no icon and nothing to control [S-11] (§5.7, R11).
- Privacy mode doesn't apply, as for Music [S-13].

### 3.6 Connecting to Last.fm [S-05]

1. **Create API account** (button opens `https://www.last.fm/api/account/create`). Help text: "Name it anything, e.g. Pod. Leave the callback URL empty."
2. Paste **API key** and **Shared secret**, then **Save**. Both are 32 hex characters. Whitespace is trimmed on paste, and a wrong length, a non-hex character or the same value in both boxes gets an inline message.
3. **Connect**: `auth.getToken` (a signed call, so it also proves the secret is right; error 13 → "The shared secret doesn't match this API key"). Then Pod opens `https://www.last.fm/api/auth/?api_key=…&token=…` in the default browser.
4. While the user approves, the page shows "Waiting for you to approve in the browser…" with **Cancel**. Pod polls `auth.getSession` every 3 s for up to **5 minutes** (the token is valid for 60). Error 14 (not yet approved) keeps polling; 15 (expired) stops with "The request expired. Try again."
5. Success → session key and username saved (§5.6); the page shows **Connected as @username** and **Disconnect**.
6. **Disconnect** deletes the session key (and optionally the key and secret) and says: "To remove Pod's access completely, revoke it on last.fm under Settings → Applications." Last.fm has no revoke API for desktop sessions [A].

The module does nothing (no GSMTC subscription) unless it is **enabled and connected**.

### 3.7 Notifications

None. The flash is the only feedback; problems show on the Settings page.

## 4. Visual specification (M = 150, generic tokens)

**Flash, Normal M (150 × 40):**
- Surface `#EDEDED` (the neutral Downloads uses), black text. No Last.fm red: that would be branding [S-10].
- No icon, glyph or logo. The text column runs the full card: x = 8 to 142 (**134 wide**).
- Line 1: `Scrobbled`, SemiBold 10, 13 high.
- Gap 1.
- Line 2: the song title, SemiBold 12, 16 high, end ellipsis. The artist is not shown [S-02].
- Vertically 5 + 13 + 1 + 16 + 5.
- **Accessibility:** automation name "Scrobbled <title> by <artist>".

## 5. Architecture

```
ModuleRegistry ─► ScrobblerModule : IPodCardModule, IModuleLifecycle   (no IPodModuleAccess → not in the drawer)
                    │ Presentation (Hidden / 2 s flash) · one DispatcherTimer for the next deadline
                    │ CreateContentView → ScrobbleFlashView
                    ├─ IMediaSource              its own GsmtcMediaSource instance (R2)
                    ├─ ScrobbleTracker           pure state machine (§3.1–3.3), monotonic clock, no I/O
                    ├─ ScrobbleMetadata          per-app cleanup before identity (§5.3)
                    ├─ LastFmClient              signing, track.scrobble, error mapping (HTTP only)
                    ├─ LastFmAuth                getToken → browser → poll getSession
                    └─ LastFmCredentials         API key/secret + session in ISecretStore
Config/ScrobblerSettings (in config.json) ─ Settings → Modules → Scrobbler page
```

**New files** (rough size):

| File | Purpose | ~Lines |
|---|---|---|
| `Modules/Scrobbler/ScrobbleModels.cs` | `ScrobblePlay`, `ScrobbleRequest`, identity normaliser | 70 |
| `Modules/Scrobbler/ScrobbleTracker.cs` | Candidates, plays, adoption, threshold, repeat detection, `NextDue` | 300 |
| `Modules/Scrobbler/ScrobbleMetadata.cs` | Cleanup rules (§5.3) | 90 |
| `Modules/Scrobbler/LastFm/LastFmClient.cs` | Signed POSTs, `track.scrobble`, response and error parsing | 180 |
| `Modules/Scrobbler/LastFm/LastFmAuth.cs` | Desktop auth flow with polling and cancel | 110 |
| `Modules/Scrobbler/LastFm/LastFmCredentials.cs` | Store, load, validate, delete; redacted `ToString` | 80 |
| `Modules/Scrobbler/ScrobblerModule.cs` | Services, lifecycle, sending, retry, status, flash presentation, demo | 280 |
| `Controls/ScrobbleFlashView.cs` | Two text lines | 50 |
| `Config/ScrobblerSettings.cs` | Settings model | 20 |
| `Views/SettingsWindow.Scrobbler.cs` + XAML page | Keys, connect, status, ignore list | 220 |
| `Tests/ScrobblerTests.cs`, `Tests/ScrobblerUiTests.cs` (`--ui-scrobbler`, `--scrobble-probe`) | Tests, previews, live probe | 500 |

**Edits:**
- `ModuleRegistry`: register after Music.
- `SettingsService`: `ScrobblerEnabled`, `Scrobbler`, `UpdateScrobbler`, kept on reset, notify on load; `AppConfigData.Scrobbler` with `??= new()` on load.
- `PodLauncherController.Refresh`: skip modules marked with a new empty `IPodDrawerHidden` interface (in `Modules/PodModuleAccess.cs`). Filtering on `IPodModuleAccess` would have dropped the test harness's `ProbeCardModule`.
- `SettingsWindow.xaml(.cs)`: Modules card and page.
- `App.xaml.cs` + `installer.iss`: a `purge-scrobbler-data` command run at uninstall (§5.11).
- README: module description and a privacy line.

### 5.1 Media source
- The module creates **its own** `GsmtcMediaSource` (R2) on activate and disposes it on deactivate, so the Music card can be off. Cost: a second set of GSMTC subscriptions while both modules are on (event handlers only; snapshots are small and thumbnails are never opened).
- Rebuilt on resume from sleep, as Music does.
- [A] Later, a shared ref-counted source could serve both modules. Not worth the refactor in v1.

### 5.2 `ScrobbleTracker` (pure, fully unit-tested)
- **Inputs:** `Update(snapshots, now, wallNow)`, `Tick(now, wallNow)`, `Suspend(now)`, `SetIgnored(appIds)`, `Clear()`.
- **Output:** `IReadOnlyList<ScrobbleRequest> TakeDue()`. Each request carries the play id, artist, title, album (may be empty), duration (or null) and start time (UTC, Unix seconds). The tracker marks the play `Scrobbled` when it hands the request out.
- **`NextDue(now)`:** the earliest of a candidate's settle deadline, a counting play's threshold (`playingSince + remaining`), an orphan's grace expiry. Null when nothing is playing or settling, so the timer stops.
- **Per-session state:** current candidate (identity, details, first-changed time mono + wall, last-change time), current play (id, identity, details, start wall time, listened, `playingSince`, last reported position + duration, `Scrobbled`), and the orphan list (play, AUMID, orphaned-at).
- **Duration:** `MediaTimeline.Duration` when `HasDuration`; a play keeps the last known duration if the timeline later loses it (R4).
- **Wall time** is used only for the start timestamp: `startWall = wallNow − (now − startMono)`.

### 5.3 `ScrobbleMetadata`
Runs on the cleaned title/artist/album before identity is computed. v1 rules [S-07, S-14]:
- **Every app:** trim.
- **Browsers** (Chrome, Edge, Brave, Firefox, Opera, Vivaldi, Zen, Arc) **and hashed AUMIDs** (Firefox-family browsers and PWAs) [S-15]:
  - artist ending in ` - Topic` (YouTube Music auto-channels) → strip the suffix and keep the song, album or not
  - title with a trailing `(Official Video)`, `(Official Music Video)`, `(Official Audio)`, `(Lyrics)`, `(Lyric Video)`, `[Official Video]`, `(Visualizer)`, `(HD)`… (case-insensitive, stacked tags too) → strip it
  - an album is reported (YouTube Music and other music sites) → sent as reported, so `Song - Remastered 2011` keeps its ` - `
  - no album, and a title of the form `X - Y` (or `X – Y`, `X — Y`) → artist `X`, title `Y`
  - no album and no split → **not scrobbled** (a video, live stream or anything else that can't be told apart from a song)
- **Apple Music:** if the artist contains ` — ` and the album is empty → split into artist and album. **Only enabled after the probe (§10, S0) confirms Apple Music's format** [A].
- **Titles at the 200-character cap** (they end in `…` from `MediaText.Clean`) are not scrobbled.

### 5.4 `LastFmClient`
- **Endpoint:** `POST https://ws.audioscrobbler.com/2.0/`, `application/x-www-form-urlencoded`, `format=json`. HTTPS only.
- **Signature:** take every parameter except `format` and `callback`, sort by name (ordinal), concatenate `name + value` for each, append the shared secret, MD5 the UTF-8 bytes, lower-case hex → `api_sig`.
- **`track.scrobble`:** `artist[0]`, `track[0]`, `timestamp[0]`, `album[0]` (when known), `duration[0]` (seconds, when known), `api_key`, `sk`, `method`, `api_sig`. Indexed names keep batching possible later.
- **Parsing:** `scrobbles.@attr.accepted` / `ignored` and `scrobble.ignoredMessage.code` → `ScrobbleOutcome` (Accepted, Ignored(reason), Transient, ReconnectNeeded, BadKey, BadRequest). Top-level `{"error": n}` → the §3.4 table. Non-JSON or HTTP 5xx → Transient.
- **HTTP:** its own static `HttpClient`, 15 s timeout, `User-Agent: agPod/<version>` (Last.fm asks clients to identify themselves).
- Never logs request bodies, the session key, the secret or Last.fm's raw message.

### 5.5 `LastFmAuth`
- `GetTokenAsync` → `BuildAuthUrl(token)` → `WaitForSessionAsync(token, openBrowser, cancel)`, polling `auth.getSession` every 3 s for at most 5 minutes.
- Returns `AuthResult(Error, Session?)` with errors `Cancelled`, `TimedOut`, `Expired`, `BadKey`, `BadSecret`, `Network`, `Unexpected`, mirroring `GoogleAuthService`'s shape.

### 5.6 `LastFmCredentials`
- `agPod/lastfm-api`: JSON `{ apiKey, secret }`.
- `agPod/lastfm-session`: JSON `{ sessionKey, username }`.
- Both in `CredentialManagerStore` (R7). `config.json` holds no secrets.
- `Validate(apiKey, secret)` returns a user-facing message or null (the §3.6 step 2 rules).
- Records redact themselves in `ToString`, like `TokenSet`.

### 5.7 `ScrobblerModule`
- **`ScrobblerServices`:** `Clock`, `WallClock`, `CreateSource`, `Http` (handler for tests), `Secrets`, `OpenBrowser`, `UseSystemEvents`.
- **Lifecycle:** active only while **enabled and connected**. Activate builds the source; deactivate disposes it and calls `tracker.Clear()`. Changing the key, disconnecting or toggling the module re-evaluates immediately.
- **Loop:** on `Changed` or the timer → `tracker.Update/Tick` → send every request from `TakeDue()` (fire-and-forget on the UI thread's async context, one at a time) → apply the outcome (§3.4) → reschedule from `min(tracker.NextDue, next retry, flash end)`.
- **Presentation:** `NormalSize = Medium`. Hidden unless flashing. Flashing → `Normal`, `#EDEDED`, `ContentKey = $"flash|{playId}"`. `SetHovered` holds the flash. `OnCardClicked` ends it.
- **Status** (for Settings): `Not connected`, `Waiting for music`, `Last scrobble: <title> · <time>`, `Reconnect needed`, `Check your API key`, `Couldn't reach Last.fm · n plays lost this session`, plus the AUMIDs seen this session for the ignore list.
- **Demo kinds:** `Flash`, `FlashLongTitle`.

### 5.8 `ScrobbleFlashView`
Code-only control with two `TextBlock`s using `PodSubtitleStyle` and `PodTitleStyle`. `Apply(title, artist)` sets the text and the automation name.

### 5.9 Settings
- **Stored:** `AppConfigData.Scrobbler`: `Enabled` (default **false**), `IgnoredApps` (list of AUMIDs, default empty).
- **Modules page:** a "Scrobbler" card with a toggle and ⚙ → **Scrobbler page:**
  - enable toggle
  - **Last.fm account:** the §3.6 flow (Create API account, API key, shared secret as a password box, Save, Connect / Waiting… / Connected as @username, Disconnect)
  - **Apps:** the apps seen this session (`MusicModule.AppName`) with a "Don't scrobble" checkbox each
  - **Status line** from §5.7
- **Reset to defaults** keeps Scrobbler settings and never touches the stored credentials.

### 5.10 Security and privacy
- **What leaves the machine,** only after the user connects: artist, title, album, duration and start time of each song that passes the threshold, sent to `ws.audioscrobbler.com` over HTTPS. Nothing else, and nothing for ignored apps.
- The API secret and session key live only in Credential Manager. They are never logged, shown again after saving (the secret box shows dots), put in URLs, or sent in exceptions.
- The auth page URL carries only the public API key and the one-time token.
- Metadata is website-supplied for browsers. It is cleaned (R5) and sent as form fields, never interpolated into anything.
- README privacy line: "When the Scrobbler is connected, the title, artist, album and duration of songs you listen to are sent to Last.fm under your account."

### 5.11 Uninstall
`agPod.exe purge-scrobbler-data` deletes both Credential Manager entries. The installer runs it next to `purge-calendar-data` (R12). There is nothing to revoke server-side (§3.6 step 6).

## 6. Resource budget (acceptance targets)

| Situation | What runs | Target |
|---|---|---|
| Enabled, not connected | Nothing | 0 % CPU, no GSMTC subscriptions |
| Connected, nothing playing | GSMTC event handlers only; no timer | 0.0 % CPU; < 1 MB extra private memory |
| Playing | One timer at the next deadline (settle, threshold, grace); no per-second tick | ≈ 0 % average CPU |
| Scrobble | One HTTPS POST per song (~1 KB) + a 2 s flash (two 300 ms morphs) | brief spike only |

Checked with Process Explorer over an hour of Spotify, with the Music card both on and off.

## 7. Layout with other modules

- **Registry order:** Antigravity, Calendar, Pomodoro, Downloads, Music, **Scrobbler**. The flash sits to the right of the Music card.
- **Shell width:** Scrobbler alone 156; everything at normal width 768 + 3 + 150 = **921** [A: confirm how the window's maximum width is computed from the registry].
- [A] Check in the running app that a flash appearing or disappearing doesn't make the other cards jump. If the shell re-centres, the Music card will nudge sideways for each flash; if that looks bad, consider registering the Scrobbler first or anchoring the flash differently.

## 8. Edge cases

| Case | Behaviour |
|---|---|
| Two apps playing | Each scrobbles independently; the flash shows the latest acceptance |
| Two browser tabs from the same browser | Separate sessions, separate plays; adoption needs the same identity, so they don't steal each other's plays |
| Song skipped at 20 s | Play ends unsent |
| Seek to the end | Listened time doesn't jump; no scrobble unless the threshold was really reached |
| Paused for an hour, then resumed | Same play; the clock resumes |
| Repeat one | §3.3 rule; missed if the app sends no timeline event |
| Timeline resets mid-song | Not a repeat (§3.3) |
| Live radio in an app, title changes per song | Each title is a play with unknown duration → scrobbled after 4 min of each [S-08] |
| Live stream in an app with a fixed title for hours | One play, scrobbled once after 4 min |
| Browser video or live stream with no album | Skipped unless the title splits as `Artist - Song` [S-15] |
| Spotify ads | Usually an empty artist → never committed [A: probe] |
| Podcasts | Scrobbled like songs; the user can ignore the app |
| Very long titles (≥ 200 chars) | Not scrobbled (§5.3) |
| App closes mid-song | Orphaned for 10 s, then dropped (unsent if below the threshold) |
| Sleep mid-song | Time asleep doesn't count; play adopted on resume |
| Offline at threshold | 2 retries over ~6 minutes in memory, then lost [S-06] |
| Key revoked / session invalid | Sending stops; Settings asks to reconnect |
| Daily limit (2,800/day) | Last.fm ignores; status says so |
| Module turned off mid-song | Tracker cleared; nothing sent for the current song |
| Pod quits mid-song | Nothing sent for the current song (no persistence, S-04) |

## 9. Testing

- **Tracker** (fake clock, scripted snapshots), the core of the module:
  - title-then-artist burst → one play with the right artist, start time at the first changed snapshot
  - repeated identical events → nothing new
  - album and duration arriving late → same play, latest details sent
  - session removed and re-added with a new id within 10 s → one play; after 11 s → the old play dropped
  - thresholds: 3-minute song at 1:30; 10-minute song at 4:00; 25 s song never; unknown duration at 4:00; duration arriving mid-play switches the rule
  - pause stops the clock; seek forward doesn't add time
  - repeat one → two scrobbles; backward seek → one; timeline reset that loses the duration → one
  - two sessions at once; ignored app; `Image` kind skipped; empty artist never commits
  - `Suspend` excludes sleep time
  - `NextDue` is null when idle, and matches each deadline
  - no sequence of events produces two requests for one play (a randomised event-order test over the scripted cases)
- **Metadata:** each §5.3 rule, and that a non-browser app is left alone.
- **Client:**
  - signature against a hand-computed vector (sorted names, `format` excluded, UTF-8 artist with non-ASCII characters)
  - request body contents through a fake `HttpMessageHandler`
  - parsing accepted, ignored (each code), and errors 4/6/9/10/11/13/16/26/29, non-JSON, 5xx, timeout
- **Auth:** token → poll (14, 14, success); expired (15); cancel; 5-minute timeout; bad secret (13) on `getToken`.
- **Credentials:** validation messages; save/load/delete against an in-memory `ISecretStore`; `ToString` redacted.
- **Module:**
  - not connected → no source created
  - accepted → flash for 2 s then hidden; ignored → no flash; second acceptance restarts the flash with a new `ContentKey`
  - hover holds, click ends
  - transient → retries at 1 and 5 min, then the lost counter; 9 → Reconnect needed and no further sends
  - disable mid-play → nothing sent
- **Launcher:** a card module without `IPodModuleAccess` isn't listed; the five existing modules still are.
- **UI** (`--ui-scrobbler`, previews `obj/scrobbler-*.png` at 100/125/150 % DPI): 150 × 40, text column 134 wide, long-title ellipsis, beside the Music card.
- **Live probe:** `--scrobble-probe [seconds]` runs the real GSMTC source through the tracker and prints each candidate, commit, adoption and "would scrobble" line **without any network call**. `--send` adds real sends with the stored credentials.
- **Manual matrix:** Spotify (Store and installer builds), Apple Music, YouTube and YouTube Music in Chrome/Edge, Firefox, Windows Media Player, VLC. Cover natural song ends, skips, seeks, repeat one, pause, closing the app, sleep, offline (Wi-Fi off at the threshold), and a revoked session. Check each scrobble on the Last.fm profile.

## 10. Milestones (behind the module toggle, default off)

| M | Scope | Exit |
|---|---|---|
| S0 | `ScrobbleModels`, `ScrobbleTracker`, `ScrobbleMetadata`, `--scrobble-probe` (dry run) | Tracker tests pass; a probe session with Spotify, a browser and (if available) Apple Music prints the right plays; Apple Music's artist/album format recorded here |
| S1 | `LastFmClient`, `LastFmAuth`, `LastFmCredentials` | Client/auth tests; `--scrobble-probe --send` scrobbles a real song to a test account |
| S2 | `ScrobblerModule`, `ScrobbleFlashView`, registry, launcher filter, settings model | Module tests; `--ui-scrobbler` previews; the flash appears in the running app |
| S3 | Settings page, uninstall purge, README/privacy line, resource check | Full suite + §6 targets + the manual matrix |

**Rough effort:** ~1 day for S0 (the tracker is most of the risk), ~0.5–1 day for S1, ~1 day for S2, ~1 day for S3.

## 11. Risks

| Risk | Mitigation |
|---|---|
| Messy metadata (YouTube channel names, Apple Music's combined artist field) produces wrong scrobbles | §5.3 rules with tests; the probe records real formats in S0; per-app ignore list |
| Half-updated events commit a wrong song | 1.5 s settle; the burst cases in §9 |
| Double scrobbles | One-way `Scrobbled` flag per play; adoption by AUMID + identity; the randomised event-order test |
| Unreliable timelines make repeats look like seeks or the other way round | Strict repeat rule (§3.3); a missed repeat is the accepted failure, never a double |
| Plays lost while offline or when Pod quits | Accepted for v1 (S-04); the lost counter makes it visible; an offline queue is the first item in §12 |
| Users find the API account step confusing | One button to the form, the help line, validation on paste, a signed `getToken` that catches a wrong secret at once |
| A second GSMTC source doubles event handling | Handlers only, no thumbnails; measured in §6; shared source later if needed |
| Last.fm API details differ from these notes | [A] re-read the docs at S1; the client is isolated and tested against recorded responses |

## 12. Future (not v1)

In rough order of value:
1. **Offline queue:** persist pending scrobbles to `%APPDATA%\agPod\scrobbles.json` (DPAPI not needed; no secrets), send in batches of 50, drop after 14 days (Last.fm ignores older timestamps).
2. **"Scrobbling now"** via `track.updateNowPlaying` after the settle.
3. **Love** on the expanded Music card (`track.love`), and showing the Last.fm-corrected names.
4. **ListenBrainz** as a second sink behind an `IScrobbleSink` interface (user token, JSON API).
5. **Shared media source** with the Music module.
6. **History** list of recent scrobbles in Settings.

## 13. Decision register

### Decided by the owner (21 October 2026)

| ID | Decision | Outcome |
|---|---|---|
| — | Source | Windows GSMTC, the same as the quick-settings media flyout |
| S-01 | Where it shows | Its own module and card, hidden except for a 2 s flash after each accepted scrobble |
| S-02 | Flash content | `Scrobbled` + the song title on an M (150) card; no icon, no logo |
| S-03 | Which apps | Every app scrobbles; the user can ignore apps in Settings |
| S-04 | v1 scope | Scrobbling only: no offline queue, no "now playing", no ListenBrainz, no Love |
| S-05 | Credentials | The user enters their own API key and shared secret in Settings, then approves once in the browser; no password, no key shipped with the app |
| S-06 | Failed sends | Retried twice, in memory only (after 1 and 5 min), then counted as lost |
| S-07 | Browser/YouTube metadata | Cleaned in v1 with the light §5.3 rules, so YouTube doesn't log channel names as artists |
| S-08 | Songs with no known duration | Scrobbled after 4 minutes of listening |
| S-09 | Video sessions | Included (they're in the flyout, and S-03 says every app); only `Image` sessions are skipped |
| S-10 | Flash colour | Neutral `#EDEDED` with black text |
| S-11 | Drawer | Not listed, since it has no icon or controls |
| S-12 | Clicking the flash | Ends it; opens nothing |
| S-13 | Privacy mode | Ignored, as for the Music card |
| S-14 | Apple Music's combined "Artist — Album" field | Split only after the S0 probe confirms the format |
| S-15 | Browser videos with no album (from the S0 probe) | Hashed AUMIDs get the browser rules; a browser or hashed session with no album is skipped unless its title splits as `Artist - Song` |

Every decision is now closed.
