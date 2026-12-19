using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using Database = LostUsbDialogueDatabase;

[CustomEditor(typeof(Database))]
public sealed class LostUsbDialogueDatabaseEditor : Editor
{
    private readonly Dictionary<string, ReorderableList> lists = new();
    private GUIStyle wrappedText;
    private static float Row => EditorGUIUtility.singleLineHeight + 3f;

    private void OnEnable() => lists.Clear();

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        wrappedText ??= new GUIStyle(EditorStyles.textArea) { wordWrap = true };
        EditorGUILayout.LabelField("遺落的隨身碟  ｜  對話", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("展開情境後可拖曳排序，用 ＋／－ 增減台詞。\n可填入 {正確姓名}、{錯誤姓名}。\n查看課桌時也可用 {當前座位}。\n單句音檔留空會沿用所選的配音來源。", MessageType.None);
        if (Application.isPlaying)
            EditorGUILayout.HelpBox("編輯的是共用資產，變更會保留。重新觸發對話時會讀取新內容。", MessageType.Info);

        Chapter("01   櫃檯委託");
        Section(nameof(Database.intro), "首次委託", true);
        Puzzle(nameof(Database.acceptPuzzle), "接受委託");
        Section(nameof(Database.deskBefore), "接任務前查看座位");
        Chapter("02   初次尋找");
        Section(nameof(Database.counterReminder), "尋找途中再問櫃檯", true);
        Section(nameof(Database.earlyOther), "提早查看其他座位");
        Section(nameof(Database.wrongSearch), "翻找錯誤座位");
        Chapter("03   書面確認");
        Section(nameof(Database.beforeConfirm), "回櫃檯前再查座位");
        Puzzle(nameof(Database.confirmPuzzle), "返回櫃檯");
        Section(nameof(Database.confirm), "確認與索取紙條", true);
        Section(nameof(Database.repeatConfirm), "取得紙條後再詢問", true);
        Chapter("04   重新尋找");
        Section(nameof(Database.sameDesk), "確認後再查原本的錯桌");
        Section(nameof(Database.otherDesk), "確認後查了其他錯桌");
        Section(nameof(Database.noteReminder), "找錯後提醒查看紙條");
        Section(nameof(Database.found), "找到正確座位與取得隨身碟");
        Chapter("05   歸還與結束");
        Section(nameof(Database.afterPickup), "取得後再查座位");
        Puzzle(nameof(Database.returnPuzzle), "歸還隨身碟");
        Section(nameof(Database.handover), "歸還隨身碟", true);
        Section(nameof(Database.debrief), "展演小結", true);
        Section(nameof(Database.completedCounter), "結束後再問櫃檯", true);
        Section(nameof(Database.completedDesk), "結束後再查座位");
        serializedObject.ApplyModifiedProperties();
    }

    private static void Chapter(string text)
    {
        EditorGUILayout.Space(7);
        EditorGUILayout.LabelField(text, EditorStyles.boldLabel);
    }

