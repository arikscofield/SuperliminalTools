using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SuperliminalTools.Components.Visual;

/// <summary>
/// Draws the game's trigger colliders at their real shape, size and position --
///
/// Covers every trigger collider whose GameObject has a MOSTTriggerBase (the game's
/// generic trigger, which checkpoints are wired to) or a CheckPoint. Shapes are
/// parented to the collider, so triggers in rooms that aren't active yet appear
/// when their room does. Purely visual: the shapes have no colliders.
///
/// Hover: the shape under the view centre (free camera if on, else the player
/// camera) is highlighted yellow and described on the HUD (HoverText); the console's
/// trigger_info prints every field. The hit test is done here in each shape's local
/// space (no physics query), against the shape's box / sphere, the capsule's bounding
/// box, or the mesh's bounds. Shapes the view is outside of win (nearest first);
/// if the view is inside every hit shape, the smallest one wins.
/// </summary>
public class TriggerVisualizerController : MonoBehaviour
{
#if LEGACY
    public TriggerVisualizerController(System.IntPtr ptr) : base(ptr) { }
#endif
    public static TriggerVisualizerController Instance { get; private set; }

    public bool Visible { get; private set; }

    private class Shape
    {
        public GameObject Go;
        public Collider Col;
        public bool Sphere;        // else tested as a box
        public Bounds Local;       // box bounds in the shape's local space
        public MeshRenderer Renderer;
    }

    private readonly List<GameObject> _shapes = new();
    private readonly List<Shape> _hits = new();
    private Material _material, _hoverMaterial;

    /// <summary>Hover info on/off (console trigger_hover).</summary>
    public static bool HoverEnabled = true;

    private Shape _hovered;
    private int _hoverOthers;
    private bool _hoverInside;
    private float _nextHover;
    private string _hoverText;

    /// <summary>The hovered trigger, for the HUD; null when none.</summary>
    public string HoverText => Visible && HoverEnabled ? _hoverText : null;

