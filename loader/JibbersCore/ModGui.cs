using UnityEngine;

namespace JibbersCore
{
    /// <summary>
    /// Tiny immediate-mode layout helper for the F1 menu. Jibbers' build stripped GUILayout.Button, so everything
    /// is drawn with Rect-based GUI calls and a vertical cursor.
    /// </summary>
    public sealed class ModGui
    {
        internal float X, Y, Width;
        public const float Row = 24f;

        internal ModGui(float x, float y, float width) { X = x; Y = y; Width = width; }

        public void Label(string text, float height = Row)
        {
            GUI.Label(new Rect(X, Y, Width, height), text);
            Y += height;
        }

        public bool Button(string text, float width = -1)
        {
            bool pressed = GUI.Button(new Rect(X, Y, width < 0 ? Width : width, Row - 2), text);
            Y += Row;
            return pressed;
        }

        public bool Toggle(string label, bool value)
        {
            if (GUI.Button(new Rect(X, Y, Width, Row - 2), (value ? "[x] " : "[ ] ") + label))
                value = !value;
            Y += Row;
            return value;
        }

        public float Slider(string label, float value, float min, float max, string format = "0.00")
        {
            GUI.Label(new Rect(X, Y, Width * 0.45f, Row), $"{label}: {value.ToString(format)}");
            value = GUI.HorizontalSlider(new Rect(X + Width * 0.47f, Y + 6, Width * 0.53f, Row), value, min, max);
            Y += Row;
            return value;
        }

        public void Space(float pixels = 8f) => Y += pixels;
    }
}
