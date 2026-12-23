using System;
using System.Reflection;
using UnityEngine;
using Window = Dartou.DeviceSimulator.SimulatorWindow;

// Exercises the conversion without a project dependency in the generic test.
internal static class WeixinPreviewProbe
{
    const BindingFlags Static = BindingFlags.NonPublic | BindingFlags.Static;
#pragma warning disable CS0649
    sealed class Margin { public float top, bottom, left, right; }
    sealed class Safe { public double top, bottom, left, right; }
    sealed class Info { public double screenWidth, screenHeight; public Safe safeArea; }
#pragma warning restore CS0649

    static Margin SampleRule(Info info, Margin raw, int width, int height)
    {
        if (info.screenHeight != 812 || info.screenWidth != 375 || info.safeArea.top != 44 ||
            info.safeArea.bottom != 778 || Mathf.Abs(raw.bottom - 34 * width / 375f) > .1f ||
            Mathf.Abs(raw.top - 44 * height / 812f) > .1f)
            throw new Exception("Invalid WeChat point or render-pixel inputs");
        return new Margin { bottom = 38 };
    }

    internal static void Run(Func<string, bool, object> parse, Func<object, string> encode)
    {
        const string json = @"{""friendlyName"":""Apple iPhone X"",""screens"":[{
            ""width"":1125,""height"":2436,""orientations"":[
            {""orientation"":1,""safeArea"":{""x"":0,""y"":102,""width"":1125,""height"":2202}},
            {""orientation"":3,""safeArea"":{""x"":132,""y"":63,""width"":2172,""height"":1062}}]}]}";
        object Read(object o, string key) => o.GetType().GetField(key).GetValue(o);
        var phone = ((Array)parse(encode(parse(json, true)), false)).GetValue(0);
        var profile = Read(phone, "screen");
        var rotated = ((Array)Read(phone, "rotations")).GetValue(0);
        var other = ((Array)parse(json.Replace("Apple iPhone X", "Other"), true)).GetValue(0);
        if ((float)Read(profile, "iosScale") != 3 || (float)Read(rotated, "iosScale") != 3 ||
            (float)Read(Read(other, "screen"), "iosScale") != 0)
            throw new Exception("iOS device detection or profile persistence failed");
        var calculate = typeof(Window).Assembly.GetType("Dartou.DeviceSimulator.WeixinLayout", true)
            .GetMethod("Calculate", Static);
        var rule = typeof(WeixinPreviewProbe).GetMethod(nameof(SampleRule), Static);
        foreach (float ratio in new[] { 2.3f, 0f, 2f })
        {
            var result = (Margin)calculate.Invoke(null, new object[] { rule, profile, ratio, null });
            float expected = ratio == 0 ? 38 : 38 * 3 / ratio;
            if (Mathf.Abs(result.bottom - expected) > .001f || (int)Read(profile, "bottom") != 102)
                throw new Exception("WeChat margin projection or raw area preservation failed");
        }
    }
}
