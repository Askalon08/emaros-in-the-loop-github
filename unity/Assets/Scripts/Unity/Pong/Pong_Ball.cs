using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class Pong_Ball : MonoBehaviour
{
    public bool Modus3D { get; set; }

    [SerializeField] private float startSpeed = 0.1f;   // Unity-Einheiten pro Sekunde, da aktuelle Skalierung zwischen Unity und Realität ungefähr 1:1 ist, entspricht das m/s
    [SerializeField] private float minSpeed = 0.1f;
    [SerializeField] private float maxSpeed = 1f;
    [SerializeField] private float paddleFaktor = 1.2f;
    [SerializeField] private float paddleFlat = 0.05f;
    [SerializeField] private float paddleBounce = 0.5f;
    [SerializeField] private float minWinkel = 10f;
    [SerializeField] private int punkte = 1;

    public float StartSpeed { get { return startSpeed; } }
    public int Punkte { get { return punkte; } }

    private Rigidbody body;
    private float spielfeldHöhe;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        spielfeldHöhe = transform.position.y;
    }

    private void FixedUpdate()
    {
        // RigidbodyConstraints are bit masks, thus you can use + or | (bitwise OR) to set several constraints at once.
        // To disable a single constraint, AND rigidbody.constraints with the negated mask (~)
        if (body.useGravity != Modus3D)
        {
            body.useGravity = Modus3D;
            if (Modus3D)
            {
                body.constraints &= ~RigidbodyConstraints.FreezePositionY;
            }
            else
            {
                body.constraints |= RigidbodyConstraints.FreezePositionY;
                body.position = new Vector3(body.position.x, spielfeldHöhe, body.position.z);
                body.linearVelocity = new Vector3(body.linearVelocity.x, 0f, body.linearVelocity.z);
            }
        }

        Vector3 vel = body.linearVelocity;
        Vector3 flat = new Vector3(vel.x, 0f, vel.z); // Korrekturgeschwindigkeit
        flat = flat.normalized * Mathf.Clamp(flat.magnitude, minSpeed, maxSpeed);
        body.linearVelocity = new Vector3(flat.x, vel.y, flat.z);
    }

    private void OnCollisionEnter(Collision collision)
    {
        Abprallen(collision, true);
    }

    private void OnCollisionStay(Collision collision)
    {
        Abprallen(collision, false);
    }

    // Wird nach jeder Berührung aufgerufen (Enter = erster Kontakt, Stay = solange der Ball etwas berührt)
    // Unity hat den Abprall zu diesem Zeitpunkt schon berechnet, hier wird die Geschwindigkeit nur noch nachkorrigiert
    // -Paddle-Treffer: Ball schneller machen und ggf. nach oben schubsen (nur beim ersten Kontakt, sonst jeden Frame)
    // -immer: Ball muss mindestens im Winkel minWinkel von der Fläche wegfliegen sonnst kann es zum Entlangrutschen an der Wand und Zittern vor dem Paddle kommen
    private void Abprallen(Collision collision, bool first)
    {
        if (collision.contactCount == 0) return; // bei Stay kann es Kontakte ohne Punkte geben
        Vector3 normal = collision.GetContact(0).normal; // Normale der Oberfläche: Pfeil, der senkrecht von der getroffenen Fläche weg zum Ball zeigt
        normal.y = 0f;
        if (normal.sqrMagnitude < 0.01f) return; // Normale zeigt fast nur nach oben also dem Boden im 3D-Modus, wird ignoriert
        normal.Normalize(); // Länge wieder auf 1, damit sie als reine Richtung verwendet werden kann

        Vector3 vel = body.linearVelocity;
        Vector3 flat = new Vector3(vel.x, 0f, vel.z);

        // Paddles sind die einzigen kinematischen Rigidbodys, Wände haben gar keinen
        bool paddle = collision.rigidbody != null && collision.rigidbody.isKinematic;
        if (paddle && first)
        {
            flat = flat * paddleFaktor + normal * paddleFlat; // Faktor: prozentual schneller, Flat: fester Schub vom Paddle weg
            if (Modus3D) vel.y += paddleBounce * collision.relativeVelocity.magnitude;
        }
        // da Aufprallwinkel etc. von Unity berechnet wird sind nur Anpassungen im Nachhinein möglich
        // Dot(flat, normal) = wie schnell der Ball sich von der Fläche entfernt (negativ = fliegt auf die Fläche zu)
        float speed = flat.magnitude;
        float abpraller = Vector3.Dot(flat, normal);
        float minAbpraller = speed * Mathf.Sin(minWinkel * Mathf.Deg2Rad); // min geschwindigkeit, damit der minWinkel erreit werden kann 
        if (abpraller < minAbpraller)// ist er zu flach, wird der fehlende Teil in Richtung der Normalen dazuaddiert und danach wieder auf das alte Tempo gebracht
            flat = (flat + normal * (minAbpraller - abpraller)).normalized * speed;
        body.linearVelocity = new Vector3(flat.x, vel.y, flat.z);
    }
}
