using System;
using System.Linq;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using D=ParanoidDialogueDatabase;

[InitializeOnLoad]
internal static class GroupAnimationInspect
{
    static GroupAnimationInspect() { EditorApplication.delayCall+=Inspect; }
    private static void Inspect()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists("Temp/GroupAnimationInspect.flag"))return;
        File.Delete("Temp/GroupAnimationInspect.flag");
        var report = new StringBuilder();
        try
        {
            var db=AssetDatabase.LoadAssetAtPath<D>("Assets/Resources/ParanoidDialogueDatabase.asset");
            report.AppendLine("DB dirty "+EditorUtility.IsDirty(db)+" live "+db.route.friend);
            foreach(var f in typeof(D).GetFields().Where(x=>x.FieldType==typeof(D.Line[])))
                foreach(var l in (D.Line[])f.GetValue(db))if((int)l.speaker>=2)
                    report.AppendLine($"{l.id} {l.speaker} |{l.trigger}| {l.text} voice={(l.voice?l.voice.name:"-")}");
            foreach(var actor in GameObject.Find("NPCS").GetComponentsInChildren<Animator>(true))
            {
                var c=actor.runtimeAnimatorController as AnimatorController;
                if(!c)continue;
                var name=actor.name;
                report.AppendLine(name+" "+AssetDatabase.GetAssetPath(c)+" dirty="+EditorUtility.IsDirty(c)+" rootMotion="+actor.applyRootMotion+" actor="+(actor.GetComponent<NPCBehaviorController>()!=null)+" params="+String.Join(" ",c.parameters.Select(x=>x.name+":"+x.type)));
                if(!new[]{db.route.a,db.route.b,db.route.friend}.Any(x=>x.EndsWith("/"+name)))continue;
                var trig=actor.GetComponent<DialogueTrigger>();
                foreach(var l in trig.defaultDialogueLines)report.AppendLine($"default {l.speakerName} |{l.animTrigger}| {l.content} clip={(l.voiceClip?l.voiceClip.name:"-")}");
                foreach(var ly in c.layers){
                    var sm=ly.stateMachine;
                    report.AppendLine(ly.name+" default "+(sm.defaultState?sm.defaultState.name:"-"));
                    foreach(var t in sm.anyStateTransitions)Describe(report,t);
                    foreach (var s in sm.states)
                    {
                        var st=s.state;if(!st.motion){report.AppendLine("Missing motion "+st.name); continue;}
                        report.AppendLine("state "+st.name+" clip="+AssetDatabase.GetAssetPath(st.motion)+" speed="+st.speed+" mirror="+st.mirror+" length="+(st.motion as AnimationClip)?.length+" loop="+(st.motion as AnimationClip)?.isLooping);
                        foreach(var t in st.transitions)Describe(report,t);
                    }
                }
            }
        }
        catch(Exception ex){report.AppendLine(ex.ToString());}
        File.WriteAllText("Temp/GroupAnimationInspect.log", report.ToString());
    }

    private static void Describe(StringBuilder report, AnimatorStateTransition t) =>
        report.AppendLine($" -> {(t.destinationState?t.destinationState.name:"-")} exit={t.hasExitTime} {t.exitTime} duration={t.duration} self={t.canTransitionToSelf} mute={t.mute} "+String.Join(", ",t.conditions.Select(m=>m.parameter+":"+m.mode+"@"+m.threshold)));
}
