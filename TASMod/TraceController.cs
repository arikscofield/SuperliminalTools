using System.Collections.Generic;
using SuperliminalTools.TASMod.Demo;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SuperliminalTools.TASMod;

/// <summary>
/// Draws the player's path during playback/recording as a line coloured by
/// horizontal speed relative to normal walking speed (Baseline x player scale --
/// the game scales run/walk speed with the player's size in PlayerResizer.Poke):
/// red = slower (time loss), white = normal, green = faster (e.g. edge boosts).
///
/// Width 0 draws 1-pixel lines; a width draws each segment as two crossed quads of
/// that world-space width (visible from any angle, no per-frame rebuild).
///
/// Purely visual: no colliders (so no raycast or physics effect). The trace of the
/// last run is kept after it stops and cleared when the next run starts.
/// </summary>
public class TraceController : MonoBehaviour
{
#if LEGACY
    public TraceController(System.IntPtr ptr) : base(ptr) { }
#endif
    public static TraceController Instance { get; private set; }

    public bool Visible { get; private set; } = true;

    /// <summary>Normal max horizontal speed at scale 1 (units/s).</summary>
    public static float Baseline = 4f;
    /// <summary>Speed ratio (of normal) at which the trace is fully red / fully green.</summary>
    public static float RedAt = 0.5f, GreenAt = 1.25f;
    /// <summary>World-space line width; 0 = thin 1-pixel lines.</summary>
    public static float Width = 0f;
    /// <summary>Size of the dot marking each recorded frame (world units); 0 = no dots.</summary>
    public static float DotSize = 0.05f;
    /// <summary>How close (degrees) the view centre must be to a frame dot to hover it.</summary>
    public static float HoverAngle = 3f;
    /// <summary>Multiplier for the floating hover text size.</summary>
    public static float LabelSize = 1f;

    public enum HoverMode { Off, Hud, Trace, Both }
    public static HoverMode Hover = HoverMode.Both;

    private const int ChunkSegments = 1500;   // 8 verts each as quads: < 65k
    private const float FrameDt = 0.02f;

    private struct Seg
    {
        public Vector3 A, B;
        public float Speed, Ratio;
        public int Frame;
        public string Where;
    }

    private class Chunk
    {
        public GameObject Go;
        public Mesh Mesh;
        public readonly List<Seg> Segs = new();
        public bool Dirty;
    }

    private readonly List<Chunk> _chunks = new();
    private Material _material;
    private Vector3? _last;
    private PlaybackState _lastState = PlaybackState.Stopped;
    private int _lastFrame = -1;
    private float _nextRebuild, _nextHover;

    private Seg? _hover;
    private TextMesh _label;

    /// <summary>Hovered trace point for the HUD, or null (also null in Trace-only mode).</summary>
    public string HoverText =>
        _hover.HasValue && (Hover == HoverMode.Hud || Hover == HoverMode.Both) ? Describe(_hover.Value, " ") : null;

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

    // A level reset reloads the scene: keep the points, break the line (teleport).
    private void OnSceneLoaded(Scene s, LoadSceneMode m) => _last = null;

    public void Toggle()
    {
        Visible = !Visible;
        foreach (var c in _chunks) if (c.Go != null) c.Go.SetActive(Visible);
    }

    public void Clear()
    {
        foreach (var c in _chunks) if (c.Go != null) Destroy(c.Go);
        _chunks.Clear();
        _hover = null;
        _last = null;
    }

    /// <summary>Re-colour / re-shape the whole trace (after a width or threshold change).</summary>
    public void RebuildAll()
    {
        foreach (var c in _chunks) c.Dirty = true;
        _nextRebuild = 0f;
    }

    private void LateUpdate()
    {
        var rec = DemoRecorder.Instance;
        if (rec == null) return;
        var state = rec.State;
        bool running = state != PlaybackState.Stopped;
        if (running && _lastState == PlaybackState.Stopped) Clear();
        _lastState = state;

        // One sample per demo frame (not per rendered frame: pausing repeats frames).
        if (running && rec.CurrentFrame != _lastFrame)
        {
            _lastFrame = rec.CurrentFrame;
            TakeSample(rec);
        }
        if (!running) _lastFrame = -1;

        // Rebuild meshes at most ~10x per real second (cheap at high playback speed).
        if (Visible && Time.realtimeSinceStartup >= _nextRebuild)
        {
            _nextRebuild = Time.realtimeSinceStartup + 0.1f;
            foreach (var c in _chunks) if (c.Dirty) Rebuild(c);
        }

        if (Time.realtimeSinceStartup >= _nextHover)
        {
            _nextHover = Time.realtimeSinceStartup + 0.1f;
            UpdateHover();
        }
        UpdateLabel();
    }

