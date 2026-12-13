using UnityEngine;

namespace SuperliminalTools.TASMod;

/// <summary>
/// Detached spectator view ("leave your body").
///
/// A separate camera rendered the walls black: the game's own camera carries
/// setup (command buffers, depth texture, post-processing) that some level shaders
/// need. So instead the *player* camera is moved to the free pose just for its
/// render (OnPreCull) and put back right after (OnPostRender), via FreeCamPose on
/// the camera. Gameplay code (Update/FixedUpdate raycasts, grabbing) only ever
/// sees the real pose.
///
/// Rendering from elsewhere does change Renderer.isVisible, so in levels where
/// gameplay reads visibility (VisionTrap) the free camera is refused.
///
/// Controls: mouse look, WASD move, Space/C up/down, Shift faster, scroll = speed.
/// Mouse deltas come from the game's real Rewired look axes (captured in TASInput
/// before playback overrides them). While it's on and no demo is playing, the
/// player's own controls read idle, so the player stays put; Esc still opens the
/// game's pause menu, and the free camera holds still while that menu is up.
/// </summary>
public class FreeCamController : MonoBehaviour
{
#if LEGACY
    public FreeCamController(System.IntPtr ptr) : base(ptr) { }
#endif
    public static FreeCamController Instance { get; private set; }
    public static bool Active { get; private set; }

    public static float LookScale = 1.5f;

    /// <summary>Free view pose (world space).</summary>
    public static Vector3 Position { get; private set; }
    public static Quaternion Rotation { get; private set; }

    private float _yaw, _pitch;
    private float _speed = 8f;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
    }

    public void Toggle() => SetActive(!Active);

    public void SetActive(bool on)
    {
        var playerCam = GameManager.GM != null ? GameManager.GM.playerCamera : null;
        if (on && playerCam == null) return;
        if (on && Components.Visual.RenderDistanceController.Instance.KeepFullRenderingForLevel())
        {
            TASConsole.Instance?.Print("free camera is off in this level: its gameplay depends on what the player camera sees (VisionTrap)");
            return;
        }
        Active = on;
        if (on)
        {
            Position = playerCam.transform.position;
            var e = playerCam.transform.eulerAngles;
            _yaw = e.y;
            _pitch = e.x > 180f ? e.x - 360f : e.x;
            Rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            EnsurePoseHook(playerCam);
        }
    }

    private PauseMenu _pauseMenu;
    private int _nextPauseMenuSearch;

    /// <summary>The game's Esc menu is up: the mouse is for its buttons, so the free
    /// camera holds still.</summary>
    private bool GamePauseMenuOpen()
    {
        // Re-found after scene loads; the search is throttled for scenes without one.
        if (_pauseMenu == null && Time.frameCount >= _nextPauseMenuSearch)
        {
            _pauseMenu = FindObjectOfType<PauseMenu>();
            _nextPauseMenuSearch = Time.frameCount + 50;
        }
        return _pauseMenu != null && _pauseMenu.isInMenu;
    }

    private static void EnsurePoseHook(Camera cam)
    {
        if (cam.GetComponent<FreeCamPose>() == null) cam.gameObject.AddComponent<FreeCamPose>();
    }

    private void LateUpdate()
    {
        if (!Active) return;
        var playerCam = GameManager.GM != null ? GameManager.GM.playerCamera : null;
        if (playerCam != null) EnsurePoseHook(playerCam);   // camera is re-created on scene load
        if (TASConsole.IsOpen || GamePauseMenuOpen()) return;

        float dt = Time.unscaledDeltaTime;
        _yaw += TASInput.RealLookH * LookScale;
        _pitch = Mathf.Clamp(_pitch - TASInput.RealLookV * LookScale, -89f, 89f);
        Rotation = Quaternion.Euler(_pitch, _yaw, 0f);

        _speed = Mathf.Clamp(_speed * Mathf.Pow(1.15f, Input.mouseScrollDelta.y), 0.5f, 500f);
        var move = Vector3.zero;
        if (Input.GetKey(KeyCode.W)) move += Vector3.forward;
        if (Input.GetKey(KeyCode.S)) move += Vector3.back;
        if (Input.GetKey(KeyCode.D)) move += Vector3.right;
        if (Input.GetKey(KeyCode.A)) move += Vector3.left;
        var v = Rotation * move;
        if (Input.GetKey(KeyCode.Space)) v += Vector3.up;
        if (Input.GetKey(KeyCode.C)) v += Vector3.down;
        float boost = Input.GetKey(KeyCode.LeftShift) ? 4f : 1f;
        Position += v * (_speed * boost * dt);
    }
}

/// <summary>
/// Lives on the player camera. Swaps in the free pose for the render only.
/// </summary>
public class FreeCamPose : MonoBehaviour
{
#if LEGACY
    public FreeCamPose(System.IntPtr ptr) : base(ptr) { }
#endif
    private bool _swapped;
    private Vector3 _pos;
    private Quaternion _rot;

    private void OnPreCull()
    {
        if (!FreeCamController.Active || _swapped) return;
        _pos = transform.localPosition;
        _rot = transform.localRotation;
        _swapped = true;
        transform.SetPositionAndRotation(FreeCamController.Position, FreeCamController.Rotation);
    }

    private void OnPostRender() => Restore();
    private void OnDisable() => Restore();
    private void Update() => Restore();   // safety net if a render was skipped

    private void Restore()
    {
        if (!_swapped) return;
        transform.localPosition = _pos;
        transform.localRotation = _rot;
        _swapped = false;
    }
}
