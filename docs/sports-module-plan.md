# Sports module (F1): implementation plan

28 October 2026. Not started. **Written for an implementing agent:** every file, type, rule, string and test is spelled out. Where something couldn't be verified, it's marked **[A]** with what to do if it turns out wrong.

Sources:
- the working tree on `drawer-idle-scaling-calendar` at `c90f3fe` (many uncommitted changes from other modules; see §0)
- [generic-pod-visual-spec.md](generic-pod-visual-spec.md); [captive-portal-module-plan.md](captive-portal-module-plan.md) and `Modules/CaptivePortal/*` (the module pattern to copy)
- the owner's Figma frames **Normal L** (collapsed race card) and **Expanded L** (hover, with and without the VSC banner), transcribed in §7
- live checks run on 28 October 2026 (§2.2) and the recorded 2024 Imola race and qualifying published in the undercut-f1 repository (§2.3)

**Legend**
- **[V]** verified (the evidence is named).
- **[A]** assumption: check it at the step named, and follow the fallback written next to it.
- **[S-nn]** a decision (§15). S-02 to S-06 were decided by the owner on 28 October 2026.

---

## 0. Rules for the implementing agent

1. **Read first:** this file; `Modules/CaptivePortal/CaptivePortalModule.cs`, `Controls/CaptivePortalCardView.cs`, `Views/SettingsWindow.CaptivePortal.cs`, `Tests/CaptivePortalTests.cs`, `Tests/CaptivePortalUiTests.cs`; `Controls/PodVisualSpec.cs`; `Modules/PodCardModule.cs`; `Modules/PodModuleAccess.cs`; `Notifications/ToastNotificationService.cs`.
2. **Match the house style:** code-built WPF (no new XAML), injected `Services` record, pure trackers, `ShowDemo(kind)`, comment density like the files above.
3. **Don't touch unrelated work.** The working tree has uncommitted changes in other modules. Don't revert, reformat, stash or commit them. Don't commit at all unless the owner asks.
4. **Licensing:** undercut-f1 is **GPL-3.0**. Use it only as a reference for protocol facts (already extracted into this plan). Don't copy its code or its sample data into this repo.
5. **No logins, no paid APIs, no keys.** Never send an F1 TV token. Never spoof a browser user agent.
6. **Build and test commands** (run after every milestone, all must pass):
   ```
   dotnet build AgyPet.csproj
   dotnet build Tests/ApprovalTests.csproj -v q
   dotnet run --project Tests/ApprovalTests.csproj --no-build
   dotnet run --project Tests/ApprovalTests.csproj --no-build -- --ui-sports
   ```
   The default suite's DPAPI tests need the real user profile (run outside a sandbox if they fail with access errors).
7. When an **[A]** turns out wrong, fix the code, change the **[A]** to **[V]** here with the real behaviour, and continue.

## 1. Summary

A card that appears **while an F1 Race, Sprint, Qualifying or Sprint Qualifying session is live** [S-02], at width **L (200)**:
- **Collapsed (200 × 40):** the top 5 as five team-colour panels. Each shows the driver code, a tyre dot, and the interval to the car ahead. The leader's panel carries a status pill: `22/57`, `24 VSC`, `30 SC`, a red flag or a green flag.
- **Hover (200 × 285, or 305 with a status banner):** GP and session, a lap progress bar, an optional `VIRTUAL SAFETY CAR` / `SAFETY CAR` / `RED FLAG` banner, the top 10 (position, name on a team-colour pill, places gained since the start, gap to the leader, tyre and its age), the latest relevant race control message, and two buttons: **Show all 22** and **Live timing ↗**.
- **Show all 22** grows the card to the full field (465 / 485); **Show top 10** shrinks it back.
- **Reminders:** a toast before each session (default 15 min) and a pre-session card from 15 min before.
- **Between sessions nothing runs** except one schedule download a day.

**Data sources** (all free, no key, no login):

| Need | Source |
|---|---|
| Live timing | F1's live timing feed, ASP.NET Core SignalR at `wss://livetiming.formula1.com/signalrcore` |
| Season calendar | Jolpica-F1 `https://api.jolpi.ca/ergast/f1/current.json?limit=100` |
| Drawer's last result | Jolpica-F1 `https://api.jolpi.ca/ergast/f1/current/last/results.json` |
| Tests and demos | Synthetic fixtures (Appendix A) and our own recordings from the probe (§12.3) |

**Out of scope (v1):** practice sessions live (reminders only, off by default); a favourite driver [S-03]; car positions, DRS, pit-stop times (F1 TV only); results for sessions the pod wasn't running for (except the drawer's last-result line); football; AOD minis.

## 2. Verified facts

### 2.1 Repo

| # | Finding | Evidence |
|---|---|---|
| R1 | Card modules implement `IPodCardModule` + `IModuleLifecycle` + `IPodModuleAccess`. The host owns geometry; modules return a `CardPresentation(visibility, colour, contentKey, MinExpandedHeight, HoldsPointerCriticalUi, …)`. | `Modules/PodCardModule.cs:19-60` |
| R2 | L preset: card 200 × 40 inside a 206 × 46 shell, inset 3, card radius 20. Expanded keeps the width; the host measures the content view's height (`Math.Max(MinExpandedHeight, DesiredSize.Height)`). | `Controls/PodVisualSpec.cs:19-65`, `Controls/PodCardHost.cs:231-236` |
| R3 | Pattern to copy: `CaptivePortalServices` (injected clock, network, `OpenUri`), a pure tracker with `NextTick` (`null` when idle), one `DispatcherTimer`, background work posted back with a sequence number, `ShowDemo`/`StopDemo`, `StatusChanged` event for the settings page. | `Modules/CaptivePortal/CaptivePortalModule.cs` |
| R4 | Module toasts: `ToastNotificationService.ShowModuleToast(module, key, title, body, actions, expires, moduleAllows)`, `RemoveModuleToast`, `SubscribeModule(module, (action, key) => …)`. Injected as a service in Downloads. | `Notifications/ToastNotificationService.cs:80-140`, `Modules/Downloads/DownloadsModule.cs:31-34` |
| R5 | Settings wiring: `AppConfigData.<Module>` (`Config/PetConfig.cs:43-50`), null-normalised in `PetConfig.Load` (`:96`); `<Module>Enabled` + `<Module>` + `Update<Module>` on `SettingsService` (`:152-164`), kept in `ResetToDefaults` (`:276-289`), notified in `NotifyAllProperties` (`:297-332`). | as cited |
| R6 | Settings window: each module page is a `partial class SettingsWindow` file with `Initialize<Module>Page()` and `Load<Module>Settings()`, called from `SettingsWindow.xaml.cs:53-60` and `:163-170`; `NavigateTo` hides each page (`:189-201`) and shows one (`switch` from `:212`). Helpers `DownloadsLabel`, `DownloadsSetting`, `DownloadsButton` (`SettingsWindow.Downloads.cs:22-45`); combo pattern in `SettingsWindow.Music.cs:15,48-55`. | as cited |
| R7 | **Fonts:** only Geist Medium, SemiBold, Bold and Geist Mono **Medium** are embedded. The designs need **Geist ExtraBold**, **Geist Mono SemiBold** and **Geist Mono Bold**; the files exist in `Assets/Fonts/*/static/` but aren't `Resource` items. WPF resolves weights through the existing `Geist` / `GeistMono` font families (`App.xaml:8,11`) once the files are embedded. | `AgyPet.csproj:20-24` |
| R8 | One NuGet package today (`Microsoft.Toolkit.Uwp.Notifications`). | `AgyPet.csproj:27-29` |
| R9 | Button styles: `PodPrimaryButtonStyle` (black fill), `PodSecondaryButtonStyle` (outline). Labels are explicit `TextBlock`s with their own foreground. | `App.xaml:315-316`, `Controls/CaptivePortalCardView.cs:60-64,110-122` |
| R10 | Rounded clipping: `Clip = new RectangleGeometry(rect, r, r)`. | `Controls/MusicCardView.cs:142` |
| R11 | Glyphs: `Controls/MaterialSymbols.cs`, path data from google/material-design-icons, viewbox `0 -960 960 960`, `Create("F1 …")`. No `flag`, `arrow_outward` or `sports_motorsports` yet. | `Controls/MaterialSymbols.cs:1-12` |
| R12 | Registry order: Antigravity, Wi-Fi sign-in, Calendar, Pomodoro, Downloads, Music, Screenshots, Scrobbler. | `Modules/ModuleRegistry.cs:171-181` |
| R13 | Tests: one console exe, `Tests/Program.cs` dispatches `--ui-*` / `--*-probe` modes (`:39-63`) and runs each module's `XxxTests.Run()` (`:64-74`). UI tests use `CreateTestApp()`, `CreateQuietPod()`, `window.GetCard(id)` and save PNGs to `obj/`. `Tests/Output/` is git-ignored. | `Tests/Program.cs`, `Tests/CaptivePortalUiTests.cs`, `.gitignore` |
| R14 | Calendar caches under `%LocalAppData%\agPod\calendar`; the installer's app folder is `{localappdata}\agPod` and has no `[UninstallDelete]` section. | `Modules/Calendar/CalendarCache.cs:30`, `installer.iss:16` |
| R15 | Generic description box: black **20 %**, radius **8**, padding 4. WPF has no letter-spacing, so Figma's −2 % tracking is ignored. | `docs/generic-pod-visual-spec.md:37-38` |

### 2.2 Checked live on 28 October 2026

| Check | Result |
|---|---|
| `POST https://livetiming.formula1.com/signalrcore/negotiate?negotiateVersion=1`, no credentials | **200**, `Server: Kestrel` (ASP.NET Core), transports WebSockets/SSE/LongPolling, sets `AWSALB` and `AWSALBCORS` cookies |
| `GET https://livetiming.formula1.com/static/StreamingStatus.json` | **200**, `{"Status":"Offline"}` with a UTF-8 BOM (no session running) |
| `GET https://livetiming.formula1.com/static/SessionInfo.json` | **200**, the last session (US GP 2026 race): `Meeting.Name`, `Circuit.ShortName`, `Type`, `Name`, `StartDate` (local), `GmtOffset`, `SessionStatus`, `Path` = `2026/2026-10-25_United_States_Grand_Prix/2026-10-25_Race/` |
| `static/{year}/Index.json` and every per-session file (`TimingData.jsonStream`, `DriverList.json`, …) | **401** for 2024, 2025 and 2026. **The archive now needs a login, so it can't be used for replay or fixtures.** |
| `GET https://api.jolpi.ca/ergast/f1/current.json` | **200**, season 2026, 23 rounds, default `limit` 30. Each race: `round`, `raceName`, `Circuit.circuitName`, `date` + `time` (UTC, `HH:mm:ssZ`), and objects `FirstPractice`, `SecondPractice`, `ThirdPractice`, `SprintQualifying`, `Sprint`, `Qualifying`, each `{date, time}` |
| `GET https://www.formula1.com/en/timing/f1-live` | **200**: the live timing page the button opens |

**Remaining 2026 live sessions** (from Jolpica, UTC; IST = UTC + 5:30):

| Session | UTC | IST |
|---|---|---|
| Mexico City FP1 | Fri 30 Oct 18:30 | Sat 31 Oct 00:00 |
| Mexico City Qualifying | Sat 31 Oct 21:00 | Sun 1 Nov 02:30 |
| Mexico City Race | Sun 1 Nov 20:00 | Mon 2 Nov 01:30 |
| Brazil Race | Sun 8 Nov 17:00 | Sun 8 Nov 22:30 |
| Las Vegas Race | Sun 22 Nov 04:00 | Sun 22 Nov 09:30 |
| Qatar Race | Sun 29 Nov 16:00 | Sun 29 Nov 21:30 |
| Abu Dhabi Race | Sun 6 Dec 13:00 | Sun 6 Dec 18:30 |

After 6 December there's no live session until the 2027 season (March). Practice sessions also stream on the feed, so **FP1 in Mexico is the first chance to run the probe**.

### 2.3 Feed protocol and payloads

From undercut-f1's client source and its recorded 2024 Imola race (62,371 messages over about 95 minutes) and qualifying. [V for 2024; the M0 probe re-checks 2026.]

