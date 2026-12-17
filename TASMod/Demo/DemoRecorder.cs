#if LEGACY
using BepInEx.Unity.IL2CPP.Utils;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppSystem.Collections.Generic;
#else
using System.Collections.Generic;
#endif
using Rewired;
using SuperliminalTools.Patches;
using System;
using System.Collections;

using System.IO;
using UnityEngine;
#if LEGACY
using UnityEngine.Events;
#endif
using UnityEngine.SceneManagement;

namespace SuperliminalTools.TASMod.Demo;

public sealed class DemoRecorder : MonoBehaviour
{
#if LEGACY
    public DemoRecorder(IntPtr ptr) : base(ptr) { }

    /// <summary>
    /// IL2CPP MonoBehaviour.StartCoroutine only accepts Il2CppSystem.Collections.IEnumerator or string.
    /// This wrapper uses the BepInEx extension to convert managed IEnumerator to IL2CPP-compatible form.
    /// </summary>
    [HideFromIl2Cpp]
    private new Coroutine StartCoroutine(IEnumerator routine)
        => MonoBehaviourExtensions.StartCoroutine(this, routine);
#endif

    public static DemoRecorder Instance { get; private set; }

    public PlaybackState State => _recording ? PlaybackState.Recording : _playingBack ? PlaybackState.Playing : PlaybackState.Stopped;
    public int CurrentFrame => SimFrame - _demoStartFrame;

    /// <summary>
    /// Rendered frames minus frames spent paused: the frame clock the simulation
    /// sees. Everything frame-counted during a run (demo frame, frame-timed voice
    /// lines) uses this, so pausing doesn't shift anything.
    /// </summary>
    public static int SimFrame => Time.renderedFrameCount - _pausedFrames;
    private static int _pausedFrames;

    /// <summary>Playback paused mid-run (P / console 'pause').</summary>
    public bool Paused { get; private set; }
    private float _pauseSavedTimeScale = 1f;
    public int DemoTotalFrames => _data.FrameCount;

    private int _demoStartFrame;
    private bool _recording;
    private bool _playingBack;
    private bool _resetting;
    private bool _lastUpdateWasFixed;

    /// <summary>
    /// Physics steps (FixedUpdates) and rendered frames since the last scene load,
    /// for tas.statelog: whether a section starts the same number of steps after
    /// its reload in a full run and a skipped one.
    /// </summary>
    public static int StepsSinceLoad { get; private set; }
    public static int LoadFrame { get; private set; }
    private bool _needsCheckpointReset;
    private int _pendingCheckpointWarp = -1;
    private int _pendingCheckpointStart = -1;

    // Set when a live script ends with tas.freeze(): the game sits at timeScale 0
    // until F5 (or a reload) releases it.
    private bool _frozen;
    public bool Frozen => _frozen;

    // Available playback speeds in FPS (base game is 50 FPS)
    private static readonly int[] PlaybackSpeeds = { 1, 2, 5, 10, 25, 50, 100, 250, 500, 1000 };
    private int _playbackSpeedIndex = 5; // Start at 50 FPS (1x speed)

    private bool _usingCustomSpeed;
    private float _customSpeedMultiplier = 1f;

    private Live.LiveScript _live;

    // ---- fast-forward to the edit ----------------------------------------------
    // After a live script is saved, a replay can run fast until the script gets back
    // to the first line that changed (minus a margin), then drop to the normal speed.
    // Only the speed changes, so the run itself stays the same.
    //   EditFfLines   console default (ff_edit); -1 = off. A script's tas.ff_to_edit
    //                 overrides it for that run.
    //   _editLine     first line that differs from the previous save, 1-based; -1 = unknown.
    //   _ffTarget     line that ends the fast-forward this run; -1 = not fast-forwarding.
    internal static int EditFfLines = -1;
    internal static float EditFfSpeed = 20f;
    private string _lastScriptText;
    private int _editLine = -1;
    private int _ffTarget = -1;
    private float _ffSpeed = 20f;

    /// <summary>The line the current run fast-forwards to, or -1.</summary>
    public int EditFastForwardTarget => _ffTarget;
    /// <summary>First line changed by the last save of the script, or -1.</summary>
    public int EditedLine => _editLine;
    private int _liveProducedFrame = -1;
    private string _liveLevel;

    private DemoData _data;
    private DemoFileDialog _fileDialog;
    private string _lastOpenedFile;
    private DateTime _lastFileWriteTime;
    private float _nextFileCheck;
    
    /// <summary>Queue an instant warp to a checkpoint index -- transform move only,
    /// no scene reload. Applied at the end of the current frame, like the reset.</summary>
    public void RequestCheckpointWarp(int index) => _pendingCheckpointWarp = index;

    /// <summary>Queue a start from a checkpoint through the game's own reset path:
    /// the checkpoint is "entered" exactly as if the player crossed it, then the
    /// level reloads to it like a normal Reset Checkpoint. Applied at the end of the
    /// current frame. This is what makes a skipped-to section match a full run.</summary>
    public void RequestCheckpointStart(int index) => _pendingCheckpointStart = index;

    /// <summary>The Lua source location ("file:line") that produced the current
    /// live frame, or null when no live script is running.</summary>
    public string LiveWhere => _live?.Where();

    /// <summary>True while a Lua script (not a CSV demo) is playing.</summary>
    public bool IsLivePlayback => _playingBack && _live != null;

