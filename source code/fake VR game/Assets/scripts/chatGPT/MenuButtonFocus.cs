using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>讓游標、鍵盤與手把共用主選單的同一個焦點。</summary>
[RequireComponent(typeof(Button))]
public sealed class MenuButtonFocus : MonoBehaviour, ISelectHandler, IDeselectHandler, IPointerEnterHandler
{
    [SerializeField] private Image background;
    [SerializeField] private TMP_Text label;
    [SerializeField] private Image icon;
    [SerializeField] private Image arrow;

    private static readonly Color32 Navy = new Color32(32, 57, 82, 255);
    private static readonly Color32 Mint = new Color32(144, 227, 215, 255);
    private static readonly Color32 Ink = new Color32(16, 41, 59, 255);

    public void OnSelect(BaseEventData eventData) => SetFocus(true);
    public void OnDeselect(BaseEventData eventData) => SetFocus(false);

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (EventSystem.current != null && !EventSystem.current.alreadySelecting && GetComponent<Button>().IsInteractable())
            EventSystem.current.SetSelectedGameObject(gameObject, eventData);
    }

    private void SetFocus(bool focused)
    {
        background.color = focused ? Mint : Navy;
        label.color = focused ? Ink : new Color32(255, 254, 250, 255);
        icon.color = focused ? Ink : new Color32(188, 229, 226, 255);
        arrow.enabled = focused;
    }

    private void OnEnable() => SetFocus(EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject);
}
