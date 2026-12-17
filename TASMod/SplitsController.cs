using System.Collections.Generic;
using System.Text;
using SuperliminalTools.Components.UI;
using SuperliminalTools.TASMod.Demo;
using UnityEngine;
using UnityEngine.UI;

namespace SuperliminalTools.TASMod;

/// <summary>
/// In-game section splits panel (top right), so section times can be read without
/// the BepInEx console. Fed by Lua sections.lua through GameState.splits_*: one row
/// per section with its frames, time and delta vs the last and best saved runs, the
/// section in progress with a running count, and a total.
///
/// The rows of the last run stay after it stops; a new Sections.new() (every run
/// of a script that uses sections) clears them. Purely a display: nothing here
/// touches the game.
/// </summary>
public class SplitsController : MonoBehaviour
{
#if LEGACY
    public SplitsController(System.IntPtr ptr) : base(ptr) { }
#endif
    public static SplitsController Instance { get; private set; }

    public bool Visible { get; private set; } = true;

    private const float FrameDt = 0.02f;
    private const int None = -1;

    private enum RowState { Skipped, Running, Done }

    private class Row
    {
        public int Index;
        public string Name;
        public RowState State;
        public int Start;          // sink frame the section started on (Running)
        public int Took = None;    // Done
        public int Last = None, Best = None;   // saved times from before this run
    }