    private void Awake()
    {
        _fileDialog = new DemoFileDialog();
        _data = DemoData.CreateEmpty();

        DemoRecorder.Instance = this;

        Bench.ArmFromCommandLine();
        ScriptProfiler.InstallFromCommandLine();

        Application.targetFrameRate = 50;
#if LEGACY
        SceneManager.sceneLoaded += (UnityAction<Scene, LoadSceneMode>)OnLoadSetup;
#else
        SceneManager.sceneLoaded += OnLoadSetup;
#endif
    }

    private void Update()
    {
        if (Paused)
        {
            // No physics step happens while paused, so the 1:1 check is off and the
            // frame doesn't count towards the run.
            _pausedFrames++;
            _lastUpdateWasFixed = false;
            CheckForFileChanges();
            return;
        }
        if (!_lastUpdateWasFixed && Time.timeSinceLevelLoad > float.Epsilon)
        {
            if (_recording || _playingBack)
            {
                Debug.LogError(Time.timeSinceLevelLoad + ": Double Update() on frame " + Time.renderedFrameCount + " during recording/playback, aborting!");
                if (_playingBack) StopPlayback();
                else if (_recording) StopRecording();
            }
            else if (Time.timeScale > 0f)
            {
                Debug.LogWarning(Time.timeSinceLevelLoad + ": Double Update() on frame " + Time.renderedFrameCount + " " + Time.smoothDeltaTime);
            }
        }
        _lastUpdateWasFixed = false;

        CheckForFileChanges();
    }

    private void FixedUpdate()
    {
        StepsSinceLoad++;
        if (_lastUpdateWasFixed && (_recording || _playingBack))
        {
            Debug.LogError(Time.timeSinceLevelLoad + ": Double FixedUpdate() during recording/playback");
            if (_playingBack) StopPlayback();
            else if (_recording) StopRecording();
        }
        _lastUpdateWasFixed = true;
    }

    private void LateUpdate()
    {
        // Before the live script resumes below, so a lock this frame already knows.
        Live.MoveTurnOrder.Sample();

        if (_resetting) return;

        HandleHotkeys();

        if (_recording)
        {
            _data.RecordFrameFrom(GameManager.GM.playerInput);
        }
        else if (_playingBack && !Paused)   // paused frames repeat the same demo frame: process it once
        {
#if DEBUG_PROBES
            DesyncLog.Frame(CurrentFrame);
#endif
            
            EnsureLiveAdvanced();
            Bench.Sample();

            if (_live != null)
            {
                if (_live.Reset) _needsCheckpointReset = true;
                if (_live.Speed.HasValue)
                {
                    if (_ffTarget > 0)
                    {
                        // While fast-forwarding to the edit, tas.speed(x) replaces the
                        // fast-forward speed only: it applies at once, and reaching the
                        // target still drops back to the speed the run would have
                        // without the fast-forward (normally 1x).
                        _ffSpeed = Mathf.Max(0.02f, _live.Speed.Value);
                    }
                    else
                    {
                        _usingCustomSpeed = true;
                        _customSpeedMultiplier = _live.Speed.Value;
                    }
                    ApplyPlaybackSpeed();
                }
                CheckEditFastForward();
                if (_live.Finished)
                {
                    bool freeze = _live.FreezeRequested;
                    StopPlayback();
                    if (freeze) Freeze();
                }
            }
            else
            {
                // Check for checkpoint reset at current frame
                if (_data.GetCheckpointReset(CurrentFrame))
                {
                    Debug.Log($"{Time.time}: Checkpoint reset triggered on frame {CurrentFrame}");
                    _needsCheckpointReset = true;
                }

                // Check for speed change from CSV at current frame
                var speed = _data.GetSpeed(CurrentFrame);
                if (speed.HasValue)
                {
                    _usingCustomSpeed = true;
                    _customSpeedMultiplier = speed.Value;
                    ApplySpeed(speed.Value);
                }

                if (CurrentFrame + 1 >= _data.FrameCount)
                    StopPlayback();
            }
        }

        if (_needsCheckpointReset)
        {
            _needsCheckpointReset = false;
            ResetToCheckpoint();
        }
        
        if (_pendingCheckpointStart >= 0)
        {
            var idx = _pendingCheckpointStart;
            _pendingCheckpointStart = -1;
            StartFromCheckpoint(idx);
        }

        if (_pendingCheckpointWarp >= 0)
        {
            var idx = _pendingCheckpointWarp;
            _pendingCheckpointWarp = -1;
            TeleportToCheckpoint(idx);
        }
    }

    #region Hotkeys

    private void HandleHotkeys()
    {
        if (TASConsole.IsOpen) return;   // keys are being typed into the console
        // The tools menu owns the F-keys, but P and the speed keys don't clash with it.
        if (_playingBack && Input.GetKeyDown(KeyCode.P)) TogglePause();
        HandleSpeedHotkeys();
        if (TASModController.HotkeysCaptured) return;
#if DEBUG_PROBES
        if (Input.GetKeyDown(KeyCode.F8)) SuperliminalToolsPlugin.DumpDeterminismHits();
#endif

        if (Input.GetKeyDown(KeyCode.F5))
        {
            PrimaryAction();
            return;   // the state just changed: don't read the other keys against it
        }

        if (_recording)
        {
            if (Input.GetKeyDown(KeyCode.F7)) TriggerCheckpointReset();
        }
        else if (!_playingBack && !_frozen)
        {
            if (Input.GetKeyDown(KeyCode.F6)) StartRecording();
            else if (Input.GetKeyDown(KeyCode.F7)) StartRecordingFromCheckpoint();


#if DEBUG_PROBES
            if (Input.GetKeyDown(KeyCode.F10)) PhysicsProbe.Run();
#endif

            if (Input.GetKeyDown(KeyCode.F12))
            {
                WithUnlockedCursor(() => SaveDemo());
            }

            if (Input.GetKeyDown(KeyCode.F11))
            {
                WithUnlockedCursor(() => OpenDemo());
            }
        }
    }

