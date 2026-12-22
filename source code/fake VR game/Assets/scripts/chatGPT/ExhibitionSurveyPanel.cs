using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// 和對話卡共用主 Canvas，PC、觸屏與左右眼分屏使用相同的頁面和按鍵。
public sealed class ExhibitionSurveyPanel : MonoBehaviour
{
    [Serializable]
    public class Question
    {
        public string prompt, first, second, third;
    }
    [Serializable]
    public class Settings
    {
        public string heading, work, author;
        public Question firstQuestion = new(), secondQuestion = new();
        public string backHeading;
        [TextArea(3,8)] public string introduction;
        public string artworkCaption, seeAgain, submit, turn, returnFront, putAway;
        public string confirmText, place, reconsider;
        [Range(.15f,1.5f)] public float flipSeconds = .6f;
        public AudioClip pageSound;
        [Range(0,1)] public float soundLevel = .55f;
        [Range(.65f,1.05f)] public float scale = 1;
    }

    internal static readonly Color Navy = new Color32(28,53,76,255);
    private static readonly Color Teal = new Color32(12,104,99,255);
    private static readonly Color Cream = new Color32(255,251,241,255);
    private static readonly Color Mist = new Color32(230,239,234,255);
    private static readonly Color Gold = new Color32(231,162,90,255);
    private DialogueManager dialogue;
    private TMP_FontAsset font;
    private Settings data;
    private RectTransform root,overlay,sheet,front,back,confirmation;
    private Sprite rounded;
    private AudioSource effect;
    private Button again,submit,turn,backButton,close,yes,no;
    private readonly Button[,] choices = new Button[2,3];
    private readonly int[] answers = {-1,-1};
    private readonly List<Button> active = new();
    private int selected;
    private Action action;
    private CursorLockMode cursor;
    private bool wasVisible, locked, flipping, completed, turned, onBack, inspecting;
    private float unlockedAt, elapsed;
    private GameObject corner;
    internal bool Visible => overlay && overlay.gameObject.activeSelf;

    internal static Image Box(Transform parent,string name,Color color,float w,float h,float x,float y,Sprite sprite=null)
    {
        var obj = new GameObject(name,typeof(RectTransform),typeof(Image));
        obj.layer = parent.gameObject.layer;
        var img = obj.GetComponent<Image>();
        var rect = img.rectTransform;
        rect.SetParent(parent,false);
        rect.sizeDelta = new Vector2(w,h);
        rect.anchoredPosition = new Vector2(x,y);
        img.color=color;
        if (sprite) { img.sprite=sprite; img.type=Image.Type.Sliced; }
        img.raycastTarget=false;
        return img;
    }

    internal static TMP_Text Label(Transform parent,TMP_FontAsset font,string content,float size,Color color,
        float width,float height,float x,float y,TextAlignmentOptions align=TextAlignmentOptions.Center)
    {
        var obj = new GameObject("Text",typeof(RectTransform),typeof(TextMeshProUGUI));
        obj.layer = parent.gameObject.layer;
        var label = obj.GetComponent<TextMeshProUGUI>();
        var rect = label.rectTransform;
        rect.SetParent(parent,false);
        rect.sizeDelta = new Vector2(width,height);
        rect.anchoredPosition = new Vector2(x,y);
        label.raycastTarget=false;
        label.font=font;
        label.color=color;
        label.alignment=align;
        label.fontSize = label.fontSizeMax = size;
        label.fontSizeMin = size*.61f;
        label.enableAutoSizing=true;
        label.text=content;
        return label;
    }

    private Button Key(Transform parent,string name,string caption,float w,float x,float y,Action call,bool primary=false)
    {
        var image = Box(parent,name,Color.white,w,84,x,y,rounded);
        image.raycastTarget = true;
        var key = image.gameObject.AddComponent<Button>();
        key.targetGraphic = image;
        key.navigation = new Navigation {mode=Navigation.Mode.None};
        var colors = key.colors;
        colors.normalColor = primary ? Teal : Mist;
        colors.highlightedColor = colors.selectedColor = primary ? new Color32(21,133,123,255) : new Color32(180,227,214,255);
        colors.pressedColor = new Color32(95,185,163,255);
        colors.disabledColor = new Color32(157,169,172,255);
        colors.fadeDuration=.07f;
        key.colors=colors;
        Label(image.transform,font,caption,34,primary ? Color.white : Navy,w-28,70,0,0);
        key.onClick.AddListener(() =>
        {
            if (!CanPick || !key.interactable || !active.Contains(key)) return;
            Select(key);
            call();
        });
        return key;
    }

