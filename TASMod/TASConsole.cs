using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SuperliminalTools.Components;
using SuperliminalTools.Components.Control;
using SuperliminalTools.Components.UI;
using SuperliminalTools.Components.Visual;
using SuperliminalTools.TASMod.Demo;
using UnityEngine;
using UnityEngine.UI;

namespace SuperliminalTools.TASMod;

/// <summary>
/// In-game command console for TAS mode. ` (backquote) opens and closes it.
///
/// While it is open, every key goes to the console: the mod's hotkeys are skipped and
/// the game's own input (Rewired) reads as idle unless a demo is playing back, which
/// ignores live input anyway.
///
/// The input line is a small editor (cursor, word jumps, history, completion, paste)
/// and the log scrolls back (PgUp/PgDn, wheel); see the Input / UI region.
///
/// `bind KEY command...` runs a console command when KEY is pressed with the console
/// closed. Binds are extra: the built-in F-key hotkeys stay as they are. Binds are
/// saved to &lt;game&gt;/SuperliminalTools_binds.txt (one "KEY command" per line).
/// </summary>
public class TASConsole : MonoBehaviour
{
#if LEGACY
    public TASConsole(IntPtr ptr) : base(ptr) { }
#endif
    public static TASConsole Instance { get; private set; }
    public static bool IsOpen { get; private set; }

    private const KeyCode ToggleKey = KeyCode.BackQuote;
    private const int MaxLog = 2000;   // scrollback lines kept

    private class Command
    {
        public string Usage;
        public string Help;
        public Action<string[]> Run;
    }

    private readonly Dictionary<string, Command> _commands = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<KeyCode, string> _binds = new();
    private readonly List<string> _log = new();
    private readonly List<string> _history = new();
    private int _historyPos;
    private string _input = "";
    private int _caret;          // insertion point in _input
    private int _scroll;         // log lines scrolled back from the bottom (0 = newest)
    private float _blinkStart;
    private int _closedFrame = -1;
    private long _printed;       // lines ever printed (the log itself is trimmed)

    private Text _text;        // log
    private Text _inputText;   // "> " + input line
    private Image _caretImg;
    private GameObject _root;

