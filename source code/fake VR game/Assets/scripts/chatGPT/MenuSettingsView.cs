using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>開始與暫停選單共用的數值與儲存回饋。設定的讀寫由各場景的選單管理器負責。</summary>
public sealed class MenuSettingsView : MonoBehaviour
{
    [System.Serializable]
    private struct Reading
    {
        public Slider slider;
        public TMP_Text value;
    }

    [SerializeField] private Reading[] readings;
    [SerializeField] private Button saveButton;
    [SerializeField] private TMP_Text saveLabel;
    private Coroutine feedback;

    private void OnEnable()
    {
        foreach (Reading reading in readings)
            reading.slider.onValueChanged.AddListener(RefreshValues);

        saveButton.onClick.AddListener(ShowSaved);
        RefreshValues(0f);
    }

    private void OnDisable()
    {
        foreach (Reading reading in readings)
            reading.slider.onValueChanged.RemoveListener(RefreshValues);

        saveButton.onClick.RemoveListener(ShowSaved);
        if (feedback != null) StopCoroutine(feedback);
        feedback = null;
        saveLabel.text = "儲存設定";
    }

    private void RefreshValues(float unused)
    {
        foreach (Reading reading in readings)
            reading.value.SetText("{0}", Mathf.RoundToInt(reading.slider.normalizedValue * 100f));
    }

    private void ShowSaved()
    {
        if (feedback != null) StopCoroutine(feedback);
        feedback = StartCoroutine(SavedConfirmation());
    }

    private IEnumerator SavedConfirmation()
    {
        saveLabel.text = "已儲存";
        yield return new WaitForSecondsRealtime(1.35f);
        saveLabel.text = "儲存設定";
        feedback = null;
    }
}
