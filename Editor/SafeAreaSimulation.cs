using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using DeviceScreen = UnityEngine.Device.Screen;

namespace Dartou.DeviceSimulator
{
    // Editor-internal Device Simulator API. Do not install Application or SystemInfo shims.
    internal sealed class SafeAreaSimulation : IDisposable
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly Type Manager = typeof(Screen).Assembly.GetType("UnityEngine.ShimManager", true);
        static readonly PropertyInfo Current = Manager.GetProperty("screenShim", Static);
        static readonly MethodInfo IsActive = Manager.GetMethod("IsScreenShimActive", Static);
        static readonly Assembly Module = typeof(UnityEditor.DeviceSimulation.DeviceSimulatorPlugin).Assembly;

        static Type SimulationType(string name) => Module.GetType("UnityEditor.DeviceSimulation." + name, true);
        static readonly Type Simulation = SimulationType("ScreenSimulation");
        static readonly MethodInfo Disable = Simulation.GetMethod("Disable", Instance);
        static readonly MethodInfo Apply = Simulation.GetMethod("ApplyChanges", Instance);
        object owned;

        static object New(string name) => Activator.CreateInstance(SimulationType(name), true);

        static void Set(object target, string name, object value)
        {
            var type = target.GetType();
            var field = type.GetField(name, Instance) ?? throw new MissingFieldException(type.FullName, name);
            if (field.FieldType.IsEnum && value is string text) value = Enum.Parse(field.FieldType, text);
            field.SetValue(target, value);
        }

        static Array Single(object element)
        {
            var array = Array.CreateInstance(element.GetType(), 1);
            array.SetValue(element, 0);
            return array;
        }

        internal static void RequireFree()
        {
            if (IsActive == null || Current == null || Disable == null || Apply == null)
                throw new NotSupportedException("编辑器缺少安全区模拟接口。");
            if ((bool)IsActive.Invoke(null, null))
                throw new InvalidOperationException("已有其他屏幕模拟器在工作，请先关闭它。");
        }

        internal void Install(DeviceProfile profile, bool landscape)
        {
            RequireFree();
            var size = profile.Size;
            var area = profile.Area;
            var orientation = landscape ? ScreenOrientation.LandscapeLeft : ScreenOrientation.Portrait;
            var direction = New("OrientationData");
            Set(direction, "orientation", orientation);
            Set(direction, "safeArea", area);
            Set(direction, "cutouts", Array.ConvertAll(profile.cutouts, r => (Rect)r));

            // Device Simulator stores native screen dimensions in portrait order.
            var screen = New("ScreenData");
            Set(screen, "width", Math.Min(size.x, size.y));
            Set(screen, "height", Math.Max(size.x, size.y));
            Set(screen, "orientations", Single(direction));
            Set(screen, "dpi", profile.dpi > 0 ? profile.dpi : Screen.dpi);
            var device = New("DeviceInfo");
            Set(device, "screens", Single(screen));
            var info = New("SystemInfoData");
            Set(info, "operatingSystem", "Editor");
            Set(device, "systemInfo", info);

            var settings = New("SimulationPlayerSettings");
            Set(settings, "defaultOrientation", orientation.ToString());
            Set(settings, "resolutionScalingMode", "Disabled");
            // Unity 2021 takes two parameters. Tuanjie also takes a screen index.
            var ctor = Simulation.GetConstructor(Instance, null,
                new[] { device.GetType(), settings.GetType(), typeof(int) }, null);
            owned = ctor != null
                ? ctor.Invoke(new[] { device, settings, 0 })
                : Activator.CreateInstance(Simulation, Instance, null, new[] { device, settings }, null);
            // Construction registers the shim. The caller must dispose even if ApplyChanges fails.
            Apply.Invoke(owned, null);
            Verify(size, area);
            var actual = Screen.cutouts;
            if (actual.Length != profile.cutouts.Length)
                throw new InvalidOperationException("屏幕遮挡数量回读不符。");
            for (int i = 0; i < actual.Length; i++)
                if (actual[i] != profile.cutouts[i])
                    throw new InvalidOperationException($"遮挡 {i + 1} 回读不符。");
        }

        internal void Verify(Vector2Int size, Rect area)
        {
            if (!ReferenceEquals(Current.GetValue(null), owned))
                throw new InvalidOperationException("屏幕模拟已被其他工具接管。");
            if (DeviceScreen.width != size.x || DeviceScreen.height != size.y ||
                Screen.safeArea != area || DeviceScreen.safeArea != area)
                throw new InvalidOperationException($"安全区回读不符，目标 {area}，Screen {Screen.safeArea}，Device {DeviceScreen.safeArea}。");
        }

        public void Dispose()
        {
            if (owned == null) return;
            Disable.Invoke(owned, null);
            owned = null;
        }
    }
}