    private void HandleSpeedHotkeys()
    {
        if (Input.GetKeyDown(KeyCode.RightBracket) || Input.GetKeyDown(KeyCode.Equals))
        {
            IncreasePlaybackSpeed();
        }

        if (Input.GetKeyDown(KeyCode.LeftBracket) || Input.GetKeyDown(KeyCode.Minus))
        {
            DecreasePlaybackSpeed();
        }
    }

    internal static void WithUnlockedCursor(Action action)
    {
        var previousLockState = Cursor.lockState;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        try { action?.Invoke(); }
        finally
        {
            Cursor.lockState = previousLockState;
            Cursor.visible = false;
        }
    }
    #endregion

    #region Recording / Playback

    internal void StartRecording()
    {
        if (_recording || _playingBack || _resetting) return;

        StartCoroutine(ResetLevelStateThen(() =>
        {
            _lastOpenedFile = null;
            _data = DemoData.CreateEmpty();

            _data.LevelId = SceneManager.GetActiveScene().name;
            _data.CheckpointId = -1;

            _recording = true;
            _playingBack = false;
            _demoStartFrame = SimFrame;

            TASInput.disablePause = true;
            TASInput.StopPlayback();
        }));
    }

    internal void StartRecordingFromCheckpoint()
    {
        if (_recording || _playingBack || _resetting) return;

        int checkpointId = GetCurrentCheckpointIndex();

        StartCoroutine(ResetLevelStateThen(() =>
        {
            // Teleport to the checkpoint first
            if (checkpointId >= 0)
            {
                TeleportToCheckpoint(checkpointId);
            }

            _lastOpenedFile = null;
            _data = DemoData.CreateEmpty();

            _data.LevelId = SceneManager.GetActiveScene().name;
            _data.CheckpointId = checkpointId;

            _recording = true;
            _playingBack = false;
            _demoStartFrame = SimFrame;

            TASInput.disablePause = true;
            TASInput.StopPlayback();

            Debug.Log($"Started recording from checkpoint {checkpointId}");
        }));
    }


    internal void StopRecording()
    {
        TASSensitivity.Restore();
        TASInput.disablePause = false;
        _playbackSpeedIndex = 5;
        _usingCustomSpeed = false;
        ApplyPlaybackSpeed();
        _recording = false;
    }

    private void TriggerCheckpointReset()
    {
        _needsCheckpointReset = true;

        if (!_recording) return;

        Debug.Log($"Triggering checkpoint reset on frame {CurrentFrame}");

        // Mark this frame as having a checkpoint reset
        _data.SetCheckpointReset(CurrentFrame, true);
    }

    internal void StartPlayback()
    {
        if (_recording || _playingBack || _resetting) return;

#if DEBUG_PROBES
        DesyncLog.Start("run");
#endif

        if (IsLiveScript(_lastOpenedFile))
        {
            StartLivePlayback(_lastOpenedFile);
            return;
        }

        if (_data.FrameCount < 1) return;

        if (!string.IsNullOrEmpty(_data.LevelId) && SceneManager.GetActiveScene().name != _data.LevelId)
        {
#if !LEGACY
            GameManager.GM.TriggerScenePreUnload();
#endif
            SceneManager.LoadScene(_data.LevelId);
            return;
        }

        StartCoroutine(ResetLevelStateThen(() =>
        {
            // If demo has a specific checkpoint, teleport to it
            if (_data.CheckpointId >= 0)
            {
                TeleportToCheckpoint(_data.CheckpointId);
            }

            _recording = false;
            _playingBack = true;
            _demoStartFrame = SimFrame;

            TASInput.disablePause = true;
            TASInput.StartPlayback(this);

            Bench.Begin();
        }));
    }

    internal void StopPlayback()
    {
        if (Paused) { Paused = false; Time.timeScale = _pauseSavedTimeScale; }
#if DEBUG_PROBES
        DesyncLog.Stop();
#endif

        // Close the bench run first: it reports CurrentFrame, which the teardown
        // below is about to make meaningless.
        bool benchWantsAnotherRun = Bench.EndRun(CurrentFrame);

        _recording = false;
        _playingBack = false;
        _ffTarget = -1;

        _playbackSpeedIndex = 5;
        _usingCustomSpeed = false;
        ApplyPlaybackSpeed();

        if (_live != null) _live.SaveRecording();
        _live = null;
        _liveProducedFrame = -1;
        _liveLevel = null;

        TASInput.disablePause = false;
        TASInput.StopPlayback();
        TASSensitivity.Restore();

        if (benchWantsAnotherRun) StartCoroutine(BenchNextRun());
        else Bench.Summary();
    }

