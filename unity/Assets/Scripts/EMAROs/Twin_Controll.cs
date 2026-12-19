using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider), typeof(MeshRenderer))]
public class Twin_Controll : MonoBehaviour
{
    public static Twin_Controll Instance { get; private set; }

    [SerializeField] private GameObject overlay;
    [SerializeField] private GameObject overlayRoh;
    [SerializeField] private Transform overlayVerbindung;

    [Header("Gewichtung Kalman / Fahrbefehl")]
    [SerializeField] private float minAbweichung = 0.01f;
    [SerializeField] private float maxAbweichung = 0.05f;
    [SerializeField] private float gewichtRate = 10f;

    [Header("Rückkopplung")]
    [SerializeField] private float sendeIntervall = 0.05f;

    [Header("UI (optional, Panel in derselben Szene)")]
    [SerializeField] private Toggle sichtbarToggle;
    [SerializeField] private Toggle hitboxToggle;
    [SerializeField] private Toggle physikToggle;
    [SerializeField] private Toggle trackingToggle;
    [SerializeField] private Toggle overlayToggle;

    private const float FREI = float.MaxValue;

    private MeshRenderer meshRenderer;
    private Rigidbody body;
    private CapsuleCollider capsule;
    private Twin_Motion motion;
    private float grenzeVorwärts = FREI;
    private float grenzeRückwärts = FREI;
    private float grenzeDrehen = FREI;
    private float sendeTimer;

