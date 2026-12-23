using System;
using UnityEditor;
using UnityEngine;

namespace Dartou.DeviceSimulator
{
    internal static class PreviewController
    {
        static GameViewSession view;
        static GameViewGuides guides;
        static DeviceProfile applied;
        static SafeAreaSimulation simulation;
        static Vector2Int target;
        static Rect? safeArea;
        static double deadline;
        static int consecutiveMatches;

        internal static bool Active => view != null;
        internal static bool Ready { get; private set; }
        internal static bool HasSafeArea => simulation != null;
        internal static string Error { get; private set; }
        // Screen.width in EditorApplication.update can be the focused editor pane's width.
        // The game assembly reads Screen in its own player loop (see the standalone probe).
        internal static Vector2Int Actual => Vector2Int.RoundToInt(Handles.GetMainGameViewSize());
        internal static Vector2Int Rendered => view?.RenderSize ?? Vector2Int.zero;
        internal static Vector2Int Target => target;

        static PreviewController()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingPlayMode || state == PlayModeStateChange.ExitingEditMode)
                    Stop();
            };
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.quitting += Stop;
        }

        internal static void Start(Vector2Int size, RectOffset margins, bool useSafeArea)
        {
            Show(new DeviceProfile {
                width = size.x, height = size.y, simulate = useSafeArea,
                left = margins.left, right = margins.right, top = margins.top, bottom = margins.bottom
            }, size.x > size.y, false);
        }

        internal static void SetGuides(bool enabled)
        {
            guides?.Dispose();
            guides = null;
            if (enabled && Active)
                guides = new GameViewGuides(view.Window, applied, DartouLayoutPreview.LayoutArea);
        }

        internal static void SetDartouLayout(bool enabled, bool correctIOS)
        {
            DartouLayoutPreview.Enabled = enabled;
            DartouLayoutPreview.CorrectIOS = correctIOS;
            if (!Active) return;
            DartouLayoutPreview.Apply(applied);
            if (guides != null) SetGuides(true);
        }

        internal static void Show(DeviceProfile profile, bool landscape, bool showGuides)
        {
            Error = null;
            try { profile.Validate(); }
            catch (Exception ex)
            {
                Error = ex.Message;
                return;
            }
            try
            {
                SetGuides(false);
                simulation?.Dispose();
                simulation = null;
                if (profile.simulate) SafeAreaSimulation.RequireFree();
                if (view == null)
                {
                    view = new GameViewSession();
                    EditorApplication.update += Update;
                }
                Ready = false;
                applied = profile.Copy();
                target = applied.Size;
                safeArea = applied.simulate ? applied.Area : (Rect?)null;
                consecutiveMatches = 0;
                deadline = EditorApplication.timeSinceStartup + 6;
                view.SetSize(target);
                // Install before the next player frame so layout code polling only on
                // a resolution change can read the new safe area in that same frame.
                if (safeArea.HasValue)
                {
                    simulation = new SafeAreaSimulation();
                    simulation.Install(applied, landscape);
                }
                DartouLayoutPreview.Apply(applied);
                SetGuides(showGuides);
            }
            catch (Exception ex) { Fail(ex); }
        }

        static void Update()
        {
            if (!Active) return;
            try
            {
                view.CheckOwnership();
                guides?.Refresh();
                if (Ready)
                {
                    if (Actual != target || Rendered != target)
                        throw new InvalidOperationException("实际渲染尺寸已改变，模拟结束。");
                    if (safeArea.HasValue) simulation.Verify(target, safeArea.Value);
                    return;
                }

                if (EditorApplication.timeSinceStartup > deadline)
                    throw new TimeoutException($"等待 {target} 超时。Game {Actual}，渲染纹理 {Rendered}。请保持 Game 视图可见。");

                consecutiveMatches = Actual == target && Rendered == target ? consecutiveMatches + 1 : 0;
                if (consecutiveMatches < 2) return;

                if (safeArea.HasValue) simulation.Verify(target, safeArea.Value);
                Ready = true;
                EditorApplication.QueuePlayerLoopUpdate();
            }
            catch (Exception ex) { Fail(ex); }
        }

        static void Fail(Exception ex)
        {
            Stop();
            Error = ex.GetBaseException().Message + (Error == null ? "" : " " + Error);
        }

        internal static void Stop()
        {
            EditorApplication.update -= Update;
            Ready = false;
            Error = null;
            try { SetGuides(false); }
            catch (Exception ex) { Error = ex.GetBaseException().Message; }
            applied = null;
            try { DartouLayoutPreview.Clear(); }
            catch (Exception ex) { Error = ex.GetBaseException().Message; }
            try { simulation?.Dispose(); }
            catch (Exception ex) { Error = ex.GetBaseException().Message; }
            try { view?.Dispose(); }
            catch (Exception ex) { Error += " " + ex.GetBaseException().Message; }
            view = null;
            simulation = null;
        }
    }
}