    private void Puzzle(string key, string title)
    {
        var data = serializedObject.FindProperty(key);
        using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
        data.isExpanded = EditorGUILayout.Foldout(data.isExpanded, "整理思緒  ·  " + title, true);
        if (!data.isExpanded) return;
        EditorGUILayout.PropertyField(data.FindPropertyRelative("enabled"), new GUIContent("啟用拼句"));
        Section(key + ".before", "拼句前的對話與獨白", true);
        EditorGUILayout.HelpBox("漂浮時隨機散開，關閉時依清單排列。填 1、2、3… 指定拼句順序，填 0 為干擾片段。", MessageType.None);
        Round(data.FindPropertyRelative("main"));
        var help = data.FindPropertyRelative("help");
        EditorGUILayout.Space(4);
        help.isExpanded = EditorGUILayout.Foldout(help.isExpanded, $"請她幫忙  ·  {help.arraySize} 輪", true);
        if (!help.isExpanded) return;
        for (int i = 0; i < help.arraySize; i++)
        {
            var item = help.GetArrayElementAtIndex(i);
            using var frame = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField($"引導 {i + 1}", EditorStyles.boldLabel);
                if (GUILayout.Button("移除", GUILayout.Width(52))) { help.DeleteArrayElementAtIndex(i); break; }
            }
            var rect = EditorGUILayout.GetControlRect(false, Row * 7 + 6);
            DrawLine(rect, item.FindPropertyRelative("question"), true, false);
            if (i + 1 < help.arraySize)
                EditorGUILayout.PropertyField(item.FindPropertyRelative("alreadySaid"),
                    new GUIContent("已說過則略過", "主角的回答已包含這句話時，直接問下一題。留空則保留本題。"));
            Round(item.FindPropertyRelative("reply"));
        }
        if (GUILayout.Button("＋ 增加一輪引導"))
        {
            int index = help.arraySize++;
            var item = help.GetArrayElementAtIndex(index);
            var question = item.FindPropertyRelative("question");
            question.FindPropertyRelative("speakerName").stringValue = "櫃檯女孩";
            question.FindPropertyRelative("content").stringValue = "";
            question.FindPropertyRelative("voiceClip").objectReferenceValue = null;
            question.FindPropertyRelative("sound").intValue = 0;
            question.FindPropertyRelative("clerkAnimation").intValue = 1;
            item.FindPropertyRelative("alreadySaid").stringValue = "";
            var reply = item.FindPropertyRelative("reply");
            reply.FindPropertyRelative("drift").boxedValue = new Database.Guidance().reply.drift;
            reply.FindPropertyRelative("intent").stringValue = "";
            reply.FindPropertyRelative("fragments").ClearArray();
            reply.FindPropertyRelative("alternatives").ClearArray();
        }
    }

    private static void Drift(SerializedProperty settings)
    {
        using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
        SerializedProperty Field(string name) => settings.FindPropertyRelative(name);
        var enabled = Field("enabled");
        string summary = enabled.boolValue ? $"{Field("minSpeed").floatValue:0.#} – {Field("maxSpeed").floatValue:0.#}  單位／秒" : "固定排列";
        settings.isExpanded = EditorGUILayout.Foldout(settings.isExpanded, "片段漂浮設定  ·  " + summary, true);
        if (!settings.isExpanded) return;
        EditorGUILayout.PropertyField(enabled, new GUIContent("啟用漂浮", "關閉後恢復原來的格狀排列。速度設為 0 可保留靜態散布。"));
        if (!enabled.boolValue) return;
        var min = Field("minSpeed");
        var max = Field("maxSpeed");
        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(min, new GUIContent("最低速度", "以對話卡片的 UI 單位計算，卡片寬度為 1420。"));
        if (EditorGUI.EndChangeCheck() && min.floatValue > max.floatValue) max.floatValue = min.floatValue;
        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(max, new GUIContent("最高速度"));
        if (EditorGUI.EndChangeCheck() && max.floatValue < min.floatValue) min.floatValue = max.floatValue;
        EditorGUILayout.PropertyField(Field("maxTilt"), new GUIContent("最大傾斜角度"));
        EditorGUILayout.PropertyField(Field("gap"), new GUIContent("最小間距"));
        EditorGUILayout.PropertyField(Field("widthPercent"), new GUIContent("活動區寬度 %"));
        EditorGUILayout.PropertyField(Field("heightPercent"), new GUIContent("活動區高度 %"));
        EditorGUILayout.PropertyField(Field("freezeOnFocus"), new GUIContent("聚焦時停住", "滑鼠靠近或鍵盤、手把選中片段時停止移動。觸控按住時一律停住。"));
        var slow = Field("slowDown");
        EditorGUILayout.PropertyField(slow, new GUIContent("隨拼句進度減速"));
        if (slow.boolValue)
            EditorGUILayout.PropertyField(Field("finalSpeedPercent"), new GUIContent("最後速度 %", "選取數達到完整句的片段數時，保留的原始速度比例。"));
        EditorGUILayout.HelpBox("範圍不足時會自動擴大，避免文字重疊。每一輪求助都可以單獨設定。", MessageType.None);
    }

    private static void Round(SerializedProperty round)
    {
        Drift(round.FindPropertyRelative("drift"));
        EditorGUILayout.LabelField("主角想表達的意思", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(round.FindPropertyRelative("intent"), GUIContent.none);
        var pieces = round.FindPropertyRelative("fragments");
        var ordered = new SortedDictionary<int, string>();
        bool duplicate = false;
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField("片段文字", EditorStyles.boldLabel);
            GUILayout.Label("順序", GUILayout.Width(42));
            GUILayout.Space(84);
        }
        int move = -1, destination = -1;
        for (int i = 0; i < pieces.arraySize; ++i)
        {
            var piece = pieces.GetArrayElementAtIndex(i);
            var text = piece.FindPropertyRelative("text");
            var order = piece.FindPropertyRelative("order");
            using var row = new EditorGUILayout.HorizontalScope();
            EditorGUILayout.PropertyField(text, GUIContent.none, GUILayout.MinWidth(40));
            EditorGUILayout.PropertyField(order, GUIContent.none, GUILayout.Width(42));
            if (order.intValue > 0 && !string.IsNullOrWhiteSpace(text.stringValue))
                if (!ordered.TryAdd(order.intValue, text.stringValue)) duplicate = true;
            using (new EditorGUI.DisabledScope(i == 0))
                if (GUILayout.Button("↑", GUILayout.Width(24))) { move = i; destination = i - 1; }
            using (new EditorGUI.DisabledScope(i == pieces.arraySize - 1))
                if (GUILayout.Button("↓", GUILayout.Width(24))) { move = i; destination = i + 1; }
            if (GUILayout.Button("−", GUILayout.Width(24))) { move = i; destination = -1; }
        }
        if (move >= 0)
        {
            if (destination < 0) pieces.DeleteArrayElementAtIndex(move);
            else pieces.MoveArrayElement(move, destination);
        }
        if (GUILayout.Button("＋ 新增片段"))
        {
            int i = pieces.arraySize++;
            var item = pieces.GetArrayElementAtIndex(i);
            item.FindPropertyRelative("text").stringValue = "";
            item.FindPropertyRelative("order").intValue = 0;
        }
        if (duplicate || ordered.Count == 0)
            EditorGUILayout.HelpBox("請至少設定一個正數，且不要重複。無效的拼句會自動略過。", MessageType.Warning);
        else EditorGUILayout.HelpBox("完整句　" + string.Concat(ordered.Values), MessageType.None);
        EditorGUILayout.PropertyField(round.FindPropertyRelative("alternatives"),
            new GUIContent("其他可接受的完整句", "每格一種組合，忽略空白與標點。改動片段後請一起檢查。"), true);
    }

    private void Section(string key, string title, bool counter = false)
    {
        var field = serializedObject.FindProperty(key);
        using var frame = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
        EditorGUI.indentLevel++;
        field.isExpanded = EditorGUILayout.Foldout(field.isExpanded, $"{title}  ·  {field.arraySize} 句", true);
        EditorGUI.indentLevel--;
        if (!field.isExpanded) return;

        if (key == nameof(Database.intro))
        {
            int count = 0;
            bool hasName = false;
            for (int i = 0; i < field.arraySize; i++)
            {
                var entry = field.GetArrayElementAtIndex(i);
                string content = entry.FindPropertyRelative("content").stringValue;
                if (entry.FindPropertyRelative("sound").intValue != (int)Database.Sound.Instruction ||
                    string.IsNullOrWhiteSpace(content)) continue;
                count++;
                hasName = content.Contains("{錯誤姓名}");
            }
            if (count != 1 || !hasName)
                EditorGUILayout.HelpBox("首次委託請保留一句「姓名 · 首次指示＋重疊」，這句的字幕使用 {錯誤姓名}。", MessageType.Warning);
            else
                EditorGUILayout.HelpBox("兩個名字會在 {錯誤姓名} 的位置重疊，最後留下主角聽見的名字。配音、起點及字幕重疊強度可在 LostUsbVoices 調整。", MessageType.None);
        }
        if (key == nameof(Database.confirm) || key == nameof(Database.repeatConfirm))
            EditorGUILayout.HelpBox("「姓名 · 清楚確認」會依 {正確姓名} 選擇 Confirmation Clip。單句音檔請留空，以免每次都念同一人。可在 LostUsbVoices 產生各姓名的完整配音。", MessageType.None);
        if (key == nameof(Database.noteReminder))
            EditorGUILayout.HelpBox("確認後查錯桌時都會接續這段提醒。", MessageType.None);
        if (field.arraySize == 0)
            EditorGUILayout.HelpBox("空白段落會直接略過，該次互動仍會執行原本的任務動作。", MessageType.Warning);

        if (!lists.TryGetValue(key, out var list))
        {
            bool found = key == nameof(Database.found);
            list = new ReorderableList(serializedObject, field, true, false, true, true);
            bool fallback = key == nameof(Database.confirm) || key == nameof(Database.handover);
            list.elementHeight = Row * (fallback ? 8 : counter || found ? 7 : 6) + 10;
            list.drawElementCallback = (rect, index, active, focused) =>
                DrawLine(rect, list.serializedProperty.GetArrayElementAtIndex(index), counter, found, fallback);
            list.onAddCallback = current =>
            {
                var rows = current.serializedProperty;
                int index = rows.arraySize;
                rows.arraySize++;
                var entry = rows.GetArrayElementAtIndex(index);
                entry.FindPropertyRelative("speakerName").stringValue = "內心獨白";
                entry.FindPropertyRelative("content").stringValue = "";
                entry.FindPropertyRelative("sound").intValue = (int)Database.Sound.None;
                entry.FindPropertyRelative("voiceClip").objectReferenceValue = null;
                entry.FindPropertyRelative("clerkAnimation").intValue = (int)Database.ClerkAnimation.None;
                entry.FindPropertyRelative("onlyIfVisited").boolValue = false;
                entry.FindPropertyRelative("replaceWithPhrase").boolValue = false;
                current.index = index;
            };
            lists.Add(key, list);
        }
        list.DoLayoutList();
    }

    private void DrawLine(Rect rect, SerializedProperty line, bool counter, bool found, bool fallback = false)
    {
        float width = EditorGUIUtility.labelWidth;
        EditorGUIUtility.labelWidth = 68;
        rect.y += 3f;
        rect.height = EditorGUIUtility.singleLineHeight;
        EditorGUI.PropertyField(rect, line.FindPropertyRelative("speakerName"), new GUIContent("說話者"));
        rect.y += Row;
        rect.height = Row * 3 - 3;
        var content = line.FindPropertyRelative("content");
        EditorGUI.BeginChangeCheck();
        string edited = EditorGUI.TextArea(rect, content.stringValue, wrappedText);
        if (EditorGUI.EndChangeCheck()) content.stringValue = edited;
        rect.y += Row * 3;
        rect.height = EditorGUIUtility.singleLineHeight;
        EditorGUI.PropertyField(rect, line.FindPropertyRelative("sound"), new GUIContent("配音來源", "使用 LostUsbVoices 的對應欄位。首次指示只在首次委託播放。"));
        rect.y += Row;
        EditorGUI.PropertyField(rect, line.FindPropertyRelative("voiceClip"), new GUIContent("單句音檔", "指定後優先播放這個音檔。含姓名的台詞建議留空，才能隨抽到的姓名播放。"));
        rect.y += Row;
        if (counter)
        {
            EditorGUI.PropertyField(rect, line.FindPropertyRelative("clerkAnimation"),
                new GUIContent("櫃檯動畫", "這句開始時觸發 task_girl 的動作。玩家台詞和旁白可選無動畫。"));
        }
        else if (found)
        {
            var toggle = line.FindPropertyRelative("onlyIfVisited");
            toggle.boolValue = EditorGUI.ToggleLeft(rect, "之前查過正確座位才顯示", toggle.boolValue);
        }
        if (fallback)
        {
            rect.y += Row;
            var flag = line.FindPropertyRelative("replaceWithPhrase");
            flag.boolValue = EditorGUI.ToggleLeft(rect, new GUIContent("拼句時改用玩家說出的內容",
                "只勾選主角原本的回應。關閉拼句時會照常播放原句。"), flag.boolValue);
        }
        EditorGUIUtility.labelWidth = width;
    }
}
