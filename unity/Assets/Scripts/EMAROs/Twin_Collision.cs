using UnityEngine;

[RequireComponent(typeof(Twin_Controll))]
public class Twin_Collision : MonoBehaviour
{
    [SerializeField] private float sperrWinkel = 45f;
    [SerializeField] private float minFaktor = 0.01f;
    [SerializeField] private float drehFaktor = 0.3f;
    [SerializeField] private float toleranz = 0.01f;

    [Header("SphereCast")]
    [SerializeField] private float reichweite = 0.3f;
    [SerializeField] private float kugelRadius = 0f;
    [SerializeField] private LayerMask hindernisse = ~0;

    public float AbstandVorne { get; private set; }
    public float AbstandHinten { get; private set; }

    private Twin_Controll twin;
    private Twin_Motion motion;
    private Rigidbody body;

    private void Awake()
    {
        twin = GetComponent<Twin_Controll>();
        motion = GetComponent<Twin_Motion>();
        body = GetComponent<Rigidbody>();
        if (kugelRadius <= 0f) kugelRadius = GetComponent<CapsuleCollider>().radius * transform.lossyScale.x;
    }

    private void FixedUpdate()
    {
        Vector3 vorne = Quaternion.Euler(0f, twin.Yaw, 0f) * Vector3.forward;
        AbstandVorne = Abtasten(vorne);
        AbstandHinten = Abtasten(-vorne);
    }

    private float Abtasten(Vector3 richtung)
    {
        RaycastHit hit;
        if (Physics.SphereCast(twin.TwinPosition, kugelRadius, richtung, out hit, reichweite, hindernisse, QueryTriggerInteraction.Ignore))
            return hit.distance;
        return reichweite;
    }

    private void OnCollisionStay(Collision collision)
    {
        if (!enabled || twin.Kinematisch) return;

        Vector3 vorne = Quaternion.Euler(0f, twin.Yaw, 0f) * Vector3.forward;
        bool fest = collision.rigidbody == null || collision.rigidbody.isKinematic;
        bool seitlich = false;
        float vorwärts = float.MaxValue;
        float rückwärts = float.MaxValue;
        float drehen = float.MaxValue;
        float bezugLinear = float.MaxValue;

        Emaros_Controll emaros = Emaros_Controll.Instance;
        if (emaros != null && emaros.GewolltVorhanden)
        {
            bezugLinear = Mathf.Abs(emaros.GewolltLinear);
            drehen = drehFaktor * Mathf.Abs(emaros.GewolltAngular);
        }

        for (int i = 0; i < collision.contactCount; i++)
        {
            Vector3 n = collision.GetContact(i).normal;
            n.y = 0f;
            if (n.sqrMagnitude < 0.5f) continue;
            seitlich = true;
            if (!fest) continue;
            n.Normalize();
            float faktorVorne = Faktor(vorne, n);
            float faktorHinten = Faktor(-vorne, n);
            if (faktorVorne < 1f) vorwärts = Mathf.Min(vorwärts, faktorVorne * bezugLinear);
            if (faktorHinten < 1f) rückwärts = Mathf.Min(rückwärts, faktorHinten * bezugLinear);
        }
        if (!seitlich) return;

        if (motion != null)
        {
            float mProEinheit = 1f;
            if (Vera_Controll.Instance != null) mProEinheit = Vera_Controll.Instance.MmProPixel;
            float gesetzt = Vector3.Dot(motion.Gesetzt, vorne);
            float ergebnis = Vector3.Dot(body.linearVelocity, vorne);
            if (gesetzt > 0f && ergebnis < gesetzt - toleranz) vorwärts = Mathf.Min(vorwärts, Mathf.Max(0f, ergebnis) * mProEinheit);
            if (gesetzt < 0f && ergebnis > gesetzt + toleranz) rückwärts = Mathf.Min(rückwärts, Mathf.Max(0f, -ergebnis) * mProEinheit);
        }

        twin.Begrenzen(vorwärts, rückwärts, drehen);
    }

    private float Faktor(Vector3 richtung, Vector3 n)
    {
        float winkel = Vector3.Angle(richtung, -n);
        if (winkel >= 90f) return 1f;
        if (winkel < sperrWinkel) return 0f;
        return Mathf.Lerp(minFaktor, 1f, Mathf.InverseLerp(sperrWinkel, 90f, winkel));
    }
}
