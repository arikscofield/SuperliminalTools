using System;
using System.Collections.Generic;
using System.IO;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Debugging;
using UnityEngine;

namespace SuperliminalTools.TASMod.Live;

/// <summary>
/// Runs a user Lua script live: resumes it one frame at a time, exposing the
/// per-frame inputs it produces. The script pauses itself (coroutine.yield)
/// once per frame from inside the Lua LiveSink, and we resume it here.
/// </summary>
public sealed class LiveScript
{
    private static readonly string[] AxisNames =
        { "Move Horizontal", "Move Vertical", "Look Horizontal", "Look Vertical" };
    private static readonly string[] ButtonNames = { "Jump", "Grab", "Rotate" };

    // A minimal require backed by modules we preload from C#. Avoids MoonSharp's
    // module-path resolution entirely (it doesn't do the init.lua convention).
    // Anything that isn't a preloaded tas module is looked up next to the user
    // script by __tas_load_module ("foo.bar" -> <scriptDir>/foo/bar.lua).
    private const string RequireBootstrap = @"
        local __loaded = {}
        function require(name)
          local c = __loaded[name]; if c ~= nil then return c end
          local loader = __modules[name]
          if loader == nil then loader = __tas_load_module(name) end
          if loader == nil then error('module not found: ' .. tostring(name)) end
          local m = loader(); if m == nil then m = true end
          __loaded[name] = m; return m
        end";

    // Yielded by tas.freeze() instead of a frame: end the run and hold the game still.
    private const string FreezeSignal = "__freeze";

    private readonly Script _script;
    private readonly DynValue _co;
    private readonly GameState _game = new();

    private readonly Dictionary<string, float> _axis = new();
    private readonly Dictionary<string, bool> _cur = new();
    private readonly Dictionary<string, bool> _prev = new();

    public bool Finished { get; private set; }
    public int FrameCount { get; private set; }
    public float? Speed { get; private set; }
    public bool Reset { get; private set; }
    public bool FreezeRequested { get; private set; }

    private readonly string _scriptDir;
    private readonly string _chunkName;   // the user script's chunk name: its file name

    static LiveScript()
    {
        UserData.RegisterType<GameState>();
    }

    public LiveScript(string scriptPath, string scriptsRoot)
    {
        foreach (var a in AxisNames) _axis[a] = 0f;
        foreach (var b in ButtonNames) { _cur[b] = false; _prev[b] = false; }
        
        var scriptDir = Path.GetDirectoryName(Path.GetFullPath(scriptPath));
        _scriptDir = scriptDir;
        
        _script = new Script(CoreModules.Preset_SoftSandbox);
        _script.Options.DebugPrint = s => Debug.Log("[TAS] " + s);
        _script.Globals["__tas_live"] = true;
        _script.Globals["__tas_game"] = UserData.Create(_game);
        _script.Globals["__tas_write"] = DynValue.NewCallback((ctx, args) =>
        {
            var path = args[0].CastToString();
            var full = Path.IsPathRooted(path) ? path : Path.Combine(scriptDir, path);
            var dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(full, args[1].CastToString());
            Debug.Log("[TAS] wrote " + full);
            return DynValue.NewString(full);
        });
        // Read a text file (relative to the script's folder); nil if it doesn't exist.
        _script.Globals["__tas_read"] = DynValue.NewCallback((ctx, args) =>
        {
            var path = args[0].CastToString();
            var full = Path.IsPathRooted(path) ? path : Path.Combine(scriptDir, path);
            return File.Exists(full) ? DynValue.NewString(File.ReadAllText(full)) : DynValue.Nil;
        });
        // "file:line" of the user code currently running (see Where()).
        _script.Globals["__tas_where"] = DynValue.NewCallback((ctx, args) =>
        {
            var w = Where();
            return w != null ? DynValue.NewString(w) : DynValue.Nil;
        });
        _script.Globals["__tas_load_module"] = DynValue.NewCallback((ctx, args) => LoadUserModule(args[0].CastToString()));
        _script.Globals["__tas_script_name"] = Path.GetFileNameWithoutExtension(scriptPath);

        PreloadTasModules(scriptsRoot);
        _script.DoString(RequireBootstrap);

        var code = File.ReadAllText(scriptPath);
        _chunkName = Path.GetFileName(scriptPath);
        var fn = _script.LoadString(code, null, _chunkName);
        _co = _script.CreateCoroutine(fn);
    }
    
