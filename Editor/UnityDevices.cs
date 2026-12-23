using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Dartou.DeviceSimulator
{
    // The same subset of fields is used for an imported .device file and an editor device asset.
    internal static class UnityDevices
    {
#pragma warning disable CS0649 // Populated by JsonUtility.
        [Serializable] sealed class Device
        {
            public string friendlyName;
            public SystemData systemInfo;
            public ScreenData[] screens;
        }

        [Serializable] sealed class SystemData
        {
            public string deviceModel;
        }

        [Serializable] sealed class ScreenData
        {
            public int width, height;
            public float dpi;
            public Direction[] orientations;
        }

        [Serializable] sealed class Direction
        {
            public ScreenOrientation orientation;
            public PixelRect safeArea;
            public PixelRect[] cutouts;
        }
#pragma warning restore CS0649

        const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic;

        internal static int Append(List<DevicePreset> catalog)
        {
            var module = typeof(UnityEditor.DeviceSimulation.DeviceSimulatorPlugin).Assembly;
            var loader = module.GetType("UnityEditor.DeviceSimulation.DeviceLoader", true);
            var load = loader.GetMethod("LoadDevices", Flags | BindingFlags.Static);
            if (load == null) throw new MissingMethodException(loader.FullName, "LoadDevices");
            int skipped = 0;
            foreach (var asset in (Array)load.Invoke(null, null))
            {
                try
                {
                    var info = asset.GetType().GetField("deviceInfo", Flags | BindingFlags.Instance)?.GetValue(asset);
                    foreach (var entry in Parse(JsonUtility.ToJson(info)))
                    {
                        entry.Validate();
                        if (!catalog.Exists(p => p.Id == entry.Id)) catalog.Add(entry);
                    }
                }
                catch (Exception) { ++skipped; }
            }
            return skipped;
        }

        internal static DevicePreset[] Parse(string json)
        {
            var device = JsonUtility.FromJson<Device>(json);
            if (device?.screens == null || device.screens.Length == 0 || string.IsNullOrWhiteSpace(device.friendlyName))
                throw new InvalidDataException("Unity 设备文件缺少名称或屏幕。");
            var list = new List<DevicePreset>();
            foreach (var s in device.screens)
            {
                var orientations = s.orientations ?? Array.Empty<Direction>();
                var portrait = Array.Find(orientations, o => o.orientation == ScreenOrientation.Portrait);
                var landscape = Array.Find(orientations, o => o.orientation == ScreenOrientation.LandscapeLeft);
                string suffix = device.screens.Length == 1 ? "" : $" · 屏幕 {list.Count + 1}";
                var entry = new DevicePreset {
                    name = device.friendlyName + suffix,
                    source = portrait == null ? "Unity · 缺竖屏数据" : "Unity",
                    screen = Profile(s, portrait, false),
                    Alternate = landscape == null ? null : Profile(s, landscape, true)
                };
                entry.screen.iosScale = IOSScale(device, s);
                if (entry.Alternate != null) entry.Alternate.iosScale = entry.screen.iosScale;
                list.Add(entry);
            }
            return list.ToArray();
        }

        // Unity's .device schema has DPI but no points-to-pixels scale. Restrict
        // inference to Apple models and known geometries, never to DPI alone.
        static float IOSScale(Device device, ScreenData screen)
        {
            var model = device.systemInfo?.deviceModel;
            bool Is(string family) => (model ?? "").StartsWith(family, StringComparison.OrdinalIgnoreCase) ||
                device.friendlyName.StartsWith("Apple " + family, StringComparison.OrdinalIgnoreCase);
            if (Is("iPad") || Is("iPod")) return screen.dpi >= 250 ? 2 : 0;
            if (!Is("iPhone")) return 0;
            switch (Math.Min(screen.width, screen.height))
            {
                case 640: case 750: case 828: return 2;
                case 1080:
                    if (screen.height == 1920) return 1080f / 414;
                    return screen.height == 2338 || screen.height == 2340 ? 1080f / 375 : 0;
                case 1125: case 1170: case 1179: case 1206: case 1242:
                case 1284: case 1290: case 1320: return 3;
                default: return 0;
            }
        }

        static DeviceProfile Profile(ScreenData data, Direction direction, bool landscape)
        {
            var p = new DeviceProfile {
                width = landscape ? data.height : data.width,
                height = landscape ? data.width : data.height,
                dpi = data.dpi,
                simulate = direction != null,
                cutouts = Array.ConvertAll(direction?.cutouts ?? Array.Empty<PixelRect>(), r => (PixelRect)DeviceProfile.Round(r))
            };
            if (direction == null) return p;
            Rect safe = direction.safeArea;
            if (safe == default)
            {
                p.simulate = false;
                return p;
            }
            p.left = Mathf.RoundToInt(safe.xMin);
            p.bottom = Mathf.RoundToInt(safe.yMin);
            p.right = p.width - Mathf.RoundToInt(safe.xMax);
            p.top = p.height - Mathf.RoundToInt(safe.yMax);
            return p;
        }
    }
}
