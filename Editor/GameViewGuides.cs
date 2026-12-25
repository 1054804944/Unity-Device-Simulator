using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Dartou.DeviceSimulator
{
    // Use a non-pickable editor layer, outside the scene and the game's render texture.
    internal sealed class GameViewGuides : IDisposable
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        readonly EditorWindow view;
        readonly PropertyInfo viewport, target;
        readonly VisualElement clip = Layer("dartou-guides");
        readonly VisualElement image = Layer("render-area");
        Rect lastViewport, lastTarget;

        internal GameViewGuides(EditorWindow view, DeviceProfile device, Rect? layout)
        {
            this.view = view;
            viewport = view.GetType().GetProperty("viewInWindow", Flags);
            target = view.GetType().GetProperty("targetInView", Flags);
            if (viewport == null || target == null)
                throw new NotSupportedException("此版本无法定位标记，请关闭 Game 视图标记。");
            clip.style.overflow = Overflow.Hidden;
            clip.Add(image);

            if (device.simulate)
            {
                Add("safe-area", device.Area, device, new Color(.17f, .91f, .66f), 0);
                if (layout.HasValue && layout.Value != device.Area)
                    Add("wechat-layout", layout.Value, device, new Color(1f, .68f, .12f), 0);
                foreach (var rect in device.cutouts)
                    Add("cutout", rect, device, new Color(1, .34f, .26f), .42f);
            }
            if (device.HasCapsule)
                WeChatCapsule.Attach(Mark("menu-button", device.capsule, device));

            Refresh();
            view.rootVisualElement.Add(clip);
        }

        static VisualElement Layer(string name)
        {
            var element = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            element.style.position = Position.Absolute;
            return element;
        }

        VisualElement Mark(string name, Rect r, DeviceProfile p)
        {
            var mark = Layer(name);
            var style = mark.style;
            style.left = Length.Percent(100 * r.x / p.width);
            style.top = Length.Percent(100 * (1 - r.yMax / p.height));
            style.width = Length.Percent(100 * r.width / p.width);
            style.height = Length.Percent(100 * r.height / p.height);
            image.Add(mark);
            return mark;
        }

        void Add(string name, Rect r, DeviceProfile p, Color color, float alpha)
        {
            var style = Mark(name, r, p).style;
            style.borderLeftColor = style.borderTopColor = style.borderRightColor = style.borderBottomColor = color;
            style.borderLeftWidth = style.borderTopWidth = style.borderRightWidth = style.borderBottomWidth = 1.5f;
            color.a = alpha;
            style.backgroundColor = color;
        }

        static void PositionLayer(VisualElement layer, Rect r)
        {
            layer.style.left = r.x;
            layer.style.top = r.y;
            layer.style.width = r.width;
            layer.style.height = r.height;
        }

        internal void Refresh()
        {
            // Game View draws the zoomed target inside a GUI group below its toolbar.
            var bounds = (Rect)viewport.GetValue(view);
            var frame = (Rect)target.GetValue(view);
            if (bounds == lastViewport && frame == lastTarget) return;
            PositionLayer(clip, lastViewport = bounds);
            PositionLayer(image, lastTarget = frame);
        }

        public void Dispose() => clip.RemoveFromHierarchy();
    }
}
