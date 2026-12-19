using UnityEngine;

[RequireComponent(typeof(Twin_Controll), typeof(Rigidbody))]
public class Twin_Motion : MonoBehaviour
{
    [SerializeField] private int mittelFrames = 5;
    [SerializeField] private float korrektur = 5f;
    [SerializeField] private float maxVorsprung = 0.05f;

    public Vector3 Gesetzt { get; private set; }
    public float SollVorne { get; private set; }

    private Twin_Controll twin;
    private Rigidbody body;
    private Vector3[] verlauf = new Vector3[0];
    private int index;

    private void Awake()
    {
        twin = GetComponent<Twin_Controll>();
        body = GetComponent<Rigidbody>();
    }

    private void FixedUpdate()
    {
        if (body.isKinematic) return;

        if (verlauf.Length != mittelFrames) verlauf = new Vector3[Mathf.Max(1, mittelFrames)];
        verlauf[index] = twin.EmarosGeschwindigkeit;
        index = (index + 1) % verlauf.Length;
        Vector3 mittel = Vector3.zero;
        foreach (Vector3 v in verlauf) mittel += v;
        mittel /= verlauf.Length;

        Vector3 vorne = Quaternion.Euler(0f, twin.Yaw, 0f) * Vector3.forward;
        SollVorne = Vector3.Dot(mittel, vorne);
        Emaros_Controll emaros = Emaros_Controll.Instance;
        Vera_Controll vera = Vera_Controll.Instance;
        if (emaros != null && emaros.GewolltVorhanden && vera != null)
            SollVorne = emaros.GewolltLinear / vera.MmProPixel;

        Vector3 abstand = twin.EmarosWeltPosition - body.position;
        abstand.y = 0f;
        Vector3 vel = vorne * SollVorne + abstand * korrektur;
        float entfernung = abstand.magnitude;
        if (entfernung > maxVorsprung)
            vel += abstand / entfernung * (entfernung - maxVorsprung) / Time.fixedDeltaTime;

        vel.y = 0f;
        body.linearVelocity = vel;
        Gesetzt = vel;
    }
}
