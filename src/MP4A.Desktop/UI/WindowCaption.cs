using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

namespace Soundroom;

public sealed partial class MainWindow
{
    private void InitializeCaption()
    {
        if (!AppWindowTitleBar.IsCustomizationSupported())
            return;
        CaptionBand.Loaded += (_, _) => UpdateCaptionRegion();
        CaptionBand.SizeChanged += (_, _) => UpdateCaptionRegion();
        WindowSurface.Loaded += (_, _) =>
        {
            if (WindowSurface.XamlRoot is { } root)
                root.Changed += (_, _) => UpdateCaptionRegion();
        };
        AppWindow.Changed += (_, args) =>
        {
            if (args.DidPresenterChange || args.DidSizeChange)
                UpdateCaptionPresenter();
        };
        UpdateCaptionPresenter();
    }

    private void UpdateCaptionPresenter()
    {
        if (AppWindow.Presenter is not OverlappedPresenter presenter)
        {
            CaptionBand.Visibility = Visibility.Collapsed;
            UpdateCaptionRegion();
            return;
        }

        if (presenter.HasTitleBar)
            presenter.SetBorderAndTitleBar(true, false);
        CaptionBand.Visibility = Visibility.Visible;
        bool maximized = presenter.State == OverlappedPresenterState.Maximized;
        string action = maximized ? "Restore" : "Maximize";
        AutomationProperties.SetName(CaptionMaximize, action);
        ToolTipService.SetToolTip(CaptionMaximize, action);
        CaptionMaximizeGlyph.Text = maximized ? "↙" : "+";
        UpdateCaptionRegion();
    }

    private void UpdateCaptionRegion()
    {
        if (CaptionBand.XamlRoot is not { } root)
            return;
        var nonClient = InputNonClientPointerSource.GetForWindowId(AppWindow.Id);
        if (CaptionBand.Visibility != Visibility.Visible || CaptionDragSurface.ActualWidth <= 0)
        {
            nonClient.ClearRegionRects(NonClientRegionKind.Caption);
            return;
        }
        double scale = root.RasterizationScale;
        // Only the empty lane is native caption space. The controls occupy the next column.
        nonClient.SetRegionRects(NonClientRegionKind.Caption,
            [new RectInt32(0, 0, (int)Math.Floor(CaptionDragSurface.ActualWidth * scale),
                (int)Math.Floor(CaptionDragSurface.ActualHeight * scale))]);
    }

    private void MinimizeCaption(object sender, RoutedEventArgs args)
    {
        if (AppWindow.Presenter is OverlappedPresenter presenter)
            presenter.Minimize();
    }

    private void ToggleMaximizeCaption(object sender, RoutedEventArgs args)
    {
        if (AppWindow.Presenter is not OverlappedPresenter presenter)
            return;
        if (presenter.State == OverlappedPresenterState.Maximized)
            presenter.Restore();
        else
            presenter.Maximize();
    }

    private void CloseCaption(object sender, RoutedEventArgs args) => Close();
}
