using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using AgyPet.Config;
using AgyPet.Controls;

namespace AgyPet.Modules;

public interface IModule : INotifyPropertyChanged
{
    string Id { get; }
    string Name { get; }
    string Description { get; }
    bool IsEnabled { get; set; }
    bool HasSettings { get; }
    // Shared normal/expanded width preset; modules cannot supply arbitrary widths.
    NormalPodSize NormalSize => NormalPodSize.Large;
}

public class AntigravityModule : IModule
{
    public string Id => "antigravity";
    public string Name => "Antigravity";
    public string Description => "Desktop companion for Google Antigravity code agent";
    public bool HasSettings => true;
    public NormalPodSize NormalSize => NormalPodSize.Large;

    public bool IsEnabled
    {
        get => SettingsService.Instance.EnableAntigravity;
        set
        {
            if (SettingsService.Instance.EnableAntigravity != value)
            {
                SettingsService.Instance.EnableAntigravity = value;
                OnPropertyChanged();
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public AntigravityModule()
    {
        SettingsService.Instance.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(SettingsService.EnableAntigravity))
            {
                OnPropertyChanged(nameof(IsEnabled));
            }
        };
    }

    protected void OnPropertyChanged([CallerMemberName] string? propName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
    }
}

public static class ModuleRegistry
{
    public static ObservableCollection<IModule> Modules { get; } = new()
    {
        new AntigravityModule()
    };
}
