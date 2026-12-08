using System;
using System.Runtime.CompilerServices;
using MelonLoader;
using NeonTASPlus.Core.Playback;
using NeonTASPlus.Core.Script;
using NeonTASPlus.Mod.Patches;
using UnityEngine;

[assembly: MelonInfo(typeof(NeonTASPlus.Mod.NeonTASPlusMod), "NeonTASPlus", "1.0.0", "NeonTASPlus")]
[assembly: MelonGame("Little Flag Software, LLC", "Neon White")]
// NeonLite's anticheat is our only leaderboard/ghost upload blocker, so it is a hard requirement:
// MelonLoader refuses to load NeonTASPlus when NeonLite is missing.
[assembly: MelonAdditionalDependencies("NeonLite")]
// Patches are applied by hand, and only after NeonLite registration succeeds.
[assembly: HarmonyDontPatchAll]

namespace NeonTASPlus.Mod
{
    /// <summary>
    /// MelonLoader entry point. Thin adapter: reads keys, drives <see cref="TasController"/> once per frame,
    /// applies its decisions to Unity time, and prepares what the input patches feed the game.
    /// All TAS rules live in NeonTASPlus.Core.
    /// </summary>
    public sealed class NeonTASPlusMod : MelonMod
    {
        internal static readonly TasController Controller = new TasController();

        /// <summary>Decision for the frame currently being simulated (set at the end of the previous frame).</summary>
        internal static FrameStep Current = new FrameStep(true, InputSource.Live, 0);

        private readonly TimeControl _time = new TimeControl();
        private readonly Hud _hud = new Hud();
        // null! below: MelonPreferences can't be created in a constructor, so these are built in
        // OnInitializeMelon, which MelonLoader always calls before any update/GUI callback.
        private KeyBindings _keys = null!;
        private readonly HoldRepeat _advanceRepeat = new HoldRepeat(0.5);
        private ScriptSession _script = null!;
        private LookHandoff _look = null!;
        private ScriptWatcher _watcher = null!;
        private readonly RecordingCapture _capture = new RecordingCapture();
        private readonly FileStore _files = new FileStore();
        private MelonPreferences_Entry<bool> _writeRerecords = null!;
        private MelonPreferences_Entry<bool> _pauseAtEnd = null!;
        private MelonPreferences_Entry<string> _resumeAfterPause = null!;
        private MelonPreferences_Entry<float> _pausedAimSpeed = null!;
        private MelonPreferences_Entry<bool> _pausedBanner = null!;
        private PausedBanner _banner = null!;
        private MelonPreferences_Entry<bool> _replayFromMenus = null!;
        private MelonPreferences_Entry<bool> _recordFromMenus = null!;
        private string? _bannerHint;
        private bool _bannerHintEnd;
        private bool _bannerHintMarker;
        private bool _bannerHintAim;
        private bool _enabled;
        private bool _wasInLevel;
        private bool _restartIssued;

