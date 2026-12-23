using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Window = Dartou.DeviceSimulator.SimulatorWindow;
using Reader = ScreenReader;

// Only copied into a disposable project by run-m0.sh. Never loaded from the UPM package.
[InitializeOnLoad]
public static class M0Probe
{
    const string Key = "Dartou.M0.Stage";
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    static readonly Type Api = typeof(Window).Assembly.GetType("Dartou.DeviceSimulator.PreviewController");
    static readonly Vector2Int[] Sizes = {
        new Vector2Int(1080, 2339), new Vector2Int(1753, 2339), new Vector2Int(1080, 2339),
        new Vector2Int(1080, 2339), new Vector2Int(3366, 2339), new Vector2Int(1080, 2520),
        new Vector2Int(750, 1334), new Vector2Int(1170, 2532), new Vector2Int(1024, 1024),
        new Vector2Int(1920, 1080)
    };
    static int step = -1, previousFrame, stable;
    static double until;
    static Vector2Int baseline;
    static Vector2Int before;
    static Rect original;
    static Window window;
    static bool fastPlay;
    static System.Collections.IEnumerator m1;
    static double resume;

    static M0Probe()
    {
        if (SessionState.GetInt(Key, 0) > 0) Schedule();
    }

    static void Schedule()
    {
        until = EditorApplication.timeSinceStartup + 45;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    public static void Run()
    {
        if (!File.Exists("ProbeOnly.txt")) throw new Exception("Requires an isolated M0 project.");
        Log("START " + Application.unityVersion);
        BeginPass(false);
    }

    static void BeginPass(bool disableReload)
    {
        // EditorSettings here belongs exclusively to the disposable project.
        EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
        EditorSettings.enterPlayModeOptionsEnabled = disableReload;
        fastPlay = disableReload;
        step = -1;
        window = null;
        Log(disableReload ? "DOMAIN RELOAD OFF" : "DOMAIN RELOAD ON");
        SessionState.SetInt(Key, 1);
        EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView")).Focus();
        Schedule();
        EditorApplication.EnterPlaymode();
    }

    static void Log(string line)
    {
        Debug.Log("[M0] " + line);
        File.AppendAllText("M0-results.txt", line + "\n");
    }

    static T Read<T>(string name) => (T)Api.GetProperty(name, Static).GetValue(null);
    static void Call(string name, params object[] args) => Api.GetMethod(name, Static).Invoke(null, args);

    static RectOffset Edges(int n) => n == 3 ? new RectOffset(0, 0, 141, 102) : new RectOffset(7, 13, 96, 48);

    static void ClickPreset(string label)
    {
        var root = window.rootVisualElement;
        foreach (var field in root.Query<IntegerField>().ToList())
        {
            if (field.label == "左") field.value = 7;
            if (field.label == "右") field.value = 13;
        }
        var button = root.Query<Button>().ToList().Find(b => b.text == label);
        if (button == null || !button.enabledInHierarchy || button.worldBound.width <= 0)
            throw new Exception("Preset unavailable: " + label);
        var click = typeof(Clickable).GetMethod("SimulateSingleClick",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        using (var evt = ClickEvent.GetPooled())
            click.Invoke(button.clickable, new object[] { evt, 10 });
    }

    static void Next()
    {
        ++step;
        before = Reader.screen;
        previousFrame = Reader.frames;
        stable = 0;
        until = EditorApplication.timeSinceStartup + 12;
        if (step < 3) ClickPreset(step == 1 ? "平板" : "标准屏");
        else if (step < Sizes.Length) Call("Start", Sizes[step], Edges(step), step != 8);
        else if (step == Sizes.Length) Call("Stop");
        else if (step == Sizes.Length + 1)
        {
            Call("Start", new Vector2Int(640, 960), Edges(0), true);
            Call("Start", Sizes[6], Edges(0), true);
        }
        else if (step == Sizes.Length + 2) window.Close();
        else if (step == Sizes.Length + 3) Call("Start", Sizes[1], Edges(0), true);
        else
        {
            SessionState.SetInt(Key, 2);
            SessionState.SetInt("M0.BaseX", baseline.x);
            SessionState.SetInt("M0.BaseY", baseline.y);
            EditorApplication.ExitPlaymode();
        }
    }

    static void Tick()
    {
        try
        {
            int phase = SessionState.GetInt(Key, 0);
            if (EditorApplication.timeSinceStartup > until)
                throw new Exception($"Timeout phase={phase} step={step}, playing={EditorApplication.isPlaying}, " +
                    $"willPlay={EditorApplication.isPlayingOrWillChangePlaymode}, active={Read<bool>("Active")}, " +
                    $"game={Read<Vector2Int>("Actual")}, baseline={baseline}, {Sample()}");
            if (phase == 2)
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isPlaying) return;
                var size = new Vector2Int(SessionState.GetInt("M0.BaseX", 0), SessionState.GetInt("M0.BaseY", 0));
                if (Read<bool>("Active") || Read<Vector2Int>("Actual") != size) return;
                var manager = typeof(Screen).Assembly.GetType("UnityEngine.ShimManager", true);
                if ((bool)manager.GetMethod("IsScreenShimActive", Static | BindingFlags.Public).Invoke(null, null))
                    throw new Exception("Screen simulation leaked on exit");
                Log("EXIT restored " + size);
                if (EditorSettings.enterPlayModeOptionsEnabled != fastPlay)
                    throw new Exception("Unexpected domain reload during the second run.");
                if (fastPlay) Finish(true);
                else BeginPass(true);
                return;
            }
            EditorApplication.QueuePlayerLoopUpdate();
            if (!EditorApplication.isPlaying || Reader.frames < 10) return;
            if (m1 != null)
            {
                if (EditorApplication.timeSinceStartup < resume) return;
                if (m1.MoveNext()) resume = EditorApplication.timeSinceStartup + (double)m1.Current;
                else
                {
                    m1 = null;
                    Next();
                }
                return;
            }
            if (step == -1)
            {
                if (!window)
                {
                    Window.Open();
                    window = EditorWindow.GetWindow<Window>();
                    previousFrame = Reader.frames;
                    return;
                }
                if (Reader.frames - previousFrame < 5 || Reader.screen != Reader.cameraSize) return;
                baseline = Reader.screen;
                original = Reader.safe;
                Log("BASE " + Sample());
                Next();
                return;
            }
            if (Read<string>("Error") != null) throw new Exception(Read<string>("Error") + " " + Sample());
            if (Reader.frames <= previousFrame) return;
            previousFrame = Reader.frames;
            bool restoring = step == Sizes.Length || step == Sizes.Length + 2;
            if (restoring ? Read<bool>("Active") : !Read<bool>("Ready")) return;
            int i = step < Sizes.Length ? step : (step == Sizes.Length + 3 ? 1 : 6);
            var expected = restoring ? baseline : Sizes[i];
            var e = Edges(i);
            var area = restoring ? original : (i == 8 ? new Rect(0, 0, expected.x, expected.y) :
                new Rect(e.left, e.bottom, expected.x-e.horizontal, expected.y-e.vertical));
            if (Reader.screen != expected || Reader.cameraSize != expected || Reader.device != expected ||
                Reader.safe != area || Reader.deviceSafe != area || (!restoring && Read<Vector2Int>("Rendered") != expected))
            {
                stable = 0;
                return;
            }
            if (++stable < 3) return;
            if (expected != before && Reader.safeAtResize != area)
                throw new Exception($"Stale safe area on resize at {step}: {Reader.safeAtResize}, expected {area}");
            Log($"{step:00} " + (restoring ? "RESTORE " : "MATCH ") + Sample());
            if (step == 3)
            {
                Call("Start", Sizes[3], new RectOffset(900, 900, 0, 0), true);
                if (Read<string>("Error") == null || !Read<bool>("Ready") || Screen.safeArea != area)
                    throw new Exception("Invalid geometry was not rejected cleanly.");
                Log("INVALID rejected, active preview retained");
            }
            if (step == Sizes.Length + 2)
            {
                m1 = M1Probe.Run();
                until = EditorApplication.timeSinceStartup + 60;
                return;
            }
            Next();
        }
        catch (Exception error)
        {
            Log("FAIL " + error);
            Finish(false);
        }
    }

    static string Sample() => $"frame={Reader.frames} screen={Reader.screen} camera={Reader.cameraSize} " +
        $"device={Reader.device} safe={Reader.safe} deviceSafe={Reader.deviceSafe} " +
        (Read<bool>("Active") ? $"rt={Read<Vector2Int>("Rendered")}" : "preview=off");

    static void Finish(bool success)
    {
        EditorApplication.update -= Tick;
        SessionState.EraseInt(Key);
        Call("Stop");
        if (success) Log("PASS");
        EditorApplication.Exit(success ? 0 : 1);
    }
}
