using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Database = LostUsbDialogueDatabase;

// 一次互動的副本。片段以畫面索引區分，顯示順序與答案順序各自獨立。
internal sealed class LostUsbPhraseRound
{
    public readonly string Intent;
    public readonly LostUsbPhraseMotion Motion;
    public float Progress => Mathf.Clamp01((float)Picks.Count / Mathf.Max(1, ordered.Length));
    public readonly string[] Pieces;
    public readonly List<int> Picks = new();
    public readonly string Speaker;
    public readonly AudioClip Voice;
    public readonly bool Valid;
    public readonly string AlreadySaid;
    private readonly HashSet<string> accepted = new();
    private readonly int[] ordered;

    public LostUsbPhraseRound(Database.Round data, Func<string, string> expand, string speaker,
        AudioClip voice = null, string alreadySaid = null)
    {
        Motion = new LostUsbPhraseMotion(data?.drift ?? new Database.Drift());
        Speaker = speaker;
        Voice = voice;
        AlreadySaid = Key(expand(alreadySaid));
        Intent = expand(data?.intent);
        var parts = data?.fragments?.Where(f => f != null && !string.IsNullOrWhiteSpace(f.text)).ToList()
                    ?? new List<Database.Fragment>();
        Pieces = parts.Select(p => expand(p.text)).ToArray();
        ordered = Enumerable.Range(0, parts.Count).Where(i => parts[i].order > 0).OrderBy(i => parts[i].order).ToArray();
        string full = Key(string.Concat(ordered.Select(i => Pieces[i])));
        Valid = full.Length > 0 && ordered.Select(i => parts[i].order).Distinct().Count() == ordered.Length;
        accepted.Add(full);
        if (data?.alternatives != null)
            foreach (string other in data.alternatives)
            {
                string key = Key(expand(other));
                if (key.Length > 0) accepted.Add(key);
            }
    }

    private static string Key(string text) =>
        new string(text.Where(c => !char.IsWhiteSpace(c) && !char.IsPunctuation(c)).ToArray());

    public string Sentence => string.Concat(Picks.Select(i => Pieces[i]));
    public bool Accepted => Picks.Count > 0 && accepted.Contains(Key(Sentence));
    public bool CoveredBy(string sentence) => AlreadySaid.Length > 0 && Key(sentence).Contains(AlreadySaid);

    public void Suggest()
    {
        Picks.Clear();
        Picks.AddRange(ordered);
    }

    public void Toggle(int index)
    {
        if (!Picks.Remove(index)) Picks.Add(index);
    }
}
