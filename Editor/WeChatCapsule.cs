using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Dartou.DeviceSimulator
{
    // All parts live in the non-interactive Game View overlay, never in the game canvas.
    internal static class WeChatCapsule
    {
        static readonly Color Ink = new Color(1, 1, 1, .8f);

        internal static void Attach(VisualElement slot)
        {
            IStyle Part(string name, Color fill)
            {
                var part = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
                part.style.position = Position.Absolute;
                part.style.backgroundColor = fill;
                slot.Add(part);
                return part.style;
            }

            var body = Part("capsule-body", new Color(0, 0, 0, .19f));
            var first = Part("menu-dot", Ink);
            var middle = Part("menu-dot", Ink);
            var last = Part("menu-dot", Ink);
            var divider = Part("capsule-divider", new Color(1, 1, 1, .1f));
            var ring = Part("close-ring", Color.clear);
            var center = Part("close-dot", Ink);

            slot.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                if (evt.oldRect.size == evt.newRect.size) return;
                float w = evt.newRect.width, h = evt.newRect.height;
                bool vertical = h > w;
                float length = Mathf.Max(w, h), breadth = Mathf.Min(w, h);
                // Fit the 258 x 96 reference artwork without stretching circles.
                float scale = Mathf.Min(length / 258, breadth / 96);
                float pixels = EditorGUIUtility.pixelsPerPoint;
                float line = Mathf.Min(breadth, Mathf.Max(1, Mathf.Round(scale * pixels)) / pixels);
                Box(body, w / 2, h / 2, w, h, breadth / 2);
                Stroke(body, line, new Color(1, 1, 1, .06f));

                // Rotating the profile to LandscapeLeft places the menu below the ring.
                void Circle(IStyle style, float position, float diameter)
                {
                    // Round the diameter once so Yoga cannot snap the two axes
                    // differently at fractional Game View zoom levels.
                    float size = Mathf.Round(diameter * scale * pixels) / pixels;
                    Box(style, vertical ? w / 2 : position, vertical ? h - position : h / 2, size, size, size / 2);
                }
                Circle(first, length * .25f - 21.75f * scale, 12);
                Circle(middle, length * .25f, 19.2f);
                Circle(last, length * .25f + 21.75f * scale, 12);
                float span = breadth * .625f;
                Box(divider, w / 2, h / 2, vertical ? span : line, vertical ? line : span, 0);
                Circle(ring, length * .75f, 51);
                Stroke(ring, 5.5f * scale, Ink);
                Circle(center, length * .75f, 18);
            });
        }

        static void Box(IStyle style, float cx, float cy, float w, float h, float radius)
        {
            style.left = cx - w / 2;
            style.top = cy - h / 2;
            style.width = w;
            style.height = h;
            style.borderTopLeftRadius = style.borderTopRightRadius =
                style.borderBottomLeftRadius = style.borderBottomRightRadius = radius;
        }

        static void Stroke(IStyle style, float width, Color color)
        {
            style.borderLeftWidth = style.borderTopWidth = style.borderRightWidth = style.borderBottomWidth = width;
            style.borderLeftColor = style.borderTopColor = style.borderRightColor = style.borderBottomColor = color;
        }
    }
}