    /// <summary>
    /// Re-runs the demo for the next --bench iteration. A run that completes the
    /// level leaves us in the next scene, so get back to the demo's level first.
    /// </summary>
#if LEGACY
    [HideFromIl2Cpp]
#endif
    private IEnumerator BenchNextRun()
    {
        var target = IsLiveScript(_lastOpenedFile)
            ? Live.LiveScript.DeclaredLevel(_lastOpenedFile)
            : _data.LevelId;

        if (!string.IsNullOrEmpty(target) && SceneManager.GetActiveScene().name != target)
        {
#if !LEGACY
            GameManager.GM.TriggerScenePreUnload();
#endif
            SceneManager.LoadScene(target);

            for (int i = 0; i < 900 && SceneManager.GetActiveScene().name != target; i++)
                yield return null;
        }

        // Let the level settle before the next run's reset coroutine starts.
        yield return null;
        yield return null;

        if (!_playingBack && !_recording && !_resetting)
        {
            StartPlayback();
        }
        else
        {
            Debug.LogError("[bench] could not restart playback; remaining runs abandoned.");
            Bench.Summary();
        }
    }

    /// <summary>
    /// Holds the game still where a live script ended (tas.freeze()). Physics stops
    /// at timeScale 0; Update keeps running, so the mouse can still look around and
    /// the HUD stays live. Nothing here touches the run itself -- it has already ended.
    /// </summary>
    private void Freeze()
    {
        _frozen = true;
        Time.timeScale = 0f;
        Debug.Log($"[TAS] frozen at the end of the script. F5 to unfreeze.");
    }

    /// <summary>
    /// What F5 does, by state: stop a recording, stop playback, unfreeze after
    /// tas.freeze(), or start playback. The console's `toggle` command calls this, so a
    /// key bound to it behaves exactly like F5.
    /// </summary>
    internal void PrimaryAction()
    {
        if (_resetting) return;   // F5 is ignored mid level-reset too (LateUpdate returns early)
        if (_recording) StopRecording();
        else if (_playingBack) StopPlayback();
        else if (_frozen) Unfreeze();
        else StartPlayback();
    }

    internal void Unfreeze()
    {
        if (!_frozen) return;
        _frozen = false;
        Time.timeScale = 1f;
    }

    internal void IncreasePlaybackSpeed()
    {
        _ffTarget = -1;   // the user took over the speed
        _playbackSpeedIndex++;
        if (_playbackSpeedIndex >= PlaybackSpeeds.Length)
            _playbackSpeedIndex = PlaybackSpeeds.Length - 1;

        _usingCustomSpeed = false;
        ApplyPlaybackSpeed();
    }

    internal void DecreasePlaybackSpeed()
    {
        _ffTarget = -1;
        _playbackSpeedIndex--;
        if (_playbackSpeedIndex < 0)
            _playbackSpeedIndex = 0;

        _usingCustomSpeed = false;
        ApplyPlaybackSpeed();
    }

    /// <summary>
    /// Pause or resume playback mid-run. Time stops (timeScale 0, so no physics step)
    /// and the demo frame doesn't advance; held buttons and move axes stay as they
    /// were. While paused the game renders normally at 50 FPS, even if playback was
    /// in fast-forward, so you can look around with the free camera.
    /// </summary>
    internal void TogglePause()
    {
        if (Paused)
        {
            Paused = false;
            Time.timeScale = _pauseSavedTimeScale;
            ApplyPlaybackSpeed();
        }
        else if (_playingBack)
        {
            Paused = true;
            _pauseSavedTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            Application.targetFrameRate = 50;
            Components.Visual.RenderDistanceController.Instance.SetFastForward(false, false);
        }
    }

    /// <summary>Console: set an exact playback multiplier (e.g. 3 = 3x).</summary>
    internal void SetCustomSpeed(float multiplier)
    {
        _ffTarget = -1;
        _usingCustomSpeed = true;
        _customSpeedMultiplier = Mathf.Max(0.02f, multiplier);
        ApplyPlaybackSpeed();
    }

    private void ApplyPlaybackSpeed()
    {
        if (_ffTarget > 0 && _playingBack) { ApplySpeed(_ffSpeed); return; }
        ApplySpeed(_usingCustomSpeed ? _customSpeedMultiplier
            : PlaybackSpeeds[_playbackSpeedIndex] / 50f);
    }

    /// <summary>
    /// Set up fast-forward to the edit for this run: run at `speed` until the script
    /// reaches `linesBefore` lines above the first line changed by the last save.
    /// linesBefore &lt; 0 turns it off. Called at run start (console default) and by
    /// tas.ff_to_edit (Lua), which overrides the default for the run.
    /// </summary>
    internal void SetEditFastForward(int linesBefore, float speed)
    {
        if (!IsLivePlayback) return;
        int target = linesBefore >= 0 && _editLine > 0 ? _editLine - linesBefore : -1;
        // Nothing to skip when the target is the top of the file.
        _ffTarget = target > 1 ? target : -1;
        _ffSpeed = Mathf.Max(0.02f, speed);
        if (_ffTarget > 0)
            Debug.Log($"[TAS] fast-forwarding at {_ffSpeed}x to line {_ffTarget} (first edit on line {_editLine})");
        ApplyPlaybackSpeed();
    }

    // Ends the fast-forward once the main script's innermost running line reaches the
    // target. The innermost frame in the script's own file is used (not the outermost)
    // so code inside a section's function counts by its own line, not by the line of
    // the s.section(...) call around it. Latched: loops jumping back don't restart it.
    private void CheckEditFastForward()
    {
        if (_ffTarget <= 0 || _live == null) return;
        int line = _live.InnermostScriptLine();
        if (line < _ffTarget && !_live.Finished) return;
        Debug.Log($"[TAS] reached line {line} on frame {CurrentFrame}: back to normal speed");
        _ffTarget = -1;
        ApplyPlaybackSpeed();
    }

