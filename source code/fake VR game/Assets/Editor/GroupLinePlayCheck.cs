using System;
using System.Collections;
using System.IO;
using System.Linq;
using D=ParanoidDialogueDatabase;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;
using O=UnityEngine.Object;

[InitializeOnLoad]
internal static class GroupLinePlayCheck
{
    const string Flag="Temp/GroupLinePlayCheck.flag", FileName="Temp/GroupLinePlayCheck.log", Active="GroupLinePlayCheckActive", Pref="SelectedDefect";
    static IEnumerator running;
    static int frame;
    static double deadline;
    static Transform person, player;
    static NavMeshAgent agent;
    static TaskManager tasks;
    static DialogueManager dialogue;
    static ParanoidGroupTaskController group;
    static DialogueChoicePanel choice;
    static InteractableObject friend,member;
    static ChatGPTWanderAvoidance wander;
    static T Get<T>(object instance,string name) => (T)instance.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance).GetValue(instance);
    static void Log(string s) => File.AppendAllText(FileName,s+"\n");
    static void Check(bool ok,string s) { if(!ok)throw new Exception(s);Log("PASS "+s); }
    static GroupLinePlayCheck() { EditorApplication.playModeStateChanged += OnMode; }
    static void OnMode(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode && File.Exists(Flag)) {
            File.Delete(Flag);
            File.WriteAllText(FileName,"Starting\n");
            SessionState.SetInt(Active+"Prev",PlayerPrefs.HasKey(Pref)? PlayerPrefs.GetInt(Pref) : int.MinValue);
            SessionState.SetBool(Active,true);
            PlayerPrefs.SetInt(Pref,9);
        }
        if (!SessionState.GetBool(Active,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode) {
            Log("Play mode");
            running = Test(); frame=-1;
            deadline=EditorApplication.timeSinceStartup + 155;
            EditorApplication.update += Tick;
        } else if (state==PlayModeStateChange.ExitingPlayMode || state==PlayModeStateChange.EnteredEditMode) {
            EditorApplication.update -= Tick;
            int prev=SessionState.GetInt(Active+"Prev", int.MinValue);
            if(prev==int.MinValue)PlayerPrefs.DeleteKey(Pref);else PlayerPrefs.SetInt(Pref,prev);
            SessionState.SetBool(Active,false);
            Log("Restored");
        }
    }
    static void Tick() {
        try {
            if (EditorApplication.timeSinceStartup>deadline) throw new Exception("timeout");
            if(Time.frameCount==frame)return;frame=Time.frameCount;
            if(running.MoveNext())return;
            Log("FINISHED");
        } catch(Exception ex) {Log("FAIL "+ex);}
        EditorApplication.update -= Tick;
        Time.timeScale=1;
        EditorApplication.isPlaying=false;
    }
    static string Status() => "step="+tasks.CurrentStepIndex+" player="+player.position+" friend="+person.position+" agent="+agent.pathStatus+" stopped="+agent.isStopped+" wander="+wander.enabled;
    static void Advance(){if(Get<bool>(dialogue,"isOpen"))dialogue.AdvanceDialogue();}
    static float Dist(Vector3 a,Vector3 b)=>Vector3.ProjectOnPlane(a-b,Vector3.up).magnitude;
    static float Facing(Vector3 v)=>Vector3.Angle(person.forward,Vector3.ProjectOnPlane(v-person.position,Vector3.up));
    static bool In(Animator actor,string motion){
        return actor.GetCurrentAnimatorStateInfo(0).IsName("Base Layer."+motion) ||
            (actor.IsInTransition(0) && actor.GetNextAnimatorStateInfo(0).IsName("Base Layer."+motion));
    }
    static string State(Animator a) => "cur="+a.GetCurrentAnimatorStateInfo(0).shortNameHash+" next="+a.GetNextAnimatorStateInfo(0).shortNameHash+" inTransition="+a.IsInTransition(0);
    static IEnumerator Test()
    {
        for (int i=0;i<10;i++)yield return null;
        group=O.FindAnyObjectByType<ParanoidGroupTaskController>();
        tasks=TaskManager.Instance;
        dialogue=DialogueManager.Instance;
        Check(group && tasks && dialogue && tasks.CurrentStepIndex==0,"mode 9 active");
        friend=Get<InteractableObject>(group,"friend");person=friend.transform;
        member=Get<InteractableObject>(group,"a");
        var a=member.GetComponent<Animator>();var b=Get<InteractableObject>(group,"b").GetComponent<Animator>();var f=person.GetComponent<Animator>();
        var startA=a.transform.position;var startB=b.transform.position;
        var groupCenter=Get<Transform>(group,"center").position;
        player=Get<Transform>(group,"player");
        choice=Get<DialogueChoicePanel>(group,"panel");
        agent=person.GetComponent<NavMeshAgent>();
        wander=person.GetComponent<ChatGPTWanderAvoidance>();
        var center=Get<Transform>(wander,"wanderCenter");
        var radius=Get<float>(wander,"wanderRadius");
        var origin=person.position;
        var target=new Vector3(-20.43f,.05f,-25.66f);
        Log(Status()+" radius "+radius+" center "+center.position+" group "+groupCenter);
        Check(wander.enabled && agent.isOnNavMesh && Dist(origin,center.position)<=radius && Dist(origin,player.position)>10,"spawn in exhibition");
        var p=new NavMeshPath();
        bool can=agent.CalculatePath(target,p);
        Log("Gallery to group "+can+" "+p.status+" via "+String.Join(" ",p.corners));
        player.GetComponent<PlayerMovement>().enabled=false;
        player.GetComponent<CharacterController>().enabled=false;
        Time.timeScale=2.5f;
        float t=Time.time;
        while(Time.time-t<7 && Dist(origin,person.position)<.75f){Advance();yield return null;}
        Check(Dist(origin,person.position)>.5f && wander.enabled,"wanders before invitation "+Status());
        player.position=target;
        var speech=a.GetComponentInChildren<AudioSource>();
        var source=a.transform.Find("GroupSpeech").GetComponent<AudioSource>();
        while(!source.isPlaying){Advance();yield return null;}
        t=Time.time;
        while(Time.time-t<.48f)yield return null;
        Check(In(a,"talking") && In(b,"Listening"),"distant 1 plays while 2 listens "+State(a)+" | "+State(b));
        player.position=new Vector3(-6,.05f,-31);
        t=Time.time;
        while(Time.time-t<.5f)yield return null;
        Check(!source.isPlaying && In(a,"Listening"),"ambient pause listens");
        player.position=target;
        t=Time.time;
        while(Time.time-t<.51f)yield return null;
        Check(source.isPlaying && In(a,"talking"),"ambient resume restores same animation");
        while(tasks.CurrentStepIndex!=1 || !DialogueManager.CanStartNewDialogue){Advance();yield return null;}
        Log(Status());
        member.TriggerInteract();
        while(!DialogueManager.CanStartNewDialogue){Advance();yield return null;}
        player.position=new Vector3(-14.78f,.05f,-27.95f);
        while(tasks.CurrentStepIndex!=2 || !DialogueManager.CanStartNewDialogue){Advance();yield return null;}
        Check(tasks.GetCurrentStepData().waypointTarget.IsChildOf(person) && wander.enabled && Dist(person.position,center.position)<=radius+2,"marker follows wandering friend "+Status());
        player.position=person.position+person.right*2;
        t=Time.time;
        while(Time.time-t<.95f)yield return null;
        Check(agent.isStopped && Facing(player.position)<8,"brief glance on approach "+Facing(player.position));
        t=Time.time;
        while(Time.time-t<1.6f)yield return null;
        Check(wander.enabled && !agent.isStopped,"resumes when player lingers");
        player.position=person.position+Vector3.right*1.8f;
        var db=Get<D>(group,"data");
        var rows=typeof(D).GetFields().Where(r=>r.FieldType==typeof(D.Line[])).SelectMany(r=>(D.Line[])r.GetValue(db)).Where(v=>(int)v.speaker>=2).ToArray();
        Check(rows.Length==37 && rows.Count(v=>v.voice)==36 && rows.All(v=>!string.IsNullOrWhiteSpace(v.trigger)), "all voice and gesture assignments");
        const BindingFlags hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        person.GetComponent<NPCCompanionController>().GetType().GetMethod("BeginConversation",hidden).Invoke(person.GetComponent<NPCCompanionController>(),null);
        group.GetType().GetMethod("Say",hidden).Invoke(group,new object[]{rows,null});
        foreach(var l in rows){
            t=Time.time;
            while(Time.time-t<.55f)yield return null;
            var actor=l.speaker==D.Speaker.A?a:l.speaker==D.Speaker.B?b:f;
            Check(In(actor,l.trigger),l.id+" "+l.trigger+" "+State(actor)+" expected="+Animator.StringToHash(l.trigger));
            if(actor!=a && !In(a,"Listening"))throw new Exception("A not listening at "+l.id+" "+State(a));
            if(actor!=b && !In(b,"Listening"))throw new Exception("B not listening at "+l.id+" "+State(b));
            if(Get<bool>(dialogue,"isTyping")){Advance();yield return null;}
            Advance();
            yield return null;
        }
        while(!DialogueManager.CanStartNewDialogue)yield return null;
        Check(In(a,"Listening") && In(b,"Listening") && Dist(startA,a.transform.position)<.02f && Dist(startB,b.transform.position)<.02f,"actors return to listening without drift");
        player.position=person.position+Vector3.right*1.8f;
        friend.TriggerInteract();
        var pos=person.position;
        t=Time.time;
        while(Time.time-t<1)yield return null;
        Check(agent.isStopped && Facing(player.position)<8 && Dist(pos,person.position)<.2f,"stops for conversation");
        while(Get<Action<bool>>(choice,"selected")==null){Advance();yield return null;}
        t=Time.unscaledTime;
        while(Time.unscaledTime-t<1)yield return null;
        Check(agent.isStopped && Dist(pos,person.position)<.2f,"wait through choice");
        Get<Button>(choice,"rest").onClick.Invoke();
        while(!DialogueManager.CanStartNewDialogue){Advance();yield return null;}
        player.position=pos+Vector3.forward*7;
        t=Time.time;
        while(Time.time-t<8 && Dist(pos,person.position)<.45f)yield return null;
        Check(tasks.CurrentStepIndex==2 && wander.enabled && Dist(pos,person.position)>.3f,"rest branch resumes wandering "+Status());
        player.position=person.position+Vector3.right*1.8f;
        yield return null;
        friend.TriggerInteract();
        while(Get<Action<bool>>(choice,"selected")==null){Advance();yield return null;}
        t=Time.unscaledTime;
        while(Time.unscaledTime-t<.36f)yield return null;
        Get<Button>(choice,"agree").onClick.Invoke();
        while(tasks.CurrentStepIndex!=3){Advance();yield return null;}
        t=Time.time;
        while(Time.time-t<3 || !DialogueManager.CanStartNewDialogue){Advance();yield return null;}
        Log("accept follow "+State(f));
        Check(!wander.enabled && Facing(player.position)<10,"accept follow "+Status());
        pos=person.position;
        player.position=target;
        t=Time.time;
        bool walked=false;var prev=pos;float maxJump=0;float logAt=Time.time+2;
        while(tasks.CurrentStepIndex!=4 || !DialogueManager.CanStartNewDialogue) {
            Advance();yield return null;
            walked |= In(f,"walk");maxJump=Mathf.Max(maxJump,Dist(prev,person.position));
            prev=person.position;
            if(Time.time>logAt){Log("Return "+Status()+" jump="+maxJump+" speed="+agent.velocity.magnitude+" remaining="+agent.remainingDistance+" angle="+Facing(player.position));logAt+=3;}
            if(Time.time-t>45)throw new Exception("Unable to reach group "+Status());
        }
        Check(walked,"walking animation after voice");
        Check(maxJump<3.2f && agent.isStopped && !wander.enabled,"arrived on foot, no warp "+Status()+" largest step "+maxJump);
        pos=person.position;
        member.TriggerInteract();
        while(tasks.CurrentStepIndex!=-1 || !DialogueManager.CanStartNewDialogue){Advance();yield return null;}
        player.position=pos+Vector3.right*7;
        t=Time.time;
        while(Time.time-t<2)yield return null;
        Check(agent.isStopped && !wander.enabled && !agent.hasPath && Dist(pos,person.position)<.05f && Facing(groupCenter)<6,"stays and faces group after finish "+Status());
        player.position=pos+(pos-groupCenter).normalized*2.2f;
        t=Time.time;
        while(Time.time-t<1)yield return null;
        Check(Facing(player.position)<8,"new approach after finish");
        t=Time.time;
        while(Time.time-t<4)yield return null;
        Check(In(f,"idle")&&In(a,"Listening")&&In(b,"Listening"),"idle on completion");
        Check(Facing(groupCenter)<6 && Dist(pos,person.position)<.05f && agent.isStopped,"no stare while lingering, stays put "+Status());
    }
}
