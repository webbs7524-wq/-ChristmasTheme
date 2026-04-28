using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Chrismas_theme.Theme;

namespace Chrismas_theme.Patches;

[HarmonyPatch]
internal static class LightWithIdManagerPatches
{
    private static MethodBase? TargetMethod()
    {
        return AppDomain.CurrentDomain
            .GetAssemblies()
            .SelectMany(assembly =>
            {
                try
                {
                    return assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException exception)
                {
                    return exception.Types.Where(type => type != null)!;
                }
            })
            .FirstOrDefault(type => type?.Name == "LightWithIdManager")
            ?.GetMethod("SetColorForId", new[] { typeof(int), typeof(Color) });
    }

    private static void Prefix(ref Color color)
    {
        if (ChristmasThemeManager.Instance == null)
            return;

        if (SceneManager.GetActiveScene().name == "GameCore")
            return;

        if (!ChristmasThemeManager.Instance.IsWhiteEnvironmentEnabled)
            return;

        color = new Color(1.0f, 1.0f, 1.0f, color.a);
    }
}