    public Vector3 EmarosPosition { get; private set; } // tatsächliche Position, relativ zur Projektion (von Vera_Controll.RobotPosition)
    public Vector3 EmarosGeschwindigkeit { get; private set; } // berechnete Geschwindigkeit
    public Vector3 TwinPosition { get { return body.position; } } // aktuelle Position
    public Vector3 EmarosWeltPosition { get { return Ursprung() + EmarosPosition; } }
    public float Gewicht { get; private set; }
    public float ErlaubtVorwärts { get; private set; } = FREI;
    public float ErlaubtRückwärts { get; private set; } = FREI;
    public float ErlaubtDrehen { get; private set; } = FREI;
    public float Yaw { get; private set; }
    public bool Tracking { get; private set; } = true;
    public bool Sichtbar { get { return meshRenderer.enabled; } } // verknüpft die Werte der Boolean an den Zustand der Komponenten
    public bool Hitbox { get { return capsule.enabled; } }
    public bool Kinematisch { get { return body.isKinematic; } }
    public bool Overlay { get { return overlay.activeSelf; } } // Overlay ist in "beamer"-Koordinaten, also Beamer-Verzerrung und Parallaxe. Sollte immer genau auf den Marker oben treffen

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        capsule = GetComponent<CapsuleCollider>();
        meshRenderer = GetComponent<MeshRenderer>();
        motion = GetComponent<Twin_Motion>();
        body.isKinematic = true;
        EmarosPosition = body.position - Ursprung();
        Yaw = body.rotation.eulerAngles.y;
    }

    // Ursprung: ist der Offset für die mitte der Projektion in der Szene, also Position des Parents. (darf verschoben, aber nicht gedreht oder skaliert werden)
    public Vector3 Ursprung()
    {
        if (transform.parent == null) return Vector3.zero;
        return transform.parent.position; // Achtung Refrenz geht kaputt, wenn im Editor die Objektstruktur verändert wird 
    }

    private void OnEnable()
    {
        Instance = this;
    }

    private void OnDisable()
    {
        if (Instance == this) Instance = null;
        Senden(FREI, FREI, FREI);
    }

    
    private void Update() // Overlay hat keine Physik, kann jeden Frame (also in Update) gesetzt werden
    {
        // SetIsOnWithoutNotify: setzt den Haken, ohne onValueChanged auszulösen (sonst würde der Twin wieder umgeschaltet)
        if (sichtbarToggle != null) sichtbarToggle.SetIsOnWithoutNotify(Sichtbar);
        if (hitboxToggle != null)   hitboxToggle.SetIsOnWithoutNotify(Hitbox);
        if (physikToggle != null)   physikToggle.SetIsOnWithoutNotify(!Kinematisch);
        if (trackingToggle != null) trackingToggle.SetIsOnWithoutNotify(Tracking);
        if (overlayToggle != null)  overlayToggle.SetIsOnWithoutNotify(Overlay);

        Vera_Controll vera = Vera_Controll.Instance;
        if (!Tracking || vera == null || !vera.SetupFertig) return;

        Vector3 pos = Ursprung() + vera.MarkerPosition;
        pos.y = overlay.transform.position.y;
        overlay.transform.SetPositionAndRotation(pos, vera.RobotRotation);

        Vector3 roh = Ursprung() + vera.MarkerPositionRoh;
        roh.y = pos.y;
        if (overlayRoh != null) overlayRoh.transform.SetPositionAndRotation(roh, vera.RobotRotation);

        if (overlayVerbindung != null)
        {
            Vector3 richtung = roh - pos;
            Vector3 mitte = (pos + roh) / 2f;
            mitte.y = overlayVerbindung.position.y;
            overlayVerbindung.position = mitte;
            if (richtung.sqrMagnitude > 0.000001f) overlayVerbindung.rotation = Quaternion.LookRotation(richtung);
            Vector3 skalierung = overlayVerbindung.localScale;
            skalierung.z = richtung.magnitude;
            overlayVerbindung.localScale = skalierung;
        }
    }

    private void FixedUpdate() // wird abhängig von der internen "Physik?"-Engine aufgerufen anstatt abhängig von der Framerate
    {
        Vera_Controll vera = Vera_Controll.Instance;
        if (Tracking && vera != null && vera.SetupFertig)
        {
            Vector3 position = vera.RobotPosition;
            Emaros_Controll emaros = Emaros_Controll.Instance;
            if (emaros != null && emaros.IsReady)
            {
                Vector3 vorne = vera.RobotRotation * Vector3.forward;
                Vector3 befehl = vera.RobotPositionRoh + vorne * (emaros.BefehlLinear / vera.MmProPixel * vera.Vorlaufzeit);
                float zielGewicht = Mathf.InverseLerp(minAbweichung, maxAbweichung, Vector3.Distance(vera.RobotPosition, befehl));
                Gewicht = Mathf.MoveTowards(Gewicht, zielGewicht, gewichtRate * Time.fixedDeltaTime);
                position = Vector3.Lerp(vera.RobotPosition, befehl, Gewicht);
            }
            if (position != EmarosPosition)
                EmarosGeschwindigkeit = (position - EmarosPosition) / Time.fixedDeltaTime;
            EmarosPosition = position;
            Yaw = vera.RobotRotation.eulerAngles.y;
        }
        else
        {
            EmarosGeschwindigkeit = Vector3.zero;
        }

        // Twin folgt direkt der vorhergesagten Position, damit der Vorsprung des Kalman-Filters erhalten bleibt und zeit zum "Physikverhalten" bleibt
        Vector3 ziel = Ursprung() + EmarosPosition;
        ziel.y = body.position.y;

        if (body.isKinematic)
        {
            body.MovePosition(ziel);
            if (ErlaubtVorwärts != FREI || ErlaubtRückwärts != FREI || ErlaubtDrehen != FREI) Senden(FREI, FREI, FREI);
        }
        else
        {
            if (motion == null)
            {
                Vector3 abstandVektor = ziel - body.position;
                abstandVektor.y = 0f;
                body.linearVelocity = abstandVektor / Time.fixedDeltaTime; // dynamisch: Geschwindigkeit vorgeben, Kollisionen löst die Physik selbst
            }
            ErlaubtVorwärts = grenzeVorwärts;
            ErlaubtRückwärts = grenzeRückwärts;
            ErlaubtDrehen = grenzeDrehen;
            sendeTimer += Time.fixedDeltaTime;
            if (sendeTimer >= sendeIntervall)
            {
                sendeTimer = 0f;
                Senden(ErlaubtVorwärts, ErlaubtRückwärts, ErlaubtDrehen);
            }
        }
        body.MoveRotation(Quaternion.Euler(0f, Yaw, 0f));
        grenzeVorwärts = FREI;
        grenzeRückwärts = FREI;
        grenzeDrehen = FREI;
    }

    public void Begrenzen(float vorwärts, float rückwärts, float drehen)
    {
        grenzeVorwärts = Mathf.Min(grenzeVorwärts, vorwärts);
        grenzeRückwärts = Mathf.Min(grenzeRückwärts, rückwärts);
        grenzeDrehen = Mathf.Min(grenzeDrehen, drehen);
    }

    private void Senden(float vorwärts, float rückwärts, float drehen)
    {
        ErlaubtVorwärts = vorwärts;
        ErlaubtRückwärts = rückwärts;
        ErlaubtDrehen = drehen;
        if (Emaros_Controll.Instance != null) Emaros_Controll.Instance.SendDriveSpeeds(vorwärts, rückwärts, drehen);
    }

    ////////////////////// Einstellungen für den Roboter, zur Laufzeit ///////////////////
    public void SetSichtbar(bool an) {meshRenderer.enabled = an;}
    public void SetTracking(bool an) {Tracking = an;}
    public void SetOverlay(bool an)
    {
        overlay.SetActive(an);
        if (overlayRoh != null) overlayRoh.SetActive(an);
        if (overlayVerbindung != null) overlayVerbindung.gameObject.SetActive(an);
    }
    public void SetHitbox(bool an)
    {
        capsule.enabled = an;
        if (!an) body.isKinematic = true; // physische "rückkopplung" geht nur wenn Hitbox schon aktiv
    }
    public void SetPhysik(bool an)
    {
        if (an) capsule.enabled = true;
        body.isKinematic = !an;
    }
    ///////////////////////////////////////////////////////////////////////////////////////

    public void Versetzen(Vector3 position, float yaw)
    {
        EmarosPosition = position;
        EmarosGeschwindigkeit = Vector3.zero;
        Yaw = yaw;
        Vector3 ziel = Ursprung() + position;
        ziel.y = body.position.y;
        body.position = ziel;
        body.rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    public void SetPosition(string text)
    {
        string[] werte = text.Split(' ');
        float x = float.Parse(werte[0], CultureInfo.InvariantCulture); // CultureInfo.InvariantCulture: akzeptiert unterschiedliche Schreibweisen von Kommazahlen, also ob 3.4 oder 3,4
        float z = float.Parse(werte[1], CultureInfo.InvariantCulture);
        EmarosPosition = new Vector3(x, 0f, z);
        Yaw = float.Parse(werte[2], CultureInfo.InvariantCulture);
        Tracking = false; // kann je nach Designentscheidung raus- oder reingenommen werden

        Vector3 ziel = Ursprung() + EmarosPosition;
        ziel.y = body.position.y;
        body.position = ziel;
    }
}
