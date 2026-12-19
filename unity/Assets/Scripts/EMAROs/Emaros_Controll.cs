using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

// Steuerskript für den EMAROs-Roboter über die RosBridge Schnittstelle
//   - Ping: der Roboter sendet "ready" auf /to_unity/ping_unity, bis Unity sich meldet, danach seinen Status ("city: active")
//     Unity sendet alle 500 ms die aktive Szene ("city") auf /from_unity/ping_emaros: Lebenszeichen und Szenenwahl in einem
//   - verschiede "Daten"-Nachrichten in beide Richtungen (muss auf beiden Seiten definiert/verstanden werden)
//
// Setup: NUR in der Startszene (Main_Menu) auf ein Root-GameObject legen
// Roboter-IP/Port kommen aus dem Einstellungsmenü. Verbindung startet über Connect() (Unity: bei einem Button als Event wenn gedrückt: Main_Menu.ConnectEmaros).
// Das GameObject bleibt über Szenenwechsel erhalten, damit die Verbindung bestehen bleibt
// Andere Skripte greifen über Emaros_Controll.Instance darauf zu

// RequireComponent: Unity fügt die RosBridge Klasse automatisch mit hinzu, wenn dieses Skript auf ein GameObject gelegt wird.
[RequireComponent(typeof(RosBridge))]
public class Emaros_Controll : MonoBehaviour
{
    public static Emaros_Controll Instance { get; private set; } // damit die Instanz(und Verbindung über mehrere Szenen erhalten bleibt)

    // "Topics", damit die Nachrichten voneinander unterschieden werden können TODO
    private const string TOPIC_PING_UNITY   = "/to_unity/ping_unity";      // Roboter -> Unity: "ready" oder Status
    private const string TOPIC_LOG          = "/to_unity/log";             // Meldungen und Fehler vom Roboter
    private const string TOPIC_PING_EMAROS  = "/from_unity/ping_emaros";   // Unity -> Roboter: aktive Szene
    private const string TOPIC_DRIVE_LIMITS = "/from_unity/drive_limits";
    private const string TOPIC_CMD_VEL      = "/cmd_vel";                  // Unity -> Roboter: Fahrbefehl (ROS-Standard)
    private const string TOPIC_CMD_VEL_UNITY = "/cmd_vel_unity";
    private const string TOPIC_ROBOT_POSE = "/from_unity/robot_pose";
    private const string TOPIC_SYSTEM       = "/system";                   // Roboter -> Unity: RAM/CPU (emaros_status_information)
    private const string TOPIC_BATTERY = "/battery_state";

    // Ros2 Typdefinitionen
    private const string TYPE_STRING = "std_msgs/msg/String";
    private const string TYPE_TWIST  = "geometry_msgs/msg/Twist";
    private const string TYPE_FLOAT_ARRAY = "std_msgs/msg/Float32MultiArray";
    private const string TYPE_POSE_2D = "geometry_msgs/msg/Pose2D";
    private const string TYPE_BATTERY = "sensor_msgs/msg/BatteryState";

    private const string SERVICE_NODES  = "/rosapi/nodes";
    private const string SERVICE_TOPICS = "/rosapi/topics";
    private const string TYPE_NODES     = "rosapi_msgs/srv/Nodes";
    private const string TYPE_TOPICS    = "rosapi_msgs/srv/Topics";
    private const float LISTE_INTERVAL = 2f;
    private const float KEIN_LIMIT = 100f;
    private const float AKKU_WARNUNG = 0.3f;
    private const float AUTO_CONNECT_INTERVAL = 10f;
    private const float ANTWORT_TIMEOUT = 3f;

    // Der Roboter hält an, wenn 3 s kein Ping kommt (PING_TIMEOUT im launch_manager)
    private const float PING_INTERVAL = 0.5f;   // Sekunden

    private const int DISCOVERY_PORT = 42069;

