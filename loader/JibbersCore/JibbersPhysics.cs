using System;
using System.Collections.Generic;
using System.Linq;
using Il2Cpp;
using Il2CppMujoco;
using UnityEngine;

namespace JibbersCore
{
    /// <summary>
    /// Physics tuning API. Each mod sets multipliers under its own id; the effective value is the product of all
    /// active mods' multipliers applied to the game's original value, so mods stack and undo cleanly.
    ///
    /// What it touches:
    /// - Tweak.general.gravity (the game's own gravity setting) and MuJoCo's mjModel.opt.gravity
    /// - Tweak.jumpLeft/jumpRight strengthMin/strengthMax
    /// - Tweak.onFoot maxSpeed/forwardAcceleration, and ski/airDrag stays untouched
    /// Values are re-applied twice a second because the game rebuilds its MuJoCo scene and Tweak copies.
    /// </summary>
    public static class JibbersPhysics
    {
        public enum Knob { Gravity, JumpStrength, MoveSpeed }

        private static readonly Dictionary<Knob, Dictionary<string, float>> Scales = new()
        {
            [Knob.Gravity] = new(), [Knob.JumpStrength] = new(), [Knob.MoveSpeed] = new(),
        };

        // Original values, keyed by the native object they belong to, so a rebuilt object gets its own baseline
        private static readonly Dictionary<IntPtr, float[]> TweakBaselines = new();
        private static readonly Dictionary<IntPtr, double> MjGravityBaselines = new();
        private static float _nextApply;
        private static bool _loggedOnce;

        public static void SetScale(string modId, Knob knob, float scale)
        {
            if (Math.Abs(scale - 1f) < 1e-4f) Scales[knob].Remove(modId);
            else Scales[knob][modId] = scale;
            _nextApply = 0;
        }

        /// <summary>Remove every multiplier a mod set (call from OnDisabled).</summary>
        public static void Clear(string modId)
        {
            foreach (var s in Scales.Values) s.Remove(modId);
            _nextApply = 0;
            Apply(force: true);
        }

        /// <summary>Apply all multipliers immediately instead of on the next half-second tick.</summary>
        public static void ApplyNow() => Apply(force: true);

        public static float Effective(Knob knob) => Scales[knob].Values.Aggregate(1f, (a, b) => a * b);

        /// <summary>Current MuJoCo gravity z (m/s²), or NaN when no scene is loaded.</summary>
        public static unsafe double CurrentMjGravityZ()
        {
            if (!MjScene.InstanceExists) return double.NaN;
            var model = MjScene.Instance.Model;
            if (model == null) return double.NaN;
            double* g = (double*)&model->opt.gravity;
            return g[2];
        }

        /// <summary>Number of active MuJoCo contacts in the whole scene (loose props count too), or -1 with no scene.</summary>
        public static unsafe int ContactCount()
        {
            if (!MjScene.InstanceExists) return -1;
            var data = MjScene.Instance.Data;
            return data == null ? -1 : data->ncon;
        }

        /// <summary>MuJoCo simulation time in seconds, or NaN with no scene.</summary>
        public static unsafe double SimTime()
        {
            if (!MjScene.InstanceExists) return double.NaN;
            var data = MjScene.Instance.Data;
            return data == null ? double.NaN : data->time;
        }

        public static float? CurrentTweakGravity()
        {
            var t = Resources.FindObjectsOfTypeAll<Tweak>().FirstOrDefault();
            return t?.general?.gravity;
        }

        internal static void Tick()
        {
            if (Time.unscaledTime < _nextApply) return;
            _nextApply = Time.unscaledTime + 0.5f;
            Apply(force: false);
        }

        internal static unsafe void Apply(bool force)
        {
            float gravity = Effective(Knob.Gravity), jump = Effective(Knob.JumpStrength), speed = Effective(Knob.MoveSpeed);

            foreach (var t in Resources.FindObjectsOfTypeAll<Tweak>())
            {
                if (t == null || t.general == null || t.onFoot == null || t.jumpLeft == null || t.jumpRight == null) continue;
                if (!TweakBaselines.TryGetValue(t.Pointer, out var b))
                {
                    b = new[] { t.general.gravity, t.jumpLeft.strengthMin, t.jumpLeft.strengthMax, t.jumpRight.strengthMin,
                                t.jumpRight.strengthMax, t.onFoot.maxSpeed, t.onFoot.forwardAcceleration };
                    TweakBaselines[t.Pointer] = b;
                    if (!_loggedOnce)
                        Core.Log.Msg($"Tweak '{t.name}' baseline: gravity={b[0]} jumpL={b[1]}..{b[2]} jumpR={b[3]}..{b[4]} onFoot.maxSpeed={b[5]} accel={b[6]}");
                }
                Set(() => t.general.gravity, v => t.general.gravity = v, b[0] * gravity);
                Set(() => t.jumpLeft.strengthMin, v => t.jumpLeft.strengthMin = v, b[1] * jump);
                Set(() => t.jumpLeft.strengthMax, v => t.jumpLeft.strengthMax = v, b[2] * jump);
                Set(() => t.jumpRight.strengthMin, v => t.jumpRight.strengthMin = v, b[3] * jump);
                Set(() => t.jumpRight.strengthMax, v => t.jumpRight.strengthMax = v, b[4] * jump);
                Set(() => t.onFoot.maxSpeed, v => t.onFoot.maxSpeed = v, b[5] * speed);
                Set(() => t.onFoot.forwardAcceleration, v => t.onFoot.forwardAcceleration = v, b[6] * speed);
            }

            if (MjScene.InstanceExists)
            {
                var model = MjScene.Instance.Model;
                if (model != null)
                {
                    double* g = (double*)&model->opt.gravity;
                    var key = (IntPtr)model;
                    if (!MjGravityBaselines.TryGetValue(key, out double baseZ))
                    {
                        baseZ = g[2];
                        MjGravityBaselines[key] = baseZ;
                        Core.Log.Msg($"MuJoCo model 0x{key:X} baseline gravity: ({g[0]:0.###}, {g[1]:0.###}, {g[2]:0.###})");
                    }
                    double want = baseZ * gravity;
                    if (Math.Abs(g[2] - want) > 1e-6)
                    {
                        Core.Log.Msg($"MuJoCo gravity z {g[2]:0.###} -> {want:0.###} (x{gravity:0.##})");
                        g[2] = want;
                    }
                }
            }
            _loggedOnce = true;
        }

        private static void Set(Func<float> get, Action<float> set, float want)
        {
            if (Math.Abs(get() - want) > 1e-5f) set(want);
        }
    }
}
