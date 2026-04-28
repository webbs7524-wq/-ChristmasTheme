using HarmonyLib;
using Chrismas_theme.Theme;

namespace Chrismas_theme.Patches;

[HarmonyPatch(typeof(MainMenuViewController), "DidActivate")]
internal static class MainMenuViewControllerPatches
{
    private static void Postfix(bool firstActivation)
    {
        if (firstActivation)
            ChristmasThemeManager.Instance?.QueueMenuRefresh();
    }
}

[HarmonyPatch(typeof(FlickeringNeonSign), "Start")]
internal static class FlickeringNeonSignPatches
{
    private static void Postfix()
    {
        ChristmasThemeManager.Instance?.QueueMenuRefresh();
    }
}
