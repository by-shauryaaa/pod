using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using AgyPet.Modules.Minis;

namespace AgyPet.Config;

public enum AodTrigger
{
    Always,
    TrayIcon,
    TopCentre
}

// Always-on display (docs/aod-plan.md, docs/settings-redesign-plan.md). Minis maps a mini id to on/off; ids not listed use the mini's default.
public sealed class AodSettings
{
    public bool Enabled { get; set; }

    [JsonConverter(typeof(JsonStringEnumConverter<AodTrigger>))]
    public AodTrigger Trigger { get; set; } = AodTrigger.Always;

    // Touching the top centre of the screen while a mod card is showing swaps the cards for the AOD until the pointer leaves.
    public bool OverCards { get; set; } = true;

    // Percent; the AOD is fully opaque while the pointer is over it.
    public int Opacity { get; set; } = 100;
    public const int MinOpacity = 30;

    // While always shown, the AOD shifts by a pixel or two every few minutes so it doesn't burn in.
    public bool BurnIn { get; set; } = true;

    public Dictionary<string, bool> Minis { get; set; } = new();

    public Dictionary<string, Dictionary<string, string>> MiniOptions { get; set; } = new();

    public List<string> Order { get; set; } = new();

    public bool IsMiniEnabled(string id, bool defaultEnabled) => Minis.TryGetValue(id, out bool on) ? on : defaultEnabled;

    public bool GetToggle(string miniId, MiniToggleOption o)
    {
        if (MiniOptions != null && MiniOptions.TryGetValue(miniId, out var opts) && opts.TryGetValue(o.Key, out string? val))
        {
            if (bool.TryParse(val, out bool b)) return b;
        }
        return o.Default;
    }

    public string GetChoice(string miniId, MiniChoiceOption o)
    {
        if (MiniOptions != null && MiniOptions.TryGetValue(miniId, out var opts) && opts.TryGetValue(o.Key, out string? val))
        {
            if (o.Choices.Any(c => c.Value == val)) return val;
        }
        return o.Default;
    }

    public void Normalize()
    {
        Minis ??= new();
        MiniOptions ??= new();
        Order ??= new();
        Order = Order.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
        if (!System.Enum.IsDefined(Trigger)) Trigger = AodTrigger.Always;
        Opacity = System.Math.Clamp(Opacity, MinOpacity, 100);
        foreach (var (miniId, dict) in MiniOptions)
        {
            var provider = MiniRegistry.Get(miniId);
            if (provider == null) continue;
            var invalidKeys = new List<string>();
            foreach (var (k, v) in dict)
            {
                var opt = provider.MiniOptions.FirstOrDefault(o => o.Key == k);
                if (opt is MiniChoiceOption choice && !choice.Choices.Any(c => c.Value == v))
                    invalidKeys.Add(k);
            }
            foreach (var k in invalidKeys) dict.Remove(k);
        }
    }
}
