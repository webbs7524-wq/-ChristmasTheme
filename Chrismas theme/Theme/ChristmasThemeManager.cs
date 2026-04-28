using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using IPA.Utilities;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;
using Zenject;
using Object = UnityEngine.Object;

namespace Chrismas_theme.Theme;

internal sealed class ChristmasThemeManager : IInitializable, IDisposable
{
    private const int SnowCollisionLayer = 2;
    private const float ImpactDeduplicationDistanceSqr = 0.05f * 0.05f;
    private const float ImpactDeduplicationWindowSeconds = 0.05f;

    private static readonly AccessTools.FieldRef<SongPreviewPlayer, AudioClip> DefaultAudioClipAccessor =
        AccessTools.FieldRefAccess<SongPreviewPlayer, AudioClip>("_defaultAudioClip");

    private static readonly string[] MenuTrackFileNames =
    {
        "carolofthebells.ogg",
        "christmasspirit.ogg",
        "deckthehalls.ogg",
        "jinglebells.ogg"
    };

    private static readonly Vector3[] SnowPilePositions =
    {
        new(-5.5f, -1.3f, 16.1f),
        new(16.4f, -1.3f, 0.0f),
        new(6.5f, -1.3f, 16.4f),
        new(15.9f, -1.0f, 10.8f),
        new(-18.3f, -0.8f, -11.4f),
        new(-9.0f, -1.7f, -7.7f),
        new(-18.1f, -1.3f, 2.7f),
        new(-2.5f, -1.3f, -14.2f),
        new(-15.7f, -1.3f, 12.0f),
        new(10.0f, -1.3f, -10.5f),
        new(-15.1f, -1.3f, 26.5f),
        new(25.4f, -0.9f, -15.5f),
        new(7.0f, -1.3f, 29.5f),
        new(29.9f, -1.3f, 19.2f),
        new(34.4f, -1.3f, 0.5f),
        new(-34.3f, -0.9f, 16.6f),
        new(-36.0f, -1.3f, -6.0f),
        new(-15.2f, -1.3f, -25.3f),
        new(7.9f, -1.3f, -30.2f),
        new(-25.8f, -0.7f, 7.0f)
    };

    private static readonly Vector3[] SnowPileScales =
    {
        new(10.0f, 2.0f, 10.0f),
        new(10.0f, 2.0f, 10.0f),
        new(10.0f, 2.0f, 10.0f),
        new(10.0f, 2.0f, 10.0f),
        new(10.0f, 2.0f, 10.0f),
        new(10.0f, 2.0f, 10.0f),
        new(10.0f, 2.0f, 10.0f),
        new(10.0f, 2.0f, 10.0f),
        new(10.0f, 2.0f, 10.0f),
        new(10.0f, 2.0f, 10.0f),
        new(14.7f, 3.0f, 14.7f),
        new(14.7f, 3.7f, 14.7f),
        new(14.7f, 3.0f, 14.7f),
        new(14.7f, 3.0f, 14.7f),
        new(14.7f, 3.0f, 14.7f),
        new(14.7f, 3.7f, 14.7f),
        new(14.7f, 3.0f, 14.7f),
        new(14.7f, 3.0f, 14.7f),
        new(14.7f, 3.0f, 14.7f),
        new(10.0f, 2.0f, 10.0f)
    };

    private readonly PluginConfig pluginConfig;
    private readonly Harmony harmony = new("Chrismas_theme");
    private readonly Dictionary<Component, Color> originalGlowColors = new();
    private readonly Dictionary<Light, Color> originalLightColors = new();
    private readonly Dictionary<string, AudioClip> cachedMenuClips = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<SongPreviewPlayer, AudioClip> originalDefaultClips = new();
    private readonly List<Material> runtimeMaterials = new();
    private readonly List<GameObject> runtimeCollisionObjects = new();
    private readonly List<RecentImpactMarker> recentImpactMarkers = new();
    private readonly System.Random random = new();

    private ThemeCoroutineHost? coroutineHost;
    private Transform? currentEnvironment;
    private GameObject? themeRoot;
    private GameObject? dustTemplateObject;
    private GameObject? snowflakesObject;
    private GameObject? snowCollisionSubEmitterObject;
    private ParticleSystem? snowCollisionImpactParticles;
    private Sprite? logoSprite;
    private Texture2D? logoTexture;
    private Texture2D? snowflakeTexture;
    private bool refreshQueued;

