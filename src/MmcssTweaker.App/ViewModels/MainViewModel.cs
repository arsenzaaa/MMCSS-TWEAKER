using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MmcssTweaker.Core;

namespace MmcssTweaker.App;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly ISettingsService service;
    private readonly Func<Notice, bool> confirm;
    private FieldViewModel[] fields = [];
    private readonly Action<Preferences> persist;
    private bool ready;
    private bool welcomeShown;
    public event Action? SettingsApplied;

    public void MarkWelcomeShown()
    {
        welcomeShown = true;
        Save();
    }
    private bool detectedCx;
    private RssTarget? target;
    private bool rssConfigured;
    public int? RssCpu => target?.Cpu;
    public bool AssignAffinity => target?.AssignAffinity == true;
    private bool CanConfigureRss => Live && Cx && Page == 2 && RxEditable && !rssConfigured &&
        !Dirty && Editor.RxPriority.IsValidInput(Get("WorkerThreadPriority"));
    public bool RxEditable { get; private set; }
    private FieldViewModel[] liveFields = [];
    public bool Cx => DriverIndex == 0 ? detectedCx : DriverIndex == 2;
    public string DetectedDriver => detectedCx ? "NetAdapterCx" : "NDIS";
    public bool Live => DriverIndex == 0;
    public bool CanOptimize => fields.Length > 0 && !Busy;
    public MmcssPreset? PreviewPreset { get; private set; }
    public string ProfileLabel => PreviewPreset is { } preset ? L[preset is MmcssPreset.Internet or MmcssPreset.NetAdapterCxInternet ? "Internet" : "Performance"] : "";
    public bool HasPreview => PreviewPreset != null;
    public string DriverBadge => Live ? (fields.Length == 0 ? "—" : DetectedDriver) : "DEBUG · " + (Cx ? "NetAdapterCx" : "NDIS");
    public int LanguageIndex
    {
        get => Russian ? 1 : 0;
        set { if (value is 0 or 1) Russian = value == 1; }
    }

    [ObservableProperty] public partial bool ConsoleOpen { get; set; }
    [ObservableProperty] public partial int DriverIndex { get; set; }

    [RelayCommand]
    private void ToggleConsole()
    {
        if (!Busy) ConsoleOpen = !ConsoleOpen;
    }

    partial void OnDriverIndexChanged(int oldValue, int newValue)
    {
        if (oldValue == 0) liveFields = fields;
        if (!Live) SetPreview(null);
        if (Live)
        {
            fields = liveFields;
            liveFields = [];
            SetPreview(null);
        }
        OnPropertyChanged(nameof(Live));
        OnPropertyChanged(nameof(CanOptimize));
        OnPropertyChanged(nameof(DriverBadge));
        OnPropertyChanged(nameof(Cx));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(VisibleFields));
        Update();
    }

    [ObservableProperty] public partial Strings L { get; set; } = new(false);
    [ObservableProperty] public partial bool Russian { get; set; }
    [ObservableProperty] public partial int Theme { get; set; }
    [ObservableProperty] public partial int Page { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanOptimize))] public partial bool Busy { get; set; }
    [ObservableProperty] public partial string Message { get; set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Empty), nameof(HasBackups))] public partial string[] Files { get; set; } = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelection))] public partial string? Selected { get; set; }
    public bool HasSelection => Live && Selected != null;
    public bool Empty => Files.Length == 0;
    public bool HasBackups => !Empty;

    public MainViewModel(ISettingsService service, Preferences preferences, Func<Notice, bool> confirm, Action<Preferences>? save = null)
    {
        persist = save ?? (p => p.Save());
        this.service = service;
        this.confirm = confirm;
        welcomeShown = preferences.WelcomeShown;
        Russian = preferences.Russian;
        Theme = preferences.Theme;
        UpdatePreview();
        ready = true;
    }

    public string Title => L[Page switch { 1 => "Audio", 2 => "Network", 3 => "Backups", 4 => "Settings", _ => "System" }];
    public bool Editing => Page is >= 0 and <= 2;
    public bool AudioPage => Page == 1;
    public bool BackupPage => Page == 3;
    public bool OptionsPage => Page == 4;
    public IEnumerable<FieldViewModel> VisibleFields => fields.Where(f => Page switch
    {
        0 => f.Field.Area == Area.SystemProfile,
        1 => f.Field.Area == Area.AudioTask,
        2 => f.Field.Area == (Cx ? Area.ExecutionProfile : Area.NdisParameters),
        _ => false
    });

    private string Get(string name)
    {
        foreach (var field in fields)
            if (field.Name == name) return field.Value ?? "";
        return "";
    }
    public string Category => Get("Scheduling Category");
    public string LazyMode => Get("NoLazyMode");
    public bool Unlimited => fields.Any(f => f.Unlimited);
    public bool Dirty => fields.Any(f => f.Changed);
    private bool hasValidChanges;
    public bool CanApply => hasValidChanges || CanConfigureRss;
    public string ApplyLabel => L[CanConfigureRss ? "ConfigureRss" : "Apply"];
    public bool CanClose() => !Busy && (!(Live ? Dirty : liveFields.Any(f => f.Changed)) || confirm(Notice.Discard));

    public sealed partial class PriorityRow : ObservableObject
    {
        [ObservableProperty] public partial string Label { get; set; } = "";
        [ObservableProperty] public partial string Value { get; set; } = "";
    }

    public IReadOnlyList<PriorityRow> Preview { get; } = [new(), new(), new()];

    [ObservableProperty] public partial bool MmcssDisabled { get; private set; }

    private string EstimateAudio()
    {
        // Preserve the original Tweaker estimate for audio without MMCSS.
        if (MmcssDisabled) return "15";
        if (Category == "") return "—";

        // The editor has no live AVRT thread handle. Assume AVRT_PRIORITY_NORMAL.
        const int relative = 0;
        if (Category == "Low")
        {
            var background = Get("BackgroundPriority");
            if (string.IsNullOrWhiteSpace(background)) return (8 + relative).ToString();
            return int.TryParse(background, out int value) && value is >= 1 and <= 8
                ? (7 + value).ToString() : "—";
        }

        var priority = Get("Priority");
        int baseline = 1;
        if (Category == "Medium" && !string.IsNullOrWhiteSpace(priority) &&
            (!int.TryParse(priority, out baseline) || baseline is < 1 or > 8)) return "—";
        int boosted = Category == "Medium"
            ? Math.Clamp(16 + baseline - 1 + relative, 16, 23)
            : Math.Clamp(24 + relative, 23, 26);
        var yielded = Get("Priority When Yielded");
        int limit = 16;
        if (!string.IsNullOrWhiteSpace(yielded) &&
            (!int.TryParse(yielded, out limit) || limit is < 1 or > 19)) return "—";
        return L.Format("Status_AudioYield", boosted, Math.Min(boosted, limit));
    }

    private void UpdatePreview()
    {
        int Number(string name, int fallback) => int.TryParse(Get(name), out var n) ? n : fallback;
        bool low = Category == "Low";
        bool unset = Category == "";
        MmcssDisabled = Number("SystemResponsiveness", 0) == 100;
        string mmcss = MmcssDisabled ? L["Status_Disabled"]
            : unset ? "—" : L[low ? "Status_Inactive" : "Status_MmcssActiveFixed"];
        int rx = Number("WorkerThreadPriority", 0);
        int ndis = Number("ReceiveWorkerThreadPriority", 8);
        string network = Cx ? rx is >= 1 and <= 15 ? L.Format("Status_CxRx", rx) : L["Status_CxActive"]
            : MmcssDisabled ? L["Status_Inactive"]
            : unset ? "—"
            : low || Unlimited ? L["Status_Inactive"]
            : L.Format("Status_ActivePriority", ndis is >= 16 and <= 31 ? ndis : 8);
        Preview[0].Label = L["Label_MmcssThread"];
        Preview[0].Value = mmcss;
        Preview[1].Label = L["Label_AudioThreadPriority"];
        Preview[1].Value = EstimateAudio();
        Preview[2].Label = L[Cx ? "Label_NetAdapterCxThreads" : "Label_NdisThread"];
        Preview[2].Value = network;
    }

    internal void Update(FieldViewModel? edited = null, bool limitChanged = false)
    {
        // Only these controls change which other fields are editable.
        bool dependencies = edited == null || limitChanged || edited.Name is "Scheduling Category" or "NoLazyMode";
        bool dirty = false;
        FieldViewModel? bad = null;
        foreach (var field in fields)
        {
            if (dependencies || field == edited) field.Update(dependencies);
            dirty |= field.Changed;
            if (field.Invalid) bad ??= field;
        }
        hasValidChanges = Live && dirty && bad == null;
        OnPropertyChanged(nameof(CanApply));
        OnPropertyChanged(nameof(ApplyLabel));
        if (edited == null || limitChanged || edited.Name is "SystemResponsiveness" or "Scheduling Category" or "Priority"
            or "BackgroundPriority" or "Priority When Yielded" or "ReceiveWorkerThreadPriority" or "WorkerThreadPriority")
            UpdatePreview();
        Message = bad == null ? "" : $"{L["Invalid"]} · {bad.Name}";
    }

    partial void OnPageChanged(int value)
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(CanApply));
        OnPropertyChanged(nameof(ApplyLabel));
        OnPropertyChanged(nameof(Editing));
        OnPropertyChanged(nameof(AudioPage));
        OnPropertyChanged(nameof(BackupPage));
        OnPropertyChanged(nameof(OptionsPage));
        OnPropertyChanged(nameof(VisibleFields));
    }

    partial void OnRussianChanged(bool value)
    {
        L = new(value);
        OnPropertyChanged(nameof(LanguageIndex));
        OnPropertyChanged(nameof(ProfileLabel));
        foreach (var f in fields) f.Translate();
        OnPropertyChanged(nameof(Title));
        Update();
        Save();
    }

    partial void OnThemeChanged(int value) => Save();

    private void Save()
    {
        if (!ready || Theme < 0) return;
        try { persist(new Preferences { Russian = Russian, Theme = Theme, WelcomeShown = welcomeShown }); }
        catch (Exception ex) { Message = ex.Message; }
    }

    [RelayCommand]
    private Task RefreshAsync() => Live && CanClose() ? RunAsync(null) : Task.CompletedTask;

    [RelayCommand]
    private Task ApplyAsync()
    {
        if (!CanApply) return Task.CompletedTask;
        var changes = CanConfigureRss ? new[] { Editor.RxPriority.Parse(Get("WorkerThreadPriority")) }
            : Editor.Expand(fields.Where(f => f.Changed).Select(f => f.Parse())).ToArray();
        return RunAsync(() => service.Apply(changes, target), notify: true);
    }

    private void SetPreview(MmcssPreset? preset)
    {
        PreviewPreset = preset;
        if (!Live)
        {
            // Start each comparison from the same fields, never from the previous preview.
            var values = preset.HasValue ? Presets.Create(preset.Value) : [];
            fields = liveFields.Select(f =>
            {
                if (f.Field == Editor.RxPriority && preset == MmcssPreset.NetAdapterCxInternet)
                    return new FieldViewModel(this, f.Field, new(f.Field.Area, f.Name, 15));
                var match = values.FirstOrDefault(v => v.Area == f.Field.Area && v.Name == f.Name);
                return match == null ? f.PreviewCopy() : new FieldViewModel(this, f.Field, match);
            }).ToArray();
        }
        OnPropertyChanged(nameof(ProfileLabel));
        OnPropertyChanged(nameof(HasPreview));
    }

    public Task OptimizeAsync(MmcssPreset preset)
    {
        if (!CanOptimize || Cx != preset.IsCx()) return Task.CompletedTask;
        if (!Live)
        {
            SetPreview(preset);
            OnPropertyChanged(nameof(VisibleFields));
            Update();
            return Task.CompletedTask;
        }
        return !Dirty || confirm(Notice.Discard) ? RunAsync(() => service.Optimize(preset, target), notify: true) : Task.CompletedTask;
    }

    [RelayCommand]
    private Task BackupAsync() => Live ? RunAsync(service.Backup, false) : Task.CompletedTask;

    [RelayCommand]
    private Task ResetAsync() => Live && !Busy && confirm(Notice.ConfirmReset)
        ? RunAsync(service.ResetDefaults) : Task.CompletedTask;

    [RelayCommand]
    private Task RestoreAsync() => Live && Selected is string file && confirm(Notice.Revert)
        ? RunAsync(() => service.Restore(file)) : Task.CompletedTask;

    private async Task RunAsync(Action? action, bool reload = true, bool notify = false)
    {
        if (Busy) return;
        bool applied = false;
        Busy = true;
        Message = "";
        try
        {
            var snapshot = await Task.Run(() =>
            {
                action?.Invoke();
                return reload ? service.Read() : null;
            });
            if (snapshot != null)
            {
                detectedCx = snapshot.HasNetAdapterCx;
                target = snapshot.Target;
                rssConfigured = snapshot.RssConfigured;
                RxEditable = snapshot.RxEditable;
                OnPropertyChanged(nameof(DetectedDriver));
                OnPropertyChanged(nameof(Cx));
                var rx = Editor.RxPriority;
                fields = [.. Editor.Fields.Select(f => new FieldViewModel(this, f,
                    snapshot.Values.Single(s => s.Area == f.Area && s.Name == f.Name))),
                    new(this, rx, new(rx.Area, rx.Name, snapshot.RxPriority))];
                OnPropertyChanged(nameof(DriverBadge));
                OnPropertyChanged(nameof(VisibleFields));
                Update();
            }
            applied = action != null;
            if (applied) Message = L["Done"];
        }
        catch (Exception ex) { Message = L["Error"] + " · " + ex.Message; }
        finally
        {
            try
            {
                Files = await Task.Run(service.Backups);
                Selected = Files.FirstOrDefault();
            }
            catch (Exception ex) { Message = ex.Message; }
            Busy = false;
        }
        if (notify && applied) SettingsApplied?.Invoke();
    }
}
