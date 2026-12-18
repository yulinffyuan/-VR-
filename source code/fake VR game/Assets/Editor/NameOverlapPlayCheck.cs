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
static class NameOverlapPlayCheck
{
    const string path = "Temp/NameOverlap.log";
    const string flag = "Temp/NameOverlapTest.flag";
    const string active = "NameOverlapCheck";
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
    static NameOverlapPlayCheck(){ EditorApplication.playModeStateChanged += Mode; }
    static void Mode(PlayModeStateChange change){
        if(change==PlayModeStateChange.ExitingPlayMode || change==PlayModeStateChange.EnteredEditMode){ Restore(); return; }
        if(change==PlayModeStateChange.ExitingEditMode && File.Exists(flag) && SceneManager.GetActiveScene().name=="SampleScene"){
            SessionState.SetBool(active+"direct", File.ReadAllText(flag).Trim()=="direct");
            File.Delete(flag);
            File.WriteAllText(path,"Started\n");
            foreach (string k in keys) SessionState.SetInt(active+k,PlayerPrefs.HasKey(k)?PlayerPrefs.GetInt(k):int.MinValue);
            SessionState.SetBool(active,true);
            PlayerPrefs.SetInt("SelectedDefect",10);
            PlayerPrefs.SetInt("VRMode",0);
            PlayerPrefs.SetInt("TouchEnabled",0);
            PlayerPrefs.SetInt("DebugMode",0);
        }
        if(change!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(active,false))return;
        routine = Run();
        frame = -1;
        until = Time.realtimeSinceStartup + 160;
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
    static LostUsbPhrasePanel panel;
    static RectTransform shade;
    static InteractableObject npc,good,bad;
    static LostUsbDialogueDatabase db;
    static bool Talking=>Read<bool>(dm,"isOpen");
    static bool Puzzle=>shade.gameObject.activeSelf;
    static int Picks=>Read<List<int>>(Read<object>(panel,"round"),"Picks").Count;
    static IEnumerable Talk(InteractableObject obj,int step,string required=null)
    {
        if(obj){
            while(!DialogueManager.CanStartNewDialogue)yield return null;
            obj.TriggerInteract();
        }
        if(!Talking)throw new Exception("Dialogue expected at "+step);
        string prev="", all="";
        for(int i=0;i<50 && Talking;i++){
            string str=Read<string>(dm,"currentFullText");
            if(str!=prev){
                prev=str;all+=str+" | ";
                if(str.Contains("就在") ||str.StartsWith("是")||str.Contains("我寫給你")||str.Contains("謝謝你")){
                    var src=Read<AudioSource>(PerceptualAudioManager.Instance,"voiceSource");
                    Check(src.clip!=null && src.clip.name=="test only","bound voice "+str);
                    if(str.Contains("就在"))Check(Read<AudioSource>(PerceptualAudioManager.Instance,"secondVoice")?.clip==src.clip,"overlap name prepared");
                }
            }
            yield return null;
            dm.AdvanceDialogue();
        }
        Log("LINES "+all);
        yield return null;
        Check(!Talking && tm.CurrentStepIndex==step && (required==null||all.Contains(required)),"dialogue -> "+step+" "+required);
    }
    static Button Btn(string name){
        var b=shade.GetComponentsInChildren<Button>().FirstOrDefault(x=>x.name==name);
        if(!b||!b.IsInteractable())throw new Exception("unavailable "+name);
        return b;
    }
    static IEnumerable Press(params string[] names){
        foreach(string name in names){
            yield return null;
            var target=Btn(name);
            EventSystem.current.SetSelectedGameObject(target.gameObject);
            ExecuteEvents.Execute(target.gameObject,new BaseEventData(EventSystem.current),ExecuteEvents.submitHandler);
        }
        yield return null;
    }
    static IEnumerable Photo(string name){
        for(int i=0;i<6;i++)yield return null;
        ScreenCapture.CaptureScreenshot("Temp/nominal-"+name+".png");
        for(int i=0;i<4;i++)yield return null;
        foreach(var label in shade.GetComponentsInChildren<TMP_Text>()){
            if(label.isTextOverflowing)Log("OVERFLOW "+label.transform.parent.name+" "+label.text);
        }
    }
    static void Targets(){
        Canvas.ForceUpdateCanvases();
        var all=shade.GetComponentsInChildren<Button>().Where(x=>x.interactable).ToList();
        var reached=new HashSet<Button>{Btn("Piece0")};
        for(int i=0;i<all.Count;i++)foreach(var b in reached.ToList()){
            var n=b.navigation;
            foreach(var a in new[]{n.selectOnUp,n.selectOnDown,n.selectOnRight,n.selectOnLeft})if(a is Button bb)reached.Add(bb);
        }
        Log("NAV missed "+string.Join(",",all.Where(b=>!reached.Contains(b)).Select(b=>b.name)));
        if(PlayerPrefs.GetInt("VRMode",0)!=0)return;
        foreach(var b in all){
            var r=(RectTransform)b.transform;
            var data=new PointerEventData(EventSystem.current){position=RectTransformUtility.WorldToScreenPoint(null,r.TransformPoint(r.rect.center))};
            var hits=new List<RaycastResult>();
            EventSystem.current.RaycastAll(data,hits);
            if(hits.Count==0||hits[0].gameObject!=b.gameObject)Log("HIT FAILED "+b.name+" top "+string.Join("/",hits.Select(x=>x.gameObject.name)));
        }
        Check(all.Count>1,"checked "+all.Count+" targets");
    }
    static IEnumerable CloseNote(){
        Check(note.IsOpen,"note visible");
        while(Time.unscaledTime-Read<float>(note,"openedAt")<.32f)yield return null;
        Read<RectTransform>(note,"sheet").GetComponentInChildren<Button>().onClick.Invoke();
        yield return null;
        Check(!note.IsOpen,"closed note");
    }
    static IEnumerable Mode(bool touch,bool vr){
        PlayerPrefs.SetInt("TouchEnabled",touch?1:0);
        PlayerPrefs.SetInt("VRMode",vr?1:0);
        GameModeManager.Instance.ApplyCurrentModes();
        for(int i=0;i<8;i++)yield return null;
        Check(Puzzle && !dm.touchUICanvas.activeInHierarchy && DialogueManager.IsDialogueOpen,"modal touch="+touch+" vr="+vr);
        Targets();
    }
    static TextMeshProUGUI Echo() {
        var layers = dm.dialogueBodyText.GetComponentsInChildren<TextMeshProUGUI>();
        return layers.FirstOrDefault(x=>x.name=="OverlappingNameText");
    }
    static IEnumerable NameTest(StudentNameDatabase copy, StudentNameDatabase.Student person, StudentNameDatabase.Student heard, string mode){
        var intro=copy.dialogues.intro;
        var item=intro.Single(x=>x.sound==LostUsbDialogueDatabase.Sound.Instruction);
        string original=item.content;
        string a=person.fullName, b=heard.fullName;
        var clip=person.instructionClip;
        var other=heard.overlapNameClip;
        var offset=person.nameStartSeconds;
        var gain=copy.nameOverlayOpacity;
        bool mute=mode=="silent";
        if(mute){
            person.instructionClip=null; heard.overlapNameClip=null;
            person.fullName="鈴木結衣"; heard.fullName="佐藤葵";
        }else{
            person.fullName="佐藤葵"; heard.fullName="高橋美咲";
            person.nameStartSeconds=.63f;
            heard.overlapNameClip=AudioClip.Create("name only",44100,1,44100,false);
            if(mode=="skip")item.content="<color=#FFD659>就在</color>{錯誤姓名}的座位上，拜託你了！";
            if(mode=="off")copy.nameOverlayOpacity=0f;
        }
        object[] args={intro,null,null,null,false};
        c.GetType().GetMethod("Play",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(c,args);
        for(int i=0;i<12 && !dm.dialogueBodyText.text.Contains("座位上");i++){
            yield return null;
            dm.AdvanceDialogue();
        }
        var body=dm.dialogueBodyText;
        Check(Talking && body.text.Contains(heard.fullName) && !body.text.Contains(person.fullName),"line "+mode+" "+body.text);
        float start=Time.time;
        yield return null;
        var mgr=PerceptualAudioManager.Instance;
        var voice=Read<AudioSource>(mgr,"voiceSource");
        var second=Read<AudioSource>(mgr,"secondVoice");
        if(mode=="skip" || mode=="off"){
            dm.AdvanceDialogue(); yield return null;
            Check(!Read<bool>(dm,"isTyping") && !Echo(),"skip before cue");
            if(mode=="off"){
                while(Time.time-start<1f)yield return null;
                Check(second && second.isPlaying && !Echo(),"visual off, audio on");
            }
        }
        if(mode!="off"){
            while((!Echo() || Echo().alpha<.30f) && Time.time-start<2.5f){
                if(mode!="skip" && Time.time-start<.25f && body.maxVisibleCharacters>2)throw new Exception("early name "+body.maxVisibleCharacters);
                yield return null;
            }
            var label=Echo();
            Check(label && label.text==person.fullName && !label.raycastTarget,"overlay live "+mode+" "+(Time.time-start));
            Check(body.maxVisibleCharacters>=2+heard.fullName.Length,"full name visible");
            if(!mute)Check(second&&second.isPlaying&&voice.isPlaying&&second.time<.55f,"second voice and overlay aligned");
            if(mode!="skip"){
                float mid=Time.time+.44f;
                while(Time.time<mid)yield return null;
                Check(Echo() && label.alpha>.40f,"visible at midpoint");
                ScreenCapture.CaptureScreenshot("Temp/name-overlap-"+mode+".png");
                yield return null;
                Log("BODY "+body.text+" "+body.fontSize+" "+body.textInfo.characterInfo[2].origin+" "+body.textInfo.characterInfo[1+heard.fullName.Length].xAdvance+" baseline "+body.textInfo.characterInfo[2].baseLine);
                Log("LABEL "+label.text+" "+label.fontSize+" "+label.rectTransform.localPosition+" "+label.rectTransform.localScale+" "+label.textBounds+" "+label.alpha);
                var pause=Object.FindAnyObjectByType<PauseMenuManager>();
                pause.TogglePause();
                yield return null;
                yield return null;
                var paused=label.alpha;
                for(int i=0;i<10;i++)yield return null;
                Check(PauseMenuManager.IsMenuOpen && label && Mathf.Abs(label.alpha-paused)<.02f,"paused "+mode);
                pause.ResumeGame();yield return null;
                while(Echo() && Time.time-start<3f)yield return null;
                Check(!Echo()&&body.text.Contains(heard.fullName)&&!Read<bool>(dm,"isTyping"),"faded to heard name "+mode);
            }
        }
        if(Read<bool>(dm,"isTyping")){dm.AdvanceDialogue();yield return null;}
        dm.AdvanceDialogue(); yield return null;
        Check(!Talking && !Echo() && !Read<AudioSource>(mgr,"voiceSource").isPlaying,"cleanup "+mode);
        person.fullName=a;heard.fullName=b;person.instructionClip=clip;heard.overlapNameClip=other;person.nameStartSeconds=offset;item.content=original;copy.nameOverlayOpacity=gain;
        for(int i=0;i<7;i++)yield return null;
    }
    static IEnumerator Run(){
        for(int i=0;i<12;i++)yield return null;
        c=Object.FindAnyObjectByType<LostUsbTaskController>();
        dm=DialogueManager.Instance;
        tm=TaskManager.Instance;
        Check(c && c.enabled && dm && tm && tm.CurrentStepIndex==0,"mode 10");
        dm.retriggerCooldownSeconds=.04f;
        npc=Read<InteractableObject>(c,"receptionist");
        good=Read<InteractableObject>(c,"actualDesk"); bad=Read<InteractableObject>(c,"heardDesk");
        note=Read<WrittenNotePanel>(c,"note");
        panel=Read<LostUsbPhrasePanel>(c,"phrases"); shade=Read<RectTransform>(panel,"shade");
        db=Read<StudentNameDatabase>(c,"studentNames").dialogues;
        Check(db.acceptPuzzle.enabled && db.confirmPuzzle.help.Count==2 && db.confirmPuzzle.main.fragments.Count==9 && db.returnPuzzle.enabled,"all puzzles deserialized");
        var silent=AudioClip.Create("test only",88200,1,44100,false);
        var voiceCopy=Object.Instantiate(Read<StudentNameDatabase>(c,"studentNames"));
        var actual=Read<StudentNameDatabase.Student>(c,"actual");var heard=Read<StudentNameDatabase.Student>(c,"heard");
        voiceCopy.dialogues=Object.Instantiate(db);
        var mock=new SerializedObject(voiceCopy.dialogues);
        mock.FindProperty("acceptPuzzle.before").GetArrayElementAtIndex(1).FindPropertyRelative("content").stringValue="我想去幫忙。";
        mock.FindProperty("acceptPuzzle.main.fragments").GetArrayElementAtIndex(2).FindPropertyRelative("text").stringValue="好啊，";
        mock.ApplyModifiedPropertiesWithoutUndo();
        int first=Array.IndexOf(Read<StudentNameDatabase>(c,"studentNames").students,actual);
        int second=Array.IndexOf(Read<StudentNameDatabase>(c,"studentNames").students,heard);
        voiceCopy.students[first].instructionClip=silent;
        voiceCopy.students[second].overlapNameClip=silent;
        voiceCopy.students[first].confirmationClip=silent;
        voiceCopy.writeReply=silent;voiceCopy.thanks=silent;
        foreach(var pair in new Dictionary<string,object>{{"actual",voiceCopy.students[first]},{"heard",voiceCopy.students[second]},{"studentNames",voiceCopy}})
            c.GetType().GetField(pair.Key,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(c,pair.Value);
        var player=Read<PlayerMovement>(c,"player");
        Vector3 delta=Vector3.ProjectOnPlane(npc.transform.position-player.transform.position,Vector3.up);
        if(delta.magnitude>2f)player.transform.position+=delta.normalized*(delta.magnitude-2.3f);
        for(int i=0;i<5;i++)yield return null;
        Check(voiceCopy.silentOverlapSeconds>.5f&&voiceCopy.nameOverlayOpacity>.2f,"default settings");
        foreach(string mode in new[]{"silent","audio","skip","off"})
            foreach(var x in NameTest(voiceCopy,voiceCopy.students[first],voiceCopy.students[second],mode))yield return null;
        foreach(var x in Talk(npc,0,"我想去幫忙。"))yield return null;
        Check(Puzzle && !dm.touchUICanvas.activeInHierarchy && !DialogueManager.CanStartNewDialogue && Picks==0,"intro empty and locked");
        Targets();
        foreach(var x in Press("Piece2","Piece3","Piece0","Speak"))yield return null;
        Check(Read<TMP_Text>(panel,"sentence").text=="好啊，我現在就去找。","intro sentence");
        foreach(var x in Press("Edit","Undo","Piece0","Speak","Continue"))yield return null;
        Check(tm.CurrentStepIndex==1 && !Puzzle,"intro");
        var seats=Read<Dictionary<InteractableObject,string>>(c,"seats");
        Check(tm.GetCurrentStepData().stepDescription.Contains(seats[bad]),"wrong name");
        foreach(var x in Talk(good,1))yield return null;
        foreach(var x in Talk(bad,2))yield return null;
        foreach(var x in Talk(npc,2,"展覽的作品也要寫名字"))yield return null;
        Check(Puzzle && Picks==0 && !note.IsOpen,"confirmation");
        foreach(var x in Press("Piece2","Piece6","Piece0","Picked0"))yield return null;
        Check(Picks==2,"remove one");

        Targets();

        foreach(var x in Press("History"))yield return null;
        foreach(var x in Talk(null,2,"怎麼了"))yield return null;
        Check(Puzzle && Picks==2,"history preserves selection");
        foreach(var x in Mode(true,false))yield return null;

        foreach(var x in Mode(false,true))yield return null;

        foreach(var x in Mode(false,false))yield return null;
        var pause=Object.FindAnyObjectByType<PauseMenuManager>();
        pause.TogglePause();yield return null;
        Btn("Piece1").onClick.Invoke();
        Check(PauseMenuManager.IsMenuOpen && Picks==2,"pause blocked click");
        pause.ResumeGame(); yield return null;
        foreach(var x in Press("Help"))yield return null;
        foreach(var x in Talk(null,2,"慢慢來"))yield return null;
        foreach(var x in Press("Help"))yield return null;
        Check(Picks==2,"help return preserves");
        foreach(var x in Press("Piece1","Piece5","Piece3","Piece8"))yield return null;
        Check(Read<bool>(Read<object>(panel,"round"),"Valid"),"valid");

        Targets();
        foreach(var x in Press("Speak"))yield return null;
        Check(Read<TMP_Text>(panel,"sentence").text=="我剛才去教室找了，沒找到隨身碟。可以再說一次是誰的座位嗎？","complete question");
        Check((bool)Read<object>(panel,"round").GetType().GetProperty("Accepted").GetValue(Read<object>(panel,"round")),"main answer matches");
        if(SessionState.GetBool(active+"direct",false)){
            foreach(var x in Press("Continue"))yield return null;
        }else{
        foreach(var x in Press("Edit","Undo","Piece0","Speak","Continue"))yield return null;
        foreach(var x in Talk(null,2,"名字，對嗎"))yield return null;
        foreach(var x in Press("Help"))yield return null;
        Check(Picks==6,"partial question skip and return");
        foreach(var x in Press("Piece1","Speak","Continue"))yield return null;
        foreach(var x in Talk(null,2,"慢慢來"))yield return null;
        foreach(var x in Press("Piece0","Piece1","Speak","Continue"))yield return null;
        Check(Picks==2 && Puzzle,"gentle suggestion");
        foreach(var x in Press("Speak","Continue"))yield return null;
        foreach(var x in Talk(null,2,"名字，對嗎"))yield return null;
        foreach(var x in Press("Piece1","Piece2","Piece0","Speak","Continue"))yield return null;
        }
        foreach(var x in Talk(null,3,seats[good]))yield return null;
        Check(tm.GetCurrentStepData().stepDescription.Contains(seats[bad]),"wrong task title kept");
        foreach(var x in CloseNote())yield return null;
        foreach(var x in Talk(npc,3,seats[good]))yield return null;
        foreach(var x in CloseNote())yield return null;
        foreach(var x in Talk(bad,3))yield return null;
        foreach(var x in Talk(good,4))yield return null;
        foreach(var x in Talk(npc,4,"檔案的名字"))yield return null;
        foreach(var x in Press("Piece2","Piece5","Piece1","Piece3","Speak","Continue"))yield return null;
        foreach(var x in Talk(null,-1,"謝謝你"))yield return null;
        Check(tm.IsTaskCompleted && !Puzzle && !note.IsOpen && !DialogueManager.IsDialogueOpen,"completed");
        Check(db.acceptPuzzle.main.fragments[2].text=="好，"&&db.acceptPuzzle.before[1].content!="我想去幫忙。","editor changes tested on copy only");
    }
}
