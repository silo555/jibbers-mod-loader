using System;
using System.Linq;
using System.Reflection;
using Il2Cpp;
using UnityEngine;

namespace JibbersCore
{
    /// <summary>
    /// Read-only view of the rider's state from the game's own trick tracker (RagdollController -> tracker ->
    /// TrickState). Member names are obfuscated and change per build, so they're found by type, not by name.
    /// </summary>
    public static class JibbersRider
    {
        public struct State
        {
            public bool Valid, Grounded;
            public float AirTime, PreviousAirTime;
            public Vector3 Hips;
        }

        private static PropertyInfo _trackerProp, _stateProp;
        private static bool _resolved, _failed;
        private static RagdollController _rider;
        private static float _nextFind;

        public static State Current()
        {
            var s = new State();
            if (!Resolve()) return s;
            if (_rider == null || !_rider.gameObject.activeInHierarchy)
            {
                if (Time.unscaledTime < _nextFind) return s;
                _nextFind = Time.unscaledTime + 1f;
                _rider = Resources.FindObjectsOfTypeAll<RagdollController>().FirstOrDefault(r => r != null && r.gameObject.activeInHierarchy);
                if (_rider == null) return s;
            }
            try
            {
                var tracker = _trackerProp.GetValue(_rider);
                if (tracker == null) return s;
                var ts = (TrickState)_stateProp.GetValue(tracker);
                if (ts == null) return s;
                s.Valid = true;
                s.Grounded = ts.isGrounded;
                s.AirTime = ts.airTime;
                s.PreviousAirTime = ts.previousAirTime;
                s.Hips = ts.sample != null ? ts.sample.hipsPosition : Vector3.zero;
            }
            catch (Exception e)
            {
                if (!_failed) Core.Log.Warning($"JibbersRider: reading trick state failed: {e.Message}");
                _failed = true;
            }
            return s;
        }

        private static bool Resolve()
        {
            if (_resolved) return _trackerProp != null;
            _resolved = true;
            // RagdollController has one property whose type itself has a TrickState property
            foreach (var p in typeof(RagdollController).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var sp = p.PropertyType.GetProperties(BindingFlags.Public | BindingFlags.Instance).FirstOrDefault(x => x.PropertyType == typeof(TrickState));
                if (sp == null) continue;
                _trackerProp = p; _stateProp = sp;
                Core.Log.Msg($"JibbersRider: trick state at RagdollController.{p.Name}.{sp.Name}");
                return true;
            }
            Core.Log.Warning("JibbersRider: no TrickState found on RagdollController");
            return false;
        }
    }
}
