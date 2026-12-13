using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

namespace SuperliminalTools.Components.Visual;

class RenderDistanceController : MonoBehaviour
{
#if LEGACY
    public RenderDistanceController(System.IntPtr ptr) : base(ptr) { }
#endif
    public static RenderDistanceController Instance { get; private set; }

    public float RenderDistance { get; private set; }
    public bool DisableRendering {  get; private set; }

    /// <summary>True while fast-forward shows the throttled preview rather than
    /// the blank screen (see SetFastForward).</summary>
    public bool PreviewActive { get; private set; }
    
    // Display-only settings to change during high-speed speedups
    private ShadowQuality _savedShadows;
    private float _savedShadowDistance;
    private int _savedPixelLights;
    private int _savedAntiAliasing;
    private bool _saved;

    // ---- fast-forward preview ---------------------------------------------
    // While fast-forwarding, the player camera only draws a frame every 1/rate
    // seconds of real time, into an offscreen texture that the clear camera copies
    // to the screen every frame. The simulation runs near full speed and you still see a
    // live picture. The rate falls with speed: PreviewHzMax just above Threshold,
    // PreviewHzMin at BlankAbove (see PreviewHzFor). --ff-preview-hz=0 restores the
    // old blank fast-forward.

    /// <summary>Real-time frames per second drawn at BlankAbove (the choppiest preview).
    /// 0 = no preview: blank above Threshold.</summary>
    internal static float PreviewHzMin = ReadFloatArg("--ff-preview-hz=", 10f);

    /// <summary>Real-time frames per second drawn just above Threshold.</summary>
    internal static float PreviewHzMax = ReadFloatArg("--ff-preview-hz-max=", 50f);

    /// <summary>Playback speed (multiplier) above which fast-forward reduces rendering.
    /// At or below it rendering is normal.</summary>
    internal static readonly float Threshold = ReadFloatArg("--ff-threshold=", 2f);

    /// <summary>Above this speed fast-forward draws nothing at all -- the original
    /// fastest mode, unchanged. Between Threshold and this it shows the preview.</summary>
    internal static readonly float BlankAbove = ReadFloatArg("--ff-blank-above=", 10f);

    /// <summary>--ff-ignore-visibility: reduce rendering even in levels whose gameplay
    /// depends on what is drawn (see KeepFullRenderingForLevel).</summary>
    private static readonly bool IgnoreVisibility =
        Array.IndexOf(Environment.GetCommandLineArgs(), "--ff-ignore-visibility") >= 0;

    /// <summary>False on fast-forward frames that are not drawn.</summary>
    public bool RenderingThisFrame { get; private set; } = true;

    /// <summary>Preview rate for a playback multiplier between Threshold and BlankAbove:
    /// linear from PreviewHzMax down to PreviewHzMin.</summary>
    internal static float PreviewHzFor(float multiplier)
    {
        if (PreviewHzMin <= 0f) return 0f;   // --ff-preview-hz=0: no preview, blank fast-forward
        float span = BlankAbove - Threshold;
        float t = span > 0f ? Mathf.Clamp01((multiplier - Threshold) / span) : 1f;
        return Mathf.Lerp(Mathf.Max(PreviewHzMax, PreviewHzMin), PreviewHzMin, t);
    }

    /// <summary>Preview rate in use (set by SetFastForward).</summary>
    public float CurrentPreviewHz { get; private set; }

    private RenderTexture _previewRT;
    private CommandBuffer _previewBlit;
    private bool _previewBlitAttached;
    private float _nextPreview;

    // Per-scene cache for KeepFullRenderingForLevel.
    private int _visibilityCheckedScene = -1;
    private bool _levelHasVisibilityLogic;

    private static float ReadFloatArg(string prefix, float fallback)
    {
        foreach (var arg in Environment.GetCommandLineArgs())
        {
            if (!arg.StartsWith(prefix)) continue;
            if (float.TryParse(arg.Substring(prefix.Length), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var v) && v >= 0f)
                return v;
            Debug.LogError($"Could not parse '{arg}'; using {fallback}.");
        }
        return fallback;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            Debug.LogError("Duplicate RenderDistanceController");
            return;
        }

