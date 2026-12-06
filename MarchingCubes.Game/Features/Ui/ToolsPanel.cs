using System.Globalization;
using System.Numerics;
using MarchingCubes.Features.Editing;
using MarchingCubes.Features.Terrain;
using Raylib_cs;

namespace MarchingCubes.Features.Ui;

public sealed class ToolsPanel
{
    const int Width = 230;
    const int Margin = 12;
    const int ToolRows = 8;

    int _slider;

    public bool Collapsed { get; private set; }
    public bool CapturesPointer { get; private set; }

    public void Update(EditingFeature editing, Vector2 mouse, bool pressed, bool down)
    {
        Rectangle toggle = ToggleRect();
        if (Collapsed)
        {
            if (pressed && UiWidgets.Contains(toggle, mouse))
                Collapsed = false;
            CapturesPointer = UiWidgets.Contains(toggle, mouse);
            _slider = 0;
            return;
        }

        Rectangle panel = PanelRect();
        if (pressed && UiWidgets.Contains(toggle, mouse))
        {
            Collapsed = true;
            CapturesPointer = true;
            _slider = 0;
            return;
        }

        float y = panel.Y + 44;
        PickTool(editing, SculptTool.Add, y, mouse, pressed);
        y += 40;
        PickTool(editing, SculptTool.Subtract, y, mouse, pressed);
        y += 40;
        PickTool(editing, SculptTool.Smooth, y, mouse, pressed);
        y += 40;
        PickTool(editing, SculptTool.Flatten, y, mouse, pressed);
        y += 40;
        PickTool(editing, SculptTool.Sphere, y, mouse, pressed);
        y += 40;
        PickTool(editing, SculptTool.Box, y, mouse, pressed);
        y += 40;
        PickTool(editing, SculptTool.Hemisphere, y, mouse, pressed);
        y += 40;
        PickTool(editing, SculptTool.Paint, y, mouse, pressed);
        y += 40;

        if (editing.Tool == SculptTool.Paint)
        {
            PickPaint(editing, SurfaceMaterial.Dirt, y, mouse, pressed);
            y += 34;
            PickPaint(editing, SurfaceMaterial.Rock, y, mouse, pressed);
            y += 34;
            PickPaint(editing, SurfaceMaterial.Grass, y, mouse, pressed);
            y += 40;
        }

        var radius = new Rectangle(panel.X + 14, y + 8, panel.Width - 28, 40);
        editing.Radius = UiWidgets.ApplySlider(radius, editing.Radius, 0.5f, 16f, 1, ref _slider, mouse, down);

        var strength = new Rectangle(panel.X + 14, radius.Y + 52, panel.Width - 28, 40);
        editing.Strength = UiWidgets.ApplySlider(strength, editing.Strength, 0.05f, 1f, 2, ref _slider, mouse, down);

        var falloff = new Rectangle(panel.X + 14, strength.Y + 52, panel.Width - 28, 40);
        editing.Falloff = UiWidgets.ApplySlider(falloff, editing.Falloff, 0f, 1f, 3, ref _slider, mouse, down);

        var chunks = new Rectangle(panel.X + 14, falloff.Y + 52, panel.Width - 28, 40);
        editing.ChunkCount = (int)MathF.Round(UiWidgets.ApplySlider(chunks, editing.ChunkCount, 8f, 96f, 4, ref _slider, mouse, down));

        if (pressed && UiWidgets.Contains(ExplodeRect(panel, editing), mouse))
            editing.RequestExplode();
        if (pressed && UiWidgets.Contains(UndoRect(panel, editing), mouse) && editing.History.CanUndo)
            editing.RequestUndo();
        if (pressed && UiWidgets.Contains(RedoRect(panel, editing), mouse) && editing.History.CanRedo)
            editing.RequestRedo();

        CapturesPointer = UiWidgets.Contains(panel, mouse) || _slider != 0;
    }

