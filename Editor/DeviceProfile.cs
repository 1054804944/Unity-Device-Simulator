using System;
using System.IO;
using UnityEngine;

namespace Dartou.DeviceSimulator
{
    // Plain fields avoid the engine-specific serializedVersion required by Unity's Rect reader.
    [Serializable]
    internal struct PixelRect
    {
        public float x, y, width, height;

        public static implicit operator Rect(PixelRect r) => new Rect(r.x, r.y, r.width, r.height);
        public static implicit operator PixelRect(Rect r) => new PixelRect
            { x = r.x, y = r.y, width = r.width, height = r.height };
    }

    // All geometry is in rendered pixels, origin at the bottom left.
    [Serializable]
    internal sealed class DeviceProfile
    {
        public int width, height;
        public int left, right, top, bottom;
        public bool simulate;
        public float dpi;
        // Pixels per iOS point in this profile. Zero leaves channel correction off.
        public float iosScale;
        public PixelRect[] cutouts = Array.Empty<PixelRect>();
        public PixelRect capsule;

        internal Vector2Int Size => new Vector2Int(width, height);
        internal Rect Area => new Rect(left, bottom, width - left - right, height - bottom - top);
        internal bool Landscape => width > height;
        internal bool HasCapsule => (Rect)capsule != default;
        internal float Ratio => (float)Math.Max(width, height) / Math.Max(1, Math.Min(width, height));

        internal DeviceProfile Copy()
        {
            var copy = (DeviceProfile)MemberwiseClone();
            copy.cutouts = (PixelRect[])cutouts.Clone();
            return copy;
        }

        internal void Validate()
        {
            if (width < 64 || height < 64 || width > 4096 || height > 4096)
                throw new InvalidDataException("宽高须在 64 到 4096 像素之间。");
            if (!(dpi >= 0 && dpi <= 2000))
                throw new InvalidDataException("DPI 须为 0 到 2000，0 表示沿用编辑器。");
            if (iosScale != 0 && !(iosScale >= 1 && iosScale <= 8))
                throw new InvalidDataException("iOS 屏幕倍率应为 1 到 8，0 表示仅使用原始安全区。");
            if (left < 0 || right < 0 || top < 0 || bottom < 0 ||
                (long)left + right >= width || (long)top + bottom >= height)
                throw new InvalidDataException("边距不能为负，安全区的宽高必须大于零。");
            if (cutouts == null) cutouts = Array.Empty<PixelRect>();
            if (cutouts.Length > 16) throw new InvalidDataException("最多支持 16 个遮挡区域。");
            for (int i = 0; i < cutouts.Length; ++i)
                CheckRect(cutouts[i], $"遮挡 {i + 1}");
            if (HasCapsule) CheckRect(capsule, "胶囊");
        }

        void CheckRect(Rect rect, string label)
        {
            if (!(rect.x >= 0 && rect.y >= 0 && rect.width >= 1 && rect.height >= 1 &&
                rect.xMax <= width && rect.yMax <= height && rect == Round(rect)))
                throw new InvalidDataException(label + " 需要整数像素、正宽高且不能超出屏幕。");
        }

        internal static Rect Round(Rect r) => new Rect(Mathf.Round(r.x), Mathf.Round(r.y),
            Mathf.Round(r.width), Mathf.Round(r.height));

        // Portrait -> LandscapeLeft turns the top edge to the left. Use the inverse on return.
        internal DeviceProfile Rotated(bool fromLandscape)
        {
            Rect Rotate(Rect r) => fromLandscape
                ? new Rect(r.y, width - r.xMax, r.height, r.width)
                : new Rect(height - r.yMax, r.x, r.height, r.width);

            var p = Copy();
            p.width = height;
            p.height = width;
            p.left = fromLandscape ? bottom : top;
            p.right = fromLandscape ? top : bottom;
            p.top = fromLandscape ? left : right;
            p.bottom = fromLandscape ? right : left;
            p.cutouts = Array.ConvertAll(cutouts, r => (PixelRect)Rotate(r));
            if (HasCapsule) p.capsule = Rotate(capsule);
            return p;
        }

        internal DeviceProfile Scaled(int w, int h, bool scaleInsets)
        {
            float sx = (float)w / width, sy = (float)h / height;
            Rect Scale(Rect r)
            {
                float x0 = Mathf.Min(w - 1, Mathf.Round(r.xMin * sx));
                float y0 = Mathf.Min(h - 1, Mathf.Round(r.yMin * sy));
                return Rect.MinMaxRect(x0, y0, Mathf.Max(x0 + 1, Mathf.Round(r.xMax * sx)),
                    Mathf.Max(y0 + 1, Mathf.Round(r.yMax * sy)));
            }

            var p = Copy();
            p.width = w;
            p.height = h;
            if (scaleInsets)
            {
                p.left = Mathf.RoundToInt(left * sx);
                p.right = Mathf.RoundToInt(right * sx);
                p.top = Mathf.RoundToInt(top * sy);
                p.bottom = Mathf.RoundToInt(bottom * sy);
            }
            p.cutouts = Array.ConvertAll(cutouts, r => (PixelRect)Scale(r));
            if (HasCapsule) p.capsule = Scale(capsule);
            return p;
        }
    }

    [Serializable]
    internal sealed class DeviceIdentity
    {
#pragma warning disable CS0649 // Populated by JsonUtility.
        public string brand, model, platform, system;
#pragma warning restore CS0649
        public float pixelRatio;
    }

    [Serializable]
    internal sealed class DevicePreset
    {
        public string name;
        public DeviceIdentity device;
        public DeviceProfile screen;
        // Unity serializes absent inline classes as zero-filled objects. An empty
        // array distinguishes a missing orientation from a malformed screen.
        public DeviceProfile[] rotations = Array.Empty<DeviceProfile>();
        internal DeviceProfile Alternate
        {
            get => rotations?.Length > 0 ? rotations[0] : null;
            set => rotations = value == null ? Array.Empty<DeviceProfile>() : new[] { value };
        }
        [NonSerialized] internal string source;
        internal string Id => source + "/" + name;

        internal void Validate()
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 80 || name.IndexOfAny(new[] {'\r','\n','\t'}) >= 0)
                throw new InvalidDataException("设备名不能为空、换行或超过 80 个字符。");
            name = name.Trim();
            if (screen == null) throw new InvalidDataException(name + " 缺少屏幕数据。");
            screen.Validate();
            if (rotations == null || rotations.Length == 0) return;
            if (rotations.Length != 1 || Alternate == null)
                throw new InvalidDataException(name + " 只接受一个备用方向。");
            Alternate.Validate();
            if (Alternate.width != screen.height || Alternate.height != screen.width)
                throw new InvalidDataException(name + " 的横竖屏尺寸不匹配。");
        }
    }
}
