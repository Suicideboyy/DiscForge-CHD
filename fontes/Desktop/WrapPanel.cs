using Windows.Foundation;

/// <summary>Minimal responsive wrap panel for compact action/tool rows.</summary>
sealed class WrapPanel : Panel
{
    public double HorizontalSpacing { get; set; } = 8;
    public double VerticalSpacing { get; set; } = 8;

    static double Finite(double value, double fallback) =>
        double.IsNaN(value) || double.IsInfinity(value) ? fallback : value;

    protected override Size MeasureOverride(Size availableSize)
    {
        double available = Finite(availableSize.Width, double.PositiveInfinity);
        bool bounded = !double.IsInfinity(available);
        double maxWidth = Math.Max(0, available);
        double x = 0, y = 0, rowHeight = 0, widest = 0;
        foreach (var child in Children)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = child.DesiredSize.Width, h = child.DesiredSize.Height;
            if (x > 0 && x + w > maxWidth)
            {
                y += rowHeight + VerticalSpacing;
                x = 0;
                rowHeight = 0;
            }
            x += w + HorizontalSpacing;
            rowHeight = Math.Max(rowHeight, h);
            widest = Math.Max(widest, x - HorizontalSpacing);
        }
        return new Size(bounded ? maxWidth : widest, y + rowHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double maxWidth = Math.Max(0, finalSize.Width);
        double x = 0, y = 0, rowHeight = 0;
        foreach (var child in Children)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            double w = child.DesiredSize.Width, h = child.DesiredSize.Height;
            if (x > 0 && x + w > maxWidth)
            {
                y += rowHeight + VerticalSpacing;
                x = 0;
                rowHeight = 0;
            }
            child.Arrange(new Rect(x, y, w, h));
            x += w + HorizontalSpacing;
            rowHeight = Math.Max(rowHeight, h);
        }
        return finalSize;
    }
}