    internal ChristmasThemeManager(PluginConfig pluginConfig)
    {
        this.pluginConfig = pluginConfig;
        Instance = this;
    }

    internal static ChristmasThemeManager? Instance { get; private set; }

    internal bool IsWhiteEnvironmentEnabled => pluginConfig.EnableWhiteEnvironment;

    public void Initialize()
    {
        EnsureCoroutineHost();
        EnsureMenuMusicFiles();
        harmony.PatchAll(Assembly.GetExecutingAssembly());
        Plugin.Log.Info("Christmas theme manager initialized.");
    }

    public void Dispose()
    {
        harmony.UnpatchSelf();
        RestoreOriginalMenuMusic();
        RestoreEnvironmentColors();
        CleanupMenuObjects();

        foreach (var clip in cachedMenuClips.Values)
            if (clip != null)
                Object.Destroy(clip);

        cachedMenuClips.Clear();
        originalDefaultClips.Clear();

        if (logoSprite != null)
            Object.Destroy(logoSprite);

        if (logoTexture != null)
            Object.Destroy(logoTexture);

        if (snowflakeTexture != null)
            Object.Destroy(snowflakeTexture);

        DestroyRuntimeMaterials();

        if (coroutineHost != null)
            Object.Destroy(coroutineHost.gameObject);

        if (ReferenceEquals(Instance, this))
            Instance = null;
    }

    internal void QueueMenuRefresh()
    {
        EnsureCoroutineHost();
        if (coroutineHost == null || refreshQueued)
            return;

        refreshQueued = true;
        coroutineHost.StartCoroutine(RefreshMenuThemeNextFrame());
    }

    internal void PrepareCustomMenuMusic(SongPreviewPlayer player, bool applyImmediately)
    {
        if (!pluginConfig.EnableMenuMusic || player == null)
            return;

        RememberOriginalDefaultClip(player);
        EnsureCoroutineHost();
        coroutineHost?.StartCoroutine(LoadAndAssignRandomMenuClip(player, applyImmediately));
    }

    internal void HandleSongPreviewPlayerEnabled(SongPreviewPlayer player)
    {
        if (!pluginConfig.EnableMenuMusic || player == null)
            return;

        var defaultClip = GetDefaultClip(player);
        if (defaultClip != null && IsCustomMenuClip(defaultClip))
            return;

        PrepareCustomMenuMusic(player, true);
    }

    internal void HandleSongPreviewTransition(SongPreviewPlayer player, AudioClip nextClip)
    {
        if (!pluginConfig.EnableMenuMusic || player == null)
            return;

        RememberOriginalDefaultClip(player);

        var defaultClip = GetDefaultClip(player);
        if (defaultClip != null && nextClip != null && defaultClip != nextClip)
            PrepareCustomMenuMusic(player, false);
    }

    internal void RefreshMenuMusicPreview(bool applyImmediately)
    {
        if (!pluginConfig.EnableMenuMusic)
            return;

        var player = Resources.FindObjectsOfTypeAll<SongPreviewPlayer>().FirstOrDefault();
        if (player != null)
            PrepareCustomMenuMusic(player, applyImmediately);
    }

    internal void RestoreOriginalMenuMusic()
    {
        var stalePlayers = new List<SongPreviewPlayer>();

        foreach (var entry in originalDefaultClips)
        {
            if (entry.Key == null)
            {
                stalePlayers.Add(entry.Key!);
                continue;
            }

            DefaultAudioClipAccessor(entry.Key) = entry.Value;
            entry.Key.CrossfadeToNewDefault(entry.Value);
        }

        foreach (var stalePlayer in stalePlayers)
            originalDefaultClips.Remove(stalePlayer);
    }

    private IEnumerator RefreshMenuThemeNextFrame()
    {
        yield return null;
        refreshQueued = false;
        ApplyMenuTheme();
    }

    private void ApplyMenuTheme()
    {
        CleanupMenuObjects();
        RestoreEnvironmentColors();

        var environmentObject = FindMenuEnvironment();
        if (environmentObject == null)
        {
            Plugin.Log.Warn("Could not find a menu environment to apply the Christmas theme.");
            return;
        }

        var environment = environmentObject.transform;
        themeRoot = new GameObject("ChristmasThemeRoot");
        themeRoot.transform.SetParent(environment, false);

        Plugin.Log.Info($"Applying Christmas theme to '{environment.name}'.");

        if (pluginConfig.EnableWhiteEnvironment)
            ApplyWhiteEnvironment(environment);

        if (pluginConfig.EnableCustomLogo)
            ApplyCustomLogo();

        if (pluginConfig.EnableSnowPiles)
            CreateSnowPiles();

        if (pluginConfig.EnableSnowflakes)
            CreateSnowflakes();

        currentEnvironment = environment;
    }

