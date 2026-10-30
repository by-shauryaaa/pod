using System;
using System.Windows.Controls;

namespace AgyPet.Views.PodSettings.Pages;

public sealed class PlaceholderPage : SettingsPage
{
    private readonly string _id;

    public override string Id => _id;

    public PlaceholderPage(string id, string title)
    {
        _id = id;
        Content = SettingsUi.Page(title, "Page will be completed in the upcoming phase.");
    }
}
