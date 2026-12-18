using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

// 一键打包 Android APK（1F–8F 全楼层室内导航，ARM64 IL2CPP + C++ libnavcore.so）
public static class AndroidBuild
{
    const string EntryScene = "Assets/Scenes/Floor12345678.unity";
    const string OutputPath = "Builds/Navi E.apk";
    const string AndroidPackage = "com.stu.roadtoleson";
    const string AppDisplayName = "Navi E";
    const string NativeLibAssetPath = "Assets/Plugins/Android/arm64-v8a/libnavcore.so";
    const string PanelSettingsPath = "Assets/Resources/UI/NavPanelSettings.asset";
    const string PanelTextSettingsPath = "Assets/Resources/UI/NavPanelTextSettings.asset";
    const string ThemePath = "Assets/Resources/UI/NavHudTheme.tss";
    const string AppIconAssetPath = "Assets/Branding/AppIcon.png";

    static readonly string[] RequiredShaders =
    {
        "Custom/NavArchWall",
        "Custom/NavArchFloor",
        "Custom/NavRouteRibbon",
        "Custom/NavMarkerPin",
        "Custom/NavSpriteOverlay",
        "Unlit/Transparent",
        "Sprites/Default",
        "Standard",
    };

    [MenuItem("Nav/Build Android APK")]
    public static void BuildApk()
    {
        if (!File.Exists(EntryScene))
        {
            Debug.LogError("ANDROID_BUILD_FAIL missing entry scene: " + EntryScene);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }

        BuildScenesSetup.Register();
        EnsureAlwaysIncludedShaders();
        EnsureUiPanelSettingsAsset();
        EnsureAppIconConfigured();
        EnsureNativePluginConfigured();

        PlayerSettings.productName = AppDisplayName;
        PlayerSettings.companyName = "STU";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, AndroidPackage);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;

        // 支持竖屏 + 横屏自动旋转，非全屏隐藏状态栏，适配刘海屏安全区
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToPortrait = true;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.Android.renderOutsideSafeArea = true;
        PlayerSettings.statusBarHidden = false;

        AssetDatabase.SaveAssets();
        Directory.CreateDirectory("Builds");

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = new[] { EntryScene },
            locationPathName = OutputPath,
            target = BuildTarget.Android,
            options = BuildOptions.None,
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        Debug.Log("ANDROID_BUILD result=" + summary.result +
                  " errors=" + summary.totalErrors +
                  " warnings=" + summary.totalWarnings +
                  " size_mb=" + (summary.totalSize / 1024.0 / 1024.0).ToString("0.0") +
                  " time_s=" + summary.totalTime.TotalSeconds.ToString("0"));