    internal void Initialize(DialogueManager manager,TMP_FontAsset typeface,Settings settings,NavonLetterDisplay.Settings art)
    {
        dialogue=manager;
        font=typeface;
        data=settings;
        var panel=manager.dialogueCanvasGroup;
        root=(RectTransform)panel.transform.parent;
        rounded=panel.GetComponent<Image>().sprite;
        effect=gameObject.AddComponent<AudioSource>();
        effect.playOnAwake=false;
        effect.spatialBlend=0;
        var dim=Box(root,"ExhibitionSurvey",new Color32(12,32,51,128),0,0,0,0);
        dim.raycastTarget=true;
        overlay=dim.rectTransform;
        overlay.anchorMin=Vector2.zero;
        overlay.anchorMax=Vector2.one;
        overlay.SetSiblingIndex(panel.transform.GetSiblingIndex());
        overlay.gameObject.SetActive(false);
        sheet=Box(overlay,"Questionnaire",Cream,1240,872,0,0,rounded).rectTransform;
        Box(sheet,"Binding",Teal,12,796,-606,0);
        Box(sheet,"Index",Gold,12,116,-606,320);
        front=Box(sheet,"Front",Color.clear,1240,872,0,0).rectTransform;
        back=Box(sheet,"Back",Color.clear,1240,872,0,0).rectTransform;
        foreach (var face in new[]{front,back})
        {
            Label(face,font,face==front ? data.heading : data.backHeading,54,Navy,800,84,-141,349,TextAlignmentOptions.Left);
            Label(face,font,face==front ? "EXHIBITION  /  01" : "ARTIST  /  02",28,Teal,330,52,375,347,TextAlignmentOptions.Right);
            Box(face,"Rule",new Color32(185,205,196,255),1080,3,0,291);
            Label(face,font,data.work,36,Teal,740,64,-170,235,TextAlignmentOptions.Left);
            Label(face,font,data.author,33,Navy,338,64,370,235,TextAlignmentOptions.Right);
        }
        for (int row=0;row<2;row++)
        {
            var q=row==0 ? data.firstQuestion : data.secondQuestion;
            float y=137-210*row;
            Label(front,font,"0"+(row+1),32,Teal,64,60,-510,y);
            Label(front,font,q.prompt,39,Navy,982,74,48,y,TextAlignmentOptions.Left);
            var values=new[]{q.first,q.second,q.third};
            for (int col=0;col<3;col++)
            {
                int r=row,c=col;
                choices[row,col]=Key(front,"Q"+row+"-"+col,values[col],345,(col-1)*367,y-97,()=>Choose(r,c));
            }
        }
        Box(front,"Rule",Mist,1080,3,0,-275);
        again=Key(front,"Observe",data.seeAgain,418,-328,-349,Hide);
        submit=Key(front,"Submit",data.submit,418,328,-349,Submit,true);
        turn=Key(front,"Flip",data.turn,486,0,-349,Flip,true);
        corner=Box(front,"Fold",new Color32(219,205,177,255),82,82,578,-394).gameObject;
        corner.AddComponent<PaperCorner>();
        var preview=Box(back,"Artwork",Mist,460,378,-310,-16,rounded);
        NavonLetterDisplay.PlaceLetters(preview.rectTransform,font,art,395,309);
        Label(back,font,data.artworkCaption,27,Teal,452,48,-310,-237);
        Label(back,font,data.introduction,35,Navy,565,434,255,-38,TextAlignmentOptions.Left);
        backButton=Key(back,"Return",data.returnFront,418,-328,-349,Flip);
        close=Key(back,"Close",data.putAway,418,328,-349,Resolve,true);
        confirmation=Box(overlay,"Delivery",Cream,1070,380,0,0,rounded).rectTransform;
        Box(confirmation,"Accent",Gold,82,8,0,148);
        Label(confirmation,font,data.confirmText,42,Navy,966,116,0,53);
        yes=Key(confirmation,"Place",data.place,430,-233,-82,Resolve,true);
        no=Key(confirmation,"Reconsider",data.reconsider,430,233,-82,Hide);
    }
    internal void Open(Action filled)
    {
        action=filled;
        Show(false);
        Page(false);
    }