    // [Header]: Überschrift im Inspector; [SerializeField]: macht private Felder im Inspector zuweisbar
    [Header("UI")]
    [SerializeField] private Boot_Behavior statusLabel;   // Referenz auf ein Skript, welches das Design des "Connect to EMAROs"-Buttons verändert
    [SerializeField] private Log_Console logText;         // Konsole (Textfeld), in der die Meldungen angezeigt werden
    [SerializeField] private TMPro.TMP_Text systemText;
    [SerializeField] private TMPro.TMP_Text nodeText;
    [SerializeField] private TMPro.TMP_Text topicText;
    [SerializeField] private TMPro.TMP_Text batteryText;
    [SerializeField] private UnityEngine.UI.Slider batterySlider;
    [SerializeField] private TMPro.TMP_Text delayText;
    [SerializeField] private GameObject[] statusAnzeigen;

    public string SystemInfo { get; private set; } = "";
    public float Delay { get; private set; } = -1f;
    public float Akku { get; private set; } = -1f;
    public string[] Nodes { get; private set; } = new string[0];
    public string[] Topics { get; private set; } = new string[0];
    public RosBridge Ros { get { return ros; } }
    public float BefehlLinear { get; private set; }
    public float BefehlAngular { get; private set; }
    public float GewolltLinear { get; private set; }
    public float GewolltAngular { get; private set; }
    public bool GewolltVorhanden { get; private set; }
    public event System.Action<float> PingGemessen;
    public event System.Action<string> SystemEmpfangen;

    // { get; private set; }: heißt, dass von außen gelesen, aber nur intern verändert werden darf

    // true, sobald der Ready-Handshake abgeschlossen ist. Erst dann gilt der Roboter als verbunden.
    public bool IsReady { get; private set; }

    // Zustand des Roboters zur aktuellen Szene, laut /to_unity/ping_unity, z. B. "city: active"
    public string RobotState { get; private set; } = "unknown";

    private RosBridge ros; // Refenez auf die Rosbrisge Schnittstelle
    private float pingTimer;
    private float listeTimer;
    private float autoConnectTimer = AUTO_CONNECT_INTERVAL;
    private float letzterPing;
    private bool manuellGetrennt;
    private float erlaubtVorwärts = float.MaxValue;
    private float erlaubtRückwärts = float.MaxValue;
    private float erlaubtDrehen = float.MaxValue;

    // Awake: wird von Unity als erstes aufgerufen, noch vor OnEnable/Start.
    private void Awake()
    {
        // Wird die Startszene zum 2 mal geladen, gibt es schon eine Instanz -> Singelton: übergibt der alten Instanz neue Werte und wird deleted 
        if (Instance != null)
        {
            Instance.statusLabel = statusLabel;
            Instance.logText = logText;
            Instance.systemText = systemText;
            Instance.nodeText = nodeText;
            Instance.topicText = topicText;
            Instance.batteryText = batteryText;
            Instance.batterySlider = batterySlider;
            Instance.delayText = delayText;
            Instance.statusAnzeigen = statusAnzeigen;
            Instance.StatusAnzeigen(Instance.IsReady);
            Instance.AkkuAnzeigen();
            if (Instance.IsReady) statusLabel.SetConnected();
            Destroy(gameObject); //  entfernt das doppelte GameObject, das diese Skript hält
            return;
        }
        Instance = this;

        // DontDestroyOnLoad(): GameObject wird beim Laden einer neuen Szene nicht zerstört, führt zu dem dopplungsproblem
        // Ist aber notwendig, um Verbindungen über mehrere Szenen hinweg zu halten
        DontDestroyOnLoad(gameObject);

        // GetComponent<T>(): sucht eine Komponente vom Typ T auf demselben GameObject
        ros = GetComponent<RosBridge>();

        // Unity/RosBridge-Events anmelden
        ros.Connected += OnRosConnected;
        ros.Disconnected += OnRosDisconnected;
        ros.LogMessage += Log;
        SceneManager.activeSceneChanged += OnSceneChanged; // feuert nach jedem Szenenwechsel
    }

