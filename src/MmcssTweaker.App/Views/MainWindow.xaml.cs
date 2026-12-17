using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MmcssTweaker.Core;

namespace MmcssTweaker.App;

public partial class MainWindow : Window
{
    private readonly Action<Uri> openLink;

    public MainWindow(ISettingsService service, Preferences preferences, Action<Preferences>? save = null,
        Action<Uri>? openLink = null)
    {
        this.openLink = openLink ?? LaunchBrowser;
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        var model = new MainViewModel(service, preferences, kind =>
            DataContext is MainViewModel current && new NoticeDialog(this, current.L, kind).ShowDialog() == true, save);
        DataContext = model;
        ApplyTheme(model.Theme);
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(model.Page))
            {
                Scroll.ScrollToTop();
                if (IsLoaded && MotionEnabled)
                {
                    PageOffset.BeginAnimation(TranslateTransform.YProperty, Transition(5, 0, 140));
                    PageContent.BeginAnimation(OpacityProperty, Transition(0.82, 1, 115));
                }
            }
            if (e.PropertyName == nameof(model.Theme)) ApplyTheme(model.Theme);
        };
        model.SettingsApplied += () => new NoticeDialog(this, model.L, Notice.Applied).ShowDialog();
        Loaded += async (_, _) =>
        {
            UpdatePalette();
            if (!preferences.WelcomeShown)
            {
                ShowWelcome(model);
                model.MarkWelcomeShown();
            }
            await model.RefreshCommand.ExecuteAsync(null);
        };
        Closing += (_, e) => e.Cancel = !model.CanClose();
    }

    private static bool MotionEnabled => SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;

    private static DoubleAnimation Transition(double from, double to, int milliseconds) =>
        new(from, to, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };

    private void NavigationHover(object sender, MouseEventArgs args)
    {
        if (sender is not ListBoxItem item || item.Template.FindName("Hover", item) is not Border hover) return;
        double start = hover.Opacity;
        double end = item.IsMouseOver ? 0.08 : 0;
        hover.Opacity = end;
        hover.BeginAnimation(OpacityProperty, MotionEnabled ? Transition(start, end, 90) : null);
    }

    private void NavigationSelected(object sender, RoutedEventArgs args)
    {
        if (IsLoaded && MotionEnabled && sender is ListBoxItem item &&
            item.Template.FindName("Selection", item) is Border selection)
            selection.BeginAnimation(OpacityProperty, Transition(0.65, 1, 110));
    }

    private async void ChooseProfile(object sender, RoutedEventArgs args)
    {
        if (DataContext is not MainViewModel { CanOptimize: true } model) return;
        var dialog = new ProfileDialog(this, model.L, model.Cx, !model.Live, model.PreviewPreset, model.RxEditable ? model.RssCpu : null, model.AssignAffinity);
        if (dialog.ShowDialog() == true && dialog.Selection is { } preset)
            await model.OptimizeAsync(preset);
    }

    private void OpenWelcome(object sender, RoutedEventArgs args)
    {
        if (DataContext is MainViewModel { ConsoleOpen: true } model)
            ShowWelcome(model);
    }

    private void ShowWelcome(MainViewModel model)
    {
        if (new NoticeDialog(this, model.L, Notice.Welcome).ShowDialog() == true)
            OpenGuide(model);
    }

    private void OpenGuide(MainViewModel model)
    {
        const string docs = "https://github.com/arsenzaaa/MMCSS-TWEAKER/blob/main/docs/";
        openLink(new Uri(docs + (model.Russian ? "guide.md" : "guide.en.md")));
    }

    private void OpenDocumentation(object sender, RoutedEventArgs args)
    {
        if (DataContext is MainViewModel model)
            OpenGuide(model);
    }

    private void OpenDeveloper(object sender, System.Windows.Navigation.RequestNavigateEventArgs args)
    {
        openLink(args.Uri);
        args.Handled = true;
    }

    private void LaunchBrowser(Uri uri)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == ForegroundProperty && IsLoaded) UpdatePalette();
    }

    private void UpdatePalette()
    {
        bool dark = !SystemParameters.HighContrast && Foreground is SolidColorBrush { Color.R: > 128 };
        if (dark)
        {
            Navigation.Resources[SystemColors.HighlightBrushKey] = new SolidColorBrush(Color.FromRgb(4, 74, 129));
            Resources["ShellBrush"] = new SolidColorBrush(Color.FromArgb(245, 5, 5, 7));
            Resources["CardBackgroundFillColorDefaultBrush"] = new SolidColorBrush(Color.FromRgb(12, 12, 15));
            Resources["CardStrokeColorDefaultBrush"] = new SolidColorBrush(Color.FromRgb(42, 42, 49));
            Resources["PriorityBrush"] = new SolidColorBrush(Color.FromRgb(235, 235, 235));
        }
        else
        {
            Navigation.Resources.Remove(SystemColors.HighlightBrushKey);
            Resources.Remove("ShellBrush");
            Resources.Remove("CardBackgroundFillColorDefaultBrush");
            Resources.Remove("CardStrokeColorDefaultBrush");
            Resources.Remove("PriorityBrush");
        }
    }

    private void ApplyTheme(int index)
    {
#pragma warning disable WPF0001 // Native Fluent runtime theme selection
        Application.Current.ThemeMode = index switch { 1 => ThemeMode.Light, 2 => ThemeMode.Dark, _ => ThemeMode.System };
#pragma warning restore WPF0001
        UpdatePalette();
    }
}
