using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;

public class MainMenuManager : MonoBehaviour
{
    [Header("UI 面板參考")]
    public GameObject mainMenuPanel;
    public GameObject settingsPanel;

    [Header("搖桿焦點參考 (EventSystem)")]
    public GameObject firstSelectedMainMenu; // 主選單的第一個焦點 (如：Btn_Start)
    public GameObject firstSelectedSettings; // 設定選單的第一個焦點 (如：Slider_Volume)

    [Header("設定選單 UI 參考")]
    public Slider volumeSlider;
    public Slider gyroSensitivitySlider;
    public Slider joystickSensitivitySlider;
    public Toggle vrToggle;     // VR 模式 (雙眼左右分屏)
    public Toggle touchToggle;  // 觸屏模式 (虛擬搖桿與觸控滑動)
    public Toggle debugToggle;  // 開發者(電腦)模式 (開啟鍵盤輸入)

    [Header("場景切換設定")]
    [Tooltip("按下開始遊戲後載入的場景 Build Index（預設為 1）")]
    public int nextSceneIndex = 1;

    void Start()
    {
        Time.timeScale = 1f;

        if (vrToggle != null)
            vrToggle.onValueChanged.AddListener(OnVRToggleChanged);
        if (touchToggle != null)
            touchToggle.onValueChanged.AddListener(OnTouchToggleChanged);

        LoadSettings();
        ShowMainMenu();
    }

    void OnDestroy()
    {
        if (vrToggle != null)
            vrToggle.onValueChanged.RemoveListener(OnVRToggleChanged);
        if (touchToggle != null)
            touchToggle.onValueChanged.RemoveListener(OnTouchToggleChanged);
    }

    private void OnVRToggleChanged(bool isOn)
    {
        if (isOn && touchToggle != null)
            touchToggle.SetIsOnWithoutNotify(false);
    }

    private void OnTouchToggleChanged(bool isOn)
    {
        if (isOn && vrToggle != null)
            vrToggle.SetIsOnWithoutNotify(false);
    }

    public void ShowMainMenu()
    {
        if (settingsPanel != null && settingsPanel.activeSelf)
            SaveSettings();

        if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
        if (settingsPanel != null) settingsPanel.SetActive(false);

        SelectUIElement(firstSelectedMainMenu);
    }

    public void ShowSettings()
    {
        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(true);

        SelectUIElement(firstSelectedSettings);
    }

    private void SelectUIElement(GameObject target)
    {
        if (target == null || EventSystem.current == null) return;
        EventSystem.current.SetSelectedGameObject(null);
        EventSystem.current.SetSelectedGameObject(target);
    }

    public void StartGame()
    {
        SaveSettings();
        SceneManager.LoadScene(nextSceneIndex);
    }

    public void QuitGame()
    {
        SaveSettings();
        Application.Quit();
    }

    public void SaveSettings()
    {
        if (volumeSlider != null)
        {
            PlayerPrefs.SetFloat("Volume", volumeSlider.value);
            AudioListener.volume = volumeSlider.value;
        }
        if (gyroSensitivitySlider != null)
            PlayerPrefs.SetFloat("GyroSensitivity", gyroSensitivitySlider.value);
        if (joystickSensitivitySlider != null)
            PlayerPrefs.SetFloat("JoystickSensitivity", joystickSensitivitySlider.value);

        bool isVR = vrToggle != null && vrToggle.isOn;
        bool isTouch = !isVR && (touchToggle != null && touchToggle.isOn);
        bool isDebug = debugToggle != null && debugToggle.isOn;

        PlayerPrefs.SetInt("VRMode", isVR ? 1 : 0);
        PlayerPrefs.SetInt("TouchEnabled", isTouch ? 1 : 0);
        PlayerPrefs.SetInt("DebugMode", isDebug ? 1 : 0);
        PlayerPrefs.Save();

        if (GameModeManager.Instance != null)
            GameModeManager.Instance.ApplyCurrentModes();
    }

    private void LoadSettings()
    {
        float vol = PlayerPrefs.GetFloat("Volume", 1.0f);
        if (volumeSlider != null) volumeSlider.value = vol;
        AudioListener.volume = vol;

        if (gyroSensitivitySlider != null)
            gyroSensitivitySlider.value = PlayerPrefs.GetFloat("GyroSensitivity", 1.0f);
        if (joystickSensitivitySlider != null)
            joystickSensitivitySlider.value = PlayerPrefs.GetFloat("JoystickSensitivity", 1.0f);

        bool isVR = PlayerPrefs.GetInt("VRMode", 0) == 1;
        bool isTouch = !isVR && (PlayerPrefs.GetInt("TouchEnabled", 0) == 1);
        bool isDebug = PlayerPrefs.GetInt("DebugMode", 0) == 1;

        if (vrToggle != null) vrToggle.SetIsOnWithoutNotify(isVR);
        if (touchToggle != null) touchToggle.SetIsOnWithoutNotify(isTouch);
        if (debugToggle != null) debugToggle.SetIsOnWithoutNotify(isDebug);
    }
}