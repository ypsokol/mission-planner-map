# Mission Map plugin — knowledge file

Read this first when changing the plugin. Owner rules (skill `mission-planner-plugin`) always apply:
read-only, no subscriptions/hooks/P-Invoke on Mission Planner, guards on every entry point, no per-frame
allocations, design first and build only after "Build", English chat / Russian guide.

## Purpose (1.1)
Pilot screen: a separate window (often full screen on a second monitor, or over the camera video) so the pilot
navigates to the waypoints without the Mission Planner map. Opened from the Flight Data map right-click menu.

## Architecture
* `src/MissionMap.Core` — pure logic, also compiled into the plugin DLL (one DLL in `plugins/`).
  * `Geo` (bearing, haversine, local flat frame), `Mission` (nav items with position, sorted, signature),
    `TelemetryFilter` (sanitise, `LinkTracker` on own monotonic clock from changes of `lastvalidpacket`,
    `AngleSmoother` tau 0.12 s for display heading, course-line `Hysteresis` show ≥1.5 m/s hide <0.8 m/s for 2 s,
    resets on disarm / link loss / gap >2 s / time back, keeps last good values when link not live),
    `SceneBuilder` → `Scene` (all screen primitives; Liang–Barsky clipping; hints; hash),
    `ViewSettings` (parse never throws; one `Keys` table drives Serialize and Parse: a new setting = a field + one entry),
    `TextCache` (lazy, bounded preformatted strings → no allocations).
    Shared helpers: `Buffers` (grow-only arrays), `Fnv64` (hash), `Layout` (pixel constants that `SceneBuilder` and `Renderer` must agree on).
    `Scene` holds typed items (`Leg`, `Dot`, `Hint` structs in arrays) with `*Count` fields.
* `src/MissionMap.Plugin`
  * `MissionMapPlugin` — Init/Loaded/Loop/Exit, one entry in `Host.FDMenuMap` (map right-click). Owner chose: no
    top-menu backup. If the map menu is missing the window still reopens from settings (`visible=1`).
  * `MpReader` — resolves `MissionPlanner.MainV2.comPort → MAV → cs/wps/lastvalidpacket` by reflection once,
    compiles getters with expression trees (reads only). Allowlist `MpReader.Allowed`; any other name throws.
    Also reads `cs.mode` (string) and `cs.HomeLocation` (object) → `Lat`/`Lng` (null-safe).
    groundspeed is divided by `CurrentState.multiplierspeed` (display units). mission_item_int x/y ÷1e7,
    mission_item float degrees. Retry every 5 s while unresolved.
  * `MapWindow` — borderless, WS_EX_TOOLWINDOW|WS_EX_NOACTIVATE, MA_NOACTIVATE, WM_NCHITTEST move/resize
    (`WindowHit`), swallows NC double-click/system menu, 100 ms timer, mission read 1 Hz, render to
    `Format32bppPArgb` back buffer only when `Scene.Hash` changes, OnPaint blits the clip rect (`SourceCopy`, nearest neighbour). Settings saved 2 s
    after a change and on hide/exit. 50 consecutive tick faults → timer slows to 2 s.
    The data path (read → filter → build → draw into the back buffer) is `FramePipeline`; `MapWindow` keeps the window and thin pass-throughs for tests.
    Split in partials: `MapWindow.cs` (lifecycle, timer), `.Input.cs` (WndProc, mouse, zoom), `.Menu.cs` (≡ menu), `.Screens.cs` (monitors, full screen, DPI).
    `SceneBuilder.Build` is a short list of steps (`ResetScene`, `ResolveNav`, `ChooseSpan`, `SetViewport`, `BuildMap`, `BuildVehicle`, `BuildReadouts`, `BuildDecorations`).
  * `Renderer` + `RenderKit` + `Theme` — GDI+. `RenderKit` owns every pen/brush/font and the text-width cache for one (theme, scale); `Renderer` rebuilds it on change. `Renderer` is partial: `.cs` (draw order, text helpers), `.Ring.cs`, `.Map.cs`, `.Hud.cs`. Pens/brushes/fonts per scale+theme, text widths cached, AntiAliasGridFit (no
    ClearType). Shipped theme: `Theme.DaylightDarkNav()` (E2); overlay = `Theme.OverlayOf(E2)` with key colour
    `Theme.OverlayKey` (1,0,1), casings and text halos. Other designs (Classic, HUD, Avionics, Night, Clean,
    Blueprint, Bold, Minimal, High) live only in `tools/DesignPreview/PreviewThemes.cs` and are not compiled into the plugin.
    The plugin keeps `Daylight` → `DaylightDark` → `DaylightDarkNav` (the shipped E2) and the two overlay derivations.
    Ring band + range circles cached in an opaque PArgb bitmap (`EnsureStatic`); range circles have no labels (1.3.4).
  * Pilot readouts are computed in `SceneBuilder`: info line, arrival
    (`ViewSettings.ArrivalM`, default 30 m, pulse 1.5 Hz from `FrameInput.NowSec`), home hint (`Scene.HHome`,
    waypoint hints first so the target wins overlaps), ETA via `Countdown` (tau 1.5 s, > 25 % and > 5 s jumps).
  * Window: full screen (menu or double-click; windowed bounds kept in settings while full screen; monitor by
    device name), next monitor, buttons hidden in full screen 3 s after the last mouse activity (WM_NCHITTEST or
    mouse move), first click only reveals them, UI scale = DPI × clamp(minSide/700, 1, 2.2) in 0.1 steps.
