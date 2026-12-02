using JibbersCore;
using MelonLoader;

namespace LowGravity
{
    /// <summary>
    /// Lower gravity, stronger jumps and faster walking, set from the F1 menu and saved in MelonPreferences.
    /// "Moon jump" overrides gravity to x0.15 and jump strength to x2.5. Offline only (onlineSafe: false), so
    /// JibbersCore turns it off in lobbies and blocks leaderboard uploads while it's on.
    /// </summary>
    public sealed class LowGravityMod : JibbersMod
    {
        private MelonPreferences_Category _prefs;
        private MelonPreferences_Entry<float> _gravity, _jump, _speed;
        private MelonPreferences_Entry<bool> _moon;
        private bool _logAfterApply;

        public override void OnLoad()
        {
            _prefs = MelonPreferences.CreateCategory("LowGravity", "Low Gravity");
            _gravity = _prefs.CreateEntry("GravityMultiplier", 0.5f, "Gravity multiplier");
            _jump = _prefs.CreateEntry("JumpMultiplier", 1.5f, "Jump strength multiplier");
            _speed = _prefs.CreateEntry("SpeedMultiplier", 1.5f, "On-foot speed multiplier");
            _moon = _prefs.CreateEntry("MoonJump", false, "Moon jump");
            Log.Msg($"Settings: gravity x{_gravity.Value}, jump x{_jump.Value}, speed x{_speed.Value}, moon jump {_moon.Value}");
        }

        public override void OnEnabled()
        {
            Log.Msg($"Before: Tweak gravity={JibbersPhysics.CurrentTweakGravity()?.ToString() ?? "n/a"}, MuJoCo gravity z={JibbersPhysics.CurrentMjGravityZ():0.###}");
            Push();
        }

        public override void OnDisabled()
        {
            JibbersPhysics.Clear(Manifest.Id);
            Log.Msg($"Restored: Tweak gravity={JibbersPhysics.CurrentTweakGravity()?.ToString() ?? "n/a"}, MuJoCo gravity z={JibbersPhysics.CurrentMjGravityZ():0.###}");
        }

        public override void OnSceneLoaded(string scene) => _logAfterApply = true;

        public override void OnUpdate()
        {
            TrackAirtime();
            if (!_logAfterApply) return;
            _logAfterApply = false;
            Log.Msg($"After: Tweak gravity={JibbersPhysics.CurrentTweakGravity()?.ToString() ?? "n/a"}, MuJoCo gravity z={JibbersPhysics.CurrentMjGravityZ():0.###} (effective x{JibbersPhysics.Effective(JibbersPhysics.Knob.Gravity):0.##})");
        }

        private bool _wasGrounded = true;
        private float _lastAir;
        private float _takeoffY, _peakY;

        /// <summary>Logs each jump from the game's own trick tracker: airtime and peak hip height above takeoff.</summary>
        private void TrackAirtime()
        {
            var r = JibbersRider.Current();
            if (!r.Valid) return;
            if (_wasGrounded && !r.Grounded) { _takeoffY = _peakY = r.Hips.y; _lastAir = 0; }
            else if (!r.Grounded) { if (r.Hips.y > _peakY) _peakY = r.Hips.y; _lastAir = System.Math.Max(_lastAir, r.AirTime); }
            else if (!_wasGrounded && r.Grounded)
            {
                // The game zeroes airTime on the landing frame, so use the last value seen while airborne
                float air = _lastAir;
                if (air > 0.25f)
                    Log.Msg($"Jump: airtime {air:0.00} s, peak +{_peakY - _takeoffY:0.00} m above takeoff (gravity x{JibbersPhysics.Effective(JibbersPhysics.Knob.Gravity):0.00}, MuJoCo g.z {JibbersPhysics.CurrentMjGravityZ():0.00})");
            }
            _wasGrounded = r.Grounded;
        }

        private void Push()
        {
            bool moon = _moon.Value;
            JibbersPhysics.SetScale(Manifest.Id, JibbersPhysics.Knob.Gravity, moon ? 0.15f : _gravity.Value);
            JibbersPhysics.SetScale(Manifest.Id, JibbersPhysics.Knob.JumpStrength, moon ? 2.5f : _jump.Value);
            JibbersPhysics.SetScale(Manifest.Id, JibbersPhysics.Knob.MoveSpeed, _speed.Value);
            JibbersPhysics.ApplyNow();
            _logAfterApply = true;
        }

        public override void DrawSettings(ModGui gui)
        {
            float g = gui.Slider("Gravity", _gravity.Value, 0.1f, 1f);
            float j = gui.Slider("Jump strength", _jump.Value, 0.5f, 3f);
            float s = gui.Slider("Walk speed", _speed.Value, 0.5f, 3f);
            bool m = gui.Toggle("Moon jump (gravity x0.15, jump x2.5)", _moon.Value);
            if (g != _gravity.Value || j != _jump.Value || s != _speed.Value || m != _moon.Value)
            {
                _gravity.Value = (float)System.Math.Round(g, 2);
                _jump.Value = (float)System.Math.Round(j, 2);
                _speed.Value = (float)System.Math.Round(s, 2);
                _moon.Value = m;
                _prefs.SaveToFile(false);
                Push();
            }
            gui.Label($"Now: gravity x{JibbersPhysics.Effective(JibbersPhysics.Knob.Gravity):0.00} · MuJoCo g.z {JibbersPhysics.CurrentMjGravityZ():0.00}");
        }
    }
}
