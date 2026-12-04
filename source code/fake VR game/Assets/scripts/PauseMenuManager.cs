using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;

public class PauseMenuManager : MonoBehaviour
{
    [Header("UI 面板參考")]
    public GameObject pauseMenuPanel;
    public GameObject settingsPanel;

    [Header("搖桿焦點設定")]
    public GameObject firstSelectedPause;    // 拖入 Btn_Resume
    public GameObject firstSelectedSettings; // 拖入設定面板的第一個元件 (如 Slider_Volume)

    [Header("設定選單 UI 參考")]
    public Slider volumeSlider;
    public Slider gyroSensitivitySlider;
    public Slider joystickSensitivitySlider;
    public Toggle vrToggle;     // 新增：VR 模式 (雙眼立體)
    public Toggle touchToggle;  // 觸屏模式 (虛擬搖桿與觸控滑動)
    public Toggle debugToggle;  // 開發者(電腦)模式 (開啟鍵盤輸入)

    [Header("即時套用目標參考（備用，若場景有 GameModeManager 會優先由總管統一處理）")]
    public GameObject touchCanvas;             // 拖入 TouchUICanvas
    public MagicWindowCamera cameraScript;     // 拖入 Main Camera
    public PlayerMovement playerScript;        // 拖入 playerbase

    [Header("輸入綁定")]
    public InputActionReference pauseAction;   // 綁定 Pause Action (Gamepad Start)

    [Header("場景切換編號")]
    public int mainMenuSceneIndex = 0;         // 主選單場景 Build Index
    public int defectSelectSceneIndex = 1;     // 障礙選擇場景 Build Index

    private bool isPaused = false;
    private bool isDebugMode = false;

    void Start()
    {
        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(false);
        Time.timeScale = 1f;

        // 註冊 VR 模式與觸屏模式的勾選互斥（兩者只能擇一）
        if (vrToggle != null)
        {
            vrToggle.onValueChanged.AddListener(OnVRToggleChanged);
        }
        if (touchToggle != null)
        {
            touchToggle.onValueChanged.AddListener(OnTouchToggleChanged);
        }

        LoadSettings();
    }

    void OnDestroy()
    {
        if (vrToggle != null)
        {
            vrToggle.onValueChanged.RemoveListener(OnVRToggleChanged);
        }
        if (touchToggle != null)
        {
            touchToggle.onValueChanged.RemoveListener(OnTouchToggleChanged);
        }
    }

    private void OnVRToggleChanged(bool isOn)
    {
        if (isOn && touchToggle != null)
        {
            touchToggle.SetIsOnWithoutNotify(false);
        }
    }

    private void OnTouchToggleChanged(bool isOn)
    {
        if (isOn && vrToggle != null)
        {
            vrToggle.SetIsOnWithoutNotify(false);
        }
    }

    // 使用具名函式綁定輸入事件，避免重新載入場景時發生 MissingReferenceException
    private void OnPausePerformed(InputAction.CallbackContext ctx)
    {
        TogglePause();
    }

    void OnEnable()
    {
        if (pauseAction != null && pauseAction.action != null)
        {
            pauseAction.action.Enable();
            pauseAction.action.performed += OnPausePerformed;
        }
    }

    void OnDisable()
    {
        if (pauseAction != null && pauseAction.action != null)
        {
            pauseAction.action.performed -= OnPausePerformed;
        }
    }

    void Update()
    {
        // Debug 模式或編輯器測試時，允許按 ESC 鍵開關暫停選單
        bool allowEsc = isDebugMode;
#if UNITY_EDITOR
        allowEsc = true;
#endif
        if (allowEsc && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            TogglePause();
        }
    }

    public void TogglePause()
    {
        // 若設定面板正開啟中，按暫停鍵先儲存並退回暫停選單
        if (settingsPanel != null && settingsPanel.activeSelf)
        {
            CloseSettings();
            return;
        }

        if (isPaused) ResumeGame();
        else PauseGame();
    }

    // --- 選單控制邏輯 ---

    public void PauseGame()
    {
        isPaused = true;
        Time.timeScale = 0f;

        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(true);
        if (settingsPanel != null) settingsPanel.SetActive(false);

        SelectUIElement(firstSelectedPause);
    }

    public void ResumeGame()
    {
        isPaused = false;
        Time.timeScale = 1f;

        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(false);
    }

    public void OpenSettings()
    {
        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(true);

        SelectUIElement(firstSelectedSettings);
    }

    public void CloseSettings()
    {
        SaveSettings();

        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(true);

        SelectUIElement(firstSelectedPause);
    }

    private void SelectUIElement(GameObject target)
    {
        if (target == null || EventSystem.current == null) return;
        EventSystem.current.SetSelectedGameObject(null);
        EventSystem.current.SetSelectedGameObject(target);
    }

    // --- 設定值儲存與即時套用 ---

    public void SaveSettings()
    {
        if (volumeSlider != null)
        {
            PlayerPrefs.SetFloat("Volume", volumeSlider.value);
            AudioListener.volume = volumeSlider.value;
        }
        if (gyroSensitivitySlider != null)
        {
            PlayerPrefs.SetFloat("GyroSensitivity", gyroSensitivitySlider.value);
        }
        if (joystickSensitivitySlider != null)
        {
            PlayerPrefs.SetFloat("JoystickSensitivity", joystickSensitivitySlider.value);
        }

        bool isVR = vrToggle != null && vrToggle.isOn;
        bool isTouch = !isVR && (touchToggle != null && touchToggle.isOn);
        bool isDebug = debugToggle != null && debugToggle.isOn;

        PlayerPrefs.SetInt("VRMode", isVR ? 1 : 0);
        PlayerPrefs.SetInt("TouchEnabled", isTouch ? 1 : 0);
        PlayerPrefs.SetInt("DebugMode", isDebug ? 1 : 0);
        PlayerPrefs.Save();

        isDebugMode = isDebug;

        ApplySettingsToGame(isVR, isTouch);
        Debug.Log($"[PauseMenuManager] 遊戲內設定已儲存並套用 -> VR:{isVR}, 觸屏:{isTouch}, 開發者模式:{isDebug}");
    }

    private void ApplySettingsToGame(bool isVR, bool isTouch)
    {
        // 優先交由 GameModeManager 統一處理 XR 分屏、Canvas 模式切換與腳本刷新
        if (GameModeManager.Instance != null)
        {
            GameModeManager.Instance.ApplyCurrentModes();
            return;
        }

        // 備用邏輯（若場景尚未掛載 GameModeManager）
        if (touchCanvas != null)
        {
            touchCanvas.SetActive(!isVR && isTouch);
        }
        if (cameraScript != null) cameraScript.RefreshSettings();
        if (playerScript != null) playerScript.RefreshSettings();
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

        isDebugMode = isDebug;
    }

    // --- 場景切換邏輯 ---

    public void ReturnToDefectSelect()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(defectSelectSceneIndex);
    }

    public void ReturnToMainMenu()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(mainMenuSceneIndex);
    }
}