namespace MmcssTweaker.Core;

public sealed record RssTarget(Guid AdapterId, int Cpu, bool AssignAffinity = false);
public sealed record Snapshot(Setting[] Values, bool HasNetAdapterCx, RssTarget? Target = null, uint? RxPriority = null, bool RxEditable = false, bool RssConfigured = false);
public interface ISettingsService
{
    Snapshot Read();
    void Apply(Setting[] values, RssTarget? expectedTarget = null);
    void Optimize(MmcssPreset preset, RssTarget? expectedTarget = null);
    void Backup();
    void ResetDefaults();
    void Restore(string file);
    string[] Backups();
}
