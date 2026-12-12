using UnityEngine;
using UnityEngine.UI;

namespace CurtainCall.Cameras
{
    /// <summary>
    /// Surveillance-feed corner text for the broadcast screen style (Task-231 prototype): blinking REC, camera number and running time.
    /// Drawn on a low-order overlay canvas so the game HUD stays on top. Shows only while <see cref="GameRenderStyle.BroadcastOverlayWanted"/>.
    /// </summary>
    [DisallowMultipleComponent]
    sealed class BroadcastOverlay : MonoBehaviour
    {
        static BroadcastOverlay instance;
        Canvas canvas;
        Text rec, cameraLabel, clock;
        float started;

        internal static void Ensure()
        {
            if (instance) return;
            var host = new GameObject("Broadcast Overlay");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<BroadcastOverlay>();
        }

        internal static void Remove()
        {
            if (!instance) return;
            Destroy(instance.gameObject);
            instance = null;
        }

        void Awake()
        {
            started = Time.unscaledTime;
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -100;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;

            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            rec = Label("REC", font, new Vector2(0, 1), new Vector2(70, -56), TextAnchor.UpperLeft, new Color(1f, .22f, .18f));
            cameraLabel = Label("CAM 03", font, new Vector2(1, 1), new Vector2(-70, -56), TextAnchor.UpperRight, Color.white);
            clock = Label("00:00:00", font, new Vector2(0, 0), new Vector2(70, 56), TextAnchor.LowerLeft, Color.white);
        }

        Text Label(string value, Font font, Vector2 anchor, Vector2 offset, TextAnchor alignment, Color color)
        {
            var go = new GameObject(value, typeof(RectTransform));
            go.transform.SetParent(transform, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = offset;
            rect.sizeDelta = new Vector2(600, 60);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = 34;
            text.alignment = alignment;
            text.color = new Color(color.r, color.g, color.b, .85f);
            text.raycastTarget = false;
            text.text = value;
            go.AddComponent<Shadow>().effectDistance = new Vector2(2, -2);
            return text;
        }

        void Update()
        {
            bool show = GameRenderStyle.BroadcastOverlayWanted && Camera.main;
            if (canvas.enabled != show) canvas.enabled = show;
            if (!show) return;
            float t = Time.unscaledTime - started;
            rec.text = Mathf.Repeat(t, 1.2f) < .7f ? "● REC" : "   REC";
            // One "camera" per loaded space scene.
            int scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex;
            cameraLabel.text = $"CAM {Mathf.Max(scene, 1):00}";
            int seconds = (int)t;
            clock.text = $"LIVE  {seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}";
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }
    }
}
