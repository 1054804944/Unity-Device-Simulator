using System;
using UnityEngine;
using Dartou.DeviceSimulator;

// Standalone check of the same state machine used by the development player.
internal static class GestureProbe
{
    static readonly CaptureGesture Gesture = new CaptureGesture();
    static readonly Vector2 A = new Vector2(30, 60), B = new Vector2(320, 460);

    static void Check(bool condition)
    {
        if (!condition) throw new Exception("Unexpected capture gesture state");
    }

    static bool Hold(float time) => Gesture.Hold(1, A, 2, B, time, 1000);

    static void Start()
    {
        Gesture.ResetTouches(0);
        Gesture.ResetTouches(1);
        Check(!Hold(0));
    }

    public static void Main()
    {
        Start();
        Check(!Hold(1.49f));
        Check(Gesture.Hold(2, B, 1, A, 1.5f, 1000));
        Check(!Hold(3));
        Gesture.ResetTouches(1);
        Check(!Hold(5));
        Start();
        Check(!Gesture.Hold(1, A, 2, new Vector2(320, 491), .5f, 1000));
        Check(!Hold(2));
        Start();
        Gesture.ResetTouches(3);
        Check(!Hold(2));
        Start();
        Check(!Gesture.Hold(1, A, 3, B, 2, 1000));
        Start();
        Gesture.Cancel();
        Check(!Hold(2));
        Start();
        Check(Hold(1.6f));
        Console.WriteLine("PASS hold, finger order, release, movement, extra touch, replacement, cancel, re-arm");
    }
}
