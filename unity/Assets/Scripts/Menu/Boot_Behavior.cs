using UnityEngine;
using TMPro;

// Statusanzeige für einen Boot-/Connect-Button. Liegt auf dem TextMeshPro-Label des Buttons.
public class Boot_Behavior : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI buttonText;

    private TextMeshProUGUI label;
    private string defaultText;
    private Color defaultColor;
    private string defaultButtonText;

    private void Awake()
    {
        // GetComponent<T>(): sucht eine Komponente vom Typ T auf demselben GameObject.
        label = GetComponent<TextMeshProUGUI>();
        defaultText = label.text;
        defaultColor = label.color;
        defaultButtonText = buttonText.text;
    }

    public void Setdefault()    => Set(defaultText, defaultColor, defaultButtonText); // Setdefault() stellt den ursprünglichen Text wieder her z.b boot o. connect
    public void SetBooting()    => Set("Booting...", Color.orange, "cancel");
    public void SetActive()     => Set("Active", Color.green, "reboot");
    public void SetConnecting() => Set("Connecting...", Color.orange, "cancel");
    public void SetConnected()  => Set("Connected", Color.green, "disconnect");

    private void Set(string text, Color color, string button)
    {
        label.text = text;
        label.color = color;
        if (buttonText != null) buttonText.text = button;
    }
}