    private void CleanupMenuObjects()
    {
        RestoreOriginalLogo();

        if (dustTemplateObject != null)
            dustTemplateObject.SetActive(true);

        if (snowflakesObject != null)
        {
            Object.Destroy(snowflakesObject);
            snowflakesObject = null;
        }

        if (snowCollisionSubEmitterObject != null)
        {
            Object.Destroy(snowCollisionSubEmitterObject);
            snowCollisionSubEmitterObject = null;
        }

        snowCollisionImpactParticles = null;

        foreach (var collisionObject in runtimeCollisionObjects)
            if (collisionObject != null)
                Object.Destroy(collisionObject);

        runtimeCollisionObjects.Clear();
        recentImpactMarkers.Clear();

        if (themeRoot != null)
        {
            Object.Destroy(themeRoot);
            themeRoot = null;
        }

        DestroyRuntimeMaterials();
    }

    private void ApplyWhiteEnvironment(Transform environment)
    {
        if (currentEnvironment != environment)
        {
            originalLightColors.Clear();
            originalGlowColors.Clear();
            currentEnvironment = environment;
        }

        foreach (var light in environment.GetComponentsInChildren<Light>(true))
        {
            if (!originalLightColors.ContainsKey(light))
                originalLightColors.Add(light, light.color);

            light.color = Color.white;
        }

        foreach (var component in FindEnvironmentColorComponents(environment))
        {
            if (!originalGlowColors.ContainsKey(component) && TryGetComponentColor(component, out var originalColor))
                originalGlowColors.Add(component, originalColor);

            if (TryGetComponentColor(component, out var currentColor))
                TrySetComponentColor(component, new Color(1.0f, 1.0f, 1.0f, currentColor.a));
        }
    }

    private void RestoreEnvironmentColors()
    {
        foreach (var light in originalLightColors)
            if (light.Key != null)
                light.Key.color = light.Value;

        foreach (var component in originalGlowColors)
            if (component.Key != null)
                TrySetComponentColor(component.Key, component.Value);
    }

