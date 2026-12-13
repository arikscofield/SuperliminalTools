using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace SuperliminalTools.Components.Visual;

/// <summary>
/// Text descriptions of game objects for the inspection tools (trigger hover and
/// trigger_info). Read-only: it never changes what it looks at.
///
/// On Mono every field of each game script is listed, private ones included, by
/// reflection. On the IL2CPP versions (LEGACY) a component's real type isn't
/// visible to managed reflection, so only the component types and the known
/// trigger/event fields are shown.
/// </summary>
internal static class ObjectDumper
{
    private const int MaxValueLength = 160;
    private const int MaxItems = 8;

    public static string Path(Transform t)
    {
        var parts = new List<string>();
        for (; t != null; t = t.parent) parts.Add(t.name);
        parts.Reverse();
        return string.Join("/", parts.ToArray());
    }

    public static string TypeName(Component c)
    {
        if (c == null) return "null";
#if LEGACY
        return c.GetIl2CppType().Name;
#else
        return c.GetType().Name;
#endif
    }

    private static string V3(Vector3 v) =>
        string.Format(CultureInfo.InvariantCulture, "({0:0.00}, {1:0.00}, {2:0.00})", v.x, v.y, v.z);

    /// <summary>Collider shape and world size/centre.</summary>
    public static string ShapeText(Collider col)
    {
        if (col == null) return "no collider";
        var t = col.transform;
        var s = t.lossyScale;
        var box = TriggerVisualizerController.As<BoxCollider>(col);
        var sphere = TriggerVisualizerController.As<SphereCollider>(col);
        var cap = TriggerVisualizerController.As<CapsuleCollider>(col);
        var mc = TriggerVisualizerController.As<MeshCollider>(col);
        string state = (col.enabled ? "" : "  collider disabled") + (col.gameObject.activeInHierarchy ? "" : "  inactive");
        if (box != null)
        {
            var size = Vector3.Scale(box.size, s);
            return string.Format(CultureInfo.InvariantCulture, "box {0:0.00} x {1:0.00} x {2:0.00} at {3}  yaw {4:0.0}{5}",
                Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z), V3(t.TransformPoint(box.center)), t.eulerAngles.y, state);
        }
        float maxS = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        if (sphere != null)
            return string.Format(CultureInfo.InvariantCulture, "sphere r {0:0.00} at {1}{2}",
                sphere.radius * maxS, V3(t.TransformPoint(sphere.center)), state);
        if (cap != null)
            return string.Format(CultureInfo.InvariantCulture, "capsule r {0:0.00} h {1:0.00} at {2}{3}",
                cap.radius * maxS, cap.height * maxS, V3(t.TransformPoint(cap.center)), state);
        if (mc != null)
        {
            var b = mc.sharedMesh != null ? mc.sharedMesh.bounds : new Bounds();
            var size = Vector3.Scale(b.size, s);
            return string.Format(CultureInfo.InvariantCulture, "mesh '{0}' ~{1:0.00} x {2:0.00} x {3:0.00} at {4}{5}",
                mc.sharedMesh != null ? mc.sharedMesh.name : "?", Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z),
                V3(t.TransformPoint(b.center)), state);
        }
        return TypeName(col) + state;
    }

    /// <summary>Everything about one object: path, state, each component and its fields.</summary>
    public static List<string> Dump(GameObject go)
    {
        var lines = new List<string>
        {
            "== " + Path(go.transform),
            $"   active {go.activeInHierarchy}  layer {go.layer} '{LayerMask.LayerToName(go.layer)}'  tag {go.tag}  pos {V3(go.transform.position)}  scale {V3(go.transform.lossyScale)}",
        };

        foreach (var c in go.GetComponents<Component>())
        {
            if (c == null) continue;
            // Il2Cpp wrappers are typed by the declared type: cast with TryCast there.
            var cc = Cast<Collider>(c);
            var b = Cast<Behaviour>(c);
            string head = "-- " + TypeName(c) + (b != null && !b.enabled ? "  (disabled)" : "");
            if (cc != null)
            {
                lines.Add(head + "  " + ShapeText(cc) + (cc.isTrigger ? "  trigger" : ""));
                continue;
            }
            if (Cast<Transform>(c) != null) continue;   // already in the header
            lines.Add(head);
            AddFields(c, lines);
        }
        return lines;
    }

    private static T Cast<T>(Component c) where T : Component
    {
#if LEGACY
        return c.TryCast<T>();
#else
        return c as T;
#endif
    }

#if LEGACY
    // Managed reflection only sees the declared wrapper type here; show the fields
    // the trigger tools know about.
    private static void AddFields(Component c, List<string> lines)
    {
        var trig = c.TryCast<MOSTTriggerBase>();
        if (trig != null)
            lines.Add($"   hasTriggered = {trig.hasTriggered}, repeatableTrigger = {trig.repeatableTrigger}");
        var ev = c.TryCast<MOSTEventBase>();
        if (ev != null)
            lines.Add($"   description = '{ev.description}', BeginAfter = {ev.BeginAfter}, duration = {ev.duration}, triggerOnceOnly = {ev.triggerOnceOnly}, hasTriggered = {ev.hasTriggered}");
        var cp = c.TryCast<CheckPoint>();
        if (cp != null)
            lines.Add("   " + TASMod.CheckpointVisualizerController.Describe(cp));
    }
