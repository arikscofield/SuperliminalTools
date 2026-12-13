using System.Collections.Generic;
using SuperliminalTools.Components;
using SuperliminalTools.Components.Visual;
using SuperliminalTools.Patches;
using SuperliminalTools.TASMod.Demo;
using UnityEngine;
using UnityEngine.SceneManagement;
#if LEGACY
using Il2CppInterop.Runtime.Attributes;
#endif

namespace SuperliminalTools.TASMod;

/// <summary>
/// Shows where a checkpoint reset puts the player, for every checkpoint in the level.
///
/// What the game does (SaveAndCheckpointManager._RestoreSaveGameState, 1.10.2023.2.17):
/// the save never has HasFullInfo, so a reset looks the checkpoint up BY NAME
/// (CheckPoint.GetName(): its Name, or else the top-level room's name) among
/// FindObjectsOfType&lt;CheckPoint&gt;() and takes the first match. The player then gets
/// that checkpoint's position, rotation and lossyScale (then PlayerResizer.Poke).
/// So checkpoints sharing a name all reset to one spot: those are drawn as a label
/// only, pointing at the checkpoint they really reset to.
///
/// Each reset spot is drawn as the player's capsule at that pose and scale (orange;
/// green for the current checkpoint), with an arrow at eye height for the facing and
/// a label "CP index  name". The index is DemoRecorder's (tas.start_at_checkpoint,
/// sections). Purely visual: no colliders, drawn on GizmoVisibilityController.VisualLayer.
/// </summary>
public class CheckpointVisualizerController : MonoBehaviour
{
#if LEGACY
    public CheckpointVisualizerController(System.IntPtr ptr) : base(ptr) { }
#endif
    public static CheckpointVisualizerController Instance { get; private set; }

    public bool Visible { get; private set; }

    /// <summary>Label size multiplier (console checkpoints_label_size).</summary>
    public static float LabelSize = 1f;

    private static readonly Color SpotColor = new(1f, 0.55f, 0f, 0.3f);
    private static readonly Color CurrentColor = new(0.2f, 1f, 0.3f, 0.4f);

    private class Marker
    {
        public CheckPoint Cp;
        public bool IsTarget;          // a reset can land here
        public Transform Root;
        public Renderer[] Body;        // capsule + arrow (targets only)
        public TextMesh Label;
        public Vector3 LabelAnchor;    // world point the label sits above
    }

    private readonly List<Marker> _markers = new();
    private GameObject _root;
    private Material _spotMat, _currentMat;
    private bool _dirty;
    private int _builtCount = -1;
    private float _nextRecheck;
    private CheckPoint _shownCurrent;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
#if LEGACY
        SceneManager.sceneLoaded += (UnityEngine.Events.UnityAction<Scene, LoadSceneMode>)OnSceneLoaded;
#else
        SceneManager.sceneLoaded += OnSceneLoaded;
#endif
    }

    // Rebuilt on the next LateUpdate, once the new scene's objects are set up.
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => _dirty = true;

    public void Toggle()
    {
        Visible = !Visible;
        if (Visible) Rebuild();
        else Clear();
    }

    private void LateUpdate()
    {
        if (!Visible) return;

        // Rooms switch on as the level goes, and FindObjectsOfType only sees active
        // ones, so recheck the count once a second.
        if (_dirty || _root == null)
            Rebuild();
        else if (Time.realtimeSinceStartup >= _nextRecheck)
        {
            _nextRecheck = Time.realtimeSinceStartup + 1f;
            if (ActiveCheckpoints().Length != _builtCount) Rebuild();
        }

        if (_shownCurrent != SaveGamePatch.currentCheckpoint) UpdateColors();
        UpdateLabels();
    }

    #region Game lookup (shared with the trigger hover info)

    /// <summary>Active checkpoints in FindObjectsOfType order (what the reset searches).</summary>
#if LEGACY
    [HideFromIl2Cpp]
