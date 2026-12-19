using UnityEngine;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using UnityEngine.InputSystem;
using Unity.Mathematics;

// Position des Roboters, kommt von aruco_unity als JSON-Zeile
[System.Serializable]
public class VeraPosition
{
    // Koordinatensystem 1920x1080, (0,0) oben links
    public float[] boden;           // Bodenposition Weltebene, ohne Beamer-Verzerrung
    public float[] boden_roh;
    public float[] beamer;          // Beamerpixel oben auf dem Marker
    public float[] beamer_roh;      // Beamerpixel oben auf dem Marker, aber ohne Prediction
    public float yaw;               // Oberseite des Markers, soll die vorderseite sein: 0 = oben, 90 = rechts, 180 = unten, 270 = links
}

// Startet und steuert das VERA-Tracking (aruco_unity.py). Andere Skripte greifen über Vera_Controll.Instance darauf zu
// Protokoll über stdin/stdout, eine Zeile pro Nachricht:
//   Python -> Unity: "init" (Kamera bereit), "roboter" (Board vermessen), "setup" (Setup fertig), danach JSON-Zeilen mit der Position.
//                    Alle anderen Zeilen (und stderr) sind Logs, einmalige Werte wie die aruco_id stehen dort mit drin.
//   Unity -> Python: "ready" 1. nach "init": Board wird gezeigt und die Fläche ist frei, 2. nach "roboter": weißes Bild, Roboter steht im Feld
// Aufteilung: BootCamera() führt nur das Setup über die Signale durch und endet danach.
//             Update() verteilt alle empfangenen Zeilen: JSON -> Position, Signal -> BootCamera, Rest -> Log.
[DefaultExecutionOrder(-10)]
public class Vera_Controll : MonoBehaviour
{
    public static Vera_Controll Instance { get; private set; }

    private const string SIGNAL_INIT  = "init";
    private const string SIGNAL_ROBOTER = "roboter";
    private const string SIGNAL_SETUP = "setup";
    private const string SIGNAL_READY = "ready";

    [SerializeField] private GameObject twin;
    [SerializeField] private GameObject SetupCamera;
    [SerializeField] private GameObject whitePlane;     // weißes Bild, solange die Kamera initialisiert
    [SerializeField] private GameObject setupPlane;     // Kalibriermuster für das Setup

    // Header: Überschrift im Inspector; SerializeField: private Felder sind im Inspector zuweisbar
    [Header("UI")]
    [SerializeField] private Boot_Behavior statusLabel;   // Label des "boot"-Buttons
    [SerializeField] private Log_Console logText;         // Konsole (Textfeld) für Meldungen
    [SerializeField] private TMPro.TMP_Text datenText;

    public Key setupTaste = Key.Space;

    /////////////////// Umrechnung Pixel (1920x1080) in Unity ////////////////////
    // Auslegung in jeder Level-Szene:
    //   - Ursprung (0,n,0) = Mitte der Projektion, ist kann um ein Offset verschoben sein
    //   - Kamera: Orthographic, Position (0, 5, 0), Rotation (90, 0, 0), Size 0.54
    //     -> zeigt auf genau 1.92 x 1.08 Einheiten, Bildschirm-rechts = +x, Bildschirm-oben = +z
    //      -> so sind 1000 Pixel = 1 Einheit = 1 Meter (da ein Beamerpixel ca. 1,03 mm)
    // Pixel (0,0) oben links -> (-0.96, 0, 0.54), Pixel (1920,1080) unten rechts -> (0.96, 0, -0.54)
    public const float PIXEL_PRO_EINHEIT = 1000f;
    private const float DEMO_FPS = 78f;

    public static Vector3 PixelZuUnity(float[] pixel)
    {
        // Pixel-x nach rechts = +x, Pixel-y nach unten = -z
        return new Vector3((pixel[0] - 960f) / PIXEL_PRO_EINHEIT, 0f, (540f - pixel[1]) / PIXEL_PRO_EINHEIT);
    }

    public static Vector2 UnityZuPixel(Vector3 position)
    {
        return new Vector2(position.x * PIXEL_PRO_EINHEIT + 960f, 540f - position.z * PIXEL_PRO_EINHEIT);
    }