#else
    private static void AddFields(Component c, List<string> lines)
    {
        var cp = c as CheckPoint;
        if (cp != null) lines.Add("   " + TASMod.CheckpointVisualizerController.Describe(cp));

        // Only the game's own scripts; Unity's built-in components expose native
        // properties, not fields.
        if (!(c is MonoBehaviour)) return;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        for (var type = c.GetType(); type != null && type != typeof(MonoBehaviour); type = type.BaseType)
        {
            foreach (var f in type.GetFields(flags))
            {
                string name = f.Name;
                // Auto-property backing field: <Name>k__BackingField
                if (name.StartsWith("<"))
                {
                    int end = name.IndexOf('>');
                    if (end <= 1) continue;
                    name = name.Substring(1, end - 1);
                }
                string value;
                try { value = Format(f.GetValue(c), 0); }
                catch (Exception e) { value = "<" + e.GetType().Name + ">"; }
                lines.Add($"   {name} = {value}");
            }
        }
    }
#endif

    /// <summary>Short text for a field value.</summary>
    public static string Format(object v, int depth)
    {
        string s = FormatCore(v, depth);
        return s.Length > MaxValueLength ? s.Substring(0, MaxValueLength) + "..." : s;
    }

    private static string FormatCore(object v, int depth)
    {
        if (v == null) return "null";
        if (v is UnityEngine.Object uo)
        {
            if (uo == null) return "null (destroyed)";
            if (uo is GameObject g) return $"'{g.name}'";
            if (uo is Component comp) return $"{TypeName(comp)} on '{comp.gameObject.name}'";
            return $"{uo.GetType().Name} '{uo.name}'";
        }
        if (v is string str) return "\"" + str + "\"";
        if (v is bool bo) return bo ? "true" : "false";
        if (v is float f) return f.ToString("0.####", CultureInfo.InvariantCulture);
        if (v is double d) return d.ToString("0.####", CultureInfo.InvariantCulture);
        if (v is Vector3 v3) return V3(v3);
        if (v is Vector2 v2) return string.Format(CultureInfo.InvariantCulture, "({0:0.00}, {1:0.00})", v2.x, v2.y);
        if (v is Quaternion q) return "euler " + V3(q.eulerAngles);
        if (v is Color col) return string.Format(CultureInfo.InvariantCulture, "rgba({0:0.##}, {1:0.##}, {2:0.##}, {3:0.##})", col.r, col.g, col.b, col.a);
        if (v is LayerMask lm) return "mask " + lm.value;
        if (v is Enum || v.GetType().IsPrimitive) return Convert.ToString(v, CultureInfo.InvariantCulture);
        if (v is UnityEngine.Events.UnityEventBase ue) return FormatEvent(ue);
        if (v is IEnumerable list)
        {
            if (depth > 1) return v.GetType().Name;
            var items = new List<string>();
            int count = 0;
            foreach (var item in list)
            {
                if (count < MaxItems) items.Add(Format(item, depth + 1));
                count++;
            }
            return $"[{count}] " + string.Join(", ", items.ToArray()) + (count > MaxItems ? ", ..." : "");
        }

        // A game struct/class serialized inline: show its public fields one level deep.
        var t = v.GetType();
        if (depth == 0 && t.Assembly == typeof(MOSTTriggerBase).Assembly)
        {
            var parts = new List<string>();
            foreach (var fi in t.GetFields(BindingFlags.Instance | BindingFlags.Public))
            {
                if (parts.Count >= MaxItems) { parts.Add("..."); break; }
                string val;
                try { val = Format(fi.GetValue(v), depth + 1); }
                catch (Exception) { val = "?"; }
                parts.Add(fi.Name + "=" + val);
            }
            return "{ " + string.Join(", ", parts.ToArray()) + " }";
        }
        return v.ToString();
    }

    /// <summary>Persistent (inspector-wired) calls of a UnityEvent: target.method.</summary>
    private static string FormatEvent(UnityEngine.Events.UnityEventBase ue)
    {
        int n = ue.GetPersistentEventCount();
        if (n == 0) return "no calls";
        var parts = new List<string>();
        for (int i = 0; i < n && i < MaxItems; i++)
        {
            var target = ue.GetPersistentTarget(i);
            string tn = target == null ? "null" : target.name;
            parts.Add($"{tn}.{ue.GetPersistentMethodName(i)}");
        }
        return $"{n} call{(n == 1 ? "" : "s")}: " + string.Join(", ", parts.ToArray()) + (n > MaxItems ? ", ..." : "");
    }
}
