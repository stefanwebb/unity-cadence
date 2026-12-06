// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Sound;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Sonority.Demos
{
    /// <summary>
    /// The frame every demo scene shares: makes sure a configured SoundManager and an EventSystem exist,
    /// builds the UI Toolkit layout (header with back button and title, left/right columns, footer with key
    /// hints), plays UI sounds, runs the audio analyser and handles Esc (back to the hub) and Tab (hide panels).
    /// Scene controllers call <see cref="EnsureBuilt"/> and add their panels to <see cref="Left"/>,
    /// <see cref="Right"/>, <see cref="Center"/> and <see cref="Footer"/>.
    /// </summary>
    [DefaultExecutionOrder(-2000)]
    [RequireComponent(typeof(UIDocument))]
    public sealed class DemoShell : MonoBehaviour
    {
        [SerializeField] private DemoAssets assets;
        [SerializeField] private bool isHub;
        [SerializeField] private string titleOverride;

        private static DemoShell s_current;
        private UIDocument _doc;
        private bool _built;
        private Label _voicesChip;
        private VisualElement _toastLayer;
        private float _toastTimer;
        private Label _toast;
        private bool _panelsHidden;

        /// <summary>The shell of the active scene (or null).</summary>
        public static DemoShell Current => s_current;

        /// <summary>Shared demo assets.</summary>
        public DemoAssets Assets => assets;

        /// <summary>The UI root (full screen).</summary>
        public VisualElement Root { get; private set; }
        /// <summary>Header (chips can be added to <see cref="HeaderChips"/>).</summary>
        public VisualElement Header { get; private set; }
        /// <summary>Right side of the header for status chips.</summary>
        public VisualElement HeaderChips { get; private set; }
        /// <summary>Left column.</summary>
        public VisualElement Left { get; private set; }
        /// <summary>Centre area (between columns; transparent so the 3D view shows through).</summary>
        public VisualElement Center { get; private set; }
        /// <summary>Right column.</summary>
        public VisualElement Right { get; private set; }
        /// <summary>Footer row for key hints.</summary>
        public VisualElement Footer { get; private set; }
        /// <summary>The body row containing the columns.</summary>
        public VisualElement Body { get; private set; }

        /// <summary>The catalog entry of this scene (null for the hub).</summary>
        public DemoInfo Info { get; private set; }

        private void Awake()
        {
            s_current = this;
            _doc = GetComponent<UIDocument>();
            if (_doc.panelSettings == null && assets != null) _doc.panelSettings = assets.panelSettings;
            if (assets != null) DemoMaterials.Init(assets.litTemplate);
            EnsureAudio(assets);
            EnsureEventSystem();
        }

        private void OnDestroy()
        {
            if (s_current == this) s_current = null;
        }

        /// <summary>Instantiates the configured SoundManager prefab if no manager exists yet.</summary>
        public static void EnsureAudio(DemoAssets assets)
        {
            if (!Application.isPlaying || SoundManager.HasInstance) return;
            if (assets != null && assets.soundManagerPrefab != null)
            {
                var go = Instantiate(assets.soundManagerPrefab);
                go.name = "Sonority Sound Manager";
            }
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<InputSystemUIInputModule>();
        }

        private void Start() => EnsureBuilt();

        /// <summary>Builds the layout once (safe to call from any Start).</summary>
        public void EnsureBuilt()
        {
            if (_built) return;
            _built = true;
            if (_doc == null) _doc = GetComponent<UIDocument>();
            Root = _doc.rootVisualElement;
            Root.Clear();
            Root.AddToClassList("sd-root");
            Root.pickingMode = PickingMode.Ignore;

            var sceneName = gameObject.scene.name;
            Info = DemoCatalog.Find(sceneName);

            Header = DemoUI.Box("sd-header");
            if (!isHub)
            {
                var back = DemoUI.Button("←  Hub", GoToHub, "sd-back");
                back.tooltip = "Back to the demo hub (Esc)";
                Header.Add(back);
            }
            var titles = DemoUI.Box("sd-header__titles");
            titles.Add(DemoUI.Text("SONORITY SOUND SYSTEM", "sd-brand"));
            titles.Add(DemoUI.Text(!string.IsNullOrEmpty(titleOverride) ? titleOverride : Info != null ? Info.Title : sceneName, "sd-title"));
            if (Info != null) titles.Add(DemoUI.Text(Info.Tagline, "sd-subtitle"));
            Header.Add(titles);
            HeaderChips = DemoUI.Row();
            Header.Add(HeaderChips);
            _voicesChip = DemoUI.Text("Voices 0", "sd-chip");
            _voicesChip.tooltip = "SoundManager voices in use / pool size";
            HeaderChips.Add(_voicesChip);
            Root.Add(Header);

            Body = DemoUI.NoPick(DemoUI.Box("sd-body"));
            Left = DemoUI.NoPick(DemoUI.Box("sd-column"));
            Center = DemoUI.NoPick(DemoUI.Box("sd-center"));
            Right = DemoUI.NoPick(DemoUI.Box("sd-column"));
            Body.Add(Left);
            Body.Add(Center);
            Body.Add(Right);
            Body.style.flexGrow = 1;
            Root.Add(Body);

            Footer = DemoUI.Box("sd-footer");
            if (!isHub)
            {
                Footer.Add(DemoUI.Key("Esc", "Back to hub"));
                Footer.Add(DemoUI.Key("Tab", "Hide / show panels"));
            }
            Root.Add(Footer);

            _toastLayer = DemoUI.NoPick(DemoUI.Box());
            _toastLayer.style.position = Position.Absolute;
            _toastLayer.style.left = 0;
            _toastLayer.style.right = 0;
            _toastLayer.style.top = 80;
            _toastLayer.style.alignItems = Align.Center;
            _toast = DemoUI.NoPick(DemoUI.Text("", "sd-toast"));
            _toast.style.position = Position.Relative;
            _toast.style.display = DisplayStyle.None;
            _toastLayer.Add(_toast);
            Root.Add(_toastLayer);
        }

        /// <summary>Shows a short message under the header.</summary>
        public void Toast(string text, Color? color = null, float seconds = 2.2f)
        {
            EnsureBuilt();
            _toast.text = text;
            _toast.style.backgroundColor = color ?? new Color(1f, 0.71f, 0.28f, 0.95f);
            _toast.style.display = DisplayStyle.Flex;
            _toastTimer = seconds;
        }

        /// <summary>True if the mouse is over an interactive UI element.</summary>
        public bool IsPointerOverUI()
        {
            var mouse = Mouse.current;
            if (mouse == null || Root == null || Root.panel == null) return false;
            var p = mouse.position.ReadValue();
            var panelPos = RuntimePanelUtils.ScreenToPanel(Root.panel, new Vector2(p.x, Screen.height - p.y));
            var picked = Root.panel.Pick(panelPos);
            return picked != null && picked != Root;
        }

        private void Update()
        {
            AudioAnalyzer.Tick();

            if (_voicesChip != null && SoundManager.HasInstance)
            {
                var m = SoundManager.Instance;
                _voicesChip.text = "Voices " + m.ActiveVoiceCount + " / " + m.MaxVoices;
            }

            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.unscaledDeltaTime;
                if (_toastTimer <= 0f && _toast != null) _toast.style.display = DisplayStyle.None;
            }

            var kb = Keyboard.current;
            if (kb == null) return;
            if (!isHub && kb.escapeKey.wasPressedThisFrame) GoToHub();
            if (!isHub && kb.tabKey.wasPressedThisFrame) SetPanelsHidden(!_panelsHidden);
        }

        /// <summary>Hides or shows the side columns.</summary>
        public void SetPanelsHidden(bool hidden)
        {
            _panelsHidden = hidden;
            if (Left != null) Left.style.display = hidden ? DisplayStyle.None : DisplayStyle.Flex;
            if (Right != null) Right.style.display = hidden ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>Loads the hub scene.</summary>
        public void GoToHub() => LoadScene(DemoCatalog.HubScene);

        /// <summary>Stops sounds and loads a scene by name.</summary>
        public static void LoadScene(string sceneName)
        {
            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogWarning("[Sonority] Scene '" + sceneName + "' is not in the build settings. Run Tools > Sonority > Rebuild Demo Scenes.");
                return;
            }
            if (SoundManager.HasInstance) SoundManager.Instance.StopAll(0.1f);
            foreach (var bus in SoundBus.All) if (bus != null) bus.ReleaseDuck();
            SceneManager.LoadScene(sceneName);
        }

        /// <summary>Plays the UI click sound.</summary>
        public static void PlayClick()
        {
            var a = s_current != null ? s_current.assets : null;
            if (a != null && a.uiClick != null && SoundManager.HasInstance) SoundManager.Instance.PlayUI(a.uiClick);
        }

        /// <summary>Plays the UI hover sound.</summary>
        public static void PlayHover()
        {
            var a = s_current != null ? s_current.assets : null;
            if (a != null && a.uiHover != null && SoundManager.HasInstance) SoundManager.Instance.PlayUI(a.uiHover, 0.5f);
        }

        /// <summary>Plays the UI confirm sound.</summary>
        public static void PlayConfirm()
        {
            var a = s_current != null ? s_current.assets : null;
            if (a != null && a.uiConfirm != null && SoundManager.HasInstance) SoundManager.Instance.PlayUI(a.uiConfirm);
        }
    }
}
