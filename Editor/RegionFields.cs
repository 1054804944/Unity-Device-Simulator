using System;
using System.Linq;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Dartou.DeviceSimulator
{
    internal sealed class RegionFields
    {
        readonly VisualElement list = new VisualElement();
        readonly Button add, capsule;
        readonly Action changed;
        DeviceProfile profile;

        internal RegionFields(VisualElement root, Action changed)
        {
            this.changed = changed;
            var hint = new Label("左下角为原点。绿色标安全区，红色标遮挡，蓝色标胶囊。" +
                (DartouLayoutPreview.Available ? "橙色标微信修正后的布局边界。" : ""));
            hint.AddToClassList("hint");
            root.Add(hint);
            root.Add(list);
            var actions = SimulatorWindow.Row(root);
            add = new Button(() =>
            {
                var r = new Rect(profile.width / 3, profile.height - 48, profile.width / 3, 48);
                profile.cutouts = profile.cutouts.Concat(new PixelRect[] { r }).ToArray();
                ChangedStructure();
            }) { text = "添加遮挡", name = "add-cutout" };
            capsule = new Button(() =>
            {
                int w = Math.Max(1, profile.width / 4);
                int h = Mathf.Clamp(profile.height / 24, 1, 96);
                profile.capsule = new Rect(profile.width - w - 8,
                    Mathf.Clamp(profile.height - profile.top - h - 8, 0, profile.height - h), w, h);
                ChangedStructure();
            }) { text = "添加胶囊", name = "add-capsule" };
            actions.Add(add);
            actions.Add(capsule);
        }

        void ChangedStructure()
        {
            Bind(profile);
            changed();
        }

        internal void Bind(DeviceProfile device)
        {
            profile = device;
            list.Clear();
            add.SetEnabled(device.cutouts.Length < 16);
            capsule.SetEnabled(!device.HasCapsule);
            for (int n = 0; n < device.cutouts.Length; n++)
            {
                int index = n;
                Region($"遮挡 {index + 1}", device.cutouts[index], r => device.cutouts[index] = r,
                    () => device.cutouts = device.cutouts.Where((_, i) => i != index).ToArray());
            }
            if (device.HasCapsule)
                Region(DartouLayoutPreview.Available ? "微信胶囊 · 联动时参与避让" : "微信胶囊 · 仅作标记",
                    device.capsule, r => device.capsule = r, () => device.capsule = default);
        }

        void Region(string title, Rect rect, Action<Rect> set, Action remove)
        {
            var header = SimulatorWindow.Row(list);
            header.Add(new Label(title));
            header.Add(new Button(() => { remove(); ChangedStructure(); }) { text = "移除", name = "remove-region" });
            var row = SimulatorWindow.Row(list);
            row.AddToClassList("geometry");
            void Field(string label, float initial, Action<int> write)
            {
                var f = new IntegerField(label) { value = (int)initial };
                f.RegisterValueChangedCallback(e =>
                {
                    write(e.newValue);
                    set(rect);
                    changed();
                });
                row.Add(f);
            }
            Field("X", rect.x, v => rect.x = v);
            Field("Y", rect.y, v => rect.y = v);
            Field("宽", rect.width, v => rect.width = v);
            Field("高", rect.height, v => rect.height = v);
        }
    }
}
