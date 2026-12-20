using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>主選單內的體驗前須知。每次開啟都重新倒數，僅由確認按鈕送出。</summary>
public sealed class ExperienceNotice : MonoBehaviour
{
    [Header("閱讀時間（秒）")]
    [SerializeField, Min(1)] private int waitSeconds = 3;
    [SerializeField] private Button backButton;
    [SerializeField] private Button continueButton;
    [SerializeField] private GameObject waitingContent;
    [SerializeField] private TMP_Text countdownLabel;
    [SerializeField] private GameObject readyContent;

    private Action onBack, onContinue;
    private Navigation backNavigation;
    private float readyAt;
    private int secondsLeft;
    private bool stickHeld;

    private void Awake()
    {
        backNavigation = backButton.navigation;
        backButton.onClick.AddListener(Back);
        continueButton.onClick.AddListener(Confirm);
    }

    public void Open(Action back, Action proceed)
    {
        if (gameObject.activeSelf) return;
        onBack = back;
        onContinue = proceed;
        stickHeld = false;
        secondsLeft = Mathf.Max(1, waitSeconds);
        readyAt = Time.unscaledTime + secondsLeft;
        continueButton.interactable = false;
        waitingContent.SetActive(true);
        readyContent.SetActive(false);
        UpdateLabel();
        gameObject.SetActive(true);
        // Explicit 導覽仍能選到不可按的按鈕，閱讀期間先移除通往確認鍵的連結。
        backButton.navigation = new Navigation { mode = Navigation.Mode.Explicit };
        // 不把「開始遊戲」的連按轉交給返回鍵。
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    private void UpdateLabel() => countdownLabel.SetText("請詳閱須知（{0} 秒）", secondsLeft);

    private void Update()
    {
        var keyboard = Keyboard.current;
        var pad = Gamepad.current;
        if (keyboard?.escapeKey.wasPressedThisFrame == true || pad?.buttonEast.wasPressedThisFrame == true)
        {
            Back();
            return;
        }

        if (secondsLeft > 0) UpdateCountdown();
        HandleNavigation(keyboard, pad);
    }

    private void UpdateCountdown()
    {
        int seconds = Mathf.Max(0, Mathf.CeilToInt(readyAt - Time.unscaledTime));
        if (seconds == secondsLeft) return;
        secondsLeft = seconds;
        if (secondsLeft > 0)
        {
            UpdateLabel();
            return;
        }
        waitingContent.SetActive(false);
        readyContent.SetActive(true);
        continueButton.interactable = true;
        backButton.navigation = backNavigation;
        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null)
            continueButton.Select();
    }

    private void HandleNavigation(Keyboard keyboard, Gamepad pad)
    {
        // 左搖桿與方向鍵由 EventSystem 處理。另支援右搖桿及點到空白處後找回焦點。
        var events = EventSystem.current;
        if (events == null) return;
        Vector2 stick = pad != null ? pad.rightStick.ReadValue() : Vector2.zero;
        if (stick.sqrMagnitude < 0.12f) stickHeld = false;
        if (!stickHeld && stick.sqrMagnitude > 0.36f)
        {
            stickHeld = true;
            bool toBack = Mathf.Abs(stick.x) > Mathf.Abs(stick.y) ? stick.x < 0 : stick.y > 0;
            (toBack || secondsLeft > 0 ? backButton : continueButton).Select();
        }
        else if (events.currentSelectedGameObject == null &&
                 ((pad != null && (pad.leftStick.ReadValue().sqrMagnitude > 0.36f || pad.dpad.IsPressed())) ||
                  (keyboard != null && (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.rightArrowKey.wasPressedThisFrame ||
                                         keyboard.upArrowKey.wasPressedThisFrame || keyboard.downArrowKey.wasPressedThisFrame))))
        {
            (secondsLeft > 0 ? backButton : continueButton).Select();
        }
    }

    private void Back() => Finish(onBack);

    private void Confirm()
    {
        if (secondsLeft == 0 && continueButton.IsInteractable()) Finish(onContinue);
    }

    private void Finish(Action next)
    {
        if (next == null) return;
        onBack = onContinue = null;
        gameObject.SetActive(false);
        next();
    }
}
