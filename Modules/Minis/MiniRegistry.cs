using System;
using System.Collections.Generic;
using System.Linq;
using AgyPet.Config;
using AgyPet.Native;

namespace AgyPet.Modules.Minis;

public sealed record MiniGroup(string Title, IReadOnlyList<IMiniProvider> Minis)
{
    public string Header => Title;
}

// Built-in minis first, then registered modules that implement IMiniSource or IMiniProvider.
public static class MiniRegistry
{
    private static readonly List<IMiniProvider> _builtIns = new() { new DateTimeMini(), new BatteryMini(), new EdgeLightMini() };

    private static IReadOnlyList<IMiniProvider> MinisFromModule(IModule mod)
    {
        if (mod is IMiniSource source) return source.Minis;
        if (mod is IMiniProvider provider) return new[] { provider };
        return Array.Empty<IMiniProvider>();
    }

    // Minis grouped by mod or provider (§1.2). Minis of disabled mods are hidden (§1.2, §5.5).
    // Battery mini is only included when the PC has a battery (§11.1).
    public static IReadOnlyList<MiniGroup> ActiveGroups
    {
        get
        {
            var groups = new List<MiniGroup>
            {
                new("Date & time", new[] { _builtIns[0] })
            };
            if (BatteryStatus.HasBattery && _builtIns.Count > 1)
            {
                groups.Add(new MiniGroup("Battery", new[] { _builtIns[1] }));
            }
            groups.Add(new MiniGroup("Edge light", new[] { _builtIns[2] }));
            foreach (var mod in ModuleRegistry.Modules)
            {
                if (!mod.IsEnabled) continue;
                var minis = MinisFromModule(mod);
                if (minis.Count > 0)
                    groups.Add(new MiniGroup(mod.Name, minis));
            }
            return groups;
        }
    }

    // All active providers whose host mod is enabled.
    public static IReadOnlyList<IMiniProvider> Providers =>
        ActiveGroups.SelectMany(g => g.Minis).ToList();

    // All providers including those of disabled mods, for lookup by id (§1.1).
    public static IReadOnlyList<IMiniProvider> AllProviders
    {
        get
        {
            var list = new List<IMiniProvider>(_builtIns);
            foreach (var mod in ModuleRegistry.Modules)
            {
                list.AddRange(MinisFromModule(mod));
            }
            return list;
        }
    }

    public static IMiniProvider? Get(string id)
    {
        for (int i = 0; i < _builtIns.Count; i++)
        {
            if (_builtIns[i].MiniId == id) return _builtIns[i];
        }
        return AllProviders.FirstOrDefault(p => p.MiniId == id);
    }

    public static IReadOnlyList<IMiniProvider> Ordered(AodSettings s, IEnumerable<IMiniProvider> providers)
    {
        var list = providers.ToList();
        var result = new List<IMiniProvider>();
        if (s.Order != null)
        {
            foreach (var id in s.Order)
            {
                var match = list.FirstOrDefault(p => p.MiniId == id);
                if (match != null && !result.Contains(match))
                {
                    result.Add(match);
                }
            }
        }
        foreach (var p in list)
        {
            if (!result.Contains(p))
                result.Add(p);
        }
        return result;
    }

    // Minis the user turned on, whether or not they have anything to show right now.
    public static IReadOnlyList<IMiniProvider> Enabled(AodSettings settings) =>
        Ordered(settings, Providers.Where(p => settings.IsMiniEnabled(p.MiniId, p.DefaultEnabled)));
}
