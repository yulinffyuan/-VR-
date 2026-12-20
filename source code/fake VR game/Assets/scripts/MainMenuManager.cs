using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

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

    [Header("體驗前須知與場景切換")]
    [SerializeField] private ExperienceNotice experienceNotice;
    [SerializeField] private string nextSceneName = "DefectSelectScene";

    [Header("搖桿選單導覽手感")]
    [Tooltip("使用右蘑菇頭調整 Slider 時的每秒變化比例")]
    public float rightStickSliderSpeed = 0.65f;
    [Tooltip("選中設定項目時的高亮顏色（方便在 VR 眼鏡中辨識）")]
    public Color gamepadSelectedColor = new Color(1f, 0.86f, 0.35f, 1f);

    private Coroutine focusCoroutine;
    private float rightStickNavCooldown = 0f;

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

    void Update()
    {
        GameObject activePanel = GetActivePanel();
        if (activePanel == null) return;

        // 1. 焦點自動尋回：若因滑鼠點擊空白處導致焦點遺失，只要玩家推動任一蘑菇頭或十字鍵立即恢復焦點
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

        // 2. 支援右蘑菇頭直接上下切換設定項目與左右調整滑桿（左蘑菇頭與十字鍵由 InputSystemUIInputModule 原生處理）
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

        // 右蘑菇頭左右推動：平滑調整目前選中的 Slider 數值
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

        // 右蘑菇頭上下推動：切換上一個 / 下一個設定選項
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
        if (mainMenuPanel != null && mainMenuPanel.activeInHierarchy) return mainMenuPanel;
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
        else if (panel == mainMenuPanel)
        {
            if (firstSelectedMainMenu != null && firstSelectedMainMenu.activeInHierarchy)
                return firstSelectedMainMenu;
        }

        Selectable firstSelectable = panel.GetComponentInChildren<Selectable>(false);
        return firstSelectable != null ? firstSelectable.gameObject : null;
    }

    private void OnVRToggleChanged(bool isOn)
    {
        if (isOn && touchToggle != null)
            touchToggle.SetIsOnWithoutNotify(false);
        SaveSettings();
    }

    private void OnTouchToggleChanged(bool isOn)
    {
        if (isOn && vrToggle != null)
            vrToggle.SetIsOnWithoutNotify(false);
        SaveSettings();
    }

    // --- 面板切換與焦點控制 ---

    public void ShowMainMenu()
    {
        if (settingsPanel != null && settingsPanel.activeSelf)
            SaveSettings();

        if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
        if (settingsPanel != null) settingsPanel.SetActive(false);

        SchedulePanelFocus(mainMenuPanel, firstSelectedMainMenu);
    }

    public void ShowSettings()
    {
        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(true);

        SchedulePanelFocus(settingsPanel, firstSelectedSettings);
    }

    private void SchedulePanelFocus(GameObject panel, GameObject preferredTarget)
    {
        if (focusCoroutine != null) StopCoroutine(focusCoroutine);
        focusCoroutine = StartCoroutine(SetupNavigationAndFocusNextFrame(panel, preferredTarget));
    }

    private IEnumerator SetupNavigationAndFocusNextFrame(GameObject panel, GameObject preferredTarget)
    {
        // 等待一幀，確保所有剛啟用的 Slider / Toggle / Button 已完成佈局與 OnEnable 註冊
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

    /// <summary>
    /// 將面板內所有可互動元件由上而下建立明確的上下導覽鏈，並強化選中顏色回饋
    /// </summary>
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
                return posB.y.CompareTo(posA.y); // Y 軸由高到低（上到下）
            return posA.x.CompareTo(posB.x);     // 同高度時 X 軸由左到右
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

            // 若選中顏色與預設白色過於接近，自動套用高辨識亮黃色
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

    // --- 主選單功能 ---

    public void StartGame()
    {
        if (experienceNotice == null)
        {
            Debug.LogError("主選單未綁定體驗前須知。", this);
            return;
        }
        if (!mainMenuPanel.activeInHierarchy || experienceNotice.gameObject.activeSelf) return;

        if (focusCoroutine != null) StopCoroutine(focusCoroutine);
        mainMenuPanel.SetActive(false);
        experienceNotice.Open(ShowMainMenu, ContinueToSelection);
    }

    private void ContinueToSelection()
    {
        SaveSettings();
        SceneManager.LoadScene(nextSceneName);
    }

    public void QuitGame()
    {
        SaveSettings();
        Application.Quit();
    }

    // --- 設定值儲存與讀取 (PlayerPrefs) ---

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

        if (GameModeManager.Instance != null)
            GameModeManager.Instance.ApplyCurrentModes();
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
}
