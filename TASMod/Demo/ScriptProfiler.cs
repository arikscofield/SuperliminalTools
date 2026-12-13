using System.Collections.Generic;
using System.Text;
#if !LEGACY
using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Debug = UnityEngine.Debug;
#endif

namespace SuperliminalTools.TASMod.Demo;

/// <summary>
/// --bench-scripts: times every game MonoBehaviour's per-frame and physics
/// callbacks (Update, LateUpdate, FixedUpdate, OnTrigger*, OnCollision*) during
/// --bench runs, so the bench report can split "the game" into individual scripts
/// and whatever is left (physics, rendering, Unity itself).
///
/// Separate from --bench because the instrumentation itself costs time (a
/// timestamp pair plus a lookup per call, on hundreds of methods); compare
/// ms/frame only between runs that both had it on, or both off.
///
/// Modern (Mono) builds only. On IL2CPP the game methods are native and patching
/// hundreds of them through Il2CppInterop is a different, riskier job.
/// </summary>
internal static class ScriptProfiler
{
    private sealed class Slot
    {
        public string Name;
        public long Ticks;
        public long Calls;
    }

    internal static bool Enabled { get; private set; }

#if !LEGACY
    private static readonly string[] Hooks =
    {
        "Update", "LateUpdate", "FixedUpdate",
        "OnTriggerEnter", "OnTriggerStay", "OnTriggerExit",
        "OnCollisionEnter", "OnCollisionStay", "OnCollisionExit",
    };

    private static readonly Dictionary<MethodBase, Slot> _slots = new();

    internal static void InstallFromCommandLine()
    {
        if (Enabled) return;
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "--bench-scripts") < 0) return;

        var harmony = new Harmony(MyPluginInfo.PLUGIN_GUID + ".scriptprofiler");
        var prefix = new HarmonyMethod(typeof(ScriptProfiler), nameof(Prefix));
        var postfix = new HarmonyMethod(typeof(ScriptProfiler), nameof(Postfix));
        int patched = 0, failed = 0;

        // Assembly-CSharp and Assembly-CSharp-firstpass.
        var assemblies = new[] { typeof(ResizeScript).Assembly, typeof(GameManager).Assembly }.Distinct();
        foreach (var asm in assemblies)
        {
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }

            foreach (var t in types)
            {
                if (t.IsGenericTypeDefinition || !typeof(MonoBehaviour).IsAssignableFrom(t)) continue;

                foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Public |
                                               BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (Array.IndexOf(Hooks, m.Name) < 0 || m.IsAbstract || m.ContainsGenericParameters ||
                        m.ReturnType != typeof(void) || m.GetMethodBody() == null)
                        continue;
                    try
                    {
                        harmony.Patch(m, prefix, postfix);
                        _slots[m] = new Slot { Name = $"{t.Name}.{m.Name}" };
                        patched++;
                    }
                    catch (Exception)
                    {
                        failed++;
                    }
                }
            }
        }

        Enabled = true;
        Debug.Log($"[bench] --bench-scripts: timing {patched} game script methods" +
                  (failed > 0 ? $" ({failed} could not be patched)" : "") + ".");
    }

    private static void Prefix(out long __state)
    {
        __state = Bench.Active ? Stopwatch.GetTimestamp() : 0L;
    }

    private static void Postfix(long __state, MethodBase __originalMethod)
    {
        if (__state == 0L || !Bench.Active) return;
        if (!_slots.TryGetValue(__originalMethod, out var slot)) return;
        slot.Ticks += Stopwatch.GetTimestamp() - __state;
        slot.Calls++;
    }

    internal static void Reset()
    {
        foreach (var s in _slots.Values) { s.Ticks = 0; s.Calls = 0; }
    }

    /// <summary>Total time inside game scripts this run, in ms.</summary>
    internal static double TotalMs()
    {
        long ticks = 0;
        foreach (var s in _slots.Values) ticks += s.Ticks;
        return ticks * 1000.0 / Stopwatch.Frequency;
    }

    /// <summary>Appends the most expensive scripts to a bench run report.</summary>
    internal static void AppendReport(StringBuilder sb, double totalMs, int frames, int top = 20)
    {
        if (!Enabled) return;
        double toMs = 1000.0 / Stopwatch.Frequency;
        var hot = _slots.Values.Where(s => s.Calls > 0).OrderByDescending(s => s.Ticks).Take(top).ToList();
        sb.AppendLine($"    top game scripts ({hot.Count} shown):");
        foreach (var s in hot)
        {
            double ms = s.Ticks * toMs;
            sb.AppendLine($"      {s.Name,-48} {ms,9:0.0}ms {ms / totalMs * 100,5:0.0}%  " +
                          $"{ms / frames:0.0000} ms/f  {(double)s.Calls / frames:0.0} calls/f");
        }
    }
#else
    internal static void InstallFromCommandLine()
    {
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "--bench-scripts") >= 0)
            UnityEngine.Debug.LogWarning("[bench] --bench-scripts is only supported on the Mono game versions.");
    }

    internal static void Reset() { }
    internal static double TotalMs() => 0;
    internal static void AppendReport(StringBuilder sb, double totalMs, int frames, int top = 20) { }
#endif
}
