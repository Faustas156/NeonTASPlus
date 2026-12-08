# Neon White AI — Architecture Map

> Structural map of where code lives and how data flows. Read on demand before planning or multi-file changes. Keep entries to 1 sentence per file.

## Entrypoints
- `README.md` — user guide: install, hotkeys, `.nwtas` format, re-recording, recording, import, settings.
- `src/NwTas.slnx` — the NwTas TAS mod: plain C# core, its tests, and the MelonLoader mod adapter.
- `src/NwTas.Mod/NwTasMod.cs` — MelonLoader entry point loaded by the game (MelonLoader 0.6.1, Unity 2020.3 Mono).

## Modules / Layers
| Path | Responsibility (1 sentence) | When to Open It |
| :--- | :--- | :--- |
| `scripts/verify.bat` | Builds and tests every `.sln`/`.slnx` in `src\`; skips cleanly when none exist. | Changing what the verify gate checks. |
| `src/Directory.Build.props` | Imports the gitignored per-machine `NwTas.local.props` into every project. | Build path problems. |
| `src/NwTas.local.props.example` | Template for `NwTas.local.props` (`NeonWhiteDir`, `NwTasDeploy`). | Setting up a new machine. |
| `src/NwTas.Core/Playback/InputFrame.cs` | One resolved frame of TAS input (buttons, optional analog move or world `dir=` heading, sticky absolute look); keyboard-diagonal snapping and heading-to-local-axes math. | Adding a new input/button, movement math. |
| `src/NwTas.Core/Playback/Timeline.cs` | Script expanded to per-frame inputs; press/release edges; `***` and `pause` frames; first-difference diff for rerecord sync. | Playback indexing, sync target logic. |
| `src/NwTas.Core/Playback/TasController.cs` | Engine-free state machine: play, fast-forward, pause (including `pause` markers), frame advance, sync, live, recording, rerecord count. | Any change to TAS flow/hotkey behavior. |
| `src/NwTas.Core/Playback/InputFeed.cs` | Per-rendered-frame input the game should see: held buttons, press/release edges delivered once per script frame, frozen state, the quantized capture used while recording, and the aim yaw `dir=` is measured against. | Input timing / double-press bugs. |
| `src/NwTas.Core/Playback/SpeedMath.cs` | Speed preset → real frame-rate cap; timestep → seconds per frame. | Slowdown/fast-forward pacing. |
| `src/NwTas.Core/Playback/HoldRepeat.cs` | Real-time key auto-repeat (fire on press, then every interval after a hold delay) for hold-to-frame-advance. | Hold-F2 behavior. |
| `src/NwTas.Core/Script/TasScript.cs` | Parsed script model: header, input lines, breakpoints, pause markers, parse errors. | Extending the file format. |
| `src/NwTas.Core/Script/NwtasParser.cs` | Parses `.nwtas` text (`frame>` / `+n>` lines, `end`, `resolution`, `fov`, legacy counts) into a script, never throwing on bad input (errors carry line numbers). | File format syntax. |
| `src/NwTas.Core/Script/ScriptWriter.cs` | Writes frames back to compact `.nwtas` text; in-place header edits and frame truncation. | Recording output, rerecord header updates. |
| `src/NwTas.Core/Script/ScriptConverter.cs` | One-time upgrade of count-style script text (`30 W`) to frame-numbered text (`195> W`), keeping comments and markers. | Format migration bugs. |
| `src/NwTas.Core/Script/NeonTasImporter.cs` | Converts old PandorasFox/Neon-TAS `.TAS` files into frames. | Import bugs. |
| `src/NwTas.Core/Determinism/SeedHash.cs` | Stable hash of (script seed, spawn position) → [0,1), used for per-balloon bob phase. | Per-object random phases. |
| `src/NwTas.Core/IO/SaveDebouncer.cs` | Collapses a burst of file-change notices into one reload after a quiet period. | Hot-reload timing. |
| `src/NwTas.Core/IO/IFileStore.cs` | File access interface (atomic write) so core logic stays disk-free and testable. | File I/O changes. |
| `src/NwTas.Core.Tests/` | xUnit tests for parser, timeline, writer, importer, controller, frame-numbered format and converter (`FrameNumberedTests.cs`), header lines (`HeaderLineTests.cs`), `dir=`/`pause` (`HeadingAndPauseTests.cs`) and recording capture (`CaptureFeedTests.cs`). | After any core change. |
| `src/NwTas.Mod/NwTas.Mod.csproj` | net472 mod project; references game/MelonLoader/NeonLite DLLs from `NeonWhiteDir` and deploys to `Mods\` + `UserLibs\`. | Build/deploy wiring. |
| `src/NwTas.Mod/NwTasMod.cs` | Registers with NeonLite anticheat (fail-closed) then applies patches; detects level start (`RM.acceptInput` rising edge); drives the controller in `OnLateUpdate`; F5 load + restart (also from the Esc pause menu / staging screen, per prefs). | Mod lifecycle, hotkeys, level start/restart. |
| `src/NwTas.Mod/ScriptSession.cs` | Locates (MelonPreferences `scriptPath`, default `UserData\NwTas\main.nwtas`), creates, reads and parses the script; keeps parse errors for the HUD. | Script file location/loading. |
| `src/NwTas.Mod/RecordingCapture.cs` | Samples real input once per frame while recording (held-or-pressed buttons, analog/WASD move) and attaches the smoothed aim the game used; the same sample is fed to the game. | Recording fidelity. |
| `src/NwTas.Mod/TasImportFolder.cs` | At startup converts `UserData\NwTas\import\*.TAS` (Neon-TAS) to `.nwtas` beside the script; never overwrites. | Importing old runs. |
| `src/NwTas.Mod/ScriptWatcher.cs` | Polls the script's last-write time on the main thread; ignores our own rerecord write-backs. | Hot reload not firing / firing twice. |
| `src/NwTas.Mod/Patches/DeterminismPatches.cs` | While the TAS is active: sine bobbing uses time since level start, balloon phase comes from `SeedHash`, hit-stop counts locked frames (transpiler). | Desyncs. |
| `src/NwTas.Mod/LookHandoff.cs` | When the script hands control back, keeps its last yaw/pitch or restores the level-start aim (`keepScriptLookOnEnd` pref). | Camera aim at end of playback. |
| `src/NwTas.Mod/FileStore.cs` | Disk `IFileStore`: shared-read for open editors, temp-file + replace for atomic writes. | File I/O bugs. |
| `src/NwTas.Mod/Patches/TasInput.cs` | Static bridge from the mod to Harmony patches (holds the `InputFeed`, the lazy recording sample, the paused-aim flag). | Patch state plumbing. |
| `src/NwTas.Mod/Patches/AspectPatches.cs` | Pins the camera aspect, FOV and `Screen` size seen by lock-on and card-fire aim math to the script's `resolution` and `fov` headers, so replays match across monitors and FOV settings. | Aim desyncs between resolutions. |
| `src/NwTas.Mod/Patches/InputPatches.cs` | Harmony prefixes on `GameInput` Get* methods that answer gameplay actions from the script. | Input mapping (keys ↔ GameActions). |
| `src/NwTas.Mod/Patches/FreezePatches.cs` | Skips input-reading gameplay `Update`s while TAS-paused (except `MouseLook` while paused-recording); snaps scripted yaw/pitch before `MouseLook.Update` on the first frame of a look line; keeps the card HUD (`UISway`) from swaying when the paused aim turns the player. | Pause correctness, look injection. |
| `src/NwTas.Mod/TimeControl.cs` | Locks the timestep (`captureDeltaTime`/`fixedDeltaTime`), caps real FPS for slowdown, freezes with `timeScale` for pause. | Timing/determinism issues. |
| `src/NwTas.Mod/KeyBindings.cs` | Hotkeys in MelonPreferences, read via the new Input System. | Changing/adding hotkeys. |
| `src/NwTas.Mod/Hud.cs` | IMGUI watermark + status/movement panel (+ plain-text PAUSED fallback). | HUD content/layout. |
| `src/NwTas.Mod/PausedBanner.cs` | Big "PAUSED" while TAS-paused, drawn with TextMeshPro in the style copied from the game's pause-menu title (Rifton font fallback). | PAUSED banner look. |

## Conventions
- Plain C# logic and its tests live under `src\` with their own solution file so `dotnet test` can run without the Unity editor.
- Game DLLs are never committed; the mod compiles against the local install via `NeonWhiteDir`.
- Unity projects keep their own generated root `.csproj`/`.sln` files (gitignored, never hand-edited).

## Data Flow Summary
1. `.nwtas` text → `NwtasParser` → `TasScript` → `Timeline` (one `InputFrame` per simulated frame) → `TasController.LoadScript`.
2. Each rendered frame: `NwTasMod.OnLateUpdate` closes the simulated frame (`End`), handles hotkeys, asks `Begin()` for the next `FrameStep`, and `TimeControl` applies it to Unity time.
3. `InputFeed.Prepare` turns that step into what `InputPatches` return from `GameInput`, and `FreezePatches` skip input readers while paused; F5 reloads the file, restarts the level, and playback starts on the next `RM.acceptInput` rising edge. F6 recordings: `RecordingCapture` (sampled once per frame and fed to the game via `InputFeed.Capture`) → `TasController` → `ScriptTextEditor.SpliceRecording` (cut at the start frame, `.bak` of what it replaces) → file → `AdoptRecordedScript` (no sync).
4. Saving the file → `ScriptWatcher` → reload → `TasController.LoadScript` diffs it; a change counts a rerecord (written back to the header), seeds `UnityEngine.Random`, restarts the level, fast-forwards to the last `***` or the first changed frame, and pauses.