#endif
    internal static CheckPoint[] ActiveCheckpoints()
    {
#if LEGACY
        var found = Object.FindObjectsOfType<CheckPoint>();
        var array = new CheckPoint[found.Length];
        for (int i = 0; i < found.Length; i++) array[i] = found[i].GetComponent<CheckPoint>();
        return array;
#else
        return Object.FindObjectsOfType<CheckPoint>();
#endif
    }

    /// <summary>The checkpoint a reset to cp actually lands on: the first active
    /// checkpoint with the same name.</summary>
#if LEGACY
    [HideFromIl2Cpp]
#endif
    internal static CheckPoint ResetTarget(CheckPoint cp, CheckPoint[] active)
    {
        var name = cp.GetName();
        foreach (var c in active)
            if (c != null && c.GetName() == name) return c;
        return cp;
    }

    /// <summary>DemoRecorder's index for cp (tas.start_at_checkpoint), or -1.</summary>
#if LEGACY
    [HideFromIl2Cpp]
#endif
    internal static int IndexOf(CheckPoint cp)
    {
        if (DemoRecorder.Instance == null) return -1;
        var list = DemoRecorder.Instance.IndexedCheckpoints(out bool sorted);
        if (!sorted) return -1;
        return System.Array.IndexOf(list, cp);
    }

    /// <summary>One line about a checkpoint and where resetting to it goes.</summary>
#if LEGACY
    [HideFromIl2Cpp]
