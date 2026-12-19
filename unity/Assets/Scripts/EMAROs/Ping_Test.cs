using System.Globalization;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(Emaros_Controll))]
public class Ping_Test : MonoBehaviour
{
    private const string TOPIC_ECHO_SENDEN = "/from_unity/echo";
    private const string TOPIC_ECHO_EMPFANGEN = "/to_unity/echo";
    private const string TYPE_STRING = "std_msgs/msg/String";

    [SerializeField] private float echoIntervall = 0.5f;
    [SerializeField] private int logSchritt = 100;
    [SerializeField] private TMPro.TMP_Text fortschrittText;

    private Emaros_Controll emaros;
    private float echoTimer;
    private string pfad;
    private int anzahlPing;
    private int anzahlEcho;

    private void Start()
    {
        if (Emaros_Controll.Instance == null || Emaros_Controll.Instance.gameObject != gameObject) return;
        emaros = Emaros_Controll.Instance;
        emaros.PingGemessen += OnPing;
        emaros.Ros.Connected += Anmelden;
        if (emaros.Ros.IsConnected()) Anmelden();
    }

    private void OnDestroy()
    {
        if (emaros == null) return;
        emaros.PingGemessen -= OnPing;
        emaros.Ros.Connected -= Anmelden;
    }

    private void Anmelden()
    {
        anzahlPing = 0;
        anzahlEcho = 0;
        echoTimer = 0f;
        string home = System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);
        pfad = Path.Combine(home, "ping_" + System.DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".csv");
        File.WriteAllText(pfad, "art,nr,szene,empfangen_ms,ping_ms\n");
        Anzeigen();
        emaros.Log("Ping-Test: " + pfad);
        emaros.Ros.Advertise(TOPIC_ECHO_SENDEN, TYPE_STRING);
        emaros.Ros.Subscribe(TOPIC_ECHO_EMPFANGEN, TYPE_STRING, OnEcho);
    }

    private void Update()
    {
        if (emaros == null || pfad == null || !emaros.Ros.IsConnected()) return;
        echoTimer += Time.unscaledDeltaTime;
        if (echoTimer < echoIntervall) return;
        echoTimer = 0f;
        string zeit = RosBridge.Zeit().ToString("0.000", CultureInfo.InvariantCulture);
        emaros.Ros.Publish(TOPIC_ECHO_SENDEN, new { data = zeit });
    }

    private void OnPing(float delay)
    {
        anzahlPing++;
        Schreiben("launch_manager", anzahlPing, delay);
    }

    private void OnEcho(JObject msg)
    {
        double gesendet = double.Parse(msg["data"].ToString(), CultureInfo.InvariantCulture);
        anzahlEcho++;
        Schreiben("echo", anzahlEcho, emaros.Ros.Empfangszeit - gesendet);
    }

    private void Schreiben(string art, int nr, double delay)
    {
        if (pfad == null) return;
        string zeile = art + "," + nr + "," + SceneManager.GetActiveScene().name + ","
            + emaros.Ros.Empfangszeit.ToString("0.000", CultureInfo.InvariantCulture) + ","
            + delay.ToString("0.000", CultureInfo.InvariantCulture);
        File.AppendAllText(pfad, zeile + "\n");
        Anzeigen();
        if (logSchritt > 0 && nr % logSchritt == 0) emaros.Log("Ping-Test " + art + ": " + nr);
    }

    private void Anzeigen()
    {
        if (fortschrittText == null) return;
        fortschrittText.text = "launch_manager: " + anzahlPing + "\necho: " + anzahlEcho;
    }
}
