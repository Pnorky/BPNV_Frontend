using Avalonia.Controls;

namespace AvaloniaApp.Views.UI;

public sealed class Loader : ProgressBar
{
    protected override Type StyleKeyOverride => typeof(ProgressBar);

    public Loader()
    {
        Height = 4;
        IsIndeterminate = true;
        this.BindResource(ForegroundProperty, "Primary");
    }
}
