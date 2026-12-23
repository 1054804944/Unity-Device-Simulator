using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Dartou.DeviceSimulator
{
    // Optional adapter. Keep the generic simulator independent of game assemblies.
    internal static class DartouLayoutPreview
    {
        const BindingFlags Fields = BindingFlags.Static | BindingFlags.NonPublic;
        const string AssemblyName = ", DartouFramework.Runtime";
        static readonly Type ScreenType = Type.GetType("ScreenAdapt" + AssemblyName);
        static readonly FieldInfo Margin = ScreenType?.GetField("__DartouPreviewMargin", Fields);
        static readonly FieldInfo RealMargin = ScreenType?.GetField("__DartouPreviewRealMargin", Fields);
        static readonly FieldInfo Regions = ScreenType?.GetField("__DartouPreviewRegions", Fields);
        static readonly FieldInfo Dirty = ScreenType?.GetField("__DartouPreviewDirty", Fields);
        static readonly FieldInfo Bridge = ScreenType?.GetField("_screenAdaptEventPlatform", Fields);
        static readonly Type Weixin = Type.GetType("DartouFramework.PlatformWeixin" + AssemblyName);
        static readonly MethodInfo GetMargin = Weixin?.GetMethod("GetAdaptMargin",
            BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
        static readonly MethodInfo GetReal = Weixin?.GetMethod("GetRealAdaptMargin", Type.EmptyTypes);
        static readonly MethodInfo Calculate = Weixin?.GetMethod("__DartouWeixinIOSLayout", Fields);
        static DeviceProfile current;
        static Vector4 expected;
        static string error, readback;

        // Other build targets can still declare PlatformWeixin, without its WeChat implementation.
        internal static bool Detected => ScreenType != null && GetMargin != null;
        internal static bool Available => Detected && Margin != null && RealMargin != null && GetReal != null &&
            Regions != null && Dirty != null && Bridge != null;
        internal static bool Enabled { get; set; } = true;
        internal static bool CorrectIOS { get; set; } = true;
        internal static Rect? LayoutArea { get; private set; }
        internal static string Mode { get; private set; }

        internal static void Apply(DeviceProfile profile)
        {
            if (!Enabled || !Available || !EditorApplication.isPlaying || profile == null || !profile.simulate)
            {
                Clear();
                return;
            }
            try
            {
                error = readback = null;
                var raw = WeixinLayout.Margin(Margin.FieldType, profile);
                var value = raw;
                Mode = "原始安全区";
                LayoutArea = null;
                if (CorrectIOS && profile.iosScale > 0)
                {
                    try
                    {
                        value = WeixinLayout.Calculate(Calculate, profile, WeixinLayout.ReadRatio(), out string mode);
                        Mode = mode;
                        var m = WeixinLayout.Insets(value);
                        LayoutArea = Rect.MinMaxRect(m.x, m.y, profile.width - m.z, profile.height - m.w);
                    }
                    catch (Exception ex)
                    {
                        value = raw;
                        Mode = "已使用原始安全区。 " + ex.GetBaseException().Message;
                    }
                }
                expected = WeixinLayout.Insets(value);

                // The capsule affects opt-in layout only. It is not a hardware cutout.
                int count = profile.cutouts.Length + (profile.HasCapsule ? 1 : 0);
                Rect[] regions = count == 0 ? null : new Rect[count];
                for (int i = 0; i < profile.cutouts.Length; ++i) regions[i] = profile.cutouts[i];
                if (profile.HasCapsule) regions[count - 1] = profile.capsule;
                current = profile;
                RealMargin.SetValue(null, raw);
                Margin.SetValue(null, value);
                Regions.SetValue(null, regions);
                Dirty.SetValue(null, true);
                EditorApplication.QueuePlayerLoopUpdate();
            }
            catch (Exception e)
            {
                Clear();
                error = e.GetBaseException().Message;
            }
        }

        internal static void Clear()
        {
            error = readback = null;
            Mode = null;
            LayoutArea = null;
            if (current == null) return;
            Margin.SetValue(null, null);
            RealMargin.SetValue(null, null);
            Regions.SetValue(null, null);
            current = null;
            // A same-size preview may have moved only a single button.
            Dirty.SetValue(null, EditorApplication.isPlaying && EditorApplication.isPlayingOrWillChangePlaymode);
            EditorApplication.QueuePlayerLoopUpdate();
        }

        internal static string Status
        {
            get
            {
                if (!Available) return "仅模拟屏幕。微信布局入口未加载，请检查 Mono.Cecil 和脚本编译。";
                if (!Enabled) return "Dartou 布局联动已关闭";
                if (error != null) return "Dartou 布局失败  " + error;
                if (!EditorApplication.isPlaying) return "进入 Play 模式后应用设备可联动 Dartou 布局";
                if (current == null) return "Dartou 布局待命，请启用安全区模拟并应用设备";
                var platform = Bridge.GetValue(null);
                if (!Weixin.IsInstanceOfType(platform)) return "等待微信平台初始化屏幕适配";
                if ((bool)Dirty.GetValue(null)) return "等待游戏刷新布局，请保持运行";
                // Read the platform only after the game has initialized and consumed this change.
                return readback ??= ReadMargins(platform);
            }
        }

        static string ReadMargins(object platform)
        {
            try
            {
                var raw = WeixinLayout.Insets(GetReal.Invoke(platform, null));
                var m = WeixinLayout.Insets(GetMargin.Invoke(platform, null));
                if (raw != new Vector4(current.left, current.bottom, current.right, current.top) || m != expected)
                    return "微信平台返回的原始或布局边距与模拟值不同";
                return $"Dartou 布局已接入   上 {m.w:0.#}   下 {m.y:0.#}   左 {m.x:0.#}   右 {m.z:0.#}";
            }
            catch (Exception e) { return "读取布局边距失败  " + e.GetBaseException().Message; }
        }
    }
}
