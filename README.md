# Mission Map — Mission Planner plugin

Version 1.6.0 — pilot screen: five switchable designs, tilted disc view, ±8 m corridor, heading tape, follow-zoom, RTL to home, link pill, bold predicted path, three backgrounds. A separate borderless window that shows the mission around the drone:
waypoints (numbered dots), mission legs with direction arrows, bearing + length of every leg,
the drone heading, the real track (20 s prediction) and edge hints for waypoints outside the view.

Strictly read-only: reads `MainV2.comPort.MAV.cs`, `MAV.wps` and `MAV.lastvalidpacket` through compiled
getters for an allowlist of members. Never writes, sends, subscribes, hooks or P/Invokes.

## 1.6.0 — Design switcher
* Menu ≡ → DESIGN, first section: **Original** (disc, ring, focus), **Blob** (pink), **Blob Pro** (graphite and ice blue), **Toy**, **Zero**.
  Changes at once, remembered (`design=original|blob|blobpro|toy|zero`). After the update the window opens with the look used before.
* Every design shows the same data: way to the target, azimuth and distance, nose, straight trajectory with time marks, waypoints and home, link state.
* The new designs are round, so VIEW and Motion are grey while one of them is active; the last view comes back with Original.
  Zoom, auto zoom, orientation, edge hints, info line, backgrounds, full screen and monitors work in all designs.
* Over video: "Transparent" shows only the shapes (Blob and Toy keep the rim), "Transparent outside the ring" keeps the round map filled.
* If a design fails to draw, that frame is drawn by the Original ring; after 3 failures in a row the window stays on the Original look until a design is picked again or Mission Planner restarts.
* In a very small window (under about 270 px) the nose number is hidden so it cannot cover the target; the nose mark stays.

## 1.5.0 — Tilted disc
* New view "Tilted disc" (menu ≡), the default for new installs and for settings files without a `mode` key. Ring and Focus stay.
  An existing `mode=ring` file stays Ring: pick "Tilted disc" once in the menu.
* Flat ground ellipse, drone below the middle (moves up when flying backwards), two dotted range ellipses, N/E/S/W on the rim.
* Heading tape at the top (numbers 36, 3, 6 … 33), white pointer, magenta course and blue target marks; behind the tape they sit at its edge with the bearing.
* Corridor ±8 m around the active leg (`corridor=` 2..50 in settings): blue = on track, amber + "OFF TRACK n m" pill when outside (back at 85 % of the width).
* Yellow waypoints with numbers, blue double ring on the target, thin grey legs, magenta straight prediction with an arrow, yellow nose dashes.
* Motion (menu, `motion=`): corridor bars flow toward the target at a speed that follows ground speed, target ring pulses. Off = static.

## 1.3.4
* No distances inside the map: no labels on legs, no range-circle labels, no distance under the edge pointers.
  Scale stays in the footer (Ø …), bearing/distance to the target in the info line.
* Layering (design A): legs → predicted path and nose line → waypoints → drone. Lines never cover a waypoint;
  the nose line stays visible on top of a leg. Nose dashes thinner (2.4 px).
* Rim arrows (heading white, course magenta, target cyan) bigger with a dark outline; when they meet at the same
  bearing they stack inward (heading outermost, then course, then target), each fully visible.

## 1.3.3
* Ring band back to 26 px; in the transparent modes the compass numbers sit a little further out, fully on the band
  (no dark rim, same edge test as 1.3.2).
* No bearing / distance label on the active leg inside the ring or Focus view: that is in the info line only.
  Other legs keep their labels; edge hints keep their distances.
* Nose (heading) line: yellow dashes on a dark outline, drawn above the predicted path so it stays visible when
  heading and course overlap.
* Nose line and predicted path both run to the edge of the map (inside the ring band; window edge in Focus).
  Time ticks on the path every 10 s (30 s / 60 s when slow), arrow tip at the edge.

## 1.3.2
* Transparent modes: no dark rim on Windows. Everything touching the see-through area is drawn without
  anti-aliasing (only exact colours), text stands on small dark plates, the ring band was widened to 38 px (back to
  26 px in 1.3.3), and the dark outline around the ring edge is gone.
* Removed: the flight-mode chip in the top-left corner and the + / − buttons (zoom: mouse wheel or ≡ menu).
  RTL is still shown by the info line "HOME", the blue line and the H target.

## 1.3.1
* ≡ / right-click menu → BACKGROUND: **Solid**, **Transparent (over video)**, **Transparent outside the ring**
  (solid map inside the ring, video around it; in Focus the whole view is the map).
* Transparent mode keeps the dark ring band (circle border). Settings key `background=solid|transparent|ring`
  (old `overlay=1` still read).

