using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;

/// <summary>Rounded modern progress bar with track/fill, determinate and
/// indeterminate states and accessible value status. Indeterminate never
/// displays a fictitious percentage.</summary>
sealed class ModernProgressBar : ContentControl
{
    readonly Border fill;
    readonly Border indeterminateFill;
    double value;
    double minimum;
    double maximum = 100;
    bool indeterminate;

    public ModernProgressBar()
    {
        Height = 8;
        MinHeight = 8;
        IsTabStop = false;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        var root = new Grid();
        root.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(4), Background = VisualTheme.SurfaceHigh,
            BorderBrush = VisualTheme.Outline, BorderThickness = new Thickness(0.5)
        });
        fill = new Border
        {
            CornerRadius = new CornerRadius(4), Background = VisualTheme.Accent,
            HorizontalAlignment = HorizontalAlignment.Left, Width = 0
        };
        root.Children.Add(fill);
        indeterminateFill = new Border
        {
            CornerRadius = new CornerRadius(4),
            Background = VisualTheme.Accent,
            Opacity = 0.45,
            HorizontalAlignment = HorizontalAlignment.Center,
            Width = 0,
            Visibility = Visibility.Collapsed
        };
        root.Children.Add(indeterminateFill);
        Content = root;
        root.SizeChanged += (_, _) => Update();
    }

    public double Minimum
    {
        get => minimum;
        set { minimum = value; Update(); }
    }

    public double Maximum
    {
        get => maximum;
        set { maximum = value; Update(); }
    }

    public double Value
    {
        get => value;
        set { this.value = value; Update(); }
    }

    public bool Indeterminate
    {
        get => indeterminate;
        set { indeterminate = value; Update(); }
    }

    public void SetBrush(Brush brush)
    {
        if (brush == null) return;
        fill.Background = brush;
        indeterminateFill.Background = brush;
    }

    void Update()
    {
        double range = Math.Max(0.0001, maximum - minimum);
        double fraction = Math.Clamp((value - minimum) / range, 0, 1);
        double width = (Content as FrameworkElement)?.ActualWidth ?? ActualWidth;
        if (double.IsNaN(width) || double.IsInfinity(width) || width < 0) width = 0;
        if (indeterminate)
        {
            fill.Width = 0;
            indeterminateFill.Visibility = Visibility.Visible;
            indeterminateFill.Width = Math.Max(24, width * 0.32);
            AutomationProperties.SetItemStatus(this, "Indeterminate");
            return;
        }
        indeterminateFill.Visibility = Visibility.Collapsed;
        indeterminateFill.Width = 0;
        fill.Width = width * fraction;
        AutomationProperties.SetItemStatus(this, $"{Math.Round(fraction * 100)}%");
    }
}