    private static string BindsPath =>
        Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "SuperliminalTools_binds.txt");

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            Debug.LogError("Duplicate TASConsole");
            return;
        }
        Instance = this;
        RegisterCommands();
        LoadBinds();
        Print("TAS console. Type 'help' for commands. ` closes.");
    }

    private static string AutoexecPath =>
        Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "SuperliminalTools_autoexec.txt");

    // Commands in <game>/SuperliminalTools_autoexec.txt run once at startup (after
    // every component's Awake), e.g. to keep trace_width / trace_colors settings.
    private void Start()
    {
        try
        {
            if (!File.Exists(AutoexecPath)) return;
            foreach (var raw in File.ReadAllLines(AutoexecPath))
            {
                var line = raw.Trim();
                if (line.Length > 0 && !line.StartsWith("#")) Execute(line);
            }
        }
        catch (Exception e) { Debug.LogError("[Console] autoexec failed: " + e.Message); }
    }

    #region Commands

    private void Add(string name, string usage, string help, Action<string[]> run) =>
        _commands[name] = new Command { Usage = usage, Help = help, Run = run };

    private static DemoRecorder Rec => DemoRecorder.Instance;

    private void RegisterCommands()
    {
        Add("help", "help [command|text]", "list commands; one command's usage; or the commands whose name or help contains text", a =>
        {
            if (a.Length > 0 && _commands.TryGetValue(a[0], out var c))
            {
                Print($"{c.Usage}  -  {c.Help}");
                return;
            }
            var filter = a.Length > 0 ? string.Join(" ", a) : null;
            int n = 0;
            foreach (var kv in _commands.OrderBy(k => k.Key))
            {
                if (filter != null
                    && kv.Key.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0
                    && kv.Value.Help.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                Print($"{kv.Value.Usage,-28} {kv.Value.Help}");
                n++;
            }
            if (filter != null && n == 0) Print($"no command matches '{filter}'");
            else if (filter == null) Print("PgUp/PgDn or the mouse wheel scroll; 'help <text>' searches.");
        });
        Add("clear", "clear", "clear the console (Ctrl+L)", _ => { _log.Clear(); _scroll = 0; });

        Add("bind", "bind <key> [command | \"cmd; cmd\"]", "run a command when a key is pressed (KeyCode name or alias: F8, T, 1, kp3, shift, rctrl, esc, pgup, up, lmb, mb4/back, mb5/forward, - ...); quote to bind several; no command shows the key's bind", a =>
        {
            if (a.Length == 1 && TryParseKey(a[0], out var shown))
            {
                Print(_binds.TryGetValue(shown, out var cur) ? $"{KeyName(shown)} -> {cur}" : $"{KeyName(shown)} isn't bound");
                return;
            }
            if (a.Length < 2) { Print("usage: bind <key> <command...>"); return; }
            if (!TryParseKey(a[0], out var key)) { Print($"unknown key '{a[0]}'"); return; }
            if (key == ToggleKey) { Print("that key opens the console"); return; }
            var was = _binds.TryGetValue(key, out var prev) ? prev : null;
            _binds[key] = string.Join(" ", a.Skip(1));
            SaveBinds();
            Print($"{KeyName(key)} -> {_binds[key]}" + (was != null ? $"   (replaces: {was}; quote to bind several: bind {key} \"a; b\")" : ""));
        });
        Add("unbind", "unbind <key>", "remove a key binding", a =>
        {
            if (a.Length < 1 || !TryParseKey(a[0], out var key)) { Print("usage: unbind <key>"); return; }
            Print(_binds.Remove(key) ? $"unbound {KeyName(key)}" : $"{KeyName(key)} wasn't bound");
            SaveBinds();
        });
        Add("binds", "binds", "list key bindings", _ =>
        {
            if (_binds.Count == 0) Print("no bindings");
            foreach (var kv in _binds) Print($"{KeyName(kv.Key),-12} {kv.Value}");
        });

        // Playback / recording (same as the hotkeys)
        Add("play", "play", "start playback of the opened file (F5)", _ => Rec.StartPlayback());
        Add("toggle", "toggle", "exactly what F5 does: stop recording/playback, unfreeze, or play (bind this to move F5)", _ => Rec.PrimaryAction());
        Add("stop", "stop", "stop playback or recording, or unfreeze", _ =>
        {
            if (Rec.State == PlaybackState.Recording) Rec.StopRecording();
            else if (Rec.State == PlaybackState.Playing) Rec.StopPlayback();
            else if (Rec.Frozen) Rec.Unfreeze();
        });
        Add("record", "record", "start recording (F6)", _ => Rec.StartRecording());
        Add("record_cp", "record_cp", "record from the current checkpoint (F7)", _ => Rec.StartRecordingFromCheckpoint());
        Add("open", "open", "open a demo or script (F11)", _ => DemoRecorder.WithUnlockedCursor(Rec.OpenDemo));
        Add("save", "save", "save the recording as CSV (F12)", _ => DemoRecorder.WithUnlockedCursor(Rec.SaveDemo));
        Add("unfreeze", "unfreeze", "resume after tas.freeze()", _ => Rec.Unfreeze());
        Add("speed", "speed <x>", "set playback speed multiplier, e.g. speed 3", a =>
        {
            if (a.Length < 1 || !TryFloat(a[0].TrimEnd('x', 'X'), out var x) || x <= 0) { Print("usage: speed <x>"); return; }
            Rec.SetCustomSpeed(x);
            Print($"speed {x}x");
        });
        Add("ff_preview", "ff_preview <min_hz> [max_hz]", "fast-forward preview rate: max_hz just above 2x, falling to min_hz at 10x (0 = blank); default 10 50", a =>
        {
            if (a.Length < 1 || !TryFloat(a[0], out var lo) || lo < 0
                || (a.Length > 1 && (!TryFloat(a[1], out var hi0) || hi0 < lo)))
            {
                Print($"ff_preview = {RenderDistanceController.PreviewHzMin} {RenderDistanceController.PreviewHzMax}  (frames drawn per real second at 10x / just above 2x)");
                return;
            }
            RenderDistanceController.PreviewHzMin = lo;
            if (a.Length > 1 && TryFloat(a[1], out var hi)) RenderDistanceController.PreviewHzMax = hi;
            Rec.ReapplySpeed();
            Print($"ff_preview = {RenderDistanceController.PreviewHzMin} {RenderDistanceController.PreviewHzMax}");
        });
        Add("ff_edit", "ff_edit [lines|off] [speed]", "after saving a Lua script, replay fast until <lines> lines above the first changed line (default speed 20x; a script's tas.ff_to_edit overrides this)", a =>
        {
            if (a.Length < 1)
            {
                Print(DemoRecorder.EditFfLines < 0 ? "ff_edit = off"
                    : $"ff_edit = {DemoRecorder.EditFfLines} lines before the edit, at {DemoRecorder.EditFfSpeed}x");
                return;
            }
            if (a[0] == "off") { DemoRecorder.EditFfLines = -1; Print("ff_edit off"); return; }
            if (!TryFloat(a[0], out var n) || n < 0) { Print("usage: ff_edit [lines|off] [speed]"); return; }
            float sp = DemoRecorder.EditFfSpeed;
            if (a.Length > 1 && (!TryFloat(a[1], out sp) || sp <= 0)) { Print("usage: ff_edit [lines|off] [speed]"); return; }
            DemoRecorder.EditFfLines = (int)n;
            DemoRecorder.EditFfSpeed = sp;
            Print($"ff_edit = {(int)n} lines before the edit, at {sp}x (from the next run)");
        });
        Add("faster", "faster", "next speed step (= or ])", _ => Rec.IncreasePlaybackSpeed());
        Add("slower", "slower", "previous speed step (- or [)", _ => Rec.DecreasePlaybackSpeed());

        // Visuals / tools
        Add("hud", "hud", "toggle the extra HUD info (F1)", _ => HUDController.Instance.ShowLess = !HUDController.Instance.ShowLess);
        Add("renderdist", "renderdist <n>", "set render distance (F2 F7 toggles 1000 / unlimited)", a =>
        {
            if (a.Length < 1 || !TryFloat(a[0], out var d) || d <= 0) { Print("usage: renderdist <n>"); return; }
            RenderDistanceController.Instance.SetRenderDistance(d);
        });
        // Each visual is its own command (no grouping).
        // Looked up when run: the controller may not exist yet while commands register.
        GizmoVisibilityController Giz() => GizmoVisibilityController.Instance;
        Add("capsule", "capsule", "player capsule collider, blue (F2 F3)", _ => Giz().TogglePlayerCapsule());
        Add("mantle_check", "mantle_check", "mantle trigger on PlayerLerpMantle (F2 F4)", _ => Giz().ToggleMantleCheck());
        Add("mantle_space", "mantle_space", "mantle trigger on PlayerLerpMantle's parent (F2 F5)", _ => Giz().ToggleMantleSpace());
        Add("pathpredict", "pathpredict", "landing prediction capsule (F2 F6)", _ => Giz().TogglePathProjector());
        Add("triggers", "triggers", "the game's real trigger colliders, cyan (F2 F2)", _ =>
        {
            TriggerVisualizerController.Instance.Toggle();
            Print("real trigger shapes " + (TriggerVisualizerController.Instance.Visible ? "on" : "off"));
        });
        Add("trigger_hover", "trigger_hover", "toggle the HUD info for the trigger under the crosshair (while triggers are shown)", _ =>
        {
            TriggerVisualizerController.HoverEnabled = !TriggerVisualizerController.HoverEnabled;
            Print("trigger hover " + (TriggerVisualizerController.HoverEnabled ? "on" : "off"));
        });
        Add("trigger_info", "trigger_info", "print everything about the trigger under the crosshair: path, components, every field", _ =>
        {
            var col = TriggerVisualizerController.Instance.HoveredCollider;
            if (!TriggerVisualizerController.Instance.Visible) { Print("turn on 'triggers' (F2 F2) and aim at one"); return; }
            if (col == null) { Print("no trigger under the crosshair"); return; }
            foreach (var line in ObjectDumper.Dump(col.gameObject)) Print(line);
        });
        Add("checkpoints", "checkpoints", "show where a reset to each checkpoint puts the player (F2 F10)", _ =>
        {
            CheckpointVisualizerController.Instance.Toggle();
            Print("checkpoint reset spots " + (CheckpointVisualizerController.Instance.Visible ? "on" : "off"));
        });
        Add("checkpoints_label_size", "checkpoints_label_size <x>", "size multiplier for the checkpoint labels (default 1)", a =>
        {
            if (a.Length < 1 || !TryFloat(a[0], out var v) || v <= 0) { Print($"checkpoints_label_size = {CheckpointVisualizerController.LabelSize}"); return; }
            CheckpointVisualizerController.LabelSize = v;
        });
        Add("checkpoint_list", "checkpoint_list", "print every active checkpoint, its index and where a reset to it goes", _ =>
        {
            var active = CheckpointVisualizerController.ActiveCheckpoints();
            var ordered = active.OrderBy(c => { int i = CheckpointVisualizerController.IndexOf(c); return i < 0 ? int.MaxValue : i; });
            foreach (var cp in ordered) Print(CheckpointVisualizerController.Describe(cp));
            if (active.Length == 0) Print("no active checkpoints");
        });
        Add("noclip", "noclip", "toggle noclip (F4; only while stopped)", _ =>
        {
            if (Rec.State == PlaybackState.Stopped) NoClipController.Instance.ToggleNoClip();
        });
        Add("splits", "splits", "toggle the section splits panel, top right (F2 F11)", _ =>
        {
            SplitsController.Instance.Toggle();
            Print("section splits " + (SplitsController.Instance.Visible ? "on" : "off"));
        });
        Add("trace", "trace", "toggle the speed-coloured path trace (F2 F8)", _ => TraceController.Instance.Toggle());
        Add("trace_clear", "trace_clear", "erase the current trace (F2 F9)", _ => TraceController.Instance.Clear());
        Add("trace_base", "trace_base <speed>", "normal max speed at scale 1 (white on the trace; default 4)", a =>
        {
            if (a.Length < 1 || !TryFloat(a[0], out var v) || v <= 0) { Print($"trace_base = {TraceController.Baseline}"); return; }
            TraceController.Baseline = v;
            Print($"trace_base = {v} (applies to new trace points)");
        });
        Add("trace_width", "trace_width <w>", "trace thickness in world units (0 = thin 1-pixel line; try 0.03)", a =>
        {
            if (a.Length < 1 || !TryFloat(a[0], out var w) || w < 0) { Print($"trace_width = {TraceController.Width}"); return; }
            TraceController.Width = w;
            TraceController.Instance.RebuildAll();
        });
        Add("trace_colors", "trace_colors <red> <green>", "speed (fraction of normal) where the trace is fully red / fully green; default 0.5 1.25", a =>
        {
            if (a.Length < 2 || !TryFloat(a[0], out var r) || !TryFloat(a[1], out var g) || r >= 1f || g <= 1f)
            {
                Print($"trace_colors = {TraceController.RedAt} {TraceController.GreenAt}  (red < 1 < green; e.g. trace_colors 0.8 1.05)");
                return;
            }
            TraceController.RedAt = r; TraceController.GreenAt = g;
            TraceController.Instance.RebuildAll();
        });
        Add("trace_hover", "trace_hover <hud|trace|both|off>", "where to show info for the trace point under the crosshair", a =>
        {
            if (a.Length < 1 || !System.Enum.GetNames(typeof(TraceController.HoverMode)).Any(n => n.Equals(a[0], StringComparison.OrdinalIgnoreCase)))
            {
                Print($"trace_hover = {TraceController.Hover.ToString().ToLower()}");
                return;
            }
            TraceController.Hover = (TraceController.HoverMode)Enum.Parse(typeof(TraceController.HoverMode), a[0], true);
        });
        Add("trace_dots", "trace_dots <size>", "size of the per-frame dots (0 = none; default 0.05)", a =>
        {
            if (a.Length < 1 || !TryFloat(a[0], out var v) || v < 0) { Print($"trace_dots = {TraceController.DotSize}"); return; }
            TraceController.DotSize = v;
            TraceController.Instance.RebuildAll();
        });
        Add("trace_hover_angle", "trace_hover_angle <deg>", "how close the crosshair must be to a frame dot (default 3)", a =>
        {
            if (a.Length < 1 || !TryFloat(a[0], out var v) || v <= 0) { Print($"trace_hover_angle = {TraceController.HoverAngle}"); return; }
            TraceController.HoverAngle = v;
        });
        Add("trace_label_size", "trace_label_size <x>", "size multiplier for the floating hover text (default 1)", a =>
        {
            if (a.Length < 1 || !TryFloat(a[0], out var v) || v <= 0) { Print($"trace_label_size = {TraceController.LabelSize}"); return; }
            TraceController.LabelSize = v;
        });
        Add("pause", "pause", "pause / resume playback (P)", _ => Rec.TogglePause());
        Add("freecam", "freecam", "toggle the detached camera (F3)", _ => FreeCamController.Instance.Toggle());
        Add("sens", "sens [x]", "show or set your mouse sensitivity (the game's setting; runs use 1 and put yours back after)", a =>
        {
            if (a.Length < 1)
            {
                Print(TASSensitivity.Forced
                    ? $"sens = {TASSensitivity.User} (run in progress at {TASSensitivity.TasValue}; yours comes back when it stops)"
                    : $"sens = {TASSensitivity.User}");
                return;
            }
            if (!TryFloat(a[0], out var v) || v <= 0) { Print("usage: sens <x>  (x > 0)"); return; }
            TASSensitivity.SetUser(v);
            Print(TASSensitivity.Forced ? $"sens = {v} (applies when the run stops)" : $"sens = {v}");
        });
        Add("freecam_pos", "freecam_pos", "print the free camera's position and facing (also on the HUD while it's on)", _ =>
        {
            if (!FreeCamController.Active) { Print("free camera is off (F3)"); return; }
            var p = FreeCamController.Position;
            var r = FreeCamController.Rotation.eulerAngles;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            Print(string.Format(inv, "freecam pos {0:0.0000} {1:0.0000} {2:0.0000}  yaw {3:0.00000}  pitch {4:0.00000}", p.x, p.y, p.z, r.y, r.x));
        });
        Add("freecam_sens", "freecam_sens <x>", "free camera mouse sensitivity (default 1.5)", a =>
        {
            if (a.Length < 1 || !TryFloat(a[0], out var v) || v <= 0) { Print($"freecam_sens = {FreeCamController.LookScale}"); return; }
            FreeCamController.LookScale = v;
        });
        Add("flashlight", "flashlight", "toggle the flashlight (F9)", _ =>
            FlashlightController.Instance.SetEnabled(!FlashlightController.Instance.FlashlightEnabled));
    }

    public void Execute(string line)
    {
        // ';' separates commands. Quotes group: a ';' or space inside "..." doesn't split,
        // and the quoted text is one argument. So `bind g "stop; unfreeze"; trace` binds
        // both commands to g and then runs `trace` right away.
        foreach (var part in SplitUnquoted(line))
        {
            var args = Tokenize(part);
            if (args.Length == 0) continue;
            if (!_commands.TryGetValue(args[0], out var cmd))
            {
                Print($"unknown command '{args[0]}' (try 'help')");
                continue;
            }
            try { cmd.Run(args.Skip(1).ToArray()); }
            catch (Exception e)
            {
                Print($"{args[0]} failed: {e.Message}");
                Debug.LogError(e.ToString());
            }
        }
    }

    /// <summary>Splits on ';' outside double quotes (the quotes are kept for Tokenize).</summary>
    private static List<string> SplitUnquoted(string line)
    {
        var parts = new List<string>();
        bool quoted = false;
        int start = 0;
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '"') quoted = !quoted;
            else if (line[i] == ';' && !quoted)
            {
                parts.Add(line.Substring(start, i - start));
                start = i + 1;
            }
        }
        parts.Add(line.Substring(start));
        return parts;
    }

    /// <summary>Splits on whitespace outside double quotes; quotes are removed, and "" is an empty argument.</summary>
    private static string[] Tokenize(string part)
    {
        var args = new List<string>();
        var cur = new System.Text.StringBuilder();
        bool quoted = false, inToken = false;
        foreach (char c in part)
        {
            if (c == '"') { quoted = !quoted; inToken = true; }
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (inToken) { args.Add(cur.ToString()); cur.Clear(); inToken = false; }
            }
            else { cur.Append(c); inToken = true; }
        }
        if (inToken) args.Add(cur.ToString());
        return args.ToArray();
    }

    #endregion

    #region Binds

    private static readonly string[] KeypadPrefixes = ["numpad", "num", "kp"];

    // Short names for KeyCodes whose Unity names are long or not obvious. Matched case-insensitively,
    // before the KeyCode names themselves (which also still work: LeftShift, Alpha1, ...).
    // Plain shift/ctrl/alt mean the left one, as that's the one people usually press.
    private static readonly Dictionary<string, KeyCode> KeyAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["shift"] = KeyCode.LeftShift, ["lshift"] = KeyCode.LeftShift, ["rshift"] = KeyCode.RightShift,
        ["ctrl"] = KeyCode.LeftControl, ["control"] = KeyCode.LeftControl,
        ["lctrl"] = KeyCode.LeftControl, ["rctrl"] = KeyCode.RightControl,
        ["alt"] = KeyCode.LeftAlt, ["lalt"] = KeyCode.LeftAlt, ["ralt"] = KeyCode.RightAlt, ["altgr"] = KeyCode.AltGr,
        ["win"] = KeyCode.LeftWindows, ["lwin"] = KeyCode.LeftWindows, ["rwin"] = KeyCode.RightWindows,
        ["esc"] = KeyCode.Escape, ["enter"] = KeyCode.Return, ["ret"] = KeyCode.Return,
        ["bksp"] = KeyCode.Backspace, ["del"] = KeyCode.Delete, ["ins"] = KeyCode.Insert,
        ["pgup"] = KeyCode.PageUp, ["pgdn"] = KeyCode.PageDown, ["pgdown"] = KeyCode.PageDown,
        ["caps"] = KeyCode.CapsLock, ["capslock"] = KeyCode.CapsLock,
        ["up"] = KeyCode.UpArrow, ["down"] = KeyCode.DownArrow, ["left"] = KeyCode.LeftArrow, ["right"] = KeyCode.RightArrow,
        ["lmb"] = KeyCode.Mouse0, ["rmb"] = KeyCode.Mouse1, ["mmb"] = KeyCode.Mouse2,
        // Unity numbers mouse buttons from 0 (Mouse0 = left), so the side buttons that
        // Windows and most games call mouse 4/5 are Unity's Mouse3 (back) and Mouse4
        // (forward); Unity's Mouse5/Mouse6 are a 6th/7th button. These names use the
        // usual numbering. The KeyCode names (Mouse3, Mouse4, ...) still mean Unity's.
        ["mb4"] = KeyCode.Mouse3, ["mouseback"] = KeyCode.Mouse3, ["back"] = KeyCode.Mouse3, ["xbutton1"] = KeyCode.Mouse3,
        ["mb5"] = KeyCode.Mouse4, ["mouseforward"] = KeyCode.Mouse4, ["forward"] = KeyCode.Mouse4, ["xbutton2"] = KeyCode.Mouse4,
        ["-"] = KeyCode.Minus, ["="] = KeyCode.Equals, ["["] = KeyCode.LeftBracket, ["]"] = KeyCode.RightBracket,
        ["'"] = KeyCode.Quote, [","] = KeyCode.Comma, ["."] = KeyCode.Period, ["/"] = KeyCode.Slash, ["\\"] = KeyCode.Backslash,
        ["semicolon"] = KeyCode.Semicolon, // ';' itself separates console commands
        ["kp+"] = KeyCode.KeypadPlus, ["kp-"] = KeyCode.KeypadMinus, ["kp*"] = KeyCode.KeypadMultiply,
        ["kp/"] = KeyCode.KeypadDivide, ["kp."] = KeyCode.KeypadPeriod, ["kpenter"] = KeyCode.KeypadEnter,
    };

    /// <summary>A key's KeyCode name for console output, with the mouse side buttons labelled.</summary>
    private static string KeyName(KeyCode k) => k switch
    {
        KeyCode.Mouse3 => "Mouse3 (back, mb4)",
        KeyCode.Mouse4 => "Mouse4 (forward, mb5)",
        _ => k.ToString(),
    };

    private static bool TryParseKey(string s, out KeyCode key)
    {
        key = KeyCode.None;
        if (string.IsNullOrEmpty(s)) return false;
        // A bare digit means the number-row key (KeyCode has no "1"; it's Alpha1).
        if (s.Length == 1 && s[0] >= '0' && s[0] <= '9')
        {
            key = KeyCode.Alpha0 + (s[0] - '0');
            return true;
        }
        if (KeyAliases.TryGetValue(s, out key)) return true;
        // Numpad digits: kp1, num1, numpad1 -> Keypad1.
        foreach (var prefix in KeypadPrefixes)
        {
            if (s.Length == prefix.Length + 1 && s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && s[prefix.Length] >= '0' && s[prefix.Length] <= '9')
            {
                key = KeyCode.Keypad0 + (s[prefix.Length] - '0');
                return true;
            }
        }
        // Enum.Parse accepts numeric strings as raw values ("8" -> Backspace, "9" -> Tab), so refuse them.
        if (char.IsDigit(s[0]) || s[0] == '-' || s[0] == '+') return false;
        try
        {
            key = (KeyCode)Enum.Parse(typeof(KeyCode), s, true);
            return Enum.IsDefined(typeof(KeyCode), key) && key != KeyCode.None;
        }
        catch (Exception)
        {
            key = KeyCode.None;
            return false;
        }
    }

    private static bool TryFloat(string s, out float f) =>
        float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f);

    private void LoadBinds()
    {
        try
        {
            if (!File.Exists(BindsPath)) return;
            foreach (var raw in File.ReadAllLines(BindsPath))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int sp = line.IndexOf(' ');
                if (sp < 0 || !TryParseKey(line.Substring(0, sp), out var key)) continue;
                _binds[key] = line.Substring(sp + 1).Trim();
            }
        }
        catch (Exception e) { Debug.LogError("[Console] failed to load binds: " + e.Message); }
    }

    private void SaveBinds()
    {
        try
        {
            var lines = new List<string> { "# KEY command   (written by the TAS console's bind/unbind)" };
            lines.AddRange(_binds.Select(kv => $"{kv.Key} {kv.Value}"));
            File.WriteAllLines(BindsPath, lines.ToArray());
        }
        catch (Exception e) { Print("failed to save binds: " + e.Message); }
    }

    #endregion

    #region Input / UI

    // Line editor: Left/Right (Ctrl = by word), Home/End, Backspace/Delete (Ctrl = word),
    // Up/Down history, Tab completes, Esc clears the line (or closes when it is empty),
    // Ctrl+V pastes (Mono builds), Ctrl+L clears the log.
    // Scrollback: PgUp/PgDn, mouse wheel, Shift+Up/Down one line, Ctrl+Home/End top/bottom.
    // Held navigation keys repeat. inputString already repeats typed characters.

    private const float RepeatDelay = 0.4f, RepeatRate = 0.035f;
    private KeyCode _repeatKey = KeyCode.None;
    private float _repeatAt;

    private static bool Ctrl => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
    private static bool Shift => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

    /// <summary>Key pressed this frame, or held long enough to auto-repeat.</summary>
    private bool Pressed(KeyCode k)
    {
        float now = Time.unscaledTime;
        if (Input.GetKeyDown(k))
        {
            _repeatKey = k;
            _repeatAt = now + RepeatDelay;
            return true;
        }
        if (_repeatKey == k && Input.GetKey(k) && now >= _repeatAt)
        {
            _repeatAt = now + RepeatRate;
            return true;
        }
        return false;
    }

    private void Update()
    {
        if (Input.GetKeyDown(ToggleKey))
        {
            SetOpen(!IsOpen);
            return;
        }

        if (!IsOpen)
        {
            // Like the F-keys: while the tools menu owns the keys (or picked an item this
            // frame), binds don't fire, so a menu pick can't also start playback.
            if (TASModController.HotkeysCaptured) return;
            // Snapshot first: a bound command may itself bind/unbind.
            foreach (var cmd in _binds.Where(kv => Input.GetKeyDown(kv.Key)).Select(kv => kv.Value).ToList())
                Execute(cmd);
            return;
        }

        bool edited = false;
        foreach (char c in Input.inputString)
        {
            switch (c)
            {
                case '`':
                    break;
                case '\b':
                    if (_caret > 0) { _input = _input.Remove(_caret - 1, 1); _caret--; }
                    edited = true;
                    break;
                case '\x7f':   // Ctrl+Backspace on Windows
                    DeleteWordBack();
                    edited = true;
                    break;
                case '\n':
                case '\r':
                    Submit();
                    edited = true;
                    break;
                default:
                    if (c < ' ') break;   // other control chars (Ctrl+letter)
                    _input = _input.Insert(_caret, c.ToString());
                    _caret++;
                    edited = true;
                    break;
            }
        }

        if (Pressed(KeyCode.LeftArrow))
            _caret = Ctrl ? WordLeft(_caret) : Math.Max(0, _caret - 1);
        else if (Pressed(KeyCode.RightArrow))
            _caret = Ctrl ? WordRight(_caret) : Math.Min(_input.Length, _caret + 1);
        else if (Pressed(KeyCode.Delete))
        {
            if (Ctrl) _input = _input.Remove(_caret, WordRight(_caret) - _caret);
            else if (_caret < _input.Length) _input = _input.Remove(_caret, 1);
            edited = true;
        }
        else if (Input.GetKeyDown(KeyCode.Home))
        {
            if (Ctrl) _scroll = MaxScroll; else _caret = 0;
        }
        else if (Input.GetKeyDown(KeyCode.End))
        {
            if (Ctrl) _scroll = 0; else _caret = _input.Length;
        }
        else if (Pressed(KeyCode.UpArrow))
        {
            if (Shift) _scroll++;
            else if (_history.Count > 0)
            {
                _historyPos = Math.Max(0, _historyPos - 1);
                SetInput(_history[_historyPos]);
            }
        }
        else if (Pressed(KeyCode.DownArrow))
        {
            if (Shift) _scroll--;
            else if (_history.Count > 0)
            {
                _historyPos = Math.Min(_history.Count, _historyPos + 1);
                SetInput(_historyPos < _history.Count ? _history[_historyPos] : "");
            }
        }
        else if (Pressed(KeyCode.PageUp)) _scroll += Math.Max(1, VisibleLines - 1);
        else if (Pressed(KeyCode.PageDown)) _scroll -= Math.Max(1, VisibleLines - 1);
        else if (Input.GetKeyDown(KeyCode.Tab)) Complete();
        else if (Input.GetKeyDown(KeyCode.Escape))
        {
            // The game's Pause action reads idle while the console is open (TASInput),
            // and CapturingInput still holds on the frame it closes.
            if (_input.Length > 0) SetInput("");
            else SetOpen(false);
        }
        else if (Ctrl && Input.GetKeyDown(KeyCode.L)) { _log.Clear(); _scroll = 0; }
#if !LEGACY
        else if (Ctrl && Input.GetKeyDown(KeyCode.V))
        {
            var clip = (GUIUtility.systemCopyBuffer ?? "").Replace("\r", "").Replace('\n', ';');
            _input = _input.Insert(_caret, clip);
            _caret += clip.Length;
        }
#endif

        float wheel = Input.mouseScrollDelta.y;
        if (wheel != 0f) _scroll += (int)Math.Round(wheel * 3f);

        if (edited) _blinkStart = Time.unscaledTime;
        _scroll = Mathf.Clamp(_scroll, 0, MaxScroll);
    }

    private void SetInput(string s)
    {
        _input = s;
        _caret = s.Length;
    }

    private static bool IsWordChar(char c) => !char.IsWhiteSpace(c) && c != ';';

    private int WordLeft(int i)
    {
        while (i > 0 && !IsWordChar(_input[i - 1])) i--;
        while (i > 0 && IsWordChar(_input[i - 1])) i--;
        return i;
    }

    private int WordRight(int i)
    {
        while (i < _input.Length && !IsWordChar(_input[i])) i++;
        while (i < _input.Length && IsWordChar(_input[i])) i++;
        return i;
    }

    private void DeleteWordBack()
    {
        int start = WordLeft(_caret);
        _input = _input.Remove(start, _caret - start);
        _caret = start;
    }

    /// <summary>Completes the command name at the start of the current ';' part.
    /// Several matches: fill in their common prefix and list them.</summary>
    private void Complete()
    {
        int partStart = _caret == 0 ? 0 : _input.LastIndexOf(';', _caret - 1) + 1;
        var before = _input.Substring(partStart, _caret - partStart);
        var word = before.TrimStart();
        if (word.IndexOf(' ') >= 0) return;   // only the command name is completed
        int wordStart = _caret - word.Length;

        var match = _commands.Keys.Where(k => k.StartsWith(word, StringComparison.OrdinalIgnoreCase)).OrderBy(k => k).ToList();
        if (match.Count == 0) return;
        string fill;
        if (match.Count == 1) fill = match[0] + " ";
        else
        {
            fill = match[0];
            foreach (var m in match)
            {
                int n = 0;
                while (n < fill.Length && n < m.Length && char.ToLowerInvariant(fill[n]) == char.ToLowerInvariant(m[n])) n++;
                fill = fill.Substring(0, n);
            }
            Print(string.Join("  ", match.ToArray()));
        }
        _input = _input.Remove(wordStart, word.Length).Insert(wordStart, fill);
        _caret = wordStart + fill.Length;
    }

    private void Submit()
    {
        var line = _input.Trim();
        SetInput("");
        if (line.Length == 0) return;
        Print("> " + line);
        _history.Remove(line);
        _history.Add(line);
        _historyPos = _history.Count;

        long echoed = _printed - 1;   // the "> line" just printed
        _scroll = 0;
        Execute(line);
        // Output longer than the window (e.g. help): show it from the echoed line down,
        // not the end. When scrolled, one row is the "more below" marker.
        int rows = VisibleLines - 1;
        int added = (int)(_printed - echoed);
        if (added > rows + 1) _scroll = Math.Min(added - rows, _log.Count - rows);
    }

    private void SetOpen(bool open)
    {
        IsOpen = open;
        if (!open) _closedFrame = Time.frameCount;
        EnsureUI();
        _root.SetActive(open);
        if (open) { _blinkStart = Time.unscaledTime; Redraw(); }
    }

    /// <summary>The console has the keyboard this frame (also the frame it closed, so
    /// the Esc or ` that closed it doesn't reach the game).</summary>
    public static bool CapturingInput => IsOpen || (Instance != null && Instance._closedFrame == Time.frameCount);

    public void Print(string msg)
    {
        var lines = msg.Split('\n');
        foreach (var l in lines) _log.Add(l);
        _printed += lines.Length;
        if (_scroll > 0) _scroll += lines.Length;   // scrolled back: keep the same lines in view
        int extra = _log.Count - MaxLog;
        if (extra > 0) _log.RemoveRange(0, extra);
        Debug.Log("[Console] " + msg);
    }

    private const int FontSize = 18;

    private void EnsureUI()
    {
        if (_root != null) return;
        var font = FontAssetLoader.GetFontOrDefault();
        _text = Utility.CreateHUD(transform, font, FontSize,
            new Vector2(20f, -560f), new Vector2(1880f, 500f));
        _root = _text.transform.parent.gameObject;
        _root.GetComponent<Canvas>().sortingOrder = 50;
        _text.verticalOverflow = VerticalWrapMode.Overflow;
        _text.alignment = TextAnchor.LowerLeft;
        _text.supportRichText = false;   // usages contain <...>

        // Dark backing so the text is readable over any scene.
        var bg = new GameObject("TASConsole_Background");
        bg.hideFlags = HideFlags.HideAndDontSave;
        bg.transform.SetParent(_root.transform, false);
        bg.transform.SetAsFirstSibling();
        var img = bg.AddComponent<Image>();
        img.color = new Color(0f, 0f, 0f, 0.75f);
        img.raycastTarget = false;
        Stretch(img.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.5f), Vector2.zero, Vector2.zero);

        // Input line along the bottom; the log fills the space above it.
        float inputH = FontSize * 1.5f;
        var tr = _text.rectTransform;
        tr.pivot = new Vector2(0f, 0f);
        Stretch(tr, new Vector2(0f, 0f), new Vector2(1f, 0.5f), new Vector2(20f, 12f + inputH + 4f), new Vector2(-20f, -12f));

        var inputGo = new GameObject("TASConsole_Input");
        inputGo.hideFlags = HideFlags.HideAndDontSave;
        inputGo.transform.SetParent(_root.transform, false);
        _inputText = inputGo.AddComponent<Text>();
        _inputText.font = font;
        _inputText.fontSize = FontSize;
        _inputText.supportRichText = false;
        _inputText.raycastTarget = false;
        _inputText.horizontalOverflow = HorizontalWrapMode.Overflow;
        _inputText.verticalOverflow = VerticalWrapMode.Overflow;
        _inputText.alignment = TextAnchor.MiddleLeft;
        _inputText.color = _text.color;
        var ir = _inputText.rectTransform;
        ir.pivot = new Vector2(0f, 0.5f);
        Stretch(ir, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(20f, 12f), new Vector2(-20f, 12f + inputH));

        // Caret: a thin bar placed by measuring the text before it.
        var caretGo = new GameObject("TASConsole_Caret");
        caretGo.hideFlags = HideFlags.HideAndDontSave;
        caretGo.transform.SetParent(inputGo.transform, false);
        _caretImg = caretGo.AddComponent<Image>();
        _caretImg.raycastTarget = false;
        _caretImg.color = _text.color;
        var cr = _caretImg.rectTransform;
        cr.anchorMin = new Vector2(0f, 0.5f);
        cr.anchorMax = new Vector2(0f, 0.5f);
        cr.pivot = new Vector2(0f, 0.5f);
        cr.sizeDelta = new Vector2(2f, FontSize * 1.1f);
    }

    private static void Stretch(RectTransform r, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        r.anchorMin = anchorMin;
        r.anchorMax = anchorMax;
        r.offsetMin = offsetMin;
        r.offsetMax = offsetMax;
    }

    private float _lineHeight;

    /// <summary>Log lines that fit in the window.</summary>
    private int VisibleLines
    {
        get
        {
            if (_text == null) return 20;
            if (_lineHeight <= 0f)
            {
                var gen = _text.cachedTextGeneratorForLayout;
                var settings = _text.GetGenerationSettings(Vector2.zero);
                float h1 = gen.GetPreferredHeight("Ag", settings);
                float h2 = gen.GetPreferredHeight("Ag\nAg", settings);
                float ppu = _text.pixelsPerUnit > 0f ? _text.pixelsPerUnit : 1f;
                _lineHeight = (h2 - h1) / ppu;
                if (_lineHeight <= 1f) _lineHeight = 0f;   // not measurable yet; retry next time
            }
            float lh = _lineHeight > 0f ? _lineHeight : FontSize * 1.15f;
            float height = _text.rectTransform.rect.height;
            return height > 0f ? Math.Max(3, (int)(height / lh)) : 20;
        }
    }

    // One line of the window is used for the "more above/below" marker when scrolled.
    private int MaxScroll => Math.Max(0, _log.Count - (VisibleLines - 1));

    private float MeasureWidth(string s)
    {
        var settings = _inputText.GetGenerationSettings(Vector2.zero);
        float ppu = _inputText.pixelsPerUnit > 0f ? _inputText.pixelsPerUnit : 1f;
        return _inputText.cachedTextGeneratorForLayout.GetPreferredWidth(s, settings) / ppu;
    }

    private void Redraw()
    {
        if (_text == null) return;

        int visible = VisibleLines;
        _scroll = Mathf.Clamp(_scroll, 0, MaxScroll);
        var sb = new System.Text.StringBuilder();
        if (_scroll > 0)
        {
            int rows = visible - 1;
            int end = _log.Count - _scroll;   // exclusive
            int begin = Math.Max(0, end - rows);
            for (int i = begin; i < end; i++) sb.Append(_log[i]).Append('\n');
            sb.Append($"-- {_scroll} more line{(_scroll == 1 ? "" : "s")} below (PgDn / Ctrl+End) --");
        }
        else
        {
            int begin = Math.Max(0, _log.Count - visible);
            for (int i = begin; i < _log.Count; i++)
            {
                if (i > begin) sb.Append('\n');
                sb.Append(_log[i]);
            }
        }
        _text.text = sb.ToString();

        const string prompt = "> ";
        _inputText.text = prompt + _input;
        // Measure with a trailing '|' so trailing spaces count, then take it off.
        float x = MeasureWidth(prompt + _input.Substring(0, _caret) + "|") - MeasureWidth("|");
        _caretImg.rectTransform.anchoredPosition = new Vector2(x, 0f);
        // Blink from real time (works at any playback speed); solid right after typing.
        _caretImg.enabled = ((Time.unscaledTime - _blinkStart) % 1f) < 0.5f;
    }

    private void LateUpdate()
    {
        if (IsOpen) Redraw();
    }

    #endregion
}