## 1.3.0
* **Follow-zoom** from 500 m: radius = distance × max(1.4, user radius / 500) (target stays at the same part of
  the ring), floors 15 m, **5 m at the last waypoint and at home in RTL**, never closer than 3 s of flight;
  tau 0.1 s, at most ×20/s; mirrored after the waypoint.
* **RTL / SmartRTL**: chip "RTL › HOME", info line "HOME …", blue line, rim mark, auto zoom and H target all
  point home (the vehicle's HomeLocation, else mission home); mission legs grey. **LAND**: chip, no target.
  Other non-AUTO modes: chip only.
* **Predicted path**: bold magenta straight line with dark outline, ticks at 10 s / 20 s, arrow tip.
* **Link**: small pill under the info line, no timer: LINK WEAK (yellow), NO LINK (red), LINK BACK (green, 2 s).
  The big LINK LOST banner is gone.
* Turn cue under the drone removed; heading is plain text (no box). Active-leg label kept off the predicted path.
* New read-only members: `cs.mode`, `cs.HomeLocation.Lat/Lng`.

## 1.2.0 — auto zoom near waypoints (replaced by follow-zoom in 1.3)
* From 100 m the view zooms in along a log curve (your radius at 100 m → 15 m radius at 10 m and closer) and
  zooms back out the same way over the first 100 m after the waypoint (distance from the waypoint just passed).
* Smoothed (tau 0.25 s, at most ×6 per second); "Ø 45 m AUTO" label; menu "Auto zoom near waypoint" (on).
* Wheel / + / − during auto zoom holds and steps that view until the next waypoint; the saved zoom is untouched.
* Off when disarmed, link not live, or setting off; resets on a new mission.

## 1.1.0 — pilot screen
* Opened from the **Flight Data map right-click menu**: "Mission Map — show / hide" (the only Mission Planner hook;
  the top-menu button of 1.0 is gone). The window reopens by itself if it was open at exit.
* Design **E2 "Daylight Dark Nav"**: charcoal, ring band, range rings, clear hierarchy active > next > later > done.
* **Info line** (switchable): WP, bearing, distance, ETA (countdown, no lag). **Turn cue** "◀ 14°" / "8° ▶" / blue "0°".
* **Arrival**: target pulses inside 30 m. **Home** "H" hint with distance when off screen.
* **Overlay on video** (switchable): colour-key transparent background, casings and text halos.
* **Full screen** (menu or double-click) and **Move to next monitor**; monitor remembered; buttons hidden in full
  screen until the mouse moves; UI scale grows with big windows.
* LINK LOST shown big in the centre.

## Views
* **Compass ring** (default): drone in the centre, compass rim with heading / target / course marks.
* **Focus**: only the active and next leg, drone low in the window, scale bar.
* **Track-up** or **North-up** in both views.
* Zoom: mouse wheel, `+`/`−` buttons, menu (spans 60 m … 25 km, default 600 m).
* Edge hints for the next 1/2/3/all waypoints (number + distance, pointer outward).
* `≡` menu button (right-click also works, but is not required), lock position, always on top.
* Move: drag any empty area. Resize: drag an edge or corner. Window never takes focus.
* Status: `LINK STALE` (>1.5 s), `LINK LOST` (>5 s, last values greyed), `NO GPS`, `NO MISSION`, `NO DATA`.

## Install
1. Close Mission Planner. Right-click the zip → Properties → **Unblock** → OK.
2. Copy `plugin/MissionMap.dll` into `Mission Planner/plugins/`.
3. Start Mission Planner, Flight Data tab, right-click the map → **Mission Map — show / hide**.

`plugin-side-by-side/MissionMap2.dll` is a test edition (map menu "Mission Map 2 — show / hide", own settings and log)
that can be loaded next to the released one. Do not install it for normal flying.

Settings: `%LOCALAPPDATA%\MissionMapPlugin\settings.ini`. Log: `...\mission-map.log` (capped, rotated).

## Build (offline, Linux)
`./build-offline.sh` (all gates) or `./build-offline.sh --quick`. Needs Mono (4.7.2-api reference
assemblies), .NET SDK 8, Xvfb, libgdiplus. On Windows: `dotnet build src/MissionMap.Plugin -c Release
-p:MissionPlannerDir="C:\Program Files (x86)\Mission Planner"`.

The video player must be windowed or borderless full screen (exclusive full screen covers every window).

Layout: `src/MissionMap.Core` (logic, no WinForms), `src/MissionMap.Plugin` (reader, window, renderer;
Core is compiled into the one plugin DLL), `refstubs/` (compile-time Mission Planner stubs),
`tests/`, `tools/` (NUnit shim, audit, E2E stubs + harness/benchmark), `docs/` (Russian guide), `tools/DesignPreview` (renders themes/pilot scenes and the 36 states of each design with the real renderer),
`tools/bench-baseline` (previous release DLL for the benchmark).
