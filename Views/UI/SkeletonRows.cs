using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;

namespace AvaloniaApp.Views.UI;

public sealed class SkeletonRows : StackPanel
{
    public SkeletonRows()
    {
        IsHitTestVisible = false;
        Spacing = 16;
        for (var index = 0; index < 3; index++)
        {
            var middle = new SkeletonText();
            var end = new SkeletonText();
            Grid.SetColumn(middle, 1);
            Grid.SetColumn(end, 2);
            Children.Add(new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("2*,1.4*,*"),
                ColumnSpacing = 16,
                Children = { new SkeletonText(), middle, end }
            });
        }
    }

    public static Grid Wrap(Control rows, string loadingPath)
    {
        rows.Bind(IsVisibleProperty, new Binding($"!{loadingPath}"));
        var skeleton = new SkeletonRows { Margin = new Thickness(16), VerticalAlignment = VerticalAlignment.Top };
        skeleton.Bind(IsVisibleProperty, new Binding(loadingPath));
        return new Grid { Children = { rows, skeleton } };
    }
}
