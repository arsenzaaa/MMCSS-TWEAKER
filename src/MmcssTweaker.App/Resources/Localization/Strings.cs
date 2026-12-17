using System.Globalization;
using System.Resources;

namespace MmcssTweaker.App;

public sealed class Strings(bool russian)
{
    private static readonly ResourceManager Resources = new("MmcssTweaker.App.Resources.Localization.Labels", typeof(Strings).Assembly);
    private readonly CultureInfo culture = CultureInfo.GetCultureInfo(russian ? "ru" : "en");
    public string this[string key] => Resources.GetString(key, culture) ?? key;
    public string Format(string key, params object[] args) => string.Format(culture, this[key], args);
}