        public override void OnInitializeMelon()
        {
            // Must run before any pref is created: it moves the old NwTas folder and reads the old cfg section.
            LegacyMigration migration = LegacyMigration.Prepare(LoggerInstance);
            _keys = new KeyBindings();
            _script =new ScriptSession(_files, LoggerInstance);
            _look = new LookHandoff();
            _watcher = new ScriptWatcher(LoggerInstance);
            _script.SelfWritten = path => _watcher.MarkSelfWrite(path);
            _writeRerecords = Prefs.General().CreateEntry("writeRerecordsToFile", true,
                "Write rerecords to file", "Update the 'rerecords' header line in the script after each rerecord.");
            _pauseAtEnd = Prefs.General().CreateEntry("pauseAtScriptEnd", true,
                "Pause when the script ends", "true: freeze on the last script frame and show PAUSED. false: keep the game running and hand control back.");
            _resumeAfterPause = Prefs.General().CreateEntry("resumeAfterPause", "fastforward",
                "After a 'pause' marker", "fastforward: continuing after a pause marker keeps fast-forwarding to the next marker or the last ***. " +
                "speed: continue at the chosen speed (1x, 0.5x, ...) from the marker.");
            _pausedAimSpeed = Prefs.General().CreateEntry("pausedAimSpeed", 1f,
                "Paused aim speed", "Multiplier on mouse movement while aiming in a paused recording (1 = the game's own speed for the script's timestep). Raise it if the camera feels slow.");
            _pausedBanner = Prefs.General().CreateEntry("showPausedBanner", true,
                "Show PAUSED while TAS-paused", "Big PAUSED text (the game's own font) in the middle of the screen whenever the TAS is paused.");
            _banner = new PausedBanner(LoggerInstance);
            _replayFromMenus = Prefs.General().CreateEntry("replayFromMenus", true,
                "Replay key works in menus", "Allow the play/replay key (F5) on the game's pause menu (Esc) and the level start (staging) screen.");
            _recordFromMenus = Prefs.General().CreateEntry("recordFromMenus", true,
                "Record key works in menus", "Allow the record key (F6) on the game's pause menu (Esc) and the level start (staging) screen. " +
                "Recording from there restarts the level and replaces the script's inputs (the old file is kept as .bak).");
            migration.Apply();

            try
            {
                RegisterWithNeonLiteAnticheat();
            }
            catch (Exception e)
            {
                // Fail closed: without upload blocking, the TAS must not run at all.
                LoggerInstance.Error("Could not register with NeonLite's anticheat. NeonTASPlus is DISABLED to protect leaderboards.", e);
                return;
            }

            LoggerInstance.Msg("NeonLite anticheat registered: leaderboard and ghost uploads are blocked while NeonTASPlus is loaded.");
            HarmonyInstance.PatchAll(typeof(NeonTASPlusMod).Assembly);
            _enabled = true;
            TasInput.Capturer = _capture;
            TasInput.Enabled = true;
            LoggerInstance.Msg("Script file: " + _script.FullPath);
            string? scriptsDir = System.IO.Path.GetDirectoryName(_script.FullPath);
            if (!string.IsNullOrEmpty(scriptsDir)) TasImportFolder.Run(scriptsDir!, _files, LoggerInstance); // ! safe: checked just above (netstandard lacks the attribute)
        }

        // Late so MelonPreferencesManager (if installed) is registered by now; purely cosmetic, independent of the anticheat.
        public override void OnLateInitializeMelon() => PrefsTheme.Apply(HarmonyInstance, LoggerInstance);

        // Separate, non-inlined method so a missing/changed NeonLite surfaces as a catchable exception here
        // instead of failing JIT compilation of OnInitializeMelon itself.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void RegisterWithNeonLiteAnticheat() => NeonLite.Modules.Anticheat.Register(MelonAssembly);

