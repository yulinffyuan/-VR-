using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(StudentNameDatabase))]
public sealed class StudentNameDatabaseEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var voices = (StudentNameDatabase)target;
        if (!voices.confirmationTemplate) return;
        EditorGUILayout.HelpBox("「清楚確認」播放正確同學的 Confirmation Clip。用共用句搭配各自的 Overlap Name Clip，產生包含姓名的完整錄音。手動指定的完整句會保留。", MessageType.Info);
        using (new EditorGUI.DisabledScope(Application.isPlaying))
            if (GUILayout.Button("依姓名產生清楚確認配音"))
            {
                try { Build(voices); }
                catch (Exception e) { Debug.LogError(e.Message, voices); }
            }
    }

    internal static void Build(StudentNameDatabase voices)
    {
        var template = voices.confirmationTemplate;
        string folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(template)).Replace('\\', '/') + "/ConfirmedNames";
        var sentence = Samples(template);
        int hz = template.frequency;
        int split = Mathf.RoundToInt(voices.confirmationInsertSeconds * hz);
        if (split <= 0 || split >= sentence.Length)
            throw new ArgumentException("姓名插入點必須在確認句中間的停頓處。");

        // 只修掉接點兩側多餘的靜音，保留約 50 毫秒換氣，並避開前後子音。
        int prefix = split, suffix = split;
        while (prefix > 0 && Mathf.Abs(sentence[prefix - 1]) < 0.003f) prefix--;
        while (suffix < sentence.Length && Mathf.Abs(sentence[suffix]) < 0.003f) suffix++;
        prefix = Mathf.Min(split, prefix + hz / 20);
        suffix = Mathf.Max(split, suffix - hz / 20);
        var results = new List<(StudentNameDatabase.Student student, AudioClip clip)>();
        foreach (var student in voices.students)
        {
            if (student == null || string.IsNullOrWhiteSpace(student.fullName)) continue;
            var current = student.confirmationClip;
            if (current && current != template &&
                !AssetDatabase.GetAssetPath(current).StartsWith(folder + "/", StringComparison.Ordinal)) continue;
            if (!student.overlapNameClip)
            {
                Debug.LogWarning(student.fullName + " 缺少單獨念姓名的錄音，已保留既有設定。", voices);
                continue;
            }
            var name = Samples(student.overlapNameClip);
            int rate = student.overlapNameClip.frequency;
            int from = Array.FindIndex(name, x => Mathf.Abs(x) > 0.002f);
            if (from < 0) throw new ArgumentException(student.fullName + " 的錄音沒有聲音。");
            int to = Array.FindLastIndex(name, x => Mathf.Abs(x) > 0.002f);
            from = Mathf.Max(0, from - rate / 50);
            to = Mathf.Min(name.Length, to + rate / 45);
            int count = Mathf.RoundToInt((to - from) * (float)hz / rate);
            float[] joined = new float[prefix + count + sentence.Length - suffix];
            Array.Copy(sentence, 0, joined, 0, prefix);
            for (int i = 0; i < count; i++)
            {
                float pos = from + (float)i * rate / hz;
                int k = (int)pos;
                joined[prefix + i] = Mathf.Lerp(name[k], name[Mathf.Min(k + 1, to - 1)], pos - k);
            }
            Array.Copy(sentence, suffix, joined, prefix + count, sentence.Length - suffix);
            FadeSeam(joined, prefix, hz);
            FadeSeam(joined, prefix + count, hz);

            string file = string.Concat(student.fullName.Split(Path.GetInvalidFileNameChars()));
            Directory.CreateDirectory(folder);
            string path = folder + "/USB_Confirm_" + file + ".wav";
            byte[] bytes = Wave(joined, hz);
            if (current && current != template && Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(current)).StartsWith("USB_Confirm_" + file, StringComparison.Ordinal))
                path = AssetDatabase.GetAssetPath(current);
            if (File.Exists(path) && !File.ReadAllBytes(path).SequenceEqual(bytes))
                path = AssetDatabase.GenerateUniqueAssetPath(folder + "/USB_Confirm_" + file + ".wav");
            if (!File.Exists(path)) File.WriteAllBytes(path, bytes);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (!clip) throw new IOException("無法匯入 " + path);
            results.Add((student, clip));
        }

        Undo.RecordObject(voices, "產生清楚確認配音");
        foreach (var pair in results) pair.student.confirmationClip = pair.clip;
        EditorUtility.SetDirty(voices);
        AssetDatabase.SaveAssetIfDirty(voices);
        Debug.Log($"清楚確認配音已設定 {results.Count} 位同學。", voices);
    }

    private static float[] Samples(AudioClip clip)
    {
        float[] input = new float[clip.samples * clip.channels];
        if (!clip.LoadAudioData() || !clip.GetData(input, 0))
            throw new InvalidOperationException(clip.name + " 無法讀取，請使用 Decompress On Load。");
        if (clip.channels == 1) return input;
        var mono = new float[clip.samples];
        for (int i = 0; i < input.Length; i++) mono[i / clip.channels] += input[i] / clip.channels;
        return mono;
    }

    private static void FadeSeam(float[] pcm, int index, int hz)
    {
        int span = Mathf.Min(hz / 250, Mathf.Min(index, pcm.Length - index));
        for (int i = 0; i < span; i++)
        {
            float gain = (float)i / span;
            pcm[index - 1 - i] *= gain;
            pcm[index + i] *= gain;
        }
    }

    private static byte[] Wave(float[] pcm, int hz)
    {
        using var memory = new MemoryStream();
        using var w = new BinaryWriter(memory);
        w.Write("RIFF".ToCharArray());
        w.Write(36 + pcm.Length * 2);
        w.Write("WAVEfmt ".ToCharArray());
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(hz);
        w.Write(hz * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data".ToCharArray());
        w.Write(pcm.Length * 2);
        foreach (var x in pcm) w.Write((short)Mathf.RoundToInt(Mathf.Clamp(x, -1f, 1f) * 32767));
        return memory.ToArray();
    }
}