    public void Draw(EditingFeature editing)
    {
        Rectangle toggle = ToggleRect();
        if (Collapsed)
        {
            UiWidgets.Button(toggle, "Tools", false, default, false);
            return;
        }

        Rectangle panel = PanelRect();
        Raylib.DrawRectangleRec(panel, UiWidgets.Panel);
        UiWidgets.Button(toggle, "Tools", true, default, false);

        float y = panel.Y + 44;
        DrawTool(editing, SculptTool.Add, "Add  1", ref y);
        DrawTool(editing, SculptTool.Subtract, "Subtract  2", ref y);
        DrawTool(editing, SculptTool.Smooth, "Smooth  3", ref y);
        DrawTool(editing, SculptTool.Flatten, "Flatten  4", ref y);
        DrawTool(editing, SculptTool.Sphere, "Sphere  5", ref y);
        DrawTool(editing, SculptTool.Box, "Box  6", ref y);
        DrawTool(editing, SculptTool.Hemisphere, "Hemisphere  7", ref y);
        DrawTool(editing, SculptTool.Paint, "Paint  8", ref y);

        if (editing.Tool == SculptTool.Paint)
        {
            DrawPaint(editing, SurfaceMaterial.Dirt, "Dirt", ref y);
            DrawPaint(editing, SurfaceMaterial.Rock, "Rock", ref y);
            DrawPaint(editing, SurfaceMaterial.Grass, "Grass", ref y);
            y += 6;
        }

        UiWidgets.DrawSlider(
            new Rectangle(panel.X + 14, y + 8, panel.Width - 28, 40),
            "Radius", editing.Radius, 0.5f, 16f,
            editing.Radius.ToString("0.0", CultureInfo.InvariantCulture));
        UiWidgets.DrawSlider(
            new Rectangle(panel.X + 14, y + 60, panel.Width - 28, 40),
            "Strength", editing.Strength, 0.05f, 1f,
            editing.Strength.ToString("0.00", CultureInfo.InvariantCulture));
        UiWidgets.DrawSlider(
            new Rectangle(panel.X + 14, y + 112, panel.Width - 28, 40),
            "Falloff", editing.Falloff, 0f, 1f,
            editing.Falloff.ToString("0.00", CultureInfo.InvariantCulture));
        UiWidgets.DrawSlider(
            new Rectangle(panel.X + 14, y + 164, panel.Width - 28, 40),
            "Chunks", editing.ChunkCount, 8f, 96f,
            editing.ChunkCount.ToString(CultureInfo.InvariantCulture));

        string brush = editing.HasHit ? "Brush on surface" : "Brush missed";
        Raylib.DrawText(brush, (int)panel.X + 14, (int)(y + 216), 16, UiWidgets.Muted);
        if (editing.Tool == SculptTool.Hemisphere)
            Raylib.DrawText("Click adds   G explodes all", (int)panel.X + 14, (int)(y + 236), 16, UiWidgets.Text);
        else if (editing.Tool == SculptTool.Paint)
            Raylib.DrawText("Paint look   T cycles", (int)panel.X + 14, (int)(y + 236), 16, UiWidgets.Text);
        else if (Brush.IsInstant(editing.Tool))
            Raylib.DrawText("Click adds   Shift carves", (int)panel.X + 14, (int)(y + 236), 16, UiWidgets.Text);
        else
            Raylib.DrawText("Ctrl+Z undo   Ctrl+Y redo", (int)panel.X + 14, (int)(y + 236), 16, UiWidgets.Muted);
        string explode = editing.Planted.Count > 0
            ? string.Create(CultureInfo.InvariantCulture, $"Explode  G  {editing.Planted.Count}/{EditingFeature.MaxPlanted}")
            : "Explode  G";
        UiWidgets.Button(ExplodeRect(panel, editing), explode, editing.Planted.Count > 0, default, false);
        UiWidgets.Button(UndoRect(panel, editing), "Undo  Ctrl+Z", editing.History.CanUndo, default, false);
        UiWidgets.Button(RedoRect(panel, editing), "Redo  Ctrl+Y", editing.History.CanRedo, default, false);
    }

    static void PickTool(EditingFeature editing, SculptTool tool, float y, Vector2 mouse, bool pressed)
    {
        var rect = new Rectangle(Margin + 14, y, Width - 28, 34);
        if (pressed && UiWidgets.Contains(rect, mouse))
            editing.Tool = tool;
    }

    static void PickPaint(EditingFeature editing, SurfaceMaterial material, float y, Vector2 mouse, bool pressed)
    {
        var rect = new Rectangle(Margin + 28, y, Width - 56, 28);
        if (pressed && UiWidgets.Contains(rect, mouse))
            editing.PaintMaterial = material;
    }

    static void DrawTool(EditingFeature editing, SculptTool tool, string label, ref float y)
    {
        var rect = new Rectangle(Margin + 14, y, Width - 28, 34);
        UiWidgets.Button(rect, label, editing.Tool == tool, default, false);
        y += 40;
    }

    static void DrawPaint(EditingFeature editing, SurfaceMaterial material, string label, ref float y)
    {
        var rect = new Rectangle(Margin + 28, y, Width - 56, 28);
        UiWidgets.Button(rect, label, editing.PaintMaterial == material, default, false);
        y += 34;
    }

    static Rectangle ToggleRect() => new(Margin, Margin, 92, 28);
    static Rectangle PanelRect() => new(Margin, Margin, Width, 920);

    static float PaintExtra(EditingFeature editing) =>
        editing.Tool == SculptTool.Paint ? 34f * 3f + 6f : 0f;

    static Rectangle ExplodeRect(Rectangle panel, EditingFeature editing)
    {
        float tools = panel.Y + 44 + 40 * ToolRows + PaintExtra(editing);
        return new Rectangle(panel.X + 14, tools + 260, panel.Width - 28, 34);
    }

    static Rectangle UndoRect(Rectangle panel, EditingFeature editing)
    {
        Rectangle explode = ExplodeRect(panel, editing);
        return new Rectangle(explode.X, explode.Y + 42, explode.Width, 34);
    }

    static Rectangle RedoRect(Rectangle panel, EditingFeature editing)
    {
        Rectangle undo = UndoRect(panel, editing);
        return new Rectangle(undo.X, undo.Y + 42, undo.Width, 34);
    }
}