    private readonly List<Row> _rows = new();
    private string _title = "";
    private RectTransform _panel;
    private Text[] _cols;
    private const int FontSize = 24;
    private bool _dirty;
    private float _nextUpdate;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            Debug.LogError("Duplicate SplitsController");
            return;
        }
        Instance = this;
    }

    private void Start()
    {
        // CreateHUD makes the canvas (DontDestroyOnLoad, scaled to 1920x1080); its
        // text becomes the first column and the rest are siblings of it.
        var first = Components.Utility.CreateHUD(
            parent: gameObject.transform,
            font: FontAssetLoader.GetFontOrDefault(),
            fontSize: FontSize,
            anchoredPosition: Vector2.zero,
            size: new Vector2(100f, 1000f));
        var canvas = first.transform.parent;

        var panel = new GameObject("SplitsPanel");
        DontDestroyOnLoad(panel);
        panel.hideFlags = HideFlags.HideAndDontSave;
        panel.AddComponent<CanvasGroup>().blocksRaycasts = false;
        _panel = panel.AddComponent<RectTransform>();
        _panel.SetParent(canvas, false);
        // Top-right corner; the width is set when the columns are laid out.
        _panel.anchorMin = _panel.anchorMax = new Vector2(1f, 1f);
        _panel.pivot = new Vector2(1f, 1f);
        _panel.anchoredPosition = new Vector2(-25f, -25f);

        _cols = new Text[Columns.Length];
        for (int i = 0; i < Columns.Length; i++)
        {
            Text t;
            if (i == 0)
            {
                t = first;
                t.transform.SetParent(_panel, false);
            }
            else
            {
                var go = new GameObject("SplitsCol" + i);
                DontDestroyOnLoad(go);
                go.hideFlags = HideFlags.HideAndDontSave;
                t = go.AddComponent<Text>();
                t.transform.SetParent(_panel, false);
                t.font = first.font;
                t.fontSize = FontSize;
                t.color = first.color;
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.verticalOverflow = VerticalWrapMode.Overflow;
            }
            t.supportRichText = true;
            t.raycastTarget = false;
            t.alignment = Columns[i].right ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
            var rect = t.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = new Vector2(100f, 1000f);
            _cols[i] = t;
        }
        _panel.gameObject.SetActive(false);
    }

    public void Toggle()
    {
        Visible = !Visible;
        _dirty = true;
    }

    // ---- fed from Lua (GameState.splits_*) ------------------------------

    public void Begin(string title)
    {
        _rows.Clear();
        _title = title ?? "";
        _dirty = true;
    }

    public void Skipped(int index, string name, int best)
    {
        var r = Upsert(index, name);
        r.State = RowState.Skipped;
        r.Best = best;
        _dirty = true;
    }

    public void Started(int index, string name, int startFrame)
    {
        var r = Upsert(index, name);
        r.State = RowState.Running;
        r.Start = startFrame;
        _dirty = true;
    }

    public void Done(int index, string name, int took, int last, int best)
    {
        var r = Upsert(index, name);
        r.State = RowState.Done;
        r.Took = took;
        r.Last = last;
        r.Best = best;
        _dirty = true;
    }

    private Row Upsert(int index, string name)
    {
        foreach (var r in _rows)
            if (r.Index == index) { r.Name = name; return r; }
        var row = new Row { Index = index, Name = name ?? "" };
        _rows.Add(row);
        return row;
    }

    // ---- drawing --------------------------------------------------------
    //
    // Every column is its own Text, left or right aligned and placed from measured
    // widths, so the panel lines up whatever the font (padding with spaces only
    // works when every glyph, fallback glyphs included, is the same width). Each
    // column gets the same number of lines, so rows line up vertically.

    private static readonly (string header, bool right)[] Columns =
    {
        ("", true),          // section index
        ("", false),         // name (first line: title)
        ("frames", true),
        ("time", true),
        ("vs last", true),
        ("vs best", true),
        ("", false),         // note: running / skipped / stopped
    };
    private const float Gap = 22f;

    private void LateUpdate()
    {
        if (_panel == null) return;

        bool show = Visible && _rows.Count > 0;
        if (_panel.gameObject.activeSelf != show) _panel.gameObject.SetActive(show);
        if (!show) return;

        // A running section ticks, so rebuild it at ~10 Hz real time; otherwise only
        // when something changed.
        bool running = Running() != null && DemoRecorder.Instance != null
                       && DemoRecorder.Instance.State != PlaybackState.Stopped;
        if (!_dirty && !(running && Time.realtimeSinceStartup >= _nextUpdate)) return;
        _nextUpdate = Time.realtimeSinceStartup + 0.1f;
        _dirty = false;

        Layout(Build());
    }

    private Row Running()
    {
        foreach (var r in _rows) if (r.State == RowState.Running) return r;
        return null;
    }

    private const string Grey = "#9a9a9a", Green = "#5ee07a", Red = "#ff6b6b", Gold = "#ffd24a";

    private static string Col(string hex, string s) => s.Length == 0 ? s : $"<color={hex}>{s}</color>";

    private static string Secs(int frames) =>
        frames < 0 ? "" : $"{(frames * FrameDt):0.00}s";

    /// <summary>Signed frame delta, coloured green (faster) / red (slower).</summary>
    private static string Delta(int took, int reference)
    {
        if (reference < 0) return Col(Grey, "new");
        int d = took - reference;
        if (d == 0) return Col(Grey, "±0");
        return Col(d < 0 ? Green : Red, d.ToString("+0;-0"));
    }

    private const int MaxName = 32;

    /// <summary>One string[] of cells per line, matching <see cref="Columns"/>.</summary>
    private List<string[]> Build()
    {
        var lines = new List<string[]>();
        string Hdr(int i) => Col(Grey, Columns[i].header);
        lines.Add(new[] { "", _title.Length > 0 ? _title : "Sections", "", "", "", "", "" });
        lines.Add(new[] { Hdr(0), Hdr(1), Hdr(2), Hdr(3), Hdr(4), Hdr(5), Hdr(6) });

        int total = 0, totalLast = 0, totalBest = 0, sumOfBest = 0;
        bool haveLast = false, haveBest = false, sobComplete = true;
        var rec = DemoRecorder.Instance;
        bool stopped = rec == null || rec.State == PlaybackState.Stopped;

        foreach (var r in _rows)
        {
            string name = r.Name.Length > MaxName ? r.Name.Substring(0, MaxName - 1) + "…" : r.Name;
            string idx = r.Index.ToString();
            switch (r.State)
            {
                case RowState.Skipped:
                    lines.Add(new[]
                    {
                        Col(Grey, idx), Col(Grey, name),
                        r.Best >= 0 ? Col(Grey, r.Best.ToString()) : "", Col(Grey, Secs(r.Best)),
                        "", "", Col(Grey, r.Best >= 0 ? "skipped (best)" : "skipped"),
                    });
                    if (r.Best >= 0) sumOfBest += r.Best; else sobComplete = false;
                    break;

                case RowState.Running:
                {
                    // The run clock and the sink's frame count line up to within a
                    // frame; the exact time arrives when the section finishes.
                    int now = rec != null ? Mathf.Max(0, rec.CurrentFrame - r.Start) : 0;
                    lines.Add(new[]
                    {
                        idx, name, Col(Grey, now.ToString()), Col(Grey, Secs(now)),
                        "", "", Col(Grey, stopped ? "stopped" : "running"),
                    });
                    sobComplete = false;
                    break;
                }

                case RowState.Done:
                {
                    bool gold = r.Best >= 0 && r.Took < r.Best;
                    lines.Add(new[]
                    {
                        idx, name, gold ? Col(Gold, r.Took.ToString()) : r.Took.ToString(), Secs(r.Took),
                        Delta(r.Took, r.Last), Delta(r.Took, r.Best), gold ? Col(Gold, "new best") : "",
                    });
                    total += r.Took;
                    if (r.Last >= 0) { totalLast += r.Last; haveLast = true; } else totalLast += r.Took;
                    if (r.Best >= 0) { totalBest += r.Best; haveBest = true; } else totalBest += r.Took;
                    sumOfBest += r.Best >= 0 ? Mathf.Min(r.Took, r.Best) : r.Took;
                    break;
                }
            }
        }

        // Totals compare only the sections that ran, against their own saved times,
        // so a run started part-way through still gets a meaningful delta.
        lines.Add(new[]
        {
            "", "Total", total.ToString(), Secs(total),
            haveLast ? Delta(total, totalLast) : "", haveBest ? Delta(total, totalBest) : "", "",
        });
        if (sobComplete && haveBest)
            lines.Add(new[] { "", Col(Grey, "Sum of best"), Col(Grey, sumOfBest.ToString()), Col(Grey, Secs(sumOfBest)), "", "", "" });

        return lines;
    }

    private readonly StringBuilder _sb = new();

    private void Layout(List<string[]> lines)
    {
        float x = 0f;
        for (int c = 0; c < _cols.Length; c++)
        {
            var t = _cols[c];
            _sb.Length = 0;
            float width = 0f;
            for (int l = 0; l < lines.Count; l++)
            {
                if (l > 0) _sb.Append('\n');
                _sb.Append(lines[l][c]);
                // The title (line 0 of the name column) may run past the column.
                if (l == 0 && c == 1) continue;
                width = Mathf.Max(width, Measure(t, lines[l][c]));
            }
            t.text = _sb.ToString();

            var rect = t.rectTransform;
            rect.sizeDelta = new Vector2(width, rect.sizeDelta.y);
            rect.anchoredPosition = new Vector2(x, 0f);
            if (width > 0f) x += width + Gap;
        }
        _panel.sizeDelta = new Vector2(Mathf.Max(0f, x - Gap), 0f);
    }

    private static float Measure(Text t, string s)
    {
        if (string.IsNullOrEmpty(s)) return 0f;
        var settings = t.GetGenerationSettings(Vector2.zero);
        float ppu = t.pixelsPerUnit > 0f ? t.pixelsPerUnit : 1f;
        return t.cachedTextGeneratorForLayout.GetPreferredWidth(s, settings) / ppu;
    }
}