    internal void OfferTurn(Action closed)
    {
        action=closed;
        Show(false);
        Page(false);
    }

    internal void Review()
    {
        action=null;
        Show(false);
        Page(true);
    }

    internal void Confirm(Action place)
    {
        action=place;
        Show(true);
        Buttons(yes,no);
    }

    private void Show(bool confirm)
    {
        inspecting=false;
        cursor=Cursor.lockState;
        wasVisible=Cursor.visible;
        Cursor.lockState=CursorLockMode.None;
        Cursor.visible=true;
        locked=true;
        dialogue.SetNoteOpen(true);
        confirmation.gameObject.SetActive(confirm);
        sheet.gameObject.SetActive(!confirm);
        overlay.gameObject.SetActive(true);
        unlockedAt=Time.unscaledTime+.23f;
        Fit();
    }

    private void Release()
    {
        if (!locked) return;
        locked=false;
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
        if (dialogue && dialogue.dialogueCanvasGroup) dialogue.SetNoteOpen(false);
        Cursor.lockState=cursor;
        Cursor.visible=wasVisible;
    }

    internal void Hide()
    {
        Release();
        if (overlay) overlay.gameObject.SetActive(false);
        action=null;
        inspecting=flipping=false;
    }

    private void Resolve()
    {
        var then=action;
        Hide();
        then?.Invoke();
    }

    private void Choose(int row,int col)
    {
        if (completed) return;
        answers[row]=col;
        for (int i=0;i<3;i++)
        {
            var b=choices[row,i];
            var colors=b.colors;
            colors.normalColor=colors.disabledColor=i==col ? Navy : Mist;
            colors.selectedColor=colors.highlightedColor=i==col ? Teal : new Color32(181,226,216,255);
            b.colors=colors;
            b.GetComponentInChildren<TMP_Text>().color=i==col ? Color.white : Navy;
        }
        submit.interactable=answers[0]>=0 && answers[1]>=0;
    }

    private void Submit()
    {
        if (completed || answers[0]<0 || answers[1]<0) return;
        completed=true;
        inspecting=true;
        Page(false);
        Release();
        var then=action;
        action=null;
        then?.Invoke();
    }

    private void Page(bool reverse)
    {
        onBack=reverse;
        front.gameObject.SetActive(!reverse);
        back.gameObject.SetActive(reverse);
        corner.SetActive(completed);
        again.gameObject.SetActive(!completed);
        submit.gameObject.SetActive(!completed);
        submit.interactable=answers[0]>=0 && answers[1]>=0;
        turn.gameObject.SetActive(completed && !inspecting);
        foreach(var b in choices) b.interactable=!completed;
        if (inspecting) return;
        if (reverse) Buttons(close,backButton);
        else if (completed) Buttons(turn);
        else Buttons(choices[0,0],choices[0,1],choices[0,2],choices[1,0],choices[1,1],choices[1,2],again,submit);
    }

    private void Buttons(params Button[] items)
    {
        active.Clear();
        active.AddRange(items);
        Select(active[0]);
    }

    private void Select(Button button)
    {
        selected=active.IndexOf(button);
        if (EventSystem.current && EventSystem.current.currentSelectedGameObject!=button.gameObject)
            EventSystem.current.SetSelectedGameObject(button.gameObject);
    }

    private void Flip()
    {
        flipping=true;
        elapsed=0;
        turned=false;
        if (data.pageSound) effect.PlayOneShot(data.pageSound,data.soundLevel);
    }

    private bool CanPick => locked && !flipping && !PauseMenuManager.IsMenuOpen &&
        Time.timeScale>0 && Time.unscaledTime>=unlockedAt;

