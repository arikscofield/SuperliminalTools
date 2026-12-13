using UnityEngine;
using UnityEngine.SceneManagement;

namespace SuperliminalTools.Components.Visual;

class GizmoVisibilityController : MonoBehaviour
{
#if LEGACY
    public GizmoVisibilityController(System.IntPtr ptr) : base(ptr) { }
#endif

    public static GizmoVisibilityController Instance { get; private set; }

    // "Gizmos" is several separate things:
    //   Layers 3, 6, 7       the game's hidden layers (unhidden on the player camera).
    //                        Practice mode's all-at-once toggle only; nothing identifiable
    //                        was ever seen on them, so TAS mode has no switch for them.
    //   Markers              level designers' trigger marker meshes (NoClipCamera layer, tinted
    //                        yellow). Practice mode only: they are hand-placed hints that often
    //                        don't match the real trigger colliders (TriggerVisualizerController).
    //   PlayerCapsule        our player CharacterController capsule (ColliderVisualizer)
    //   MantleCheck          the PlayerLerpMantle trigger (ColliderVisualizer)
    //   MantleSpace          the trigger on PlayerLerpMantle's parent (ColliderVisualizer)
    //   PathProjector        our landing-prediction capsule (PathProjector; also skips its raycasts when off)
    // Markers live on the NoClipCamera layer (15), which is unhidden only while they're on.
    // Our own visuals (player colliders, path prediction) are on VisualLayer instead, which
    // the camera always draws, and each hides its own renderer while its toggle is off.
    // They used to share layer 15, and the markers were hidden by disabling their
    // renderers. That missed markers in rooms the game activates later (e.g. after a
    // checkpoint reset), which then showed up as untinted white boxes.
    public static readonly int[] HiddenLayers = { 3, 6, 7 };
    private readonly System.Collections.Generic.HashSet<int> _shownLayers = new();
    public bool ShowMarkers { get; private set; }
    public bool ShowPlayerCapsule { get; private set; }
    public bool ShowMantleCheck { get; private set; }
    public bool ShowMantleSpace { get; private set; }
    public bool ShowPathProjector { get; private set; }

#if LEGACY
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]   // managed enum parameter
#endif
    public bool IsShown(ColliderVisualizer.Part part) => part switch
    {
        ColliderVisualizer.Part.PlayerCapsule => ShowPlayerCapsule,
        ColliderVisualizer.Part.MantleCheck => ShowMantleCheck,
        ColliderVisualizer.Part.MantleSpace => ShowMantleSpace,
        _ => false,
    };

    /// <summary>Layer for our own debug visuals: one the player camera always renders.
    /// They have no colliders, so the layer only decides visibility.</summary>
    public static int VisualLayer => LayerMask.NameToLayer("Ignore Raycast");

    private bool AnyPlayerCollider => ShowPlayerCapsule || ShowMantleCheck || ShowMantleSpace;

    /// <summary>True if any gizmo part is on.</summary>
    public bool ShowGizmos => _shownLayers.Count > 0 || ShowMarkers || AnyPlayerCollider || ShowPathProjector;


    private Material _triggerBoxMaterial;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            Debug.LogError("Duplicate GizmoVisibilityController");
            return;
        }

        Instance = this;

#if LEGACY
        SceneManager.sceneLoaded += (UnityEngine.Events.UnityAction<Scene, LoadSceneMode>)OnSceneLoaded;
#else
        SceneManager.sceneLoaded += OnSceneLoaded;
#endif
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode loadMode)
    {
        Apply();
    }

    /// <summary>F3 / menu: everything on, or (if anything is on) everything off.</summary>
    public void ToggleGizmosVisible()
    {
        bool on = !ShowGizmos;
        _shownLayers.Clear();
        if (on) foreach (var l in HiddenLayers) _shownLayers.Add(l);
        ShowMarkers = ShowPlayerCapsule = ShowMantleCheck = ShowMantleSpace = ShowPathProjector = on;
        Apply();
    }

    public void TogglePlayerCapsule() { ShowPlayerCapsule = !ShowPlayerCapsule; Apply(); }
    public void ToggleMantleCheck() { ShowMantleCheck = !ShowMantleCheck; Apply(); }
    public void ToggleMantleSpace() { ShowMantleSpace = !ShowMantleSpace; Apply(); }
    public void TogglePathProjector() { ShowPathProjector = !ShowPathProjector; Apply(); }

    private void Apply()
    {
        SetCameraCullingMask();
        if (ShowMarkers) SetDefaultTriggerBoxMaterial();
    }

    private void SetCameraCullingMask()
    {
        // -32969 == ~(1 << 3 | 1 << 6 | 1 << 7 | 1 << 15): hides layers 3, 6, 7, and 15 (NoClipCamera)
        int hidden = ShowMarkers ? 0 : 1 << 15;
        foreach (var l in HiddenLayers) if (!_shownLayers.Contains(l)) hidden |= 1 << l;
        var cullingMask = ~hidden;

        if (GameManager.GM.playerCamera != null)
            GameManager.GM.playerCamera.cullingMask = cullingMask;

        var pm = PortalInstanceTracker.instance.PortalManager;
        if (pm != null)
        {
            var prti = pm.GetComponentInChildren<PortalRenderTextureImplementation>();
            if (prti != null)
            {
#if LEGACY
                prti.defaultMainCameraCullingMask = cullingMask;
#else
                var cullingMaskField = HarmonyLib.AccessTools.Field(typeof(PortalRenderTextureImplementation), "defaultMainCameraCullingMask");
                cullingMaskField.SetValue(prti, cullingMask);
#endif
            }
        }
    }

    private void SetDefaultTriggerBoxMaterial()
    {
        if (_triggerBoxMaterial == null)
        {
            var color = Color.yellow;
            color.a = 0.05f;
            _triggerBoxMaterial = Utility.GetTransparentMaterial(color);
            _triggerBoxMaterial.EnableKeyword("_EMISSION");
            _triggerBoxMaterial.SetColor("_EmissionColor", color);
        }

        var mat = _triggerBoxMaterial;

        var objs = GameObject.FindGameObjectsWithTag("_Interactive");
        int noClipLayer = LayerMask.NameToLayer("NoClipCamera");
        
        foreach (var obj in objs)
        {
            foreach (var renderer in obj.GetComponentsInChildren<MeshRenderer>())
            {
                if (renderer.gameObject.layer == noClipLayer)
                {
                    renderer.sharedMaterial = mat;
                }
            }
        }
    }
}