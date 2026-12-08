# Neon White AI — Architecture Map

> Structural map of where code lives and how data flows. Read on demand before planning or multi-file changes. Keep entries to 1 sentence per file.

## Entrypoints
- `README.md` — user guide: install, hotkeys, `.nwtas` format, re-recording, recording, import, settings.
- `src/NeonTASPlus.slnx` — the NeonTASPlus TAS mod: plain C# core, its tests, and the MelonLoader mod adapter.
- `src/NeonTASPlus.Mod/NeonTASPlusMod.cs` — MelonLoader entry point loaded by the game (MelonLoader 0.6.1, Unity 2020.3 Mono).

## Modules / Layers
| Path | Responsibility (1 sentence) | When to Open It |
| :--- | :--- | :--- |
| `scripts/verify.bat` | Builds and tests every `.sln`/`.slnx` in `src\`; skips cleanly when none exist. | Changing what the verify gate checks. |
| `src/Directory.Build.props` | Imports the gitignored per-machine `NeonTASPlus.local.props` into every project. | Build path problems. |
| `src/NeonTASPlus.local.props.example` | Template for `NeonTASPlus.local.props` (`NeonWhiteDir`, `NeonTASPlusDeploy`). | Setting up a new machine. |
| `src/NeonTASPlus.Core/Playback/InputFrame.cs` | One resolved frame of TAS input (buttons, optional analog move or world `dir=` heading, sticky absolute look); keyboard-diagonal snapping and heading-to-local-axes math. | Adding a new input/button, movement math. |
| `src/NeonTASPlus.Core/Playback/Timeline.cs` | Script expanded to per-frame inputs; press/release edges; `***` and `pause` frames; first-difference diff for rerecord sync. | Playback indexing, sync target logic. |
| `src/NeonTASPlus.Core/Playback/TasController.cs` | Engine-free state machine: play, fast-forward, pause (including `pause` markers), frame advance, sync, live, recording, rerecord count. | Any change to TAS flow/hotkey behavior. |
| `src/NeonTASPlus.Core/Playback/InputFeed.cs` | Per-rendered-frame input the game should see: held buttons, press/release edges delivered once per script frame, frozen state, the quantized capture used while recording, and the aim yaw `dir=` is measured against. | Input timing / double-press bugs. |
| `src/NeonTASPlus.Core/Playback/SpeedMath.cs` | Speed preset → real frame-rate cap; timestep → seconds per frame. | Slowdown/fast-forward pacing. |
| `src/NeonTASPlus.Core/Playback/HoldRepeat.cs` | Real-time key auto-repeat (fire on press, then every interval after a hold delay) for hold-to-frame-advance. | Hold-F2 behavior. |
| `src/NeonTASPlus.Core/Script/TasScript.cs` | Parsed script model: header, input lines, breakpoints, pause markers, parse errors. | Extending the file format. |
| `src/NeonTASPlus.Core/Script/NwtasParser.cs` | Parses `.nwtas` text (`frame>` / `+n>` lines, `end`, `resolution`, `fov`, legacy counts) into a script, never throwing on bad input (errors carry line numbers). | File format syntax. |
| `src/NeonTASPlus.Core/Script/ScriptWriter.cs` | Writes frames back to compact `.nwtas` text; in-place header edits and frame truncation. | Recording output, rerecord header updates. |
| `src/NeonTASPlus.Core/Script/ScriptConverter.cs` | One-time upgrade of count-style script text (`30 W`) to frame-numbered text (`195> W`), keeping comments and markers. | Format migration bugs. |
| `src/NeonTASPlus.Core/Script/NeonTasImporter.cs` | Converts old PandorasFox/Neon-TAS `.TAS` files into frames. | Import bugs. |
| `src/NeonTASPlus.Core/Determinism/SeedHash.cs` | Stable hash of (script seed, spawn position) → [0,1), used for per-balloon bob phase. | Per-object random phases. |
| `src/NeonTASPlus.Core/IO/SaveDebouncer.cs` | Collapses a burst of file-change notices into one reload after a quiet period. | Hot-reload timing. |
| `src/NeonTASPlus.Core/IO/IFileStore.cs` | File access interface (atomic write) so core logic stays disk-free and testable. | File I/O changes. |
| `src/NeonTASPlus.Core/Migration/LegacyPrefs.cs` | Reads the old `[NwTas]` section out of cfg text and maps old `NwTas/...` script paths to `NeonTASPlus/...` (first-run upgrade from the old name). | Upgrade-from-NwTas bugs. |
| `src/NeonTASPlus.Core.Tests/` | xUnit tests for parser, timeline, writer, importer, controller, frame-numbered format and converter (`FrameNumberedTests.cs`), header lines (`HeaderLineTests.cs`), `dir=`/`pause` (`HeadingAndPauseTests.cs`), recording capture (`CaptureFeedTests.cs`) and the legacy-name upgrade helpers (`LegacyPrefsTests.cs`). | After any core change. |
| `src/NeonTASPlus.Mod/NeonTASPlus.Mod.csproj` | net472 mod project; references game/MelonLoader/NeonLite DLLs from `NeonWhiteDir` and deploys to `Mods\` + `UserLibs\`. | Build/deploy wiring. |
| `src/NeonTASPlus.Mod/NeonTASPlusMod.cs` | Registers with NeonLite anticheat (fail-closed) then applies patches; detects level start (`RM.acceptInput` rising edge); drives the controller in `OnLateUpdate`; F5 load + restart (also from the Esc pause menu / staging screen, per prefs). | Mod lifecycle, hotkeys, level start/restart. |
| `src/NeonTASPlus.Mod/ScriptSession.cs` | Locates (MelonPreferences `scriptPath`, default `UserData\NeonTASPlus\main.nwtas`), creates, reads and parses the script; keeps parse errors for the HUD. | Script file location/loading. |
| `src/NeonTASPlus.Mod/RecordingCapture.cs` | Samples real input once per frame while recording (held-or-pressed buttons, analog/WASD move) and attaches the smoothed aim the game used; the same sample is fed to the game. | Recording fidelity. |
| `src/NeonTASPlus.Mod/TasImportFolder.cs` | At startup converts `UserData\NeonTASPlus\import\*.TAS` (Neon-TAS) to `.nwtas` beside the script; never overwrites. | Importing old runs. |
| `src/NeonTASPlus.Mod/ScriptWatcher.cs` | Polls the script's last-write time on the main thread; ignores our own rerecord write-backs. | Hot reload not firing / firing twice. |
| `src/NeonTASPlus.Mod/Patches/DeterminismPatches.cs` | While the TAS is active: sine bobbing uses time since level start, balloon phase comes from `SeedHash`, hit-stop counts locked frames (transpiler). | Desyncs. |
| `src/NeonTASPlus.Mod/LookHandoff.cs` | When the script hands control back, keeps its last yaw/pitch or restores the level-start aim (`keepScriptLookOnEnd` pref). | Camera aim at end of playback. |
| `src/NeonTASPlus.Mod/FileStore.cs` | Disk `IFileStore`: shared-read for open editors, temp-file + replace for atomic writes. | File I/O bugs. |
| `src/NeonTASPlus.Mod/Patches/TasInput.cs` | Static bridge from the mod to Harmony patches (holds the `InputFeed`, the lazy recording sample, the paused-aim flag). | Patch state plumbing. |
| `src/NeonTASPlus.Mod/Patches/AspectPatches.cs` | Pins the camera aspect, FOV and `Screen` size seen by lock-on and card-fire aim math to the script's `resolution` and `fov` headers, so replays match across monitors and FOV settings. | Aim desyncs between resolutions. |
| `src/NeonTASPlus.Mod/Patches/InputPatches.cs` | Harmony prefixes on `GameInput` Get* methods that answer gameplay actions from the script. | Input mapping (keys ↔ GameActions). |
| `src/NeonTASPlus.Mod/Patches/FreezePatches.cs` | Skips input-reading gameplay `Update`s while TAS-paused (except `MouseLook` while paused-recording); snaps scripted yaw/pitch before `MouseLook.Update` on the first frame of a look line; keeps the card HUD (`UISway`) from swaying when the paused aim turns the player. | Pause correctness, look injection. |
| `src/NeonTASPlus.Mod/TimeControl.cs` | Locks the timestep (`captureDeltaTime`/`fixedDeltaTime`), caps real FPS for slowdown, freezes with `timeScale` for pause. | Timing/determinism issues. |
| `src/NeonTASPlus.Mod/KeyBindings.cs` | Hotkeys F1-F7 plus the frame-advance hold delay, in the `NeonTASPlus/Keybinds` preferences category, read via the new Input System. | Changing/adding hotkeys. |
| `src/NeonTASPlus.Mod/Prefs.cs` | The two MelonPreferences category ids (`NeonTASPlus`, `NeonTASPlus/Keybinds`) defined once; every pref class gets its category here. | Adding a pref or tab. |
| `src/NeonTASPlus.Mod/PrefsTheme.cs` | Recolors the NeonTASPlus tabs and labels in MelonPreferencesManager via Harmony postfixes; soft dependency, logged and skipped if the manager is missing or changed. | Prefs window colors. |
| `src/NeonTASPlus.Mod/LegacyMigration.cs` | First run under the new name: moves `UserData/NwTas` to `UserData/NeonTASPlus` and copies the old preference values into the new entries. | Upgrade-from-NwTas bugs. |
| `src/NeonTASPlus.Mod/Hud.cs` | IMGUI watermark + status/movement panel (+ plain-text PAUSED fallback). | HUD content/layout. |
| `src/NeonTASPlus.Mod/PausedBanner.cs` | Big "PAUSED" while TAS-paused, drawn with TextMeshPro in the style copied from the game's pause-menu title (Rifton font fallback). | PAUSED banner look. |

## Conventions
- Plain C# logic and its tests live under `src\` with their own solution file so `dotnet test` can run without the Unity editor.
- Game DLLs are never committed; the mod compiles against the local install via `NeonWhiteDir`.
- Unity projects keep their own generated root `.csproj`/`.sln` files (gitignored, never hand-edited).

## Data Flow Summary
1. `.nwtas` text → `NwtasParser` → `TasScript` → `Timeline` (one `InputFrame` per simulated frame) → `TasController.LoadScript`.
2. Each rendered frame: `NeonTASPlusMod.OnLateUpdate` closes the simulated frame (`End`), handles hotkeys, asks `Begin()` for the next `FrameStep`, and `TimeControl` applies it to Unity time.
3. `InputFeed.Prepare` turns that step into what `InputPatches` return from `GameInput`, and `FreezePatches` skip input readers while paused; F5 reloads the file, restarts the level, and playback starts on the next `RM.acceptInput` rising edge. F6 recordings: `RecordingCapture` (sampled once per frame and fed to the game via `InputFeed.Capture`) → `TasController` → `ScriptTextEditor.SpliceRecording` (cut at the start frame, `.bak` of what it replaces) → file → `AdoptRecordedScript` (no sync).
4. Saving the file → `ScriptWatcher` → reload → `TasController.LoadScript` diffs it; a change counts a rerecord (written back to the header), seeds `UnityEngine.Random`, restarts the level, fast-forwards to the last `***` or the first changed frame, and pauses.
