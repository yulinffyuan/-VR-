using System.Collections.Generic;
using UnityEngine;

// 只複製各件衣物、臉和身體共同使用的骨架。原 Animator、IK、尋路與碰撞器持續運作。
internal sealed class AkinetopsiaPose
{
    private readonly Transform source, image;
    private readonly Dictionary<Transform, Transform> bones = new();
    private readonly List<Skin> skins = new();
    private float nextMove, nextPose;

    private struct Skin
    {
        public SkinnedMeshRenderer renderer;
        public Transform root;
        public Transform[] original;
    }

    internal AkinetopsiaPose(Transform actor)
    {
        source = actor;
        image = new GameObject(actor.name + "｜運動盲骨架").transform;
        image.SetParent(actor.parent, false);
        image.SetLocalPositionAndRotation(actor.localPosition, actor.localRotation);
        image.localScale = actor.localScale;
        foreach (var skin in actor.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var original = skin.bones;
            if (original.Length == 0) continue;
            var sampled = new Transform[original.Length];
            for (int i = 0; i < original.Length; i++) sampled[i] = CopyBone(original[i]);
            skins.Add(new Skin { renderer = skin, root = skin.rootBone, original = original });
            skin.rootBone = CopyBone(skin.rootBone);
            skin.bones = sampled;
        }
    }

    private Transform CopyBone(Transform bone)
    {
        if (!bone || !bone.IsChildOf(source)) return bone;
        if (bone == source) return image;
        if (bones.TryGetValue(bone, out var copy)) return copy;
        copy = new GameObject(bone.name).transform;
        copy.SetParent(CopyBone(bone.parent), false);
        copy.SetLocalPositionAndRotation(bone.localPosition, bone.localRotation);
        copy.localScale = bone.localScale;
        bones.Add(bone, copy);
        return copy;
    }

    internal void Sample(float now, float movementHz, float animationHz)
    {
        if (AkinetopsiaMode.Due(now, movementHz, ref nextMove))
        {
            image.SetPositionAndRotation(source.position, source.rotation);
            image.localScale = source.localScale;
        }
        if (!AkinetopsiaMode.Due(now, animationHz, ref nextPose)) return;
        foreach (var pair in bones)
        {
            if (!pair.Key) continue;
            pair.Key.GetLocalPositionAndRotation(out var position, out var rotation);
            pair.Value.SetLocalPositionAndRotation(position, rotation);
            pair.Value.localScale = pair.Key.localScale;
        }
    }

    internal void Dispose()
    {
        foreach (var skin in skins)
        {
            if (!skin.renderer) continue;
            skin.renderer.rootBone = skin.root;
            skin.renderer.bones = skin.original;
        }
        if (image) Object.Destroy(image.gameObject);
    }
}