        /// <summary>
        /// End-of-frame driver. Runs after every Update, so it closes out the frame that just simulated and
        /// decides the next one; Unity reads timeScale/captureDeltaTime at the start of the next frame.
        /// </summary>
        public override void OnLateUpdate()
        {
            if (!_enabled) return;

            // Only count a frame as simulated if game time really moved (the game's own pause menu,
            // hit-stop or loading can hold time at zero; counting those frames would desync playback).
            TasMode modeBefore = Controller.Mode;
            bool simulated = Current.Simulate && Time.deltaTime > 0f;
            InputFrame live = default;
            // While recording, the game was fed this frame's quantized input (InputFeed.Capture); close it out and
            // record exactly that. Skip TAS-frozen frames so keys pressed while planning a frame-advance don't
            // leak into the next recorded frame.
            if (Controller.IsRecording && Current.Simulate)
            {
                try
                {
                    TasInput.EnsureCaptured();
                    live = _capture.Complete(simulated);
                }
                catch (Exception e)
                {
                    // Whatever went wrong reading the controls must not stop the frame counter and the timing below:
                    // a skipped Controller.End desyncs the recording from the game.
                    if (!_captureErrorLogged)
                    {
                        _captureErrorLogged = true;
                        LoggerInstance.Error("Could not sample the controls for this recorded frame (frame recorded as no input).", e);
                    }
                }
            }
            if (simulated)
            {
                Controller.End(live);
                Determinism.LevelTime += Time.deltaTime;
                bool handedBack = Controller.Mode == TasMode.Live ||
                                  (Controller.Mode == TasMode.Paused && Controller.ResumeMode == TasMode.Live);
                if (handedBack && (modeBefore == TasMode.Playing || modeBefore == TasMode.FastForward))
                    LogEndOfScript();
            }

            // "In a level" = the game is giving the player control. RM.acceptInput goes false during loads,
            // restarts (including NeonLite's quick restart) and level end, and true on the frame control
            // starts, so its rising edge marks frame 0 of a (re)started level.
            bool inLevel = RM.acceptInput && RM.drifter != null;
            if (inLevel && !_wasInLevel) OnLevelStarted();
            _wasInLevel = inLevel;

            // Leaving gameplay (win, death, quitting) ends TAS control; a pause outside gameplay would also
            // freeze menus and loading screens. A sync restart is the one expected exit.
            if (!inLevel && Controller.Mode != TasMode.Syncing && Controller.Mode != TasMode.Idle)
            {
                SaveRecordingIfAny("level ended");
                Controller.Stop();
            }

            Controller.PauseAtScriptEnd = _pauseAtEnd.Value; // re-read so editing the cfg takes effect live
            Controller.ResumeFastForwardAfterPause = ResumeFastForward();
            HandleKeys(inLevel);
            _bannerHint = BannerHint(inLevel);
            _banner.Update(_bannerHint);

            // Saving the script while in a level = rerecord: reload, and sync if the inputs changed.
            if (inLevel && Controller.HasScript && _watcher.Poll(_script.FullPath, Time.realtimeSinceStartup))
                OnScriptSaved();

            if (Controller.NeedsRestart && !_restartIssued) IssueRestart();

            Determinism.Active = Controller.Mode != TasMode.Idle;
            Determinism.Seed = Controller.Timeline.Header.Seed ?? 0;
            Determinism.Aspect = Controller.Timeline.Header.AspectRatio;
            Determinism.Fov = SimulatedFov();

            Current = Controller.Begin();
            TasInput.Feed.Prepare(Current, Controller.Timeline, RecordingCapture.TryReadAim(out float aimYaw, out _) ? aimYaw : 0f);
            TasInput.AimWhilePaused = Controller.AimWhilePaused;
            TasInput.AimSeconds = SpeedMath.FrameSeconds(Controller.Timeline.Header.Timestep);
            TasInput.AimSpeed = Mathf.Clamp(_pausedAimSpeed.Value, 0.05f, 20f);
            _capture.BeginRender();
            if (Controller.IsRecording && Current.Simulate) TasInput.Feed.BeginCapture(Current.Frame, _capture.Previous);
            _look.Update(Current);
            _time.Apply(Controller.Mode, Current.Simulate, Controller.Timeline.Header.Timestep, Controller.Speed);
        }

        /// <summary>Frame the current/last F6 recording started on (a from-scratch recording is made at the player's own FOV).</summary>
        private int _recordStartFrame = -1;

        /// <summary>
        /// FOV the run is simulated at: the script's `fov`, else 80 (older files) - except while recording from frame 0 into a
        /// file with no `fov` yet, where it is the player's own setting, which is then written into the file.
        /// </summary>
        private float SimulatedFov()
        {
            float? header = Controller.Timeline.Header.Fov;
            if (header.HasValue) return header.Value;
            return Controller.IsRecording && _recordStartFrame == 0 ? AspectPatches.PrefFov() : ScriptHeader.DefaultFov;
        }

        private bool _warnedResumePref;
        private bool _captureErrorLogged;

        /// <summary>The resumeAfterPause pref as a flag; an unknown value warns once and keeps the default.</summary>
        private bool ResumeFastForward()
        {
            string v = (_resumeAfterPause.Value ?? "").Trim().ToLowerInvariant();
            if (v == "speed") return false;
            if (v != "fastforward" && !_warnedResumePref)
            {
                _warnedResumePref = true;
                LoggerInstance.Warning($"resumeAfterPause must be 'fastforward' or 'speed' (got '{_resumeAfterPause.Value}'); using fastforward.");
            }
            return true;
        }

        private void OnLevelStarted()
        {
            Controller.OnLevelStarted();
            TasInput.Feed.ResetEdges();
            _look.OnLevelStarted();
            _restartIssued = false;
            Determinism.LevelTime = 0;
            // Re-seed on frame 0 of a TAS run: whatever drew random numbers during the (real-time length)
            // load no longer matters, so everything from here on depends only on the frame count.
            if (Controller.Mode != TasMode.Idle) UnityEngine.Random.InitState(Controller.Timeline.Header.Seed ?? 0);
        }

        /// <summary>The file was saved: reload; a changed script counts a rerecord and syncs.</summary>
        private void OnScriptSaved()
        {
            Timeline? tl = _script.Load();
            if (tl == null)
            {
                LoggerInstance.Warning("Script saved with errors; still using the previous version.");
                return;
            }

            if (Controller.LoadScript(tl))
            {
                LoggerInstance.Msg($"Rerecord {Controller.Rerecords}: syncing to frame {Controller.SyncTarget}.");
                PersistRerecords();
            }
        }