    /// <summary>First 1-based line where two texts differ (line endings ignored), or -1 if equal.</summary>
    private static int FirstDifferentLine(string a, string b)
    {
        var la = a.Replace("\r\n", "\n").Split('\n');
        var lb = b.Replace("\r\n", "\n").Split('\n');
        int n = Math.Min(la.Length, lb.Length);
        for (int i = 0; i < n; i++)
            if (la[i] != lb[i]) return i + 1;
        return la.Length == lb.Length ? -1 : n + 1;
    }

    private static string ReadShared(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var sr = new StreamReader(fs);
            return sr.ReadToEnd();
        }
        catch (Exception) { return null; }
    }

    /// <summary>Re-apply the current speed (after fast-forward settings change).</summary>
    internal void ReapplySpeed() => ApplyPlaybackSpeed();

    internal void ApplySpeed(float multiplier)
    {
        if (Paused) return;   // applied on resume (ApplyPlaybackSpeed)
        int targetFps = Mathf.RoundToInt(50f * multiplier);
        targetFps = Mathf.Max(1, targetFps);
        Application.targetFrameRate = targetFps;

        // Fast-forward rendering, by speed:
        //   up to --ff-threshold (2x)          full rendering
        //   up to --ff-blank-above (10x)       throttled preview, getting choppier with
        //                                      speed (--ff-preview-hz-max 50 -> --ff-preview-hz 10
        //                                      real frames per second)
        //   above that                         blank, the original fastest mode
        // Levels whose gameplay depends on what gets drawn keep full rendering (see
        // KeepFullRenderingForLevel), since reducing it there would change the run.
        var rdc = Components.Visual.RenderDistanceController.Instance;
        bool fastForward = _playingBack
                           && multiplier > Components.Visual.RenderDistanceController.Threshold + 1e-4f
                           && !rdc.KeepFullRenderingForLevel();
        bool preview = multiplier <= Components.Visual.RenderDistanceController.BlankAbove + 1e-4f;
        rdc.SetFastForward(fastForward, preview,
            Components.Visual.RenderDistanceController.PreviewHzFor(multiplier));
    }
    
    // Resume the live script at most once per game frame, lazily, so its input
    // is ready the first time TASInput polls it in Update().
    private void EnsureLiveAdvanced()
    {
        if (_live == null) return;
        int f = CurrentFrame;
        if (f == _liveProducedFrame) return;
        _liveProducedFrame = f;
        try
        {
            var b = Bench.T0();
            _live.Advance();
            Bench.T1(Bench.LiveAdvance, b);
        }
        catch (MoonSharp.Interpreter.InterpreterException lex)
        {
            Debug.LogError($"Live script error on frame {f}: {lex.DecoratedMessage}");
            StopPlayback();
        }
        catch (Exception e)
        {
            Debug.LogError($"Live script error on frame {f}: {e}");
            StopPlayback();
        }
    }

    internal bool GetRecordedButton(string actionName)
    {
        if (_live != null) { EnsureLiveAdvanced(); return _live != null && _live.GetButton(actionName); }
        return _data.GetButton(actionName, Math.Min(CurrentFrame, _data.FrameCount - 1));
    }
    internal bool GetRecordedButtonDown(string actionName)
    {
        if (Paused) return false;   // the frame repeats while paused; don't repeat presses
        if (_live != null) { EnsureLiveAdvanced(); return _live != null && _live.GetButtonDown(actionName); }
        return _data.GetButtonDown(actionName, Math.Min(CurrentFrame, _data.FrameCount - 1));
    }

    internal bool GetRecordedButtonUp(string actionName)
    {
        if (Paused) return false;
        if (_live != null) { EnsureLiveAdvanced(); return _live != null && _live.GetButtonUp(actionName); }
        return _data.GetButtonUp(actionName, Math.Min(CurrentFrame, _data.FrameCount - 1));
    }

    internal float GetRecordedAxis(string actionName)
    {
        // Look axes are per-frame deltas: repeating them while paused would turn the camera.
        if (Paused && actionName.StartsWith("Look")) return 0f;
        if (_live != null) { EnsureLiveAdvanced(); return _live != null ? _live.GetAxis(actionName) : 0f; }
        return _data.GetAxis(actionName, Math.Min(CurrentFrame, _data.FrameCount - 1));
    }
    #endregion

    #region File Saving / Loading

    private static bool IsLiveScript(string path) =>
        !string.IsNullOrEmpty(path) && path.EndsWith(".lua", StringComparison.OrdinalIgnoreCase);
    
    internal void OpenDemo()
    {
        var path = _fileDialog.OpenPath();
        if (string.IsNullOrWhiteSpace(path)) return;

        if (IsLiveScript(path))
            LoadLiveScript(path);
        else
            LoadFile(path);
    }

    internal void SaveDemo()
    {
        if (_data.FrameCount == 0) return;

        var path = _fileDialog.SavePath();
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            if (!path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                path += ".csv";

            var csv = DemoCSVSerializer.Serialize(_data);
            File.WriteAllText(path, csv);
            Debug.Log($"Saved CSV to: {path}");

            _lastOpenedFile = path;
        }
        catch (Exception e)
        {
            Debug.LogError($"Failed to save demo: {e}");
        }
    }

    private void CheckForFileChanges()
    {
        // Only check for file changes if we have a loaded file and we're not currently recording or resetting
        if (string.IsNullOrWhiteSpace(_lastOpenedFile) || _recording || _resetting)
            return;
        
        // Limit check speed.
        if (Time.realtimeSinceStartup < _nextFileCheck) return;
        _nextFileCheck = Time.realtimeSinceStartup + 0.5f;

        var b = Bench.T0();
        CheckForFileChangesCore();
        Bench.T1(Bench.FileWatch, b);
    }

    private void CheckForFileChangesCore()
    {
        try
        {
            if (!File.Exists(_lastOpenedFile))
                return;

            var currentWriteTime = File.GetLastWriteTime(_lastOpenedFile);

            // If the file has been modified since we last loaded it
            if (_lastFileWriteTime != default && currentWriteTime > _lastFileWriteTime)
            {
                Debug.Log($"File change detected: {_lastOpenedFile}");
                StopPlayback();
                if (IsLiveScript(_lastOpenedFile))
                    StartCoroutine(ReloadLiveScript());
                else
                    StartCoroutine(ReloadFile());
            }
        }
        catch (Exception)
        {
            // File might be temporarily locked during writing
        }
    }

    private bool LoadFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;

        try
        {
            var extension = Path.GetExtension(path).ToLowerInvariant();

            if (extension != ".csv")
            {
                Debug.LogError($"Unsupported file type: {extension}. Only CSV files are supported.");
                return false;
            }

            string csv;
            using (var fs = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite))
            using (var sr = new StreamReader(fs))
            {
                csv = sr.ReadToEnd();
            }

            _data = DemoCSVSerializer.Deserialize(csv);
            Debug.Log($"Loaded CSV from: {path} ({_data.FrameCount} frames)");

            if (_data.CheckpointId >= 0)
            {
                Debug.Log($"Demo Checkpoint: {_data.CheckpointId}");
            }

            _lastOpenedFile = path;
            _lastFileWriteTime = File.GetLastWriteTime(path);

            // Display level and checkpoint information
            if (!string.IsNullOrEmpty(_data.LevelId) && SceneManager.GetActiveScene().name != _data.LevelId)
            {
                Debug.Log($"Demo Level: {_data.LevelId}");
#if !LEGACY
                GameManager.GM.TriggerScenePreUnload();
#endif
                SceneManager.LoadScene(_data.LevelId);
            }

            return true;
        }
        catch (Exception e)
        {
            Debug.LogError($"Failed to load file: {e}");
        }

        return false;
    }
    
    private void LoadLiveScript(string path)
    {
        _lastOpenedFile = path;
        _lastFileWriteTime = File.GetLastWriteTime(path);
        _lastScriptText = ReadShared(path);
        _editLine = -1;
        var level = Live.LiveScript.DeclaredLevel(path);
        Debug.Log($"Loaded live script: {path} (press F5 to run)" +
                  (string.IsNullOrEmpty(level) ? " -- no tas.level() declared, be on the target level first."
                      : $", level {level}"));

        if (!string.IsNullOrEmpty(level) && SceneManager.GetActiveScene().name != level)
        {
#if !LEGACY
            GameManager.GM.TriggerScenePreUnload();
#endif
            SceneManager.LoadScene(level);
        }
    }

    public void StartLivePlayback(string scriptPath)
    {
        if (_recording || _playingBack || _resetting) return;

        var level = Live.LiveScript.DeclaredLevel(scriptPath);
        if (!string.IsNullOrEmpty(level) && SceneManager.GetActiveScene().name != level)
        {
            Debug.Log($"Script Level: {level}");
#if !LEGACY
            GameManager.GM.TriggerScenePreUnload();
#endif
            SceneManager.LoadScene(level);
            return;
        }
        
        var modulesRoot = Live.LiveScript.ResolveModulesRoot(scriptPath, _fileDialog.DemoDirectory);
        if (modulesRoot == null)
        {
            Debug.LogError($"Can't run {scriptPath}: no tas/ module folder found next to it, " +
                           $"in any parent folder, or in {_fileDialog.DemoDirectory}.");
            return;
        }

        Live.LiveScript live;
        try { live = new Live.LiveScript(scriptPath, modulesRoot); }
        catch (Exception e) { Debug.LogError($"Failed to load live script: {e}"); return; }

        StartCoroutine(ResetLevelStateThen(() =>
        {
            _live = live;
            _liveProducedFrame = -1;
            _recording = false;
            _playingBack = true;
            _demoStartFrame = SimFrame;
            _liveLevel = SceneManager.GetActiveScene().name;

            TASInput.disablePause = true;
            TASInput.StartPlayback(this);

            // Console default; the script's own tas.ff_to_edit (run on its first
            // resume, before any frame plays) overrides it.
            SetEditFastForward(EditFfLines, EditFfSpeed);

            Bench.Begin();
        }));
    }

