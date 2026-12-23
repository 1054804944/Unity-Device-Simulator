using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Dartou.DeviceSimulator
{
    // Game View retains the profile resolution. Only the platform calculation
    // uses WeChat render pixels. SDK safeArea coordinates are top-left points.
    internal static class WeixinLayout
    {
        const string Channel = "DTAssets/BuildTool/Editor/Channels/wxgame/WeXinBuildConfig1.asset";
        const string Sdk = "WX-WASM-SDK-V2/Editor/MiniGameConfig.asset";
        const string Key = "IOSDevicePixelRatio:";

        internal static float ReadRatio()
        {
            foreach (string relative in new[] { Channel, Sdk })
            {
                string path = Path.Combine(Application.dataPath, relative);
                if (!File.Exists(path)) continue;
                foreach (var line in File.ReadLines(path))
                {
                    var item = line.TrimStart();
                    if (!item.StartsWith(Key, StringComparison.Ordinal)) continue;
                    string value = item.Substring(Key.Length).Trim();
                    if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float ratio) &&
                        ratio >= 0 && ratio <= 8) return ratio;
                    throw new InvalidDataException("无法解析 " + Path.GetFileName(path) + " 的 iOS 渲染倍率");
                }
            }
            throw new InvalidDataException("未找到项目的 IOSDevicePixelRatio 配置");
        }

        static void Number(object obj, string name, double value)
        {
            var field = obj.GetType().GetField(name);
            field.SetValue(obj, Convert.ChangeType(value, field.FieldType, CultureInfo.InvariantCulture));
        }

        internal static object Margin(Type type, DeviceProfile p, float scale = 1)
        {
            var value = Activator.CreateInstance(type);
            Number(value, "left", p.left * scale);
            Number(value, "bottom", p.bottom * scale);
            Number(value, "right", p.right * scale);
            Number(value, "top", p.top * scale);
            return value;
        }

        internal static Vector4 Insets(object value)
        {
            float Read(string name) => (float)value.GetType().GetField(name).GetValue(value);
            return new Vector4(Read("left"), Read("bottom"), Read("right"), Read("top"));
        }

        internal static object Calculate(MethodInfo calculation, DeviceProfile p, float render, out string description)
        {
            if (calculation == null) throw new InvalidOperationException("当前框架不支持微信边距计算");
            if (render == 0) render = p.iosScale; // The SDK leaves the device ratio unchanged.
            float scale = render / p.iosScale;
            int width = Mathf.RoundToInt(p.width * scale), height = Mathf.RoundToInt(p.height * scale);
            if (width < 1 || height < 1) throw new InvalidDataException("微信渲染尺寸无效");
            // Isolated data objects supplied to a static function. No writes to
            // CurrentPlatform, _systemInfo or any SDK singleton.
            var info = Activator.CreateInstance(calculation.GetParameters()[0].ParameterType);
            var safeField = info.GetType().GetField("safeArea");
            var safe = Activator.CreateInstance(safeField.FieldType);
            Number(info, "screenWidth", p.width / p.iosScale);
            Number(info, "screenHeight", p.height / p.iosScale);
            Number(safe, "left", p.left / p.iosScale);
            Number(safe, "top", p.top / p.iosScale);
            Number(safe, "right", (p.width - p.right) / p.iosScale);
            Number(safe, "bottom", (p.height - p.bottom) / p.iosScale);
            safeField.SetValue(info, safe);
            var layout = calculation.Invoke(null, new[] {
                info, Margin(calculation.ReturnType, p, scale), width, height
            });
            Vector4 px = Insets(layout);
            Vector4 device = px / scale;
            if (!(device.x >= 0 && device.y >= 0 && device.z >= 0 && device.w >= 0 &&
                  device.x + device.z < p.width && device.y + device.w < p.height))
                throw new InvalidDataException("微信修正后的布局范围无效");
            Number(layout, "left", device.x);
            Number(layout, "bottom", device.y);
            Number(layout, "right", device.z);
            Number(layout, "top", device.w);
            description = $"微信 iOS  {p.iosScale:0.##}× → {render:0.##}×   底部 {px.y:0.#} 渲染 px";
            return layout;
        }
    }
}
