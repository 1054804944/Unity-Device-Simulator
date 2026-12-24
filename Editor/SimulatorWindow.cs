using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Dartou.DeviceSimulator
{
    public sealed class SimulatorWindow : EditorWindow
    {
        DeviceLibrary library;
        DeviceSettings Settings => library.Settings;
        DevicePreset Selected => library.Find(Settings.selection);
        DeviceProfile draft, ratioBase;
        List<DevicePreset> matches;
        DropdownField picker;
        TextField search, customName;
        Toggle favoritesOnly, simulate, guides;
        Button previous, next, favorite, restore, delete, update;
        IntegerField widthInput, heightInput, top, bottom, left, right;
        FloatField dpi, iosScale;
        Slider ratio;
        Label count, source, ratioText, status, readout, area, notice, layoutStatus, mode;
        VisualElement edges;
        RegionFields regions;
        bool landscape, edited, pending, dirty, syncing;
        double nextApply;
        string message;

        [MenuItem("Window/Dartou/Device Simulator")]
        public static void Open()
        {
            var window = GetWindow<SimulatorWindow>();
            window.titleContent = new GUIContent("Device Simulator");
            window.minSize = new Vector2(350, 430);
            window.Show();
        }

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();
            var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(
                "Packages/com.dartou.device-simulator/Editor/SimulatorWindow.uss");
            if (sheet != null && !root.styleSheets.Contains(sheet)) root.styleSheets.Add(sheet);
            root.AddToClassList("simulator");
            root.EnableInClassList("light", !EditorGUIUtility.isProSkin);
            library = new DeviceLibrary();
            if (Selected == null) Settings.selection = library.All[0].Id;
            draft = (Settings.draft ?? Selected.screen).Copy();
            if (Settings.legacyDraft) draft.iosScale = Selected.screen.iosScale;
            edited = Settings.edited;
            landscape = draft.Landscape || (draft.width == draft.height && Settings.landscape);

            Remember();
            var scroll = new ScrollView();
            root.Add(scroll);
            var body = scroll.contentContainer;
            body.AddToClassList("body");
            BuildCatalog(body);
            BuildScreen(body);
            BuildMargins(body);
            BuildStorage(body);
            BuildFooter(root);
            customName.SetValueWithoutNotify(Selected.name);
            Filter();
            SyncFields();
            Refresh();
            body.schedule.Execute(Refresh).Every(80);
            EditorApplication.playModeStateChanged -= OnPlayState;
            EditorApplication.playModeStateChanged += OnPlayState;
        }

        void BuildCatalog(VisualElement body)
        {
            var title = Row(body);
            title.Add(Text("设备库", "heading"));
            title.Add(count = Text("", "hint"));
            ActionButton(title, "从剪贴板导入", () => ImportJson(EditorGUIUtility.systemCopyBuffer, false),
                "import-clipboard").tooltip = "导入复制的微信设备参数或设备库 JSON，保存到本项目的自定义设备。";
            favoritesOnly = new Toggle("只看收藏") { name = "favorites-only" };
            favoritesOnly.RegisterValueChangedCallback(_ => Filter());
            title.Add(favoritesOnly);

            var filter = Row(body);
            search = new TextField("搜索") { name = "search", tooltip = "输入型号、来源或尺寸，例如 1080x2339" };
            search.RegisterValueChangedCallback(_ => Filter());
            filter.Add(search);
            ActionButton(filter, "清空", () => search.value = "", "clear-search");
            var navigation = Row(body);
            previous = ActionButton(navigation, "‹", () => Move(-1), "previous");
            picker = new DropdownField { name = "devices" };
            picker.RegisterValueChangedCallback(e =>
            {
                int i = matches.FindIndex(p => p.Id == e.newValue);
                if (i >= 0) Select(matches[i]);
            });
            navigation.Add(picker);
            next = ActionButton(navigation, "›", () => Move(1), "next");
            favorite = ActionButton(navigation, "收藏", ToggleFavorite, "favorite");
            var origin = Row(body);
            origin.Add(source = Text("", "hint"));
            ActionButton(origin, "重置参数", () => Select(Selected), "reset-profile");
            if (!string.IsNullOrEmpty(library.Warning)) body.Add(Text(library.Warning, "warning"));
        }

        void BuildScreen(VisualElement body)
        {
            body.Add(Text("屏幕尺寸  /  px", "heading"));
            var presets = Row(body);
            foreach (var item in library.All.Take(4))
                ActionButton(presets, item.name, () => QuickSize(item.screen)).tooltip =
                    Size(item.screen.Size) + "，保留当前四边内缩";
            var size = Row(body);
            widthInput = Number(size, "宽", v => draft.width = v);
            heightInput = Number(size, "高", v => draft.height = v);
            ActionButton(size, "旋转", Rotate, "rotate");
            var sliderRow = Row(body);
            ratio = new Slider("长短比", 1, 3.2f) { name = "ratio" };
            ratio.RegisterValueChangedCallback(e =>
            {
                if (!syncing) Guard(() => Slide(e.newValue));
            });
            sliderRow.Add(ratio);
            sliderRow.Add(ratioText = Text("", "ratio-text"));
        }

        void BuildMargins(VisualElement body)
        {
            var row = Row(body);
            simulate = new Toggle("模拟安全区与遮挡") { name = "simulate" };
            simulate.RegisterValueChangedCallback(e =>
            {
                draft.simulate = e.newValue;
                edges.SetEnabled(draft.simulate);
                MarkEdited();
            });
            row.Add(simulate);
            guides = new Toggle("显示标记") { name = "guides", value = Settings.showGuides };
            guides.RegisterValueChangedCallback(e => Guard(() =>
            {
                Settings.showGuides = e.newValue;
                PreviewController.SetGuides(e.newValue);
            }));
            row.Add(guides);
            if (DartouLayoutPreview.Detected)
            {
                var layout = new Toggle("联动 Dartou 游戏布局（微信）") {
                    name = "dartou-layout", value = !Settings.disableDartouLayout,
                    tooltip = "Play 模式下向微信布局传递安全区边距。胶囊仅作标记，插件不会自动移动控件避让胶囊或挖孔。关闭后恢复平台原始边距。"
                };
                layout.SetEnabled(DartouLayoutPreview.Available);
                var correct = new Toggle("微信 iOS 布局修正") {
                    name = "wechat-correction", value = !Settings.rawDartouMargins,
                    tooltip = "iOS 设备使用项目的渲染倍率和微信边距算法。关闭可对照原始安全区。绿色为设备边界，橙色为微信布局边界。"
                };
                correct.SetEnabled(layout.value && DartouLayoutPreview.Available);
                PreviewController.SetDartouLayout(layout.value, correct.value);
                layout.RegisterValueChangedCallback(e => Guard(() =>
                {
                    Settings.disableDartouLayout = !e.newValue;
                    correct.SetEnabled(e.newValue && DartouLayoutPreview.Available);
                    PreviewController.SetDartouLayout(e.newValue, correct.value);
                }));
                correct.RegisterValueChangedCallback(e => Guard(() =>
                {
                    Settings.rawDartouMargins = !e.newValue;
                    PreviewController.SetDartouLayout(layout.value, e.newValue);
                }));
                body.Add(layout);
                body.Add(correct);
            }
            edges = new VisualElement();
            body.Add(edges);
            var vertical = Row(edges);
            top = Number(vertical, "上", v => draft.top = v);
            bottom = Number(vertical, "下", v => draft.bottom = v);
            var horizontal = Row(edges);
            left = Number(horizontal, "左", v => draft.left = v);
            right = Number(horizontal, "右", v => draft.right = v);

            var advanced = new Foldout { text = "局部遮挡、胶囊和 DPI", value = false };
            body.Add(advanced);
            dpi = new FloatField("DPI") { tooltip = "0 沿用编辑器值" };
            dpi.RegisterValueChangedCallback(e => { draft.dpi = e.newValue; MarkEdited(); });
            advanced.Add(dpi);
            if (DartouLayoutPreview.Detected)
            {
                iosScale = new FloatField("iOS 屏幕倍率") {
                    name = "ios-scale", tooltip = "每个逻辑点对应的设备像素数。iPhone X 为 3。未识别的设备默认 0，沿用原始安全区。"
                };
                iosScale.RegisterValueChangedCallback(e => { draft.iosScale = e.newValue; MarkEdited(); });
                advanced.Add(iosScale);
            }
            regions = new RegionFields(advanced, MarkEdited);
        }

        void BuildStorage(VisualElement parent)
        {
            var storage = new Foldout { text = "自定义设备与导入导出", value = false };
            parent.Add(storage);
            customName = new TextField("名称") { maxLength = 80, name = "custom-name" };
            storage.Add(customName);
            var save = Row(storage);
            ActionButton(save, "另存为", SaveNew, "save-new");
            update = ActionButton(save, "更新", UpdateCustom, "update-custom");
            delete = ActionButton(save, "删除", DeleteCustom, "delete-custom");
            var files = Row(storage);
            ActionButton(files, "导入文件", Import);
            ActionButton(files, "导出当前", () => Export(false));
            ActionButton(files, "导出自定义库", () => Export(true));
        }

        void BuildFooter(VisualElement root)
        {
            var footer = new VisualElement();
            footer.AddToClassList("footer");
            root.Add(footer);
            footer.Add(status = Text("", "heading"));
            footer.Add(readout = Text("", "value"));
            footer.Add(area = Text("", "hint"));
            if (DartouLayoutPreview.Detected)
            {
                footer.Add(mode = Text("", "hint"));
                footer.Add(layoutStatus = Text("", DartouLayoutPreview.Available ? "value" : "warning"));
            }
            footer.Add(notice = Text("", "warning"));
            var row = Row(footer);
            ActionButton(row, "应用模拟", Apply, "apply");
            restore = ActionButton(row, "恢复原设置", Stop, "restore");
        }

        static Label Text(string text, string style)
        {
            var label = new Label(text) { enableRichText = false };
            label.AddToClassList(style);
            return label;
        }

        internal static VisualElement Row(VisualElement parent)
        {
            var row = new VisualElement();
            row.AddToClassList("row");
            parent.Add(row);
            return row;
        }

        Button ActionButton(VisualElement parent, string text, Action action, string id = "")
        {
            var button = new Button(() => Guard(action)) { text = text, name = id };
            parent.Add(button);
            return button;
        }

        void Guard(Action action)
        {
            message = null;
            try { action(); }
            catch (Exception ex) { message = ex.GetBaseException().Message; }
            Refresh();
        }

        IntegerField Number(VisualElement parent, string text, Action<int> set)
        {
            var field = new IntegerField(text);
            field.RegisterValueChangedCallback(e => { set(e.newValue); MarkEdited(); });
            parent.Add(field);
            return field;
        }

        void MarkEdited()
        {
            edited = dirty = true;
            pending = false;
            ratioBase = null;
            message = null;
            if (draft.width != draft.height) landscape = draft.Landscape;
            SyncRatio();
        }

        void SyncFields()
        {
            widthInput.SetValueWithoutNotify(draft.width);
            heightInput.SetValueWithoutNotify(draft.height);
            left.SetValueWithoutNotify(draft.left);
            right.SetValueWithoutNotify(draft.right);
            top.SetValueWithoutNotify(draft.top);
            bottom.SetValueWithoutNotify(draft.bottom);
            simulate.SetValueWithoutNotify(draft.simulate);
            edges.SetEnabled(draft.simulate);
            dpi.SetValueWithoutNotify(draft.dpi);
            iosScale?.SetValueWithoutNotify(draft.iosScale);
            regions.Bind(draft);
            SyncRatio();
        }

        void SyncRatio()
        {
            int shortEdge = Math.Min(draft.width, draft.height);
            float limit = Mathf.Min(4096f / Math.Max(1, shortEdge), Mathf.Max(3.2f, draft.Ratio));
            ratio.SetEnabled(shortEdge >= 64 && limit > 1);
            // Changing the range can clamp the thumb and emit another value change.
            syncing = true;
            try
            {
                ratio.highValue = Mathf.Max(1.001f, limit);
                ratio.SetValueWithoutNotify(draft.Ratio);
            }
            finally { syncing = false; }
            ratioText.text = $"{draft.Ratio:0.000} ∶ 1";
        }

        void Filter()
        {
            matches = library.Filter(search.value ?? "", favoritesOnly.value);
            count.text = $"{matches.Count} / {library.All.Count}";
            picker.choices = matches.Select(p => p.Id).ToList();
            picker.SetValueWithoutNotify(matches.Contains(Selected) ? Selected.Id :
                (matches.Count == 0 ? "没有匹配设备" : "选择设备"));
            picker.SetEnabled(matches.Count > 0);
            previous.SetEnabled(matches.Count > 0);
            next.SetEnabled(matches.Count > 0);
            var info = Selected.device;
            source.tooltip = info != null && info.pixelRatio > 0
                ? $"{info.brand} {info.model}  ·  {info.system}  ·  {info.pixelRatio:0.###}×" : "";
            favorite.text = Settings.favorites.Contains(Selected.Id) ? "已收藏" : "收藏";
            update.SetEnabled(Selected.source == DeviceLibrary.Custom);
            delete.SetEnabled(Selected.source == DeviceLibrary.Custom);
        }

        void Move(int step)
        {
            int index = matches.IndexOf(Selected);
            if (index < 0) index = step > 0 ? -1 : 0;
            Select(matches[(index + step + matches.Count) % matches.Count]);
        }

        void Select(DevicePreset item)
        {
            Settings.selection = item.Id;
            customName.SetValueWithoutNotify(item.name);
            draft = item.screen.Copy();
            landscape = draft.Landscape;
            edited = false;
            Filter();
            SyncFields();
            Apply();
        }

        void ToggleFavorite()
        {
            if (!Settings.favorites.Remove(Selected.Id)) Settings.favorites.Add(Selected.Id);
            Filter();
            library.Save();
        }

        void QuickSize(DeviceProfile size)
        {
            draft.Validate();
            draft = draft.Scaled(size.width, size.height, false);
            landscape = draft.Landscape;
            edited = true;
            SyncFields();
            Apply();
        }

        void Rotate()
        {
            draft.Validate();
            if (!edited && Selected.Alternate != null)
                draft = (landscape == Selected.screen.Landscape ? Selected.Alternate : Selected.screen).Copy();
            else
                draft = draft.Rotated(landscape);
            landscape = !landscape;
            SyncFields();
            Apply();
        }

        void Slide(float value)
        {
            if (ratioBase == null)
            {
                draft.Validate();
                ratioBase = draft.Copy();
            }
            int shortEdge = Math.Min(ratioBase.width, ratioBase.height);
            int length = Mathf.Min(4096, Mathf.RoundToInt(shortEdge * value));
            draft = ratioBase.Scaled(landscape ? length : shortEdge, landscape ? shortEdge : length, true);
            edited = pending = true;
            SyncFields();
        }

        void Apply()
        {
            ratioBase = null;
            ApplyDraft();
        }

        void ApplyDraft()
        {
            pending = false;
            message = null;
            draft.Validate();
            landscape = draft.width == draft.height ? landscape : draft.Landscape;
            PreviewController.Show(draft, landscape, Settings.showGuides);
            dirty = PreviewController.Error != null;
            Remember();
        }

        void Remember()
        {
            Settings.draft = draft.Copy();
            Settings.edited = edited;
            Settings.landscape = landscape;
        }

        void OnPlayState(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingPlayMode || change == PlayModeStateChange.ExitingEditMode)
                pending = false;
        }

        void Stop()
        {
            pending = false;
            ratioBase = null;
            message = null;
            PreviewController.Stop();
        }

        static string Size(Vector2Int size) => $"{size.x} × {size.y}";

        void Refresh()
        {
            if (pending && EditorApplication.timeSinceStartup >= nextApply)
            {
                nextApply = EditorApplication.timeSinceStartup + .08;
                try { ApplyDraft(); }
                catch (Exception e) { message = e.Message; }
            }
            bool active = PreviewController.Active;
            restore.SetEnabled(active || pending);
            status.text = !active ? "未启用模拟" :
                (PreviewController.Ready ? "屏幕已验证   " : "正在切换   ") + Size(PreviewController.Target);
            if (layoutStatus != null)
            {
                layoutStatus.text = DartouLayoutPreview.Status;
                mode.text = DartouLayoutPreview.Mode ?? "";
                mode.style.display = mode.text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            }
            source.text = Selected.source + "  ·  " + Selected.name +
                (edited ? "  ·  已调整" : Selected.Alternate != null ? "  ·  双方向数据" : "  ·  旋转推算");
            readout.text = "Game   " + Size(PreviewController.Actual) +
                (active ? "     渲染   " + Size(PreviewController.Rendered) : "");
            var rect = Screen.safeArea;
            area.text = PreviewController.HasSafeArea
                ? $"原始安全区   ({rect.x:0}, {rect.y:0})    {rect.width:0} × {rect.height:0}"
                : "安全区模拟已关闭";
            notice.text = message ?? PreviewController.Error ?? (dirty ? "参数已修改，点击应用生效。" : "");
            notice.style.display = notice.text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        }

        DevicePreset Snapshot()
        {
            var entry = new DevicePreset { name = customName.value, device = Selected.device, screen = draft.Copy() };
            if (!edited && Selected.Alternate != null)
                entry.Alternate = (landscape == Selected.screen.Landscape ? Selected.Alternate : Selected.screen).Copy();
            entry.Validate();
            return entry;
        }

        void SelectCustom(DevicePreset entry)
        {
            search.SetValueWithoutNotify("");
            favoritesOnly.SetValueWithoutNotify(false);
            Select(entry);
            library.Save();
        }

        void SaveNew() => SelectCustom(library.Add(Snapshot()));

        void UpdateCustom()
        {
            var entry = Snapshot();
            var selected = Selected;
            if (selected.source != DeviceLibrary.Custom) return;
            if (selected.name != entry.name)
                throw new InvalidDataException("名称已改变，请使用另存为。");
            if (!EditorUtility.DisplayDialog("更新设备", "替换「" + selected.name + "」的参数？", "更新", "取消")) return;
            selected.screen = entry.screen;
            selected.Alternate = entry.Alternate;
            SelectCustom(selected);
        }

        void DeleteCustom()
        {
            if (!EditorUtility.DisplayDialog("删除设备", "删除「" + Selected.name + "」？", "删除", "取消")) return;
            Stop();
            library.Remove(Selected);
            Settings.selection = library.All[0].Id;
            customName.SetValueWithoutNotify(Selected.name);
            draft = Selected.screen.Copy();
            edited = dirty = false;
            landscape = draft.Landscape;
            Remember();
            Filter();
            SyncFields();
            library.Save();
        }

        void Import()
        {
            string file = EditorUtility.OpenFilePanelWithFilters("导入设备", "",
                new[] { "设备 JSON 或 Unity 设备", "json,device" });
            if (file.Length == 0) return;
            if (new FileInfo(file).Length > 1024 * 1024) throw new InvalidDataException("文件超过 1 MB。");
            ImportJson(File.ReadAllText(file), Path.GetExtension(file).Equals(".device", StringComparison.OrdinalIgnoreCase));
        }

        void ImportJson(string json, bool unityFormat)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException("没有设备数据，请先复制 JSON 或选择文件。");
            var devices = DeviceFile.Parse(json, unityFormat);
            foreach (var p in devices) library.Add(p);
            SelectCustom(devices[0]);
            message = devices.Length == 1 ? $"已导入「{devices[0].name}」。" : $"已导入 {devices.Length} 个设备。";
            if (PreviewController.Error != null) message += " 预览失败。 " + PreviewController.Error;
        }

        void Export(bool all)
        {
            var entries = all ? Settings.custom.ToArray() : new[] { Snapshot() };
            if (entries.Length == 0) throw new InvalidDataException("还没有自定义设备。");
            string path = EditorUtility.SaveFilePanel("导出设备", "", all ? "Devices" : "Device", "json");
            if (path.Length > 0) File.WriteAllText(path, DeviceFile.Encode(entries));
        }

        void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayState;
            Stop();
            if (library != null) library.Save();
        }
    }
}
