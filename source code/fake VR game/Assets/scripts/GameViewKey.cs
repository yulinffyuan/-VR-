#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.InputSystem.Controls;

// Game 視窗有時只收到 IMGUI 鍵盤事件。保留同一幀按下又放開的短按，
// 並略過 Input System 已處理的按鍵與作業系統長按時的重複 KeyDown。
internal struct GameViewKey
{
    private bool held;
    private bool pending;

    public void Observe(Event e, KeyControl key)
    {
        if (e.type == EventType.KeyUp)
        {
            held = false;
            return;
        }

        if (e.type != EventType.KeyDown || held || e.control || e.command || e.alt || !Application.isFocused)
            return;
        if (key != null && (key.isPressed || key.wasPressedThisFrame))
            return;

        held = true;
        pending = true;
    }

    public bool Read(bool allowHold)
    {
        bool pressed = pending;
        pending = false;
        return pressed || (allowHold && held);
    }
}
#endif
