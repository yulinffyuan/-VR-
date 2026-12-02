using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public class WebGLBuildFix : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    [InitializeOnLoadMethod]
    private static void ApplyEmbindFlag()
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

    private static void EnsureEmscriptenArgs()
    {
        string fixDir = Path.Combine("Library", "WebGLFix");
        Directory.CreateDirectory(fixDir);

        // 1. 刪除先前造成 EMVAL_RESERVED_HANDLES 重複宣告的完整 libemval.js 複本
        string oldFullLib = Path.Combine(fixDir, "libemval.js");
        if (File.Exists(oldFullLib))
        {
            File.Delete(oldFullLib);
        }

        // 2. 僅補齊 Unity 6.6 bindings.cpp.o 缺少的兩個舊版 emval 介面，避免重複宣告
        string shimPath = Path.Combine(fixDir, "emval_shim.js");
        string shimContent =
@"mergeInto(LibraryManager.library, {
  _emval_take_value__deps: ['$Emval', '$requireRegisteredType'],
  _emval_take_value: function(type, argv) {
    type = requireRegisteredType(type, '_emval_take_value');
    var v = type['readValueFromPointer'](argv);
    return Emval.toHandle(v);
  },
  _emval_as__deps: ['$Emval', '$requireRegisteredType'],
  _emval_as: function(handle, returnType, destructorsRef) {
    handle = Emval.toValue(handle);
    returnType = requireRegisteredType(returnType, '_emval_as');
    var destructors = [];
    var rd = Emval.toHandle(destructors);
    HEAPU32[destructorsRef >> 2] = rd;
    return returnType['toWireType'](destructors, handle);
  }
});
";
        File.WriteAllText(shimPath, shimContent);

        string targetArgs = "--bind --js-library=Library/WebGLFix/emval_shim.js";
        if (PlayerSettings.WebGL.emscriptenArgs != targetArgs)
        {
            PlayerSettings.WebGL.emscriptenArgs = targetArgs;
            AssetDatabase.SaveAssets();
        }
        Debug.Log($"[WebGLBuildFix] 已更新 WebGL 連結參數: {targetArgs}");
    }
}