        /// <summary>Write the rerecord count into the script's header (keeps the user's text otherwise).</summary>
        private void PersistRerecords()
        {
            if (!_writeRerecords.Value) return;
            string path = _script.FullPath;
            try
            {
                string text = _files.ReadAllText(path);
                string updated = ScriptTextEditor.SetHeaderValue(text, "rerecords",
                    Controller.Rerecords.ToString(System.Globalization.CultureInfo.InvariantCulture));
                if (updated == text) return;
                _files.WriteAllTextAtomic(path, updated);
                _watcher.MarkSelfWrite(path);
            }
            catch (System.IO.IOException e)
            {
                LoggerInstance.Warning("Could not write the rerecord count to the script: " + e.Message);
            }
            catch (UnauthorizedAccessException e)
            {
                LoggerInstance.Warning("Could not write the rerecord count to the script: " + e.Message);
            }
        }

        /// <summary>One log line per finished playback, so two runs can be compared for desyncs.</summary>
        private void LogEndOfScript(string label = "End of script")
        {
            FirstPersonDrifter d = RM.drifter;
            if (d == null) return;
            Vector3 p = d.transform.position;
            Vector3 v = d.Motor.BaseVelocity;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            LoggerInstance.Msg(string.Format(inv,
                label + " at frame {0}: pos ({1:R}, {2:R}, {3:R}) vel ({4:R}, {5:R}, {6:R}) timer {7} us",
                Controller.Frame, p.x, p.y, p.z, v.x, v.y, v.z,
                Singleton<Game>.Instance != null ? Singleton<Game>.Instance.GetCurrentLevelTimerMicroseconds() : -1));
        }

        public override void OnGUI()
        {
            if (!_enabled) return;
            _hud.Draw(Controller, _time, _script, _banner.Ready ? null : _bannerHint);
        }

        /// <summary>Hint line under PAUSED, or null when the banner should be hidden.</summary>
        private string? BannerHint(bool inLevel)
        {
            if (!inLevel || !_pausedBanner.Value || Controller.Mode != TasMode.Paused) return null;
            bool end = Controller.PausedAtScriptEnd;
            bool marker = Controller.PausedAtMarker;
            bool aim = Controller.AimWhilePaused;
            if (_bannerHint != null && end == _bannerHintEnd && marker == _bannerHintMarker && aim == _bannerHintAim) return _bannerHint; // no per-frame string building
            _bannerHintEnd = end;
            _bannerHintMarker = marker;
            _bannerHintAim = aim;
            string pause = _keys.Pause.Value, adv = _keys.FrameAdvance.Value;
            if (aim) return $"RECORDING: MOUSE AIMS\n{adv} RECORD FRAME  |  {_keys.Record.Value} STOP";
            if (end) return $"END OF SCRIPT\n{pause} CONTINUE  |  {adv} ADVANCE  |  {_keys.Play.Value} REPLAY";
            if (marker) return $"PAUSE MARKER\n{pause} CONTINUE  |  {adv} ADVANCE  |  {_keys.Play.Value} REPLAY";
            return $"{pause} RESUME  |  {adv} ADVANCE (HOLD TO KEEP GOING)";
        }

        private void HandleKeys(bool inLevel)
        {
            if (inLevel && _keys.Pressed(_keys.Pause)) Controller.TogglePause();
            // Tap = one frame; hold past the delay = keep advancing at the current speed preset until released.
            _advanceRepeat.HoldDelay = _keys.FrameAdvanceHoldDelay.Value;
            double repeatInterval = 1.0 / (Controller.Timeline.Header.Timestep * Controller.Speed);
            if (_advanceRepeat.Update(inLevel && _keys.Held(_keys.FrameAdvance), Time.realtimeSinceStartup, repeatInterval))
                Controller.FrameAdvance();
            if (_keys.Pressed(_keys.Slower)) Controller.Slower();
            if (_keys.Pressed(_keys.Faster)) Controller.Faster();
            if (_keys.Pressed(_keys.ToggleHud)) _hud.Visible = !_hud.Visible;
            bool levelMenu = !inLevel && InLevelMenu();
            if ((inLevel || (levelMenu && _replayFromMenus.Value)) && _keys.Pressed(_keys.Play))
            {
                SaveRecordingIfAny("stopped by F5");
                LoadAndPlay();
            }
            if ((inLevel || (levelMenu && _recordFromMenus.Value)) && _keys.Pressed(_keys.Record)) ToggleRecording();
        }

