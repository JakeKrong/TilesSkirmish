using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Builds a sideloadable Android APK of the scenes in Build Settings, into the git-ignored
/// <c>Build/Android</c> folder.
///
/// The file is named after <see cref="PlayerSettings.bundleVersion"/>, which is also the Photon game
/// version, and players on different versions never see each other's halls. An APK called
/// "TilesSkirmish.apk" says nothing about whether it can play with the desktop build beside it; one
/// called "TilesSkirmish-0.4.0.apk" answers that before anybody installs it.
///
/// It builds with whatever Player Settings hold - IL2CPP, ARM64, landscape only, internet required
/// are all in ProjectSettings, not here - so the menu item and a build from the Build Profiles window
/// cannot produce different apps. It signs with Unity's debug keystore, which is fine for handing to
/// friends and not for a store.
///
/// The APK carries the Photon App Id, the same as any build does. That is fine while it goes only to
/// people who would be given the repository, and is the same caveat as a public WebGL build.
/// </summary>
public static class AndroidBuild
{
    const string OutputDir = "Build/Android";

    [MenuItem("TilesSkirmish/Build Android APK")]
    public static void Build()
    {
        string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (scenes.Length == 0) { Debug.LogError("No scenes are enabled in Build Settings."); return; }

        Directory.CreateDirectory(OutputDir);
        string apk = Path.Combine(OutputDir, PlayerSettings.productName + "-" + PlayerSettings.bundleVersion + ".apk");

        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = apk,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.None,
        });

        // The size is the file's own. BuildSummary.totalSize counts everything the build wrote along
        // the way and reported 885MB for a 51MB APK.
        BuildSummary summary = report.summary;
        if (summary.result == BuildResult.Succeeded)
            Debug.Log("Android build succeeded: " + Path.GetFullPath(apk) + " (" + (new FileInfo(apk).Length / (1024f * 1024f)).ToString("0.0")
                      + " MB, " + summary.totalTime.TotalMinutes.ToString("0.0") + " min)");
        else
            Debug.LogError("Android build " + summary.result + " with " + summary.totalErrors + " errors - see the console above.");
    }
}