#if LEGACY
    [HideFromIl2Cpp]
#endif
    private IEnumerator ReloadFile()
    {
        if (string.IsNullOrWhiteSpace(_lastOpenedFile))
        {
            Debug.LogWarning("No file to reload. Open a file first.");
            yield break;
        }

        if (!File.Exists(_lastOpenedFile))
        {
            Debug.LogError($"File no longer exists: {_lastOpenedFile}");
            yield break;
        }

        yield return null;

        Debug.Log($"Reloading: {_lastOpenedFile}");
        if (LoadFile(_lastOpenedFile))
            StartPlayback();
    }
    
    private IEnumerator ReloadLiveScript()
    {
        if (string.IsNullOrWhiteSpace(_lastOpenedFile) || !File.Exists(_lastOpenedFile))
            yield break;

        yield return null;

        // Update the timestamp first so we don't re-trigger on our own reload.
        _lastFileWriteTime = File.GetLastWriteTime(_lastOpenedFile);

        // Where the script changed, for fast-forward to the edit. A save with no
        // change keeps the previous edit line, so it replays to the same place.
        var text = ReadShared(_lastOpenedFile);
        if (text != null)
        {
            if (_lastScriptText != null)
            {
                int changed = FirstDifferentLine(_lastScriptText, text);
                if (changed > 0) _editLine = changed;
            }
            _lastScriptText = text;
        }
        Debug.Log($"Reloading live script: {_lastOpenedFile}" + (_editLine > 0 ? $" (first change on line {_editLine})" : ""));
        StartLivePlayback(_lastOpenedFile);
    }
    #endregion

    #region Level and Checkpoint Management

    private void ResetToCheckpoint()
    {
        try
        {
            var saveManager = GameManager.GM.GetComponent<SaveAndCheckpointManager>();
            if (saveManager == null)
            {
                Debug.LogError("SaveAndCheckpointManager not found!");
                return;
            }

            saveManager.ResetToLastCheckpoint();
        }
        catch (Exception e)
        {
            Debug.LogError($"Failed to reset to checkpoint: {e}");
        }
    }

    private void TeleportToCheckpoint(int checkpointId)
    {
        try
        {
            var saveManager = GameManager.GM.GetComponent<SaveAndCheckpointManager>();
            if (saveManager == null)
            {
                Debug.LogError("SaveAndCheckpointManager not found!");
                return;
            }

            // Teleport to specific checkpoint index
            saveManager.TeleportToCheckpointIndexDebug(checkpointId);
            Debug.Log($"Teleported to checkpoint {checkpointId}");
        }
        catch (Exception e)
        {
            Debug.LogError($"Failed to teleport to checkpoint {checkpointId}: {e}");
        }
    }

    /// <summary>
    /// Starts from a checkpoint the way a real run gets there: EnteredCheckpoint()
    /// builds the same save state crossing the trigger would (the restore only uses
    /// its checkpoint name, never the player position), then ResetToLastCheckpoint()
    /// reloads the level to it. The checkpoint transform, the PlayerResizer poke and
    /// the earlier rooms' syncers are all applied by the game during the load, just
    /// as after a normal reset -- unlike TeleportToCheckpoint, which moves the player
    /// after the level has already started.
    /// </summary>
    private void StartFromCheckpoint(int index)
    {
        try
        {
            var saveManager = GameManager.GM.GetComponent<SaveAndCheckpointManager>();
            var checkpoints = Checkpoints();
            if (saveManager == null || index < 0 || index >= checkpoints.Length || checkpoints[index] == null)
            {
                Debug.LogError($"[TAS] start_at_checkpoint({index}): no such checkpoint " +
                               $"(level has {checkpoints.Length}).");
                return;
            }

            saveManager.EnteredCheckpoint(checkpoints[index]);
            saveManager.ResetToLastCheckpoint();
            Debug.Log($"[TAS] starting from checkpoint {index} via the game's reset");
        }
        catch (Exception e)
        {
            Debug.LogError($"Failed to start from checkpoint {index}: {e}");
        }
    }

    private int GetCurrentCheckpointIndex()
    {
        var b = Bench.T0();
        var index = GetCurrentCheckpointIndexCore();
        Bench.T1(Bench.CheckpointIdx, b);
        return index;
    }

    private int GetCurrentCheckpointIndexCore()
    {
        if (SaveGamePatch.currentCheckpoint == null) return -1;

        var checkpoints = Checkpoints();

        // No RoomOrder means no defined ordering, same as before the cache.
        if (!_checkpointsSorted) return -1;

        return Array.IndexOf(checkpoints, SaveGamePatch.currentCheckpoint);
    }

    // Checkpoints are static level geometry, so this list stays valid for the whole scene
    private CheckPoint[] _checkpoints;
    private bool _checkpointsSorted;

    /// <summary>
    /// Every CheckPoint in the level, in room order when the level has a RoomOrder
    /// cached until the scene changes
    /// </summary>
    private CheckPoint[] Checkpoints()
    {
        if (_checkpoints != null &&
            (_checkpoints.Length == 0 || _checkpoints[0] != null))
            return _checkpoints;

        // TODO: This can probably go back to LINQ as long as we make sure to GetComponent<CheckPoint> on Legacy
#if LEGACY
        Il2CppArrayBase<CheckPoint> il2cppArray = global::UnityEngine.GameObject.FindObjectsOfType<CheckPoint>();
        CheckPoint[] array = new CheckPoint[il2cppArray.Length];
        for (int i = 0; i < il2cppArray.Length; i++)
        {
            array[i] = il2cppArray[i].GetComponent<CheckPoint>();
        }
#else
        CheckPoint[] array = GameObject.FindObjectsOfType<CheckPoint>();
#endif

        RoomOrder roomOrder = GameObject.FindObjectOfType<RoomOrder>();
        _checkpointsSorted = roomOrder != null;

        if (_checkpointsSorted)
        {
            // Pull each room index out once, then
            // insertion-sort on the cached keys.
            // Keyed on the checkpoint's top-level room (transform.root), the same key
            // the game's own TeleportToCheckpointIndexDebug and syncers use. Keying on
            // the parent gave -1 for any checkpoint nested deeper than one level.
            int[] order = new int[array.Length];
            for (int i = 0; i < array.Length; i++)
                order[i] = roomOrder.GetRoomIndex(array[i].transform.root);

            for (int i = 1; i < array.Length; i++)
            {
                CheckPoint cp = array[i];
                int key = order[i];
                int j = i - 1;
                while (j >= 0 && order[j] > key)
                {
                    array[j + 1] = array[j];
                    order[j + 1] = order[j];
                    j--;
                }
                array[j + 1] = cp;
                order[j + 1] = key;
            }
        }

        _checkpoints = array;
        return _checkpoints;
    }

    // Public wrapper so the live-script bridge can read the current checkpoint.
    public int CurrentCheckpointIndex() => GetCurrentCheckpointIndex();

    /// <summary>Checkpoints in index order (the indices tas.start_at_checkpoint uses).
    /// sorted is false when the level has no RoomOrder (then indices are -1 elsewhere).</summary>
