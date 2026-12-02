using JibbersCore;

namespace HelloJibbers
{
    /// <summary>Smallest possible Jibbers mod: logs its lifecycle and shows a counter in the F1 menu.</summary>
    public sealed class HelloMod : JibbersMod
    {
        private int _frames;
        public override void OnLoad() => Log.Msg("Hello from a Jibbers mod (loaded)");
        public override void OnEnabled() => Log.Msg("Hello mod enabled");
        public override void OnDisabled() => Log.Msg("Hello mod disabled");
        public override void OnUpdate() => _frames++;
        public override void OnSceneLoaded(string scene) => Log.Msg($"Hello mod saw scene '{scene}'");
        public override void DrawSettings(ModGui gui) => gui.Label($"Frames while active: {_frames}");
    }
}