    /// <summary>
    /// Locates the folder holding the tas/ module library for a user script:
    /// the nearest ancestor directory of the script that contains a tas/ folder,
    /// otherwise the install's demos/ folder. Returns null if neither exists.
    /// This is what lets scripts live in demos/ subfolders or anywhere on disk.
    /// </summary>
    public static string ResolveModulesRoot(string scriptPath, string fallbackRoot)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(scriptPath));
        while (!string.IsNullOrEmpty(dir))
        {
            if (Directory.Exists(Path.Combine(dir, "tas")))
                return dir;
            dir = Path.GetDirectoryName(dir);
        }

        if (!string.IsNullOrEmpty(fallbackRoot) && Directory.Exists(Path.Combine(fallbackRoot, "tas")))
            return fallbackRoot;

        return null;
    }

    /// <summary>
    /// Compiles every tas/*.lua into a module chunk and registers it under its
    /// require name (init.lua -> "tas", frame.lua -> "tas.frame", etc.), so the
    /// user script's require("tas") / require("tas.frame") resolve without files.
    /// </summary>
    private void PreloadTasModules(string scriptsRoot)
    {
        var tasDir = Path.Combine(scriptsRoot, "tas");
        if (!Directory.Exists(tasDir))
            throw new FileNotFoundException(
                $"tas module folder not found: {tasDir}. Put the tas/ library in demos/ " +
                "or in any parent folder of your script.");

        var modules = new Table(_script);
        foreach (var file in Directory.GetFiles(tasDir, "*.lua"))
        {
            var stem = Path.GetFileNameWithoutExtension(file);
            var modName = stem == "init" ? "tas" : "tas." + stem;
            var chunk = _script.LoadString(File.ReadAllText(file), null, modName);
            modules.Set(modName, chunk);
        }
        _script.Globals["__modules"] = modules;
    }
    
    /// <summary>
    /// Compiles a user module from the script's folder, for require("name").
    /// Dots map to folders, like stock Lua. Returns nil when there is no such file
    /// so require can report "module not found".
    /// </summary>
    private DynValue LoadUserModule(string name)
    {
        if (string.IsNullOrEmpty(name)) return DynValue.Nil;
        var rel = name.Replace('.', Path.DirectorySeparatorChar) + ".lua";
        var full = Path.Combine(_scriptDir, rel);
        if (!File.Exists(full)) return DynValue.Nil;
        return _script.LoadString(File.ReadAllText(full), null, name);
    }

    // MoonSharp's call stack only records a source location for a few frames: each
    // frame's CallingSourceRef is taken from the instruction *after* the call, which
    // usually has none. Every frame does carry its return address, though, and the
    // instruction just before it -- the call itself -- maps to the calling line. The
    // bytecode is internal, so it is read by reflection (same MoonSharp 2.0.0 DLL on
    // every game version).
    private static readonly System.Reflection.FieldInfo ByteCodeField =
        typeof(Script).GetField("m_ByteCode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    private static System.Reflection.FieldInfo _sourceRefField;
    private System.Collections.IList _code;

    private SourceRef SourceRefAt(int ip)
    {
        if (_code == null)
        {
            var bc = ByteCodeField?.GetValue(_script);
            _code = bc?.GetType().GetField("Code")?.GetValue(bc) as System.Collections.IList;
            if (_code == null) return null;
        }

        // Scan back a few instructions: not every instruction carries a source ref.
        for (int i = Math.Min(ip, _code.Count - 1); i >= 0 && i > ip - 8; i--)
        {
            var ins = _code[i];
            _sourceRefField ??= ins.GetType().GetField("SourceCodeRef",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (_sourceRefField?.GetValue(ins) is SourceRef r && !r.IsClrLocation) return r;
        }
        return null;
    }

    /// <summary>
    /// Where in the user's own code the script is right now, as "chunk:line": the
    /// innermost call site outside the tas library (chunks named "tas" / "tas.*").
    /// Works whether the coroutine is suspended (between frames) or running (inside
    /// a callback such as __tas_where).
    /// </summary>
    public string Where()
    {
        try
        {
            foreach (var item in _co.Coroutine.GetStackTrace(0))
            {
                // The return address points into the *caller's* code, so this is the
                // line in the caller that made the call.
                if (item.RetAddress <= 0) continue;
                var loc = SourceRefAt(item.RetAddress - 1);
                if (loc == null) continue;
                var src = _script.GetSourceCode(loc.SourceIdx);
                if (src == null) continue;
                var name = src.Name;
                if (name == "tas" || name.StartsWith("tas.")) continue;
                return $"{name}:{loc.FromLine}";
            }
        }
        catch (Exception)
        {
            // Stack inspection is diagnostics only; never let it break a run.
        }
        return null;
    }

    /// <summary>
    /// The line the script's own file is at right now: the innermost call frame in
    /// the main script (not in tas/* or in required user modules), or -1. Used by
    /// fast-forward to the edit.
    /// </summary>
    public int InnermostScriptLine()
    {
        try
        {
            foreach (var item in _co.Coroutine.GetStackTrace(0))
            {
                if (item.RetAddress <= 0) continue;
                var loc = SourceRefAt(item.RetAddress - 1);
                if (loc == null) continue;
                var src = _script.GetSourceCode(loc.SourceIdx);
                if (src != null && src.Name == _chunkName) return loc.FromLine;
            }
        }
        catch (Exception) { }
        return -1;
    }

    /// <summary>
    /// Runs the script's __tas_autosave hook if it registered one (tas.record).
    /// Safe to call while the coroutine is suspended -- this is a separate call.
    /// </summary>
    public void SaveRecording()
    {
        var fn = _script.Globals.Get("__tas_autosave");
        if (fn.IsNil()) return;
        try { _script.Call(fn); }
        catch (Exception e) { Debug.LogError("[TAS] autosave failed: " + e.Message); }
    }
    
    /// <summary>
    /// The level a live script targets, read straight out of its tas.level("...") declaration.
    /// Null if the script doesn't declare one.
    /// The level must be a literal, not a variable.
    /// </summary>
    public static string DeclaredLevel(string scriptPath)
    {
        try
        {
            var m = System.Text.RegularExpressions.Regex.Match(
                File.ReadAllText(scriptPath),
                @"(?m)^[^-\r\n]*\.level\s*\(\s*[""']([^""']+)[""']");
            return m.Success ? m.Groups[1].Value : null;
        }
        catch { return null; }
    }

    /// <summary>Resume the script for exactly one frame of output.</summary>
    public void Advance()
    {
        if (Finished) return;

        foreach (var b in ButtonNames) _prev[b] = _cur[b];

        DynValue frame = _co.Coroutine.Resume();

        if (_co.Coroutine.State == CoroutineState.Dead)
        {
            Finished = true;
            foreach (var a in AxisNames) _axis[a] = 0f;   // don't let the last
            foreach (var b in ButtonNames) _cur[b] = false; // frame's input leak
            return;
        }

        if (frame.Type == DataType.String && frame.String == FreezeSignal)
        {
            FreezeRequested = true;
            Finished = true;
            foreach (var a in AxisNames) _axis[a] = 0f;
            foreach (var b in ButtonNames) _cur[b] = false;
            return;
        }

        if (frame.Type != DataType.Table)
            throw new ScriptRuntimeException("live script yielded a non-frame value");

        var t = frame.Table;
        foreach (var a in AxisNames)
            _axis[a] = (float)(t.Get(a).CastToNumber() ?? 0.0);
        foreach (var b in ButtonNames)
            _cur[b] = t.Get(b).CastToBool();

        var s = t.Get("Speed");
        Speed = s.IsNil() ? (float?)null : (float)s.Number;
        Reset = t.Get("Reset Checkpoint").CastToBool();

        FrameCount++;
    }

    public float GetAxis(string name) => _axis.TryGetValue(name, out var v) ? v : 0f;
    public bool GetButton(string name) => _cur.TryGetValue(name, out var v) && v;
    public bool GetButtonDown(string name) => GetButton(name) && !(_prev.TryGetValue(name, out var p) && p);
    public bool GetButtonUp(string name) => !GetButton(name) && (_prev.TryGetValue(name, out var p) && p);
}