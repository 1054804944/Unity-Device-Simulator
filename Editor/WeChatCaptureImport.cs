using System;
using System.IO;
using UnityEngine;

namespace Dartou.DeviceSimulator
{
    // Only the original captureVersion 1 format requires conversion. New captures
    // use DeviceFile directly. This reader deliberately has no game layout fields.
    [Serializable]
    internal sealed class WeChatCaptureImport
    {
#pragma warning disable CS0649 // Populated by JsonUtility.
        [Serializable] struct Edges
        {
            public double left, top, right, bottom;
            public bool Empty => left == 0 && top == 0 && right == 0 && bottom == 0;
        }

        [Serializable] struct Window
        {
            public double screenWidth, screenHeight, pixelRatio;
            public Edges safeArea, menuButton;
        }

        [Serializable] struct ScreenData
        {
            public int width, height;
            public float dpi;
            public PixelRect[] cutouts;
        }

        public int captureVersion;
        public string source;
        public DeviceIdentity device;
        [SerializeField] Window wechat;
        [SerializeField] ScreenData unity;
#pragma warning restore CS0649

        static int Pixel(double n) => (int)Math.Floor(n + .5);

        internal static DevicePreset Parse(string json)
        {
            var old = JsonUtility.FromJson<WeChatCaptureImport>(json);
            if (old == null || old.source != "wechat-minigame" || old.captureVersion != 1)
                throw new InvalidDataException("未识别设备 JSON。请复制完整的设备库或微信采集数据。");
            return old.Convert();
        }

        DevicePreset Convert()
        {
            var ratio = wechat.pixelRatio;
            if (!(ratio >= 1 && ratio <= 8 && wechat.screenWidth > 0 && wechat.screenHeight > 0 &&
                  wechat.screenWidth <= 4096 && wechat.screenHeight <= 4096))
                throw new InvalidDataException("微信采集数据缺少有效的屏幕宽高或像素倍率。");
            device ??= new DeviceIdentity();
            device.pixelRatio = (float)ratio;
            var screen = new DeviceProfile {
                width = Pixel(wechat.screenWidth * ratio), height = Pixel(wechat.screenHeight * ratio),
                iosScale = string.Equals(device.platform, "ios", StringComparison.OrdinalIgnoreCase) ? (float)ratio : 0,
                dpi = unity.dpi > 0 && unity.dpi <= 2000 ? unity.dpi : 0
            };
            Rect ToRect(Edges r) => Rect.MinMaxRect(Pixel(r.left * ratio), screen.height - Pixel(r.bottom * ratio),
                Pixel(r.right * ratio), screen.height - Pixel(r.top * ratio));
            if (!wechat.safeArea.Empty)
            {
                Rect safe = ToRect(wechat.safeArea);
                screen.simulate = true;
                screen.left = (int)safe.xMin;
                screen.bottom = (int)safe.yMin;
                screen.right = screen.width - (int)safe.xMax;
                screen.top = screen.height - (int)safe.yMax;
            }
            if (!wechat.menuButton.Empty) screen.capsule = ToRect(wechat.menuButton);
            if (unity.cutouts?.Length > 0)
            {
                if (unity.width <= 0 || unity.height <= 0)
                    throw new InvalidDataException("旧采集数据缺少挖孔坐标对应的屏幕宽高。");
                double sx = (double)screen.width / unity.width, sy = (double)screen.height / unity.height;
                screen.cutouts = Array.ConvertAll(unity.cutouts, r => (PixelRect)Rect.MinMaxRect(
                    Pixel(r.x * sx), Pixel(r.y * sy), Pixel((r.x + r.width) * sx), Pixel((r.y + r.height) * sy)));
            }

            string brand = (device.brand ?? "").Trim(), model = (device.model ?? "").Trim();
            string name = model.StartsWith(brand, StringComparison.OrdinalIgnoreCase) ? model : (brand + " " + model).Trim();
            if (name.Length == 0) name = $"{screen.width} × {screen.height}";
            if (device.platform == "devtools") name = "开发者工具 · " + name;
            return new DevicePreset { name = name.Substring(0, Math.Min(name.Length, 80)), screen = screen, device = device };
        }
    }
}