    private void TakeSample(DemoRecorder rec)
    {
        var player = GameManager.GM != null ? GameManager.GM.player : null;
        if (player == null) { _last = null; return; }
        var pos = player.transform.position;
        float scale = Mathf.Max(0.0001f, player.transform.localScale.x);

        if (_last.HasValue)
        {
            var d = pos - _last.Value;
            // Teleports (checkpoint resets, warps) break the line instead of drawing a jump.
            if (d.magnitude < 3f * Mathf.Max(1f, scale))
            {
                float horiz = new Vector2(d.x, d.z).magnitude / FrameDt;
                AddSegment(new Seg
                {
                    A = _last.Value, B = pos, Speed = horiz, Ratio = horiz / (Baseline * scale),
                    Frame = rec.CurrentFrame, Where = rec.IsLivePlayback ? rec.LiveWhere : null,
                });
            }
        }
        _last = pos;
    }

    /// <summary>ratio 1 = normal max speed.</summary>
    public static Color SpeedColor(float ratio)
    {
        if (ratio < 1f)
            return Color.Lerp(Color.red, Color.white, Mathf.InverseLerp(Mathf.Min(RedAt, 0.999f), 1f, ratio));
        return Color.Lerp(Color.white, Color.green, Mathf.InverseLerp(1f, Mathf.Max(GreenAt, 1.001f), ratio));
    }

    private void AddSegment(Seg seg)
    {
        var c = _chunks.Count > 0 ? _chunks[_chunks.Count - 1] : null;
        if (c == null || c.Segs.Count >= ChunkSegments) c = NewChunk();
        c.Segs.Add(seg);
        c.Dirty = true;
    }

    private Material GetMaterial()
    {
        if (_material == null)
        {
            var shader = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
            _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }
        return _material;
    }

    private Chunk NewChunk()
    {
        var go = new GameObject("SuperliminalTools_Trace");
        go.hideFlags = HideFlags.HideAndDontSave;
        DontDestroyOnLoad(go);
        var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        mesh.MarkDynamic();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = GetMaterial();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        go.SetActive(Visible);
        var c = new Chunk { Go = go, Mesh = mesh };
        _chunks.Add(c);
        return c;
    }

    private static void Rebuild(Chunk c)
    {
        c.Dirty = false;
        if (c.Mesh == null) return;
        int n = c.Segs.Count;
        bool quads = Width > 0f;
        bool dots = DotSize > 0f;
        // Lines and solid shapes can't share one submesh topology, so with dots on
        // a width-0 trace the line is drawn as hairline-width quads instead.
        if (dots && !quads) quads = true;
        float h = (Width > 0f ? Width : 0.005f) * 0.5f;
        int vps = (quads ? 8 : 2) + (dots ? 6 : 0), ips = (quads ? 12 : 2) + (dots ? 24 : 0);
        var verts = new Vector3[n * vps];
        var cols = new Color[verts.Length];
        var idx = new int[n * ips];
        float r = DotSize * 0.5f;
        for (int i = 0; i < n; i++)
        {
            var s = c.Segs[i];
            var col = SpeedColor(s.Ratio);
            if (!quads)
            {
                verts[i * 2] = s.A; verts[i * 2 + 1] = s.B;
                cols[i * 2] = col; cols[i * 2 + 1] = col;
                idx[i * 2] = i * 2; idx[i * 2 + 1] = i * 2 + 1;
                continue;
            }
            if (dots)
            {
                // Octahedron at the frame's position, darker so it stands out on the line.
                int dv = i * vps + 8, dt = i * ips + 12;
                var dc = new Color(col.r * 0.55f, col.g * 0.55f, col.b * 0.55f, 1f);
                verts[dv] = s.B + Vector3.up * r; verts[dv + 1] = s.B - Vector3.up * r;
                verts[dv + 2] = s.B + Vector3.right * r; verts[dv + 3] = s.B - Vector3.right * r;
                verts[dv + 4] = s.B + Vector3.forward * r; verts[dv + 5] = s.B - Vector3.forward * r;
                for (int k = 0; k < 6; k++) cols[dv + k] = dc;
                int[] faces = { 0,2,4, 0,4,3, 0,3,5, 0,5,2, 1,4,2, 1,3,4, 1,5,3, 1,2,5 };
                for (int k = 0; k < 24; k++) idx[dt + k] = dv + faces[k];
            }
            var dir = s.B - s.A;
            var p1 = Vector3.Cross(dir, Vector3.up);
            if (p1.sqrMagnitude < 1e-10f) p1 = Vector3.right;
            p1 = p1.normalized * h;
            var p2 = Vector3.Cross(dir, p1);
            p2 = p2.sqrMagnitude < 1e-10f ? Vector3.forward * h : p2.normalized * h;
            int v = i * vps, t = i * ips;
            verts[v] = s.A - p1; verts[v + 1] = s.A + p1; verts[v + 2] = s.B + p1; verts[v + 3] = s.B - p1;
            verts[v + 4] = s.A - p2; verts[v + 5] = s.A + p2; verts[v + 6] = s.B + p2; verts[v + 7] = s.B - p2;
            for (int k = 0; k < 8; k++) cols[v + k] = col;
            for (int q = 0; q < 2; q++)
            {
                int b = v + q * 4;
                idx[t++] = b; idx[t++] = b + 1; idx[t++] = b + 2;
                idx[t++] = b; idx[t++] = b + 2; idx[t++] = b + 3;
            }
        }
        c.Mesh.Clear();
        c.Mesh.indexFormat = verts.Length > 65000
            ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        c.Mesh.vertices = verts;
        c.Mesh.colors = cols;
        c.Mesh.SetIndices(idx, quads ? MeshTopology.Triangles : MeshTopology.Lines, 0);
        c.Mesh.RecalculateBounds();
    }

