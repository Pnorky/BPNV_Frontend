using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.Styling;
using AvaloniaApp.Views.Helper;

namespace AvaloniaApp.Views.UI;

public class SkeletonBox : Border
{
    public SkeletonBox()
    {
        CornerRadius = new CornerRadius(4);
        Background = AppTheme.Brush("Border", Brushes.LightGray, ActualThemeVariant);
        Opacity = 0.55;
        Styles.Add(new Style(selector => selector.OfType<SkeletonBox>())
        {
            Animations =
            {
                new Avalonia.Animation.Animation
                {
                    Duration = TimeSpan.FromMilliseconds(1100),
                    IterationCount = IterationCount.Infinite,
                    PlaybackDirection = PlaybackDirection.Alternate,
                    Children =
                    {
                        new KeyFrame { Cue = new Cue(0), Setters = { new Setter(OpacityProperty, 0.35) } },
                        new KeyFrame { Cue = new Cue(1), Setters = { new Setter(OpacityProperty, 0.9) } }
                    }
                }
            }
        });
        ActualThemeVariantChanged += (_, _) => Background = AppTheme.Brush("Border", Brushes.LightGray, ActualThemeVariant);
    }

    public static Grid Wrap(Control content, string loadingPath, SkeletonBox placeholder, RelativeSource? source = null)
    {
        content.Bind(IsVisibleProperty, new Binding($"!{loadingPath}") { RelativeSource = source, FallbackValue = true });
        placeholder.IsHitTestVisible = false;
        placeholder.Bind(IsVisibleProperty, new Binding(loadingPath) { RelativeSource = source, FallbackValue = false });
        return new Grid { Children = { content, placeholder } };
    }

    public static Grid Field(Control content, string loadingPath, RelativeSource? source = null) =>
        Wrap(content, loadingPath, new SkeletonBox { Height = 42, CornerRadius = new CornerRadius(7) }, source);
}

public sealed class SkeletonText : SkeletonBox
{
    protected override Type StyleKeyOverride => typeof(SkeletonBox);

    public SkeletonText()
    {
        Height = 12;
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
    }
}
