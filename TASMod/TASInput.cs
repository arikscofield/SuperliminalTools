using HarmonyLib;
using SuperliminalTools.TASMod.Demo;
using System.Linq;

namespace SuperliminalTools.TASMod;

/// <summary>
/// Static class that intercepts all game input polling and changes results via the hooked-up
/// DemoRecorder.
/// </summary>
internal static class TASInput
{
    internal static bool blockAllInput = false;
    internal static bool passthrough = true;
    internal static bool disablePause = false;
    private static DemoRecorder recording;

    internal static bool GetButton(string actionName, bool originalResult)
    {
        if (Bench.Active) Bench.InputPolls++;
        if (blockAllInput || IsCaptured(actionName)) return false;

        return passthrough || !DemoActions.Buttons.Contains(actionName)
            ? originalResult
            : recording.GetRecordedButton(actionName);
    }
    internal static bool GetButtonDown(string actionName, bool originalResult)
    {
        if (Bench.Active) Bench.InputPolls++;
        if (blockAllInput || IsCaptured(actionName)) return false;

        if (actionName == "Pause" && disablePause)
            return false;

        return passthrough || !DemoActions.Buttons.Contains(actionName)
            ? originalResult
            : recording.GetRecordedButtonDown(actionName);
    }

    internal static bool GetButtonUp(string actionName, bool originalResult)
    {
        if (Bench.Active) Bench.InputPolls++;
        if (blockAllInput || IsCaptured(actionName)) return false;

        return passthrough || !DemoActions.Buttons.Contains(actionName)
            ? originalResult
            : recording.GetRecordedButtonUp(actionName);
    }

    // Real (un-overridden) mouse look this frame, for the free camera.
    private static float _realLookH, _realLookV;
    private static int _realLookFrame = -1;
    internal static float RealLookH => _realLookFrame == UnityEngine.Time.frameCount ? _realLookH : 0f;
    internal static float RealLookV => _realLookFrame == UnityEngine.Time.frameCount ? _realLookV : 0f;

    // Game input reads idle while the console or the free camera has the keyboard
    // (only when the player is live; playback ignores real input anyway).
    // The console takes everything. The free camera takes only the player's own
    // controls (the demo columns), so Pause / menu actions still work: Esc opens and
    // closes the pause menu as usual.
    private static bool IsCaptured(string actionName)
    {
        if (!passthrough) return false;
        if (TASConsole.CapturingInput) return true;
        return FreeCamController.Active
            && (DemoActions.Buttons.Contains(actionName) || DemoActions.Axes.Contains(actionName));
    }

    internal static float GetAxis(string actionName, float originalResult)
    {
        if (Bench.Active) Bench.InputPolls++;
        if (actionName == "Look Horizontal") { _realLookH = originalResult; _realLookFrame = UnityEngine.Time.frameCount; }
        else if (actionName == "Look Vertical") { _realLookV = originalResult; _realLookFrame = UnityEngine.Time.frameCount; }
        if (blockAllInput || IsCaptured(actionName)) return 0f;

        return passthrough || !DemoActions.Axes.Contains(actionName)
            ? originalResult
            : recording.
                GetRecordedAxis(actionName);
    }

    public static void StartPlayback(DemoRecorder recordingToPlay)
    {
        recording = recordingToPlay;
        passthrough = false;
    }

    public static void StopPlayback()
    {
        recording = null;
        passthrough = true;
    }
}

[HarmonyPatch(typeof(Rewired.Player), nameof(Rewired.Player.GetButton))]
[HarmonyPatch([typeof(string)])]
public class GetButtonPatch
{
    static void Postfix(string actionName, ref bool __result)
    {
        __result = TASInput.GetButton(actionName, __result);
    }
}

[HarmonyPatch(typeof(Rewired.Player), nameof(Rewired.Player.GetButtonDown))]
[HarmonyPatch([typeof(string)])]
public class GetButtonDownPatch
{
    static void Postfix(string actionName, ref bool __result)
    {
        __result = TASInput.GetButtonDown(actionName, __result);
    }
}

[HarmonyPatch(typeof(Rewired.Player), nameof(Rewired.Player.GetButtonUp))]
[HarmonyPatch([typeof(string)])]
public class GetButtonUpPatch
{
    static void Postfix(string actionName, ref bool __result)
    {
        __result = TASInput.GetButtonUp(actionName, __result);
    }
}

[HarmonyPatch(typeof(Rewired.Player), nameof(Rewired.Player.GetAxis))]
[HarmonyPatch([typeof(string)])]
public class GetAxisPatch
{
    static void Postfix(string actionName, ref float __result)
    {
        __result = TASInput.GetAxis(actionName, __result);
    }
}