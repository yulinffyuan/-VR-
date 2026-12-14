using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public class WebGLBuildFix : IPreprocessBuildWithReport, IPostprocessBuildWithReport
{
    public int callbackOrder => 0;

    [InitializeOnLoadMethod]
    private static void ApplyWebGLFlags()
    {
        EnsureEmscriptenArgs();
    }

    public void OnPreprocessBuild(BuildReport report)
    {
        if (report.summary.platform == BuildTarget.WebGL)
        {
            EnsureEmscriptenArgs();
        }
    }

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.WebGL || PlayerSettings.WebGL.template != "APPLICATION:Default")
            return;

        // 預設範本的桌面版使用固定行內尺寸。保留頁尾空間，讓 Unity 依實際畫布大小渲染。
        // 手機及全螢幕仍由範本處理。
        string path = Path.Combine(report.summary.outputPath, "TemplateData", "style.css");
        if (!File.Exists(path)) return;

        const string marker = "/* Sensory Exhibition desktop canvas */";
        string css = File.ReadAllText(path);
        if (css.Contains(marker) || !css.Contains("#unity-fullscreen-container")) return;

        File.AppendAllText(path, "\n" + marker + @"
#unity-container.unity-desktop #unity-fullscreen-container:not(:fullscreen) {
    width: min(1280px, 100vw, calc((100vh - 40px) * 16 / 9)) !important;
    height: auto !important;
    aspect-ratio: 16 / 9;
}
");
    }

    private static void EnsureEmscriptenArgs()
    {
        string fixDir = Path.Combine("Library", "WebGLFix");
        Directory.CreateDirectory(fixDir);

        // 1. 保留既有的 emval_shim.js（若遺失則自動重建）
        string emvalShimPath = Path.Combine(fixDir, "emval_shim.js");
        if (!File.Exists(emvalShimPath))
        {
            string emvalCode =
@"mergeInto(LibraryManager.library, {
  emval_take_value: function (type, argv) { return 0; },
  emval_as: function (handle, returnType, destructorsRef) { return 0; }
});";
            File.WriteAllText(emvalShimPath, emvalCode);
        }

        // 2. 自動產生 web_gyro.js，補上 MagicWindowCamera 所需的 RequestWebDeviceOrientation 定義
        string webGyroPath = Path.Combine(fixDir, "web_gyro.js");
        string webGyroCode =
@"mergeInto(LibraryManager.library, {
  RequestWebDeviceOrientation: function () {
    if (typeof DeviceOrientationEvent !== 'undefined' && typeof DeviceOrientationEvent.requestPermission === 'function') {
      DeviceOrientationEvent.requestPermission().catch(function (err) {
        console.warn('DeviceOrientation permission denied:', err);
      });
    }
  }
});";
        File.WriteAllText(webGyroPath, webGyroCode);

        string targetArgs = "--bind --js-library=Library/WebGLFix/emval_shim.js --js-library=Library/WebGLFix/web_gyro.js";
        if (PlayerSettings.WebGL.emscriptenArgs != targetArgs)
        {
            PlayerSettings.WebGL.emscriptenArgs = targetArgs;
            AssetDatabase.SaveAssets();
            Debug.Log($"[WebGLBuildFix] 已更新 WebGL 連結參數: {targetArgs}");
        }
    }
}
