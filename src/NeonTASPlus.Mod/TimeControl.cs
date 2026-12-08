using NeonTASPlus.Core.Playback;
using UnityEngine;

namespace NeonTASPlus.Mod
{
    /// <summary>
    /// Applies TAS timing to Unity. While locked, every frame advances game time by exactly 1/timestep
    /// (Time.captureDeltaTime), physics steps once per frame (fixedDeltaTime matches), and slowdown only
    /// lowers the real frame rate. Pause freezes with timeScale = 0.
    ///
    /// Gotcha: the game's TimeManager.Update rewrites Time.timeScale every frame (and its settings menu
    /// rewrites targetFrameRate/vSync), so every value here is re-applied every frame, not only on changes.
    /// This runs from LateUpdate, after TimeManager.Update, and Unity reads timeScale at the start of the
    /// next frame, so our value is the one that takes effect.
    /// </summary>
    internal sealed class TimeControl
    {
        private bool _locked;
        private bool _frozen;
        private float _savedTimeScale = 1f;
        private float _origFixedDeltaTime;
        private int _origTargetFrameRate;
        private int _origVSync;

        public bool Locked => _locked;
        public bool Frozen => _frozen;

        public void Apply(TasMode mode, bool simulate, int timestep, float speed)
        {
            // Slowdown also needs the lock during normal play: the real-FPS cap only slows the game
            // down when each frame is a fixed slice of game time.
            bool wantLock = mode != TasMode.Idle || speed != 1f;
            if (wantLock && !_locked) Lock();
            else if (!wantLock && _locked) Unlock();

            if (_locked)
            {
                float dt = SpeedMath.FrameSeconds(timestep);
                if (Time.captureDeltaTime != dt) Time.captureDeltaTime = dt;
                if (Time.fixedDeltaTime != dt) Time.fixedDeltaTime = dt;
                if (QualitySettings.vSyncCount != 0) QualitySettings.vSyncCount = 0; // vSync ignores targetFrameRate
                int fps = SpeedMath.TargetFrameRate(mode, timestep, speed);
                if (Application.targetFrameRate != fps) Application.targetFrameRate = fps;
            }

            bool freeze = !simulate;
            if (freeze)
            {
                if (!_frozen)
                {
                    _savedTimeScale = Time.timeScale;
                    _frozen = true;
                }
                Time.timeScale = 0f; // every frame: TimeManager.Update undoes it otherwise
            }
            else if (_frozen)
            {
                // TimeManager.Update will set its own target again next frame; this only covers the
                // first frame after unfreezing (Unity reads timeScale before Update runs).
                Time.timeScale = _savedTimeScale;
                _frozen = false;
            }
        }

        private void Lock()
        {
            _origFixedDeltaTime = Time.fixedDeltaTime;
            _origTargetFrameRate = Application.targetFrameRate;
            _origVSync = QualitySettings.vSyncCount;
            _locked = true;
        }

        private void Unlock()
        {
            Time.captureDeltaTime = 0f;
            Time.fixedDeltaTime = _origFixedDeltaTime;
            Application.targetFrameRate = _origTargetFrameRate;
            QualitySettings.vSyncCount = _origVSync;
            _locked = false;
        }
    }
}
