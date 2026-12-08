using System.Collections.Generic;
using System.Globalization;
using System.Text;
using HarmonyLib;
using NeonTASPlus.Core.Playback;
using NeonTASPlus.Core.Script;
using UnityEngine;

namespace NeonTASPlus.Mod
{
    /// <summary>
    /// IMGUI overlay: permanent "TAS" watermark plus a TAS/movement/combat/flags panel.
    /// Text is rebuilt once per rendered frame (OnGUI runs several times per frame) with a reused builder.
    /// Unity is Y-up, so horizontal speed is measured on the X/Z plane.
    /// </summary>
    internal sealed class Hud
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // Private game field read through a compiled accessor (no per-frame reflection cost).
        private static readonly AccessTools.FieldRef<FirstPersonDrifter, float> JumpForgivenessTimer =
            AccessTools.FieldRefAccess<FirstPersonDrifter, float>("jumpForgivenessTimer");

        private readonly StringBuilder _sb = new StringBuilder(1024);
        private string _text = "";
        private int _builtFrame = -1;
        private GUIStyle? _panel;
        private GUIStyle? _watermark;
        private GUIStyle? _banner;
        private GUIStyle? _bannerOutline;
        private GUIStyle? _bannerHint;
        private static readonly GUIContent PausedText = new GUIContent("PAUSED");
        private readonly GUIContent _hintText = new GUIContent();

        private const float PanelWidth = 290f;
        private readonly GUIContent _panelContent = new GUIContent();

        public bool Visible { get; set; } = true;

        /// <param name="fallbackBannerHint">Non-null: draw the IMGUI PAUSED banner with this hint line
        /// (only used while the TextMeshPro <see cref="PausedBanner"/> isn't available).</param>
        public void Draw(TasController c, TimeControl time, ScriptSession script, string? fallbackBannerHint)
        {
            EnsureStyles();

            GUI.Label(new Rect(Screen.width - 130, 10, 120, 40), "TAS", _watermark);
            if (fallbackBannerHint != null) DrawPausedBanner(fallbackBannerHint);

            if (!Visible) return;

            if (_builtFrame != Time.frameCount)
            {
                Build(c, time, script);
                _builtFrame = Time.frameCount;
            }

            // wordWrap is on, so long error lines wrap; CalcHeight sizes the box to the wrapped text.
            _panelContent.text = _text;
            float height = _panel!.CalcHeight(_panelContent, PanelWidth);
            GUI.Box(new Rect(10, 10, PanelWidth, height), _panelContent, _panel);
        }

