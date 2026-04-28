using System;
using HarmonyLib;
using UnityEngine;
using Chrismas_theme.Theme;

namespace Chrismas_theme.Patches;

[HarmonyPatch(typeof(SongPreviewPlayer), "OnEnable")]
internal static class SongPreviewPlayerOnEnablePatches
{
    private static void Postfix(SongPreviewPlayer __instance)
    {
        ChristmasThemeManager.Instance?.HandleSongPreviewPlayerEnabled(__instance);
    }
}

[HarmonyPatch(typeof(SongPreviewPlayer), "CrossfadeTo", typeof(AudioClip), typeof(float), typeof(float), typeof(float), typeof(Action))]
internal static class SongPreviewPlayerCrossfadeToFiveArgsPatches
{
    private static void Prefix(SongPreviewPlayer __instance, AudioClip audioClip)
    {
        ChristmasThemeManager.Instance?.HandleSongPreviewTransition(__instance, audioClip);
    }
}

[HarmonyPatch(typeof(SongPreviewPlayer), "CrossfadeTo", typeof(AudioClip), typeof(float), typeof(float), typeof(float), typeof(bool), typeof(Action))]
internal static class SongPreviewPlayerCrossfadeToSixArgsPatches
{
    private static void Prefix(SongPreviewPlayer __instance, AudioClip audioClip)
    {
        ChristmasThemeManager.Instance?.HandleSongPreviewTransition(__instance, audioClip);
    }
}