    // Roboter in Unity-Koordinaten (alle auf y = 0), gültig sobald SetupFertig true ist
    public Vector3 RobotPosition { get; private set; }  // echte Bodenposition ("boden") -> Twin, Physik, Abstände
    public Vector3 MarkerPosition { get; private set; }  // Beamerpixel oben auf dem Marker ("beamer") -> den Roboter mit dem Beamer treffen
    public Vector3 MarkerPositionRoh { get; private set; }
    public Vector3 RobotPositionRoh { get; private set; }
    public Vector2 RobotPositionAbsolut { get; private set; }
    public float RobotYaw { get; private set; }
    public float MmProPixel { get; private set; } = 1f;
    public float Fps { get; private set; }
    public float Vorlaufzeit { get; private set; }
    public Quaternion RobotRotation { get; private set; }
    public bool SetupFertig { get; private set; }
    public bool SetupLäuft
    {
        get 
        { 
            return aruco_unity != null && !SetupFertig; 
        }
    }

    private static Process aruco_unity;
    private string signal = "";   // zuletzt empfangenes Signal, auf das BootCamera wartet

    // Die Zeilen kommen auf einem Nebenthread an, Unity-Objekte dürfen nur im Main-Thread verändert werden
    // erst in die Warteschlange, ausgewertet wird in Update()
    private readonly ConcurrentQueue<string> nachrichten = new ConcurrentQueue<string>();
    private readonly ConcurrentQueue<string> positionen = new ConcurrentQueue<string>();

    // Awake wird von Unity als erstes aufgerufen, noch vor OnEnable und Start
    private void Awake()
    {
        // sollte das Main_Menu erneut geladen werden, gibt es 2 Instanzen, daher werden stattdessen die Referenzen übergeben und die Duplikate entfernt
        if (Instance != null)
        {
            Instance.twin = twin;
            Instance.SetupCamera = SetupCamera;
            Instance.statusLabel = statusLabel;
            Instance.logText = logText;
            Instance.datenText = datenText;
            if (aruco_unity != null)
            {
                if (Instance.SetupFertig)
                    statusLabel.SetActive();
                else
                    statusLabel.SetBooting();
            }
            Destroy(gameObject); // nach dem kopieren kann das alte Objekt zerstört werden
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject); // DontDestroyOnLoad: Gameobject welches dieses Skript trägt wird beim Laden einer neuen Szene nicht zerstört
    }

