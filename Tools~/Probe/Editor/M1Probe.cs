using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Window = Dartou.DeviceSimulator.SimulatorWindow;
using Reader = ScreenReader;

// Run through the window in the temporary project. No test references in the package.
internal static class M1Probe
{
    const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    static Type Internal(string name) => typeof(Window).Assembly.GetType("Dartou.DeviceSimulator." + name, true);
    static readonly Type Controller = Internal("PreviewController");
    static T Read<T>(string name) => (T)Controller.GetProperty(name, Static).GetValue(null);
    static Window window;
    static VisualElement Root => window.rootVisualElement;
    static DropdownField Picker => Root.Q<DropdownField>("devices");
    static VisualElement Game => EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView")).rootVisualElement;
    static VisualElement Overlay => Game.Q("dartou-guides");
    static void Log(string result) => File.AppendAllText("M0-results.txt", "M1 " + result + "\n");

    static void Require(bool ok, string reason)
    {
        if (!ok) throw new Exception("M1 " + reason);
    }

    static void Click(string id)
    {
        var button = Root.Q<Button>(id);
        Require(button != null && button.enabledInHierarchy, "button " + id);
        using (var evt = ClickEvent.GetPooled())
            typeof(Clickable).GetMethod("SimulateSingleClick", Instance)
                .Invoke(button.clickable, new object[] {evt, 10});
    }

    static void Select(string id)
    {
        Require(Picker.choices.Contains(id), "missing device " + id);
        Picker.value = id;
    }

    static void Check(int w, int h, Rect area, params Rect[] holes)
    {
        var size = new Vector2Int(w, h);
        Require(Read<bool>("Ready") && Read<Vector2Int>("Rendered") == size &&
            Reader.screen == size && Reader.cameraSize == size && Reader.device == size &&
            Reader.safe == area && Reader.deviceSafe == area && Reader.cutouts.SequenceEqual(holes),
            $"expected {size} {area}, got {Reader.screen} {Reader.safe} holes={Reader.cutouts.Length} " +
            Read<string>("Error"));
        Log($"MATCH {Reader.screen} safe={Reader.safe} cutouts={Reader.cutouts.Length}");
    }

