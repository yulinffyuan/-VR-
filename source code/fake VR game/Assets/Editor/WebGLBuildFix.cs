using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public class WebGLBuildFix : IPreprocessBuildWithReport, IPostprocessBuildWithReport
{
    [Serializable]
    private class VideoManifestEntry
    {
        public string clipName;
        public string assetPath;
        public string relativePath;
    }

    [Serializable]
    private class VideoManifest
    {
        public List<VideoManifestEntry> entries = new List<VideoManifestEntry>();
    }

    private const string StreamingVideosDir = "Assets/StreamingAssets/Videos";
    private const string ManifestAssetPath = "Assets/Resources/WebGLVideoManifest.json";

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
            SyncWebGLVideos();
        }
    }

    [MenuItem("Tools/Sync WebGL Videos")]
    public static void SyncWebGLVideos()
    {
        Directory.CreateDirectory(StreamingVideosDir);
        Directory.CreateDirectory(Path.GetDirectoryName(ManifestAssetPath));

        string[] guids = AssetDatabase.FindAssets("t:VideoClip");
        var manifest = new VideoManifest();
        var expectedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool changed = false;

        for (int i = 0; i < guids.Length; i++)
        {
            string guid = guids[i];
            string assetPath = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(assetPath)) continue;
            if (assetPath.StartsWith("Assets/StreamingAssets/", StringComparison.OrdinalIgnoreCase)) continue;
            if (!File.Exists(assetPath)) continue;

            string ext = Path.GetExtension(assetPath);
            if (string.IsNullOrEmpty(ext)) ext = ".mp4";

            string fileName = guid + ext.ToLowerInvariant();
            string destPath = Path.Combine(StreamingVideosDir, fileName);
            expectedFiles.Add(fileName);

            FileInfo srcInfo = new FileInfo(assetPath);
            FileInfo dstInfo = new FileInfo(destPath);
            if (!dstInfo.Exists || dstInfo.Length != srcInfo.Length || dstInfo.LastWriteTimeUtc != srcInfo.LastWriteTimeUtc)
            {
                File.Copy(assetPath, destPath, true);
                File.SetLastWriteTimeUtc(destPath, srcInfo.LastWriteTimeUtc);
                changed = true;
            }

            manifest.entries.Add(new VideoManifestEntry
            {
                clipName = Path.GetFileNameWithoutExtension(assetPath),
                assetPath = assetPath.Replace('\\', '/'),
                relativePath = "Videos/" + fileName
            });
        }

        // 清除已不存在於專案中的過期備份影片
        string[] existingFiles = Directory.GetFiles(StreamingVideosDir);
        for (int i = 0; i < existingFiles.Length; i++)
        {
            string file = existingFiles[i];
            if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
            string name = Path.GetFileName(file);
            if (!expectedFiles.Contains(name))
            {
                File.Delete(file);
                string metaPath = file + ".meta";
                if (File.Exists(metaPath)) File.Delete(metaPath);
                changed = true;
            }
        }

        string json = JsonUtility.ToJson(manifest, true);
        string existingJson = File.Exists(ManifestAssetPath) ? File.ReadAllText(ManifestAssetPath) : string.Empty;
        if (!string.Equals(existingJson, json, StringComparison.Ordinal))
        {
            File.WriteAllText(ManifestAssetPath, json);
            changed = true;
        }

        if (changed)
        {
            AssetDatabase.Refresh();
            Debug.Log($"[WebGLBuildFix] 已同步 {manifest.entries.Count} 支 WebGL 影片至 {StreamingVideosDir}");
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