        /// <summary>
        /// True on the game's pause menu (Esc) or a level's staging screen ("press Space to start") while a level
        /// is loaded: the places where F5/F6 may restart the level even though the player has no control.
        /// </summary>
        private static bool InLevelMenu()
        {
            MainMenu? menu = MainMenu.Instance();
            Game? game = Singleton<Game>.Instance;
            if (menu == null || game == null || game.GetCurrentLevel() == null) return false;
            MainMenu.State state = menu.GetCurrentState();
            return state == MainMenu.State.Pause || state == MainMenu.State.Staging;
        }

        /// <summary>F6: stop+save if recording; else record from here (live/paused) or from a fresh restart.</summary>
        private void ToggleRecording()
        {
            if (Controller.IsRecording)
            {
                SaveRecordingIfAny("stopped by F6");
                return;
            }

            // The first recorded frame's presses are judged against the script frame before it, as the replay will.
            Timeline recTl = Controller.Timeline;
            int recAt = Controller.Frame;
            bool midScript = Controller.Mode == TasMode.Live || Controller.Mode == TasMode.Paused
                || Controller.Mode == TasMode.Playing || Controller.Mode == TasMode.FastForward;
            _capture.Reset(midScript && recAt > 0 && recAt <= recTl.Count ? recTl[recAt - 1].Buttons : TasButtons.None);
            if (Controller.StartRecording())
            {
                _recordStartFrame = Controller.Frame;
                LoggerInstance.Msg($"Recording from frame {Controller.Frame}.");
                return;
            }

            if (Controller.Mode == TasMode.Idle)
            {
                // Use the file's header (seed, timestep, level) so the recording replays under the same rules.
                Timeline? tl = _script.Load();
                if (tl == null)
                {
                    LoggerInstance.Warning("Not recording: fix the script's errors first (" + _script.LoadMessage + ").");
                    return;
                }
                Controller.AdoptRecordedScript(tl);
                _watcher.Reset(_script.FullPath);
                _recordStartFrame = 0;
                Controller.RecordFromStart();
                LoggerInstance.Msg("Restarting the level to record from frame 0.");
            }
            else
            {
                LoggerInstance.Msg("Can't start recording right now.");
            }
        }

        /// <summary>Write a finished recording into the script file (backing up what it replaces).</summary>
        private void SaveRecordingIfAny(string reason)
        {
            Recording? rec = Controller.StopRecording();
            if (rec == null) return;
            // Same line the replay logs at its end, so a recording and its F5 replay can be compared for desyncs.
            if (rec.Frames.Count > 0 && RM.drifter != null) LogEndOfScript("Recording ended");
            if (rec.Frames.Count == 0)
            {
                LoggerInstance.Msg("Recording stopped with no frames; script unchanged.");
                return;
            }

            string path = _script.FullPath;
            try
            {
                string text = _files.Exists(path) ? _files.ReadAllText(path) : ScriptWriter.WriteHeader(Controller.Timeline.Header);
                ParseResult before = NwtasParser.Parse(text);
                int existing = Timeline.Build(before.Script).Count;
                if (rec.StartFrame < existing)
                {
                    _files.WriteAllTextAtomic(path + ".bak", text);
                    LoggerInstance.Msg($"Recording replaces frames {rec.StartFrame}+; previous script saved to {_script.FileName}.bak");
                }

                (float, float)? lookBefore = null;
                Timeline tl = Controller.Timeline;
                int prev = Math.Min(rec.StartFrame, tl.Count) - 1;
                if (prev >= 0 && tl[prev].HasLook) lookBefore = (tl[prev].Yaw, tl[prev].Pitch);

                string comment = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "recorded {0:yyyy-MM-dd HH:mm} from frame {1}, {2} frames ({3})",
                    DateTime.Now, rec.StartFrame, rec.Frames.Count, reason);
                string updated = ScriptTextEditor.SpliceRecording(text, rec.StartFrame, rec.Frames, lookBefore, comment);
                // Say what the recording was simulated at, so it replays the same anywhere. Each line is only added when
                // missing (SetHeaderValue puts new lines at the top, so they end up as level, resolution, fov).
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                if (before.Script.Header.Fov == null)
                    updated = ScriptTextEditor.SetHeaderValue(updated, "fov",
                        (rec.StartFrame == 0 ? AspectPatches.PrefFov() : ScriptHeader.DefaultFov).ToString("R", inv));
                if (before.Script.Header.ResolutionWidth == null)
                    updated = ScriptTextEditor.SetHeaderValue(updated, "resolution",
                        ScriptHeader.DefaultResolutionWidth + "x" + ScriptHeader.DefaultResolutionHeight);
                if (before.Script.Header.Level == null && CurrentLevelId() is string levelId)
                    updated = ScriptTextEditor.SetHeaderValue(updated, "level", levelId);
                _files.WriteAllTextAtomic(path, updated);
                _watcher.MarkSelfWrite(path);

                ParseResult after = NwtasParser.Parse(updated);
                if (after.Ok) Controller.AdoptRecordedScript(Timeline.Build(after.Script));
                LoggerInstance.Msg($"Saved {rec.Frames.Count} recorded frames to {_script.FileName} ({reason}).");
            }
            catch (System.IO.IOException e)
            {
                LoggerInstance.Error("Could not save the recording to " + path, e);
            }
            catch (UnauthorizedAccessException e)
            {
                LoggerInstance.Error("Could not save the recording to " + path, e);
            }
        }

