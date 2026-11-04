# Wi-Fi sign-in (captive portal) module: implementation plan

21 October 2026. Implemented in the working tree, off by default. Sources:
- the working tree on `drawer-idle-scaling-calendar` at `c90f3fe` (Music changes and Scrobbler uncommitted)
- [generic-pod-visual-spec.md](generic-pod-visual-spec.md), [downloads-module-plan.md](downloads-module-plan.md) (the S-width card and green finished flash this module reuses)
- the owner's brief on 21 October 2026: when Wi-Fi is connected but Windows says **"Action needed, no internet"** (a captive portal such as the campus network `KIET`), show something in the pod that **opens the portal's sign-in page on click**, instead of going through Settings → Wi-Fi → "Open browser and connect"

**Legend**
- **[V]**: verified in the repo.
- **[A]**: an assumption to check during implementation.
- **[W-nn]**: a decision. §13 lists the open ones (none have been decided by the owner yet).

**Implementation notes (21 October 2026)**
- The card moved from S to **M (150)** at the owner's request after the first build clipped `Signing…`, the host line and both button labels, and painted the **Open** label black on the black button (W-02, §4).

There are no Figma frames for this module. Every value in §4 is a recommendation built from the generic S tokens.

---

## 1. Summary

A card that appears **only while the current network needs a browser sign-in**, at width **M (150 DIP)** [W-02]:
- Normal: the `captive_portal` glyph, the network name (`KIET`) and **Sign in**. A click on the card opens the portal's sign-in page in the default browser. That one click is the whole point of the module.
- Hover expands to a sentence about what's going on, the portal's host name (so you can see where you're about to type a password), and **Sign in** / **Hide**.
- After the click the card reads **Signing in…**. When Windows reports full internet access, the card turns green for 3 s (**Connected**) and hides.
- If the portal logs you out later (many campus portals expire sessions), the card comes back.
- Nothing is polled while you're online. The module wakes on Windows' network-change event and makes **one** HTTP request when a portal is detected.

**How it finds the portal page:** Windows decides "Action needed" by requesting `http://www.msftconnecttest.com/connecttest.txt` (NCSI). On a portal network that request is intercepted. The module makes the same request **without following redirects** and reads the portal's address from the `Location` header. When the portal intercepts without a redirect, it falls back to `http://www.msftconnecttest.com/redirect`, the page Windows' own "Open browser and connect" button opens.

**What it doesn't do (v1):** store, fill in or submit your portal username and password (the browser's password manager already does that, §5.8); detect portals that Windows itself doesn't detect (the drawer still offers a manual **Open sign-in page**, §5.6); keep a portal session alive.

## 2. What exists in the repo

