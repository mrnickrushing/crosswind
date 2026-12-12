using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Crosswind.EditorTools
{
    /// <summary>
    /// The Google Play build: <c>Crosswind.EditorTools.AndroidBuild.Build</c>, run by Tools/android-build.sh with Unity
    /// in batch mode from a second worktree (the Editor that is open stays on iOS). It sets every Android player
    /// setting first, so none can drift, signs the App Bundle with the upload key the script hands over in the
    /// environment, and wipes that key from the project settings again before it returns.
    /// </summary>
    public static class AndroidBuild
    {
        public const string Package = "com.rushingtech.crosswind";      // the iOS bundle id; Play never lets it change
        public const string Bundle = "android/crosswind.aab";
        const int MinApi = 24, TargetApi = 36;
        const string Icon = "Assets/Icon/icon.png", IconBack = "Assets/Icon/icon_android.png", IconFront = "Assets/Icon/icon_front.png", NotifyIcon = "Assets/Icon/notification_small.png";

        public static void Build()
        {
            int code = 1;
            try
            {
                Settings();
                UrpSetup.Run();
                BuildScript.EnsureMaterials();
                BuildScript.IncludeShaders();

                string store = Env("ANDROID_KEYSTORE"), alias = Env("ANDROID_KEY_ALIAS"), pass = Env("ANDROID_KEYSTORE_PASSWORD");
                if (store == null || alias == null || pass == null) throw new Exception("the upload key isn't in the environment (run Tools/android-build.sh)");
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = store; PlayerSettings.Android.keystorePass = pass;
                PlayerSettings.Android.keyaliasName = alias; PlayerSettings.Android.keyaliasPass = pass;
                int version;
                if (!int.TryParse(Env("ANDROID_VERSION_CODE"), out version) || version < 1) throw new Exception("ANDROID_VERSION_CODE must be a whole number above zero");
                PlayerSettings.Android.bundleVersionCode = version;
                string name = Env("APP_VERSION");
                if (name != null) PlayerSettings.bundleVersion = name;
                EditorUserBuildSettings.buildAppBundle = true;

                var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
                if (scenes.Length == 0) scenes = new[] { "Assets/Scenes/SampleScene.unity" };
                System.IO.Directory.CreateDirectory("android");
                // A test bundle (internal and closed testing, the default) shows Google's test adverts and marks its
                // statistics test: a Play test install can't be told from a store one on the device. Only
                // ANDROID_DISTRIBUTION=production builds the bundle that serves live adverts.
                bool production = Env("ANDROID_DISTRIBUTION") == "production";
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = scenes, locationPathName = Bundle, target = BuildTarget.Android, targetGroup = BuildTargetGroup.Android, options = BuildOptions.None,
                    extraScriptingDefines = production ? new string[0] : new[] { "CW_TEST_DISTRIBUTION" } });
                Debug.Log("[Crosswind] Android distribution: " + (production ? "production (live adverts)" : "test (test adverts, test statistics)"));
                Debug.Log("[Crosswind] Android build " + report.summary.result + " in " + report.summary.totalTime + ", " + report.summary.totalErrors + " errors, " + (report.summary.totalSize / 1048576) + " MB, version "
                    + PlayerSettings.bundleVersion + " (" + version + ")");
                code = report.summary.result == BuildResult.Succeeded ? 0 : 1;
            }
            catch (Exception e) { Debug.LogError("[Crosswind] Android build failed: " + e.Message); }
            finally
            {
                // The key never stays in ProjectSettings.asset.
                PlayerSettings.Android.keystorePass = ""; PlayerSettings.Android.keyaliasPass = "";
                PlayerSettings.Android.keystoreName = ""; PlayerSettings.Android.keyaliasName = "";
                PlayerSettings.Android.useCustomKeystore = false;
                AssetDatabase.SaveAssets();
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static string Env(string name) { var v = Environment.GetEnvironmentVariable(name); return string.IsNullOrEmpty(v) ? null : v; }

        /// <summary>Every Android setting the game depends on. The iPhone settings are not touched.</summary>
        [MenuItem("Crosswind/Apply Android settings")]
        public static void Settings()
        {
            var android = NamedBuildTarget.Android;
            PlayerSettings.SetApplicationIdentifier(android, Package);
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)MinApi;
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)TargetApi;
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;       // the adverts and purchases libraries are written for it
            PlayerSettings.Android.startInFullscreen = true;
            PlayerSettings.Android.renderOutsideSafeArea = true;                              // the airfield fills the screen; the HUD keeps to the safe area
            PlayerSettings.Android.preferredInstallLocation = AndroidPreferredInstallLocation.Auto;

            // The custom manifest and the Gradle templates in Assets/Plugins/Android (the dependency resolver writes the
            // libraries it finds into the templates instead of copying their files into the project).
            var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            foreach (var flag in new[] { "useCustomMainManifest", "useCustomMainGradleTemplate", "useCustomGradlePropertiesTemplate", "useCustomGradleSettingsTemplate" })
            {
                var p = settings.FindProperty(flag);
                if (p == null) Debug.LogWarning("[Crosswind] no player setting called " + flag);
                else p.boolValue = true;
            }
            settings.ApplyModifiedProperties();
            Icons();
            // The status-bar picture for reminders (Reminders.cs "icon_0", listed in ProjectSettings/NotificationsSettings.asset)
            // has to be readable and uncompressed for the notifications package to pack it.
            var imp = AssetImporter.GetAtPath(NotifyIcon) as TextureImporter;
            if (imp != null && (!imp.isReadable || imp.mipmapEnabled || imp.textureCompression != TextureImporterCompression.Uncompressed))
            {
                imp.textureType = TextureImporterType.Default; imp.isReadable = true; imp.mipmapEnabled = false; imp.alphaIsTransparency = true;
                imp.npotScale = TextureImporterNPOTScale.None; imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.SaveAndReimport();
            }
        }

        /// <summary>
        /// Launcher icons. Android 8 and later cut "adaptive" icons to the launcher's own shape and show only the middle
        /// two thirds of the back layer, which would crop the aircraft's wings: icon_android.png is the icon art set
        /// smaller on more of its own sky, and the front layer is clear. Older launchers get the art as it is.
        /// </summary>
        static void Icons()
        {
            var art = AssetDatabase.LoadAssetAtPath<Texture2D>(Icon);
            var back = AssetDatabase.LoadAssetAtPath<Texture2D>(IconBack);
            var front = AssetDatabase.LoadAssetAtPath<Texture2D>(IconFront);
            if (art == null) { Debug.LogWarning("[Crosswind] no icon at " + Icon); return; }
            foreach (var kind in PlayerSettings.GetSupportedIconKinds(NamedBuildTarget.Android))
            {
                bool adaptive = kind.ToString().Contains("Adaptive");
                var slots = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
                foreach (var slot in slots)
                {
                    slot.SetTexture(adaptive && back != null ? back : art, 0);
                    if (adaptive && slot.maxLayerCount > 1 && front != null) slot.SetTexture(front, 1);
                }
                PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, slots);
            }
        }
    }
}