        private void Build(TasController c, TimeControl time, ScriptSession script)
        {
            StringBuilder sb = _sb.Clear();

            // --- TAS status
            sb.Append("NeonTASPlus  ").Append(c.Mode);
            if (c.Mode == TasMode.Paused) sb.Append(" (-> ").Append(c.ResumeMode).Append(')');
            if (c.IsRecording) sb.Append("  REC ").Append(c.RecordedFrameCount).Append('f');
            sb.Append('\n');
            sb.Append("Frame: ").Append(c.Frame).Append("  (since level start)\n");
            if (c.HasScript)
            {
                sb.Append("Script: ").Append(c.Timeline.Count).Append(" frames");
                int line = c.Timeline.LineOf(c.Frame);
                if (line > 0 && c.Mode != TasMode.Idle && c.Mode != TasMode.Live) sb.Append(", line ").Append(line);
                sb.Append('\n');
            }
            else
            {
                sb.Append("Script: none loaded (F5)\n");
            }

            if (c.Mode == TasMode.FastForward && c.SyncTarget is int target)
                sb.Append("Fast-forward to frame ").Append(target).Append('\n');

            if (c.HasScript && c.Timeline.PauseFrames.Count > 0)
            {
                sb.Append("Pause markers: ").Append(c.Timeline.PauseFrames.Count);
                if (c.Timeline.NextPauseFrame(c.Frame) is int nextPause) sb.Append(", next at frame ").Append(nextPause);
                sb.Append('\n');
            }

            string? levelWanted = c.Timeline.Header.Level;
            string? levelNow = CurrentLevelId();
            if (c.HasScript && levelWanted != null && levelNow != null && levelWanted != levelNow)
                sb.Append("! script is for level ").Append(levelWanted).Append('\n');

            if (script.LoadMessage != null)
            {
                sb.Append("! ").Append(script.FileName).Append(": ").Append(script.LoadMessage).Append('\n');
                IReadOnlyList<ParseError> errors = script.Errors;
                for (int i = 0; i < errors.Count && i < 3; i++) sb.Append("  ").Append(errors[i].ToString()).Append('\n');
                if (errors.Count > 3) sb.Append("  (+").Append(errors.Count - 3).Append(" more)\n");
            }

            sb.Append("Speed: ").Append(c.Speed.ToString("0.##", Inv)).Append("x   Timestep: 1/")
              .Append(c.Timeline.Header.Timestep).Append(time.Locked ? " (locked)" : " (free)").Append('\n');
            sb.Append("Re-records: ").Append(c.Rerecords);
            if (c.HasScript) sb.Append("   Seed: ").Append(c.Timeline.Header.Seed ?? 0);
            sb.Append('\n');
            sb.Append("FPS cap: ").Append(Application.targetFrameRate).Append("   timeScale: ")
              .Append(Time.timeScale.ToString("0.##", Inv)).Append('\n');

            FirstPersonDrifter? d = RM.drifter;
            if (d == null)
            {
                sb.Append("\n(no player)");
            }
            else
            {
                AppendMovement(sb, d);
                AppendCombat(sb);
                AppendFlags(sb, d);
            }

            _text = sb.ToString();
        }

        private static void AppendMovement(StringBuilder sb, FirstPersonDrifter d)
        {
            Vector3 p = d.transform.position;
            // Motor.BaseVelocity is the character controller's real velocity (same source as NeonLite's
            // Speedometer). FirstPersonDrifter.Velocity is only the extra/vertical part.
            Vector3 v = d.Motor.BaseVelocity;
            float h = new Vector2(v.x, v.z).magnitude;
            sb.Append('\n');
            sb.Append("Pos X: ").Append(F(p.x)).Append('\n');
            sb.Append("Pos Y: ").Append(F(p.y)).Append("  (up)\n");
            sb.Append("Pos Z: ").Append(F(p.z)).Append('\n');
            sb.Append("Vel X: ").Append(F(v.x)).Append('\n');
            sb.Append("Vel Y: ").Append(F(v.y)).Append('\n');
            sb.Append("Vel Z: ").Append(F(v.z)).Append('\n');
            sb.Append("H Speed (XZ): ").Append(F(h)).Append('\n');
            sb.Append("Total Speed: ").Append(F(v.magnitude)).Append('\n');
            if (d.mouseLookX != null) sb.Append("Yaw: ").Append(F(d.mouseLookX.RotationX)).Append('\n');
            if (d.mouseLookY != null) sb.Append("Pitch: ").Append(F(d.mouseLookY.RotationY)).Append('\n');
        }

        private static void AppendCombat(StringBuilder sb)
        {
            sb.Append('\n');
            MechController? mech = RM.mechController;
            if (mech != null)
            {
                List<PlayerCard>? hand = mech.GetCurrentHand();
                if (hand != null && hand.Count > 0 && hand[0] != null)
                {
                    PlayerCard card = hand[0];
                    sb.Append("Card: ").Append(card.data != null ? card.data.name : "?")
                      .Append("  Ammo: ").Append(card.GetCurrentAmmo()).Append('/').Append(card.GetMaxAmmo()).Append('\n');
                    if (hand.Count > 1) sb.Append("Hand: ").Append(hand.Count).Append(" cards\n");
                }
                else
                {
                    sb.Append("Card: none\n");
                }
                sb.Append("Fireball: ").Append(mech.GetIsInFireball() ? "yes" : "no")
                  .Append("  Boosting: ").Append(mech.GetIsBoosting() ? "yes" : "no").Append('\n');
            }

            Game? game = Singleton<Game>.Instance;
            if (game != null)
            {
                long us = game.GetCurrentLevelTimerMicroseconds();
                sb.Append("Level timer: ").Append((us / 1_000_000.0).ToString("0.000", Inv)).Append(" s\n");
            }
        }

