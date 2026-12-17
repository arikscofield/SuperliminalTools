using SuperliminalTools.TASMod.Demo;
using UnityEngine;
using SuperliminalTools.Components;
using SuperliminalTools.Components.UI;
using SuperliminalTools.Components.Visual;
using SuperliminalTools.Components.Control;

#if LEGACY
using System;
using UnityEngine.Events;
#else
using HarmonyLib;
#endif

namespace SuperliminalTools.TASMod;

public sealed class TASModController : MonoBehaviour
{
#if LEGACY
    public TASModController(IntPtr ptr) : base(ptr) { }
#endif

    public static TASModController Instance { get; private set; }

    private bool _unlimitedRenderDistance;
    
    private bool _hkShowLess;
    private PlaybackState _hkState;
    private bool _hkFrozen;
    private bool _hkValid;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            Debug.LogError("Duplicate TASModController");
            return;
        }

        Instance = this;

        if (DemoRecorder.Instance == null)
        {
            gameObject.AddComponent<DemoRecorder>();
        }
        if (TASConsole.Instance == null)
        {
            gameObject.AddComponent<TASConsole>();
        }
        if (TraceController.Instance == null)
        {
            gameObject.AddComponent<TraceController>();
        }
        if (FreeCamController.Instance == null)
        {
            gameObject.AddComponent<FreeCamController>();
        }
        if (CheckpointVisualizerController.Instance == null)
        {
            gameObject.AddComponent<CheckpointVisualizerController>();
        }
        if (SplitsController.Instance == null)
        {
            gameObject.AddComponent<SplitsController>();
        }
    }

    private void Update()
    {
        HandleHotkeys();
        SetHotkeyText();
    }


    private bool _hkFreeCam, _hkPaused;

    private void SetHotkeyText()
    {
        var showLess = HUDController.Instance.ShowLess;
        var state = DemoRecorder.Instance.State;
        var frozen = DemoRecorder.Instance.Frozen;
        if (_hkValid && showLess == _hkShowLess && state == _hkState && frozen == _hkFrozen
            && _hkFreeCam == FreeCamController.Active && _hkPaused == DemoRecorder.Instance.Paused) return;
        _hkPaused = DemoRecorder.Instance.Paused;
        _hkFreeCam = FreeCamController.Active;
        _hkShowLess = showLess; _hkState = state; _hkFrozen = frozen; _hkValid = true;
        
        
        var output = "";

        if (ToolsMenuOpen)
        {
            // Stays open until F1 / Backspace / `, so several things can be toggled in a row.
            output += "-- Tools --\n";
            output += "F1  Back\n";
            foreach (var item in ToolsMenu)
                output += $"{item.key,-3} {item.label()}\n";
            if (DemoRecorder.Instance.State == PlaybackState.Playing)
                output += "P   " + (DemoRecorder.Instance.Paused ? "Resume" : "Pause") + "\n";
            HUDController.Instance.HotkeyLines = output;
            return;
        }

        var detailString = HUDController.Instance.ShowLess ? "Show More" : "Show Less";

        output += "F1  " + detailString + "\n";

        if (!HUDController.Instance.ShowLess)
        {
            output += "F2  Tools...\n";
            output += "F3  Free Camera" + (FreeCamController.Active ? " (on)" : "") + "\n";

            switch (DemoRecorder.Instance.State)
            {
                case PlaybackState.Recording:
                    output += "F5  Stop\nF7  Reset CP\n";
                    break;
                case PlaybackState.Playing:
                    output += "F5  Stop\nP   " + (DemoRecorder.Instance.Paused ? "Resume" : "Pause") + "\n";
                    break;
                case PlaybackState.Stopped when frozen:
                    output += "F5  Unfreeze\n";
                    break;
                case PlaybackState.Stopped:
                    output += "F4  NoClip\n";
                    output += "F5  Play\nF6  Record\nF7  Record from CP\n";
                    output += "F11 Open\nF12 Save\n";
                    break;
            }

            output += "F9  Flashlight\n";
            output += "+/- Speed Up/Down\n";
            output += "`   Console";
        }

        HUDController.Instance.HotkeyLines = output;
    }


    #region Hotkeys

    /// <summary>F2 opens the tools menu; the next F-key picks from it.</summary>
    public static bool ToolsMenuOpen { get; private set; }
    private static int _menuUsedFrame = -1;

    /// <summary>True when F-keys this frame belong to the tools menu or console,
    /// so DemoRecorder must not also act on them.</summary>
    public static bool HotkeysCaptured =>
        TASConsole.IsOpen || ToolsMenuOpen || _menuUsedFrame == Time.frameCount;

    private static GizmoVisibilityController Giz => GizmoVisibilityController.Instance;
    private static string OnOff(bool on) => on ? "  (on)" : "";

    // Every visual is its own entry; labels are evaluated when the menu is drawn so
    // they show the current state. F1 is reserved for "Back".
    private static readonly (KeyCode key, System.Func<string> label, System.Action run)[] ToolsMenu =
    {
        (KeyCode.F2, () => "Real triggers" + OnOff(TriggerVisualizerController.Instance.Visible), () => TriggerVisualizerController.Instance.Toggle()),
        (KeyCode.F3, () => "Player capsule" + OnOff(Giz.ShowPlayerCapsule), () => Giz.TogglePlayerCapsule()),
        (KeyCode.F4, () => "Mantle check" + OnOff(Giz.ShowMantleCheck), () => Giz.ToggleMantleCheck()),
        (KeyCode.F5, () => "Mantle space" + OnOff(Giz.ShowMantleSpace), () => Giz.ToggleMantleSpace()),
        (KeyCode.F6, () => "Path prediction" + OnOff(Giz.ShowPathProjector), () => Giz.TogglePathProjector()),
        (KeyCode.F7, () => "View distance" + OnOff(Instance._unlimitedRenderDistance), () => Instance.ToggleViewDistance()),
        (KeyCode.F8, () => "Trace" + OnOff(TraceController.Instance.Visible), () => TraceController.Instance.Toggle()),
        (KeyCode.F9, () => "Clear trace", () => TraceController.Instance.Clear()),
        (KeyCode.F10, () => "Checkpoint reset spots" + OnOff(CheckpointVisualizerController.Instance.Visible), () => CheckpointVisualizerController.Instance.Toggle()),
        (KeyCode.F11, () => "Section splits" + OnOff(SplitsController.Instance.Visible), () => SplitsController.Instance.Toggle()),
    };

    internal void ToggleViewDistance()
    {
        _unlimitedRenderDistance = !_unlimitedRenderDistance;
        RenderDistanceController.Instance.SetRenderDistance(_unlimitedRenderDistance ? 999999f : 1000f);
    }

    private void HandleHotkeys()
    {
        if (TASConsole.IsOpen) return;   // keys are being typed into the console

        if (ToolsMenuOpen)
        {
            _menuUsedFrame = Time.frameCount;
            if (Input.GetKeyDown(KeyCode.F1) || Input.GetKeyDown(KeyCode.Backspace) || Input.GetKeyDown(KeyCode.BackQuote))
            {
                ToolsMenuOpen = false;
                _hkValid = false;
                return;
            }
            foreach (var item in ToolsMenu)
            {
                if (!Input.GetKeyDown(item.key)) continue;
                _hkValid = false;   // the label shows the new state
                item.run();
                return;
            }
            return;
        }

        if (Input.GetKeyDown(KeyCode.F1))
        {
            HUDController.Instance.ShowLess = !HUDController.Instance.ShowLess;
        }

        if (Input.GetKeyDown(KeyCode.F2))
        {
            ToolsMenuOpen = true;
            _menuUsedFrame = Time.frameCount;
            _hkValid = false;
            return;
        }

        if (Input.GetKeyDown(KeyCode.F3))
        {
            FreeCamController.Instance.Toggle();
        }

        if (Input.GetKeyDown(KeyCode.F4) && DemoRecorder.Instance.State == PlaybackState.Stopped)
        {
            if (Input.GetKey(KeyCode.LeftShift))
                NoClipController.Instance.ToggleNoClipStyle();
            else
                NoClipController.Instance.ToggleNoClip();
        }

        if (Input.GetKeyDown(KeyCode.F9))
        {
            FlashlightController.Instance.SetEnabled(!FlashlightController.Instance.FlashlightEnabled);
        }

        if (NoClipController.Instance.NoClipEnabled)
        {
            NoClipController.Instance.ChangeSpeed(Input.mouseScrollDelta.y);
        }
    }

    #endregion
}
