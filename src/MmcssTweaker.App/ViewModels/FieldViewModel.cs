using CommunityToolkit.Mvvm.ComponentModel;
using MmcssTweaker.Core;

namespace MmcssTweaker.App;

public sealed partial class FieldViewModel : ObservableObject
{
    private readonly MainViewModel owner;
    private readonly Setting original;
    private readonly string originalValue;
    private readonly bool initialized;
    public Field Field { get; }
    public string Name => Field.Name;
    public bool IsLimit => Name == "NetworkThrottlingIndex";
    public string[]? Choices => Field.Choices;
    public string Current => IsLimit && original.Number == uint.MaxValue ? owner.L["Unlimited"]
        : originalValue.Length > 0 ? originalValue : "—";
    private string Prefix => (Field.Area switch
    {
        Area.AudioTask => "Audio_",
        Area.ExecutionProfile => "Cx_",
        Area.NdisParameters => "Ndis_",
        _ => "System_"
    }) + Name.Replace(" ", "");
    public string Description => Field == Editor.RxPriority
        ? (owner.Live && owner.AssignAffinity ? owner.L["CxAssign"] + " " : "") +
          owner.L.Format("Cx_WorkerThreadPriority_Desc", owner.Live && owner.RssCpu is int cpu
            ? $"CPU {cpu}" : owner.L["CxAffinity"])
        : owner.L[Prefix + "_Desc"];
    public string Help => owner.L[Prefix + "_Help"];
    public string Caption => Name + (Field.Hex ? " (HEX)" : "");
    public string OriginalLabel => owner.L["Original"] + " · " + Current;
    public string DisabledReason => owner.L[Name switch
    {
        "WorkerThreadPriority" => owner.RssCpu.HasValue ? "CxCustom" : "CxUnavailable",
        "NetworkThrottlingIndex" => "Reason_NetworkThrottling_Unlimited",
        "ReceiveWorkerThreadPriority" when owner.Unlimited => "Reason_Ndis_ThrottlingDisabled",
        "ReceiveWorkerThreadPriority" => owner.Category == "Low" ? "Reason_Ndis_Low" : "Reason_Ndis_Unset",
        "Priority" => "Reason_Priority_" + (owner.Category is "Low" or "High" ? owner.Category : "Unset"),
        "BackgroundPriority" => owner.Category == "" ? "Reason_Background_Unset" : "Reason_Background_NotLow",
        "Priority When Yielded" => owner.Category == "" ? "Reason_Yielded_Unset" : "Reason_Yielded_Low",
        _ => owner.LazyMode == "" ? "Reason_LazyMode_Unset" : "Reason_LazyMode_Disabled"
    }];

    [ObservableProperty] public partial string? Value { get; set; }
    [ObservableProperty] public partial bool Unlimited { get; set; }

    [ObservableProperty] public partial bool Enabled { get; private set; }
    [ObservableProperty] public partial bool Changed { get; private set; }
    [ObservableProperty] public partial bool Invalid { get; private set; }
    public Setting Parse() => Unlimited ? new(Field.Area, Name, uint.MaxValue) : Field.Parse(Value);
    partial void OnValueChanged(string? value)
    {
        if (initialized) owner.Update(this);
    }

    partial void OnUnlimitedChanged(bool value)
    {
        if (initialized) owner.Update(this, limitChanged: true);
    }

    public FieldViewModel(MainViewModel parent, Field definition, Setting setting, FieldViewModel? copy = null)
    {
        owner = parent;
        Field = definition;
        original = setting;
        originalValue = definition.Format(setting);
        Unlimited = copy?.Unlimited ?? (IsLimit && setting.Number == uint.MaxValue);
        Value = copy != null ? copy.Value : Unlimited ? "1" : originalValue;
        initialized = true;
    }

    internal FieldViewModel PreviewCopy() => new(owner, Field, original, this);

    internal void Update(bool dependenciesChanged)
    {
        if (dependenciesChanged)
        {
            Enabled = Field == Editor.RxPriority ? owner.Cx && (!owner.Live || owner.RxEditable)
                : Editor.Enabled(Name, owner.Category, owner.LazyMode == "0", owner.Unlimited, owner.Cx);
            if (!Enabled) OnPropertyChanged(nameof(DisabledReason));
        }
        Changed = (Enabled || IsLimit) && (Unlimited
            ? original.Number != uint.MaxValue : Value != originalValue && !(original.Missing && string.IsNullOrWhiteSpace(Value)));
        Invalid = Changed && !Unlimited && !Field.IsValidInput(Value);
    }

    internal void Translate()
    {
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(Help));
        OnPropertyChanged(nameof(OriginalLabel));
        OnPropertyChanged(nameof(DisabledReason));
    }
}