    // OnDestroy wird von Unity aufgerufen, wenn das Gameobject zerstört wird
    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    // Wird vom "boot Vera" Button gestartet (über Main_Menu.BootVera). Nach fertigem Setup wird daraus ein Reboot
    // async void: läuft wie RosBridge.Connect "nebenher" im Main-Thread, bei jedem await geht Unity normal weiter
    // Die Methode läuft bis zum Ende des Setups
    public async void BootCamera()
    {
        if (aruco_unity != null)
        {
            bool abbrechen = !SetupFertig;
            aruco_unity.Kill();
            ProzessBeendet();
            if (abbrechen) // ToDo Reboot funktioniert nicht richtig
            {
                Log("Boot abgebrochen");
                return;
            }
            Log("Reboot ...");
        }

        if (statusLabel != null) statusLabel.SetBooting();
        SetupCamera.SetActive(true);
        SetupCamera.GetComponent<Camera>().targetDisplay = GameSettings.DisplayIndex;
        GameSettings.ActivateDisplays();
        whitePlane.SetActive(true); //TODO richtige Referenzen
        setupPlane.SetActive(false);

        /////////////// 1) Python-Skript starten /////////////////////////////
        string skript = GameSettings.PythonScriptPath;

        // Startparameter für aruco_unity, nur gesetzte Werte überschreiben die Standardwerte im Skript
        string parameter = "";
        foreach (string name in GameSettings.VeraParameter)
        {
            string wert = GameSettings.GetVeraParameter(name);
            if (wert != "") parameter += " " + name + "=" + wert;
        }

        try
        {
            ProcessStartInfo psi = new()
            {
                FileName = GameSettings.PythonPath,
                Arguments = $"-u \"{skript}\"{parameter}",         // -u: jede Ausgabe wird sofort gesendet
                WorkingDirectory = Path.GetDirectoryName(skript),
                UseShellExecute = false,
                RedirectStandardOutput = true, // Python -> Unity
                RedirectStandardError = true, // Python -> Unity
                RedirectStandardInput = true, // Unity -> Python
                CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8,
            };
            aruco_unity = Process.Start(psi);
        }
        catch (System.Exception ex)
        {
            Log($"Start fehlgeschlagen: {ex.Message}");
            if (statusLabel != null) statusLabel.Setdefault();
            return;
        }
        // stdout und stderr landen beide in der Warteschlange (OnOutput), Update() wertet sie aus
        signal = "";
        aruco_unity.OutputDataReceived += OnOutput;
        aruco_unity.ErrorDataReceived += OnOutput;
        aruco_unity.BeginOutputReadLine(); //Begins asynchronous read operations on the redirected Process.StandardOutput stream of the application.
        aruco_unity.BeginErrorReadLine(); //Begins asynchronous read operations on the redirected Process.StandardError stream of the application.


        ////////////////////// 2) warten, bis aruco_unity mit _init_ fertig ist /////////////////////////
        while (signal != SIGNAL_INIT)
        {
            // Awaitable.NextFrameAsync(): wartet einen Frame in Unity
            await Awaitable.NextFrameAsync();
            if (aruco_unity == null)
            {
                Log("[Error] aruco_unity wurde während der Initialisierung beendet");
                return;
            } 
        }

        ////////////// 3) warten, bis die Fläche frei ist, dann Board vermessen //////////////////////////////////////
        whitePlane.SetActive(false);
        setupPlane.SetActive(true);
        Log($"Fläche freiräumen (kein Roboter im Bild), dann '{setupTaste}' drücken");

        while (Keyboard.current == null || !Keyboard.current[setupTaste].wasPressedThisFrame)
        {
            await Awaitable.NextFrameAsync();
            if (aruco_unity == null)
            {
                Log("[Error] aruco_unity wurde vor dem Setup beendet");
                return;
            }
        }
        aruco_unity.StandardInput.WriteLine(SIGNAL_READY);
        aruco_unity.StandardInput.Flush();

        while (signal != SIGNAL_ROBOTER)
        {
            await Awaitable.NextFrameAsync();
            if (aruco_unity == null)
            {
                Log("[Error] aruco_unity wurde während der Board-Messung beendet");
                return;
            }
        }

        ////////////// 4) warten, bis der Roboter im Feld steht //////////////////////////////////////
        setupPlane.SetActive(false);
        whitePlane.SetActive(true);
        Log($"Roboter ins Feld stellen, dann '{setupTaste}' drücken");

        while (Keyboard.current == null || !Keyboard.current[setupTaste].wasPressedThisFrame)
        {
            await Awaitable.NextFrameAsync();
            if (aruco_unity == null)
            {
                Log("[Error] aruco_unity wurde vor der Roboter-Erkennung beendet");
                return;
            }
        }
        aruco_unity.StandardInput.WriteLine(SIGNAL_READY);
        aruco_unity.StandardInput.Flush();

        ////////////////////////////////// 5) warten, bis das Setup fertig ist /////////////////////////
        while (signal != SIGNAL_SETUP)
        {
            await Awaitable.NextFrameAsync();
            if (aruco_unity == null)     
            {
                Log("[Error] aruco_unity wurde während des Setups beendet");
                return;
            } 
        }
        setupPlane.SetActive(false);
        whitePlane.SetActive(true);
        SetupFertig = true;
        twin.SetActive(true);
        Log("Setup fertig");
        if (statusLabel != null) statusLabel.SetActive();
    }

    // Läuft wie der Prozess asynchron zu Unity, daher werden Zeilen in die Warteschlange gelegt und in Update behandelt
    private void OnOutput(object sender, DataReceivedEventArgs args)
    {
        if (args.Data == null) return;
        if (args.Data.StartsWith('{'))
            positionen.Enqueue(args.Data);
        else
            nachrichten.Enqueue(args.Data);
    }

