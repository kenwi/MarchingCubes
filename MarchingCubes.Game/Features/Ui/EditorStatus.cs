using System.Globalization;
using MarchingCubes.Features.Editing;
using Raylib_cs;

namespace MarchingCubes.Features.Ui;

/// <summary>
/// Compact editor feedback outside the Tools and Settings panels:
/// active tool, remesh queue, save result, and planted hemisphere count.
/// </summary>
public sealed class EditorStatus
{
    const int ChipHeight = 28;
    const int ChipPadX = 12;
    const int Gap = 8;
    const int FontSize = 16;

    public string MapNotice { get; private set; } = "";

    public void SetMapNotice(string notice) => MapNotice = notice ?? "";

    public void ClearMapNotice() => MapNotice = "";

    public void Draw(int screenWidth, SculptTool tool, int remeshQueue, int planted, int maxPlanted)
    {
        string toolText = FormatTool(tool);
        string remeshText = FormatRemesh(remeshQueue);
        string plantedText = FormatPlanted(planted, maxPlanted);
        string saveText = FormatSave(MapNotice);

        float total = MeasureChip(toolText) + MeasureChip(remeshText) + MeasureChip(plantedText) + Gap * 2;
        if (saveText.Length > 0)
            total += MeasureChip(saveText) + Gap;

        float x = MathF.Max(12f, (screenWidth - total) * 0.5f);
        float y = 48f;

        DrawChip(ref x, y, toolText, accent: true);
        x += Gap;
        DrawChip(ref x, y, remeshText, accent: remeshQueue > 0);
        x += Gap;
        DrawChip(ref x, y, plantedText, accent: planted > 0);
        if (saveText.Length > 0)
        {
            x += Gap;
            DrawChip(ref x, y, saveText, accent: IsSaveAccent(MapNotice));
        }
    }

    public static string FormatTool(SculptTool tool) => $"Tool  {tool}";

    public static string FormatRemesh(int queue) =>
        queue <= 0
            ? "Remesh  idle"
            : string.Create(CultureInfo.InvariantCulture, $"Remesh  {queue}");

    public static string FormatPlanted(int planted, int maxPlanted) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"Planted  {Math.Max(0, planted)}/{Math.Max(0, maxPlanted)}");

    public static string FormatSave(string notice)
    {
        if (string.IsNullOrWhiteSpace(notice))
            return "";
        return notice.Trim();
    }

    static bool IsSaveAccent(string notice) =>
        notice.StartsWith("Saved", StringComparison.Ordinal)
        || notice.StartsWith("Loaded", StringComparison.Ordinal);

    static float MeasureChip(string text) =>
        Raylib.MeasureText(text, FontSize) + ChipPadX * 2;

    static void DrawChip(ref float x, float y, string text, bool accent)
    {
        int textWidth = Raylib.MeasureText(text, FontSize);
        var rect = new Rectangle(x, y, textWidth + ChipPadX * 2, ChipHeight);
        Raylib.DrawRectangleRec(rect, accent ? UiWidgets.Active : UiWidgets.Panel);
        Raylib.DrawText(text, (int)(rect.X + ChipPadX), (int)(rect.Y + 6), FontSize, UiWidgets.Text);
        x += rect.Width;
    }
}