        Instance = this;
        RenderDistance = 1000f;
        DisableRendering = false;

#if LEGACY
        SceneManager.sceneLoaded += (UnityEngine.Events.UnityAction<Scene, LoadSceneMode>)OnSceneLoad;
#else
        SceneManager.sceneLoaded += OnSceneLoad;
#endif  
    }

    private void OnSceneLoad(Scene scene, LoadSceneMode loadMode)
    {
        _visibilityCheckedScene = -1;
        ApplyMode();
    }

    /// <summary>
    /// True when the current level has gameplay that depends on whether something
    /// was drawn this frame, so reducing rendering would change the run. VisionTrap
    /// checks Renderer.isVisible before it closes its wall / destroys its target,
    /// and isVisible is only true for objects a camera actually rendered.
    /// Logs once per scene when it forces full rendering.
    /// </summary>
    public bool KeepFullRenderingForLevel()
    {
        var scene = SceneManager.GetActiveScene();
        if (_visibilityCheckedScene != scene.handle)
        {
            _visibilityCheckedScene = scene.handle;
            _levelHasVisibilityLogic = false;
            // FindObjectsOfTypeAll also sees objects in rooms that aren't active yet;
            // the scene check drops prefab assets.
            foreach (var vt in Resources.FindObjectsOfTypeAll<VisionTrap>())
            {
                if (vt != null && vt.gameObject.scene.IsValid()) { _levelHasVisibilityLogic = true; break; }
            }

            if (_levelHasVisibilityLogic)
                Debug.LogWarning(IgnoreVisibility
                    ? "[TAS] this level has VisionTrap (gameplay depends on rendering); " +
                      "--ff-ignore-visibility set, so fast-forward may not match 1x here."
                    : "[TAS] this level has VisionTrap (gameplay depends on rendering); " +
                      "fast-forward keeps full rendering here so runs match 1x. " +
                      "--ff-ignore-visibility overrides this.");
        }
        return _levelHasVisibilityLogic && !IgnoreVisibility;
    }

    /// <summary>Decides each frame whether the fast-forward camera draws.</summary>
    private void LateUpdate()
    {
        if (!PreviewActive)
        {
            // Full rendering, or blank fast-forward (cameras stay off).
            RenderingThisFrame = !DisableRendering;
            return;
        }

        var cam = GameManager.GM != null ? GameManager.GM.playerCamera : null;
        bool draw = CurrentPreviewHz > 0f && cam != null && Time.realtimeSinceStartup >= _nextPreview;
        if (draw)
        {
            // Step from the previous slot (not from now) so the rate holds even when
            // frames don't land exactly on it; resync after a stall.
            float now = Time.realtimeSinceStartup;
            _nextPreview = Mathf.Max(_nextPreview + 1f / CurrentPreviewHz, now);
            EnsurePreviewTarget();
            if (cam.targetTexture != _previewRT) cam.targetTexture = _previewRT;
        }
        if (cam != null) cam.enabled = draw;
        RenderingThisFrame = draw;
    }

    /// <summary>
    /// Offscreen target at exactly the screen's size, so the camera's pixel rect --
    /// and with it ScreenPointToRay, which the grab code uses -- is unchanged.
    /// </summary>
    private void EnsurePreviewTarget()
    {
        if (_previewRT == null || _previewRT.width != Screen.width || _previewRT.height != Screen.height)
        {
            var cam = GameManager.GM != null ? GameManager.GM.playerCamera : null;
            if (cam != null && cam.targetTexture == _previewRT) cam.targetTexture = null;
            if (_previewRT != null) _previewRT.Release();
            _previewRT = new RenderTexture(Screen.width, Screen.height, 24);
            _previewRT.hideFlags = HideFlags.HideAndDontSave;
        }

        // Copy the last preview to the screen every frame, from the clear camera, so
        // the picture holds steady between previews. A straight blit, not a UI
        // overlay: the scene's alpha channel is arbitrary and would show through.
        EnsureClearCamera();
        if (_previewBlit == null)
            _previewBlit = new CommandBuffer { name = "SuperliminalTools fast-forward preview" };
        _previewBlit.Clear();
        _previewBlit.Blit(_previewRT, new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget));
        if (!_previewBlitAttached && _clearCam != null)
        {
            _clearCam.AddCommandBuffer(CameraEvent.AfterEverything, _previewBlit);
            _previewBlitAttached = true;
        }
    }

    public void SetRenderDistance(float distance)
    {
        RenderDistance = distance;
        ApplyRenderDistance(RenderDistance);
    }

    /// <summary>
    /// Original on/off switch: false is the blank fast-forward (cameras off, render
    /// distance 0.1), true is normal rendering.
    /// </summary>
    public void SetRendering(bool render) => SetFastForward(!render, preview: false);

    /// <summary>
    /// Fast-forward rendering state: off (normal), on with the throttled preview
    /// drawn previewHz times per real second, or on and blank. The blank mode is
    /// exactly the original fast-forward.
    /// </summary>
    public void SetFastForward(bool on, bool preview, float previewHz = 0f)
    {
        preview = on && preview && previewHz > 0f;
        CurrentPreviewHz = preview ? previewHz : 0f;
        if (on == DisableRendering && preview == PreviewActive) return;
        DisableRendering = on;
        PreviewActive = preview;
        ApplyMode();
    }

    private void ApplyMode()
    {
        // The preview camera has to see the level when it draws; only the blank
        // mode shrinks the render distance to nothing.
        ApplyRenderDistance(!DisableRendering || PreviewActive ? RenderDistance : .1f);
        ApplyFastForwardRendering(DisableRendering);

        if (!PreviewActive)
        {
            var cam = GameManager.GM != null ? GameManager.GM.playerCamera : null;
            if (cam != null && _previewRT != null && cam.targetTexture == _previewRT) cam.targetTexture = null;
            if (_previewBlitAttached && _clearCam != null)
            {
                _clearCam.RemoveCommandBuffer(CameraEvent.AfterEverything, _previewBlit);
                _previewBlitAttached = false;
            }
        }
    }

    private void ApplyRenderDistance(float distance)
    {
        var playerCamera = GameManager.GM.playerCamera;
        if (playerCamera == null) return;

        playerCamera.GetComponent<CameraSettingsLayer>().enabled = false;

        playerCamera.farClipPlane = distance;

        if (distance > 1000)
        {
            playerCamera.clearFlags = CameraClearFlags.SolidColor;
            playerCamera.backgroundColor = new Color(.15f, .15f, .15f, 1f);

            playerCamera.cullingMatrix = new(Vector4.positiveInfinity,
                Vector4.positiveInfinity,
                Vector4.positiveInfinity,
                Vector4.positiveInfinity);
        }
        else if (distance < 1)
        {
            playerCamera.clearFlags = CameraClearFlags.SolidColor;
            playerCamera.backgroundColor = new Color(.15f, .15f, .15f, 1f);

            playerCamera.cullingMatrix = new(Vector4.zero,
                Vector4.zero,
                Vector4.zero,
                Vector4.zero);
        }
        else
        {
            playerCamera.clearFlags = CameraClearFlags.Skybox;
            playerCamera.ResetCullingMatrix();
        }
    }
    
    
    // Screen-space-overlay canvases draw straight to the backbuffer, after and
    // independent of every camera. With both game cameras disabled nothing clears
    // that buffer, so the crosshair, subtitles, save icon and our own HUD composite
    // on top of whatever the last rendered frame left behind and smear -- and
    // alternate between two stale buffers, which is the flicker. This camera draws
    // nothing and exists purely to issue the clear.
    private Camera _clearCam;

    private void EnsureClearCamera()
    {
        if (_clearCam != null) return;

        var go = new GameObject("SuperliminalTools_FastForwardClear");
        go.hideFlags = HideFlags.HideAndDontSave;
        DontDestroyOnLoad(go);

        _clearCam = go.AddComponent<Camera>();
        _clearCam.cullingMask = 0;                 // render nothing
        _clearCam.clearFlags = CameraClearFlags.SolidColor;
        _clearCam.backgroundColor = new Color(.15f, .15f, .15f, 1f);
        _clearCam.depth = -100;                    // clear before anything else
        _clearCam.farClipPlane = 1f;
        _clearCam.useOcclusionCulling = false;
        _clearCam.allowHDR = false;
        _clearCam.allowMSAA = false;
        _clearCam.enabled = false;

        // Left untagged on purpose: Camera.main resolves by the MainCamera tag, so
        // anything in the game reaching for it is unaffected.
    }

    private void ApplyFastForwardRendering(bool ff)
    {
        var cam = GameManager.GM != null ? GameManager.GM.playerCamera : null;
        if (cam != null)
        {
            cam.enabled = !ff;
            // Back to drawing straight to the screen; see EnsurePreviewTarget.
            if (!ff && _previewRT != null && cam.targetTexture == _previewRT) cam.targetTexture = null;
        }
        _nextPreview = 0f;                     // first fast-forward frame draws at once
        RenderingThisFrame = !ff;

        var guiCam = GameManager.GM != null ? GameManager.GM.guiCamera : null;
        if (guiCam != null) guiCam.enabled = !ff;

        EnsureClearCamera();
        if (_clearCam != null) _clearCam.enabled = ff;

        if (ff)
        {
            if (!_saved)
            {
                _savedShadows        = QualitySettings.shadows;
                _savedShadowDistance = QualitySettings.shadowDistance;
                _savedPixelLights    = QualitySettings.pixelLightCount;
                _savedAntiAliasing   = QualitySettings.antiAliasing;
                _saved = true;
            }
            QualitySettings.shadows        = ShadowQuality.Disable;
            QualitySettings.shadowDistance = 0f;
            QualitySettings.pixelLightCount = 0;
            QualitySettings.antiAliasing   = 0;
        }
        else if (_saved)
        {
            QualitySettings.shadows        = _savedShadows;
            QualitySettings.shadowDistance = _savedShadowDistance;
            QualitySettings.pixelLightCount = _savedPixelLights;
            QualitySettings.antiAliasing   = _savedAntiAliasing;
            _saved = false;
        }
        
    }
}
