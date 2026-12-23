using UnityEngine;

// Ordinary game assembly. No reference to the simulator or UnityEditor.
public sealed class ScreenReader : MonoBehaviour
{
    public static Vector2Int screen, cameraSize, device;
    public static Rect safe, deviceSafe, safeAtResize;
    public static int frames;
    public static float dpi;
    public static Rect[] cutouts;
    Camera source;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Run()
    {
        // Keep the isolated test running if the user switches to another app.
        Application.runInBackground = true;
        frames = 0;
        screen = default;
        var host = new GameObject("M0 screen reader");
        var reader = host.AddComponent<ScreenReader>();
        reader.source = host.AddComponent<Camera>();
        reader.source.clearFlags = CameraClearFlags.SolidColor;
        reader.source.backgroundColor = new Color(0.1f, 0.2f, 0.4f);
    }

    void LateUpdate()
    {
        var size = new Vector2Int(Screen.width, Screen.height);
        if (screen != size) safeAtResize = Screen.safeArea;
        screen = size;
        cameraSize = new Vector2Int(source.pixelWidth, source.pixelHeight);
        safe = Screen.safeArea;
        cutouts = Screen.cutouts;
        dpi = Screen.dpi;
        device = new Vector2Int(UnityEngine.Device.Screen.width, UnityEngine.Device.Screen.height);
        deviceSafe = UnityEngine.Device.Screen.safeArea;
        ++frames;
    }
}
