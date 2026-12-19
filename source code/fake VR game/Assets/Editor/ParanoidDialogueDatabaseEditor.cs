using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

[CustomEditor(typeof(ParanoidDialogueDatabase))]
public sealed class ParanoidDialogueDatabaseEditor : Editor
{
    private readonly Dictionary<string, ReorderableList> lists = new();
    private static float H => EditorGUIUtility.singleLineHeight + 3;
    private readonly Dictionary<string, GUIContent> labels = new();

    private void OnEnable()
    {
        lists.Clear();
        labels.Clear();
        CacheLabels(typeof(ParanoidDialogueDatabase), "");
        CacheLabels(typeof(ParanoidDialogueDatabase.Heartbeat), "heartbeat.");
        CacheLabels(typeof(ParanoidDialogueDatabase.Route), "route.");
    }

    // Unity 只會自動套用列舉的 InspectorName，欄位標籤在此讀取。
    private void CacheLabels(System.Type type, string prefix)
    {
        foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public))
        {
            var name = field.GetCustomAttribute<InspectorNameAttribute>();
            if (name != null) labels[prefix + field.Name] = new GUIContent(name.displayName);
        }
    }

    private GUIContent Label(SerializedProperty p) =>
        labels.TryGetValue(p.propertyPath, out var label) ? label : new GUIContent(p.displayName);

    private void Settings(string key, string title)
    {
        var block = serializedObject.FindProperty(key);
        block.isExpanded = EditorGUILayout.Foldout(block.isExpanded, title, true);
        if (!block.isExpanded) return;
        using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
        var field = block.Copy();
        for (bool first = true; field.NextVisible(first) && field.depth > block.depth; first = false)
            EditorGUILayout.PropertyField(field, Label(field), true);
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUILayout.LabelField("一起過去吧　｜　被害妄想情境", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("對話可拖曳排序。編號對應錄音表，音檔留空時只顯示字幕。純停頓不需錄音。", MessageType.None);
        Settings("heartbeat", "心跳與暗角");
        Settings("route", "角色、同行與選項");
        EditorGUILayout.Space();
        var it = serializedObject.GetIterator();
        for (bool first = true; it.NextVisible(first); first = false)
        {
            if (!it.isArray || it.propertyType == SerializedPropertyType.String) continue;
            var lines = it.Copy();
            using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            lines.isExpanded = EditorGUILayout.Foldout(lines.isExpanded, $"{Label(lines).text}  ·  {lines.arraySize} 句", true);
            if (!lines.isExpanded) continue;
            if (lines.name == "distant")
                EditorGUILayout.HelpBox("只錄完整台詞。X、Y 是每段清晰語音的起點、終點（0～1，按整句時長計算）。其餘部分衰減。", MessageType.Info);
            if (!lists.TryGetValue(lines.name, out var list)) lists[lines.name] = list = Build(lines);
            list.DoLayoutList();
        }
        serializedObject.ApplyModifiedProperties();
    }

    private static readonly string[] Motions = { "", "talking", "talking2", "thinking", "apporved" };
    private static readonly string[] MotionNames = { "預設", "說話 1", "說話 2", "思考", "同意" };
    private static readonly string[] WithCustom = { "預設", "說話 1", "說話 2", "思考", "同意", "自訂" };

    private static void DrawMotion(Rect rect, SerializedProperty trigger, SerializedProperty speaker)
    {
        if (speaker.intValue < (int)ParanoidDialogueDatabase.Speaker.A)
        {
            EditorGUI.LabelField(rect, "角色動畫", "第一人稱", EditorStyles.miniLabel);
            return;
        }
        // 可選常用動作，也可以直接輸入 Animator 的其他 Trigger。
        rect = EditorGUI.PrefixLabel(rect, new GUIContent("角色動畫", "右側可直接修改 Trigger 名稱"));
        float width = Mathf.Min(78, rect.width * .45f);
        var dropdown = new Rect(rect.x, rect.y, width, rect.height);
        rect.xMin += width + 4;
        int current = System.Array.IndexOf(Motions, trigger.stringValue);
        int selected = current < 0 ? EditorGUI.Popup(dropdown, Motions.Length, WithCustom)
                                   : EditorGUI.Popup(dropdown, current, MotionNames);
        if (selected != current && selected >= 0 && selected < Motions.Length) trigger.stringValue = Motions[selected];
        EditorGUI.PropertyField(rect, trigger, GUIContent.none);
    }

    private ReorderableList Build(SerializedProperty list)
    {
        bool distant = list.name == "distant";
        bool ambient = distant || list.name == "near" || list.name == "returnChat";
        var ui = new ReorderableList(serializedObject, list, true, false, true, true);
        ui.onAddCallback = _ =>
        {
            int i = list.arraySize++;
            var row = list.GetArrayElementAtIndex(i);
            foreach (var key in new[] { "id", "text", "fragment", "trigger" }) row.FindPropertyRelative(key).stringValue = "";
            row.FindPropertyRelative("voice").objectReferenceValue = null;
            row.FindPropertyRelative("seconds").floatValue = 0;
            row.FindPropertyRelative("windows").ClearArray();
            ui.index = i;
        };
        ui.elementHeightCallback = i =>
        {
            float total = H * (ambient ? 7 : 6) + 6;
            if (distant && i < list.arraySize)
                total += 2 * H + EditorGUI.GetPropertyHeight(list.GetArrayElementAtIndex(i).FindPropertyRelative("windows"), true);
            return total;
        };
        ui.drawElementCallback = (r, i, active, focused) =>
        {
            var row = list.GetArrayElementAtIndex(i);
            SerializedProperty Field(string key) => row.FindPropertyRelative(key);
            r.y += 2;
            r.height = H - 3;
            string id = Field("id").stringValue;
            EditorGUI.PropertyField(r, Field("speaker"), new GUIContent(string.IsNullOrEmpty(id) ? "新增台詞" : id));
            r.y += H;
            r.height = 3 * H - 3;
            Field("text").stringValue = EditorGUI.TextArea(r, Field("text").stringValue, EditorStyles.textArea);
            r.y += 3 * H;
            r.height = H - 3;
            EditorGUI.PropertyField(r, Field("voice"), new GUIContent("單句配音"));
            r.y += H;
            DrawMotion(r, Field("trigger"), Field("speaker"));
            if (ambient)
            {
                r.y += H;
                EditorGUI.PropertyField(r, Field("seconds"), new GUIContent("顯示秒數", "0 為自動，至少保留完整音檔長度。"));
            }
            if (!distant) return;
            r.y += H;
            EditorGUI.PropertyField(r, Field("fragment"), new GUIContent("遠處字幕"));
            r.y += H;
            r.xMin += 12;
            r.height = EditorGUI.GetPropertyHeight(Field("windows"), true);
            EditorGUI.PropertyField(r, Field("windows"), new GUIContent("清晰區段"), true);
        };
        return ui;
    }
}
