using System;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;

[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

namespace Dartou.DeviceSimulator
{
    // The assembly is restricted to WeChat development players. No scene or SDK dependency.
    internal sealed class WeChatScreenCapture : MonoBehaviour
    {
        [DllImport("__Internal")]
        static extern void DartouCaptureScreenInfo(string json);

        readonly CaptureGesture gesture = new CaptureGesture();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (!Debug.isDebugBuild) return;
            var host = new GameObject("WeChat Screen Capture") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(host);
            host.AddComponent<WeChatScreenCapture>();
        }

        void OnApplicationPause(bool paused) => gesture.Cancel();
        void OnApplicationFocus(bool focused) => gesture.Cancel();

        void Update()
        {
            int count = Input.touchCount;
            if (count != 2)
            {
                gesture.ResetTouches(count);
                return;
            }

            var a = Input.GetTouch(0);
            var b = Input.GetTouch(1);
            if (a.phase == TouchPhase.Canceled || b.phase == TouchPhase.Canceled ||
                a.phase == TouchPhase.Ended || b.phase == TouchPhase.Ended)
            {
                gesture.Cancel();
                return;
            }
            if (!gesture.Hold(a.fingerId, a.position, b.fingerId, b.position,
                    Time.realtimeSinceStartup, Mathf.Min(Screen.width, Screen.height))) return;

            try { DartouCaptureScreenInfo(ScreenSample.Read()); }
            catch (Exception ex) { Debug.LogWarning("未能采集屏幕信息。 " + ex.GetBaseException().Message); }
        }
    }

    // Never consume touches, change multiTouchEnabled or interfere with the game's time scale.
    internal sealed class CaptureGesture
    {
        bool tracking, blocked;
        int first, second;
        Vector2 originA, originB;
        float start;

        internal void Cancel() { tracking = false; blocked = true; }

        internal void ResetTouches(int count)
        {
            if (count == 0) tracking = blocked = false;
            else if (tracking || count > 2) Cancel();
        }

        internal bool Hold(int idA, Vector2 a, int idB, Vector2 b, float time, int shortSide)
        {
            if (blocked) return false;
            if (!tracking)
            {
                tracking = true;
                first = idA;
                second = idB;
                originA = a;
                originB = b;
                start = time;
                return false;
            }
            if (idA == second && idB == first)
            {
                (a, b) = (b, a);
            }
            else if (idA != first || idB != second)
            {
                Cancel();
                return false;
            }
            float tolerance = shortSide * .03f;
            if ((a - originA).sqrMagnitude > tolerance * tolerance ||
                (b - originB).sqrMagnitude > tolerance * tolerance)
            {
                Cancel();
                return false;
            }
            if (time - start < 1.5f) return false;
            Cancel();
            return true;
        }
    }

    [Serializable]
    internal sealed class ScreenSample
    {
        [Serializable]
        public struct Bounds
        {
            public float x, y, width, height;
            internal Bounds(Rect r) { x = r.x; y = r.y; width = r.width; height = r.height; }
        }

        [Serializable]
        public struct Insets
        {
            public float left, top, right, bottom;
            internal Insets(object value)
            {
                var type = value.GetType();
                left = (float)type.GetField("left").GetValue(value);
                top = (float)type.GetField("top").GetValue(value);
                right = (float)type.GetField("right").GetValue(value);
                bottom = (float)type.GetField("bottom").GetValue(value);
            }
        }

        public int width, height;
        public float dpi;
        public string orientation;
        public Bounds safeArea;
        public Bounds[] cutouts;
        public bool hasLayout;
        public Insets realAdaptMargin, adaptMargin;

        internal static string Read()
        {
            var sample = new ScreenSample {
                width = Screen.width, height = Screen.height, dpi = Screen.dpi,
                orientation = Screen.orientation.ToString(), safeArea = new Bounds(Screen.safeArea),
                cutouts = Array.ConvertAll(Screen.cutouts ?? Array.Empty<Rect>(), r => new Bounds(r))
            };
            sample.ReadLayout();
            return JsonUtility.ToJson(sample);
        }

        // Optional project values. Missing/stripped members must not look like measured zeroes.
        void ReadLayout()
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
            try
            {
                var type = Type.GetType("ScreenAdapt, DartouFramework.Runtime");
                if (type == null) return;
                realAdaptMargin = new Insets(type.GetProperty("RealAdaptMargin", flags).GetValue(null));
                adaptMargin = new Insets(type.GetProperty("AdaptMargin", flags).GetValue(null));
                hasLayout = true;
            }
            catch (Exception) { hasLayout = false; }
        }
    }
}
