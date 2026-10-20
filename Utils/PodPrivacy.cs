using AgyPet.Config;

namespace AgyPet.Utils;

public static class PodPrivacy
{
    public static bool IsOn => SettingsService.Instance.Calendar.PrivacyMode;
}