    private void FixedUpdate()  // aruco_unity schickt ca alle 16 ms. eine Position, wenn FixedUpdate zu langsam ist, kann es zum Stottern kommen
    {
        while (positionen.Count > 2) positionen.TryDequeue(out _);
        if (positionen.TryDequeue(out string line))
        {
            VeraPosition p = JsonUtility.FromJson<VeraPosition>(line);
            RobotPosition = PixelZuUnity(p.boden);
            MarkerPosition = PixelZuUnity(p.beamer);
            MarkerPositionRoh = PixelZuUnity(p.beamer_roh);
            RobotRotation = Quaternion.Euler(0f, p.yaw, 0f);
            if (p.boden_roh != null && p.boden_roh.Length == 2)
            {
                RobotPositionRoh = PixelZuUnity(p.boden_roh);
                RobotPositionAbsolut = new Vector2(p.boden_roh[0], p.boden_roh[1]) * MmProPixel;
                RobotYaw = p.yaw;
                if (Emaros_Controll.Instance != null)
                    Emaros_Controll.Instance.SendPose(RobotPositionAbsolut.x / 1000f, RobotPositionAbsolut.y / 1000f, RobotYaw * Mathf.Deg2Rad);
            }
        }
    }

    private void Update() 
    {
        for(int i=0; i<=10; i++)
        {
            if(nachrichten.TryDequeue(out string line))
            {
                if (line.StartsWith("fps "))
                {
                    Fps = float.Parse(line.Substring(4), System.Globalization.CultureInfo.InvariantCulture);
                    Time.fixedDeltaTime = 1f / math.clamp(Fps, 60, 120); // Passt Unity FixedUpdate Geschwindigkeit an die FPS der Kamera an
                    float frames = 8f;
                    string wert = GameSettings.GetVeraParameter("frames");
                    if (wert != "") frames = float.Parse(wert, System.Globalization.CultureInfo.InvariantCulture);
                    Vorlaufzeit = frames / Fps;
                    Log(line);
                }
                else if (line.StartsWith("mm_per_px "))
                {
                    MmProPixel = float.Parse(line.Substring(10), System.Globalization.CultureInfo.InvariantCulture);
                    Log(line);
                }
                else if (line == SIGNAL_INIT || line == SIGNAL_ROBOTER || line == SIGNAL_SETUP)
                    signal = line;
                else
                    Log(line);
            }
            else
            {
                break;
            }
        }

        if (aruco_unity != null && aruco_unity.HasExited)
            ProzessBeendet();

        if (datenText != null && SetupFertig)
        {
            //float mm = PIXEL_PRO_EINHEIT * MmProPixel;
            datenText.text = "Kamera: "+Fps.ToString("0.0")+" FPS" + MmProPixel.ToString("0.000")+" mm/px\n"
                + "x: " + RobotPositionAbsolut.x.ToString("0") + " mm   y: " + RobotPositionAbsolut.y.ToString("0") + " mm\n"
                + "yaw: " + RobotYaw.ToString("0") + "°";
        }
    }

    public bool DemoStarten()
    {
        if (aruco_unity != null) return false;
        Fps = DEMO_FPS;
        Time.fixedDeltaTime = 1f / DEMO_FPS;
        MmProPixel = 1f;
        Vorlaufzeit = 0f;
        SetupFertig = true;
        return true;
    }

    public void DemoBeenden()
    {
        if (aruco_unity != null) return;
        SetupFertig = false;
        if (datenText != null) datenText.text = "";
    }

    public void SetDemoPosition(Vector3 position, float yaw)
    {
        RobotPosition = position;
        RobotPositionRoh = position;
        MarkerPosition = position;
        MarkerPositionRoh = position;
        RobotRotation = Quaternion.Euler(0f, yaw, 0f);
        RobotPositionAbsolut = UnityZuPixel(position) * MmProPixel;
        RobotYaw = Mathf.Repeat(yaw, 360f);
    }

    // Aufräumen, wenn aruco_unity beendet ist (von selbst oder per Reboot)
    private void ProzessBeendet()
    {
        aruco_unity.WaitForExit();   // wartet, bis auch die letzten Ausgaben gelesen sind
        Log($"Python-Skript beendet (Code {aruco_unity.ExitCode})");
        aruco_unity.Dispose();
        aruco_unity = null;
        SetupFertig = false;
        if (statusLabel != null) statusLabel.Setdefault();
    }

    void OnApplicationQuit() // wird von Unity aufgerufen bevor beendet wird
    {
        if (aruco_unity != null && !aruco_unity.HasExited)
            aruco_unity.Kill(); // beendet python Skript TODO testen
    }

    // Loggt meldungen in die Unity-Konsole und in das Textfeld der UI
    public void Log(string text)
    {
        UnityEngine.Debug.Log("[Vera] " + text);
        if (logText != null) logText.Add(text); //TODO formatierung für die Logs erstellen
    }
}
