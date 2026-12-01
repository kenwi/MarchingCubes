using System.Numerics;
using Raylib_cs;

namespace MarchingCubes.Features.Ui;

static class UiWidgets
{
    public static readonly Color Panel = new(16, 18, 24, 220);
    public static readonly Color ButtonFace = new(40, 44, 56, 255);
    public static readonly Color Active = new(64, 118, 86, 255);
    public static readonly Color Text = new(232, 234, 240, 255);
    public static readonly Color Muted = new(164, 168, 180, 255);
    public static readonly Color Track = new(28, 30, 38, 255);
    public static readonly Color Knob = new(186, 214, 176, 255);

    public static bool Contains(Rectangle rect, Vector2 point) =>
        point.X >= rect.X && point.X <= rect.X + rect.Width
        && point.Y >= rect.Y && point.Y <= rect.Y + rect.Height;

    public static bool Button(Rectangle rect, string label, bool active, Vector2 mouse, bool pressed)
    {
        bool hover = Contains(rect, mouse);
        Raylib.DrawRectangleRec(rect, active ? Active : ButtonFace);
        int size = 18;
        int textWidth = Raylib.MeasureText(label, size);
        Raylib.DrawText(label, (int)(rect.X + (rect.Width - textWidth) * 0.5f), (int)rect.Y + 8, size, Text);
        return hover && pressed;
    }

    public static float ApplySlider(
        Rectangle rect,
        float value,
        float min,
        float max,
        int id,
        ref int active,
        Vector2 mouse,
        bool down)
    {
        var track = new Rectangle(rect.X, rect.Y + 22, rect.Width, 8);
        bool hover = Contains(new Rectangle(track.X, track.Y - 6, track.Width, 20), mouse);
        if (down && hover)
            active = id;
        if (!down && active == id)
            active = 0;
        if (active != id || max <= min)
            return value;

        float t = Math.Clamp((mouse.X - track.X) / track.Width, 0f, 1f);
        return min + t * (max - min);
    }

    public static void DrawSlider(Rectangle rect, string label, float value, float min, float max, string readout)
    {
        Raylib.DrawText(label, (int)rect.X, (int)rect.Y, 16, Muted);
        Raylib.DrawText(readout, (int)(rect.X + rect.Width - Raylib.MeasureText(readout, 16)), (int)rect.Y, 16, Text);
        var track = new Rectangle(rect.X, rect.Y + 22, rect.Width, 8);
        Raylib.DrawRectangleRec(track, Track);
        float t = max <= min ? 0f : (value - min) / (max - min);
        float knobX = track.X + t * track.Width;
        Raylib.DrawRectangle((int)knobX - 4, (int)track.Y - 4, 8, 16, Knob);
    }
}
