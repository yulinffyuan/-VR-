using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;

public class PauseMenuManager : MonoBehaviour
{
    public static PauseMenuManager Instance { get; private set; }

    /// <summary>
    /// 供 GameModeManager 判斷目前是否正開啟暫停選單或設定介面
    /// </summary>
    public static bool IsMenuOpen =>
        Instance != null && (Instance.isPaused ||
        (Instance.pauseMenuPanel != null && Instance.pauseMenuPanel.activeInHierarchy) ||
        (Instance.settingsPanel != null && Instance.settingsPanel.activeInHierarchy));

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
    public Toggle vrToggle;     // VR 模式 (雙眼左右分屏)
    public Toggle touchToggle;  // 觸屏模式 (虛擬搖桿與觸控滑動)
    public Toggle debugToggle;  // 除錯快捷鍵開關 (控制濾鏡與隔牆導引測試熱鍵)

    [Header("即時套用目標參考（備用，若場景有 GameModeManager 會優先由總管統一處理）")]
    public GameObject touchCanvas;
    public MagicWindowCamera cameraScript;
    public PlayerMovement playerScript;

    [Header("輸入綁定")]
    public InputActionReference pauseAction;

    [Header("場景切換編號")]
    public int mainMenuSceneIndex = 0;
    public int defectSelectSceneIndex = 1;

    [Header("搖桿選單導覽手感")]
    public float rightStickSliderSpeed = 0.65f;
    public Color gamepadSelectedColor = new Color(1f, 0.86f, 0.35f, 1f);

    private bool isPaused = false;
    private Coroutine focusCoroutine;
    private float rightStickNavCooldown = 0f;

#if UNITY_EDITOR
    private GameViewKey editorEscape;

    void OnGUI()
    {
        var e = Event.current;
        if (e.keyCode == KeyCode.Escape)
            editorEscape.Observe(e, Keyboard.current?.escapeKey);
    }

