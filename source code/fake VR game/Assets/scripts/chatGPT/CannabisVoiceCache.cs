using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using RoomShape = System.ValueTuple<float, float, float, float, float>;

// 每個模式實例只保留一組運算緩衝區。WebGL 不需執行緒或串流 AudioClip。
internal sealed class CannabisVoiceCache : IDisposable
{
    private struct Entry
    {
        public AudioClip source, wet;
        public RoomShape shape;
        public int bytes;
    }

    private const int MaxBytes = 12 * 1024 * 1024;
    private readonly List<Entry> ready = new();
    private readonly List<AudioClip> queue = new();
    private int bytes;
    private float[] input, output;
    private AudioClip working;
    private RoomShape workingShape;
    private IEnumerator render;
    private int frames, rate;
    private TaskStepData lastStep;
    private RoomShape preparedShape;
    private bool rendered;

    // 音量、乾濕比例等播放參數不影響波形，調整時可以直接沿用快取。
    private static RoomShape Shape(CannabisAudioSettings s) =>
        (s.voiceWidth, s.earlyReflection, s.tailGain, s.tailSeconds, s.preDelayMs);

    internal static bool Supported(AudioClip clip) => clip && clip.length <= 20f &&
        clip.loadType == AudioClipLoadType.DecompressOnLoad;

    internal AudioClip Lookup(AudioClip source, CannabisAudioSettings settings)
    {
        var shape = Shape(settings);
        for (int i = ready.Count - 1; i >= 0; i--)
        {
            var e = ready[i];
            if (e.source != source || e.shape != shape || !e.wet) continue;
            if (i != ready.Count - 1)
            {
                ready.RemoveAt(i);
                ready.Add(e);
            }
            return e.wet;
        }
        return null;
    }

    private void QueueClip(AudioClip clip, bool priority)
    {
        if (!Supported(clip) || clip == working) return;
        if (priority)
        {
            queue.Remove(clip);
            queue.Insert(0, clip);
        }
        else if (!queue.Contains(clip)) queue.Add(clip);
    }

    internal void LookAhead(Queue<DialogueLine> lines)
    {
        AudioClip next = null;
        foreach (var line in lines)
        {
            var clip = line?.voiceClip;
            if (!Supported(clip) || clip == next) continue;
            if (!next) next = clip;
            else
            {
                QueueClip(clip, true);
                break;
            }
        }
        QueueClip(next, true);
    }

    private void PrepareLines(List<DialogueLine> lines, int limit)
    {
        if (lines == null) return;
        bool first = true;
        foreach (var line in lines)
        {
            if (!Supported(line?.voiceClip)) continue;
            QueueClip(line.voiceClip, first);
            first = false;
            if (--limit == 0) break;
        }
    }

    // 只讀目前任務指向的物件。櫃台的五段配音可在玩家走過去時依序準備好。
    private void PrepareTaskVoices(RoomShape shape)
    {
        var step = TaskManager.Instance ? TaskManager.Instance.GetCurrentStepData() : null;
        if (step == lastStep && preparedShape == shape) return;
        lastStep = step;
        preparedShape = shape;
        if (step == null || !step.waypointTarget) return;
        Transform target = step.waypointTarget;
        var ball = target.GetComponentInParent<BallCatchingChallenge>();
        if (ball) PrepareLines(ball.onCompleteDialogue, 1);
        var actor = target.GetComponentInParent<DialogueTrigger>();
        if (actor)
        {
            var mode = actor.defectDialogueOverrides?.Find(d => d != null && d.defectId == VisualEffectManager.CannabisDefectId);
            PrepareLines(mode?.completedStepLines, 1);
            PrepareLines(mode?.targetStepLines?.Count > 0 ? mode.targetStepLines : actor.defaultDialogueLines, 5);
        }
        var point = target.GetComponentInParent<TaskTriggerPoint>();
        if (point)
        {
            var mode = point.defectOverrides?.Find(d => d != null && d.defectId == VisualEffectManager.CannabisDefectId);
            PrepareLines(mode?.inlineDialogueLines?.Count > 0 ? mode.inlineDialogueLines : point.inlineDialogueLines, 1);
        }
    }

    private static void Reserve(ref float[] buffer, int size)
    {
        if (buffer == null || buffer.Length < size) buffer = new float[Mathf.NextPowerOfTwo(size)];
    }

    // 一幀僅執行一個階段。回傳 false 表示無法讀取本句，保留原聲。
    internal bool Tick(CannabisAudioSettings s, AudioClip urgent, AudioClip playing)
    {
        if (s.voiceSpace <= 0) return false;
        PrepareTaskVoices(Shape(s));
        if (urgent && Lookup(urgent, s)) return true;
        if (!working && render != null) ResetJob();
        if (working && (workingShape != Shape(s) || (urgent && working != urgent)))
        {
            var interrupted = working;
            ResetJob();
            QueueClip(interrupted, false);
        }
        if (!working)
        {
            if (urgent)
            {
                working = urgent;
                queue.Remove(urgent);
            }
            else
            {
                if (queue.Count == 0) return true;
                var clip = queue[0];
                queue.RemoveAt(0);
                if (!clip || Lookup(clip, s)) return true;
                working = clip;
            }
            workingShape = Shape(s);
            if (working.loadState == AudioDataLoadState.Unloaded) working.LoadAudioData();
            return true;
        }
        if (render == null)
        {
            if (working.loadState == AudioDataLoadState.Loading) return true;
            if (working.loadState != AudioDataLoadState.Loaded || working.samples <= 0) return Fail();
            int length = working.samples * working.channels;
            Reserve(ref input, length);
            if (!working.GetData(input.AsSpan(0, length), 0)) return Fail();
            frames = CannabisRoom.OutputFrames(working.samples, working.frequency, s, out rate);
            Reserve(ref output, frames * 2);
            render = CannabisRoom.Render(input, working.samples, working.channels, working.frequency, s, output);
            return true;
        }
        if (!rendered)
        {
            // 時鐘精度較低的瀏覽器也限制每幀最多 64 批，避免單幀跑完整段。
            double deadline = Time.realtimeSinceStartupAsDouble + (urgent ? .0015 : .0007);
            for (int i = 0; i < 64; i++)
            {
                if (!render.MoveNext()) { rendered = true; break; }
                if (Time.realtimeSinceStartupAsDouble >= deadline) break;
            }
            return true;
        }

        var wet = AudioClip.Create("Voice reflections", frames, 2, rate, false);
        if (!wet || !wet.SetData(output.AsSpan(0, 2 * frames), 0))
        {
            if (wet) Object.Destroy(wet);
            return Fail();
        }
        int size = frames * 2 * sizeof(float);
        for (int i = 0; i < ready.Count && bytes + size > MaxBytes;)
        {
            var old = ready[i];
            if (old.wet == playing) { i++; continue; }
            if (old.wet) Object.Destroy(old.wet);
            bytes -= old.bytes;
            ready.RemoveAt(i);
        }
        ready.Add(new Entry { source = working, shape = workingShape, wet = wet, bytes = size });
        bytes += size;
        ResetJob();
        return true;
    }

    private bool Fail()
    {
        ResetJob();
        return false;
    }

    private void ResetJob()
    {
        rendered = false;
        render = null;
        working = null;
    }

    public void Dispose()
    {
        ResetJob();
        foreach (var e in ready) if (e.wet) Object.Destroy(e.wet);
        ready.Clear();
        queue.Clear();
        input = output = null;
        bytes = 0;
    }
}