| # | Finding | Evidence |
|---|---|---|
| R1 | Card modules implement `IPodCardModule`, optionally `IModuleLifecycle` and `IPodModuleAccess`. The host owns geometry; modules pick visibility, colour and a content key. | [V] `Modules/PodCardModule.cs`, `Modules/PodModuleAccess.cs` |
| R2 | The M preset: card 150 × 40, shell 156 × 46; icon slot 24 × 24 at (8, 8); text column 102 wide from x = 40; expanded body 134 wide; buttons 24 high, radius 12, 4 gap. Calendar and Scrobbler use M. | [V] `Controls/PodVisualSpec.cs`, `CalendarModule.cs:130` |
| R3 | Downloads already has an S card with a green finished flash: `FinishedSurface = #2DC66B`, 4 s. | [V] `Modules/Downloads/DownloadsModule.cs:41` |
| R4 | The project targets `net10.0-windows10.0.19041.0` and already calls WinRT (`Windows.Media.Control` in Music), so `Windows.Networking.Connectivity` is available with no new packages. | [V] `AgyPet.csproj:5`, `Modules/Music/GsmtcMediaSource.cs:3-5` |
| R5 | Calendar subscribes to `System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged` behind a `UseSystemEvents` service flag. That event only reports "any adapter up", not portal state, so this module needs the WinRT event instead. | [V] `Modules/Calendar/CalendarModule.cs:169,187,276` |
| R6 | Browsers are opened with `Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })`, injected as an `OpenUri`/`OpenBrowser` service in Calendar and Scrobbler. | [V] `CalendarModule.cs:38`, `ScrobblerModule.cs:25` |
| R7 | The only `HttpClient` is Calendar's `SharedHttp`, which follows redirects. The probe needs its own handler with `AllowAutoRedirect = false`. | [V] `CalendarModule.cs:28-46` |
| R8 | `ModuleAccessView` (the drawer) renders icon, subtitle, title, detail and buttons. | [V] `Controls/ModuleAccessView.cs` |
| R9 | `PodPrivacy.IsOn` reads Calendar's privacy flag. | [V] `Utils/PodPrivacy.cs` |
| R10 | Settings: one object per module on `AppConfigData`, an `<Module>Enabled` property and `Update<Module>` mutator on `SettingsService`, a `Views/SettingsWindow.<Module>.cs` page. | [V] `Config/SettingsService.cs:146-185` |
| R11 | Material Symbols live in `Controls/MaterialSymbols.cs`. There's no Wi-Fi or `captive_portal` glyph yet; `Check` exists. | [V] |
| R12 | Registry order: Antigravity, Calendar, Pomodoro, Downloads, Music, Screenshots, Scrobbler. | [V] `Modules/ModuleRegistry.cs:164-175` |
| R13 | Test harness: default suite plus `--ui-<module>` modes writing previews to `obj/`. | [V] `Tests/Program.cs:39-54` |
| R14 | Nothing in the repo touches captive portals or Wi-Fi today. | [V] grep |

## 3. Behaviour

### 3.1 What counts as "sign-in needed"

The module trusts Windows' own verdict:
- `NetworkInformation.GetInternetConnectionProfile()` is the profile Windows uses for internet traffic.
- Its `GetNetworkConnectivityLevel()` is `ConstrainedInternetAccess`. Windows sets that level when NCSI sees its probe intercepted, which is what Settings shows as "Action needed, no internet" [A: confirm on the KIET network that the level is `ConstrainedInternetAccess` and not `LocalAccess`].

Any other level hides the card:

| Level | Meaning | Card |
|---|---|---|
| `InternetAccess` | Online | Hidden (or the Connected flash, §3.2) |
| `ConstrainedInternetAccess` | Portal | Shown |
| `LocalAccess`, `None`, no profile | Not a portal problem | Hidden |

Wired captive portals (hotel Ethernet) count too. The label then reads `Network` instead of the Wi-Fi name.

### 3.2 States

| State | Entered when | Shown in pod |
|---|---|---|
| **Online / idle** | Level is anything but Constrained | Hidden |
| **Finding portal** | Level became Constrained | Hidden (the probe takes < 5 s; the card appears once it knows what to open) [A] |
| **Sign-in needed** | Probe finished (portal URL or fallback) | Normal |
| **Signing in** | The user clicked Sign in | Normal, title `Signing in…` |
| **Connected** | Level went from Constrained to `InternetAccess` while the card was shown | Green flash, 3 s, then Hidden |
| **Hidden by user** | **Hide** pressed | Hidden until the network changes (§3.4) |

- **Signing in** goes back to **Sign-in needed** after 2 min without reaching Online, so a failed attempt can be retried with the same one click.
- A move from Constrained to **another** network (different profile) skips the flash and just hides.

### 3.3 What the card shows

| Situation | Visibility | Subtitle | Title | Body (expanded) |
|---|---|---|---|---|
| Sign-in needed | Normal | `KIET` | `Sign in` | — |
| Sign-in needed, hovered | Expanded | `KIET` | `Sign in` | `This network needs you to sign in in your browser.` · host `gateway.kiet.edu` · **Sign in** / **Hide** |
| Signing in | Normal | `KIET` | `Signing in…` | — |
| Signing in, hovered | Expanded | `KIET` | `Signing in…` | `Finish signing in in your browser.` · host · **Reopen** / **Hide** |
| Connected | Normal, green | `KIET` | `Connected` | — |
| Name unknown (§5.2) or privacy mode | as above | `Wi-Fi` / `Network` | as above | host hidden in privacy mode |