    /// <summary>Where the viewer is looking from: the free camera if on, else the player camera.</summary>
    internal static bool ViewPose(out Vector3 origin, out Quaternion rot)
    {
        if (FreeCamController.Active)
        {
            origin = FreeCamController.Position;
            rot = FreeCamController.Rotation;
            return true;
        }
        var cam = GameManager.GM != null ? GameManager.GM.playerCamera : null;
        origin = cam != null ? cam.transform.position : Vector3.zero;
        rot = cam != null ? cam.transform.rotation : Quaternion.identity;
        return cam != null;
    }

    /// <summary>Frame dot closest to the view centre, within HoverAngle degrees.</summary>
    private void UpdateHover()
    {
        _hover = null;
        if (!Visible || Hover == HoverMode.Off || _chunks.Count == 0) return;
        if (!ViewPose(out var origin, out var rot)) return;
        var fwd = rot * Vector3.forward;

        float bestCos = Mathf.Cos(Mathf.Clamp(HoverAngle, 0.1f, 45f) * Mathf.Deg2Rad);
        foreach (var c in _chunks)
            foreach (var s in c.Segs)
            {
                var d = s.B - origin;
                float len = d.magnitude;
                if (len < 0.01f) continue;
                float cos = Vector3.Dot(d / len, fwd);
                if (cos > bestCos) { bestCos = cos; _hover = s; }
            }
    }

    private static string Describe(Seg s, string sep) =>
        $"Trace{sep}frame {s.Frame}{sep}speed {s.Speed:0.000} ({s.Ratio * 100f:0}%)" +
        (s.Where != null ? sep + s.Where : "");

    /// <summary>Text floating at the hovered point, facing the viewer at a constant on-screen size.</summary>
    private void UpdateLabel()
    {
        bool show = _hover.HasValue && (Hover == HoverMode.Trace || Hover == HoverMode.Both)
                    && ViewPose(out _, out _);
        if (!show)
        {
            if (_label != null) _label.gameObject.SetActive(false);
            return;
        }
        if (_label == null)
        {
            var go = new GameObject("SuperliminalTools_TraceLabel");
            go.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(go);
            _label = go.AddComponent<TextMesh>();
            var font = Components.UI.FontAssetLoader.GetFontOrDefault();
            _label.font = font;
            go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            _label.fontSize = 48;
            _label.anchor = TextAnchor.LowerLeft;
            _label.color = Color.white;
        }
        ViewPose(out var origin, out var rot);
        var s = _hover.Value;
        _label.gameObject.SetActive(true);
        _label.text = Describe(s, "\n");
        _label.color = SpeedColor(s.Ratio);
        float dist = Vector3.Distance(origin, s.B);
        var t = _label.transform;
        t.rotation = rot;
        t.localScale = Vector3.one * (dist * 0.004f * LabelSize);
        // Just right of and above the point, so it doesn't cover the line.
        t.position = s.B + rot * new Vector3(0.02f, 0.02f, 0f) * dist;
    }
}
