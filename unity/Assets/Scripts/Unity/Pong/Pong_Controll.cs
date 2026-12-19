using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

public class Pong_Controll : Game_Controll
{
    // Projektionsfläche 1.92 x 1.08 Einheiten, Mitte = Position dieses Objekts
    private const float GegnerGrenze = 0.40f;   // halbe Tiefe (0.54) minus halbe Paddle-Länge (0.1)
    private static readonly Vector3 PaddleOffset = new Vector3(-0.06f, 0f, 0f);   // Vector3 kann nicht const sein

    [Header("Ball")]
    [SerializeField] private Rigidbody[] ballPrefabs;

    [Header("Tore")]
    [SerializeField] private BoxCollider torRot;
    [SerializeField] private BoxCollider torBlau;

    [Header("Gegner")]
    [SerializeField] private Rigidbody gegner;
    [SerializeField] private float gegnerSpeed = 0.2f;
    [SerializeField] private float manuellSpeed = 0.5f;

    [Header("Spieler-Paddle")]
    [SerializeField] private Rigidbody paddle;

    [Header("Punkte")]
    [SerializeField] private TMP_Text anzeige;
    [SerializeField] private int siegPunkte = 10;

    public int PunkteSpieler { get; private set; }
    public int PunkteGegner { get; private set; }
    public bool Modus3D { get; private set; }
    public bool PaddleFest { get; private set; }
    public bool GegnerManuell { get; private set; }

    private const string TOPIC_BALL = "ball";
    private const float BALL_INTERVALL = 0.05f;

    private Rigidbody ball;
    private float ballTimer;
    private Quaternion paddleStartRotation;
    private Vector3 gegnerStart;
    private float defaultBounceThreshold;

    protected override void Awake()
    {
        base.Awake();
        defaultBounceThreshold = Physics.bounceThreshold;
        Physics.bounceThreshold = 0.2f;   //verändert die Unity-Physik, sodass Objekte mit geringeren ges abprallen
        gegner.isKinematic = true;
        paddle.isKinematic = true;
        paddleStartRotation = paddle.rotation;
        gegnerStart = gegner.position;
    }

    protected override void TopicsAnmelden()
    {
        Advertise(TOPIC_BALL, "geometry_msgs/msg/Point");
    }

    private void Update()
    {
        ballTimer += Time.deltaTime;
        if (ball == null || ballTimer < BALL_INTERVALL) return;
        ballTimer = 0f;
        Vector2 p = RoboterKoordinaten(ball.position);
        Publish(TOPIC_BALL, new { x = p.x, y = p.y, z = 0f });
    }

    public void SetPaddleFest(bool an)   // Toggle: Paddle immer gerade, unabhängig von der Ausrichtung des Roboters
    {
        PaddleFest = an;
    }

    public void SetGegnerManuell(bool an)
    {
        GegnerManuell = an;
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        Physics.bounceThreshold = defaultBounceThreshold;
    }

    protected override void Start()
    {
        base.Start();
        if (Twin_Controll.Instance != null)
            Physics.IgnoreCollision(paddle.GetComponent<Collider>(), Twin_Controll.Instance.GetComponent<Collider>()); // ungewollte Kollision zwischen Paddle und Twin, anders nicht Lösbar?
        ResetLevel();
    }

    public override void StartLevel()
    {
        ResetLevel();
        Spawn();
    }

    public override void ResetLevel()
    {
        BallEntfernen();
        PunkteSpieler = 0;
        PunkteGegner = 0;
        gegner.position = gegnerStart;
        Anzeigen();
    }

    public override void LevelComplete()
    {
        BallEntfernen();
        base.LevelComplete();
    }

    public override void DefaultSettings()
    {
        Set3D(false); // start in 2D
        Twin_Controll twin = Twin_Controll.Instance;
        if (twin == null) return;
        twin.SetPhysik(false);
        twin.SetHitbox(false);
    }

    public void Set3D(bool an)
    {
        Modus3D = an;
        if (ball != null) ball.GetComponent<Pong_Ball>().Modus3D = an;
    }

    private void BallEntfernen()
    {
        if (ball != null) Destroy(ball.gameObject);
        ball = null;
    }

    // Main Loop für die gesamte Szene
    private void FixedUpdate() // FixedUpdate sollte für Physikalische/Mathematische Berechnungen genutzt werden
    {
        //////////  Spieler-Paddle
        Twin_Controll twin = Twin_Controll.Instance;
        if (twin != null)
        {
            Quaternion drehung = twin.transform.rotation;
            if (PaddleFest) drehung = paddleStartRotation;
            paddle.MovePosition(twin.transform.position + drehung * PaddleOffset);
            paddle.MoveRotation(drehung);
        }

        /////////// Gegner Steuerung
        Vector3 position = gegner.position;
        if (GegnerManuell)
        {
            float richtung = 0f;
            if (Keyboard.current != null && Keyboard.current.upArrowKey.isPressed) richtung += 1f;
            if (Keyboard.current != null && Keyboard.current.downArrowKey.isPressed) richtung -= 1f;
            position.z = Mathf.Clamp(position.z + richtung * manuellSpeed * Time.fixedDeltaTime, gegnerStart.z - GegnerGrenze, gegnerStart.z + GegnerGrenze);
            gegner.MovePosition(position);
        }
        else if (ball != null)
        {
            float ziel = Mathf.Clamp(ball.position.z, gegnerStart.z - GegnerGrenze, gegnerStart.z + GegnerGrenze);
            position.z = Mathf.MoveTowards(position.z, ziel, gegnerSpeed * Time.fixedDeltaTime);
            gegner.MovePosition(position);
        }

        if (ball == null) return;

        /////////// Ball-Logik
        Bounds ballBounds = ball.GetComponent<Collider>().bounds;
        bool inRot = torRot.bounds.Intersects(ballBounds);
        bool inBlau = torBlau.bounds.Intersects(ballBounds);
        if (!inRot && !inBlau) return;

        int punkte = ball.GetComponent<Pong_Ball>().Punkte;
        BallEntfernen();
        if (inRot)
            PunkteSpieler += punkte;
        else
            PunkteGegner += punkte;

        Anzeigen();

        if (PunkteSpieler >= siegPunkte || PunkteGegner >= siegPunkte)
            LevelComplete();
        else
            Spawn();
    }

    private void Spawn() //spawnt den Ball mit random Richtung
    {
        // Instantiate erzeugt eine Kopie des Prefabs (Prefabs sind in Unity erstellte "Blueprints"). Darauf auchten, dass ballPrefabs mit den richtigen Objekten mit den richtigen Eigenschaften belegt ist
        Rigidbody prefab = ballPrefabs[Random.Range(0, ballPrefabs.Length)];
        ball = Instantiate(prefab, transform.position, Quaternion.identity, transform);
        float seite = 1f;
        if (Random.value < 0.5f) seite = -1f;
        Vector3 richtung = Quaternion.Euler(0f, Random.Range(-30f, 30f), 0f) * Vector3.right * seite;
        Pong_Ball eigenschaften = ball.GetComponent<Pong_Ball>();
        eigenschaften.Modus3D = Modus3D;
        ball.linearVelocity = richtung * eigenschaften.StartSpeed;
    }

    private void Anzeigen() // Zeigt den Punktestand im Spiel an
    {
        string sieger = " ";
        if (PunkteSpieler >= siegPunkte) sieger = "<color=blue>Blau gewinnt</color>";
        if (PunkteGegner >= siegPunkte) sieger = "<color=red>Rot gewinnt</color>";
        anzeige.text = PunkteGegner + " : " + PunkteSpieler + "\n" + sieger;
    }
}
