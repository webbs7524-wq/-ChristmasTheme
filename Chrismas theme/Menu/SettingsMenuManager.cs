using System;
using BeatSaberMarkupLanguage.Settings;
using Zenject;

namespace Chrismas_theme.Menu;

internal class SettingsMenuManager : IInitializable, IDisposable
{
    private readonly ChristmasSettingsMenu christmasSettingsMenu;
    private readonly BSMLSettings bsmlSettings;

    private const string MenuName = "Christmas Theme";

    private const string ResourcePath = nameof(Chrismas_theme) + ".Menu.example.bsml";

    public SettingsMenuManager(ChristmasSettingsMenu christmasSettingsMenu, BSMLSettings bsmlSettings)
    {
        this.christmasSettingsMenu = christmasSettingsMenu;
        this.bsmlSettings = bsmlSettings;
    }

    public void Initialize()
    {
        bsmlSettings.AddSettingsMenu(MenuName, ResourcePath, christmasSettingsMenu);
    }

    public void Dispose()
    {
        bsmlSettings.RemoveSettingsMenu(christmasSettingsMenu);
    }
}
