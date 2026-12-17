using System.Globalization;

namespace MmcssTweaker.Core;

public enum Area { SystemProfile, AudioTask, ProAudioTask, NdisParameters, ExecutionProfile, ExecutionSlots, AdapterRss, AdapterAffinity }

public sealed record Setting(Area Area, string Name, uint? Number = null, string? Text = null)
{
    public bool Missing => Number is null && Text is null;
}

public sealed record Field(Area Area, string Name, uint Min = 0, uint Max = uint.MaxValue,
    bool Hex = false, string[]? Choices = null)
{
    public bool IsText => Name == "AssignmentSetOverride" || Area is Area.ExecutionSlots or Area.AdapterRss || Name is "Latency Sensitive" or "Scheduling Category" or "Background Only";

    public Setting Parse(string? input)
    {
        string value = input?.Trim() ?? "";
        if (value.Length == 0) return new(Area, Name);
        if (!TryValidate(value, out var number)) throw new FormatException(Name);
        if (IsText) return new(Area, Name, Text: value);
        return new(Area, Name, number);
    }

    public bool IsValidInput(string? input) => !string.IsNullOrWhiteSpace(input) && TryValidate(input.Trim(), out _);

    private bool TryValidate(string value, out uint number)
    {
        number = 0;
        if (Choices != null && !Choices.Contains(value)) return false;
        if (IsText) return true;
        var style = Hex ? NumberStyles.HexNumber : NumberStyles.None;
        return uint.TryParse(value, style, CultureInfo.InvariantCulture, out number) &&
            number >= Min && number <= Max && !(Area == Area.NdisParameters && number is > 8 and < 16);
    }

    public string Format(Setting value) =>
        value.Text ?? value.Number?.ToString(Hex ? "X" : "D", CultureInfo.InvariantCulture) ?? "";
}