    void OnApplicationFocus(bool focused)
    {
        if (!focused) editorEscape = default;
    }
#endif

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        // sceneLoaded 會先於 Start 套用操作模式，不能讓編輯時開著的面板擋住觸控介面。
        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(false);
        Time.timeScale = 1f;
    }

    void Start()
    {
        if (vrToggle != null)
            vrToggle.onValueChanged.AddListener(OnVRToggleChanged);
        if (touchToggle != null)
            touchToggle.onValueChanged.AddListener(OnTouchToggleChanged);

        LoadSettings();
        SyncTouchControls();
    }

    void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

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

    void OnEnable()
    {
        if (pauseAction != null) pauseAction.action?.Enable();
    }

    void OnDisable()
    {
#if UNITY_EDITOR
        editorEscape = default;
#endif
        if (pauseAction != null) pauseAction.action?.Disable();
    }

    void Update()
    {
        // 隱藏 TouchUICanvas 會移除虛擬手把。等 Input System 處理完事件再切換，
        // 並將同一幀的 ESC、手把 Start 和螢幕暫停鍵合併為一次操作。
        bool pausePressed = (pauseAction != null && pauseAction.action?.WasPerformedThisFrame() == true) ||
                            (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame);
#if UNITY_EDITOR
        pausePressed |= editorEscape.Read(allowHold: false);
#endif
        if (pausePressed)
        {
            TogglePause();
            return;
        }

        if (!isPaused) return;

        // 雙重保險：開啟暫停或設定選單期間，持續停用觸屏搖桿防止遮擋選單
        SetTouchJoystickActive(false);

        GameObject activePanel = GetActivePanel();
        if (activePanel == null) return;

        // 1. 焦點自動尋回（支援 Time.timeScale == 0）
        if (EventSystem.current != null)
        {
            GameObject current = EventSystem.current.currentSelectedGameObject;
            bool isFocusValid = current != null
                                && current.activeInHierarchy
                                && current.transform.IsChildOf(activePanel.transform);

            if (!isFocusValid && IsAnyGamepadNavPressed())
            {
                GameObject fallback = GetDefaultFocusForPanel(activePanel);
                if (fallback != null)
                {
                    EventSystem.current.SetSelectedGameObject(fallback);
                }
            }
        }

        // 2. 右蘑菇頭支援上下切換與左右調整滑桿（使用 unscaledDeltaTime 確保暫停時仍可運作）
        HandleRightStickMenuControl();
    }

    private void HandleRightStickMenuControl()
    {
        if (Gamepad.current == null || EventSystem.current == null) return;

        GameObject currentObj = EventSystem.current.currentSelectedGameObject;
        if (currentObj == null || !currentObj.activeInHierarchy) return;

        Vector2 rightStick = Gamepad.current.rightStick.ReadValue();
        if (rightStickNavCooldown > 0f)
            rightStickNavCooldown -= Time.unscaledDeltaTime;

        Slider activeSlider = currentObj.GetComponent<Slider>();
        if (activeSlider != null && Mathf.Abs(rightStick.x) > 0.2f)
        {
            float span = activeSlider.maxValue - activeSlider.minValue;
            float delta = rightStick.x * span * rightStickSliderSpeed * Time.unscaledDeltaTime;
            if (activeSlider.wholeNumbers)
            {
                if (rightStickNavCooldown <= 0f)
                {
                    activeSlider.value += Mathf.Sign(rightStick.x);
                    rightStickNavCooldown = 0.18f;
                }
            }
            else
            {
                activeSlider.value = Mathf.Clamp(activeSlider.value + delta, activeSlider.minValue, activeSlider.maxValue);
            }
        }

        if (Mathf.Abs(rightStick.y) > 0.55f && rightStickNavCooldown <= 0f)
        {
            Selectable sel = currentObj.GetComponent<Selectable>();
            if (sel != null)
            {
                Selectable next = rightStick.y > 0f ? sel.FindSelectableOnUp() : sel.FindSelectableOnDown();
                if (next != null && next.gameObject.activeInHierarchy)
                {
                    EventSystem.current.SetSelectedGameObject(next.gameObject);
                    rightStickNavCooldown = 0.22f;
                }
            }
        }
    }

    private bool IsAnyGamepadNavPressed()
    {
        if (Gamepad.current == null) return false;
        if (Gamepad.current.leftStick.ReadValue().sqrMagnitude > 0.08f) return true;
        if (Gamepad.current.rightStick.ReadValue().sqrMagnitude > 0.08f) return true;
        if (Gamepad.current.dpad.ReadValue().sqrMagnitude > 0.08f) return true;
        return false;
    }

    private GameObject GetActivePanel()
    {
        if (settingsPanel != null && settingsPanel.activeInHierarchy) return settingsPanel;
        if (pauseMenuPanel != null && pauseMenuPanel.activeInHierarchy) return pauseMenuPanel;
        return null;
    }

    private GameObject GetDefaultFocusForPanel(GameObject panel)
    {
        if (panel == settingsPanel)
        {
            if (firstSelectedSettings != null && firstSelectedSettings.activeInHierarchy)
                return firstSelectedSettings;
            if (volumeSlider != null && volumeSlider.gameObject.activeInHierarchy)
                return volumeSlider.gameObject;
        }
        else if (panel == pauseMenuPanel)
        {
            if (firstSelectedPause != null && firstSelectedPause.activeInHierarchy)
                return firstSelectedPause;
        }

        Selectable firstSelectable = panel.GetComponentInChildren<Selectable>(false);
        return firstSelectable != null ? firstSelectable.gameObject : null;
    }

    public void TogglePause()
    {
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

        // 開啟暫停選單時暫時停用觸屏搖桿
        SetTouchJoystickActive(false);

        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(true);
        if (settingsPanel != null) settingsPanel.SetActive(false);

        SchedulePanelFocus(pauseMenuPanel, firstSelectedPause);
    }

    public void ResumeGame()
    {
        isPaused = false;
        Time.timeScale = 1f;

        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(false);

        SyncTouchControls();
    }

    private void SyncTouchControls()
    {
        bool isTouch = PlayerPrefs.GetInt("VRMode", 0) == 0 && PlayerPrefs.GetInt("TouchEnabled", 1) == 1;
        SetTouchJoystickActive(isTouch && Time.timeScale > 0f && !IsMenuOpen && !DialogueManager.IsDialogueOpen);
    }

    public void OpenSettings()
    {
        // 進入設定選單時保持停用觸屏搖桿
        SetTouchJoystickActive(false);

        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(true);

        SchedulePanelFocus(settingsPanel, firstSelectedSettings);
    }

    public void CloseSettings()
    {
        SaveSettings();

        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(true);

        // 退回暫停選單時仍保持停用觸屏搖桿
        SetTouchJoystickActive(false);

        SchedulePanelFocus(pauseMenuPanel, firstSelectedPause);
    }

    private GameObject ResolveTouchCanvas()
    {
        if (touchCanvas != null) return touchCanvas;

        if (GameModeManager.Instance != null && GameModeManager.Instance.touchUICanvas != null)
        {
            touchCanvas = GameModeManager.Instance.touchUICanvas;
            return touchCanvas;
        }

        TouchUIManager touchMgr = FindAnyObjectByType<TouchUIManager>(FindObjectsInactive.Include);
        if (touchMgr != null)
        {
            touchCanvas = touchMgr.gameObject;
        }

        return touchCanvas;
    }

    private void SetTouchJoystickActive(bool active)
    {
        GameObject targetCanvas = ResolveTouchCanvas();
        if (targetCanvas != null && targetCanvas.activeSelf != active)
        {
            targetCanvas.SetActive(active);
        }
    }

    private void SchedulePanelFocus(GameObject panel, GameObject preferredTarget)
    {
        if (focusCoroutine != null) StopCoroutine(focusCoroutine);
        focusCoroutine = StartCoroutine(SetupNavigationAndFocusNextFrame(panel, preferredTarget));
    }

    private IEnumerator SetupNavigationAndFocusNextFrame(GameObject panel, GameObject preferredTarget)
    {
        yield return null;
        if (panel == null || !panel.activeInHierarchy) yield break;

        BuildVerticalExplicitNavigation(panel);

        GameObject target = (preferredTarget != null && preferredTarget.activeInHierarchy)
            ? preferredTarget
            : GetDefaultFocusForPanel(panel);

        if (target != null && EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
            EventSystem.current.SetSelectedGameObject(target);
        }
    }

    private void BuildVerticalExplicitNavigation(GameObject panel)
    {
        Selectable[] rawSelectables = panel.GetComponentsInChildren<Selectable>(false);
        List<Selectable> ordered = new List<Selectable>();

        for (int i = 0; i < rawSelectables.Length; i++)
        {
            Selectable sel = rawSelectables[i];
            if (sel != null && sel.interactable && sel.gameObject.activeInHierarchy)
            {
                ordered.Add(sel);
            }
        }

        if (ordered.Count == 0) return;

        ordered.Sort((a, b) =>
        {
            Vector3 posA = panel.transform.InverseTransformPoint(a.transform.position);
            Vector3 posB = panel.transform.InverseTransformPoint(b.transform.position);
            if (Mathf.Abs(posA.y - posB.y) > 15f)
                return posB.y.CompareTo(posA.y);
            return posA.x.CompareTo(posB.x);
        });

        for (int i = 0; i < ordered.Count; i++)
        {
            Selectable current = ordered[i];
            int prevIdx = (i - 1 + ordered.Count) % ordered.Count;
            int nextIdx = (i + 1) % ordered.Count;

            Navigation nav = current.navigation;
            nav.mode = Navigation.Mode.Explicit;
            nav.selectOnUp = ordered[prevIdx];
            nav.selectOnDown = ordered[nextIdx];
            nav.selectOnLeft = null;
            nav.selectOnRight = null;
            current.navigation = nav;

            if (current.transition == Selectable.Transition.ColorTint)
            {
                ColorBlock cb = current.colors;
                if (cb.selectedColor.r > 0.9f && cb.selectedColor.g > 0.9f && cb.selectedColor.b > 0.9f)
                {
                    cb.selectedColor = gamepadSelectedColor;
                    current.colors = cb;
                }
            }
        }
    }

    // --- 設定值儲存與即時套用 ---

    public void SaveSettings()
    {
        if (volumeSlider != null)
        {
            PlayerPrefs.SetFloat("Volume", volumeSlider.value);
            AudioListener.volume = volumeSlider.value;
        }
        LookSensitivity.SaveSliders(joystickSensitivitySlider, gyroSensitivitySlider);

        bool isVR = vrToggle != null && vrToggle.isOn;
        bool isTouch = !isVR && (touchToggle != null && touchToggle.isOn);
        bool isDebug = debugToggle != null && debugToggle.isOn;

        PlayerPrefs.SetInt("VRMode", isVR ? 1 : 0);
        PlayerPrefs.SetInt("TouchEnabled", isTouch ? 1 : 0);
        PlayerPrefs.SetInt("DebugMode", isDebug ? 1 : 0);
        PlayerPrefs.Save();

        ApplySettingsToGame();
    }

    private void ApplySettingsToGame()
    {
        if (GameModeManager.Instance != null)
        {
            GameModeManager.Instance.ApplyCurrentModes();
        }
        else
        {
            if (cameraScript != null) cameraScript.RefreshSettings();
            if (playerScript != null) playerScript.RefreshSettings();
        }

        SyncTouchControls();
    }

    private void LoadSettings()
    {
        float vol = PlayerPrefs.GetFloat("Volume", 1.0f);
        if (volumeSlider != null) volumeSlider.value = vol;
        AudioListener.volume = vol;

        LookSensitivity.LoadSliders(joystickSensitivitySlider, gyroSensitivitySlider);

        bool isVR = PlayerPrefs.GetInt("VRMode", 0) == 1;
        bool isTouch = !isVR && (PlayerPrefs.GetInt("TouchEnabled", 1) == 1);
        bool isDebug = PlayerPrefs.GetInt("DebugMode", 0) == 1;

        if (vrToggle != null) vrToggle.SetIsOnWithoutNotify(isVR);
        if (touchToggle != null) touchToggle.SetIsOnWithoutNotify(isTouch);
        if (debugToggle != null) debugToggle.SetIsOnWithoutNotify(isDebug);
    }

    // --- 場景切換邏輯 ---

    public void ReturnToDefectSelect()
    {
        isPaused = false;
        Time.timeScale = 1f;
        SceneManager.LoadScene(defectSelectSceneIndex);
    }

    public void ReturnToMainMenu()
    {
        isPaused = false;
        Time.timeScale = 1f;
        SceneManager.LoadScene(mainMenuSceneIndex);
    }
}