    // OnDestroy: wird von Unity aufgerufen, wenn das GameObject zerstört wird
    // activeSceneChanged ist statisch und muss daher abgemeldet werden
    private void OnDestroy()
    {
        if (Instance != this) return;   // das ist das Duplikat und hat sich nie angemeldet
        SceneManager.activeSceneChanged -= OnSceneChanged;
        Instance = null;
    }

    private void Start()
    {
        AkkuAnzeigen();
        StatusAnzeigen(IsReady);
    }

    private void StatusAnzeigen(bool an)
    {
        foreach (GameObject anzeige in statusAnzeigen)
            if (anzeige != null) anzeige.SetActive(an);
    }

    // event activeSceneChanged ruft abbonierte Methode immer mit (Scene alt, Scene neu) auf, daher diese extra Methode 
    private void OnSceneChanged(Scene oldScene, Scene newScene)
    {
        SendPing();
    }


    // Wird vom "Connect to EMAROs"-Button aufgerufen
    public void Connect()
    {
        if (ros.Aktiv())
        {
            Log("Verbindung wird getrennt");
            manuellGetrennt = true;
            ros.Disconnect();
            return;
        }
        manuellGetrennt = false;
        Verbinden();
    }

    private void Verbinden()
    {
        if (statusLabel != null) statusLabel.SetConnecting();
        ros.Connect(GameSettings.RobotIp, GameSettings.RosbridgePort); // IP-Adresse wird aus den Settings entnommen
    }

    // Custom Unity type that can be awaited and used as an async return type in the C# asynchronous programming model.
    public async Awaitable<List<string[]>> Scan(float sekunden)
    {
        List<string[]> gefunden = new();
        List<string> adressen = new();
        UdpClient udp = new(DISCOVERY_PORT);
        {
            float ende = Time.time + sekunden;
            while (Time.time < ende)
            {
                while (udp.Available > 0)
                {
                    IPEndPoint absender = null;
                    byte[] daten = udp.Receive(ref absender);
                    JObject info = JObject.Parse(Encoding.UTF8.GetString(daten));
                    string adresse = absender.Address + ":" + info["port"];
                    if (!adressen.Contains(adresse))
                    {
                        adressen.Add(adresse);
                        gefunden.Add(new string[] { info["name"].ToString(), absender.Address.ToString(), info["port"].ToString() });
                    }
                }
                await Awaitable.NextFrameAsync(); // Unity äquivalent zu sleep()
            }
        }
        udp.Close();
        Log(gefunden.Count + " Roboter gefunden");
        return gefunden;
    }

    private void OnRosConnected()
    {
        letzterPing = Time.time;
        ros.Advertise(TOPIC_PING_EMAROS, TYPE_STRING);
        ros.Advertise(TOPIC_DRIVE_LIMITS, TYPE_FLOAT_ARRAY);
        ros.Advertise(TOPIC_CMD_VEL, TYPE_TWIST);
        ros.Advertise(TOPIC_ROBOT_POSE, TYPE_POSE_2D);
        ros.Subscribe(TOPIC_PING_UNITY, TYPE_STRING, Topic_Ping);
        ros.Subscribe(TOPIC_LOG, TYPE_STRING, Topic_Log);
        ros.Subscribe(TOPIC_SYSTEM, TYPE_STRING, Topic_System);
        ros.Subscribe(TOPIC_CMD_VEL, TYPE_TWIST, Topic_CmdVel);
        ros.Subscribe(TOPIC_CMD_VEL_UNITY, TYPE_TWIST, Topic_CmdVelUnity);
        ros.Subscribe(TOPIC_BATTERY, TYPE_BATTERY, Topic_Battery);
    }
    private void OnRosDisconnected()
    {
        IsReady = false;
        StatusAnzeigen(false);
        GewolltVorhanden = false;
        RobotState = "unknown";
        if (statusLabel != null) statusLabel.Setdefault();
        Nodes = new string[0];
        Topics = new string[0];
        RosTextAnzeigen();
        Akku = -1f;
        AkkuAnzeigen();
        Delay = -1f;
        if (delayText != null) delayText.text = "Ping: -- ms";
    }