        private static void AppendFlags(StringBuilder sb, FirstPersonDrifter d)
        {
            sb.Append('\n');
            sb.Append("Grounded: ").Append(YesNo(d.GetIsGrounded()))
              .Append("  Coyote: ").Append(YesNo(d.GetIsInsideJumpForgivenessWindow()))
              .Append(" (").Append(JumpForgivenessTimer(d).ToString("0.000", Inv)).Append(")\n");
            sb.Append("Dashing: ").Append(YesNo(d.GetIsDashing()))
              .Append("  Stomping: ").Append(YesNo(d.GetIsStomping())).Append('\n');
            DrifterMovementMode? mode = d.GetCurrentMovementMode();
            if (mode != null) sb.Append("Move mode: ").Append(mode.type).Append('\n');
        }

        /// <summary>IMGUI fallback for the big centred "PAUSED" (no backdrop, no buttons).</summary>
        private void DrawPausedBanner(string hint)
        {
            if (_banner == null || _bannerOutline == null || _bannerHint == null) return;
            float size = Mathf.Max(48f, Screen.height * 0.11f);
            _banner.fontSize = _bannerOutline.fontSize = (int)size;
            var r = new Rect(0, Screen.height * 0.30f - size * 0.6f, Screen.width, size * 1.3f);

            // IMGUI has no text outline: draw the word in black around the centre, then white on top.
            float o = Mathf.Max(2f, size * 0.05f);
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0) continue;
                GUI.Label(new Rect(r.x + dx * o, r.y + dy * o, r.width, r.height), PausedText, _bannerOutline);
            }
            GUI.Label(r, PausedText, _banner);

            _bannerHint.fontSize = (int)Mathf.Max(14f, size * 0.22f);
            _hintText.text = hint;
            GUI.Label(new Rect(0, r.yMax, Screen.width, size * 0.8f), _hintText, _bannerHint);
        }

        private static string? CurrentLevelId()
        {
            Game? game = Singleton<Game>.Instance;
            LevelData? level = game != null ? game.GetCurrentLevel() : null;
            return level != null ? level.levelID : null;
        }

        private static string YesNo(bool b) => b ? "yes" : "no";

        private static string F(float v) => v.ToString("0.000", Inv);

        private void EnsureStyles()
        {
            if (_panel != null) return;
            _panel = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 14,
                wordWrap = true,
                padding = new RectOffset(8, 8, 6, 6),
            };
            _panel.normal.textColor = Color.white;
            _watermark = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.UpperRight,
                fontSize = 28,
                fontStyle = FontStyle.Bold,
            };
            _watermark.normal.textColor = new Color(1f, 0.25f, 0.25f, 0.9f);

            // A heavy Windows font closest to the game's menu title; falls back to the IMGUI default if missing.
            Font heavy = Font.CreateDynamicFontFromOSFont(new[] { "Arial Black", "Impact", "Arial" }, 64);
            _banner = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, font = heavy, fontStyle = FontStyle.Italic };
            _banner.normal.textColor = Color.white;
            _bannerOutline = new GUIStyle(_banner);
            _bannerOutline.normal.textColor = Color.black;
            _bannerHint = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold };
            _bannerHint.normal.textColor = new Color(1f, 1f, 1f, 0.85f);
        }
    }
}