    /// <summary>The hovered trigger's collider (console trigger_info).</summary>
    public Collider HoveredCollider => _hovered?.Col;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
#if LEGACY
        SceneManager.sceneLoaded += (UnityEngine.Events.UnityAction<Scene, LoadSceneMode>)OnSceneLoaded;
#else
        SceneManager.sceneLoaded += OnSceneLoaded;
#endif
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        _shapes.Clear();           // destroyed with the old scene
        _hits.Clear();
        SetHovered(null);
        if (Visible) Build();
    }

    public void Toggle() => SetVisible(!Visible);

    public void SetVisible(bool visible)
    {
        Visible = visible;
        Clear();
        if (visible) Build();
    }

    private void Clear()
    {
        SetHovered(null);
        foreach (var go in _shapes)
            if (go != null) Destroy(go);
        _shapes.Clear();
        _hits.Clear();
    }

    private void Build()
    {
        if (_material == null)
            _material = Utility.GetTransparentMaterial(new Color(0f, 1f, 1f, 0.25f));

        int count = 0;
        foreach (var col in Resources.FindObjectsOfTypeAll<Collider>())
        {
            if (col == null || !col.isTrigger || !col.gameObject.scene.IsValid()) continue;
            if (col.GetComponent<MOSTTriggerBase>() == null && col.GetComponent<CheckPoint>() == null) continue;

            var shape = MakeShape(col);
            if (shape == null) continue;
            shape.name = "SuperliminalTools_TriggerShape";
            shape.layer = GizmoVisibilityController.VisualLayer;
            var renderer = shape.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = _material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            _shapes.Add(shape);
            var mf = shape.GetComponent<MeshFilter>();
            _hits.Add(new Shape
            {
                Go = shape,
                Col = col,
                Sphere = As<SphereCollider>(col) != null,
                // Primitive cube / sphere are unit size; the capsule is 1 x 2 x 1; a
                // mesh uses its own bounds.
                Local = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one),
                Renderer = renderer,
            });
            count++;
        }
        Debug.Log($"[Triggers] showing {count} trigger colliders");
    }

    private static GameObject Primitive(PrimitiveType type, Transform parent)
    {
        var go = GameObject.CreatePrimitive(type);
        var c = go.GetComponent<Collider>();
        c.enabled = false;
        Destroy(c);
        go.transform.SetParent(parent, false);
        return go;
    }

    #region Hover

    private void LateUpdate()
    {
        if (!Visible || !HoverEnabled || _hits.Count == 0)
        {
            if (_hovered != null) SetHovered(null);
            return;
        }
        if (Time.realtimeSinceStartup < _nextHover) return;
        _nextHover = Time.realtimeSinceStartup + 0.1f;
        UpdateHover();
    }

    private void UpdateHover()
    {
        if (!TASMod.TraceController.ViewPose(out var origin, out var rot)) { SetHovered(null); return; }
        var dir = rot * Vector3.forward;

        Shape bestOut = null, bestIn = null;
        float bestOutT = float.MaxValue, bestInVol = float.MaxValue;
        int hits = 0;
        foreach (var s in _hits)
        {
            if (s.Go == null || !s.Go.activeInHierarchy) continue;
            var w2l = s.Go.transform.worldToLocalMatrix;
            var lo = w2l.MultiplyPoint3x4(origin);
            var ld = w2l.MultiplyVector(dir);
            if (!(s.Sphere ? RaySphere(lo, ld, out var tIn, out var tOut) : RayBox(lo, ld, s.Local, out tIn, out tOut))) continue;
            if (tOut < 0f) continue;   // behind the viewer
            hits++;
            if (tIn >= 0f)
            {
                if (tIn < bestOutT) { bestOutT = tIn; bestOut = s; }
            }
            else
            {
                var sz = Vector3.Scale(s.Local.size, s.Go.transform.lossyScale);
                float vol = Mathf.Abs(sz.x * sz.y * sz.z);
                if (vol < bestInVol) { bestInVol = vol; bestIn = s; }
            }
        }

        var best = bestOut ?? bestIn;
        _hoverInside = best != null && best == bestIn;
        _hoverOthers = Mathf.Max(0, hits - 1);
        SetHovered(best);
        _hoverText = best != null && best.Col != null ? Summary(best.Col) : null;
    }

#if LEGACY
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
#endif
    private void SetHovered(Shape s)
    {
        if (_hovered == s) return;
        if (_hovered?.Renderer != null) _hovered.Renderer.sharedMaterial = _material;
        _hovered = s;
        if (s == null) { _hoverText = null; return; }
        if (_hoverMaterial == null)
            _hoverMaterial = Utility.GetTransparentMaterial(new Color(1f, 0.9f, 0f, 0.35f));
        if (s.Renderer != null) s.Renderer.sharedMaterial = _hoverMaterial;
    }

#if LEGACY
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
#endif
    private static bool RayBox(Vector3 o, Vector3 d, Bounds b, out float tIn, out float tOut)
    {
        tIn = float.MinValue; tOut = float.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            float min = b.min[i], max = b.max[i];
            if (Mathf.Abs(d[i]) < 1e-9f)
            {
                if (o[i] < min || o[i] > max) return false;
                continue;
            }
            float t1 = (min - o[i]) / d[i], t2 = (max - o[i]) / d[i];
            if (t1 > t2) (t1, t2) = (t2, t1);
            tIn = Mathf.Max(tIn, t1);
            tOut = Mathf.Min(tOut, t2);
            if (tIn > tOut) return false;
        }
        return true;
    }

    // Unit-diameter sphere at the origin (the primitive, in its local space).