    // ######################################### Subscribe Funktionen ###############################
    private void Topic_Ping(JObject msg)
    {
        letzterPing = Time.time;
        string data = msg["data"].ToString();
        int trenner = data.IndexOf('|');
        if (trenner >= 0)
        {
            double gesendet = double.Parse(data.Substring(trenner + 1), System.Globalization.CultureInfo.InvariantCulture);
            Delay = (float)(ros.Empfangszeit - gesendet);
            if (delayText != null) delayText.text = "Ping: " + Delay.ToString("0.0") + " ms";
            if (PingGemessen != null) PingGemessen(Delay);
            data = data.Substring(0, trenner);
        }
        if (data != "ready") RobotState = data;
        if (!IsReady)
        {
            IsReady = true;
            StatusAnzeigen(true);
            Log("Roboter bereit");
            if (statusLabel != null) statusLabel.SetConnected();
        }
        if (data == "ready") SendPing();
    }

    // Meldungen des launch_managers auf dem EMAROs sollten hierher forwardet werden, sofern nicht alles abgestürtzt ist
    private void Topic_Log(JObject msg)
    {
        Log("[EMAROs] " + msg["data"].ToString());
    }

    // Meldungen von /system, die RAM und Cpu auslastung angeben 
    private void Topic_System(JObject msg)
    {
        SystemInfo = msg["data"].ToString();
        if (systemText != null) 
        systemText.text = SystemInfo.Replace("{", "").Replace("}", "").Replace("\"", "").Replace("Usage", "");
        if (SystemEmpfangen != null) SystemEmpfangen(SystemInfo);
    }

    private void Topic_Battery(JObject msg)
    {
        JToken prozent = msg["percentage"];
        if (prozent == null || prozent.Type == JTokenType.Null) return;
        Akku = Mathf.Clamp01(prozent.ToObject<float>());
        AkkuAnzeigen();
    }

    private void AkkuAnzeigen()
    {
        if (batteryText != null)
        {
            if (Akku < 0f) batteryText.text = "-- %";
            else batteryText.text = Mathf.RoundToInt(Akku * 100f) + " %";
        }
        if (batterySlider != null)
        {
            batterySlider.normalizedValue = Mathf.Max(Akku, 0f);
            Color farbe = Color.green;
            if (Akku < AKKU_WARNUNG) farbe = Color.red;
            if (batterySlider.fillRect != null) batterySlider.fillRect.GetComponent<UnityEngine.UI.Image>().color = farbe;
        }
    }

    private void Topic_CmdVel(JObject msg)
    {
        GewolltLinear = msg["linear"]["x"].ToObject<float>();
        GewolltAngular = msg["angular"]["z"].ToObject<float>();
        GewolltVorhanden = true;
    }

    public void SetGewollt(float linear, float angular)
    {
        GewolltLinear = linear;
        GewolltAngular = angular;
        GewolltVorhanden = true;
    }

    public void ClearGewollt()
    {
        GewolltLinear = 0f;
        GewolltAngular = 0f;
        GewolltVorhanden = false;
    }

    private void Topic_CmdVelUnity(JObject msg)
    {
        BefehlLinear = msg["linear"]["x"].ToObject<float>();
        BefehlAngular = msg["angular"]["z"].ToObject<float>();
    }

    private void Service_Nodes(JObject werte)
    {
        Nodes = werte["nodes"].ToObject<string[]>();
        RosTextAnzeigen();
    }

    private void Service_Topics(JObject werte)
    {
        Topics = werte["topics"].ToObject<string[]>();
        RosTextAnzeigen();
    }