* Colours: cyan = active leg/target, white = future, grey = done/stale, magenta = course; yellow = nose dots
  (owner's choice, 1.3.3) and link status; red only for link status.
* 1.3.3 (owner): no label on the active leg (info line has bearing/distance); nose line = `Renderer.DrawNose` yellow
  dashes (14k on / 9k off, 3.4 px on a 6.6 px dark casing, `Theme.Nose`), drawn after the prediction. Both lines end
  at `SceneBuilder.EdgeDist` (ring R − 30k, Focus window edge − 4k). Prediction = line to CourseX/Y + ticks in
  PredX/PredY every `PredStepSec` (10/30/60 s, ≥ 26k px apart); time does not limit the length.
* 1.3.4 (owner): no distance text inside (leg labels, range labels, hint distances, turn cue and mode chip: code deleted in the post-1.3.4 cleanup). `Theme.LinesUnder` (E2 on): `DrawLines` after legs, before dots. Rim arrows: `DrawRimMarks`,
  RimHalf 11k / RimHeight 17k, 2.5k dark outline, stacking levels by angular clash (heading, course, target).
  Other designs kept as switches for previews: `NoseMode` 1 short / 2 rim only, `GhostTail`.
* Satellite map work exists separately as 1.4.0 (built on 1.3.2); this 1.3.x line has no map.

## Designs (1.6.0)
* `ViewSettings.Design` (`MapDesign`: Original, Blob, BlobPro, Toy, Zero; file key `design`, unknown → Original). `ViewSettings.View` = `Mode` for Original, else Ring:
  `SceneBuilder` reads `View`, never `Mode`. The new designs only draw the ring `Scene`; no flight maths of their own.
* `src/MissionMap.Plugin/Designs/`: `DesignView` (base: kit per scale, live + grey `Set`, static bitmap, rim numbers with collision boxes, trajectory, texts, link pill),
  `BlobDesign` (two palettes), `ToyDesign`, `ZeroDesign`. New design = enum value + settings name + `DesignView.Create` + menu line + class; the tests loop over `D.New`.
* `FramePipeline.SetLook(theme, design)` owns and disposes the design. A throwing design → that frame by `Renderer` (complete picture), 3 in a row → Original until the next `SetLook`.
* Owner's choices: old views stay as "Original" and stay the default after the update; Blob Pro = graphite + ice blue drops, violet trajectory; pink Blob kept.
* Limits inside `DesignView`: rim marks never move inward past `MinIn` (0.42 R, else they would point the other way); target number on the rim from R ≥ 130k, nose number from R ≥ 100k;
  flown waypoints at the edge are cut, future ones become rim marks (`AtRim`), drawn after the clip is reset.
* Tests: `DesignTests.cs` (pictures, switcher, fallback, long use), `DesignSettingsTests`; previews `tools/DesignPreview <dir> blob|blobpro|toy|zero`, speed `<dir> design-perf`.

## Tilted disc (1.5.0)
* `ViewMode.Disc` next to Ring/Focus. `new ViewSettings()` is still Ring (tests), `Parse` starts from Disc; `SettingsStore.Load` uses `Parse(null)` when the file is missing/bad, so new installs open Disc.
* Ellipse = circle squashed by `_ky = ry/rx` (0.35..0.75); everything goes through `SceneBuilder.ToScreen`. Drone at `Cy - dv*ry`, dv −0.12 forward / +0.30 backwards (screen course vs up > 120°, speed ≥ 2 m/s, back below 90°), tau 0.6 s.
* Corridor ±`CorridorM` (8) around the leg previous→target (home for target 0; in RTL/no home the vehicle position when the target changes). Off at |xte| > half, back at 0.85×half. Bars every max(18 m, 14 px), ≤ 64, only along the stretch from 40 m behind the drone to one span ahead (fixed spacing on long legs). Idle target pulse only while armed. `_flow` runs only with Motion + Live + gs ≥ 0.8.
* Look = `Theme.DiscOf(base)` swapped in `Renderer.Draw`; code in `Renderer.Disc.cs` (corridor, dots, tape, rim letters, pills). Tape numbers only; N/E/S/W on the rim (owner).
* Settings keys: `mode=disc`, `corridor`, `motion`. Menu: "Tilted disc", "Motion". Tests: `DiscTests`, `DiscUiTests`; previews: `tools/DesignPreview ... disc`.
* Overlay: no AA, opaque colours (colour-key rule still holds).

## Frame cost (1.5.0, measured on Windows GDI+)
* Bitmaps must be `Format32bppPArgb`: copying an Rgb image costs about 4x more (1080p: 3-5 ms vs 0.7 ms), so an Rgb cache or buffer made things slower, not faster. Disc caches background + ground + range ellipses (`EnsureDiscStatic`, PArgb, key includes the drone position); the heading tape strip cache saved only about 0.3 ms and was skipped.
* Every pixel must stay alpha 255 (PArgb shows others darker, next to the overlay key). Test `PixelsStayOpaque`; repaint counts per state in `RepaintsFollowTheState` (disarmed / hover without motion: 0, cruising: 10 Hz).
* Measure with `tools/DesignPreview ... perf` (variants interleaved per frame; runs on this machine drift by about 50 %, only ratios inside one run count) and `MissionMap.E2E.exe bench stub dll secs WxH mode` (window 420x420 by default, use a real size).
* Checked on Windows 11 in 1.6.0 (screen pixels against the back buffer, every look × both overlay modes): no fringe, clicks on see-through areas reach the window below.

## Auto zoom (1.3 follow-zoom)
* `Core/AutoZoom.cs`, owned by `SceneBuilder.Auto`. Radius = d × max(1.4, userR/500) for d < 500 m, d = min(to target,
  from previous nav point); floors 15 m, 5 m when final (last nav point or RTL home), speed × 3 s; tau 0.1 s, rate 3.0/s.
* Enabled only when setting on, armed, link Live and a target exists (mission target or RTL home).
* `Nudge()` holds ×1.5 steps (floor 10 m span) until the target key changes; saved zoom untouched.

## Colour-key rule (1.3.2, from a Windows photo)
* Windows makes only the exact key colour (1,0,1) see-through; anti-aliased pixels mixed with it stay as a dark rim.
  So in overlay themes `Renderer.SetQuality` turns anti-aliasing OFF (shapes and text), all alphas are opaque
  (target halo, arrival pulse), free text uses `PlateTxt` (dark plate). Band 26 px (38 px only in 1.3.2, owner asked for it
  back); overlay compass numbers at R − 19k instead of R − 22k so they sit fully on the band. Test `EdgeColours` guards it (≤ 24 exact colours next to the key).
* Owner removed the mode chip and the +/- buttons; their code is gone (only the ≡ menu button remains: `Hit.Menu`).

## Backgrounds (1.3.1)
* `ViewSettings.Background` Solid / Transparent / RingOnly (`Overlay` is a compatibility property). Window picks
  `_theme` (E2), `Theme.OverlayOf(E2)` (key bg, ring band kept as the circle border) or `Theme.RingOnlyOf(E2)`
  (key bg + `RingFill` = E2 bg: ring area filled in the static cache; Focus clears to RingFill). TransparencyKey for both.
* Owner: no image/guide regeneration for this change.

## Modes and link (1.3)
* `SceneBuilder` reads `VehicleSample.Mode`: RTL/SmartRTL/SMART_RTL → `ReturningHome` (needs a home: vehicle
  HomeLocation else mission seq 0): target = m.Count internally (all legs Done), active leg + label vehicle→home,
  `DotKind.HomeTarget`, home hint is the target. LAND → `Landing`, no target.
* Link: renderer `DrawLink` pill only (no timer). `TelemetryFilter` sets `LinkBack` for 2 s after Stale/Lost → Live.
* Owner chose (Dec 2026): straight bold prediction (no curve), no flown trail, no XTE, no steering bar/chevron/corridor,
  no overlay variants O1–O3, no turn cue under the drone, heading without box, satellite map not now.

## Mission Planner facts (verified against source, Dec 2026)
* `MainV2.comPort` static property; `MAVLinkInterface.MAV` property → `MAVState`; `MAVState.cs` field;
  `MAVState.wps` = `ConcurrentDictionary<int, mavlink_mission_item_int_t>`; `MAVState.lastvalidpacket`
  property, set to `DateTime.UtcNow` per packet. `CurrentState.groundspeed` getter = value × `multiplierspeed`.
  `wpno` float, `yaw` 0..360, `lat/lng` double. `MainV2.MainMenu` public MenuStrip field.
* Plugin loader: `Assembly.LoadFile` on each top-level `plugins/*.dll`; skips names containing "system."/"microsoft.".

## Ideas not done yet (ask the pilot first)
* Overlay is shipped (switchable). Still unverified on Windows: TopMost over real video players.
* Altitude in the info line (needs `alt` + `multiplieralt` on the allowlist), guided "fly to here" target.
* RTL leg back to home, DO_JUMP loops, altitude per waypoint.

## Release
Bump `Directory.Build.props` Version, copy the previous release DLL to `tools/bench-baseline/`, run `./build-offline.sh`,
update README/TESTING/this file, render `docs/guide-ru.html` → PNG at 1600 px, `tools/package.sh`.
