using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

// 提供两个一键出包菜单：
// 1. Nav/Build Windows Preview：在电脑上直接运行独立包并查看日志，快速排查独立运行时问题
// 2. Nav/Build WebGL Site：导出可部署到任意静态网站的 Unity WebGL 网页版
public static class WebAndPcBuild
{
    const string EntryScene = "Assets/Scenes/Floor12345678.unity";
    const string WinOutputExe = "Builds/WinPreview/RoadToLesson.exe";
    const string WebOutputDir = "Builds/WebGL";

    [MenuItem("Nav/Build Windows Preview")]
    public static void BuildWindowsPreview()
    {
        if (!File.Exists(EntryScene))
        {
            Debug.LogError("WIN_PREVIEW_FAIL missing scene: " + EntryScene);
            return;
        }

        BuildScenesSetup.Register();
        AndroidBuild.EnsureAlwaysIncludedShaders();
        AndroidBuild.EnsureUiPanelSettingsAsset();
        AndroidBuild.EnsureAppIconConfigured();
        Directory.CreateDirectory(Path.GetDirectoryName(WinOutputExe));

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = new[] { EntryScene },
            locationPathName = WinOutputExe,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.Development,
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;
        Debug.Log("WIN_PREVIEW result=" + summary.result +
                  " errors=" + summary.totalErrors +
                  " size_mb=" + (summary.totalSize / 1024.0 / 1024.0).ToString("0.0") +
                  " time_s=" + summary.totalTime.TotalSeconds.ToString("0"));

        if (summary.result == BuildResult.Succeeded)
        {
            string exePath = Path.GetFullPath(WinOutputExe);
            Debug.Log("WIN_PREVIEW_OK " + exePath);
            if (!Application.isBatchMode)
            {
                Process.Start(new ProcessStartInfo(exePath)
                {
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(exePath),
                });
            }
        }
    }

    [MenuItem("Nav/Build WebGL Site")]
    public static void BuildWebGL()
    {
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
        {
            Debug.LogError("WEBGL_BUILD_FAIL: 未安装 WebGL Build Support。请在 Unity Hub -> 安装 -> 6000.3.28f1 -> 添加模块 中勾选 WebGL Build Support 并重启 Unity。");
            return;
        }

        if (!File.Exists(EntryScene))
        {
            Debug.LogError("WEBGL_BUILD_FAIL missing scene: " + EntryScene);
            return;
        }

        BuildScenesSetup.Register();
        AndroidBuild.EnsureAlwaysIncludedShaders();
        AndroidBuild.EnsureUiPanelSettingsAsset();
        AndroidBuild.EnsureAppIconConfigured();

        PlayerSettings.productName = "E栋校园导航";
        // 开启 Brotli + JS 回退解压：单文件由 ~28 MB 压缩至 ~7.5 MB（满足 Cloudflare Pages 25 MiB 上限且免配置响应头）
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Medium);
        PlayerSettings.runInBackground = true;

        // 清理上次构建残留（避免旧版未压缩 WebGL.wasm 滞留导致超出 25 MB 上传失败）
        string buildSubDir = Path.Combine(WebOutputDir, "Build");
        if (Directory.Exists(buildSubDir))
        {
            Directory.Delete(buildSubDir, true);
        }
        Directory.CreateDirectory(WebOutputDir);

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = new[] { EntryScene },
            locationPathName = WebOutputDir,
            target = BuildTarget.WebGL,
            options = BuildOptions.None,
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;
        Debug.Log("WEBGL_BUILD result=" + summary.result +
                  " errors=" + summary.totalErrors +
                  " warnings=" + summary.totalWarnings +
                  " size_mb=" + (summary.totalSize / 1024.0 / 1024.0).ToString("0.0") +
                  " time_s=" + summary.totalTime.TotalSeconds.ToString("0"));