    static void Roundtrip()
    {
        const string sample = @"{""friendlyName"":""Fixture"",""screens"":[{""width"":1080,""height"":2400,
            ""orientations"":[{""orientation"":1,""safeArea"":{""x"":0,""y"":60,""width"":1080,""height"":2240},
            ""cutouts"":[{""x"":510,""y"":2310,""width"":60,""height"":60}]},
            {""orientation"":3,""safeArea"":{""x"":99,""y"":26,""width"":2200,""height"":1054}}]}]}";
        var file = Internal("DeviceFile");
        var parse = file.GetMethod("Parse", Static);
        var encode = file.GetMethod("Encode", Static);
        string Encode(object value) => (string)encode.Invoke(null, new[] {value});
        object Parse(string data, bool unity) => parse.Invoke(null, new object[] { data, unity });
        if (Directory.Exists("DeviceFiles"))
        {
            var inputs = Directory.GetFiles("DeviceFiles", "*.device");
            int screens = 0, rotations = 0;
            foreach (string path in inputs)
            {
                var records = (Array)Parse(File.ReadAllText(path), true);
                foreach (var entry in records)
                {
                    if (entry.GetType().GetProperty("Alternate", Instance).GetValue(entry) != null)
                        ++rotations;
                    ++screens;
                }
                var encoded = Encode(records);
                Require(Encode(Parse(encoded, false)) == encoded, "roundtrip " + Path.GetFileName(path));
            }
            Log($"FILES {inputs.Length} .device files, {screens} screens, {rotations} alternate layouts, all roundtrips OK");
        }
        var fixture = Parse(sample, true);
        WeixinPreviewProbe.Run(Parse, Encode);
        var saved = Encode(fixture);
        Require(Encode(Parse(saved, false)) == saved, "orientation JSON roundtrip");
        string builtins = AssetDatabase.LoadAssetAtPath<TextAsset>(
            "Packages/com.dartou.device-simulator/Editor/Devices.json").text;
        var all = Parse(builtins, false);
        var json = Encode(all);
        Require(Encode(Parse(json, false)) == json, "library JSON roundtrip");
        foreach (string bad in new[] { "{}", "{\"version\":2,\"devices\":[]}",
            "{\"version\":1,\"devices\":[{\"name\":\"bad\",\"screen\":{\"width\":64,\"height\":128,\"left\":64}}]}",
            "{\"version\":1,\"devices\":[{\"name\":\"bad\",\"screen\":{\"width\":64,\"height\":128,\"capsule\":{\"x\":50,\"y\":10,\"width\":32,\"height\":10}}}]}" })
        {
            try { Parse(bad, false); throw new Exception("accepted invalid profile"); }
            catch (TargetInvocationException e) when (e.InnerException is InvalidDataException) { }
        }
        var library = typeof(Window).GetField("library", Instance).GetValue(window);
        var preset = ((Array)fixture).GetValue(0);
        var add = library.GetType().GetMethod("Add", Instance);
        add.Invoke(library, new[] {preset});
        var second = add.Invoke(library, new[] {((Array)Parse(saved, false)).GetValue(0)});
        Require((string)second.GetType().GetField("name").GetValue(second) == "Fixture (2)", "duplicate");
        typeof(Window).GetMethod("SelectCustom", Instance).Invoke(window, new[] {preset});
        Log("JSON roundtrip, .device, duplicate name and four invalid inputs OK");
    }

    static void CheckCapsule(Rect pixels)
    {
        var frame = Overlay.Q("render-area").worldBound;
        var slot = Overlay.Q("menu-button");
        Require(slot != null && slot.pickingMode == PickingMode.Ignore &&
            slot.Query().ToList().All(e => e.pickingMode == PickingMode.Ignore), "capsule intercepts input");
        float sx = frame.width / Reader.screen.x, sy = frame.height / Reader.screen.y;
        var expected = new Rect(frame.x + pixels.x * sx, frame.yMax - pixels.yMax * sy,
            pixels.width * sx, pixels.height * sy);
        var body = slot.Q("capsule-body").worldBound;
        Require(Vector2.Distance(expected.min, body.min) < 2 && Vector2.Distance(expected.max, body.max) < 2,
            $"capsule bounds {body}, expected {expected}");
        var dots = slot.Query("menu-dot").ToList();
        var ring = slot.Q("close-ring").worldBound;
        var center = slot.Q("close-dot").worldBound;
        Require(dots.Count == 3 && ring.width > center.width && center.width > 0 &&
            Mathf.Abs(ring.width - ring.height) < 1 && Vector2.Distance(ring.center, center.center) < 1 &&
            Vector2.Distance(slot.Q("capsule-divider").worldBound.center, body.center) < 1, "capsule artwork");
        bool vertical = pixels.height > pixels.width;
        Require(vertical ? dots.All(d => d.worldBound.yMin > body.center.y) && ring.yMax < body.center.y :
            dots.All(d => d.worldBound.xMax < body.center.x) && ring.xMin > body.center.x, "capsule orientation");
        var hit = slot.panel.Pick(ring.center);
        Require(hit == null || (hit != slot && !slot.Contains(hit)), "capsule picked");
        Log($"CAPSULE {pixels} -> {body}, ring={ring}, picking=ignore");
    }

    static IEnumerator ImportCapture()
    {
        // Deliberately supply conflicting runtime ratios and layout values from the old format.
        const string legacy = @"{""captureVersion"":1,""source"":""wechat-minigame"",
            ""device"":{""brand"":""Apple"",""model"":""iPhone X"",""platform"":""ios"",""system"":""iOS""},
            ""wechat"":{""screenWidth"":375,""screenHeight"":812,""pixelRatio"":3,
                ""safeArea"":{""left"":0,""top"":44,""right"":375,""bottom"":778},
                ""menuButton"":{""left"":281,""top"":48,""right"":368,""bottom"":80}},
            ""runtime"":{""devicePixelRatio"":2.3},""unity"":{""width"":863,""height"":1868,""dpi"":458,
                ""cutouts"":[{""x"":100,""y"":1800,""width"":20,""height"":40}],""adaptMargin"":{""bottom"":38}}}";
        string json = File.Exists("Capture.json") ? File.ReadAllText("Capture.json") : legacy;
        var import = typeof(Window).GetMethod("ImportJson", Instance);
        void Import(string data) => import.Invoke(window, new object[] { data, false });
        var file = Internal("DeviceFile");
        string RoundTrip(string data)
        {
            var presets = file.GetMethod("Parse", Static).Invoke(null, new object[] { data, false });
            return (string)file.GetMethod("Encode", Static).Invoke(null, new[] { presets });
        }
        Require(Root.Q<Button>("import-clipboard").worldBound.width > 0, "clipboard button");
        Require(RoundTrip(legacy) == RoundTrip(json), "old capture should match new clipboard JSON");
        Require(RoundTrip(RoundTrip(json)) == RoundTrip(json), "capture JSON roundtrip");
        Root.Q<TextField>("search").value = "does-not-match";
        Import("  " + json + "\n");
        yield return .45;
        Check(1125, 2436, new Rect(0,102,1125,2202), new Rect(130,2347,26,52));
        CheckCapsule(new Rect(843,2196,261,96));
        Require(Picker.value == "自定义/Apple iPhone X" && Reader.dpi == 458,
            "capture identity, menu and dpi");
        var selected = typeof(Window).GetProperty("Selected", Instance);
        object Field(object obj, string key) => obj.GetType().GetField(key).GetValue(obj);
        var screen = Field(selected.GetValue(window), "screen");
        var capsule = Field(screen, "capsule");
        Require((float)Field(screen, "iosScale") == 3 && (float)Field(capsule,"y") == 2196, "scale or capsule origin");
        Import(legacy);
        yield return .35;
        Require(Picker.value == "自定义/Apple iPhone X (2)", "capture duplicate");
        int count = Picker.choices.Count;
        foreach (var invalid in new[] { "", "{", "[]", legacy.Replace("778", "900"),
            "{\"version\":1,\"devices\":[{\"name\":\"one\",\"screen\":{\"width\":100,\"height\":200}},{}]}" })
        {
            try { Import(invalid); throw new Exception("invalid capture accepted"); }
            catch (TargetInvocationException e) when (e.InnerException is InvalidDataException) { }
            Require(Picker.choices.Count == count && Picker.value == "自定义/Apple iPhone X (2)", "partial import");
        }
        window.Close();
        yield return .25;
        Window.Open();
        window = EditorWindow.GetWindow<Window>();
        yield return .35;
        Require(!Read<bool>("Active") && Picker.value == "自定义/Apple iPhone X (2)", "capture persistence");
        Select("自定义/Apple iPhone X");
        yield return .45;
        Check(1125, 2436, new Rect(0,102,1125,2202), new Rect(130,2347,26,52));
        var identity = Field(selected.GetValue(window), "device");
        Require((float)Field(identity, "pixelRatio") == 3 && (string)Field(identity, "model") == "iPhone X",
            "capture metadata persistence");
        Log("PASS capture import, old JSON, geometry, invalid inputs, duplicate and reopen. JS fixture=" +
            File.Exists("Capture.json"));
    }

    internal static IEnumerator Run()
    {
        Window.Open();
        window = EditorWindow.GetWindow<Window>();
        yield return 0.3;
        var all = Picker.choices.ToArray();
        int count = all.Count(s => s.StartsWith("Unity"));
        Log($"PRESETS built-in={all.Count(s => s.StartsWith("内置/"))} Unity={count}");
        Require(count > 0 && all.Length >= 15, "editor device library unavailable");
        Require(Root.Q<Button>("rotate").worldBound.width > 0, "window layout");
        var official = all.Where(s => s.StartsWith("Unity")).ToList();
        Log("Unity choices " + string.Join(", ", official));
        var real = official.Find(s => s.Contains("iPhone X")) ?? official[0];
        Select(real);
        yield return .4;
        Require(Read<bool>("Ready"), "Unity profile " + real + " " + Read<string>("Error"));
        Log($"UNITY {real} {Reader.screen} safe={Reader.safe} dpi={Reader.dpi}");
        Require(Reader.dpi > 0, "expected device DPI");
        if (real.Contains("iPhone X")) Require(Reader.safe.y > 0, "Unity device geometry missing");
        Root.Q<TextField>("search").value = "no-match-fixture";
        Require(Picker.choices.Count == 0 && !Picker.enabledInHierarchy, "empty search");
        Click("clear-search");
        Select("内置/双挖孔");
        yield return .35;
        Check(1080, 2400, new Rect(0, 64, 1080, 2228), new Rect(48, 2316, 60, 60), new Rect(123, 2316, 60, 60));
        var clip = Overlay;
        var frame = clip.Q("render-area");
        var safe = clip.Q("safe-area");
        Require(clip.panel != null && frame.worldBound.width > 0 && safe.worldBound.height > 0 &&
                clip.Query("cutout").ToList().Count == 2, "overlay missing");
        Require(clip.Q("menu-button") == null, "unexpected capsule without menu data");
        Require(clip.pickingMode == PickingMode.Ignore && clip.Query().ToList().All(e => e.pickingMode == PickingMode.Ignore),
            "overlay picking");
        Require(Math.Abs(safe.worldBound.y - frame.worldBound.y - 108 * frame.worldBound.height / 2400) < 2, "overlay top margin");
        Log($"OVERLAY viewport={clip.worldBound} image={frame.worldBound} safe={safe.worldBound} picking=ignore");
        Click("rotate");
        yield return .3;
        Check(2400, 1080, new Rect(108, 0, 2228, 1080), new Rect(24, 48, 60, 60), new Rect(24, 123, 60, 60));
        Click("rotate");
        yield return .3;
        Check(1080, 2400, new Rect(0, 64, 1080, 2228), new Rect(48, 2316, 60, 60), new Rect(123, 2316, 60, 60));
        var slider = Root.Q<Slider>("ratio");
        for (int n = 10; n <= 23; n++) slider.value = n / 10f;
        slider.value = 2;
        yield return .45;
        Check(1080, 2160, new Rect(0, 58, 1080, 2005), new Rect(48, 2084, 60, 54), new Rect(123, 2084, 60, 54));
        slider.value = 2400f / 1080;
        yield return .4;
        Check(1080, 2400, new Rect(0,64,1080,2228), new Rect(48,2316,60,60), new Rect(123,2316,60,60));
        Root.Q<TextField>("search").value = "胶囊";
        Require(Picker.choices.Count == 1, "search");
        Click("next");
        yield return .3;
        Check(1080, 2339, new Rect(0,48,1080,2195));
        CheckCapsule(new Rect(798,2131,255,96));
        Click("rotate");
        yield return .3;
        Check(2339,1080,new Rect(96,0,2195,1080));
        CheckCapsule(new Rect(112,798,96,255));
        Click("rotate");
        yield return .3;
        CheckCapsule(new Rect(798,2131,255,96));
        Root.Q<Toggle>("guides").value = false;
        Require(Overlay == null && Read<bool>("Ready"), "toggle overlay");
        Root.Q<Toggle>("guides").value = true;
        Click("clear-search");
        var advanced = Root.Query<Foldout>().ToList()[0];
        advanced.value = true;
        Click("add-cutout");
        Click("apply");
        yield return .3;
        Check(1080,2339,new Rect(0,48,1080,2195),new Rect(360,2291,360,48));
        Click("remove-region");
        Click("apply");
        yield return .3;
        Require(Reader.cutouts.Length == 0 && Overlay.Q("menu-button") != null, "remove custom cutout");
        advanced.value = false;
        Roundtrip();
        yield return .35;
        Check(1080, 2400, new Rect(0,60,1080,2240), new Rect(510,2310,60,60));
        Click("rotate");
        yield return .3;
        Check(2400,1080,new Rect(99,26,2200,1054));
        Click("rotate");
        yield return .3;
        Root.Q<TextField>("custom-name").value = "M1 preview";
        Click("save-new");
        Click("favorite");
        Root.Q<Toggle>("favorites-only").value = true;
        Require(Picker.choices.SequenceEqual(new[] {"自定义/M1 preview"}), "favorite filter");
        window.Close();
        yield return .3;
        Require(!Read<bool>("Active") && Overlay == null, "close cleanup");
        Window.Open();
        window = EditorWindow.GetWindow<Window>();
        yield return .35;
        Require(!Read<bool>("Active") && Picker.value == "自定义/M1 preview" &&
            Root.Q<Button>("favorite").text == "已收藏", "persisted preset, inactive after reopen");
        Click("apply");
        yield return .3;
        Check(1080,2400,new Rect(0,60,1080,2240),new Rect(510,2310,60,60));
        Click("rotate");
        yield return .3;
        Check(2400,1080,new Rect(99,26,2200,1054));
        Root.Q<Slider>("ratio").value = 1.6f;
        Click("restore");
        yield return .4;
        Require(!Read<bool>("Active") && Overlay == null, "late slider after restore");
        var capture = ImportCapture();
        while (capture.MoveNext()) yield return capture.Current;
        window.Close();
        yield return .25;
        Require(!UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty, "scene modified");
        Log("PASS search, controls, rotate, slider, overlay, favorites, reopen, restore, clean scene");
        EditorPrefs.DeleteKey("Dartou.DeviceSimulator.v1." + Application.dataPath);
    }
}