#if LEGACY
    [HideFromIl2Cpp]
#endif
    internal CheckPoint[] IndexedCheckpoints(out bool sorted)
    {
        var list = Checkpoints();
        sorted = _checkpointsSorted;
        return list;
    }

    /// <summary>How many checkpoints this level has. Shares the cached list.</summary>
    public int CheckpointCount() => Checkpoints().Length;

    #endregion

    #region Scene Reset

#if LEGACY
    [HideFromIl2Cpp]
#endif
    private IEnumerator ResetLevelStateThen(Action afterLoaded)
    {
        if (_resetting) yield break;

        _resetting = true;
        _frozen = false;
        TASInput.blockAllInput = true;
        Time.timeScale = 1;

        Player player = ReInput.players.GetPlayer(0);
        player.controllers.maps.SetAllMapsEnabled(false);

        if (GameManager.GM.player != null)
        {
            var motor = GameManager.GM.player.GetComponent<CharacterMotor>();
            var controller = GameManager.GM.player.GetComponent<CharacterController>();
            motor.ChangeGravity(0f);
            controller.SimpleMove(Vector3.zero);
        }

        yield return null;

#if LEGACY
        // IL2CPP requires UnityAction, not System.Action
        UnityAction<Scene, LoadSceneMode> onLoaded = null;
        Action<Scene, LoadSceneMode> sceneLoadedHandler = (scene, mode) =>
        {
            SceneManager.sceneLoaded -= onLoaded;
            EnablePlayerControls(player);
            StartCoroutine(AfterSceneLoadedPhaseLocked(afterLoaded));
        };
        onLoaded = sceneLoadedHandler;
        SceneManager.sceneLoaded += onLoaded;
#else
        void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= OnLoaded;
            EnablePlayerControls(player);
            StartCoroutine(AfterSceneLoadedPhaseLocked(afterLoaded));
        }
        SceneManager.sceneLoaded += OnLoaded;
