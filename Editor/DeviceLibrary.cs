using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Dartou.DeviceSimulator
{
    [Serializable]
    internal sealed class DeviceFile
    {
        public int version;
        public DevicePreset[] devices;

        internal static string Encode(params DevicePreset[] presets) =>
            JsonUtility.ToJson(new DeviceFile { version = 1, devices = presets }, true);

        internal static DevicePreset[] Parse(string json, bool unityFormat)
        {
            if (string.IsNullOrWhiteSpace(json) || json.Length > 1024 * 1024)
                throw new InvalidDataException("设备文件为空或超过 1 MB。");
            json = json.Trim().TrimStart('\uFEFF');
            DevicePreset[] presets;
            if (unityFormat)
                presets = UnityDevices.Parse(json);
            else
            {
                try
                {
                    var file = JsonUtility.FromJson<DeviceFile>(json);
                    if (file == null || file.version == 0)
                        presets = new[] { WeChatCaptureImport.Parse(json) };
                    else if (file.version == 1)
                        presets = file.devices;
                    else
                        throw new InvalidDataException("只支持版本 1 的设备库 JSON。");
                }
                catch (ArgumentException)
                {
                    throw new InvalidDataException("JSON 格式无效，请复制完整的设备数据。");
                }
            }
            if (presets == null || presets.Length < 1 || presets.Length > 256)
                throw new InvalidDataException("每个文件应包含 1 到 256 个设备。");
            foreach (var p in presets)
            {
                if (p == null) throw new InvalidDataException("设备数据为空。");
                p.Validate();
            }
            return presets;
        }
    }

    [Serializable]
    internal sealed class DeviceSettings
    {
        public List<DevicePreset> custom = new List<DevicePreset>();
        public List<string> favorites = new List<string>();
        public string selection;
        public DeviceProfile draft;
        public bool edited, landscape, showGuides = true;
        public bool disableDartouLayout, rawDartouMargins;
        [NonSerialized] internal bool legacyDraft;

        // EditorPrefs is local to this editor user. Keep different projects independent.
        internal static string Key => "Dartou.DeviceSimulator.v1." + Application.dataPath;

        internal static DeviceSettings Read()
        {
            var settings = new DeviceSettings();
            var json = EditorPrefs.GetString(Key, "");
            if (json.Length == 0) return settings;
            JsonUtility.FromJsonOverwrite(json, settings);
            settings.legacyDraft = !json.Contains("\"iosScale\"");
            settings.custom ??= new List<DevicePreset>();
            settings.favorites ??= new List<string>();
            foreach (var p in settings.custom)
            {
                p.Validate();
                p.source = DeviceLibrary.Custom;
            }
            settings.draft?.Validate();
            return settings;
        }

        internal void Save() => EditorPrefs.SetString(Key, JsonUtility.ToJson(this));
    }

    internal sealed class DeviceLibrary
    {
        internal const string BuiltIn = "内置";
        internal const string Custom = "自定义";
        internal readonly List<DevicePreset> All = new List<DevicePreset>();
        internal DeviceSettings Settings { get; private set; }
        internal string Warning { get; private set; }
        bool canSave = true;

        internal DeviceLibrary()
        {
            try { Settings = DeviceSettings.Read(); }
            catch (Exception e)
            {
                canSave = false;
                Warning = "本地配置无法读取，已暂停写入。 " + e.Message;
                Settings = new DeviceSettings();
            }

            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Packages/com.dartou.device-simulator/Editor/Devices.json");
            if (!asset) throw new FileNotFoundException("未找到包内的 Devices.json。");
            foreach (var p in DeviceFile.Parse(asset.text, false))
            {
                p.source = BuiltIn;
                All.Add(p);
            }
            All.AddRange(Settings.custom);
            try
            {
                int skipped = UnityDevices.Append(All);
                if (skipped > 0) Warning += $" 已跳过 {skipped} 份不兼容的 Unity 设备。";
            }
            catch (Exception e) { Warning += " Unity 设备库不可用。 " + e.GetBaseException().Message; }
        }

        internal DevicePreset Find(string id) => All.Find(p => p.Id == id);

        internal void Save()
        {
            if (canSave) Settings.Save();
        }

        internal DevicePreset Add(DevicePreset p)
        {
            p.Validate();
            p.source = Custom;
            string stem = p.name;
            int suffix = 2;
            while (Find(p.Id) != null)
            {
                string end = $" ({suffix++})";
                p.name = stem.Substring(0, Math.Min(stem.Length, 80 - end.Length)) + end;
            }
            All.Add(p);
            Settings.custom.Add(p);
            return p;
        }

        internal void Remove(DevicePreset p)
        {
            if (p.source != Custom) throw new InvalidOperationException("只能删除自己的预设。");
            All.Remove(p);
            Settings.custom.Remove(p);
            Settings.favorites.Remove(p.Id);
        }

        internal List<DevicePreset> Filter(string query, bool favoritesOnly) => All
            .Where(p => (!favoritesOnly || Settings.favorites.Contains(p.Id)) &&
                (p.Id + " " + p.screen.width + "x" + p.screen.height)
                    .IndexOf(query.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
            .OrderByDescending(p => Settings.favorites.Contains(p.Id)).ToList();
    }
}
