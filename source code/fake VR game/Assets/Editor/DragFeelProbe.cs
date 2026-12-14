using System;
using System.IO;
using System.Reflection;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEditor;
using Phase=UnityEngine.InputSystem.TouchPhase;

[InitializeOnLoad]
static class DragFeelProbe
{
    const string log="Temp/look-results.txt", ticket="Temp/run-look-tests";
    static void Log(string s)=>File.AppendAllText(log,s+"\n");
    static DragFeelProbe(){ EditorApplication.update+=Boot; }
    static MagicWindowCamera cam;
    static Touchscreen screen;
    static Mouse mouse;
    static int failures;
    static double checkAt;
    const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static T Read<T>(string key)=>(T)typeof(MagicWindowCamera).GetField(key,flags).GetValue(cam);
    static void Set(string key,object v)=>typeof(MagicWindowCamera).GetField(key,flags).SetValue(cam,v);
    static void StopIfBad(bool ok,string s){ if(!ok){failures++;Log("FAIL "+s);} }
    static void Boot(){
        if(!EditorApplication.isPlaying||EditorApplication.isCompiling||EditorApplication.timeSinceStartup<checkAt||Time.frameCount<18)return;
        checkAt=EditorApplication.timeSinceStartup+.3;
        if(SceneManager.GetActiveScene().name!="SampleScene"||!File.Exists(ticket))return;
        File.Delete(ticket); failures=0;
        cam=UnityEngine.Object.FindAnyObjectByType<MagicWindowCamera>();
        Log("START "+DateTime.Now.ToString("HH:mm:ss"));
        cam.StartCoroutine(Run());
    }
    static void Touch(int id,Phase p,Vector2 pos){
        InputSystem.QueueStateEvent(screen,new TouchState{touchId=id,phase=p,position=pos,pressure=p==Phase.Ended?0:1});
    }
    static void MouseMove(Vector2 pos,bool down){
        InputSystem.QueueStateEvent(mouse,new MouseState{position=pos,buttons=(ushort)(down?1:0)});
    }
    static float yaw=>Read<float>("joystickYaw");
    static float pitch=>Read<float>("joystickPitch");
    static int id=>MagicWindowCamera.ActiveLookTouchId;
    static float sens=>Read<float>("currentTouchSensitivity");
    static IEnumerator Settle(){
        for(int j=0;j<48&&Read<Vector2>("pendingLookDegrees").sqrMagnitude>.0000001f;j++)yield return null;
        yield return null;
    }
    static IEnumerator Run(){
        var start=new Vector2(.67f*Screen.width,.65f*Screen.height);
        var left=new Vector2(.15f*Screen.width,.32f*Screen.height);
        float cfg=cam.touchSmoothingTime;
        float time=Time.captureDeltaTime;
        Log($"size {Screen.width}x{Screen.height} sens={sens} smoothing={cfg} touch={Read<bool>("isTouchEnabled")}");
        try{
            if(!Read<bool>("isTouchEnabled")){
                Set("isTouchEnabled",true);Set("isVRMode",false);
                typeof(MagicWindowCamera).GetMethod("SetTouchTracking",flags).Invoke(cam,new object[]{true});
                var joy=UnityEngine.Object.FindAnyObjectByType<DynamicVirtualJoystick>(FindObjectsInactive.Include);
                joy.GetComponentInParent<Canvas>(true).gameObject.SetActive(true);
            }
            screen=InputSystem.AddDevice<Touchscreen>();
            mouse=InputSystem.AddDevice<Mouse>();
            yield return null;
            yield return null;
            int next=67;
            foreach(float fps in new float[]{30,60,120}){
                Time.captureDeltaTime=1/fps;
                yield return null;yield return null;
                float prevNoise=0;
                foreach(float sm in new float[]{0,cfg}){
                    cam.touchSmoothingTime=sm;
                    cam.Recenter();int who=next++;
                    Touch(who,Phase.Began,start);yield return null;
                    StopIfBad(id==who,$"missing start {id} expected {who}");
                    float noise=0,prevStep=0,maxLag=0;
                    Vector2 pos=start;
                    for(int k=0;k<24;k++){
                        var before=yaw;
                        if(k%2==0){
                            pos+=new Vector2(10,2);
                            Touch(who,Phase.Moved,pos);
                        }
                        yield return null;
                        var step=yaw-before;
                        if(k>=6)noise+=Mathf.Abs(step-prevStep);
                        prevStep=step;
                        maxLag=Mathf.Max(maxLag,Mathf.Abs((pos.x-start.x)*sens-yaw));
                    }
                    pos+=new Vector2(2,1);
                    Touch(who,Phase.Ended,pos);yield return null;
                    yield return Settle();
                    Log($"fps {fps} dt {Time.unscaledDeltaTime:F5} sm={sm} final=({yaw:F3},{pitch:F3}) expected=({122*sens:F3},{-25*sens:F3}), step variation={noise/18:F4} maxLag={maxLag:F3}");
                    StopIfBad(Mathf.Abs(yaw-122*sens)<.01f&&Mathf.Abs(pitch+25*sens)<.01f&&id==-1,"distance or end");
                    StopIfBad(maxLag<=2.01f,"lag");
                    if(sm==0)prevNoise=noise;
                    else StopIfBad(noise<prevNoise*.9f,"irregular sampling");
                }
            }
            Time.captureDeltaTime=1f/60f;
            cam.Recenter();
            Touch(17,Phase.Began,left);yield return null;
            Touch(18,Phase.Began,start);yield return null;
            Touch(17,Phase.Moved,left+Vector2.up*40);Touch(18,Phase.Moved,start+new Vector2(32,-10));yield return null;
            Log($"left-first joystick={DynamicVirtualJoystick.ActiveJoystickTouchId}, camera={id}");
            StopIfBad(id==18&&DynamicVirtualJoystick.ActiveJoystickTouchId==17,"dual left first");
            Touch(17,Phase.Ended,left+Vector2.up*40);yield return null;
            Touch(18,Phase.Moved,left);yield return null;
            StopIfBad(id==18&&DynamicVirtualJoystick.ActiveJoystickTouchId==-1,"crossing into left zone");
            Touch(18,Phase.Canceled,left);yield return null;
            StopIfBad(id!=-1||Read<Vector2>("pendingLookDegrees")==Vector2.zero,"cancel residue");
            StopIfBad(id==-1,"cancel release");
            cam.Recenter();
            Touch(19,Phase.Began,start);yield return null;
            Touch(20,Phase.Began,left);yield return null;
            Log($"right-first joystick={DynamicVirtualJoystick.ActiveJoystickTouchId}, camera={id}");
            StopIfBad(id==19&&DynamicVirtualJoystick.ActiveJoystickTouchId==20,"dual right first");
            Touch(19,Phase.Moved,start+new Vector2(86,0));yield return null;
            StopIfBad(Mathf.Abs(yaw-86*sens)>2.01f||yaw<=0?false:true,"fast swipe");
            Touch(19,Phase.Ended,start+new Vector2(86,0));yield return null;
            StopIfBad(id==-1&&DynamicVirtualJoystick.ActiveJoystickTouchId==20,"other finger release");
            Touch(20,Phase.Ended,left);yield return null;
            cam.Recenter();
            Touch(22,Phase.Began,start);yield return null;
            Touch(22,Phase.Moved,start+Vector2.right*25);yield return null;
            Time.timeScale=0;yield return null;
            float pauseYaw=yaw;
            Touch(22,Phase.Moved,start+Vector2.right*100);yield return null;
            Time.timeScale=1;yield return null;yield return null;
            StopIfBad(id==-1&&Mathf.Abs(yaw-pauseYaw)<.00001f,"pause held");
            Touch(22,Phase.Ended,start+Vector2.right*100);yield return null;
            cam.Recenter();
            var g=UnityEngine.Object.FindAnyObjectByType<GazeInteractor>();
            g.enabled=false;g.promptCanvasGroup.blocksRaycasts=true;g.promptCanvasGroup.interactable=true;g.promptCanvasGroup.alpha=1;
            Canvas.ForceUpdateCanvases();
            var panel=(RectTransform)g.promptCanvasGroup.transform;
            Vector2 ui=RectTransformUtility.WorldToScreenPoint(null,panel.TransformPoint(panel.rect.center));
            Touch(26,Phase.Began,ui);yield return null;Touch(26,Phase.Moved,start);yield return null;
            StopIfBad(id==-1&&Mathf.Abs(yaw)<.00001f,"UI touch grabbed");
            Touch(26,Phase.Canceled,start);yield return null;g.enabled=true;
            cam.Recenter();
            MouseMove(start,false);yield return null;MouseMove(start,true);yield return null;
            for(int i=1;i<=12;i++){MouseMove(start+new Vector2(3*i,i),true);yield return null;}
            MouseMove(start+new Vector2(36,12),false);yield return null;yield return Settle();
            Log($"mouse drag {yaw:F3},{pitch:F3}, expected {36*sens:F3},{-12*sens:F3}");
            StopIfBad(Mathf.Abs(yaw-36*sens)<.01f||Mathf.Abs(pitch+12*sens)<.01f?Mathf.Abs(yaw-36*sens)<.01f&&Mathf.Abs(pitch+12*sens)<.01f:false,"mouse");
            cam.Recenter();Touch(31,Phase.Began,start);Touch(31,Phase.Moved,start+Vector2.right*60);Touch(31,Phase.Ended,start+Vector2.right*70);
            yield return null;yield return null;yield return null;yield return Settle();
            Log($"single-frame swipe {yaw:F3}, expected {70*sens:F3}");
            StopIfBad(Mathf.Abs(yaw-70*sens)<.01f&&id==-1,"single-frame");
            cam.Recenter();
            Log($"FINISHED failures={failures}");
        }finally{
            Time.timeScale=1;Time.captureDeltaTime=time;cam.touchSmoothingTime=cfg;
            if(mouse!=null)InputSystem.RemoveDevice(mouse);
            if(screen!=null)InputSystem.RemoveDevice(screen);
        }
    }
}