    private void ApplyCustomLogo()
    {
        var saberLogo = FindObjectByName("SaberLogo");
        var batLogo = FindObjectByName("BatLogo");
        var flickeringE = FindObjectByName("EFlickering");
        var saberNeon = FindObjectByName("SaberNeon");
        var glowLines = FindObjectByName("GlowLines (1)");

        if (saberLogo != null)
            saberLogo.SetActive(false);

        if (batLogo != null)
            batLogo.SetActive(false);

        if (flickeringE != null)
            flickeringE.SetActive(false);

        SetNamedObjectColor(saberNeon, new Color(0.0f, 1.0f, 0.3f, 1.0f));

        var glowLinesRenderer = glowLines != null ? glowLines.GetComponent<SpriteRenderer>() : null;
        if (glowLinesRenderer != null)
            glowLinesRenderer.color = new Color(0.0f, 1.0f, 0.3f, 0.25f);

        if (themeRoot == null)
            return;

        var christmasLogo = GameObject.CreatePrimitive(PrimitiveType.Quad);
        christmasLogo.name = "ChristmasLogo";
        christmasLogo.transform.SetParent(themeRoot.transform, false);
        christmasLogo.transform.position = new Vector3(0.0f, 16.6f, 26.1f);
        christmasLogo.transform.rotation = Quaternion.identity;

        var logoAspect = (float)GetLogoSprite().texture.width / GetLogoSprite().texture.height;
        const float logoWidth = 18.0f;
        christmasLogo.transform.localScale = new Vector3(logoWidth, logoWidth / logoAspect, 1.0f);

        var logoCollider = christmasLogo.GetComponent<Collider>();
        if (logoCollider != null)
            Object.Destroy(logoCollider);

        var logoRenderer = christmasLogo.GetComponent<MeshRenderer>();
        if (logoRenderer != null)
        {
            logoRenderer.sharedMaterial = CreateTransparentMaterial(logoTexture ?? GetLogoSprite().texture);
            logoRenderer.shadowCastingMode = ShadowCastingMode.Off;
            logoRenderer.receiveShadows = false;
            logoRenderer.lightProbeUsage = LightProbeUsage.Off;
            logoRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
    }

    private void RestoreOriginalLogo()
    {
        var saberLogo = FindObjectByName("SaberLogo");
        var batLogo = FindObjectByName("BatLogo");
        var flickeringE = FindObjectByName("EFlickering");
        var saberNeon = FindObjectByName("SaberNeon");
        var glowLines = FindObjectByName("GlowLines (1)");

        if (saberLogo != null)
            saberLogo.SetActive(true);

        if (batLogo != null)
            batLogo.SetActive(true);

        if (flickeringE != null)
            flickeringE.SetActive(true);

        SetNamedObjectColor(saberNeon, new Color(0.0f, 0.682f, 1.0f, 1.0f));

        var glowLinesRenderer = glowLines != null ? glowLines.GetComponent<SpriteRenderer>() : null;
        if (glowLinesRenderer != null)
            glowLinesRenderer.color = new Color(0.0f, 0.753f, 1.0f, 0.251f);
    }

    private void CreateSnowPiles()
    {
        if (themeRoot == null)
            return;

        var noteRenderer = FindObjectByName("Note")?.GetComponentInChildren<Renderer>(true);

        for (var i = 0; i < SnowPilePositions.Length; i++)
        {
            var pile = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            pile.name = $"SnowPile{i}";
            pile.transform.SetParent(themeRoot.transform, false);
            pile.transform.position = SnowPilePositions[i] / 2.0f;
            pile.transform.localScale = SnowPileScales[i];

            var collider = pile.GetComponent<Collider>();
            if (collider != null)
                Object.Destroy(collider);

            var renderer = pile.GetComponent<MeshRenderer>();
            if (renderer == null)
                continue;

            renderer.sharedMaterial = CreateSnowMaterial(noteRenderer);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

            if (renderer.sharedMaterial.HasProperty("_Glossiness"))
                renderer.sharedMaterial.SetFloat("_Glossiness", 0.0f);

            if (renderer.sharedMaterial.HasProperty("_Metallic"))
                renderer.sharedMaterial.SetFloat("_Metallic", 0.0f);
        }
    }

    private void CreateSnowflakes()
    {
        if (themeRoot == null)
            return;

        var dustParticles = Resources.FindObjectsOfTypeAll<ParticleSystem>().FirstOrDefault(particle => particle.name == "DustPS");
        if (dustParticles == null)
        {
            Plugin.Log.Warn("Could not find DustPS; snowflakes were not created.");
            return;
        }

        dustTemplateObject = dustParticles.gameObject;
        dustTemplateObject.SetActive(false);

        snowflakesObject = Object.Instantiate(dustTemplateObject);
        snowflakesObject.name = "SnowflakePS";
        snowflakesObject.SetActive(true);
        snowflakesObject.transform.SetParent(themeRoot.transform, true);
        snowflakesObject.transform.position = new Vector3(0.0f, 7.0f, 0.0f);
        snowflakesObject.transform.rotation = Quaternion.identity;

        var snowflakes = snowflakesObject.GetComponent<ParticleSystem>();
        var particleRenderer = snowflakesObject.GetComponent<ParticleSystemRenderer>();
        if (snowflakes == null || particleRenderer == null)
            return;

        var dustRenderer = dustTemplateObject.GetComponent<ParticleSystemRenderer>();

        var main = snowflakes.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = 10.0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.18f);
        main.maxParticles = 100000;
        main.gravityModifier = 0.1f;
        main.startColor = Color.white;

        var emission = snowflakes.emission;
        emission.enabled = true;
        emission.rateOverTime = 333.0f;

        var shape = snowflakes.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.position = Vector3.zero;
        shape.rotation = Vector3.zero;
        shape.scale = new Vector3(20.0f, 1.0f, 20.0f);

        var collision = snowflakes.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.mode = ParticleSystemCollisionMode.Collision3D;
        collision.collidesWith = 1 << SnowCollisionLayer;
        collision.enableDynamicColliders = true;
        collision.dampen = 0.08f;
        collision.bounce = 0.0f;
        collision.lifetimeLoss = 1.0f;
        collision.radiusScale = 0.25f;
        collision.quality = ParticleSystemCollisionQuality.High;
        collision.sendCollisionMessages = true;

        particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        particleRenderer.alignment = ParticleSystemRenderSpace.View;
        particleRenderer.maxParticleSize = 0.4f;
        particleRenderer.sharedMaterial = CreateParticleMaterial(dustRenderer != null ? dustRenderer.sharedMaterial : null, GetSnowflakeTexture(), Color.white);

        var textureSheet = snowflakes.textureSheetAnimation;
        textureSheet.enabled = true;
        textureSheet.mode = ParticleSystemAnimationMode.Grid;
        textureSheet.numTilesX = 5;
        textureSheet.numTilesY = 1;
        textureSheet.frameOverTime = new ParticleSystem.MinMaxCurve(0.0f, 5.0f);
        textureSheet.startFrame = new ParticleSystem.MinMaxCurve(0.0f, 5.0f);
        textureSheet.cycleCount = 0;

        var velocity = snowflakes.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.y = new ParticleSystem.MinMaxCurve(-0.45f, -0.9f);
        velocity.x = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
        velocity.z = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);