        private static string? CurrentLevelId()
        {
            Game? game = Singleton<Game>.Instance;
            LevelData? level = game != null ? game.GetCurrentLevel() : null;
            return level != null ? level.levelID : null;
        }

        /// <summary>
        /// A script with no `level` line gets the level you pressed F5 in. A file that already names a level is left alone
        /// (F5 then loads that level, as before). Returns the reloaded timeline, or the original one if nothing changed.
        /// </summary>
        private Timeline StampLevelIfMissing(Timeline tl)
        {
            if (tl.Header.Level != null || CurrentLevelId() is not string levelId) return tl;
            string path = _script.FullPath;
            try
            {
                string text = _files.ReadAllText(path);
                _files.WriteAllTextAtomic(path, ScriptTextEditor.SetHeaderValue(text, "level", levelId));
                _watcher.MarkSelfWrite(path);
                LoggerInstance.Msg($"Wrote 'level {levelId}' into {_script.FileName}.");
                return _script.Load() ?? tl;
            }
            catch (System.IO.IOException e)
            {
                LoggerInstance.Warning("Could not write the level into the script: " + e.Message);
            }
            catch (UnauthorizedAccessException e)
            {
                LoggerInstance.Warning("Could not write the level into the script: " + e.Message);
            }
            return tl;
        }

        /// <summary>F5: (re)read the script file; if it parses, restart the level and play it.</summary>
        private void LoadAndPlay()
        {
            Timeline? tl = _script.Load();
            if (tl == null)
            {
                LoggerInstance.Warning("Script not played: " + _script.LoadMessage);
                return;
            }

            tl = StampLevelIfMissing(tl);

            if (Controller.LoadScript(tl)) PersistRerecords();
            Controller.PlayFromStart();
            _watcher.Reset(_script.FullPath);
            LoggerInstance.Msg($"Playing {_script.FileName}: {tl.Count} frames.");
        }

        private void IssueRestart()
        {
            Game? game = Singleton<Game>.Instance;
            LevelData? level = game != null ? game.GetCurrentLevel() : null;
            if (game == null || level == null)
            {
                LoggerInstance.Warning("Can't restart: no level is loaded. TAS stopped.");
                Controller.Stop();
                return;
            }

            // From the Esc menu: unpause first, exactly like the game's own "Restart Level" button does.
            MainMenu? menu = MainMenu.Instance();
            if (menu != null && menu.GetIsPaused()) menu.PauseGameNoStateChange(false);

            // Seed before the level's objects are (re)created, so spawn-time random picks start from the same state.
            UnityEngine.Random.InitState(Controller.Timeline.Header.Seed ?? 0);

            string? wanted = Controller.Timeline.Header.Level;
            if (wanted != null && wanted != level.levelID)
            {
                LoggerInstance.Msg($"Script is for level {wanted}; loading it.");
                game.PlayLevel(wanted, game.IsLevelPlayedFromArchive(), null);
            }
            else
            {
                // Same call the game's own quick restart and NeonLite's SuperRestart use.
                game.PlayLevel(level, game.IsLevelPlayedFromArchive(), true);
            }
            // PlayLevel sets RM.acceptInput = false right away, so the next control rising edge is the new run.
            _restartIssued = true;
        }
    }
}
