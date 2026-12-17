using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MmcssTweaker.App;
using MmcssTweaker.Core;

namespace MmcssTweaker.Smoke;

internal sealed class Demo(RssTarget? target = null) : ISettingsService
{
    public bool Applied { get; private set; }
    public Snapshot Read() => new(Editor.Fields.Select(f => new Setting(f.Area, f.Name)).ToArray(),
        target != null, target, target == null ? null : 15u, target != null, Applied);
    public string[] Backups() => [];
    public void Apply(Setting[] values, RssTarget? expectedTarget = null)
    {
        if (target == null || target != expectedTarget || values is not [{ Area: Area.ExecutionProfile, Number: 15 }])
            throw new InvalidOperationException();
        Applied = true;
    }
    public void Backup() => throw new InvalidOperationException();
    public void ResetDefaults() => throw new InvalidOperationException();
    public void Restore(string file) => throw new InvalidOperationException();
    public void Optimize(MmcssPreset preset, RssTarget? expectedTarget = null)
    {
        if (target == null || target != expectedTarget || preset != MmcssPreset.NetAdapterCxInternet)
            throw new InvalidOperationException();
    }
}

internal sealed class TestApp : Application
{
    protected override void OnStartup(StartupEventArgs e) { }
}

internal static class Program
{
    private static void MeasureEdits(MainViewModel model, Action idle)
    {
        static void Memory(string stage)
        {
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            Console.WriteLine($"{stage}: WS {process.WorkingSet64 / 1048576d:F1} MiB, private {process.PrivateMemorySize64 / 1048576d:F1} MiB");
        }

        Memory("Initial");
        var field = model.VisibleFields.First();
        var original = field.Value;
        foreach (var value in new[] { "9", "abc" })
        {
            for (int round = 0; round < 3; round++)
            {
                var timer = System.Diagnostics.Stopwatch.StartNew();
                long bytes = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 200; i++)
                {
                    field.Value = value;
                    field.Value = "10";
                }
                bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
                Console.WriteLine($"{value}: {timer.Elapsed.TotalMilliseconds:F2} ms, {bytes / 400} bytes/change");
                idle();
            }
        }
        Memory("After 2400 edits");
        field.Value = original;
    }

    private static IEnumerable<FrameworkElement> Elements(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement element && element.IsVisible) yield return element;
            foreach (var nested in Elements(child)) yield return nested;
        }
    }

    [STAThread]
    public static void Main(string[] args)
    {
        var app = new TestApp { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MmcssTweaker.App;component/Resources/Styles/Cards.xaml", UriKind.Relative) });
        app.Resources["Visible"] = new System.Windows.Controls.BooleanToVisibilityConverter();
        Preferences settings = new() { Russian = false };
        const string docs = "https://github.com/arsenzaaa/MMCSS-TWEAKER/blob/main/docs/";
        var links = new List<Uri>();
        var window = new MainWindow(new Demo(), settings, p => settings = p, links.Add)
        {
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -16000,
            Top = -16000
        };
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            var welcome = window.OwnedWindows.OfType<NoticeDialog>().Single();
            if (welcome.Kind != Notice.Welcome) throw new Exception("Missing first-run guide");
            ((Button)welcome.FindName("Primary")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (welcome.IsVisible) throw new Exception("Welcome did not close");
        }));
        window.Show();
        var model = (MainViewModel)window.DataContext;
        void Idle() => window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        void FinishTransition()
        {
            if (!SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) return;
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(190) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
        Idle();
        var timeout = DateTime.UtcNow.AddSeconds(15);
        while (model.Busy)
        {
            if (DateTime.UtcNow > timeout) throw new TimeoutException("Loading window");
            Idle();
        }
        if (!model.VisibleFields.Any() || model.Dirty || model.Message.Length > 0) throw new Exception(model.Message);
        if (links.Count != 1 || links[0].AbsoluteUri != docs + "guide.en.md")
            throw new Exception("Wrong first-run guide");
        if (!settings.WelcomeShown) throw new Exception("First-run choice lost");
        var demo = new Demo(new RssTarget(Guid.NewGuid(), 6));
        var cxModel = new MainViewModel(demo, settings, _ => true, _ => { });
        void WaitFor(Task operation)
        {
            while (!operation.IsCompleted)
            {
                if (DateTime.UtcNow > timeout) throw new TimeoutException();
                Idle();
            }
            operation.GetAwaiter().GetResult();
        }
        int notices = 0;
        cxModel.SettingsApplied += () => notices++;
        WaitFor(cxModel.RefreshCommand.ExecuteAsync(null));
        if (cxModel.CanApply || cxModel.Dirty) throw new Exception("Unrelated RSS apply");
        cxModel.Page = 2;
        if (!cxModel.CanApply || cxModel.ApplyLabel != cxModel.L["ConfigureRss"] ||
            !cxModel.VisibleFields.Single().Description.Contains("CPU 6"))
            throw new Exception("Missing RSS apply for unchanged priority");
        WaitFor(cxModel.ApplyCommand.ExecuteAsync(null));
        if (!demo.Applied || cxModel.CanApply || cxModel.ApplyLabel != cxModel.L["Apply"] || notices != 1) throw new Exception("RSS apply did not complete");
        WaitFor(cxModel.OptimizeAsync(MmcssPreset.NetAdapterCx));
        if (notices != 1 || string.IsNullOrEmpty(cxModel.Message)) throw new Exception("Notice after failed write");
        WaitFor(cxModel.OptimizeAsync(MmcssPreset.NetAdapterCxInternet));
        if (notices != 2) throw new Exception("Missing profile notice");
        if (args is ["--measure-edits"])
        {
            MeasureEdits(model, Idle);
            window.Close();
            app.Shutdown();
            return;
        }
        var driver = (ComboBox)window.FindName("DriverChoice");
        var language = (ComboBox)window.FindName("LanguageChoice");
        var preview = (Border)window.FindName("Priorities");
        var scrolling = (ScrollViewer)window.FindName("Scroll");
        var shortcut = window.InputBindings.OfType<System.Windows.Input.KeyBinding>()
            .Single(binding => binding.Key == System.Windows.Input.Key.F12);
        if (driver.IsVisible || Elements(window).OfType<Button>().Any(b => b.Command == shortcut.Command))
            throw new Exception("Debug controls visible at startup");
        void SavePreview(Window view, string file)
        {
            if (args.Length == 0) return;
            Directory.CreateDirectory(args[0]);
            var image = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
            {
                var bounds = new Rect(0, 0, view.ActualWidth, view.ActualHeight);
                context.DrawRectangle(model.Theme == 1 ? Brushes.WhiteSmoke : Brushes.Black, null, bounds);
                context.DrawRectangle(new VisualBrush(view), null, bounds);
            }
            image.Render(visual);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var output = File.Create(Path.Combine(args[0], file + ".png"));
            encoder.Save(output);
        }
        shortcut.Command.Execute(null);
        Idle();
        if (!driver.IsVisible || !model.Live) throw new Exception("Console");
        var original = model.VisibleFields.First();
        var saved = original.Value;
        original.Value = "abc";
        model.Russian = !model.Russian;
        if (model.Message != $"{model.L["Invalid"]} · {original.Name}") throw new Exception("Validation lost on language change");
        if (!original.Invalid || model.CanApply) throw new Exception("Invalid edit accepted");
        original.Value = "12";
        if (original.Invalid || !model.CanApply) throw new Exception("Valid edit blocked");
        foreach (bool accept in new[] { false, true })
        {
            model.Russian = !accept;
            model.Theme = accept ? 1 : 2;
            Idle();
            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var dialog = window.OwnedWindows.OfType<NoticeDialog>().Single();
                var cancel = (Button)dialog.FindName("ContinueButton");
                if (dialog.Kind != Notice.Discard || !cancel.IsCancel || !cancel.IsDefault ||
                    !Equals(cancel.Content, model.L["Cancel"])) throw new Exception("Discard confirmation");
                SavePreview(dialog, accept ? "Discard-en" : "Discard-ru");
                ((Button)dialog.FindName(accept ? "Primary" : "ContinueButton"))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            if (model.CanClose() != accept || original.Value != "12")
                throw new Exception("Discard result");
        }
        driver.SelectedIndex = 1;
        model.VisibleFields.First().Value = "13";
        if (model.CanApply) throw new Exception("Debug edit can be applied");
        driver.SelectedIndex = 0;
        if (original.Value != "12" || !model.CanApply) throw new Exception("Pending edit lost");
        original.Value = saved;
        if (model.CanApply || model.Dirty) throw new Exception("Reverted edit still dirty");
        foreach (int index in new[] { 1, 2 })
        {
            driver.SelectedIndex = index;
            Idle();
            if (model.Live || model.Cx != (index == 2) || model.CanApply ||
                !model.Preview.Last().Label.Contains(index == 1 ? "NDIS" : "NetAdapterCx"))
                throw new Exception("Driver preview");
            if (index == 1)
            {
                model.Page = 1;
                var category = model.VisibleFields.Single(f => f.Name == "Scheduling Category");
                var priority = model.VisibleFields.Single(f => f.Name == "Priority");
                var yieldCap = model.VisibleFields.Single(f => f.Name == "Priority When Yielded");
                category.Value = "Medium";
                priority.Value = "6";
                if (model.Preview[1].Value != model.L.Format("Status_AudioYield", 21, 16))
                    throw new Exception("Neutral AVRT estimate or default yield cap");
                priority.Value = "1";
                yieldCap.Value = "19";
                if (model.Preview[1].Value != model.L.Format("Status_AudioYield", 16, 16))
                    throw new Exception("Yield raised the priority");
                category.Value = "High";
                if (model.Preview[1].Value != model.L.Format("Status_AudioYield", 24, 19))
                    throw new Exception("High priority estimate");
                category.Value = "Low";
                model.VisibleFields.Single(f => f.Name == "BackgroundPriority").Value = "4";
                if (model.Preview[1].Value != "11") throw new Exception("Low priority estimate");
                category.Value = "Medium";
                model.Page = 0;
                var responsiveness = model.VisibleFields.Single(f => f.Name == "SystemResponsiveness");
                var note = (TextBlock)window.FindName("ResponsivenessNote");
                responsiveness.Value = "100";
                Idle();
                if (!note.IsVisible || model.Preview[0].Value != model.L["Status_Disabled"] ||
                    model.Preview[1].Value != "15" || model.Preview[2].Value != model.L["Status_Inactive"])
                    throw new Exception("MMCSS disabled preview");
                responsiveness.Value = "20";
                Idle();
                if (note.IsVisible || model.MmcssDisabled ||
                    model.Preview[1].Value != model.L.Format("Status_AudioYield", 16, 16))
                    throw new Exception("Stale MMCSS preview");
                model.Page = 2;
                Idle();
                var worker = model.VisibleFields.Single();
                if (!string.IsNullOrEmpty(worker.Value) || worker.Changed ||
                    !Elements(preview).OfType<TextBlock>().Any(t => t.Text == model.L.Format("Status_ActivePriority", 8)))
                    throw new Exception("Missing NDIS priority should display 8 without editing the field");
                worker.Value = "15";
                if (!worker.Invalid || model.Preview[2].Value != model.L.Format("Status_ActivePriority", 8))
                    throw new Exception("Invalid NDIS priority shown as active");
                worker.Value = "16";
                if (worker.Invalid || model.Preview[2].Value != model.L.Format("Status_ActivePriority", 16))
                    throw new Exception("Valid NDIS priority missing");
                category.Value = "";
                model.Page = 0;
            }
            else
            {
                var limit = model.VisibleFields.Single(f => f.IsLimit);
                model.Page = 1;
                var category = model.VisibleFields.Single(f => f.Name == "Scheduling Category");
                model.Page = 2;
                foreach (string value in new[] { "", "Low", "Medium", "High" })
                foreach (bool unlimited in new[] { false, true })
                {
                    category.Value = value;
                    limit.Unlimited = unlimited;
                    Idle();
                    if (!model.VisibleFields.Single().Enabled || !Elements(window).OfType<FieldCard>().Any() ||
                        !Elements(preview).OfType<TextBlock>().Any(t => t.Text == model.L["Status_CxActive"]))
                        throw new Exception("NetAdapterCx preview depends on NDIS or audio settings");
                }
                var rx = model.VisibleFields.Single();
                if (rx.Name != "WorkerThreadPriority") throw new Exception("RX editor missing");
                foreach (var n in new[] { 0, 1, 15, 16, 12 })
                {
                    rx.Value = n.ToString();
                    if (rx.Invalid != (n is < 1 or > 15) || model.CanApply ||
                        (!rx.Invalid && model.Preview.Last().Value != model.L.Format("Status_CxRx", n)))
                        throw new Exception("RX editor validation");
                }
                driver.SelectedIndex = 1;
                Idle();
                if (model.VisibleFields.Single().Name != "ReceiveWorkerThreadPriority" || !Elements(window).OfType<FieldCard>().Any())
                    throw new Exception("NDIS editor not restored");
                model.Page = 0;
            }
            model.VisibleFields.First().Value = "12";
            if (original.Value == "12" || model.CanApply) throw new Exception("Preview leaked");
        }
        driver.SelectedIndex = 0;
        shortcut.Command.Execute(null);
        Idle();
        var welcomeButton = (Button)window.FindName("PreviewWelcome");
        if (driver.IsVisible || welcomeButton.IsVisible) throw new Exception("Console still visible");
        if (!model.Live || model.Dirty || model.VisibleFields.First() != original) throw new Exception("Restore UI");
        language.SelectedIndex = 1;
        model.Theme = 2;
        model.Page = 2;
        shortcut.Command.Execute(null);
        Idle();
        if (!welcomeButton.IsVisible || !Equals(welcomeButton.Content, "Первый запуск"))
            throw new Exception("Missing first-launch button");
        var savedSettings = settings;
        bool opened = false;
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            var welcome = window.OwnedWindows.OfType<NoticeDialog>().Single();
            opened = welcome.Kind == Notice.Welcome;
            SavePreview(welcome, "Welcome");
            ((Button)welcome.FindName("ContinueButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }));
        welcomeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!opened || !ReferenceEquals(savedSettings, settings) || !model.ConsoleOpen)
            throw new Exception("First-launch preview changed application state");
        if (links.Count != 1) throw new Exception("Continue opened a guide");
        var documentation = (System.Windows.Documents.Hyperlink)window.FindName("DocumentationLink");
        foreach (bool ru in new[] { true, false, true })
        {
            model.Russian = ru;
            links.Clear();
            documentation.RaiseEvent(new RoutedEventArgs(System.Windows.Documents.Hyperlink.ClickEvent));
            if (links.Count != 1 || links[0].AbsoluteUri != docs + (ru ? "guide.md" : "guide.en.md"))
                throw new Exception("Wrong guide after language switch");
        }
        {
            var info = new NoticeDialog(window, model.L, Notice.Applied)
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -16000, Top = -16000, ShowActivated = false
            };
            info.Show();
            Idle();
            if (((Button)info.FindName("ContinueButton")).IsVisible)
                throw new Exception("Wrong notice actions");
            SavePreview(info, nameof(Notice.Applied));
            info.Close();
        }
        foreach (int index in new[] { 1, 2 })
        foreach (var choice in new[] { "Performance", "Internet" })
        {
            driver.SelectedIndex = index;
            Idle();
            var show = (Button)window.FindName("OptimizeButton");
            if (!show.IsEnabled) throw new Exception("Debug preview unavailable");
            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var dialog = window.OwnedWindows.OfType<ProfileDialog>().Single();
                ((RadioButton)dialog.FindName(choice)).IsChecked = true;
                var accept = (Button)dialog.FindName("ApplyButton");
                if (!accept.IsEnabled || !Equals(accept.Content, model.L["PreviewAction"]))
                    throw new Exception("Preview action");
                dialog.UpdateLayout();
                SavePreview(dialog, (index == 1 ? "NDIS" : "Cx") + "-Dialog-" + choice);
                accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            show.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Idle();
            if (model.ProfileLabel != model.L[choice] || model.CanApply || model.Busy || model.Message != "")
                throw new Exception("Preview should be confined to debug mode");
            if (index == 2 && choice == "Internet" && model.Preview.Last().Value != model.L.Format("Status_CxRx", 15))
                throw new Exception("RX preview missing");
            SavePreview(window, (index == 1 ? "NDIS-" : "Cx-") + choice);
        }
        driver.SelectedIndex = 0;
        shortcut.Command.Execute(null);
        model.Page = 0;
        Idle();
        if (model.HasPreview || model.VisibleFields.First() != original || model.Dirty)
            throw new Exception("Live fields changed after profile preview");
        foreach (bool russian in new[] { false, true })
        {
            language.SelectedIndex = russian ? 1 : 0;
            Idle();
            if (model.L["Audio"] != (russian ? "Аудио" : "Audio")) throw new Exception("Localization");
            foreach (int theme in new[] { 0, 1, 2 })
            {
                model.Theme = theme;
                model.Page = 0;
                Idle();
                var button = (Button)window.FindName("OptimizeButton");
                bool shown = false;
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    var dialog = window.OwnedWindows.OfType<ProfileDialog>().Single();
                    try
                    {
                        var performance = (RadioButton)dialog.FindName("Performance");
                        var internet = (RadioButton)dialog.FindName("Internet");
                        var apply = (Button)dialog.FindName("ApplyButton");
                        if (apply.IsEnabled) throw new Exception("Missing selection");
                        performance.IsChecked = true;
                        if (performance.IsChecked != true || !apply.IsEnabled) throw new Exception("Performance choice");
                        internet.IsChecked = true;
                        if (performance.IsChecked == true || internet.IsChecked != true ||
                            dialog.Title != model.L["Optimize"] ||
                            !apply.IsEnabled || !Equals(apply.Content, model.L["Apply"]))
                            throw new Exception("Profile dialog");
                        shown = true;
                    }
                    finally { dialog.Close(); }
                }));
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!shown || model.Dirty) throw new Exception("Profile dialog did not close cleanly");
                var cxDialog = new ProfileDialog(window, model.L, true)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -16000, Top = -16000, ShowActivated = false
                };
                cxDialog.Show();
                Idle();
                ((RadioButton)cxDialog.FindName("Internet")).IsChecked = true;
                if (((Button)cxDialog.FindName("ApplyButton")).IsEnabled)
                    throw new Exception("Missing RSS target");
                ((RadioButton)cxDialog.FindName("Performance")).IsChecked = true;
                if (!((Button)cxDialog.FindName("ApplyButton")).IsEnabled)
                    throw new Exception("Performance blocked");
                cxDialog.Close();
                for (int page = 0; page < 5; page++)
                {
                    model.Page = page;
                    Idle();
                    window.UpdateLayout();
                    var navigation = (ListBox)window.FindName("Navigation");
                    var item = (ListBoxItem)navigation.Items[page];
                    if (!item.IsSelected || item.Template.FindName("Selection", item) is not Border selected ||
                        selected.CornerRadius != preview.CornerRadius)
                        throw new Exception("Navigation selection or corner radius");
                    if (args.Length != 0 || page == 4)
                    {
                        FinishTransition();
                        var content = (FrameworkElement)window.FindName("PageContent");
                        if (selected.Opacity != 1 || content.Opacity != 1 || ((TranslateTransform)content.RenderTransform).Y != 0)
                            throw new Exception("Navigation transition did not settle");
                    }
                    var position = preview.TranslatePoint(new Point(), window);
                    scrolling.ScrollToEnd();
                    Idle();
                    if (preview.IsVisible != (page < 3) ||
                        (preview.IsVisible && preview.TranslatePoint(new Point(), window) != position))
                        throw new Exception("Pinned priorities");
                    if (((Button)window.FindName("ResetDefaults")).IsVisible != (page == 3))
                        throw new Exception("Reset button visibility");
                    scrolling.ScrollToTop();
                    Idle();
                    if (model.Page != page || settings.Theme != theme || settings.Russian != russian || !settings.WelcomeShown)
                        throw new Exception("Navigation or preferences");
                    var elements = Elements(window).ToArray();
                    var cards = elements.OfType<FieldCard>().ToArray();
                    if (cards.Length != model.VisibleFields.Count() ||
                        !elements.OfType<TextBlock>().Any(t => t.Text == model.Title && t.FontSize >= 24))
                        throw new Exception($"Missing page content: {model.Title}");
                    foreach (var card in cards)
                    {
                        var input = Elements(card).First(e => e is TextBox or ComboBox);
                        if (string.IsNullOrWhiteSpace(AutomationProperties.GetName(input)) ||
                            !input.Focusable || input.ActualWidth <= 0)
                            throw new Exception("Inaccessible field");
                    }
                    if (args.Length == 0) continue;
                    Directory.CreateDirectory(args[0]);
                    var view = window;
                    double scale = theme == 2 ? 2 : theme == 0 ? 1.5 : 1;
                    var image = new RenderTargetBitmap((int)(scale * view.ActualWidth), (int)(scale * view.ActualHeight),
                        96 * scale, 96 * scale, PixelFormats.Pbgra32);
                    var visual = new DrawingVisual();
                    using (var context = visual.RenderOpen())
                    {
                        var bounds = new Rect(0, 0, view.ActualWidth, view.ActualHeight);
                        context.DrawRectangle(theme == 2 ? Brushes.DimGray : Brushes.WhiteSmoke, null, bounds);
                        context.DrawRectangle(new VisualBrush(view), null, bounds);
                    }
                    image.Render(visual);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(image));
                    using var output = File.Create(Path.Combine(args[0], $"{russian}-{theme}-{page}.png"));
                    encoder.Save(output);
                }
            }
        }
        window.Close();
        app.Shutdown();
        Console.WriteLine("WPF smoke passed.");
    }
}