- The host line shows only the host of the portal URL (e.g. `10.10.0.1` or `gateway.kiet.edu`), never the path or query, which often carries your MAC and IP address.
- With the fallback URL the host line reads `Windows sign-in page` instead of `www.msftconnecttest.com`.

### 3.4 Interaction

- **Card background click** (Normal or Expanded): open the portal URL in the default browser and enter **Signing in**. This works on the very first click, without hovering first.
- **Sign in / Reopen:** the same action.
- **Hide:** hide the card for this network until it reconnects: a different profile, the same profile after a disconnect, or resume from sleep [W-07].
- **Hover:** expands after the shared 180/300 ms delays.
- The module **never opens the browser by itself** unless the owner turns on **Open the sign-in page automatically** in Settings [W-04]. It never types into, reads or submits the portal page.

### 3.5 Notifications

None [W-05]. Windows already shows its own "Sign in to the network" notification for portals in most setups, and the pod card is the in-app notice.

## 4. Visual specification (M = 150, generic tokens unless noted)

**Surface** [W-03]: amber **`#FFD66B`** while sign-in is needed (it should read as "needs you", distinct from Antigravity's teal and Downloads' grey). Connected flash: Downloads' green **`#2DC66B`**.

**Normal (150 × 40):**
- Padding 8/5.
- Icon slot (8, 8), 24 × 24: Material Symbol **`captive_portal`** (outlined, weight 400) [A: path data copied from the upstream repo, like the existing glyphs]. Connected: **`wifi`**, or `Check` if `wifi` turns out to read poorly at 24 [A].
- Text column from x = 40, 102 wide: the generic compact stack, subtitle (SemiBold 10 / 13, the network name, end ellipsis) then title (SemiBold 12 / 16).
  - `Sign in`, `Signing in…` and `Connected` all fit 102 at 12, checked at 100/125/150 % DPI in `--ui-captiveportal`.
- Signing in: the glyph at 60 % opacity. No spinner: a looping animation would repaint the layered window every frame (downloads plan R6).

**Expanded (100 × measured height):**
- Header (26 high): icon + subtitle/title, as Normal, at y = 5.
- Description box (134 wide, black 10 %, radius 8, padding 4/6): the sentence from §3.3 (Medium 8 / 10, at most 2 lines) then the host (Medium 10 / 13, end ellipsis).
- Buttons: **Sign in** / **Reopen** (primary, black fill, white label) and **Hide** (secondary, 1 px black border), 65 × 24 each with a 4 gap. Labels must fit 45 inside the button padding, which is why the signing-in action is `Reopen`, not `Open again` (≈ 50). Labels are explicit `TextBlock`s with their own foreground, as in Screenshots, because the global `TextBlock` style otherwise paints the primary label black on black.
- Padding 5 top, 8 sides and bottom; section gap 6.
- Height: 5 + 26 + 6 + (4 + 20 + 2 + 13 + 4) + 6 + 24 + 8 = **118** with a two-line sentence.

**Drawer:** `captive_portal` on the amber surface.

**Still to design:** all of the above is a recommendation. Frames for Normal, Expanded, Signing in and Connected would replace it.

## 5. Architecture

```
ModuleRegistry ─► CaptivePortalModule : IPodCardModule, IPodModuleAccess, IModuleLifecycle
                    │ Presentation · one DispatcherTimer (only for the flash, the 2 min signing-in timeout and probe retries)
                    │ CreateContentView → CaptivePortalCardView · CreateAccessView → ModuleAccessView
                    ├─ NetworkWatch        WinRT NetworkStatusChanged → UI thread; reads level, profile id, name (§5.1–5.2)
                    ├─ PortalProbe         one no-redirect GET to the NCSI URL; classifies the reply (§5.3)
                    ├─ PortalTracker       pure state machine from §3.2 (§5.4)
                    └─ PortalUrlRules      what URL may be opened, what host to display (§5.5)
Config/CaptivePortalSettings (in config.json) ─ Settings → Modules → Wi-Fi sign-in page
```

