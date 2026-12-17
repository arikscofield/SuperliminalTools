using UnityEngine;

namespace SuperliminalTools.TASMod;

/// <summary>
/// Runs need mouse sensitivity 1.0 (look values are per-frame deltas scaled by it),
/// and the game stores sensitivity in PlayerPrefs, so forcing it overwrites the
/// player's own setting. This keeps the player's value and puts it back when the run
/// ends.
///
/// The saved value and a "forced" flag live in PlayerPrefs too, so a game closed or
/// crashed mid-run gets its sensitivity back on the next session's first scene load.
/// </summary>
internal static class TASSensitivity
{
    public const float TasValue = 1f;
    private const float GameDefault = 2f;   // PlayerSettingsManager.DefaultMouseSensitivity
    private const string GameKey = "MouseSensitivity";
    private const string SavedKey = "SuperliminalTools_UserMouseSensitivity";
    private const string ForcedKey = "SuperliminalTools_MouseSensitivityForced";

    // Forced by this session (as opposed to left forced by an earlier one).
    private static bool _forcedThisSession;

    /// <summary>True while a run holds the sensitivity at <see cref="TasValue"/>.</summary>
    public static bool Forced => PlayerPrefs.GetInt(ForcedKey, 0) == 1;

    /// <summary>The player's own sensitivity: the saved one while forced, else the game's.</summary>
    public static float User => Forced ? PlayerPrefs.GetFloat(SavedKey, GameDefault) : Current();

    private static PlayerSettingsManager Settings =>
        GameManager.GM != null ? GameManager.GM.GetComponent<PlayerSettingsManager>() : null;

    private static float Current()
    {
        var s = Settings;
        return s != null ? s.GetMouseSensitivity() : PlayerPrefs.GetFloat(GameKey, GameDefault);
    }

    /// <summary>Remember the player's value (once) and set the TAS value.</summary>
    public static void Force()
    {
        if (!Forced)
        {
            PlayerPrefs.SetFloat(SavedKey, Current());
            PlayerPrefs.SetInt(ForcedKey, 1);
            PlayerPrefs.Save();
        }
        _forcedThisSession = true;
        Apply(TasValue);
    }

    /// <summary>Put the player's value back, if a run had forced it.</summary>
    public static void Restore()
    {
        _forcedThisSession = false;
        if (!Forced) return;
        float v = PlayerPrefs.GetFloat(SavedKey, GameDefault);
        PlayerPrefs.SetInt(ForcedKey, 0);
        Apply(v);
        PlayerPrefs.Save();
        Debug.Log($"Restored mouse sensitivity to {v}");
    }

    /// <summary>A previous session ended mid-run: restore what it saved.</summary>
    public static void RecoverIfLeftForced()
    {
        if (!_forcedThisSession && Forced) Restore();
    }

    /// <summary>Set the player's own sensitivity. During a run it applies when the run ends.</summary>
    public static void SetUser(float v)
    {
        if (Forced)
        {
            PlayerPrefs.SetFloat(SavedKey, v);
            PlayerPrefs.Save();
        }
        else
        {
            Apply(v);
            PlayerPrefs.Save();
        }
    }

    private static void Apply(float v)
    {
        // SetMouseSensitivity writes the pref and updates the live MouseLooks.
        var s = Settings;
        if (s != null) s.SetMouseSensitivity(v);
        else PlayerPrefs.SetFloat(GameKey, v);
    }
}
