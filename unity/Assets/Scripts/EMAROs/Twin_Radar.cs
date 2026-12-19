using UnityEngine;

[RequireComponent(typeof(Twin_Controll))]
public class Twin_Radar : MonoBehaviour
{
    [SerializeField] private int strahlen = 16;
    [SerializeField] private float reichweite = 10f;
    [SerializeField] private LayerMask hindernisse = ~0;

    public float[] Abstände { get; private set; } = new float[0];
    public float Reichweite { get { return reichweite; } }

    private Twin_Controll twin;

    private void Awake()
    {
        twin = GetComponent<Twin_Controll>();
    }

    private void FixedUpdate()
    {
        if (Abstände.Length != strahlen) Abstände = new float[strahlen];
        Vector3 start = twin.TwinPosition;
        for (int i = 0; i < strahlen; i++)
        {
            Vector3 richtung = Quaternion.Euler(0f, twin.Yaw + i * 360f / strahlen, 0f) * Vector3.forward;
            RaycastHit hit;
            if (Physics.Raycast(start, richtung, out hit, reichweite, hindernisse, QueryTriggerInteraction.Ignore))
                Abstände[i] = hit.distance;
            else
                Abstände[i] = reichweite;
        }
    }
}