        if (summary.result == BuildResult.Succeeded)
        {
            string fullDir = Path.GetFullPath(WebOutputDir);
            PatchWebGLFullViewport(fullDir);
            string batPath = Path.Combine(fullDir, "start_preview.bat");
            File.WriteAllText(batPath,
                "@echo off\r\n" +
                "cd /d \"%~dp0\"\r\n" +
                "start http://localhost:8080\r\n" +
                "python -m http.server 8080\r\n");
            Debug.Log("WEBGL_BUILD_OK " + fullDir);
            if (!Application.isBatchMode)
            {
                EditorUtility.RevealInFinder(batPath);
            }
        }
    }

    static void PatchWebGLFullViewport(string webDir)
    {
        string cssPath = Path.Combine(webDir, "TemplateData", "style.css");
        if (File.Exists(cssPath))
        {
            File.WriteAllText(cssPath,
                "html, body { width: 100%; height: 100%; margin: 0; padding: 0; overflow: hidden; background: #EEF2F7; }\r\n" +
                "#unity-container { position: fixed; inset: 0; width: 100vw; height: 100vh; left: 0; top: 0; transform: none; }\r\n" +
                "#unity-canvas { width: 100% !important; height: 100% !important; display: block; background: #EEF2F7; }\r\n" +
                "#unity-footer { display: none !important; }\r\n" +
                "#unity-loading-bar { position: absolute; left: 50%; top: 50%; transform: translate(-50%, -50%); display: none; text-align: center; }\r\n" +
                "#unity-logo { width: 112px; height: 112px; margin: 0 auto 18px auto; border-radius: 26px; background: url('app-icon.png?v=2') no-repeat center / cover; box-shadow: 0 10px 28px rgba(15, 23, 42, 0.14); }\r\n" +
                "#unity-progress-bar-empty { width: 180px; height: 8px; margin: 0 auto; border-radius: 4px; background: #DCE4F0; overflow: hidden; }\r\n" +
                "#unity-progress-bar-full { width: 0%; height: 100%; border-radius: 4px; background: #2563EB; }\r\n" +
                "#unity-warning { position: absolute; left: 50%; top: 5%; transform: translate(-50%); background: white; padding: 10px; display: none; }\r\n");
        }

        string templateDir = Path.Combine(webDir, "TemplateData");
        string srcIco = Path.GetFullPath("Assets/Branding/favicon.ico");
        string srcPng = Path.GetFullPath("Assets/Branding/AppIcon.png");
        if (File.Exists(srcIco)) File.Copy(srcIco, Path.Combine(webDir, "favicon.ico"), true);
        if (Directory.Exists(templateDir))
        {
            if (File.Exists(srcIco)) File.Copy(srcIco, Path.Combine(templateDir, "favicon.ico"), true);
            if (File.Exists(srcPng)) File.Copy(srcPng, Path.Combine(templateDir, "app-icon.png"), true);
        }

        string htmlPath = Path.Combine(webDir, "index.html");
        if (File.Exists(htmlPath))
        {
            string html = File.ReadAllText(htmlPath);
            html = html.Replace("canvas.style.width = \"960px\";", "canvas.style.width = \"100%\";");
            html = html.Replace("canvas.style.height = \"600px\";", "canvas.style.height = \"100%\";");
            html = html.Replace("<title>Unity Web Player | E栋校园导航</title>", "<title>E栋校园导航</title>");
            if (!html.Contains("app-icon.png?v=2"))
            {
                html = html.Replace(
                    "<link rel=\"shortcut icon\" href=\"TemplateData/favicon.ico\">",
                    "<link rel=\"icon\" type=\"image/png\" sizes=\"1024x1024\" href=\"TemplateData/app-icon.png?v=2\">\r\n" +
                    "    <link rel=\"icon\" type=\"image/x-icon\" href=\"favicon.ico?v=2\">\r\n" +
                    "    <link rel=\"shortcut icon\" href=\"favicon.ico?v=2\">\r\n" +
                    "    <link rel=\"apple-touch-icon\" href=\"TemplateData/app-icon.png?v=2\">");
            }
            File.WriteAllText(htmlPath, html);
        }
    }
}