**New files** (rough size):

| File | Purpose | ~Lines |
|---|---|---|
| `Modules/CaptivePortal/NetworkWatch.cs` | WinRT event subscription, snapshot of the internet profile | 70 |
| `Modules/CaptivePortal/PortalProbe.cs` | The NCSI request and reply classification | 80 |
| `Modules/CaptivePortal/PortalTracker.cs` | States, timings, `NextTick` | 140 |
| `Modules/CaptivePortal/PortalUrlRules.cs` | Scheme/length checks, display host | 40 |
| `Modules/CaptivePortal/CaptivePortalModule.cs` | Module, services, presentation, demo | 250 |
| `Controls/CaptivePortalCardView.cs` | Normal, expanded, signing in, connected | 200 |
| `Config/CaptivePortalSettings.cs` | Settings model | 10 |
| `Views/SettingsWindow.CaptivePortal.cs` | Settings page | 90 |
| `Tests/CaptivePortalTests.cs`, `Tests/CaptivePortalUiTests.cs` + `--ui-captiveportal` | Tests and previews | 350 |

**Edits:** `ModuleRegistry` [W-08], `SettingsService` (`CaptivePortalEnabled`, `CaptivePortal`, `UpdateCaptivePortal`, kept on reset), `AppConfigData.CaptivePortal`, `MaterialSymbols` (`CaptivePortal`, `Wifi`), `SettingsWindow.xaml(.cs)` (Modules card + page), README, `Tests/Program.cs`.

### 5.1 `NetworkWatch`
- Subscribes to `NetworkInformation.NetworkStatusChanged`, which fires on a thread-pool thread; posts to the UI dispatcher and **coalesces** bursts (one read 500 ms after the last event; Windows raises several per change) [A].
- A read produces `NetworkSnapshot(Level, ProfileId, DisplayName, IsWlan)` from `GetInternetConnectionProfile()`:
  - `Level`: `GetNetworkConnectivityLevel()`.
  - `ProfileId`: `NetworkAdapter.NetworkAdapterId` + `ProfileName`, used only to tell networks apart in memory, never stored.
  - `IsWlan`: `IsWlanConnectionProfile`.
- Also re-reads on resume (`SystemEvents.PowerModeChanged`) and once on `Start`, so a portal that was already there at login shows up.
- `UseSystemEvents = false` in tests, which drive snapshots directly.

### 5.2 The network name
- `ProfileName` usually equals the SSID for Wi-Fi.
- **Windows 11 24H2 and later gate Wi-Fi SSID APIs behind the location permission** for desktop apps [A: check whether `ProfileName` is affected or only `WlanConnectionProfileDetails.GetConnectedSsid()` / `WlanQueryInterface`]. The module never asks for location: if the name comes back empty, the card says `Wi-Fi` (or `Network` when not WLAN).

