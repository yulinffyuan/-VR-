using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEditor;
using TMPro;
using Object = UnityEngine.Object;

[InitializeOnLoad]
static class UsbPlayProbe
{
    const string path = "Temp/usb-report.txt";
    const string flag = "Temp/UsbTest.flag";
    const string active = "LostUsbProbe";
    static readonly string[] keys = { "SelectedDefect", "TouchEnabled", "VRMode", "DebugMode" };
    static IEnumerator routine;
    static int frame;
    static float until;
    static DialogueManager dm;
    static TaskManager tm;
    static LostUsbTaskController c;
    static WrittenNotePanel note;
    static T Read<T>(object o,string key) => (T)o.GetType().GetField(key,BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance).GetValue(o);
    static void Log(string s) => File.AppendAllText(path, s+"\n");
    static void Check(bool b,string s){ if (!b) throw new Exception(s); Log("PASS "+s); }
    static UsbPlayProbe(){
        EditorApplication.playModeStateChanged += Mode;
        EditorApplication.delayCall += () => {
            if(EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(flag)) return;
            foreach(var n in new[]{"StudentNamesTC","DialogueTC","GuideTC","DefectSelectTC"}){
                string file="Assets/TmpFont/"+n+" SDF.asset";
                AssetDatabase.ImportAsset(file, ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);
                var f=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(file);
                Debug.Log("USBFont "+n+" "+f.HasCharacter('咲',true)+" "+f.characterTable.Count+" "+String.Join(",",f.fallbackFontAssetTable.Select(x=>x?x.name:"null")));
            }
        };
    }
    static void Mode(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingPlayMode || change == PlayModeStateChange.EnteredEditMode) {Restore();return;}
        if (change != PlayModeStateChange.EnteredPlayMode || !File.Exists(flag)) return;
        File.Delete(flag);
        File.WriteAllText(path,"Started\n");
        foreach (string k in keys) SessionState.SetInt(active+k,PlayerPrefs.HasKey(k)?PlayerPrefs.GetInt(k):int.MinValue);
        SessionState.SetBool(active,true);
        routine = Run();
        frame = -1;
        until = Time.realtimeSinceStartup + 150;
        EditorApplication.update += Tick;
    }
    static void Restore(){
        EditorApplication.update -= Tick;
        if(!SessionState.GetBool(active,false))return;
        foreach(string k in keys){
            int v=SessionState.GetInt(active+k,int.MinValue);
            if(v==int.MinValue)PlayerPrefs.DeleteKey(k);else PlayerPrefs.SetInt(k,v);
        }
        SessionState.SetBool(active,false);
        Log("Restored");
    }
    static void Tick()
    {
        try {
            if(Time.realtimeSinceStartup>until)throw new Exception("Timeout");
            if(frame==Time.frameCount)return;
            frame=Time.frameCount;
            if(routine.MoveNext())return;
            Log("FINISHED");
        } catch(Exception e){ Log("FAIL "+e); }
        Restore();
        EditorApplication.isPlaying=false;
    }
    static int Rows() => tm.taskStepsText.transform.parent.parent.Cast<Transform>().Count(x=>x.gameObject.activeSelf);
    static IEnumerator Talk(InteractableObject obj, int next, bool auto=true)
    {
        for(int i=0;i<100 && !DialogueManager.CanStartNewDialogue;i++)yield return null;
        obj.TriggerInteract();
        if (!Read<bool>(dm,"isOpen"))throw new Exception("Cannot talk to "+obj.name);
        for(int i=0; i<30 && Read<bool>(dm,"isOpen");i++){
            yield return null;
            dm.AdvanceDialogue();
        }
        yield return null;
        Check(tm.CurrentStepIndex==next && Rows()==(next==-1 ? 5 : next+1),obj.name+" -> "+tm.CurrentStepIndex+" rows "+Rows());
    }
    static IEnumerator Run(){
        PlayerPrefs.SetInt("SelectedDefect",10);
        PlayerPrefs.SetInt("TouchEnabled",1);
        PlayerPrefs.SetInt("VRMode",0);
        PlayerPrefs.SetInt("DebugMode",0);
        var info=GameObject.Find("Schizophrenia")?.GetComponent<DefectButtonInfoTrigger>();
        if (info){
            info.infoPanel.ShowInfo(info.infoData, (RectTransform)info.transform);
            Check(info.infoData.description.Contains("心理疾病"),"info updated");
            for(int i=0;i<15;i++)yield return null;
            ScreenCapture.CaptureScreenshot("Temp/info-verify.png");
            for(int i=0;i<4;i++)yield return null;
        }
        var scene=SceneManager.LoadSceneAsync("SampleScene");
        while (!scene.isDone)yield return null;
        for(int i=0;i<12;i++)yield return null;
        c=Object.FindAnyObjectByType<LostUsbTaskController>();
        dm=DialogueManager.Instance;
        tm=TaskManager.Instance;
        Check(c && c.enabled && dm && tm && tm.CurrentStepIndex==0 && Rows()==1,"loaded mode 10");
        Check(!Object.FindAnyObjectByType<HallucinationDirector>() && !Object.FindAnyObjectByType<PsychosisWhisperDirector>() && !Object.FindAnyObjectByType<BurstEventManager>(),"old directors off");
        var npc=Read<InteractableObject>(c,"receptionist");
        var good=Read<InteractableObject>(c,"actualDesk");
        var bad=Read<InteractableObject>(c,"heardDesk");
        var seats=Read<Dictionary<InteractableObject,string>>(c,"seats");
        note=Read<WrittenNotePanel>(c,"note");
        Log("NPC "+npc.name+" actual "+seats[good]+" heard "+seats[bad]+" desks "+seats.Count);
        Check(seats.Count==41 && seats.Values.Distinct().Count()==41 && good!=bad && good.GetCurrentPrompt().Contains(seats[good]),"seat names");
        Log("fonts "+dm.dialogueBodyText.font.name+" / "+tm.taskStepsText.font.name+" "+dm.dialogueBodyText.font.HasCharacter('咲',true)+" "+tm.taskStepsText.font.HasCharacter('咲',true));
        Check(dm.dialogueBodyText.font.HasCharacter('咲',true) && tm.taskStepsText.font.HasCharacter('咲',true),"font coverage");
        Check(Read<UnityEngine.InputSystem.InputAction>(note,"reviewAction").enabled,"review enabled");
        tm.CompleteCurrentStep();
        Check(tm.CurrentStepIndex==0,"foreign complete blocked");
        IEnumerator t=Talk(npc,1);while(t.MoveNext())yield return null;
        var first=tm.GetCurrentStepData();
        Check(first.stepDescription.Contains(seats[bad]) && first.waypointTarget.IsChildOf(bad.transform),"wrong name and marker");
        t=Talk(good,1);while(t.MoveNext())yield return null;
        t=Talk(bad,2);while(t.MoveNext())yield return null;
        t=Talk(bad,2);while(t.MoveNext())yield return null;
        t=Talk(npc,3);while(t.MoveNext())yield return null;
        var target=tm.GetCurrentStepData();
        Check(note.IsOpen && target.stepDescription.Contains(seats[bad]) && !target.stepDescription.Contains(seats[good]) &&
              target.waypointTarget.name.Contains("classroom") && target.showThroughWallGuide,"note with wrong task name + classroom guide");
        var root=Read<RectTransform>(note,"sheet");
        Check(root.GetComponentsInChildren<TMP_Text>().Any(x=>x.text==seats[good]),"correct paper");
        yield return null;
        for(int i=0;i<16;i++)yield return null;
        ScreenCapture.CaptureScreenshot("Temp/note-verify.png");
        for(int i=0;i<10 || Time.unscaledTime-Read<float>(note,"openedAt")<.3f;i++) yield return null;
        root.GetComponentInChildren<Button>().onClick.Invoke();
        Check(!note.IsOpen,"closed");
        for(int i=0;i<8||!DialogueManager.CanStartNewDialogue;i++)yield return null;
        ScreenCapture.CaptureScreenshot("Temp/review-verify.png");
        for(int i=0;i<4;i++)yield return null;
        var row=Read<RectTransform>(note,"reviewRow");
        var touch=Read<RectTransform>(note,"touchTarget");
        var ev=EventSystem.current;
        var results=new List<RaycastResult>();
        Vector2 screen=row.TransformPoint(row.rect.center);
        ev.RaycastAll(new PointerEventData(ev){position=screen},results);
        Log("touch "+screen+" "+touch.rect+" hit "+String.Join(",",results.Select(x=>x.gameObject.name)));
        Check(results.Count>0 && results[0].gameObject.GetComponent<Button>() && results[0].gameObject.name.StartsWith("ReviewNote"),"touch review hit");
        results[0].gameObject.GetComponent<Button>().onClick.Invoke();
        Check(note.IsOpen,"review note");
        while(Time.unscaledTime-Read<float>(note,"openedAt")<.3f)yield return null;
        root.GetComponentInChildren<Button>().onClick.Invoke();
        t=Talk(npc,3);while(t.MoveNext())yield return null;
        Check(note.IsOpen,"repeat confirmation");
        while(Time.unscaledTime-Read<float>(note,"openedAt")<.3f)yield return null;
        root.GetComponentInChildren<Button>().onClick.Invoke();
        t=Talk(bad,3);while(t.MoveNext())yield return null;
        var player=Read<PlayerMovement>(c,"player");
        var pos=player.transform.position;
        player.transform.position=good.transform.position+Vector3.up;
        for(int i=0;i<4;i++)yield return null;
        Check(!target.showThroughWallGuide,"classroom marker hidden");
        player.transform.position=pos;
        t=Talk(good,4);while(t.MoveNext())yield return null;
        t=Talk(good,4);while(t.MoveNext())yield return null;
        t=Talk(npc,-1);while(t.MoveNext())yield return null;
        Check(tm.IsTaskCompleted && !row.gameObject.activeSelf,"completed and paper removed");
        var pam=PerceptualAudioManager.Instance;
        var silent=AudioClip.Create("silence",88200,1,44100,false);
        pam.PlayNpcVoice(silent);
        typeof(PerceptualAudioManager).GetMethod("OverlapSpokenName",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(pam,new object[]{silent,.1f,.32f,.68f});
        float now=Time.unscaledTime;
        while(Time.unscaledTime-now<.45f)yield return null;
        var second=Read<AudioSource>(pam,"secondVoice");
        Check(second && second.isPlaying && second.volume>0,"simulated overlay");
        pam.PlayNpcVoice(null);
        Check(!second.isPlaying && !second.clip,"cancelled on skip");
        Object.Destroy(silent);
        PlayerPrefs.SetInt("SelectedDefect",0);
        PlayerPrefs.SetInt("TouchEnabled",0);
        scene=SceneManager.LoadSceneAsync("SampleScene");
        while(!scene.isDone)yield return null;
        for(int i=0;i<8;i++)yield return null;
        tm=TaskManager.Instance;
        Check(!Object.FindAnyObjectByType<LostUsbTaskController>().enabled && Rows()==1 && !Object.FindAnyObjectByType<WrittenNotePanel>(),"normal task");
        tm.CompleteCurrentStep();
        Check(Rows()==2,"normal two rows");
        foreach (var prof in tm.taskProfiles.Where(x=>x.defectId!=10)){
            tm.LoadTaskForDefect(prof.defectId);
            Check(Rows()==1,"mode "+prof.defectId+" visible one");
        }
        PlayerPrefs.SetInt("SelectedDefect",10);
        PlayerPrefs.SetInt("VRMode",1);
        scene=SceneManager.LoadSceneAsync("SampleScene");
        while (!scene.isDone)yield return null;
        for (int i=0;i<14;i++)yield return null;
        c=Object.FindAnyObjectByType<LostUsbTaskController>();
        tm=TaskManager.Instance; dm=DialogueManager.Instance;
        note=Read<WrittenNotePanel>(c,"note");
        npc=Read<InteractableObject>(c,"receptionist");
        good=Read<InteractableObject>(c,"actualDesk");
        bad=Read<InteractableObject>(c,"heardDesk");
        Log("VR "+good.GetCurrentPrompt()+" "+bad.GetCurrentPrompt());
        var a=Read<StudentNameDatabase.Student>(c,"actual");
        var h=Read<StudentNameDatabase.Student>(c,"heard");
        var oldA=a.instructionClip;
        var oldH=h.overlapNameClip;
        var firstClip=AudioClip.Create("instruction",132300,1,44100,false);
        var overlapClip=AudioClip.Create("overlap",66150,1,44100,false);
        a.instructionClip=firstClip;
        h.overlapNameClip=overlapClip;
        try{
            npc.TriggerInteract();
            for(int i=0;i<14 && Read<string>(dm,"currentFullText").Contains(h.fullName)==false;i++){
                yield return null;
                dm.AdvanceDialogue();
            }
            Check(Read<string>(dm,"currentFullText").Contains(h.fullName),"different name subtitle");
            var voice=PerceptualAudioManager.Instance;
            var primary=Read<AudioSource>(voice,"voiceSource");
            var overlay=Read<AudioSource>(voice,"secondVoice");
            Check(primary.clip==firstClip && overlay.clip==overlapClip && !overlay.isPlaying,"instruction and scheduled overlay");
            now=Time.unscaledTime;
            while(Time.unscaledTime-now<.8f)yield return null;
            Check(overlay.isPlaying && primary.isPlaying && primary.volume+overlay.volume<=1.001f,"two voices simultaneous");
            for(int i=0;i<4 && Read<bool>(dm,"isOpen");i++){ yield return null; dm.AdvanceDialogue();}
            Check(!overlay.isPlaying && tm.CurrentStepIndex==1,"voice ends on dialogue close");
        }finally{a.instructionClip=oldA;h.overlapNameClip=oldH;}
        t=Talk(bad,2);while(t.MoveNext())yield return null;
        t=Talk(npc,3);while(t.MoveNext())yield return null;
        for(int i=0;i<18;i++)yield return null;
        var vrSheet=Read<RectTransform>(note,"sheet");
        Check(note.IsOpen && vrSheet.GetComponentInParent<Canvas>().rootCanvas.renderMode==RenderMode.WorldSpace,"VR paper on world canvas");
        ScreenCapture.CaptureScreenshot("Temp/vr-verify.png");
        for(int i=0;i<4;i++)yield return null;
        vrSheet.GetComponentInChildren<Button>().onClick.Invoke();
        t=Talk(good,4);while(t.MoveNext())yield return null;
        t=Talk(npc,-1);while(t.MoveNext())yield return null;
        Check(tm.IsTaskCompleted,"VR completed without reviewing note");
    }
}
