using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>任務卡只在切換任務或步驟時更新。文字換行與卡片高度由場景中的 Layout Group 處理。</summary>
[DisallowMultipleComponent]
public sealed class TaskGuideView : MonoBehaviour
{
    [SerializeField] private RectTransform stepList;
    [SerializeField] private TMP_Text progressText;
    [SerializeField] private Image progressFill;
    [SerializeField] private Sprite currentIcon;
    [SerializeField] private Sprite pendingIcon;
    [SerializeField] private Sprite completeIcon;
    [SerializeField] private Color highlight = new Color32(205, 242, 232, 255);

    public void Refresh(TaskManager manager, DefectTaskProfile profile, int step, bool finished)
    {
        int count = profile.steps.Count;
        int done = finished ? count : Mathf.Clamp(step, 0, count);
        manager.modeTagText.text = profile.modeDisplayName;
        manager.taskTitleText.text = profile.taskTitle;
        progressText.text = finished ? "已完成" : $"{done} / {count}";
        progressText.color = finished ? manager.allClearColor : manager.activeStepColor;
        progressFill.fillAmount = count == 0 ? 0f : (float)done / count;

        // 第一列沿用 TaskManager 的步驟欄位，後續列按需複製並重用。
        // 每列獨立顯示，避免某一步的富文字標籤改變後面步驟的樣式。
        Transform template = manager.taskStepsText.transform.parent;
        int visible = finished ? count : Mathf.Min(step + 1, count);
        // 西廊四個步驟的列先共用已備妥的物件，切換時只顯示已抵達的步驟。
        int needed = profile.defectId == PsychedelicMushroomManager.Mode ? count : visible;
        while (stepList.childCount < needed)
            Instantiate(template, stepList, false);

        for (int i = 0; i < stepList.childCount; i++)
        {
            Transform row = stepList.GetChild(i);
            row.gameObject.SetActive(i < visible);
            if (i >= visible) continue;

            bool complete = i < done;
            bool current = !finished && i == step;
            var label = row.GetComponentInChildren<TextMeshProUGUI>(true);
            var icon = label.GetComponentInChildren<Image>(true);
            row.GetComponent<Image>().color = current ? highlight : Color.clear;
            icon.sprite = complete ? completeIcon : current ? currentIcon : pendingIcon;
            label.color = complete ? manager.completedStepColor :
                current ? manager.activeStepColor : manager.pendingStepColor;
            label.fontStyle = complete ? FontStyles.Strikethrough : current ? FontStyles.Bold : FontStyles.Normal;
            label.text = profile.steps[i].stepDescription;
        }

        string hint = finished ? TaskManager.CompletionHint : profile.taskHint;
        manager.taskHintText.text = hint;
        manager.taskHintText.gameObject.SetActive(!string.IsNullOrWhiteSpace(hint));
    }
}
