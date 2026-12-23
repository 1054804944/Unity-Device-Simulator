using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Dartou.DeviceSimulator
{
    // Only the temporary entry is mutable. Never save the shared GameViewSizes asset.
    internal sealed class GameViewSession : IDisposable
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Assembly Editor = typeof(EditorWindow).Assembly;
        static readonly Type Game = Editor.GetType("UnityEditor.GameView", true);
        static readonly Type Sizes = Editor.GetType("UnityEditor.GameViewSizes", true);
        static readonly Type Size = Editor.GetType("UnityEditor.GameViewSize", true);
        static readonly Type Kind = Editor.GetType("UnityEditor.GameViewSizeType", true);

        static readonly MethodInfo MainView = Game.BaseType.GetMethod("GetMainPlayModeView", Static);
        static readonly PropertyInfo Group = Sizes.GetProperty("currentGroup", Instance);
        static readonly PropertyInfo Selection = Game.GetProperty("selectedSizeIndex", Instance);
        static readonly MethodInfo Select = Game.GetMethod("SizeSelectionCallback", Instance);
        static readonly MethodInfo Resize = Game.GetMethod("OnResized", Instance);
        static readonly MethodInfo Fit = Game.GetMethod("UpdateZoomAreaAndParent", Instance);
        static readonly FieldInfo Texture = Game.BaseType.GetField("m_TargetTexture", Instance);
        static readonly PropertyInfo Width = Size.GetProperty("width", Instance);
        static readonly PropertyInfo Height = Size.GetProperty("height", Instance);

        readonly EditorWindow view;
        readonly object sizes, group, original;
        readonly MethodInfo count, entry, add, remove;
        readonly object zoom;
        readonly PropertyInfo shownArea;
        readonly object originalArea;
        object temporary;
        internal EditorWindow Window => view;

        internal GameViewSession()
        {
            if (MainView == null || Group == null || Selection == null || Select == null ||
                Resize == null || Fit == null || Texture == null || Width == null || Height == null)
                throw Incompatible();

            view = MainView.Invoke(null, null) as EditorWindow;
            if (!view || !Game.IsInstanceOfType(view))
                throw new InvalidOperationException("请先打开并选中 Game 视图，退出官方 Simulator。");

            sizes = Sizes.BaseType.GetProperty("instance", Static)?.GetValue(null);
            group = Group.GetValue(sizes);
            var type = group.GetType();
            count = type.GetMethod("GetTotalCount", Instance);
            entry = type.GetMethod("GetGameViewSize", Instance);
            add = type.GetMethod("AddCustomSize", Instance);
            remove = type.GetMethod("RemoveCustomSize", Instance);
            if (count == null || entry == null || add == null || remove == null)
                throw Incompatible();

            original = Current;
            zoom = Game.GetField("m_ZoomArea", Instance)?.GetValue(view);
            shownArea = zoom?.GetType().GetProperty("shownArea", Instance);
            originalArea = shownArea?.GetValue(zoom);
        }

        static Exception Incompatible() => new NotSupportedException(
            $"当前编辑器 {Application.unityVersion} 的 Game View 接口不兼容。");

        object At(int i) => entry.Invoke(group, new object[] { i });
        object Current => At((int)Selection.GetValue(view));

        int IndexOf(object size)
        {
            int length = (int)count.Invoke(group, null);
            for (int i = 0; i < length; ++i)
                if (ReferenceEquals(At(i), size)) return i;
            return -1;
        }

        internal Vector2Int RenderSize
        {
            get
            {
                var rt = Texture.GetValue(view) as RenderTexture;
                return rt && rt.IsCreated() ? new Vector2Int(rt.width, rt.height) : Vector2Int.zero;
            }
        }

        internal void CheckOwnership()
        {
            if (!view || MainView.Invoke(null, null) as EditorWindow != view ||
                !ReferenceEquals(Group.GetValue(sizes), group) ||
                (temporary != null && !ReferenceEquals(Current, temporary)))
                throw new InvalidOperationException("Game 视图或分辨率已由外部切换，已停止模拟。");
        }

        internal void SetSize(Vector2Int size)
        {
            CheckOwnership();
            if (temporary == null)
            {
                temporary = Activator.CreateInstance(Size, Instance, null, new object[] {
                    Enum.Parse(Kind, "FixedResolution"), size.x, size.y, "Dartou Preview"
                }, null);
                add.Invoke(group, new[] { temporary });
                int index = IndexOf(temporary);
                if (index < 0) throw Incompatible();
                Select.Invoke(view, new[] { (object)index, temporary });
            }
            else
            {
                // SizeSelectionCallback ignores the already selected index in both editors.
                Width.SetValue(temporary, size.x);
                Height.SetValue(temporary, size.y);
                Fit.Invoke(view, null);
                Resize.Invoke(view, null);
            }
            view.Repaint();
            EditorApplication.QueuePlayerLoopUpdate();
        }

        public void Dispose()
        {
            if (temporary == null) return;
            try
            {
                if (view && ReferenceEquals(Group.GetValue(sizes), group) && ReferenceEquals(Current, temporary))
                {
                    int index = IndexOf(original);
                    if (index < 0) throw new InvalidOperationException("原分辨率已从 Game 视图中移除。");
                    Select.Invoke(view, new[] { (object)index, original });
                    if (originalArea != null && shownArea.CanWrite)
                        shownArea.SetValue(zoom, originalArea);
                    view.Repaint();
                }
            }
            finally
            {
                int index = IndexOf(temporary);
                if (index >= 0) remove.Invoke(group, new object[] { index });
                temporary = null;
                EditorApplication.QueuePlayerLoopUpdate();
            }
        }
    }
}