#endif

        // Runs play at sensitivity 1; the player's own value comes back when the run stops.
        TASSensitivity.Force();

#if !LEGACY
        GameManager.GM.TriggerScenePreUnload();
#endif
        GameManager.GM.GetComponent<SaveAndCheckpointManager>().RestartLevel();
    }

    private void EnablePlayerControls(Player player)
    {
        var maps = player.controllers.maps;
        maps.SetMapsEnabled(true, ControllerType.Mouse, "Default", "Default");
        maps.SetMapsEnabled(true, ControllerType.Joystick, "Default", "Default");
        maps.SetMapsEnabled(true, ControllerType.Keyboard, "Default");
    }

#if LEGACY
    [HideFromIl2Cpp]
#endif
    private IEnumerator AfterSceneLoadedPhaseLocked(Action afterLoaded)
    {
        TASInput.blockAllInput = false;

        _resetting = false;
        afterLoaded?.Invoke();

        yield break;
    }

    private void OnLoadSetup(Scene scene, LoadSceneMode mode)
    {
        StepsSinceLoad = 0;
        LoadFrame = Time.renderedFrameCount;
        Live.MoveTurnOrder.Reset();
        // The cached checkpoints belong to the scene we just left.
        _checkpoints = null;
        SaveGamePatch.currentCheckpoint = null;
        SaveGamePatch.epoch = 0;

        if (_playingBack && _live != null && !String.IsNullOrEmpty(_liveLevel) && scene.name != _liveLevel)
        {
            Debug.Log("Level finished on frame " + CurrentFrame + "; ending live run.");
            StopPlayback();
        }
        else if (!String.IsNullOrEmpty(_data.LevelId) && scene.name != _data.LevelId)
        {
            if (_playingBack)
            {
                Debug.LogWarning("Level was finished after " + Time.time + " on frame " + CurrentFrame + " with " + (DemoTotalFrames - CurrentFrame - 1) + " frames remaining in the demo.");
                StopPlayback();
            }
        }

        // Only while a run holds the TAS sensitivity: between runs the player keeps
        // their own. A session that closed mid-run gets its value back here.
        TASSensitivity.RecoverIfLeftForced();
        if (TASSensitivity.Forced && GameManager.GM.player != null)
        {
            GameManager.GM.player.GetComponent<MouseLook>().sensitivityX = TASSensitivity.TasValue;
            GameManager.GM.playerCamera.GetComponent<MouseLook>().sensitivityY = TASSensitivity.TasValue;
        }

        QualitySettings.vSyncCount = 0;
        ApplyPlaybackSpeed();
    }

    #endregion
}


public enum PlaybackState
{
    Stopped,
    Playing,
    Recording
}
