using UnityEngine;
using UnityEngine.UI;

// einfache Klasse um in Unity das Verhalten von Toggle Buttons zu steuern

[RequireComponent(typeof(Toggle))]
public class Toggle_Behavior : MonoBehaviour
{
    [SerializeField] private RectTransform knob;
    [SerializeField] private Image background;
    [SerializeField] private float offset = 10f;
    [SerializeField] private Color onColor = Color.green;
    [SerializeField] private Color offColor = Color.white;

    private Toggle toggle;
    private bool angezeigt;

    void Awake()
    {
        toggle = GetComponent<Toggle>();
        UpdateToggle(toggle.isOn);
    }

    void Update()
    {
        if (toggle.isOn != angezeigt) UpdateToggle(toggle.isOn);
    }

    void UpdateToggle(bool isOn)
    {
        angezeigt = isOn;
        if (isOn)
        {
            knob.anchoredPosition = new Vector2(offset, 0f);
            background.color = onColor;
        }
        else
        {
            knob.anchoredPosition = new Vector2(-offset, 0f);
            background.color = offColor;
        }
    }
}