        if (summary.result == BuildResult.Succeeded)
        {
            string fullPath = Path.GetFullPath(OutputPath);
            Debug.Log("ANDROID_BUILD_OK " + fullPath);
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
            else
            {
                EditorUtility.RevealInFinder(fullPath);
            }
        }
        else
        {
            Debug.LogError("ANDROID_BUILD_FAIL " + summary.result);
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(1);
            }
        }
    }

    public static void EnsureAlwaysIncludedShaders()
    {
        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
        if (assets == null || assets.Length == 0) return;

        SerializedObject so = new SerializedObject(assets[0]);
        SerializedProperty list = so.FindProperty("m_AlwaysIncludedShaders");
        if (list == null) return;

        bool changed = false;
        for (int i = 0; i < RequiredShaders.Length; ++i)
        {
            Shader shader = Shader.Find(RequiredShaders[i]);
            if (shader == null)
            {
                Debug.LogWarning("ANDROID_BUILD shader not found: " + RequiredShaders[i]);
                continue;
            }

            bool exists = false;
            for (int j = 0; j < list.arraySize; ++j)
            {
                if (list.GetArrayElementAtIndex(j).objectReferenceValue == shader)
                {
                    exists = true;
                    break;
                }
            }

            if (!exists)
            {
                int idx = list.arraySize;
                list.InsertArrayElementAtIndex(idx);
                list.GetArrayElementAtIndex(idx).objectReferenceValue = shader;
                changed = true;
            }
        }

        if (changed)
        {
            so.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log("ANDROID_BUILD updated AlwaysIncludedShaders for Android build.");
        }
    }

    [MenuItem("Nav/Prepare Android UI PanelSettings")]
    public static void EnsureUiPanelSettingsAsset()
    {
        Directory.CreateDirectory("Assets/Resources/UI");

        PanelTextSettings textSettings = AssetDatabase.LoadAssetAtPath<PanelTextSettings>(PanelTextSettingsPath);
        if (textSettings == null)
        {
            textSettings = ScriptableObject.CreateInstance<PanelTextSettings>();
            AssetDatabase.CreateAsset(textSettings, PanelTextSettingsPath);
        }

        PanelSettings ps = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
        bool created = false;
        if (ps == null)
        {
            ps = ScriptableObject.CreateInstance<PanelSettings>();
            created = true;
        }

        ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        ps.referenceResolution = new Vector2Int(1440, 900);
        ps.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
        ps.match = 0.5f;
        ps.sortingOrder = 10;
        ps.textSettings = textSettings;

        ThemeStyleSheet theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
        if (theme != null)
        {
            ps.themeStyleSheet = theme;
        }

        if (created)
        {
            AssetDatabase.CreateAsset(ps, PanelSettingsPath);
        }
        else
        {
            EditorUtility.SetDirty(ps);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("ANDROID_BUILD ensured PanelSettings asset: " + PanelSettingsPath);
    }

    static void EnsureNativePluginConfigured()
    {
        PluginImporter importer = AssetImporter.GetAtPath(NativeLibAssetPath) as PluginImporter;
        if (importer == null)
        {
            Debug.LogWarning("ANDROID_BUILD missing Android native plugin: " + NativeLibAssetPath);
            return;
        }

        bool dirty = false;
        if (importer.GetCompatibleWithAnyPlatform())
        {
            importer.SetCompatibleWithAnyPlatform(false);
            dirty = true;
        }
        if (!importer.GetCompatibleWithPlatform(BuildTarget.Android))
        {
            importer.SetCompatibleWithPlatform(BuildTarget.Android, true);
            dirty = true;
        }
        if (importer.GetPlatformData(BuildTarget.Android, "CPU") != "ARM64")
        {
            importer.SetPlatformData(BuildTarget.Android, "CPU", "ARM64");
            dirty = true;
        }
        if (dirty)
        {
            importer.SaveAndReimport();
            Debug.Log("ANDROID_BUILD configured ARM64 PluginImporter for " + NativeLibAssetPath);
        }
    }

    [MenuItem("Nav/Apply App Icon")]
    public static void EnsureAppIconConfigured()
    {
        if (!File.Exists(AppIconAssetPath))
        {
            Debug.LogWarning("APP_ICON missing: " + AppIconAssetPath);
            return;
        }

        TextureImporter importer = AssetImporter.GetAtPath(AppIconAssetPath) as TextureImporter;
        if (importer != null)
        {
            bool dirty = false;
            if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
            if (!importer.isReadable) { importer.isReadable = true; dirty = true; }
            if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
            if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; dirty = true; }
            if (importer.npotScale != TextureImporterNPOTScale.None) { importer.npotScale = TextureImporterNPOTScale.None; dirty = true; }
            if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
            if (dirty) importer.SaveAndReimport();
        }

        Texture2D icon = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIconAssetPath);
        if (icon == null) return;

        PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
        ApplyIconsForTarget(NamedBuildTarget.Android, icon);
        ApplyAndroidPlatformIcons(icon);
        ApplyIconsForTarget(NamedBuildTarget.Standalone, icon);
        Debug.Log("APP_ICON applied to Default / Android (Legacy+Round+Adaptive) / Standalone.");
    }

    static void ApplyIconsForTarget(NamedBuildTarget target, Texture2D icon)
    {
        int[] sizes = PlayerSettings.GetIconSizes(target, IconKind.Application);
        if (sizes == null || sizes.Length == 0) return;
        Texture2D[] icons = new Texture2D[sizes.Length];
        for (int i = 0; i < icons.Length; ++i) icons[i] = icon;
        PlayerSettings.SetIcons(target, icons, IconKind.Application);
    }

    static void ApplyAndroidPlatformIcons(Texture2D icon)
    {
        PlatformIconKind[] kinds = PlayerSettings.GetSupportedIconKinds(NamedBuildTarget.Android);
        if (kinds == null || kinds.Length == 0) return;

        for (int k = 0; k < kinds.Length; ++k)
        {
            PlatformIcon[] platformIcons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kinds[k]);
            if (platformIcons == null || platformIcons.Length == 0) continue;

            for (int i = 0; i < platformIcons.Length; ++i)
            {
                int layers = Mathf.Max(1, platformIcons[i].maxLayerCount);
                if (layers <= 1)
                {
                    platformIcons[i].SetTexture(icon);
                }
                else
                {
                    Texture2D[] textures = new Texture2D[layers];
                    for (int l = 0; l < layers; ++l) textures[l] = icon;
                    platformIcons[i].SetTextures(textures);
                }
            }

            PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kinds[k], platformIcons);
        }
    }
}