**Connection:**
- `new HubConnectionBuilder().WithUrl("wss://livetiming.formula1.com/signalrcore").Build()`, with no access token. Negotiate cookies are kept by the client's default `HttpConnectionOptions.Cookies`.
- Server-to-client method **`feed`** with three arguments `(string topic, JSON data, string timestamp)`. On the wire: `{"H":"Streaming","M":"feed","A":["TimingData",{…},"2024-05-19T13:03:23.936Z"]}`.
- Client-to-server **`Subscribe`** with one argument, a string array of topics. It returns a JSON object `{topic: fullState, …}` for the topics that have data.

**Message rates** in the recorded race: TimingData 56,785 (about 10 a second), TopThree 2,887, TimingStats 1,009, TimingAppData 869, Heartbeat 386 (every ~15 s), WeatherData 94, RaceControlMessages 89, SessionData 65, LapCount 62, DriverList 124. Size about 128 KB/min including topics this module doesn't subscribe to.

**Update semantics** (all confirmed in the recording):
- An update is a **partial object** merged into the topic's state: `{"Lines":{"4":{"GapToLeader":"+0.072","IntervalToPositionAhead":{"Value":"+0.072"}}}}`.
- A JSON **array** in an update replaces the whole value: `"Stints": []`, then `"Stints": [{…}, …]`.
- An **object whose keys are all integers** updates array elements by index (appending past the end): `"Stints": {"0": {…}}`, `"Messages": {"9": {…}}` when the snapshot's `Messages` array has 9 items.
- `"_kf": true` appears on keyframes; ignore it.
- Merges are additive; no `_deleted` key occurs in the recording [A: if one appears, remove the listed keys].
- Booleans sometimes arrive as strings (`"New": "true"`), positions as strings (`"Position": "1"`), laps as numbers.

**Topic shapes** (fields this module reads):

| Topic | Shape |
|---|---|
| `SessionInfo` | `{Meeting:{Name, Location, Circuit:{ShortName}}, Key, Type:"Race"/"Qualifying"/"Practice", Name:"Race"/"Sprint"/"Qualifying"/"Sprint Qualifying"/"Practice 1", StartDate:"2026-10-25T15:00:00" (local), GmtOffset:"-05:00:00", SessionStatus?, Path}` |
| `SessionData` | `{Series:[{Utc, Lap}|{Utc, QualifyingPart}], StatusSeries:[{Utc, TrackStatus:"AllClear"/"Yellow"/…}|{Utc, SessionStatus:"Started"/"Finished"/"Finalised"/…}]}`. **Session status arrives here**: `{"StatusSeries":{"7":{"Utc":"…","SessionStatus":"Started"}}}` |
| `TrackStatus` | `{Status:"1", Message:"AllClear"}`. Codes: `1` AllClear, `2` Yellow, `4` SCDeployed, `5` Red, `6` VSCDeployed, `7` VSCEnding [V: FastF1 docs]. The recorded race had no `TrackStatus` messages after the snapshot, but `StatusSeries` carried every change, so **read both** (§6.3) |
| `LapCount` | `{CurrentLap: 1, TotalLaps: 63}`; updates `{CurrentLap: 2}`. Shows 1 before the start |
| `DriverList` | `{"1": {RacingNumber, BroadcastName:"M VERSTAPPEN", FullName, Tla:"VER", Line, TeamName:"Red Bull Racing", TeamColour:"3671C6", FirstName:"Max", LastName:"Verstappen", …}, …}` |
| `TimingData` (race) | `{Withheld:false, Lines:{"1":{Position:"1", Line, GapToLeader:"LAP 1", IntervalToPositionAhead:{Value:"LAP 1", Catching}, InPit, PitOut, Retired, Stopped, NumberOfPitStops, …}}}`. Leader's gap and interval read `LAP n`; others `+1.123`; lapped `5L`; empty `""` before times exist |
| `TimingData` (qualifying) | Top level adds `SessionPart: 1`, `NoEntries: [20, 15, 10]` (cars in each part). Lines add `KnockedOut`, `Cutoff`, `BestLapTimes:[{Value}, …]`, `Stats:[{TimeDiffToFastest:"", TimeDifftoPositionAhead:""} × 3]` (note the lower-case `t` in `Difft`) |
| `TimingAppData` | `{Lines:{"1":{GridPos:"1" (race only), Stints:[{Compound:"MEDIUM", New:"true", TotalLaps:0, StartLaps:0, …}]}}}` |
| `RaceControlMessages` | `{Messages:[{Utc, Lap, Category:"Flag"/"Other"/"Drs"/"SafetyCar"/"CarEvent", Flag?:"GREEN"/"YELLOW"/"DOUBLE YELLOW"/"CLEAR"/"RED"/"BLUE"/"CHEQUERED", Scope?, Sector?, RacingNumber?, Message}]}`; updates `{Messages:{"9":{…}}}` |
| `ExtrapolatedClock` | `{Utc:"…Z", Remaining:"00:18:00", Extrapolating:false}` |
| `Heartbeat` | `{Utc}`, about every 15 s |

**Gated without F1 TV** [V: undercut-f1 README]: car positions (`Position.z`), DRS (`CarData.z`), championship predictions, pit-stop times. The topics above aren't on that list [A until the M0 probe: if `TimingData` is missing or `Withheld: true`, the module goes **Unavailable**, §6.6].

## 3. Scope of each session kind

| Session (`SessionInfo.Type` / `Name`) | Kind | Live card | Reminder default |
|---|---|---|---|
| Race / Race | `Race` | Yes | On |
| Race / Sprint | `Sprint` | Yes | On |
| Qualifying / Qualifying | `Qualifying` | Yes (§7.4) | On |
| Qualifying / Sprint Qualifying (also `Sprint Shootout`) | `SprintQualifying` | Yes (§7.4) | On |
| Practice / Practice 1–3 | `Practice1`–`Practice3` | **No**, never connects | Off |

## 4. Files

### 4.1 New files

| File | Contents | ~Lines |
|---|---|---|
| `Modules/Sports/SportsModule.cs` | `SportsServices`, `SportsDemoKind`, `SportsModule` | 420 |
| `Modules/Sports/F1/F1Types.cs` | Enums and records from §5.1 | 120 |
| `Modules/Sports/F1/F1Schedule.cs` | `F1ScheduleParser`, `F1ScheduleStore`, `F1ScheduleClient` | 170 |
| `Modules/Sports/F1/LiveTimingState.cs` | JSON state, merge, reader helpers | 140 |
| `Modules/Sports/F1/F1Feed.cs` | `IF1Feed`, `SignalRF1Feed`, `F1FeedPump` (delay queue + coalescing) | 230 |
| `Modules/Sports/F1/F1Recording.cs` | Recording writer, `RecordedF1Feed` (replay) | 120 |
| `Modules/Sports/F1/F1SnapshotBuilder.cs` | `LiveTimingState` → `F1Snapshot` | 200 |
| `Modules/Sports/F1/F1Format.cs` | Every displayed string (§8) | 220 |
| `Modules/Sports/F1/F1Teams.cs` | Palette and contrast (§7.1) | 70 |
| `Modules/Sports/F1/F1Tracker.cs` | State machine (§6) | 260 |
| `Controls/F1CardView.cs` | Collapsed, expanded, pre-session views (§7) | 520 |
| `Config/SportsSettings.cs` | §9.1 | 45 |
| `Views/SettingsWindow.Sports.cs` | §9.2 | 170 |
| `Tests/SportsTests.cs` | Unit and module tests (§12.1) | 600 |
| `Tests/SportsUiTests.cs` | `--ui-sports` (§12.2) | 250 |
| `Tests/SportsProbe.cs` | `--f1-probe`, `--f1-replay` (§12.3) | 160 |
| `Tests/Fixtures/F1/*` | Synthetic fixtures (Appendix A) | — |

### 4.2 Edits to existing files