#endif
    internal static string Describe(CheckPoint cp)
    {
        var active = ActiveCheckpoints();
        var target = ResetTarget(cp, active);
        int idx = IndexOf(cp);
        var s = $"CP {(idx >= 0 ? idx.ToString() : "?")}  '{cp.GetName()}'";
        if (target != cp)
        {
            int t = IndexOf(target);
            s += $"  -> resets at CP {(t >= 0 ? t.ToString() : "?")} (same name)";
        }
        if (cp == SaveGamePatch.currentCheckpoint) s += "  (current)";
        var p = target.transform.position;
        s += $"  reset pos ({p.x:0.00}, {p.y:0.00}, {p.z:0.00}) yaw {target.transform.eulerAngles.y:0.0} scale {target.transform.lossyScale.x:0.###}";
        return s;
    }

    #endregion

    #region Build

    private void Clear()
    {
        if (_root != null) Destroy(_root);
        _root = null;
        _markers.Clear();
        _builtCount = -1;
    }

    private void Rebuild()
    {
        Clear();
        _dirty = false;
        _nextRecheck = Time.realtimeSinceStartup + 1f;

        var active = ActiveCheckpoints();
        _builtCount = active.Length;
        // Not DontDestroyOnLoad: goes with the scene, like the checkpoints.
        _root = new GameObject("SuperliminalTools_CheckpointMarkers");
        _root.hideFlags = HideFlags.HideInHierarchy;

        if (_spotMat == null) _spotMat = Utility.GetTransparentMaterial(SpotColor);
        if (_currentMat == null) _currentMat = Utility.GetTransparentMaterial(CurrentColor);

        // Player shape in its own (unscaled) units; the reset applies the checkpoint's scale.
        var player = GameManager.GM != null ? GameManager.GM.player : null;
        var cc = player != null ? player.GetComponent<CharacterController>() : null;
        float height = cc != null ? cc.height : 2f;
        float radius = cc != null ? cc.radius : 0.5f;
        Vector3 center = cc != null ? cc.center : new Vector3(0f, 1f, 0f);
        Vector3 eye = center + Vector3.up * (height * 0.4f);
        var cam = GameManager.GM != null ? GameManager.GM.playerCamera : null;
        // Eye height from the live camera, in the player's unscaled local space
        // (InverseTransformPoint divides by the player's scale).
        if (player != null && cam != null)
            eye = player.transform.InverseTransformPoint(cam.transform.position);

        foreach (var cp in active)
        {
            if (cp == null) continue;
            var target = ResetTarget(cp, active);
            var m = new Marker { Cp = cp, IsTarget = target == cp };

            var t = cp.transform;
            var root = new GameObject("CP").transform;
            root.SetParent(_root.transform, false);
            root.SetPositionAndRotation(t.position, t.rotation);
            m.Root = root;

            Vector3 scale = t.lossyScale;
            if (m.IsTarget)
            {
                // Player pose: position, rotation, and localScale = checkpoint lossyScale.
                var body = new GameObject("Body").transform;
                body.SetParent(root, false);
                body.localScale = scale;

                var capsule = Primitive(PrimitiveType.Capsule, body);
                capsule.transform.localPosition = center;
                capsule.transform.localScale = new Vector3(radius * 2f, height / 2f, radius * 2f);

                // Facing: a bar from the eye forward, and a small block at its tip.
                float len = radius * 3f;
                var bar = Primitive(PrimitiveType.Cube, body);
                bar.transform.localPosition = eye + Vector3.forward * (len / 2f);
                bar.transform.localScale = new Vector3(radius * 0.12f, radius * 0.12f, len);
                var tip = Primitive(PrimitiveType.Cube, body);
                tip.transform.localPosition = eye + Vector3.forward * len;
                tip.transform.localScale = Vector3.one * radius * 0.35f;

                m.Body = new[] { capsule.GetComponent<Renderer>(), bar.GetComponent<Renderer>(), tip.GetComponent<Renderer>() };
                m.LabelAnchor = t.position + t.rotation * Vector3.Scale(center + Vector3.up * (height * 0.5f + radius * 0.3f), scale);
            }
            else
            {
                m.LabelAnchor = t.position + Vector3.up * scale.y;
            }

            m.Label = MakeLabel(root);
            _markers.Add(m);
        }

        _shownCurrent = null;
        UpdateColors();
    }

    private GameObject Primitive(PrimitiveType type, Transform parent)
    {
        var go = GameObject.CreatePrimitive(type);
        var col = go.GetComponent<Collider>();
        col.enabled = false;   // never part of the simulation
        Destroy(col);
        go.layer = GizmoVisibilityController.VisualLayer;
        go.transform.SetParent(parent, false);
        var r = go.GetComponent<MeshRenderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sharedMaterial = _spotMat;
        return go;
    }

    private static TextMesh MakeLabel(Transform parent)
    {
        var go = new GameObject("Label");
        go.layer = GizmoVisibilityController.VisualLayer;
        go.transform.SetParent(parent, false);
        var label = go.AddComponent<TextMesh>();
        var font = Components.UI.FontAssetLoader.GetFontOrDefault();
        label.font = font;
        go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        label.fontSize = 48;
        label.anchor = TextAnchor.LowerCenter;
        label.alignment = TextAlignment.Center;
        return label;
    }

    private void UpdateColors()
    {
        _shownCurrent = SaveGamePatch.currentCheckpoint;
        var active = ActiveCheckpoints();
        CheckPoint currentTarget = _shownCurrent != null ? ResetTarget(_shownCurrent, active) : null;

        foreach (var m in _markers)
        {
            if (m.Cp == null) continue;
            bool current = m.Cp == currentTarget;
            if (m.Body != null)
                foreach (var r in m.Body)
                    if (r != null) r.sharedMaterial = current ? _currentMat : _spotMat;

            int idx = IndexOf(m.Cp);
            string text = $"CP {(idx >= 0 ? idx.ToString() : "?")}  {m.Cp.GetName()}";
            if (!m.IsTarget)
            {
                int t = IndexOf(ResetTarget(m.Cp, active));
                text += $"\nresets at CP {(t >= 0 ? t.ToString() : "?")} (same name)";
            }
            if (m.Cp == _shownCurrent) text += "\n(current)";
            m.Label.text = text;
            var c = m.IsTarget ? (current ? CurrentColor : SpotColor) : new Color(0.7f, 0.7f, 0.7f);
            c.a = 1f;
            m.Label.color = c;
        }
    }

    /// <summary>Labels face the viewer and keep a steady on-screen size.</summary>
    private void UpdateLabels()
    {
        if (!TraceController.ViewPose(out var origin, out var rot)) return;
        foreach (var m in _markers)
        {
            if (m.Label == null) continue;
            var t = m.Label.transform;
            float dist = Mathf.Max(0.5f, Vector3.Distance(origin, m.LabelAnchor));
            t.SetPositionAndRotation(m.LabelAnchor, rot);
            t.localScale = Vector3.one * (dist * 0.003f * LabelSize);
        }
    }

    #endregion
}
