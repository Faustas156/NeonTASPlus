using System;
using MelonLoader;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NeonTASPlus.Mod
{
    /// <summary>
    /// Big "PAUSED" text (no backdrop, no buttons) drawn with the game's own TextMeshPro style while the TAS is
    /// paused. The style is copied from the title of the game's pause menu; if that can't be found, the game's
    /// Rifton font is looked up by name. Until either is available, <see cref="Ready"/> is false and the HUD
    /// draws an IMGUI fallback instead.
    /// </summary>
    internal sealed class PausedBanner
    {
        private const string MainMenuRoot = "Main Menu";
        private const string PauseHolderPath = "Canvas/Ingame Menu/Menu Holder/Pause Menu/Pause Menu Holder";

        private readonly MelonLogger.Instance _log;
        private GameObject? _root;
        private TextMeshProUGUI? _hint;
        private GameObject? _gamePauseMenu;
        private string _hintShown = "";
        private float _nextTry;
        private int _tries;

        public PausedBanner(MelonLogger.Instance log) => _log = log;

        /// <summary>True once the TextMeshPro banner exists (otherwise the IMGUI fallback is used).</summary>
        public bool Ready => _root != null;

        /// <param name="hint">Small line under PAUSED, or null to hide the banner.</param>
        public void Update(string? hint)
        {
            // The game's own pause menu (Esc) already says PAUSED: don't stack ours on top of it.
            bool show = hint != null && !(_gamePauseMenu != null && _gamePauseMenu.activeInHierarchy);
            if (show && _root == null && Time.realtimeSinceStartup >= _nextTry) TryBuild();
            if (_root == null) return;

            if (show && hint != null && _hint != null && hint != _hintShown)
            {
                _hint.text = hint;
                _hintShown = hint;
            }
            if (_root.activeSelf != show) _root.SetActive(show);
        }

        private void TryBuild()
        {
            _nextTry = Time.realtimeSinceStartup + 1f;
            _tries++;

            TMP_Text? title = FindGamePauseTitle();
            TMP_FontAsset? font = title != null ? title.font : FindRiftonFont();
            if (font == null)
            {
                if (_tries == 5) _log.Warning("PAUSED banner: game font not found yet; using the plain fallback text.");
                return;
            }

            _root = new GameObject("NeonTASPlus Paused Banner");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            Canvas canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000; // above the game's HUD
            CanvasScaler scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f; // size follows screen height, like the game's menus

            string text = title != null && title.text.IndexOf("PAUSE", StringComparison.OrdinalIgnoreCase) >= 0
                ? title.text
                : "PAUSED";
            float size = title != null ? Mathf.Clamp(title.enableAutoSizing ? title.fontSizeMax : title.fontSize, 80f, 260f) : 170f;
            TextMeshProUGUI big = MakeText(_root.transform, "Title", font, title, text, size, 150f, false);
            _hint = // Hangs down from just under the title, so a multi-line hint grows downward instead of into PAUSED.
            _hint = MakeText(_root.transform, "Hint", font, title, "", size * 0.22f, 150f - size * 0.6f, true);
            big.raycastTarget = _hint.raycastTarget = false;

            _root.SetActive(false);
            _log.Msg(title != null
                ? "PAUSED banner: using the game's pause-menu title style (" + font.name + ")."
                : "PAUSED banner: pause menu not found, using font " + font.name + ".");
        }

        private static TextMeshProUGUI MakeText(Transform parent, string name, TMP_FontAsset font, TMP_Text? style, string text, float size, float y, bool hangFromTop)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, hangFromTop ? 1f : 0.5f);
            rt.sizeDelta = new Vector2(1900f, size * (hangFromTop ? 4f : 1.4f));
            rt.anchoredPosition = new Vector2(0f, y);

            TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
            t.font = font;
            if (style != null)
            {
                // The shared material carries the game's outline/shadow look.
                t.fontSharedMaterial = style.fontSharedMaterial;
                t.fontStyle = style.fontStyle;
                t.color = style.color;
                t.characterSpacing = style.characterSpacing;
            }
            else
            {
                t.color = Color.white;
                t.outlineWidth = 0.2f;
                t.outlineColor = Color.black;
            }
            t.enableAutoSizing = false;
            t.fontSize = size;
            t.alignment = hangFromTop ? TextAlignmentOptions.Top : TextAlignmentOptions.Center;
            t.enableWordWrapping = false;
            t.text = text;
            return t;
        }

        /// <summary>The biggest TMP text under the game's pause-menu holder (the "PAUSED" title).</summary>
        private TMP_Text? FindGamePauseTitle()
        {
            GameObject? menu = GameObject.Find(MainMenuRoot);
            Transform? holder = menu != null ? menu.transform.Find(PauseHolderPath) : null;
            if (holder == null) return null;

            Transform pauseMenu = holder.parent;
            _gamePauseMenu = pauseMenu != null ? pauseMenu.gameObject : holder.gameObject;

            TMP_Text? best = null;
            foreach (TMP_Text t in holder.GetComponentsInChildren<TMP_Text>(true))
            {
                if (t.text != null && t.text.IndexOf("PAUSE", StringComparison.OrdinalIgnoreCase) >= 0) return t;
                if (best == null || t.fontSize > best.fontSize) best = t;
            }
            return best;
        }

        /// <summary>Neon White's title font ("RIFTON-CAPS-ITALIC"; the C may be Cyrillic, so match "RIFTON").</summary>
        private static TMP_FontAsset? FindRiftonFont()
        {
            TMP_FontAsset? any = null;
            foreach (TMP_FontAsset f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            {
                if (f.name.IndexOf("RIFTON", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (f.name.IndexOf("ITALIC", StringComparison.OrdinalIgnoreCase) >= 0) return f;
                any ??= f;
            }
            return any;
        }
    }
}