        CreateSnowCollisionImpactParticles();
        CreateEnvironmentFloorColliders();

        var collisionRelay = snowflakesObject.GetComponent<SnowflakeCollisionEffectRelay>();
        if (collisionRelay == null)
            collisionRelay = snowflakesObject.AddComponent<SnowflakeCollisionEffectRelay>();

        collisionRelay.Initialize(snowflakes);

        Plugin.Log.Info("Created snowflake particle system.");

        snowflakes.Play(true);
    }

    private IEnumerator LoadAndAssignRandomMenuClip(SongPreviewPlayer player, bool applyImmediately)
    {
        EnsureMenuMusicFiles();

        var availableTracks = MenuTrackFileNames
            .Select(fileName => Path.Combine(GetMenuMusicDirectory(), fileName))
            .Where(File.Exists)
            .ToArray();

        if (availableTracks.Length == 0)
            yield break;

        var selectedPath = availableTracks[random.Next(availableTracks.Length)];
        var selectedUrl = $"file:///{selectedPath.Replace('\\', '/')}";

        if (!cachedMenuClips.TryGetValue(selectedPath, out var clip) || clip == null)
        {
            using (var request = UnityWebRequestMultimedia.GetAudioClip(selectedUrl, AudioType.OGGVORBIS))
            {
                yield return request.SendWebRequest();

                if (request.result != UnityWebRequest.Result.Success)
                {
                    Plugin.Log.Warn($"Failed to load menu track '{selectedPath}': {request.error}");
                    yield break;
                }

                clip = DownloadHandlerAudioClip.GetContent(request);
                clip.name = Path.GetFileNameWithoutExtension(selectedPath);
                cachedMenuClips[selectedPath] = clip;
            }
        }

        if (player == null || clip == null)
            yield break;

        if (!pluginConfig.EnableMenuMusic)
            yield break;

        DefaultAudioClipAccessor(player) = clip;
        if (applyImmediately)
            player.CrossfadeToNewDefault(clip);
    }

    private void RememberOriginalDefaultClip(SongPreviewPlayer player)
    {
        var currentDefaultClip = GetDefaultClip(player);
        if (currentDefaultClip == null || IsCustomMenuClip(currentDefaultClip))
            return;

        originalDefaultClips[player] = currentDefaultClip;
    }

    private AudioClip? GetDefaultClip(SongPreviewPlayer player)
    {
        return player == null ? null : DefaultAudioClipAccessor(player);
    }

    private bool IsCustomMenuClip(AudioClip clip)
    {
        return cachedMenuClips.Values.Contains(clip);
    }

    private void EnsureCoroutineHost()
    {
        if (coroutineHost != null)
            return;

        var hostObject = new GameObject("ChristmasThemeCoroutineHost");
        Object.DontDestroyOnLoad(hostObject);
        coroutineHost = hostObject.AddComponent<ThemeCoroutineHost>();
    }

    private void EnsureMenuMusicFiles()
    {
        var outputDirectory = GetMenuMusicDirectory();
        Directory.CreateDirectory(outputDirectory);

        foreach (var fileName in MenuTrackFileNames)
        {
            var outputPath = Path.Combine(outputDirectory, fileName);
            if (File.Exists(outputPath))
                continue;

            var fileBytes = ReadEmbeddedAssetBytes(Path.Combine("Assets", "Audio", fileName));
            File.WriteAllBytes(outputPath, fileBytes);
        }
    }

    private string GetMenuMusicDirectory()
    {
        return Path.Combine(UnityGame.UserDataPath, "Chrismas_theme", "Audio");
    }

    private Sprite GetLogoSprite()
    {
        if (logoSprite != null)
            return logoSprite;

        logoTexture = LoadTexture("Assets/Textures/logo.png");
        logoSprite = Sprite.Create(
            logoTexture,
            new Rect(0.0f, 0.0f, logoTexture.width, logoTexture.height),
            new Vector2(0.5f, 0.5f),
            100.0f);

        return logoSprite;
    }

    private Texture2D GetSnowflakeTexture()
    {
        snowflakeTexture ??= LoadTexture("Assets/Textures/snowflakes.png");
        return snowflakeTexture;
    }

    private static Texture2D LoadTexture(string relativePath)
    {
        var texture = new Texture2D(2, 2, TextureFormat.ARGB32, false);
        ImageConversion.LoadImage(texture, ReadEmbeddedAssetBytes(relativePath));
        texture.wrapMode = TextureWrapMode.Clamp;
        return texture;
    }

    private static byte[] ReadEmbeddedAssetBytes(string relativePath)
    {
        var resourceSuffix = relativePath.Replace('\\', '.').Replace('/', '.');
        var assembly = Assembly.GetExecutingAssembly();
        var resourceName = assembly.GetManifestResourceNames()
            .FirstOrDefault(name => name.EndsWith(resourceSuffix, StringComparison.OrdinalIgnoreCase));

        if (resourceName == null)
            throw new FileNotFoundException($"Embedded asset '{relativePath}' was not found.");

        using var stream = assembly.GetManifestResourceStream(resourceName);
        if (stream == null)
            throw new InvalidOperationException($"Failed to open embedded asset '{resourceName}'.");

        using var memoryStream = new MemoryStream();
        stream.CopyTo(memoryStream);
        return memoryStream.ToArray();
    }

    private static IEnumerable<Component> FindEnvironmentColorComponents(Transform environment)
    {
        return environment
            .GetComponentsInChildren<Component>(true)
            .Where(component =>
            {
                var typeName = component.GetType().Name;
                return typeName.Contains("TubeBloomPrePassLight", StringComparison.Ordinal)
                    || typeName.Contains("SetTubeBloomPrePassLightColor", StringComparison.Ordinal)
                    || typeName.Contains("LightWithId", StringComparison.Ordinal);
            });
    }

    private static GameObject? FindMenuEnvironment()
    {
        var exactMatch = FindObjectByName("DefaultMenuEnvironment");
        if (exactMatch != null)
            return exactMatch;

        var partialMatch = Resources.FindObjectsOfTypeAll<Transform>()
            .FirstOrDefault(transform =>
                transform.gameObject.scene.IsValid()
                && transform.name.Contains("MenuEnvironment", StringComparison.OrdinalIgnoreCase));

        return partialMatch?.gameObject;
    }

    private static GameObject? FindObjectByName(string objectName)
    {
        var directMatch = GameObject.Find(objectName);
        if (directMatch != null)
            return directMatch;

        return Resources.FindObjectsOfTypeAll<Transform>()
            .FirstOrDefault(transform => transform.name == objectName)?
            .gameObject;
    }

    private static void SetNamedObjectColor(GameObject? gameObject, Color color)
    {
        if (gameObject == null)
            return;

        foreach (var component in gameObject.GetComponentsInChildren<Component>(true))
            if (TrySetComponentColor(component, color))
                return;
    }

    private static bool TryGetComponentColor(Component component, out Color color)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        var property = component.GetType().GetProperty("color", flags);
        if (property?.CanRead == true && property.PropertyType == typeof(Color))
        {
            color = (Color)property.GetValue(component, null)!;
            return true;
        }

        var field = component.GetType().GetField("color", flags) ?? component.GetType().GetField("_color", flags);
        if (field != null && field.FieldType == typeof(Color))
        {
            color = (Color)field.GetValue(component)!;
            return true;
        }

        color = default;
        return false;
    }

    private static bool TrySetComponentColor(Component component, Color color)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        var property = component.GetType().GetProperty("color", flags);
        if (property?.CanWrite == true && property.PropertyType == typeof(Color))
        {
            property.SetValue(component, color, null);
            return true;
        }

        var field = component.GetType().GetField("color", flags) ?? component.GetType().GetField("_color", flags);
        if (field != null && field.FieldType == typeof(Color))
        {
            field.SetValue(component, color);
            return true;
        }

        return false;
    }

    private Material CreateSnowMaterial(Renderer? noteRenderer)
    {
        if (noteRenderer?.sharedMaterial != null)
        {
            var clonedMaterial = new Material(noteRenderer.sharedMaterial);
            runtimeMaterials.Add(clonedMaterial);

            if (clonedMaterial.HasProperty("_Color"))
                clonedMaterial.SetColor("_Color", Color.white);

            if (clonedMaterial.HasProperty("_SimpleColor"))
                clonedMaterial.SetColor("_SimpleColor", Color.white);

            return clonedMaterial;
        }

        return CreateTransparentMaterial(null, Color.white);
    }

    private Material CreateTransparentMaterial(Texture? mainTexture, Color? tint = null)
    {
        var shader = Shader.Find("Unlit/Transparent")
            ?? Shader.Find("Sprites/Default")
            ?? Shader.Find("Particles/Standard Unlit")
            ?? Shader.Find("Standard");

        var material = new Material(shader);
        runtimeMaterials.Add(material);

        if (mainTexture != null)
            material.mainTexture = mainTexture;

        var color = tint ?? Color.white;

        if (material.HasProperty("_Color"))
            material.SetColor("_Color", color);

        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);

        if (material.HasProperty("_TintColor"))
            material.SetColor("_TintColor", color);

        return material;
    }

    private Material CreateParticleMaterial(Material? templateMaterial, Texture mainTexture, Color tint)
    {
        Material material;

        if (templateMaterial != null)
        {
            material = new Material(templateMaterial);
        }
        else
        {
            material = CreateTransparentMaterial(mainTexture, tint);
            return material;
        }

        runtimeMaterials.Add(material);
        material.mainTexture = mainTexture;

        if (material.HasProperty("_Color"))
            material.SetColor("_Color", tint);

        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", tint);

        if (material.HasProperty("_TintColor"))
            material.SetColor("_TintColor", tint);

        if (material.HasProperty("_MainTex"))
            material.SetTexture("_MainTex", mainTexture);

        if (material.HasProperty("_BaseMap"))
            material.SetTexture("_BaseMap", mainTexture);

        return material;
    }

    internal void EmitSnowCollisionEffects(List<ParticleCollisionEvent> collisionEvents, int collisionEventCount)
    {
        if (snowCollisionImpactParticles == null)
            return;

        var emitParams = new ParticleSystem.EmitParams();
        var currentTime = Time.unscaledTime;

        PruneRecentImpactMarkers(currentTime);

        for (var i = 0; i < collisionEventCount; i++)
        {
            var collisionEvent = collisionEvents[i];
            var normal = collisionEvent.normal.sqrMagnitude > 0.001f ? collisionEvent.normal.normalized : Vector3.up;
            var basePosition = collisionEvent.intersection + (normal * 0.02f);

            if (WasRecentlyEmitted(basePosition, currentTime))
                continue;

            recentImpactMarkers.Add(new RecentImpactMarker(basePosition, currentTime));

            emitParams.position = basePosition;
            emitParams.velocity = (normal * NextFloat(0.04f, 0.12f)) + new Vector3(
                NextFloat(-0.04f, 0.04f),
                NextFloat(0.02f, 0.06f),
                NextFloat(-0.04f, 0.04f));
            emitParams.startLifetime = NextFloat(0.55f, 0.9f);
            emitParams.startSize = NextFloat(0.12f, 0.18f);
            emitParams.startColor = new Color(0.35f, 0.7f, 1.0f, 0.95f);

            snowCollisionImpactParticles.Emit(emitParams, 1);
        }
    }

    private void CreateSnowCollisionImpactParticles()
    {
        if (themeRoot == null)
            return;

        snowCollisionSubEmitterObject = new GameObject("SnowCollisionSubEmitter");
        snowCollisionSubEmitterObject.transform.SetParent(themeRoot.transform, false);

        snowCollisionImpactParticles = snowCollisionSubEmitterObject.AddComponent<ParticleSystem>();
        var subRenderer = snowCollisionSubEmitterObject.GetComponent<ParticleSystemRenderer>();

        var main = snowCollisionImpactParticles.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.duration = 1.0f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, 0.08f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
        main.startColor = new Color(0.35f, 0.7f, 1.0f, 0.95f);
        main.maxParticles = 2000;

        var emission = snowCollisionImpactParticles.emission;
        emission.enabled = false;

        var shape = snowCollisionImpactParticles.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.01f;

        var colorOverLifetime = snowCollisionImpactParticles.colorOverLifetime;
        colorOverLifetime.enabled = true;

        var gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.35f, 0.7f, 1.0f), 0.0f),
                new GradientColorKey(new Color(0.2f, 0.45f, 0.95f), 1.0f)
            },
            new[]
            {
                new GradientAlphaKey(0.95f, 0.0f),
                new GradientAlphaKey(0.25f, 0.65f),
                new GradientAlphaKey(0.0f, 1.0f)
            });
        colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);

        var sizeOverLifetime = snowCollisionImpactParticles.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1.0f, AnimationCurve.EaseInOut(0.0f, 1.0f, 1.0f, 0.4f));

        if (subRenderer != null)
        {
            subRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            subRenderer.alignment = ParticleSystemRenderSpace.View;
            subRenderer.sharedMaterial = CreateTransparentMaterial(GetSnowflakeTexture(), new Color(0.35f, 0.7f, 1.0f, 0.95f));
        }

        var textureSheet = snowCollisionImpactParticles.textureSheetAnimation;
        textureSheet.enabled = true;
        textureSheet.mode = ParticleSystemAnimationMode.Grid;
        textureSheet.numTilesX = 5;
        textureSheet.numTilesY = 1;
        textureSheet.frameOverTime = new ParticleSystem.MinMaxCurve(0.0f);
        textureSheet.startFrame = new ParticleSystem.MinMaxCurve(0.0f, 5.0f);
        textureSheet.cycleCount = 0;

        snowCollisionImpactParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private void CreateEnvironmentFloorColliders()
    {
        if (themeRoot == null)
            return;

        var environment = themeRoot.transform.parent;
        if (environment == null)
            return;

        var createdColliderCount = 0;

        foreach (var renderer in environment.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!IsMenuFloorCandidate(renderer))
                continue;

            var meshFilter = renderer.GetComponent<MeshFilter>();
            if (meshFilter?.sharedMesh == null)
                continue;

            var collisionObject = new GameObject($"SnowFloorCollision_{renderer.name}");
            collisionObject.transform.SetParent(renderer.transform, false);
            collisionObject.layer = SnowCollisionLayer;

            var meshCollider = collisionObject.AddComponent<MeshCollider>();
            meshCollider.sharedMesh = meshFilter.sharedMesh;

            runtimeCollisionObjects.Add(collisionObject);
            createdColliderCount++;
        }

        if (createdColliderCount == 0)
            Plugin.Log.Warn("Could not find menu floor renderers for snow collisions.");
        else
            Plugin.Log.Info($"Created {createdColliderCount} menu floor collision proxies.");
    }

    private bool IsMenuFloorCandidate(MeshRenderer renderer)
    {
        if (themeRoot != null && renderer.transform.IsChildOf(themeRoot.transform))
            return false;

        var bounds = renderer.bounds;
        if (bounds.size.x < 3.0f && bounds.size.z < 3.0f)
            return false;

        if (bounds.size.y > 3.5f)
            return false;

        if (bounds.max.y < -3.0f || bounds.min.y > 2.0f)
            return false;

        var name = renderer.name;
        if (name.Contains("floor", StringComparison.OrdinalIgnoreCase)
            || name.Contains("ground", StringComparison.OrdinalIgnoreCase)
            || name.Contains("platform", StringComparison.OrdinalIgnoreCase)
            || name.Contains("construction", StringComparison.OrdinalIgnoreCase))
            return true;

        return bounds.size.x >= 6.0f || bounds.size.z >= 6.0f;
    }

    private float NextFloat(float min, float max)
    {
        return (float)(min + (random.NextDouble() * (max - min)));
    }

    private void PruneRecentImpactMarkers(float currentTime)
    {
        for (var i = recentImpactMarkers.Count - 1; i >= 0; i--)
            if (currentTime - recentImpactMarkers[i].Time > ImpactDeduplicationWindowSeconds)
                recentImpactMarkers.RemoveAt(i);
    }

    private bool WasRecentlyEmitted(Vector3 position, float currentTime)
    {
        foreach (var marker in recentImpactMarkers)
        {
            if (currentTime - marker.Time > ImpactDeduplicationWindowSeconds)
                continue;

            if ((marker.Position - position).sqrMagnitude <= ImpactDeduplicationDistanceSqr)
                return true;
        }

        return false;
    }

    private readonly struct RecentImpactMarker
    {
        internal RecentImpactMarker(Vector3 position, float time)
        {
            Position = position;
            Time = time;
        }

        internal Vector3 Position { get; }

        internal float Time { get; }
    }

    private void DestroyRuntimeMaterials()
    {
        foreach (var material in runtimeMaterials)
            if (material != null)
                Object.Destroy(material);

        runtimeMaterials.Clear();
    }
}