### 5.3 `PortalProbe`
- Its own `HttpClient` with `SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = 3 s }`, request timeout **5 s**, created when the module starts and disposed on stop.
- Request: `GET http://www.msftconnecttest.com/connecttest.txt`, plain HTTP (a portal can only intercept unencrypted traffic). Default headers; no cookies; nothing about the user.
- Classification:

  | Reply | Result |
  |---|---|
  | `200` and body exactly `Microsoft Connect Test` | **Online** (Windows' level is stale; hide and re-read the level) |
  | `301/302/303/307/308` with a `Location` that passes §5.5 | **Portal at** that URL (relative locations resolved against the probe URL) |
  | `511 Network Authentication Required` (RFC 6585) | **Fallback** (the body's link isn't parsed in v1) |
  | `200` with any other body, other status, timeout, connection error | **Fallback** |

- **Fallback** is `http://www.msftconnecttest.com/redirect`: Windows' own button opens it, and a portal redirects it to its page.
- Body reads are capped at 4 KB.
- **Retries:** none on a clear result. On timeout or connection error, retry at 5 s and 15 s while the level stays Constrained, then settle on Fallback. While **Signing in**, one probe at 10 s and 30 s after the click catches portals where Windows is slow to notice the login [A: check how fast KIET's NCSI flips back].

### 5.4 `PortalTracker` (pure, fully unit-tested)
- **Clock:** monotonic `TimeSpan`, injected.
- **Inputs:** `Network(snapshot, now)`, `ProbeResult(result, now)`, `SignInClicked(now)`, `Hide(now)`, `Resumed(now)`.
- **Outputs:** `State`, `PortalUrl`, `DisplayHost`, `NetworkName`, `ProbeDue(now)`, `NextTick(now)` (flash end, signing-in timeout or probe retry; **`null` when idle**, so the timer stops).
- Timings are constants: flash 3 s, signing-in timeout 2 min, probe retries 5 s / 15 s, post-click probes 10 s / 30 s.
- `Hide` stores the hidden `ProfileId` in memory only; a snapshot with another `ProfileId`, a level of `None`/`LocalAccess` (disconnect) or `Resumed` clears it.

### 5.5 `PortalUrlRules`
The `Location` header comes from whatever network you're on, so it's untrusted:
- Only absolute `http` or `https` URLs after resolving; anything else (`file:`, `javascript:`, custom protocols, UNC paths) → Fallback.
- At most 2,048 characters; no user-info part (`user:pass@host`).
- `DisplayHost` is `Uri.IdnHost` shown as Unicode **only when it's plain ASCII**; otherwise the punycode form, so a lookalike host can't hide behind Unicode.
- The URL is opened exactly as received (it often carries tokens the portal needs), but it's never logged or written to disk.

### 5.6 `CaptivePortalModule`
- `CaptivePortalServices`: `Clock`, `ReadNetwork`, `Probe`, `OpenUri` (shell execute, as R6), `UseSystemEvents`.
- **Presentation:** Hidden when disabled, idle, finding, or hidden by the user; Normal while sign-in is needed, signing in or flashing; Expanded while hovered. `NormalSize = Small`.
  - `ContentKey = $"{visibility}|{state}|{privacy}"`. The host name and network name update in place.
  - `HoldsPointerCriticalUi = true` while expanded (the buttons are what the pointer is heading for).
- **Lifecycle:** `Start` (if enabled) creates the probe client, subscribes to network and power events and reads once. `Stop` and disabling unsubscribe, cancel any probe in flight and dispose the client.
- **Probe threading:** the request runs async off the UI thread; its result is posted back and ignored if the network snapshot changed meanwhile (a sequence number).
- **Demo kinds:** `SignIn`, `SignInExpanded`, `SigningIn`, `Connected`, `Fallback`, `UnknownName`, `Privacy`.

### 5.7 Drawer (`IPodModuleAccess`)
- Subtitle `Wi-Fi sign-in`; title `Online`, `Sign-in needed`, `Limited connection` or `Not connected`.
- Detail: the network name (unless privacy mode), or `Shows up when a network asks you to sign in.`
- Actions: **Open sign-in page** (always available: opens the probe's last portal URL, or the Fallback when there is none) and **Settings**.
- The manual action covers networks where Windows doesn't detect the portal (NCSI disabled by policy, a portal that whitelists `msftconnecttest.com`).

### 5.8 Settings
- **Stored:** `AppConfigData.CaptivePortal` with `Enabled` (default false) and `AutoOpen` (default false) [W-04].
- **Page:** the enable toggle; **Open the sign-in page automatically** (opens once per detected portal per network, never again after **Hide**); a status line (`Online on KIET`, `KIET needs you to sign in`, `Not connected`); a note: `Pod doesn't store or fill in your portal password. Let your browser save it.`
- **Reset to defaults** keeps the settings, like the other modules.
- **Demo page:** the demo kinds from §5.6.

**Why no saved credentials** [W-06]: filling the portal form means storing a password in pod (DPAPI at best), knowing each portal's form, and submitting forms to a page whose address came from the network. A rogue hotspot named `KIET` could then collect the real password. The browser's password manager ties saved passwords to the portal's exact origin, which is the protection that matters here.

### 5.9 Security and privacy
- **Network traffic:** one HTTP GET to Microsoft's NCSI endpoint per detection (plus at most 4 retries), the same request Windows itself sends. Nothing about the user, no cookies.
- **Untrusted redirect:** rules in §5.5. The card shows the host before you click, so an unexpected host is visible.
- **No browser automation:** the module only shell-executes the URL.
- **Privacy mode:** network name becomes `Wi-Fi`/`Network`; host line hidden.
- **Nothing written:** no history of networks or portal URLs; the hidden-network id lives in memory only.
- Add a line to the README and the privacy page.

## 6. Resource budget (acceptance targets)

| Situation | What runs | Target |
|---|---|---|
| Module on, online | One WinRT event subscription; **no timer** | 0.0 % CPU; < 1 MB extra private memory (the `HttpClient` is idle) |
| Network change | One coalesced profile read | < 5 ms on the UI thread |
| Portal detected | 1 HTTP request (≤ 5 with retries and post-click probes) | < 20 ms of UI-thread work in total |
| Card visible | At most one timer deadline; no animation | idle between morphs |

## 7. Layout with other modules

- **Registry order:** first after Antigravity [W-08]: when you're stuck behind a portal, Calendar sync, Scrobbler and anything online are waiting on it, so it should be the leftmost module card.
- **Shell widths:** alone 156; beside Antigravity's Mini 40 + 3 + 150 + 6 = 199; beside Music (L) 150 + 3 + 200 + 6 = 359.
- **Window width:** the maximum host width grows by 153 automatically.

## 8. Edge cases

| Case | Behaviour |
|---|---|
| Portal session expires while you're working | Level goes back to Constrained → card reappears |
| Windows' level is stale (probe gets the real `Microsoft Connect Test`) | Stay hidden; re-read the level on the next event |
| The network blocks `msftconnecttest.com` but internet works | Windows usually reports Constrained too; the probe times out → Fallback card. Acceptable; **Hide** silences it for the session [A] |
| VPN connected | The internet profile may be the VPN adapter; behind a portal the VPN can't connect anyway, so the Wi-Fi profile is what Windows reports [A] |
| Two adapters (Ethernet online, Wi-Fi behind a portal) | Only the internet profile counts → hidden. Correct: you're online |
| Portal redirects to HTTPS with a certificate error | The browser shows its warning; out of the module's hands |
| Browser has HTTPS-only mode or secure DNS | Opening the portal's own URL (not a random site) avoids most of this; the Fallback is plain HTTP on purpose |
| Location header is relative, empty, or a bad scheme | Resolved, or Fallback (§5.5) |
| Network changes while the card is expanded | Sequence check drops stale probe results; card updates or hides |
| Sleep and resume on the same portal network | Re-read; hide state cleared, card shows again |
| Mobile hotspot from a phone (no portal) | Never Constrained → hidden |
| SSID unavailable (24H2 location gate) | `Wi-Fi` label (§5.2) |
| Module disabled while visible | Card hides, probe cancelled, client disposed |

## 9. Testing

- **URL rules:** schemes, relative resolution, length cap, user-info, IDN display host, ASCII host.
- **Probe** (fake `HttpMessageHandler`): 302 with absolute and relative Location; 307; 200 with the exact NCSI body; 200 with HTML; 511; 500; timeout; connection refused; a 1 MB body is cut at 4 KB; **redirects are never followed**.
- **Tracker** (fake clock): Online → Constrained → probe → Sign-in needed; click → Signing in → Online → Connected flash → Hidden after 3 s; signing-in timeout after 2 min; retry schedule; Hide holds across events on the same profile and clears on another profile, disconnect and resume; network change mid-probe drops the stale result; **`NextTick` is `null` when idle**.
- **Module:** presentation Hidden ↔ Normal ↔ Expanded; one click opens the browser with the exact portal URL; AutoOpen opens once per portal and not after Hide; privacy hides name and host; disable clears everything; drawer text and manual action.
- **UI** (`--ui-captiveportal`, previews `obj/captiveportal-*.png`): Normal 150 × 40; titles fit 102 and button labels fit 45 at 100/125/150 % DPI; expanded height 100–125; long network names and hosts ellipsise; shell width 199 beside Antigravity; standalone view previews in `obj/captiveportal-view-*.png`.
- **Manual (on KIET):** connect fresh → card appears within a few seconds of Windows' "Action needed"; one click opens the real portal page; log in → green Connected; wait for the portal timeout → card returns; sleep/resume; Hide; a non-portal network and a phone hotspot stay hidden; idle CPU 0.0 % with the module on.

## 10. Milestones (behind the module toggle, default off)

| M | Scope | Exit |
|---|---|---|
| W0 | `PortalUrlRules`, `PortalProbe`, `PortalTracker` | Unit tests green; a console run on KIET prints the real portal URL |
| W1 | `NetworkWatch`, `CaptivePortalModule`, settings model, registry entry, a plain card view | On KIET the card appears and one click opens the portal |
| W2 | `CaptivePortalCardView` to §4, Connected flash, drawer, Settings page, demo kinds, glyphs, README and privacy line | UI previews; full suite |
| W3 | Manual matrix in §9, §6 targets | Checked on KIET and one non-portal network |

**Rough effort:** about half a day for W0–W1 (a working one-click card) and a day for W2–W3.

## 11. Risks

| Risk | Mitigation |
|---|---|
| KIET's portal reports `LocalAccess` instead of `ConstrainedInternetAccess` | Check first in W0. If so, also probe on `LocalAccess` when the profile is WLAN (one request per network change) |
| Windows is slow to flip back to `InternetAccess` after login | Post-click probes (§5.3) detect it themselves |
| A rogue network redirects to a phishing page | Host shown before the click; never auto-fills; AutoOpen off by default |
| SSID gated by location on 24H2+ | Generic `Wi-Fi` label; no location prompt |
| Titles don't fit | Resolved by M (W-02); text-fit checks in the UI test |

## 12. Future (not v1)

- **RFC 8910 / 8908 Captive Portal API:** networks that advertise their portal URL over DHCP option 114 could skip the probe entirely [A: whether Windows exposes it to apps].
- **511 body parsing:** read the sign-in link from a `511` page instead of falling back.
- **Session timer:** learn how long the portal keeps you signed in and warn a minute before it expires.
- **Per-network memory:** "never show for this network", stored by a hash of the SSID.

## 13. Decision register

### Open (recommendations used until answered)

| ID | Decision | Recommendation |
|---|---|---|
| W-01 | Name | **Wi-Fi sign-in** in the UI; `CaptivePortal` in code |
| W-02 | Width | **Decided 21 October 2026: M = 150** |
| W-03 | Card colour | Amber `#FFD66B`; green `#2DC66B` flash on Connected |
| W-04 | Auto-open | Off by default; a Settings toggle opens once per detected portal |
| W-05 | Toasts | None; Windows already shows one |
| W-06 | Saving portal credentials | Never; the browser's password manager handles it |
| W-07 | Hide | Until the network changes, disconnects or the PC resumes |
| W-08 | Registry order | Right after Antigravity |
| W-09 | `Signing in…` title | Resolved by M: the full `Signing in…` fits at 12 |
| W-10 | Wired portals | Included, labelled `Network` |
