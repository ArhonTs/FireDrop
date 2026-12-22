using System.Windows.Media;

namespace FireDrop.Controls;

/// <summary>
/// Shared factory for frozen brushes: frozen brushes are thread-safe and reusable,
/// and this replaces four byte-identical private copies.
/// </summary>
public static class BrushFactory
{
    public static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}