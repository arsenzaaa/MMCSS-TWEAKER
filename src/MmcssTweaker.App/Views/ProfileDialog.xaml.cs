using System.Windows;
using MmcssTweaker.Core;

namespace MmcssTweaker.App;

public partial class ProfileDialog : Window
{
    private readonly bool cx;
    private readonly int? rssCpu;
    private readonly bool preview;
    private readonly bool assignAffinity;
    public MmcssPreset? Selection { get; private set; }

    public ProfileDialog(Window? owner, Strings labels, bool cx, bool preview = false, MmcssPreset? selected = null, int? rssCpu = null, bool assignAffinity = false)
    {
        InitializeComponent();
        if (owner == null) WindowStartupLocation = WindowStartupLocation.CenterScreen;
        else Owner = owner;
        DataContext = labels;
        this.cx = cx;
        this.rssCpu = rssCpu;
        this.preview = preview;
        this.assignAffinity = assignAffinity;
        Heading.Text = labels["SelectProfile"] + (cx ? " · NetAdapterCx" : " · NDIS");
        if (preview)
        {
            Title = "DEBUG · " + labels["Optimize"];
            Notice.Text = labels["PreviewNotice"];
            ApplyButton.Content = labels["PreviewAction"];
            if (selected is MmcssPreset.Performance or MmcssPreset.NetAdapterCx) Performance.IsChecked = true;
            if (selected is MmcssPreset.Internet or MmcssPreset.NetAdapterCxInternet) Internet.IsChecked = true;
        }
        if (owner == null) return;
        foreach (var key in new[] { "ShellBrush", "CardBackgroundFillColorDefaultBrush", "CardStrokeColorDefaultBrush" })
            if (owner.Resources.Contains(key)) Resources[key] = owner.Resources[key];
    }

    private void SelectProfile(object sender, RoutedEventArgs args)
    {
        var labels = (Strings)DataContext;
        bool performance = sender == Performance;
        Selection = cx
            ? performance ? MmcssPreset.NetAdapterCx : MmcssPreset.NetAdapterCxInternet
            : performance ? MmcssPreset.Performance : MmcssPreset.Internet;
        ApplyButton.IsEnabled = !cx || performance || preview || rssCpu.HasValue;
        Summary.Text = !cx ? labels[performance ? "PerformanceSummary" : "InternetSummary"]
            : performance ? labels["CxSummary"]
            : !ApplyButton.IsEnabled ? labels["CxUnavailable"]
            : (assignAffinity && !preview ? labels["CxAssign"] + " " : "") +
              labels.Format("CxInternetSummary", preview ? labels["CxAffinity"] : $"CPU {rssCpu}");
    }

    private void Accept(object sender, RoutedEventArgs args)
    {
        if (Selection is not null) DialogResult = true;
    }
}
