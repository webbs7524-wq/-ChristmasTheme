using BeatSaberMarkupLanguage.Attributes;
using TMPro;
using UnityEngine.UI;
using Chrismas_theme.Theme;

namespace Chrismas_theme.Menu;

internal class ChristmasSettingsMenu
{
    private readonly PluginConfig pluginConfig;
    private readonly ChristmasThemeManager themeManager;

    [UIComponent("logo-button")] private readonly Button logoButton = null!;
    [UIComponent("music-button")] private readonly Button musicButton = null!;
    [UIComponent("snowflakes-button")] private readonly Button snowflakesButton = null!;
    [UIComponent("snow-piles-button")] private readonly Button snowPilesButton = null!;
    [UIComponent("white-env-button")] private readonly Button whiteEnvironmentButton = null!;
    [UIComponent("status-text")] private readonly TextMeshProUGUI statusText = null!;

    public ChristmasSettingsMenu(PluginConfig pluginConfig, ChristmasThemeManager themeManager)
    {
        this.pluginConfig = pluginConfig;
        this.themeManager = themeManager;
    }

    [UIAction("#post-parse")]
    private void PostParse()
    {
        RefreshLabels();
        SetStatus("Theme options ready.");
    }

    [UIAction("toggle-custom-logo")]
    private void ToggleCustomLogo()
    {
        pluginConfig.EnableCustomLogo = !pluginConfig.EnableCustomLogo;
        themeManager.QueueMenuRefresh();
        RefreshLabels();
        SetStatus($"Custom logo {(pluginConfig.EnableCustomLogo ? "enabled" : "disabled")}.");
    }

    [UIAction("toggle-menu-music")]
    private void ToggleMenuMusic()
    {
        pluginConfig.EnableMenuMusic = !pluginConfig.EnableMenuMusic;

        if (pluginConfig.EnableMenuMusic)
            themeManager.RefreshMenuMusicPreview(true);
        else
            themeManager.RestoreOriginalMenuMusic();

        RefreshLabels();
        SetStatus($"Menu music {(pluginConfig.EnableMenuMusic ? "enabled" : "disabled")}.");
    }

    [UIAction("toggle-snowflakes")]
    private void ToggleSnowflakes()
    {
        pluginConfig.EnableSnowflakes = !pluginConfig.EnableSnowflakes;
        themeManager.QueueMenuRefresh();
        RefreshLabels();
        SetStatus($"Snowflakes {(pluginConfig.EnableSnowflakes ? "enabled" : "disabled")}.");
    }

    [UIAction("toggle-snow-piles")]
    private void ToggleSnowPiles()
    {
        pluginConfig.EnableSnowPiles = !pluginConfig.EnableSnowPiles;
        themeManager.QueueMenuRefresh();
        RefreshLabels();
        SetStatus($"Snow piles {(pluginConfig.EnableSnowPiles ? "enabled" : "disabled")}.");
    }

    [UIAction("toggle-white-environment")]
    private void ToggleWhiteEnvironment()
    {
        pluginConfig.EnableWhiteEnvironment = !pluginConfig.EnableWhiteEnvironment;
        themeManager.QueueMenuRefresh();
        RefreshLabels();
        SetStatus($"White environment {(pluginConfig.EnableWhiteEnvironment ? "enabled" : "disabled")}.");
    }

    [UIAction("refresh-theme")]
    private void RefreshTheme()
    {
        themeManager.QueueMenuRefresh();

        if (pluginConfig.EnableMenuMusic)
            themeManager.RefreshMenuMusicPreview(true);
        else
            themeManager.RestoreOriginalMenuMusic();

        SetStatus("Theme refresh queued.");
    }

    private void RefreshLabels()
    {
        UpdateButtonText(logoButton, $"Custom Logo: {FormatState(pluginConfig.EnableCustomLogo)}");
        UpdateButtonText(musicButton, $"Menu Music: {FormatState(pluginConfig.EnableMenuMusic)}");
        UpdateButtonText(snowflakesButton, $"Snowflakes: {FormatState(pluginConfig.EnableSnowflakes)}");
        UpdateButtonText(snowPilesButton, $"Snow Piles: {FormatState(pluginConfig.EnableSnowPiles)}");
        UpdateButtonText(whiteEnvironmentButton, $"White Environment: {FormatState(pluginConfig.EnableWhiteEnvironment)}");
    }

    private void SetStatus(string message)
    {
        statusText.text = message;
    }

    private static void UpdateButtonText(Button button, string text)
    {
        var label = button.GetComponentInChildren<TextMeshProUGUI>();
        if (label != null)
            label.text = text;
    }

    private static string FormatState(bool enabled) => enabled ? "On" : "Off";
}
