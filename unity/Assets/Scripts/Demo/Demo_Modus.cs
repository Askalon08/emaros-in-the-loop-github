using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DefaultExecutionOrder(-5)]
public class Demo_Modus : MonoBehaviour
{
    public static Demo_Modus Instance { get; private set; }
    public static bool Aktiv { get; private set; }

    private const float HALBE_BREITE = 0.96f;
    private const float HALBE_TIEFE = 0.54f;
    private const float ROBOTER_RADIUS = 0.058f;

    [SerializeField] private GameObject hinweis;
    [SerializeField] private GameObject statusPanel;
    [SerializeField] private Image levelHintergrund;
    [SerializeField] private GameObject fpsAnzeige;
    [SerializeField] private RectTransform[] levelKnöpfe;
    [SerializeField] private float knopfVersatz = 780f;
    [SerializeField] private float maxLinear = 0.35f;
    [SerializeField] private float maxDrehen = 120f;
    [SerializeField] private float beschleunigung = 1.2f;
    [SerializeField] private float drehBeschleunigung = 600f;
    [SerializeField] private float bildBreite = 0.3f;
    [SerializeField] private Vector3 pongStart = new Vector3(0.8f, 0f, 0f);

    private Vector3 position;
    private float yaw;
    private float linear;
    private float drehen;
    private bool verschoben;

    private void Awake()
    {
        Instance = this;
        Aktiv = false;
        hinweis.SetActive(false);
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        SceneManager.sceneUnloaded += OnSceneUnloaded;
        SceneManager.activeSceneChanged += OnSceneChanged;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        SceneManager.activeSceneChanged -= OnSceneChanged;
    }

    public void Starten()
    {
        Vera_Controll vera = Vera_Controll.Instance;
        if (!vera.DemoStarten())
        {
            vera.Log("Demo nicht möglich, VERA läuft bereits");
            return;
        }
        Aktiv = true;
        hinweis.SetActive(true);
        Zurücksetzen();
        vera.Log("Demo gestartet, der Roboter wird simuliert");
    }

    public void Beenden()
    {
        if (!Aktiv) return;
        Aktiv = false;
        hinweis.SetActive(false);
        Vera_Controll.Instance.DemoBeenden();
        Emaros_Controll.Instance.ClearGewollt();
    }

    public void Zurücksetzen()
    {
        if (!Aktiv) return;
        position = Vector3.zero;
        if (SceneManager.GetActiveScene().name == "Pong_Scene") position = pongStart;
        yaw = 0f;
        linear = 0f;
        drehen = 0f;
        Vera_Controll.Instance.SetDemoPosition(position, yaw);
        if (Twin_Controll.Instance != null) Twin_Controll.Instance.Versetzen(position, yaw);
    }

    private void OnSceneChanged(Scene alt, Scene neu)
    {
        Zurücksetzen();
    }

    private void OnSceneLoaded(Scene szene, LoadSceneMode modus)
    {
        if (!Aktiv || modus != LoadSceneMode.Additive) return;

        PanelsZeigen(false);
        foreach (GameObject wurzel in szene.GetRootGameObjects())
        {
            foreach (Camera kamera in wurzel.GetComponentsInChildren<Camera>(true)) KameraEinrichten(kamera);
        }
        if (Game_Controll.Instance == null && Twin_Controll.Instance != null) Twin_Controll.Instance.SetPhysik(true);
    }

    private void OnSceneUnloaded(Scene szene)
    {
        PanelsZeigen(true);
    }

    private void PanelsZeigen(bool an)
    {
        statusPanel.SetActive(an);
        levelHintergrund.enabled = an;
        fpsAnzeige.SetActive(an);
        if (verschoben != an) return;
        verschoben = !an;
        float versatz = knopfVersatz;
        if (an) versatz = -knopfVersatz;
        foreach (RectTransform knopf in levelKnöpfe) knopf.anchoredPosition += new Vector2(versatz, 0f);
    }

    private void KameraEinrichten(Camera kamera)
    {
        kamera.targetDisplay = 0;
        kamera.depth = 1f;
        if (!kamera.orthographic) return;
        float höhe = bildBreite * Screen.width / Screen.height * HALBE_TIEFE / HALBE_BREITE;
        kamera.rect = new Rect(1f - bildBreite - 0.01f, 0.02f, bildBreite, höhe);
        kamera.depth = 2f;
    }

    private bool TextEingabe()
    {
        if (EventSystem.current == null || EventSystem.current.currentSelectedGameObject == null) return false;
        return EventSystem.current.currentSelectedGameObject.GetComponent<TMP_InputField>() != null;
    }

    private void FixedUpdate()
    {
        if (!Aktiv) return;

        float vor = 0f;
        float seite = 0f;
        if (Keyboard.current != null && !TextEingabe())
        {
            if (Keyboard.current.wKey.isPressed) vor += 1f;
            if (Keyboard.current.sKey.isPressed) vor -= 1f;
            if (Keyboard.current.dKey.isPressed) seite += 1f;
            if (Keyboard.current.aKey.isPressed) seite -= 1f;
        }

        Fahren(vor, seite);
    }

    private void Fahren(float vor, float seite)
    {
        float dt = Time.fixedDeltaTime;
        linear = Mathf.MoveTowards(linear, vor * maxLinear, beschleunigung * dt);
        drehen = Mathf.MoveTowards(drehen, seite * maxDrehen, drehBeschleunigung * dt);
        Emaros_Controll.Instance.SetGewollt(linear, -drehen * Mathf.Deg2Rad);

        float fahrt = linear;
        float drehung = drehen;
        Twin_Controll twin = Twin_Controll.Instance;
        if (twin != null)
        {
            fahrt = Mathf.Clamp(fahrt, -twin.ErlaubtRückwärts, twin.ErlaubtVorwärts);
            float erlaubt = twin.ErlaubtDrehen * Mathf.Rad2Deg;
            drehung = Mathf.Clamp(drehung, -erlaubt, erlaubt);
        }

        yaw += drehung * dt;
        position += Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (fahrt * dt);
        position.x = Mathf.Clamp(position.x, -HALBE_BREITE + ROBOTER_RADIUS, HALBE_BREITE - ROBOTER_RADIUS);
        position.z = Mathf.Clamp(position.z, -HALBE_TIEFE + ROBOTER_RADIUS, HALBE_TIEFE - ROBOTER_RADIUS);
        Vera_Controll.Instance.SetDemoPosition(position, yaw);
    }
}