    private void RosTextAnzeigen()
    {
        if (nodeText == null || topicText == null) return;
        nodeText.text = "Nodes:\n" + string.Join("\n", Nodes);
        topicText.text = "Topics:\n" + string.Join("\n", Topics);
    }
    // ###############################################################################
    // ############################ Publisher Funktionen #############################
    // Szenenname -> Modusname: "City_Scene" wird zu "city", "Main_Menu" -> "main_menu"
    // SceneManager.GetActiveScene(): die aktuell aktive Szene.
    private void SendPing()
    {
        if (!IsReady) return;
        string mode = SceneManager.GetActiveScene().name.Replace("_Scene", "").ToLower();
        string zeit = RosBridge.Zeit().ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
        ros.Publish(TOPIC_PING_EMAROS, new { data = mode + " " + zeit });
        SendDriveLimits();
    }

    public void Drive(float linearMproS, float angularRadproS)
    {
        ros.Publish(TOPIC_CMD_VEL, new
        {
            linear  = new { x = linearMproS, y = 0f, z = 0f },
            angular = new { x = 0f, y = 0f, z = angularRadproS }
        });
    }

    // motor_control soll die aktuellen Fahrwerte damit multiplizieren: 1 = frei, 0 = blockiert
    public void SendDriveSpeeds(float vorwärts, float rückwärts, float drehen) // todo
    {
        erlaubtVorwärts = vorwärts;
        erlaubtRückwärts = rückwärts;
        erlaubtDrehen = drehen;
        SendDriveLimits();
    }

    public void SendPose(float x, float y, float theta)
    {
        if (!IsReady) return;
        ros.Publish(TOPIC_ROBOT_POSE, new { x = x, y = y, theta = theta });
    }

    private void SendDriveLimits()
    {
        ros.Publish(TOPIC_DRIVE_LIMITS, new
        {
            layout = new
            {
                dim = new[] { new { label = "max_forward,max_backward,max_angular", size = 3, stride = 3 } },
                data_offset = 0
            },
            data = new[]
            {
                Mathf.Clamp(erlaubtVorwärts, 0f, KEIN_LIMIT),
                Mathf.Clamp(erlaubtRückwärts, 0f, KEIN_LIMIT),
                Mathf.Clamp(erlaubtDrehen, 0f, KEIN_LIMIT)
            }
        });
    }
    // ########################################################################################################

    // Update: wird von Unity jeden Frame aufgerufen. Sendet nach dem Verbindungsaufbau alle PING_INTERVAL Sekunden die Szene
    private void Update()
    {
        if (ros.IsConnected() && Time.time - letzterPing > ANTWORT_TIMEOUT)
        {
            Log("Keine Antwort vom Roboter, Verbindung wird getrennt");
            ros.Disconnect();
        }

        if (!ros.Aktiv() && GameSettings.AutoConnectEmaros && !manuellGetrennt)
        {
            autoConnectTimer += Time.deltaTime;
            if (autoConnectTimer >= AUTO_CONNECT_INTERVAL)
            {
                autoConnectTimer = 0f;
                Verbinden();
            }
        }

        if (!IsReady) return;

        // Time.deltaTime: Sekunden seit dem letzten Frame
        pingTimer += Time.deltaTime;
        if (pingTimer >= PING_INTERVAL)
        {
            pingTimer = 0f;
            SendPing();
        }

        listeTimer += Time.deltaTime;
        if (listeTimer >= LISTE_INTERVAL)
        {
            listeTimer = 0f;
            ros.CallService(SERVICE_NODES, TYPE_NODES, Service_Nodes);
            ros.CallService(SERVICE_TOPICS, TYPE_TOPICS, Service_Topics);
        }
    }

    public void Log(string text)
    {
        Debug.Log("[EMAROs] " + text);
        if (logText != null) logText.Add(text);
    }
}