    private void Fit()
    {
        bool vr=PlayerPrefs.GetInt("VRMode",0)==1;
        overlay.sizeDelta=vr ? root.rect.size*3 : Vector2.zero;
        // VR 畫布按單眼寬度縮放，需用實際視口高度計算可用空間。
        float height=root.rect.height;
        if (vr && Screen.width>0)
            height=Mathf.Max(height,root.rect.width*2f*Screen.height/Screen.width);
        float fit=Mathf.Min(root.rect.width*.94f/1240,height*.93f/872);
        float size=fit*Mathf.Min(data.scale,1.05f);
        sheet.anchoredPosition=inspecting ? Vector2.up*(root.rect.height*.135f) : Vector2.zero;
        float progress=flipping ? Mathf.Clamp01(elapsed/Mathf.Max(.01f,data.flipSeconds)) : 0;
        float angle=180*Mathf.SmoothStep(0,1,progress);
        sheet.localRotation=Quaternion.Euler(0,angle>90 ? 180-angle : -angle,0);
        sheet.localScale=Vector3.one*size*(inspecting ? .69f : 1);
        confirmation.localScale=Vector3.one*Mathf.Min(root.rect.width*.9f/1070,root.rect.height*.8f/380)*.96f;
    }

    private void LateUpdate()
    {
        if (!Visible || PauseMenuManager.IsMenuOpen || Time.timeScale<=0) return;
        if (flipping)
        {
            elapsed+=Time.unscaledDeltaTime;
            if (!turned && elapsed>=data.flipSeconds*.5f) { turned=true; Page(!onBack); }
            if (elapsed>=data.flipSeconds) { flipping=false; unlockedAt=Time.unscaledTime+.16f; }
        }
        Fit();
        if (!CanPick || active.Count==0) return;
        var k=Keyboard.current;
        var pad=Gamepad.current;
        int dx=0,dy=0;
        if (k?.rightArrowKey.wasPressedThisFrame==true || pad?.dpad.right.wasPressedThisFrame==true || pad?.leftStick.right.wasPressedThisFrame==true) dx=1;
        if (k?.leftArrowKey.wasPressedThisFrame==true || pad?.dpad.left.wasPressedThisFrame==true || pad?.leftStick.left.wasPressedThisFrame==true) dx=-1;
        if (k?.downArrowKey.wasPressedThisFrame==true || pad?.dpad.down.wasPressedThisFrame==true || pad?.leftStick.down.wasPressedThisFrame==true) dy=1;
        if (k?.upArrowKey.wasPressedThisFrame==true || pad?.dpad.up.wasPressedThisFrame==true || pad?.leftStick.up.wasPressedThisFrame==true) dy=-1;
        if (dx!=0 || dy!=0)
        {
            int jump=dx!=0 ? dx : dy;
            int next=(selected+jump+active.Count)%active.Count;
            if (active.Count==8 && dy!=0)
                next=selected<6 ? (selected+dy*3+9)%9 : dy<0 ? (selected==6?3:5) : selected==6?0:2;
            if (next>=active.Count) next=active.Count-1;
            if (!active[next].interactable) next=6;
            Select(active[next]);
        }
        if (EventSystem.current && !EventSystem.current.currentSelectedGameObject) Select(active[selected]);
        if (k?.eKey.wasPressedThisFrame==true || k?.enterKey.wasPressedThisFrame==true || pad?.buttonSouth.wasPressedThisFrame==true)
            active[selected].onClick.Invoke();
    }

    private void OnDisable() => Hide();
    private void OnDestroy()
    {
        if (overlay) Destroy(overlay.gameObject);
        if (effect) Destroy(effect);
    }
}

internal sealed class PaperCorner : BaseMeshEffect
{
    public override void ModifyMesh(VertexHelper vh)
    {
        vh.Clear();
        var r=graphic.rectTransform.rect;
        vh.AddVert(new Vector3(r.xMin,r.yMin),graphic.color,Vector2.zero);
        vh.AddVert(new Vector3(r.xMin,r.yMax),graphic.color,Vector2.up);
        vh.AddVert(new Vector3(r.xMax,r.yMax),graphic.color,Vector2.one);
        vh.AddTriangle(0,1,2);
    }
}