| File | Change |
|---|---|
| `AgyPet.csproj` | Run `dotnet add AgyPet.csproj package Microsoft.AspNetCore.SignalR.Client` (latest stable 10.0.x). Add `<Resource Include="Assets\Fonts\Geist\static\Geist-ExtraBold.ttf" />`, `<Resource Include="Assets\Fonts\Geist_Mono\static\GeistMono-SemiBold.ttf" />`, `<Resource Include="Assets\Fonts\Geist_Mono\static\GeistMono-Bold.ttf" />` next to the existing font items |
| `Config/PetConfig.cs` | `public SportsSettings Sports { get; set; } = new();` after `Scrobbler`; in `Load` add `data.Sports ??= new(); data.Sports.Normalize();` to the null-normalise line |
| `Config/SettingsService.cs` | `SportsEnabled`, `Sports`, `UpdateSports` copied from the CaptivePortal block (`:152-164`), with `_currentConfig.Sports.Normalize()` inside `UpdateSports` before `Save()`; `fresh.Sports = _currentConfig.Sports;` in `ResetToDefaults`; `OnPropertyChanged(nameof(SportsEnabled)); OnPropertyChanged(nameof(Sports));` in `NotifyAllProperties` |
| `Modules/ModuleRegistry.cs` | `new Sports.SportsModule(),` after `new Music.MusicModule(),` [S-13] |
| `Controls/MaterialSymbols.cs` | `Flag` (from `flag_fill1_24px.svg`, filled like Pomodoro's play/pause), `ArrowOutward` (`arrow_outward_24px.svg`), `SportsMotorsports` (`sports_motorsports_24px.svg`), path data copied from `symbols/web/<name>/materialsymbolsoutlined/` in google/material-design-icons |
| `Views/SettingsWindow.xaml.cs` | `InitializeSportsPage();` after `InitializeScrobblerPage();`; `LoadSportsSettings();` after `LoadScrobblerSettings();`; `_sportsPage.Visibility = Visibility.Collapsed;` in `NavigateTo`; a `case "sports":` like `case "music":` |
| `Tests/Program.cs` | `if (args.Contains("--ui-sports")) { RunUiSportsTest(); return; }`, `if (args.Contains("--f1-probe")) { SportsProbe.Probe(args); return; }`, `if (args.Contains("--f1-replay")) { SportsProbe.Replay(args); return; }`; `SportsTests.Run();` after `ScrobblerTests.Run();` |
| `installer.iss` | `[UninstallDelete]` section with `Type: filesandordirs; Name: "{localappdata}\agPod\sports"` |
| `README.md` | Feature bullet and privacy bullet (§13) |
| `THIRD-PARTY-LICENSES` | Microsoft.AspNetCore.SignalR.Client and its dependencies (MIT, © .NET Foundation) |

## 5. Types and APIs

Namespace `AgyPet.Modules.Sports.F1` unless noted. Signatures are binding; private members are free.

### 5.1 `F1Types.cs`

```csharp
public enum F1SessionKind { Practice1, Practice2, Practice3, SprintQualifying, Sprint, Qualifying, Race }

public static class F1SessionKinds
{
    public static bool IsLive(this F1SessionKind k) => k is F1SessionKind.Race or F1SessionKind.Sprint or F1SessionKind.Qualifying or F1SessionKind.SprintQualifying;
    public static bool IsQualifying(this F1SessionKind k) => k is F1SessionKind.Qualifying or F1SessionKind.SprintQualifying;
    // "Race", "Sprint", "Qualifying", "Sprint Qualifying", "Practice 1", "Practice 2", "Practice 3"
    public static string Label(this F1SessionKind k);
}

public sealed record F1ScheduledSession(int Season, int Round, string MeetingName, string CircuitName, F1SessionKind Kind, DateTimeOffset StartUtc)
{
    public string Key => $"f1:{Season}:{Round}:{Kind}";   // toast key and hide key
}

public enum F1Track { Green, SafetyCar, Vsc, Red }
public enum F1Phase { Inactive, Started, Aborted, Finished, Finalised }   // "Ends" maps to Finalised

public sealed record F1Row(
    string Number, int Position, string Tla, string FirstName, string LastName, string TeamName, System.Windows.Media.Color Team,
    string GapToLeader, string Interval,           // raw feed strings ("" when unknown)
    string QualiGapToFastest, string QualiGapAhead, // raw Stats strings for the current part ("" when unknown)
    bool InPit, bool Out, bool KnockedOut, int? GridPosition, string? Compound, int? TyreAge);

public sealed record F1Message(int Index, int? Lap, string Category, string? Flag, string Message);

public sealed record F1Snapshot(
    long SessionKey, string MeetingName, int Year, string CircuitShortName, F1SessionKind Kind, F1Phase Phase,
    int? CurrentLap, int? TotalLaps,
    int? QualiPart, TimeSpan? ClockRemaining, DateTimeOffset? ClockUtc, bool ClockRunning, int? KnockoutAfter,
    F1Track Track, bool Withheld, IReadOnlyList<F1Row> Rows, F1Message? LatestMessage, DateTimeOffset LastMessageAt,
    DateTimeOffset StartUtc);   // SessionInfo.StartDate − GmtOffset

public enum F1CardState { Hidden, PreSession, Live, Finished, Stale }
public enum F1PillKind { Normal, Yellow, Red, Green, Final }
public enum F1BannerKind { None, SafetyCar, Vsc, Red, TrackClear, Chequered }
```

### 5.2 `F1Schedule.cs`

```csharp
public static class F1ScheduleParser
{
    // Jolpica /current.json → every session with a date and time, sorted by StartUtc. Throws FormatException on a non-Jolpica body.
    public static IReadOnlyList<F1ScheduledSession> Parse(string json);
}

public sealed class F1ScheduleStore
{
    public static string DefaultPath { get; }   // %LocalAppData%\agPod\sports\f1-schedule.json
    public F1ScheduleStore(string path);
    public IReadOnlyList<F1ScheduledSession> Load();                  // empty list on a missing or corrupt file
    public void Save(IReadOnlyList<F1ScheduledSession> sessions);     // write to path + ".tmp", then File.Move(overwrite: true)
}

public sealed class F1ScheduleClient
{
    public const string ScheduleUrl = "https://api.jolpi.ca/ergast/f1/current.json?limit=100";
    public const string LastResultUrl = "https://api.jolpi.ca/ergast/f1/current/last/results.json";
    public static readonly HttpClient SharedHttp;   // Timeout 15 s, like LastFmClient.SharedHttp
    public Task<string> FetchScheduleAsync(CancellationToken ct);
    public Task<string?> FetchLastWinnerAsync(CancellationToken ct);   // "Leclerc won the United States Grand Prix" or null
}
```

**Parse rules:**
- `MRData.RaceTable.Races[]`. For each race: `Season = int(season)`, `Round = int(round)`, `MeetingName = raceName`, `CircuitName = Circuit.circuitName`.
- Sessions: the race itself (`date` + `time`) → `Race`; `FirstPractice` → `Practice1`, `SecondPractice` → `Practice2`, `ThirdPractice` → `Practice3`, `SprintQualifying` → `SprintQualifying`, `Sprint` → `Sprint`, `Qualifying` → `Qualifying`. Also accept `SprintShootout` → `SprintQualifying` [A].
- `StartUtc = DateTimeOffset.Parse($"{date}T{time}", CultureInfo.InvariantCulture)` (the time ends with `Z`). A session without `time` is skipped.
- Last winner: `Races[0].Results[0].Driver.familyName` + `Races[0].raceName` → `"{familyName} won the {raceName}"`.

**Store format** (our own, not Jolpica's):
```json
{ "version": 1, "fetchedUtc": "2026-10-28T00:30:00Z",
  "sessions": [ { "season": 2026, "round": 19, "meeting": "Mexico City Grand Prix", "circuit": "Autódromo Hermanos Rodríguez", "kind": "Race", "startUtc": "2026-11-01T20:00:00Z" } ] }
```

### 5.3 `LiveTimingState.cs`

```csharp
public sealed class LiveTimingState
{
    public object Gate { get; } = new();   // callers lock this around Reset/Apply/Get
    public void Reset(JsonObject subscribeReply);          // deep-clones each topic value; clears status fields
    public void Apply(string topic, JsonNode? update);     // merges; ignores null and non-object updates except for replacing scalars
    public JsonNode? Get(string topic);
    public string? SessionStatus { get; }                  // §6.3
    public string? TrackStatus { get; }                    // §6.3, a code ("1".."7") or a message ("AllClear"…)
    public DateTimeOffset LastMessageAt { get; }
    public long Version { get; }                           // ++ on every Reset/Apply

    public static void Merge(JsonObject target, JsonObject update);
}

// Reader helpers (static class LiveJson): accept both the canonical and string forms.
public static class LiveJson
{
    public static string Str(JsonNode? n);                 // "" for null; numbers → invariant string
    public static int? Int(JsonNode? n);                   // 3 or "3"
    public static bool Bool(JsonNode? n);                  // true or "true" (case-insensitive)
    public static IEnumerable<JsonNode?> Elements(JsonNode? n);   // a JsonArray, or an object with integer keys ordered by key
    public static JsonNode? Last(JsonNode? n);             // last of Elements(n)
}
```

**Merge algorithm** (implement exactly):
```
Merge(target, update):
  for each (key, value) in update:
    if key == "_kf": continue
    if key == "_deleted" and value is JsonArray: remove each listed key (string) or index (int) from target; continue
    existing = target[key]
    if value is JsonObject uo:
      if existing is JsonObject eo:                       Merge(eo, uo)
      else if existing is JsonArray ea and all keys of uo parse as int:  MergeIntoArray(ea, uo)
      else:                                                target[key] = uo.DeepClone()
    else:
      target[key] = value?.DeepClone()                     // arrays and scalars replace

MergeIntoArray(array, uo):
  for each (k, v) in uo ordered by int(k):
    i = int(k)
    while array.Count <= i: array.Add(new JsonObject())
    if v is JsonObject vo and array[i] is JsonObject ao: Merge(ao, vo)
    else: array[i] = v?.DeepClone()
```
`Apply(topic, update)`: if the topic has no state yet, store `update.DeepClone()`; otherwise if both are objects, `Merge`; otherwise replace. Then update `SessionStatus`, `TrackStatus` and `LastMessageAt` (§6.3) and increment `Version`.

### 5.4 `F1Feed.cs`

```csharp
public interface IF1Feed : IAsyncDisposable
{
    event Action<string, JsonNode?, DateTimeOffset>? Message;   // topic, data, server timestamp; raised on any thread
    event Action<Exception?>? Closed;                           // raised once
    Task<JsonObject> StartAsync(IReadOnlyList<string> topics, CancellationToken ct);   // connect + Subscribe; returns the reply
}

public sealed class SignalRF1Feed : IF1Feed
{
    public const string Url = "wss://livetiming.formula1.com/signalrcore";
    public static readonly string[] Topics = { "Heartbeat", "SessionInfo", "SessionData", "SessionStatus", "TrackStatus",
        "LapCount", "DriverList", "TimingData", "TimingAppData", "RaceControlMessages", "ExtrapolatedClock" };
}
```
- Build: `new HubConnectionBuilder().WithUrl(Url).Build()`. **No** `WithAutomaticReconnect` (the tracker owns retries). **No** access token. JSON hub protocol (the default).
- `connection.On<string, JsonElement, string>("feed", (topic, data, ts) => Message?.Invoke(topic, JsonNode.Parse(data.GetRawText()), ParseTs(ts)))`. `ParseTs` uses `DateTimeOffset.TryParse(..., RoundtripKind)` and falls back to `DateTimeOffset.UtcNow`.
- `connection.Closed += e => { Closed?.Invoke(e); return Task.CompletedTask; }`.
- `StartAsync`: `await connection.StartAsync(ct)`, then `var reply = await connection.InvokeAsync<JsonElement>("Subscribe", topics, ct)`; return `JsonNode.Parse(reply.GetRawText()) as JsonObject ?? new JsonObject()`. Start timeout 20 s (linked token).
- `DisposeAsync`: `StopAsync` with a 5 s token, then `DisposeAsync`; swallow exceptions.
- `SessionStatus` is in the list because FastF1 subscribes to it; undercut-f1 doesn't [A: if `Subscribe` throws or errors because of it, remove it from `Topics`; `SessionData` already carries the status].
- Fallback [A]: if the package's negotiate or WebSocket fails against F1 while the curl negotiate works, try `WithUrl(Url, o => o.Transports = HttpTransportType.WebSockets)`; if that fails too, record it in this plan and stop.

```csharp
// Owns one feed, the state, the spoiler-delay queue and the 500 ms snapshot coalescing.
public sealed class F1FeedPump : IAsyncDisposable
{
    public F1FeedPump(IF1Feed feed, TimeSpan delay, Func<DateTimeOffset> clock, F1Teams teams);
    public event Action<F1Snapshot>? SnapshotReady;    // raised on a pool thread, at most every 500 ms, only when the display signature changed
    public event Action<Exception?>? Closed;
    public Task StartAsync(CancellationToken ct);       // feed.StartAsync → state.Reset → first snapshot immediately
    public LiveTimingState State { get; }
}
```
- **Delay queue:** `delay == 0` → apply in the `Message` handler under `State.Gate`. Otherwise enqueue `(receivedAt, topic, data)`; a background loop every 250 ms applies items whose `receivedAt + delay <= clock()`. The subscribe reply is never delayed.
- **Coalescing:** a `PeriodicTimer(500 ms)` loop. If `State.Version` changed since the last build: lock, build an `F1Snapshot` (§5.5), unlock; compute `F1Format.Signature(snapshot)` (§8.9); raise `SnapshotReady` only if it differs from the last raised one.
- Also raise `SnapshotReady` every 5 s regardless, so the tracker sees `LastMessageAt` age while the session is quiet. Cheap: the module ignores snapshots whose signature hasn't changed for display.
- `DisposeAsync` stops both loops and disposes the feed.

### 5.5 `F1SnapshotBuilder.cs`

```csharp
public static class F1SnapshotBuilder
{
    public static F1Snapshot Build(LiveTimingState state, F1Teams teams);   // caller holds state.Gate
}
```
- **Session:** `SessionInfo.Key`, `Meeting.Name`, `Circuit.ShortName`; `Year` = `Path` up to the first `/` (fallback `StartDate` year); `StartUtc` = `StartDate` parsed as unspecified local minus `GmtOffset`.
- **Kind:** `Type == "Race"` → `Sprint` if `Name` contains `Sprint`, else `Race`. `Type == "Qualifying"` → `SprintQualifying` if `Name` contains `Sprint` or `Shootout`, else `Qualifying`. `Type == "Practice"` → `Practice1..3` from the digit in `Name` (default `Practice1`).
- **Phase** from `state.SessionStatus`: `Started` → Started; `Aborted` → Aborted; `Finished` → Finished; `Finalised`/`Ends` → Finalised; anything else or null → Inactive.
- **Track** from `state.TrackStatus`: `"4"`/`"SCDeployed"` → SafetyCar; `"6"`/`"7"`/`"VSCDeployed"`/`"VSCEnding"` → Vsc; `"5"`/`"Red"` → Red; anything else (`1`, `2`, `AllClear`, `Yellow`, null) → Green.
- **Lap:** `LapCount.CurrentLap`, `LapCount.TotalLaps`.
- **Qualifying:** `QualiPart = TimingData.SessionPart`; `KnockoutAfter = NoEntries[SessionPart]` when `SessionPart` is 1 or 2 and the index exists, else null. Clock: `Remaining` parsed `hh:mm:ss`, `ClockUtc = Utc`, `ClockRunning = Extrapolating`.
- **Rows:** every `TimingData.Lines` entry with `Int(Position) > 0`, ordered by position.
  - Join `DriverList[number]` for `Tla`, `FirstName`, `LastName`, `TeamName`, `TeamColour`. Missing driver → `Tla = number`, names empty.
  - `Team = teams.ColourFor(TeamName, TeamColour)`.
  - `GapToLeader = Str(GapToLeader)`, `Interval = Str(IntervalToPositionAhead.Value)`.
  - Qualifying: `QualiGapToFastest = Str(Stats[QualiPart-1].TimeDiffToFastest)`, `QualiGapAhead = Str(Stats[QualiPart-1].TimeDifftoPositionAhead)` (`""` when absent).
  - `InPit = Bool(InPit)`, `Out = Bool(Retired) || Bool(Stopped)`, `KnockedOut = Bool(KnockedOut)`.
  - From `TimingAppData.Lines[number]`: `GridPosition = Int(GridPos)` (null or ≤ 0 → null); last stint = `Last(Stints)`: `Compound = Str(Compound)` upper-cased (empty → null), `TyreAge = Int(TotalLaps)`.
- **LatestMessage:** the highest-index element of `RaceControlMessages.Messages` that passes `F1Format.KeepMessage` (§8.8).
- `Withheld = Bool(TimingData.Withheld)`.

### 5.6 `F1Teams.cs`

```csharp
public sealed class F1Teams
{
    public static F1Teams Default { get; }
    public System.Windows.Media.Color ColourFor(string teamName, string? feedHex);   // §7.1 table, then feed hex, then #B6BABD; then the contrast rule
}
```

### 5.7 `F1Tracker.cs` (pure, UI thread)

```csharp
public sealed class F1Tracker
{
    public F1Tracker(F1Settings settings);
    public void UpdateSettings(F1Settings settings);
    public void Schedule(IReadOnlyList<F1ScheduledSession> sessions, DateTimeOffset now);
    public void FeedConnected(DateTimeOffset now);
    public void FeedFailed(DateTimeOffset now);               // connect or subscribe threw
    public void FeedClosed(DateTimeOffset now);               // an open connection dropped
    public void Snapshot(F1Snapshot snapshot, DateTimeOffset now);
    public void Hide(DateTimeOffset now);  public void Unhide(DateTimeOffset now);
    public void Resumed(DateTimeOffset now);
    public void Tick(DateTimeOffset now);

    public F1CardState CardState { get; }
    public F1ScheduledSession? Current { get; }               // the session whose window we're in
    public F1ScheduledSession? Next { get; }                  // the next live-capable session after now
    public F1Snapshot? LastSnapshot { get; }
    public bool ShouldConnect { get; }                        // module connects/disconnects to match
    public TimeSpan? ConnectDelay { get; }                    // backoff before the next attempt, null = now
    public bool Unavailable { get; }
    public bool HiddenByUser { get; }
    public bool TrackClearFlash { get; }
    public F1ScheduledSession? ConsumeReminderDue();          // once per session key
    public bool ScheduleRefreshDue(DateTimeOffset now);
    public DateTimeOffset? NextTick(DateTimeOffset now);
}
```

## 6. Behaviour

### 6.1 Constants (`F1Tracker`)

| Name | Value |
|---|---|
| `PreSessionLead` | 15 min (connect and show the pre-session card) |
| `ReminderLead` | from settings (0 = off, 5, 15, 30, 60 min) |
| `FinishedHold` | 30 min after `Finished` |
| `FinalisedLinger` | 5 min after `Finalised` before disconnecting |
| `WindowCap` | scheduled start + 4 h |
| `StaleAfter` | 60 s without any message while connected |
| `TrackClearMax` | 60 s, or until `CurrentLap` increases |
| `Backoff` | 2, 5, 15, 30, 60, 60… s |
| `UnavailableAfter` | 5 consecutive failures, then retry every 5 min while in the window |
| `ScheduleRefresh` | 24 h after a success; 1 h after a failure |
| `FeedMatchTolerance` | 3 h between the feed's `StartUtc` and the scheduled start |

### 6.2 Window and states

**Current session:** the first scheduled session with `Kind.IsLive()` and `StartUtc − PreSessionLead ≤ now < StartUtc + WindowCap` that isn't **done**. A session is done when `FinishedHold` has passed since its `Finished`, or `FinalisedLinger` has passed since `Finalised` with no `Finished` seen, or `WindowCap` passed.

**ShouldConnect** = there's a current session, it isn't done, the feed hasn't reached `Finalised + FinalisedLinger`, and the module is enabled. (`HiddenByUser` doesn't disconnect.)

**Feed match:** a snapshot counts for the current session only if its `Kind` equals the session's kind **and** `|snapshot.StartUtc − session.StartUtc| ≤ FeedMatchTolerance`. Before that (the feed still shows the previous session), the card stays in PreSession.

| `CardState` | When |
|---|---|
| `Hidden` | no current session; or `HiddenByUser`; or `Unavailable`; or module disabled |
| `PreSession` | current session, and no matching snapshot yet or its `Phase == Inactive` |
| `Live` | matching snapshot with `Phase` `Started` or `Aborted` |
| `Finished` | matching snapshot with `Phase` `Finished`/`Finalised`, until `FinishedHold` passes |
| `Stale` | `Live`, and `now − LastMessageAt > StaleAfter` or the connection dropped; returns to `Live` on the next fresh snapshot |

After a disconnect in `Finished`, the card keeps showing `LastSnapshot` until `FinishedHold` ends.

### 6.3 Status sources (`LiveTimingState.Apply`)

- **Session status**, last one applied wins:
  - `SessionStatus` topic: `Status` field.
  - `SessionData`: the element of `StatusSeries` with the highest index that has `SessionStatus`.
  - `SessionInfo.SessionStatus` (only at `Reset`, as the initial value).
- **Track status**, last one applied wins:
  - `TrackStatus` topic: `Status` (code).
  - `SessionData`: the element of `StatusSeries` with the highest index that has `TrackStatus` (message form).
- On `Reset`, initialise each from the reply in that order, letting later sources override earlier ones.

### 6.4 Reminders

- For each scheduled session with reminders on for its kind (§9.1), `ConsumeReminderDue` returns it once when `StartUtc − ReminderLead ≤ now < StartUtc`. If the pod starts inside that span, the reminder fires at once with the real remaining time.
- Never after `StartUtc`. Consumed keys are kept in memory only.
- Reminders don't depend on the feed and keep working when it's Unavailable.

### 6.5 Track-clear flash

`TrackClearFlash` turns on when a snapshot's `Track` changes from SafetyCar, Vsc or Red to Green. It turns off after `TrackClearMax` or when `CurrentLap` increases.

### 6.6 Unavailable

Set when any of these happen during a window:
- `UnavailableAfter` consecutive `FeedFailed`;
- a `StartAsync` reply without `TimingData`, while the scheduled start has passed;
- a snapshot with `Withheld == true`.

While Unavailable: card hidden, drawer and settings say so, connection retried every 5 min while `ShouldConnect`. Cleared by a good snapshot or the end of the window.

### 6.7 `NextTick`

The earliest of:
- the next reminder time;
- the next `StartUtc − PreSessionLead`;
- the current window's end, `FinishedHold` end and `FinalisedLinger` end;
- the backoff deadline;
- `LastMessageAt + StaleAfter` while connected;
- the track-clear flash end;
- the next schedule refresh;
- the next whole second while `CardState` is `Live`, the session is qualifying and `ClockRunning` (the clock text ticks);
- `StartUtc` and `StartUtc − 1 min` while PreSession (the pre-session title changes, §7.5).

Between sessions this is hours away, so the `DispatcherTimer` rarely fires.

### 6.8 Interaction

- **Hover** (`SetHovered(true)` after the host's 180 ms) → Expanded; `SetHovered(false)` → Normal and `_showAll = false` [S-16].
- **Card click** (`OnCardClicked`) → `OpenUri(LiveTimingUrl)` [S-04]. `LiveTimingUrl = "https://www.formula1.com/en/timing/f1-live"`.
- **Show all {n} / Show top 10** toggles `_showAll` and publishes (the host re-measures the height).
- **Live timing ↗** → `OpenUri(LiveTimingUrl)`.
- **Toast** activation (`SubscribeModule("sports", …)`): actions `open` and `live` → `OpenUri(LiveTimingUrl)`.

## 7. Visual specification

DIP at 100 %. Values are from the owner's Figma frames unless marked **[R]** (recommendation, no frame yet).

### 7.1 Colours

| Token | Value |
|---|---|
| Card | `#FFFFFF` |
| Text | `#000000` |
| Status yellow (SC, VSC pill and banner) | `#FFCC00`, black text |
| Status red (red flag) | `#E60E13`, white text [A: confirm the hex in Figma] |
| Status green (track clear) | `#2DC66B`, white text [R] |
| Final / chequered | `#000000`, white text [R] |
| `LIVE` chip | `#E60E13`, white text |
| Position gained / lost | `#2DC66B` / `#ED1131` [S-05] |
| Progress bar rest | black 60 % (`#99000000`) |
| Race control box | black 20 % (`#33000000`) |
| Tyre fills (1 px black border on every dot) | Soft `#ED1131` [S-11], Medium `#FFCC00`, Hard `#FFFFFF`, Intermediate `#2DC66B` [R], Wet `#33AEFF` [R] |
| Unknown team | `#B6BABD` |

**Team colours** [S-11], matched on `TeamName` lower-cased with `f1 team` removed and trimmed, **exact match first, then "starts with"**, never "contains" (so `racing bulls` doesn't match `red bull racing`):

| Key | Colour |
|---|---|
| `mercedes` | `#00D6B5` |
| `red bull racing` | `#4780D6` |
| `ferrari` | `#ED1131` (Expanded frame used `#DC0000`; use `#ED1131` until the owner picks) |
| `mclaren` | `#FF8700` |
| `racing bulls` | `#3DD5FB` |
| `alpine` | `#33AEFF` |
| `audi` | `#FF2200` |
| Williams, Aston Martin, Haas, Cadillac | not designed: feed `TeamColour` |

[A: the probe prints the 2026 `TeamName` strings; fix the keys if they differ.]

**Contrast rule:** if the chosen colour's relative luminance (WCAG formula) is below 0.18, blend it 40 % toward white before use.

### 7.2 Collapsed: Normal L (200 × 40)

Element tree (`F1CardView._collapsed`):

```
Grid  Width 200, Height 40, Clip = RectangleGeometry((0,0,200,40), 20, 20)
  ColumnDefinitions: 44 | * | * | * | 44          (middle columns = 37.33)
  ×5 Border panel[i]   Background = LinearGradientBrush(0,0 → 0,1; team @0, #00FFFFFF @1); transparent when no row
       Padding: i==0 or i==4 → (6,0,6,0); else 0
       Child StackPanel vertical, VerticalAlignment Center
             HorizontalAlignment: i==0 Right, i==4 Left, else Center
         StackPanel horizontal, Height 13                        (row 1)
           TextBlock tla      Geist ExtraBold 10, LineHeight 13, BlockLineHeight, black
           Ellipse dot        6 × 6, Margin (1,0,0,0), Stroke black 1, Fill = tyre colour, VerticalAlignment Center; Collapsed when no compound
         row 2, Margin (0,1,0,0):
           i==0: Border pill  Height 10, CornerRadius 3, Padding (2,0,2,0), Background = pill colour
                   StackPanel horizontal: TextBlock Geist SemiBold 8, LineHeight 10, pill text colour
                                          Path flag glyph 8 × 8, Margin (2,0,0,0), Fill = pill text colour (only for Red and Green pills)
           i>0:  TextBlock gap  Geist Mono SemiBold 8, LineHeight 10, black, HorizontalAlignment as the panel
```

- Rows 1–5 come from `snapshot.Rows[0..4]`. Fewer than 5 rows → the missing panels are transparent and empty.
- Fits: `24 VSC` ≈ 31 inside panel 1's 32-wide content; `HAM` + dot = 31 in 37.33; `+12.45` ≈ 30. The UI test measures each (§12.2).

### 7.3 Expanded: Expanded L (200 × measured)

Element tree (`F1CardView._expanded`), `StackPanel` with `Margin` 8 on all sides [S-12]; children separated by 6 (each child after the first has `Margin.Top = 6`):

```
1. Header  StackPanel vertical, Height 29
     TextBlock title         Geist Bold 12, LineHeight 16, ellipsis        "Mexico City Grand Prix 2026"
     Grid line2, Height 13   columns Auto | Auto | *
       Border live           Height 10, CornerRadius 2, Padding (2,0,2,0), Background #E60E13, Margin right 4, VerticalAlignment Center
         TextBlock "LIVE"    Geist Mono Bold 8, LineHeight 10, white
       TextBlock session     Geist Bold 10, LineHeight 13, Margin right 4      "Race"
       TextBlock circuit     Geist Medium 10, LineHeight 13, ellipsis          "Autódromo Hermanos Rodríguez"
2. Progress  Grid Height 10, columns <fill> | 1 | *
       Border fill           Background black, CornerRadius 3, Padding (2,0,2,0)
         TextBlock label     Geist Mono Bold 8, LineHeight 10, white, VerticalAlignment Center    "LAP 38/55"
       Border rest           Background #99000000, CornerRadius 3
       fill width = max(measured label width + 4, round(184 × F1Format.ProgressFraction)), capped at 184 (then the rest column is 0 and the gap collapses)
3. Banner  Border Height 14, CornerRadius 3, Background = banner colour; Collapsed when F1BannerKind.None
       TextBlock             Geist ExtraBold 8, LineHeight 10, centred, banner text colour
4. Rows  StackPanel vertical; each row Grid Height 13 with Margin.Bottom 2 except the last
       columns 16 | 6 | * | 6 | 44 | 6 | 32
       col 0  TextBlock pos      Geist Mono SemiBold 10, LineHeight 13, right-aligned
       col 2  Border namePill    CornerRadius 3, Background = LinearGradientBrush(0,0 → 1,0; team @0, #00FFFFFF @1), Padding (4,0,0,0)
                Grid columns * | Auto
                  TextBlock name     Geist SemiBold 10, LineHeight 13, CharacterEllipsis
                  TextBlock change   Geist SemiBold 10, LineHeight 13, Margin (2,0,2,0), green/red; Collapsed when null
       col 4  TextBlock gap      Geist Mono SemiBold 10, LineHeight 13, right-aligned
       col 6  StackPanel horizontal, VerticalAlignment Center: Ellipse 6 × 6 (Stroke black 1) · 4 · TextBlock letter · 4 · TextBlock age
              (both Geist Mono SemiBold 10, LineHeight 13); whole group Collapsed when no compound
       Knocked-out rows (qualifying): Opacity 0.4. Retired rows: Opacity 0.4.
       Qualifying knockout line: a 1 px dashed black 40 % Border.BorderThickness bottom under row KnockoutAfter (§7.4).
5. Race control  Border Background #33000000, CornerRadius 6 [S-12], Padding 4; Collapsed when no message
       TextBlock header     Geist Bold 10, LineHeight 13          "LAP 21 · RACE CONTROL"
       TextBlock text       Geist Medium 10, LineHeight 13, CharacterEllipsis, NoWrap, ToolTip = full text
6. Buttons  Grid Height 24, columns * | 4 | *
       Button showAll       Style PodSecondaryButtonStyle; Content TextBlock Geist SemiBold 10 black   "Show all 22" / "Show top 10"
       Button liveTiming    Style PodSecondaryButtonStyle; Content StackPanel horizontal, centred:
                              TextBlock "Live timing" Geist SemiBold 10 black · Path ArrowOutward 12 × 12, Margin (2,0,0,0)
```

- **F1 logo** [S-17]: the frame shows an F1 logo image (32 × 8) on the second button. There's no asset in the repo and the agent must not download a trademark logo. Ship the text `Live timing` + arrow. If the owner later adds `Assets/Sports/f1-logo.png`, swap the `TextBlock` for an `Image` 32 × 8.
- **Rows shown:** 10 by default; all rows when `_showAll`. The button label uses the real count: `Show all {Rows.Count}`. Hidden when `Rows.Count ≤ 10`.
- **Heights** (UI test checks them): 8 + 29 + 6 + 10 + [6 + 14] + 6 + 148 + 6 + 34 + 6 + 24 + 8 = **285 / 305**. Show all 22: rows 22 × 13 + 21 × 2 = 328, so **465 / 485**. No race control message: 40 less.
- Presentation while expanded: `HoldsPointerCriticalUi: true`.

### 7.4 Qualifying variant [S-14, R]

- **Collapsed:** the same five panels. Gaps use `QualiGapAhead`. Pill = `F1Format.Pill` (§8.6), e.g. `Q2 8:42`.
- **Expanded:**
  - Line 2 session text `Qualifying` / `Sprint Qualifying`.
  - Progress label `Q2 · 8:42`; fraction = elapsed ÷ part length (§8.5).
  - Gaps use `QualiGapToFastest`.
  - Knockout line under row `KnockoutAfter` (e.g. under P16 in Q1 with 22 cars).
  - Knocked-out cars at 40 %.
  - Position changes hidden.
- The line is usually below row 10, so it's mostly visible in Show all.

### 7.5 Pre-session card [S-14, R]

Generic compact stack on white (copy `CaptivePortalCardView.CreateHeader`), at L width:
- **Collapsed (200 × 40):** padding 8/5; icon slot 24 × 24 with `MaterialSymbols.Flag`; text column 152 wide (200 − 16 − 24 − 8).
  - Title (SemiBold 12/16): `Race in 12 min`, `Race in 1 h 05 min` (over 60 min), then `Race starting` from 1 min before until `Started`, and `Starting soon` after the scheduled time while `Inactive`.
  - Subtitle (Medium 10/13): meeting name.
- **Expanded:** header as collapsed; one line `Starts 20:00 · Autódromo Hermanos Rodríguez` (local time, Medium 10/13, ellipsis); the **Live timing ↗** button full width (184).

### 7.6 Repaint discipline

- `ApplyContent` rebuilds nothing when `F1Format.Signature(snapshot, showAll, expanded)` equals the last applied signature for that view instance.
- At most 2 snapshots a second reach the UI (§5.4); no animations; the only per-second change is the qualifying clock text.

## 8. Text rules (`F1Format`, pure static, every rule unit-tested)

### 8.1 Names and titles

| Function | Rule | Example |
|---|---|---|
| `DisplayName(first, last, tla)` | `"{first[0]}. {last}"`; no first → `last`; no last → `tla` | `C. Leclerc` |
| `Title(s)` | `"{MeetingName} {Year}"` | `Mexico City Grand Prix 2026` |
| `SessionLabel(kind)` | `kind.Label()` | `Sprint Qualifying` |
| `Circuit(s, scheduled)` | scheduled `CircuitName` when the session matched, else `s.CircuitShortName` | `Autódromo Hermanos Rodríguez` |

### 8.2 Gaps

`Trunc2(v)`: a value matching `^[+-]?\d+\.\d{3,}$` keeps 2 decimals by truncation (`+2.784` → `+2.78`); anything else is returned unchanged.

| Function | Rule, in order |
|---|---|
| `CollapsedGap(row, s)` (panels 2–5) | `row.Out` → `OUT`; `row.InPit && s.Track != Red` → `PIT`; qualifying → `Trunc2(QualiGapAhead)`; race: `Interval` empty → `""`; ends with `L` → `+{n}L`; starts with `LAP` → `""`; else `Trunc2(Interval)` |
| `ExpandedGap(row, s, index)` | `index == 0` → `-`; `Out` → `OUT`; `InPit && Track != Red` → `PIT`; qualifying → `QualiGapToFastest` or `""`; race: ends with `L` → `+{n}L`; starts with `LAP` → `-`; else `GapToLeader` as sent |

### 8.3 Position change

`PositionChange(row, s)` → `(string text, bool gained)?`:
- Only for `Race`/`Sprint` with `Phase` `Started`/`Finished`/`Finalised` and `GridPosition` set.
- `d = GridPosition − Position`; `d > 0` → `↑{d}` gained; `d < 0` → `↓{−d}` lost; 0 → null.

### 8.4 Tyres

| Compound | Letter | Colour |
|---|---|---|
| `SOFT` | `S` | soft |
| `MEDIUM` | `M` | medium |
| `HARD` | `H` | hard |
| `INTERMEDIATE` | `I` | intermediate |
| `WET` | `W` | wet |
| anything else | none (group hidden) | — |

Age = `TyreAge` as an integer without leading zeros (`3`, not `03`); null → hidden.

### 8.5 Progress bar

- `ProgressLabel`: race `LAP {CurrentLap}/{TotalLaps}`; qualifying `Q{part} · {Clock}` (`SQ{part}` for Sprint Qualifying).
- `ProgressFraction`: race `CurrentLap ÷ TotalLaps` clamped to 0–1 (0 when unknown). Qualifying `(len − remaining) ÷ len`, where `len` is 18/15/12 min for Q1/Q2/Q3 and 12/10/8 min for SQ1/SQ2/SQ3 [A: 2026 formats; correct from the probe if different].
- `Clock`: current remaining = `ClockRemaining − (now − ClockUtc)` when `ClockRunning`, else `ClockRemaining`; floored at 0. Formatted `m:ss` under an hour, `h:mm:ss` otherwise.

### 8.6 Pill (collapsed panel 1)

| Situation | Text | Kind | Glyph |
|---|---|---|---|
| `Phase` Finished/Finalised | `FINAL` | Final | — |
| Track Red | `{lap}` | Red | Flag |
| Track SafetyCar | `{lap} SC` | Yellow | — |
| Track Vsc | `{lap} VSC` | Yellow | — |
| `TrackClearFlash` | `{lap}` | Green | Flag |
| Race, normal | `{lap}/{total}` | Normal | — |
| Qualifying | `Q{part} {Clock}` (`SQ{part} …`); if the measured width exceeds 28, `{Clock}` only | as track | — |

**Width fallback** (the view measures with `FormattedText`, Geist SemiBold 8): if a race pill's text plus glyph exceeds 28, drop the lap (`VSC`, `SC`, flag alone). `FINAL` and `{lap}/{total}` always fit.

### 8.7 Banner (expanded)

| Situation | Text | Kind |
|---|---|---|
| Finished/Finalised | `CHEQUERED FLAG` | Chequered |
| Red | `RED FLAG` | Red |
| SafetyCar | `SAFETY CAR` | SafetyCar |
| Vsc | `VIRTUAL SAFETY CAR` | Vsc |
| `TrackClearFlash` | `TRACK CLEAR` | TrackClear |
| otherwise | — | None |

### 8.8 Race control

`KeepMessage(m)`, true when any of these holds:
- `Category == "SafetyCar"`;
- `Category == "Flag"` and `Flag` is `RED` or `CHEQUERED`;
- the upper-cased `Message` contains any of `PENALTY`, `INVESTIGATION`, `INVESTIGATED`, `NOTED`, `NO FURTHER`, `REPRIMAND`, `DISQUALIFIED`, `BLACK AND WHITE`, or, for qualifying only, `DELETED`.

Everything else is dropped: `Drs`, `BLUE`, `YELLOW`, `DOUBLE YELLOW`, `CLEAR`, `GREEN`, pit exit, `RISK OF RAIN`, track surface.

`MessageHeader(m)`: `LAP {Lap} · RACE CONTROL`, or `RACE CONTROL` when `Lap` is null.

`MessageText(m, tlas)`, rules tried in order [A: the exact wording varies; collect real messages from the recordings in §12.3 and add cases]:
1. Strip a leading `FIA STEWARDS: ` and a trailing ` \d{2}:\d{2}:\d{2}` time.
2. `^(\d+) SECOND TIME PENALTY FOR CAR \d+ \(([A-Z]{3})\) - (.+)$` → `{TLA} {n}s penalty, {words(rest)}`.
3. `^CAR \d+ \(([A-Z]{3})\) TIME PENALTY (\d+) SECONDS? - (.+)$` → `{TLA} {n}s penalty, {words(rest)}`.
4. `^CAR \d+ \(([A-Z]{3})\) (?:TIME|LAP) .* DELETED - (.+)$` → `{TLA} lap deleted, {words(rest)}`.
5. Otherwise `sentence(whole)`.

`words(s)`: lower-case everything, then restore as upper case every three-letter word in the driver TLA set and the words `FIA`, `DRS`, `SC`, `VSC`. `sentence(s)` is `words(s)` with the first letter upper-cased.

Example: `FIA STEWARDS: 5 SECOND TIME PENALTY FOR CAR 4 (NOR) - LEAVING THE TRACK AND GAINING AN ADVANTAGE` → `NOR 5s penalty, leaving the track and gaining an advantage`.

### 8.9 Signature

`Signature(s, showAll, expanded)` = a string joining: card state, pill text and kind, banner, title, session label, progress label, and for each visible row its position, TLA, display name, gap, change, tyre letter, age and opacity, plus the message header and text. Collapsed uses only 5 rows and no expanded fields.

## 9. Settings, drawer, toasts

### 9.1 `Config/SportsSettings.cs` (namespace `AgyPet.Config`)

```csharp
public sealed class SportsSettings
{
    public bool Enabled { get; set; }                 // default false
    public F1Settings F1 { get; set; } = new();
    public void Normalize() { F1 ??= new(); F1.Normalize(); }
}

public sealed class F1Settings
{
    public static readonly int[] ReminderChoices = { 0, 5, 15, 30, 60 };       // 0 = off
    public static readonly int[] DelayChoices = { 0, 5, 10, 20, 30, 60 };
    public bool Enabled { get; set; } = true;
    public int ReminderMinutes { get; set; } = 15;
    public bool RemindRace { get; set; } = true;
    public bool RemindSprint { get; set; } = true;
    public bool RemindQualifying { get; set; } = true;
    public bool RemindSprintQualifying { get; set; } = true;
    public bool RemindPractice { get; set; }
    public bool Toasts { get; set; } = true;
    public int DelaySeconds { get; set; }
    public bool Reminds(F1SessionKind kind);          // maps kind → the flag above
    public void Normalize();                          // snap ReminderMinutes and DelaySeconds to the nearest allowed choice
}
```

### 9.2 Settings page (`Views/SettingsWindow.Sports.cs`)

Copy `SettingsWindow.Music.cs`'s structure. Fields: `_sportsPage`, `_sportsModuleSwitch`, `_sportsEnable`, `_sportsReminder` (ComboBox, width 140), five reminder `CheckBox`es, `_sportsToasts`, `_sportsDelay` (ComboBox, width 140), `_sportsStatus`, `_sportsLoading`, handlers.

| Element | Text |
|---|---|
| Modules list card | `Sports` / `Live F1 timing and session reminders`, with the ⚙ button → `NavigateTo("sports")` |
| Heading | `Sports Module` |
| Brief | `Shows live F1 timing in the pod during races, sprints and qualifying, and reminds you before each session. No account needed.` |
| Toggle | `Enable Sports` / `Show F1 sessions in the pod` |
| Combo | `Remind me before` / `Off`, `5 min`, `15 min`, `30 min`, `1 hour` |
| Checkboxes | `Race`, `Sprint`, `Qualifying`, `Sprint qualifying`, `Practice` (under a label `Remind me about`) |
| Toggle | `Reminder notifications` / `Show a Windows notification at the reminder time` |
| Combo | `Delay live data` / `Off`, `5 s`, `10 s`, `20 s`, `30 s`, `1 min`, description `Match a TV stream that runs behind` |
| Status card | label `F1 status`; status text (below); buttons `Open F1 live timing`, `Refresh schedule` |
| Footnote | `Unofficial. Timing from Formula 1's public live timing feed; schedule from Jolpica. Not affiliated with Formula 1.` |
| Demo page | `Sports States` heading and one button per `SportsDemoKind` (copy the CaptivePortal block) |

**Status text:**

| Condition | Text |
|---|---|
| Disabled | `Disabled` |
| Live or Finished | `Live: {Meeting} {Session}` |
| Unavailable | `Live timing unavailable right now. Reminders still work.` |
| Next session known | `Next: {Meeting} {Session}, {ddd d MMM HH:mm}` (local) |
| No schedule | `No schedule yet. Check your connection.` |
| Schedule but no future session | `Season over. The next calendar appears when it's published.` |

### 9.3 Drawer (`IPodModuleAccess`)

- `LauncherIcon = MaterialSymbols.SportsMotorsports`, `LauncherColor = PodVisualSpec.White`.
- `CreateAccessView() => new ModuleAccessView { StackActions = true }`.
- `Apply(icon, "F1", title, detail, expanded, actions…)`:

  | Condition | Title | Detail |
  |---|---|---|
  | Live/Finished | `Live · {Meeting short} {Session}` | `Lap 38 of 55` or `Q2 · 8:42` |
  | Unavailable | `Live timing unavailable` | `Reminders still work.` |
  | Next known | `Next · {Meeting short} {Session}` | `{ddd HH:mm}` local |
  | Otherwise | `No upcoming sessions` | last winner line, or `Shows F1 sessions while they're live.` |

  `Meeting short` = `MeetingName` with a trailing ` Grand Prix` replaced by ` GP`.
- Actions: `("Live timing", OpenLiveTiming)`, then `("Show card", Unhide)` when `HiddenByUser` during a session, otherwise `("Hide card", Hide)` during a session, then `("Settings", () => MainWindow.Instance?.OpenSettingsWindow("sports"))`.

### 9.4 Toast

`ShowModuleToast("sports", session.Key, title, body, actions, expires, c => c.Sports.Enabled && c.Sports.F1.Enabled && c.Sports.F1.Toasts)`:
- Title `{MeetingName} · {Kind.Label()}`.
- Body `Starts in {n} min ({HH:mm})`.
- Actions `[("Live timing", "live")]`.
- Expires `StartUtc + 1 h`.
- `RemoveModuleToast("sports", key)` when the session goes Live.

## 10. `SportsModule`

```csharp
namespace AgyPet.Modules.Sports;

public sealed class SportsServices
{
    public Func<DateTimeOffset> Clock { get; init; } = () => DateTimeOffset.UtcNow;
    public Func<CancellationToken, Task<string>> FetchSchedule { get; init; } = ct => new F1ScheduleClient().FetchScheduleAsync(ct);
    public Func<CancellationToken, Task<string?>> FetchLastWinner { get; init; } = ct => new F1ScheduleClient().FetchLastWinnerAsync(ct);
    public Func<IF1Feed> CreateFeed { get; init; } = () => new SignalRF1Feed();
    public F1ScheduleStore Store { get; init; } = new(F1ScheduleStore.DefaultPath);
    public Action<string> OpenUri { get; init; } = uri => { try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); } catch { } };
    public Action<string, string, string, IReadOnlyList<ToastNotificationService.ToastAction>, DateTimeOffset> ShowToast { get; init; } =
        (key, title, body, actions, expires) => ToastNotificationService.ShowModuleToast(SportsModule.ModuleId, key, title, body, actions, expires,
            c => c.Sports.Enabled && c.Sports.F1.Enabled && c.Sports.F1.Toasts);
    public Action<string> RemoveToast { get; init; } = key => ToastNotificationService.RemoveModuleToast(SportsModule.ModuleId, key);
    public bool UseSystemEvents { get; init; } = true;    // PowerModeChanged → Resumed
    public bool UseToastRouting { get; init; } = true;
}

public enum SportsDemoKind { Live, LiveExpanded, ShowAll, SafetyCar, Vsc, RedFlag, TrackClear, Finished,
    Qualifying, QualifyingExpanded, PreSession, PreSessionExpanded, Unavailable }

public sealed class SportsModule : IPodCardModule, IPodModuleAccess, IModuleLifecycle, INotifyPropertyChanged
{
    public const string ModuleId = "sports";
    // Id "sports", Name "Sports", Description "Live F1 timing and session reminders", HasSettings true, NormalSize Large
    // IsEnabled ↔ SettingsService.Instance.SportsEnabled
    public SportsServices Services { get; private set; }
    public void UseServices(SportsServices services);     // throws after Start, like CaptivePortal
    public event EventHandler? StatusChanged;            // for the settings page
    public F1Tracker Tracker { get; }
    public string StatusText { get; }                    // §9.2
    public void OpenLiveTiming();  public void Hide();  public void Unhide();  public Task RefreshScheduleAsync();
    public void ShowDemo(SportsDemoKind kind);  public void StopDemo();
}
```

**Lifecycle:**
- `Start`: subscribe to `SettingsService.PropertyChanged`; if enabled, `Activate`.
- `Activate`: load the cached schedule → `Tracker.Schedule`; start a schedule fetch; subscribe to power events and toast routing; `Evaluate`.
- `Deactivate` (disable or `Stop`): dispose the pump (fire-and-forget `DisposeAsync`); stop the timer; cancel fetches; unsubscribe; publish Hidden.

**`Evaluate()`** (UI thread; called after every input and timer tick):
1. `Tracker.Tick(now)`.
2. While `ConsumeReminderDue()` returns a session → `ShowToast`.
3. `ScheduleRefreshDue` → start a fetch (one at a time). Success → parse, `Store.Save`, `Tracker.Schedule`. Failure → nothing (the tracker schedules a retry).
4. `ShouldConnect` and no pump and backoff elapsed → **connect**. `!ShouldConnect` and a pump → **disconnect**.
5. Publish if the presentation or signature changed; `StatusChanged`.
6. Schedule the timer at `NextTick` (copy `CaptivePortalModule.Schedule`, but with wall-clock `DateTimeOffset`; minimum interval 50 ms).

**Connect:**
- `_sequence++`; `pump = new F1FeedPump(Services.CreateFeed(), delay, Clock, F1Teams.Default)`.
- Hook `SnapshotReady` → `dispatcher.BeginInvoke(() => { if (seq == _sequence) { Tracker.Snapshot(s, now); Evaluate(); } })`; `Closed` → `Tracker.FeedClosed` + dispose the pump.
- `Task.Run(pump.StartAsync)`. Exception → on the UI thread: `Tracker.FeedFailed`, dispose the pump. Success → `Tracker.FeedConnected`.
- A settings change of `DelaySeconds` while connected → disconnect and reconnect.

**Presentation:**

| Condition | Visibility | Colour | ContentKey |
|---|---|---|---|
| disabled, or `CardState == Hidden` (no demo) | Hidden | — | `hidden` |
| otherwise | Expanded when hovered, else Normal | `PodVisualSpec.White` | `$"{visibility}\|{cardState}\|{_showAll}\|{kind}"` |

Pass `HoldsPointerCriticalUi: visibility == Expanded`. Content updates within the same key are applied in place by `ApplyContent` (the host diffs keys).

**ApplyContent(view):** `((F1CardView)view).Apply(new F1CardModel(...))`, where `F1CardModel` holds the card state, snapshot, scheduled session, `showAll`, `expanded`, track-clear flag and `now`. The view calls `F1Format` for every string.

**Demo:** `ShowDemo` builds a snapshot from `Tests/Fixtures/F1`-style data embedded in code (a `F1DemoData` static class with the 22-row grid from Appendix A.3) and sets a demo card state; demo bypasses the tracker; `StopDemo` returns to the tracker's state. The hide action in demo calls `StopDemo`.

## 11. Edge cases

| Case | Behaviour |
|---|---|
| F1 locks `TimingData` | Unavailable (§6.6); reminders continue |
| Feed shows the previous session after connecting | No match (§6.2) → PreSession until the new `SessionInfo` arrives |
| Red flag | Track Red; gaps frozen as sent; `PIT` suppressed |
| Rain delay / late start | PreSession `Starting soon` until `Started`, within `WindowCap` |
| Aborted start | `Aborted` counts as Live |
| Session cancelled | No `Started` before `WindowCap` → done, hidden |
| Lapped cars, retirements | `+1L`, `OUT`, 40 % opacity; order from `Position` |
| Driver substitution | `DriverList` is per session; nothing cached across sessions |
| 20/22/24 cars | Data-driven; `Show all {n}` |
| Sprint Saturday (Sprint, then Qualifying) | Separate windows; the second connects at its own `StartUtc − 15 min` (a reconnect, which resubscribes) |
| Pod starts mid-session | Window active → connect now; `Subscribe` gives full state |
| Sleep/resume | `Resumed` → dispose pump, reconnect immediately if `ShouldConnect` |
| Network loss | `FeedClosed` → Stale → backoff reconnect |
| Schedule fetch fails, no cache | Idle; retry hourly; settings status `No schedule yet…` |
| Daylight saving / time zones | Everything UTC internally; local time only when formatting |
| Module disabled mid-session | Deactivate: pump disposed, card hidden |
| Demo while live | Demo wins until `StopDemo`; the pump keeps running |

## 12. Testing

### 12.1 `Tests/SportsTests.cs` (`SportsTests.Run()`, default suite; `Check(bool, string)` with a `"Sports: "` prefix like CaptivePortalTests)

**Merge and readers:**
- object merge keeps untouched keys;
- a scalar update replaces the old value;
- an array update replaces the whole array;
- an integer-keyed object updates elements by index and appends past the end;
- an integer-keyed object onto a missing key creates an object, and `Elements` reads it in index order;
- `_kf` is ignored;
- `_deleted` removes the listed keys;
- `Str`, `Int`, `Bool` accept `"3"` / `3` and `"true"` / `true`;
- `Last` works on both forms.

**Status sources:**
- `SessionData` `{"StatusSeries":{"7":{"SessionStatus":"Started"}}}` → `SessionStatus == "Started"`;
- a later `TrackStatus {"Status":"4"}` → SafetyCar;
- a later `StatusSeries` `TrackStatus:"AllClear"` → Green.

**Schedule:**
- parse Appendix A.4: a sprint weekend gives 6 sessions, a normal weekend 5, sorted by time;
- a missing `time` is skipped;
- a garbage body throws `FormatException`;
- store round-trip;
- a corrupt store file gives an empty list.

**Snapshot builder** with Appendix A.1 + A.2 applied:
- order;
- names and colours (team table, feed fallback, unknown grey, contrast tint for a dark colour);
- `Out` from `Retired`;
- last stint compound and age;
- grid position;
- kind and year from `SessionInfo`;
- `StartUtc` from `StartDate` and `GmtOffset`.

With Appendix A.5 (qualifying): `QualiPart`, `KnockoutAfter == 16` for `NoEntries [22,16,10]` and part 1, the Stats gaps, `KnockedOut`.

**Format:** every row of the §8 tables, plus:
- `Trunc2` (`+2.784` → `+2.78`; `+12.4` unchanged; `5L` unchanged);
- `PIT` suppressed under Red;
- `DisplayName("Nico", "Hülkenberg", "HUL")`;
- position change `↑3`/`↓2`/none, and none in qualifying;
- tyre letters and unknown compound;
- pill for each kind, and the quali short form when wide;
- the clock under and over an hour, and while extrapolating;
- progress fraction clamping;
- the race control keep/drop list (a DRS message, a blue flag and `RISK OF RAIN` are dropped);
- both penalty formats and the deleted-lap format;
- sentence case keeps TLAs;
- the signature changes when a visible gap changes and stays when a non-visible field changes.

**Tracker** (fake clock, schedule with a Race at T):
- `T − 20 min`: Hidden, no connect, `NextTick == T − 15 min`;
- reminder at `T − 15 min` fires exactly once;
- `T − 15 min`: PreSession and `ShouldConnect`;
- a matching snapshot `Inactive` → PreSession; `Started` → Live; `Finished` → Finished; hidden after 30 min; disconnect after `Finalised + 5 min`;
- a non-matching snapshot (other kind, or start 5 h off) stays PreSession;
- Stale after 60 s without messages; back to Live on a fresh snapshot;
- backoff sequence 2/5/15/30/60 s;
- Unavailable after 5 failures, retry every 5 min, cleared by a good snapshot;
- `Withheld` → Unavailable;
- window cap at `T + 4 h`;
- reminders off for practice by default;
- pod start at `T − 3 min` fires the reminder immediately;
- pod start at `T + 30 min` connects immediately;
- Hide/Unhide;
- track-clear flash ends after 60 s or a lap change;
- **with no session within 24 h, `NextTick` is the next schedule refresh or `T − 15 min`, never sooner.**

**Module** (fake services, `FakeF1Feed` that returns Appendix A.1 from `StartAsync` and raises messages on demand):
- Hidden ↔ Normal ↔ Expanded;
- hover-out resets Show all;
- card click and the button open `LiveTimingUrl`;
- the toast is shown once with the §9.4 strings and removed at Live;
- disabling disposes the feed;
- a `DelaySeconds` change reconnects;
- drawer titles and actions for each condition in §9.3;
- `StatusText` for each condition in §9.2;
- each `SportsDemoKind` produces a non-hidden presentation except `Unavailable` (Hidden card, drawer text set).

### 12.2 `Tests/SportsUiTests.cs` (`--ui-sports`)

Copy `RunUiCaptivePortalTest`: fake services, `CreateQuietPod()`, `window.GetCard("sports")`, save `obj/sports-{kind}.png` for every demo kind.

Check standalone `F1CardView` layout at 100/125/150 % DPI (`FormattedText` with `pixelsPerDip` 1.0/1.25/1.5):
- the collapsed panel widths sum to 200, with the first and last at 44;
- after the width fallback (§8.6), every pill text for laps 1–78 fits 28 (panel 1 content 32 − pill padding 4), and `24 VSC` fits without falling back;
- `WWW` + dot fits 37.33;
- `+12.45` fits 37.33;
- expanded heights 285 / 305 / 465 / 485 (±1) with the Appendix data;
- `N. Hülkenberg` is trimmed (its `TextBlock.ActualWidth` ≤ the name column);
- the `Show all 22` and `Live timing` labels fit 90 − button padding;
- the pre-session title `Race in 1 h 05 min` fits 152.

### 12.3 Probe and replay (`Tests/SportsProbe.cs`)

- `dotnet run --project Tests/ApprovalTests.csproj --no-build -- --f1-probe [--minutes 30]`:
  1. Prints `StreamingStatus.json`.
  2. Connects with `SignalRF1Feed`, subscribes `SignalRF1Feed.Topics`, prints the reply's topic keys and, for each requested topic, `present` / `missing`.
  3. Prints `DriverList` team names (for §7.1), `SessionInfo` `Type`/`Name`, `TimingData.Withheld`.
  4. Every 60 s, prints message counts per topic and bytes received.
  5. Writes a recording to `Tests/Output/F1/{yyyyMMdd-HHmm}-{SessionInfo.Name}.jsonl` (git-ignored; never commit recordings): line 1 `{"kind":"subscribe","received":"…","data":{…}}`, then one `{"kind":"feed","received":"…","topic":"…","ts":"…","data":{…}}` per message.
  6. Stops after `--minutes` or Ctrl+C.
  Offline (no session) it must still connect, subscribe, print what it got, and exit cleanly.
- `--f1-replay <recording.jsonl> [--speed 10]`: opens the quiet pod with the Sports module wired to a `RecordedF1Feed` (returns line 1 from `StartAsync`, then raises each feed line after `(received − previous received) ÷ speed`) and a fake schedule whose current session matches the recording. For manual viewing; not part of the default suite.

### 12.4 Manual (live weekend)

Run the probe during Mexico City FP1 (30 Oct 18:30 UTC), then the app with the module enabled during Mexico City Qualifying (31 Oct 21:00 UTC) and the Race (1 Nov 20:00 UTC). Check:
- reminder toast at the reminder time; pre-session card at −15 min;
- live card within seconds of the start;
- the top 5 and gaps match formula1.com's live timing;
- SC/VSC/red banners within a few seconds;
- Show all, hover-out reset, both buttons;
- Finished card for 30 min, then hidden;
- Task Manager CPU and memory against §12.5.

### 12.5 Resource targets

| Situation | Target |
|---|---|
| Enabled, no session | 0.0 % CPU; no connection; at most one timer deadline |
| Live, collapsed | < 1 % average CPU; ≤ 2 UI updates a second; < 15 MB extra private memory |
| Network while live | the probe's measured rate; expected under 100 KB/min (§2.3, fewer topics) [A] |

## 13. Docs

- **README feature bullet** (after Music): `- **Sports module (optional, F1)**: During races, sprints and qualifying, a card shows the top 5 with gaps, tyres and safety-car or red-flag status; hover for the top 10 or the whole field and the latest race control message. Reminders before each session. Turn it on in **Settings → Modules → Sports ⚙**. See [docs/sports-module-plan.md](docs/sports-module-plan.md).`
- **README privacy bullet:** `- **Sports privacy**: The module downloads the F1 calendar from Jolpica once a day and, only during a session, connects to Formula 1's public live timing feed. It sends nothing about you, uses no account, and stores only the calendar in %LocalAppData%\agPod\sports.`

## 14. Milestones (behind the module toggle, default off)

Do them in order. Each ends with the §0 commands passing.

**M0: client, state, probe** (before 30 Oct 18:30 UTC if possible)
- [ ] Package and font resources (§4.2 `AgyPet.csproj`).
- [ ] `F1Types.cs`, `LiveTimingState.cs`, `F1Feed.cs` (`IF1Feed`, `SignalRF1Feed` only), `F1Recording.cs` (writer).
- [ ] Merge, reader and status-source tests (§12.1) with Appendix A fixtures.
- [ ] `--f1-probe`; run it offline. **Exit:** connects and subscribes with no exception, prints the topic list, exits cleanly.
- [ ] Run the probe during Mexico City FP1 (or the next session) and keep the recording. **Exit:** this plan's §2.3 **[A]** items are updated to [V] or corrected.

**M1: core logic**
- [ ] `F1Schedule.cs`, `F1Teams.cs`, `F1SnapshotBuilder.cs`, `F1Format.cs`, `F1Tracker.cs`, `F1FeedPump`.
- [ ] All §12.1 tests except Module. **Exit:** default suite green.

**M2: module and collapsed card**
- [ ] `SportsSettings.cs` + `PetConfig`/`SettingsService` edits, `SportsModule.cs`, registry entry.
- [ ] `F1CardView` collapsed (§7.2) and pre-session (§7.5), `MaterialSymbols` glyphs.
- [ ] Module tests (§12.1); `--f1-replay`; `RecordedF1Feed`. **Exit:** a recording replays in the pod as a collapsed card.

**M3: expanded card and the rest**
- [ ] Expanded (§7.3), qualifying variant (§7.4), banners, Show all.
- [ ] Toasts, drawer, settings page, demo kinds, README, privacy line, `THIRD-PARTY-LICENSES`, installer cleanup.
- [ ] `--ui-sports` (§12.2). **Exit:** previews look like the Figma frames; all checks pass.

**M4: live check**
- [ ] §12.4 on a live weekend (Mexico City, or any later 2026 round; otherwise the first 2027 session). **Exit:** checklist done, §12.5 targets met, findings written back into this plan.

## 15. Risks

| Risk | Mitigation |
|---|---|
| F1 locks more streams (it did in 2025, and the static archive is already 401) | Unavailable state; reminders and drawer keep working; only `F1Feed`/`F1SnapshotBuilder` change for a new source |
| The SignalR client fails against F1 | M0 is first; WebSockets-only fallback (§5.4); stop and report if both fail |
| Few live sessions left in 2026 | Synthetic fixtures for logic; the first recording drives replay for the UI; the live check can slip to March 2027 |
| Unofficial feed in a distributed app | Footnote; no login; no data redistribution; no logo asset shipped [S-17] |
| 22-row card repaint at 2 Hz | Signature check (§7.6), coalescing, no animations; measured in M4 |
| Race control wording varies | Fallback sentence case; add patterns from recordings |

## 16. Decision register

### Decided (28 October 2026)

| ID | Decision |
|---|---|
| S-02 | Live sessions: Race, Sprint, Qualifying, Sprint Qualifying. Practice: reminders only, off by default |
| S-03 | No favourite driver in v1 |
| S-04 | Card click and the second expanded button open `https://www.formula1.com/en/timing/f1-live` |
| S-05 | Position changes green up, red down, hidden at 0 |
| S-06 | Collapsed gaps are intervals (2 decimals, truncated); expanded gaps are to the leader (as sent) |

### Open (recommendations used until the owner answers)

| ID | Decision | Recommendation |
|---|---|---|
| S-01 | Name | `Sports` in UI and code; `F1` inside it |
| S-07 | Schedule source | Jolpica, cached on disk |
| S-08 | Live client | `Microsoft.AspNetCore.SignalR.Client` |
| S-09 | Reminder default | 15 min, toast on, the four live kinds |
| S-10 | Spoiler delay | Included, default off |
| S-11 | Ferrari (`#ED1131` vs `#DC0000`) and soft tyre (`#ED1131` vs `#FF383C`) | `#ED1131` for both until picked |
| S-12 | Expanded padding 8 and race control radius 6 (pod standard 5 and 8) | Keep the frames' values |
| S-13 | Registry order | After Music |
| S-14 | Frames to design | Qualifying, pre-session, track-clear and chequered banners, intermediate/wet tyres, four team colours; §7.4/§7.5 recommendations until then |
| S-15 | After the flag | `FINAL` pill and chequered banner for 30 min, then hidden |
| S-16 | Show all on hover-out | Resets to top 10 |
| S-17 | F1 logo on the button | Text `Live timing` + arrow until the owner supplies an asset |

## 17. Future (not v1)

- Football (football-data.org), frames in [mockups/football-live-match.html](mockups/football-live-match.html).
- Favourite driver; practice live; optional F1 TV sign-in; weather line; AOD mini.

---

## Appendix A. Synthetic fixtures

Create these files under `Tests/Fixtures/F1/` exactly (hand-written in the feed's real shapes; no copied F1 data). Tests load them relative to the repo root, as Calendar does: `File.ReadAllText("Tests/Fixtures/F1/subscribe-race.json")` [V: `Tests/CalendarTests.cs:300`]. The suite is run from the repo root (§0).

### A.1 `subscribe-race.json` (4 drivers, lap 37 of 55, before a safety car)

```json
{
  "Heartbeat": { "Utc": "2026-11-01T20:58:00.000Z", "_kf": true },
  "SessionInfo": { "Meeting": { "Name": "Mexico City Grand Prix", "Location": "Mexico City", "Circuit": { "ShortName": "Mexico City" } },
    "Key": 11400, "Type": "Race", "Name": "Race", "StartDate": "2026-11-01T14:00:00", "GmtOffset": "-06:00:00",
    "Path": "2026/2026-11-01_Mexico_City_Grand_Prix/2026-11-01_Race/", "_kf": true },
  "SessionData": { "Series": [ { "Utc": "2026-11-01T20:03:00Z", "Lap": 1 } ],
    "StatusSeries": [ { "Utc": "2026-11-01T19:30:00Z", "TrackStatus": "AllClear" }, { "Utc": "2026-11-01T20:03:00Z", "SessionStatus": "Started" } ], "_kf": true },
  "TrackStatus": { "Status": "1", "Message": "AllClear", "_kf": true },
  "LapCount": { "CurrentLap": 37, "TotalLaps": 55, "_kf": true },
  "DriverList": {
    "16": { "RacingNumber": "16", "Tla": "LEC", "FirstName": "Charles", "LastName": "Leclerc", "TeamName": "Ferrari", "TeamColour": "E8002D", "Line": 1 },
    "63": { "RacingNumber": "63", "Tla": "RUS", "FirstName": "George", "LastName": "Russell", "TeamName": "Mercedes", "TeamColour": "27F4D2", "Line": 2 },
    "44": { "RacingNumber": "44", "Tla": "HAM", "FirstName": "Lewis", "LastName": "Hamilton", "TeamName": "Ferrari", "TeamColour": "E8002D", "Line": 3 },
    "27": { "RacingNumber": "27", "Tla": "HUL", "FirstName": "Nico", "LastName": "Hülkenberg", "TeamName": "Audi", "TeamColour": "1A1A1A", "Line": 4 }
  },
  "TimingData": { "Withheld": false, "Lines": {
    "16": { "Position": "1", "Line": 1, "GapToLeader": "LAP 37", "IntervalToPositionAhead": { "Value": "LAP 37", "Catching": false }, "InPit": false, "Retired": false, "Stopped": false },
    "63": { "Position": "2", "Line": 2, "GapToLeader": "+0.427", "IntervalToPositionAhead": { "Value": "+0.427", "Catching": true }, "InPit": false, "Retired": false, "Stopped": false },
    "44": { "Position": "3", "Line": 3, "GapToLeader": "+0.702", "IntervalToPositionAhead": { "Value": "+0.275", "Catching": false }, "InPit": false, "Retired": false, "Stopped": false },
    "27": { "Position": "4", "Line": 4, "GapToLeader": "1L", "IntervalToPositionAhead": { "Value": "1L", "Catching": false }, "InPit": false, "Retired": false, "Stopped": false }
  }, "_kf": true },
  "TimingAppData": { "Lines": {
    "16": { "GridPos": "4", "Stints": [ { "Compound": "HARD", "New": "true", "TotalLaps": 12 }, { "Compound": "MEDIUM", "New": "true", "TotalLaps": 24 } ] },
    "63": { "GridPos": "1", "Stints": [ { "Compound": "MEDIUM", "New": "true", "TotalLaps": 22 } ] },
    "44": { "GridPos": "5", "Stints": [ { "Compound": "MEDIUM", "New": "false", "TotalLaps": 22 } ] },
    "27": { "GridPos": "12", "Stints": [ { "Compound": "SOFT", "New": "true", "TotalLaps": 3 } ] }
  }, "_kf": true },
  "RaceControlMessages": { "Messages": [
    { "Utc": "2026-11-01T20:03:00", "Lap": 1, "Category": "Flag", "Flag": "GREEN", "Scope": "Track", "Message": "GREEN LIGHT - PIT EXIT OPEN" },
    { "Utc": "2026-11-01T20:41:00", "Lap": 21, "Category": "Other", "Message": "FIA STEWARDS: 5 SECOND TIME PENALTY FOR CAR 4 (NOR) - LEAVING THE TRACK AND GAINING AN ADVANTAGE" },
    { "Utc": "2026-11-01T20:50:00", "Lap": 33, "Category": "Drs", "Status": "ENABLED", "Message": "DRS ENABLED" }
  ], "_kf": true },
  "ExtrapolatedClock": { "Utc": "2026-11-01T20:58:00Z", "Remaining": "01:05:00", "Extrapolating": true, "_kf": true }
}
```

Expected after A.1 alone:
- Rows LEC, RUS, HAM, HUL.
- Collapsed gaps: panel 1 pill `37/55`; RUS `+0.42`; HAM `+0.27`; HUL `+1L`.
- Expanded gaps: LEC `-`, RUS `+0.427`, HAM `+0.702`, HUL `+1L`.
- Changes: LEC `↑3`, RUS `↓1`, HAM `↑2`, HUL `↑8`.
- Tyres: LEC `M 24`, RUS `M 22`, HAM `M 22`, HUL `S 3`.
- Message `LAP 21 · RACE CONTROL` / `NOR 5s penalty, leaving the track and gaining an advantage`.
- HUL's colour: `#1A1A1A` is dark, but `audi` matches the team table first (`#FF2200`). The contrast rule is tested separately with an unknown team and a dark feed colour.

### A.2 `feed-race.jsonl` (one JSON object per line: `{"topic":…,"ts":…,"data":…}`)

```
{"topic":"TrackStatus","ts":"2026-11-01T20:58:10Z","data":{"Status":"4","Message":"SCDeployed"}}
{"topic":"RaceControlMessages","ts":"2026-11-01T20:58:10Z","data":{"Messages":{"3":{"Utc":"2026-11-01T20:58:10","Lap":37,"Category":"SafetyCar","Status":"DEPLOYED","Mode":"SAFETY CAR","Message":"SAFETY CAR DEPLOYED"}}}}
{"topic":"TimingData","ts":"2026-11-01T20:58:30Z","data":{"Lines":{"44":{"InPit":true}}}}
{"topic":"TimingAppData","ts":"2026-11-01T20:58:55Z","data":{"Lines":{"44":{"Stints":{"1":{"Compound":"HARD","New":"true","TotalLaps":0}}}}}}
{"topic":"TimingData","ts":"2026-11-01T20:59:00Z","data":{"Lines":{"44":{"InPit":false,"Position":"4","GapToLeader":"+3.910","IntervalToPositionAhead":{"Value":"+3.208"}},"27":{"Position":"3","GapToLeader":"1L","IntervalToPositionAhead":{"Value":"1L"}}}}}
{"topic":"LapCount","ts":"2026-11-01T21:00:00Z","data":{"CurrentLap":38}}
{"topic":"SessionData","ts":"2026-11-01T21:02:00Z","data":{"StatusSeries":{"2":{"Utc":"2026-11-01T21:02:00Z","TrackStatus":"AllClear"}}}}
{"topic":"TimingData","ts":"2026-11-01T21:03:00Z","data":{"Lines":{"27":{"Retired":true,"Stopped":true}}}}
```

Expected after A.1 + A.2:
- Line 1: `Track == SafetyCar`; pill `37 SC`; banner `SAFETY CAR`; message `SAFETY CAR DEPLOYED` → `Safety car deployed`.
- Line 3: HAM `PIT`.
- Line 4: HAM's tyre `H 0` (a second stint appended by index).
- Line 7: `Track == Green` and `TrackClearFlash` on (pill `38` green + flag).
- Line 8: HUL `OUT` at 40 %.

### A.3 Demo grid (`F1DemoData`, also used by UI tests)

22 rows in this order, with designer team colours via `F1Teams`, gaps to the leader `-`, `+0.427`, `+0.702`, `+1.123`, `+1.340`, `+1.355`, `+1.390`, `+1.567`, `+2.670`, `+2.704`, then `+3.100` … `+9.100` in 0.6 steps (11 values), and the last car `1L`:

LEC Ferrari, RUS Mercedes, HAM Ferrari, NOR McLaren, HAD Red Bull Racing, LAW Racing Bulls, LIN Racing Bulls, BOR Audi, COL Alpine, GAS Alpine, VER Red Bull Racing, ANT Mercedes, PIA McLaren, ALO Aston Martin, STR Aston Martin, ALB Williams, SAI Williams, OCO Haas F1 Team, BEA Haas F1 Team, HUL Audi, PER Cadillac, BOT Cadillac.

- Tyres alternate M/H/S with ages 24, 22, 22, 16, 18, 27, 25, 3, 21, 12, then any.
- Lap 38/55; meeting `British Grand Prix`, circuit `Silverstone Circuit`, year 2026.
- Message `LAP 21 · RACE CONTROL` / `NOR 5s penalty, leaving the track`.
- Racing numbers are placeholders.

### A.4 `jolpica-schedule.json`

```json
{ "MRData": { "series": "f1", "total": "2", "RaceTable": { "season": "2026", "Races": [
  { "season": "2026", "round": "9", "raceName": "British Grand Prix",
    "Circuit": { "circuitId": "silverstone", "circuitName": "Silverstone Circuit" },
    "date": "2026-07-05", "time": "14:00:00Z",
    "FirstPractice": { "date": "2026-07-03", "time": "11:30:00Z" },
    "SprintQualifying": { "date": "2026-07-03", "time": "15:30:00Z" },
    "Sprint": { "date": "2026-07-04", "time": "11:00:00Z" },
    "Qualifying": { "date": "2026-07-04", "time": "15:00:00Z" } },
  { "season": "2026", "round": "19", "raceName": "Mexico City Grand Prix",
    "Circuit": { "circuitId": "rodriguez", "circuitName": "Autódromo Hermanos Rodríguez" },
    "date": "2026-11-01", "time": "20:00:00Z",
    "FirstPractice": { "date": "2026-10-30", "time": "18:30:00Z" },
    "SecondPractice": { "date": "2026-10-30", "time": "22:00:00Z" },
    "ThirdPractice": { "date": "2026-10-31" },
    "Qualifying": { "date": "2026-10-31", "time": "21:00:00Z" } }
] } } }
```

Expected:
- British: 5 sessions (FP1, SQ, Sprint, Q, Race).
- Mexico: 4 (FP3 has no time and is skipped).
- Keys like `f1:2026:19:Race`.

### A.5 `subscribe-quali.json`

Like A.1 but with:
- `SessionInfo.Type "Qualifying"`, `Name "Qualifying"`;
- `TimingData` top level `"SessionPart": 1, "NoEntries": [22, 16, 10]`;
- each line with `"Stats": [ {"TimeDiffToFastest": "+0.214", "TimeDifftoPositionAhead": "+0.214"}, {"TimeDiffToFastest": "", "TimeDifftoPositionAhead": ""}, {"TimeDiffToFastest": "", "TimeDifftoPositionAhead": ""} ]` (P1 with empty strings), `"KnockedOut": false`, `"BestLapTimes": [ {"Value": "1:17.012"}, {}, {} ]`;
- `ExtrapolatedClock {"Remaining": "00:08:42", "Extrapolating": true}`;
- no `GridPos`.

Expected:
- pill `Q1 8:42`;
- `KnockoutAfter == 16`;
- gaps from `Stats[0]`;
- no position changes.