#if LEGACY
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
#endif
    private static bool RaySphere(Vector3 o, Vector3 d, out float tIn, out float tOut)
    {
        tIn = tOut = 0f;
        float a = Vector3.Dot(d, d), b = 2f * Vector3.Dot(o, d), c = Vector3.Dot(o, o) - 0.25f;
        float disc = b * b - 4f * a * c;
        if (a < 1e-12f || disc < 0f) return false;
        float sq = Mathf.Sqrt(disc);
        tIn = (-b - sq) / (2f * a);
        tOut = (-b + sq) / (2f * a);
        return true;
    }

    /// <summary>A few HUD lines: what the trigger is, its state, what it fires.</summary>
#if LEGACY
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
#endif
    private string Summary(Collider col)
    {
        var go = col.gameObject;
        var sb = new System.Text.StringBuilder();
        sb.Append("Trigger ").Append(ObjectDumper.Path(go.transform));
        if (_hoverInside) sb.Append("  (you're inside)");
        sb.Append('\n');

        foreach (var t in go.GetComponents<MOSTTriggerBase>())
        {
            if (t == null) continue;
            sb.Append("  ").Append(ObjectDumper.TypeName(t))
              .Append(t.hasTriggered ? "  fired" : "  not fired")
              .Append(t.repeatableTrigger ? ", repeatable" : ", once")
              .Append(t.enabled ? "" : ", disabled").Append('\n');
        }
        var cp = go.GetComponent<CheckPoint>();
        if (cp != null) sb.Append("  ").Append(TASMod.CheckpointVisualizerController.Describe(cp)).Append('\n');

        var events = go.GetComponents<MOSTEventBase>();
        int n = 0;
        foreach (var e in events)
        {
            if (e == null) continue;
            sb.Append(n == 0 ? "  fires " : ", ").Append(ObjectDumper.TypeName(e));
            if (!string.IsNullOrEmpty(e.description)) sb.Append(" '").Append(e.description).Append('\'');
            if (e.BeginAfter > 0f) sb.Append($" after {e.BeginAfter:0.##}s");
            if (e.hasTriggered) sb.Append(" (done)");
            n++;
        }
        if (n > 0) sb.Append('\n');

        sb.Append("  ").Append(ObjectDumper.ShapeText(col));
        if (_hoverOthers > 0) sb.Append($"  (+{_hoverOthers} more along the view)");
        sb.Append("\n  console: trigger_info for every field");
        return sb.ToString();
    }

    #endregion

    // Il2Cpp wrappers are typed by the declared type, so `is` never matches there.
    internal static T As<T>(Collider c) where T : Collider
    {
#if LEGACY
        return c.TryCast<T>();
#else
        return c as T;
#endif
    }

    private static GameObject MakeShape(Collider col)
    {
        var t = col.transform;
        var box = As<BoxCollider>(col);
        var sphere = As<SphereCollider>(col);
        var cap = As<CapsuleCollider>(col);
        var mc = As<MeshCollider>(col);
        if (box != null)
        {
            var go = Primitive(PrimitiveType.Cube, t);
            go.transform.localPosition = box.center;
            go.transform.localScale = box.size;
            return go;
        }
        if (sphere != null)
        {
            var go = Primitive(PrimitiveType.Sphere, t);
            go.transform.localPosition = sphere.center;
            go.transform.localScale = Vector3.one * sphere.radius * 2f;
            return go;
        }
        if (cap != null)
        {
            // Unity's capsule primitive is 2 tall and 1 wide along Y.
            var go = Primitive(PrimitiveType.Capsule, t);
            go.transform.localPosition = cap.center;
            go.transform.localRotation = cap.direction == 0 ? Quaternion.Euler(0, 0, 90)
                : cap.direction == 2 ? Quaternion.Euler(90, 0, 0) : Quaternion.identity;
            go.transform.localScale = new Vector3(cap.radius * 2f, cap.height / 2f, cap.radius * 2f);
            return go;
        }
        if (mc != null && mc.sharedMesh != null)
        {
            var go = new GameObject();
            go.transform.SetParent(t, false);
            go.AddComponent<MeshFilter>().sharedMesh = mc.sharedMesh;
            go.AddComponent<MeshRenderer>();
            return go;
        }
        return null;
    }
}
