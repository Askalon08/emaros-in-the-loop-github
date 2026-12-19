using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class Lobby_Controll : MonoBehaviour
{
    private const string TOPIC_PEN = "/main_menu/pen";
    private const string TOPIC_INFO = "/main_menu/info";

    [Header("Lineal")]
    [SerializeField] private Key linealKey = Key.L;
    [SerializeField] private Transform PunktA;
    [SerializeField] private Transform PunktB;
    [SerializeField] private LineRenderer lineal;
    [SerializeField] private TMP_Text linealText;

    [Header("Lineal Messprotokoll (gemessen, in cm)")]
    [SerializeField] private TMP_InputField eingabeProjiziert;
    [SerializeField] private TMP_InputField eingabeTatsächlich;
    [SerializeField] private TMP_InputField eingabeALinks;
    [SerializeField] private TMP_InputField eingabeAOben;
    [SerializeField] private TMP_InputField eingabeBLinks;
    [SerializeField] private TMP_InputField eingabeBOben;

    [Header("Turtlesim")]
    [SerializeField] private Key turtleKey = Key.T;
    [SerializeField] private LineRenderer line;
    [SerializeField] private Toggle lineToggle;
    [SerializeField] private float abstand = 0.005f;

    public bool PenActive { get; private set; }

    private LineRenderer currentLine;
    private readonly List<LineRenderer> lines = new List<LineRenderer>();
    private bool linealFertig;
    private Vector2 linealA;
    private Vector2 linealB;
    private float linealCm;

    private void Start()
    {
        Texture2D skala = new Texture2D(10, 1);
        skala.filterMode = FilterMode.Point;
        skala.wrapMode = TextureWrapMode.Repeat;
        for (int x = 0; x < 10; x++)
        {
            Color farbe = Color.white;
            if (x == 0) farbe = Color.black;
            skala.SetPixel(x, 0, farbe);
        }
        skala.Apply();
        lineal.material.mainTexture = skala;
        lineal.numCapVertices = 0;
        line.gameObject.SetActive(false);

        if (Emaros_Controll.Instance == null) return;
        RosBridge ros = Emaros_Controll.Instance.Ros;
        ros.Connected += TopicsAnmelden;
        if (ros.IsConnected()) TopicsAnmelden();
    }

    private void OnDestroy()
    {
        if (Emaros_Controll.Instance == null) return;
        RosBridge ros = Emaros_Controll.Instance.Ros;
        ros.Connected -= TopicsAnmelden;
        ros.Unsubscribe(TOPIC_PEN);
    }

    private void TopicsAnmelden()
    {
        RosBridge ros = Emaros_Controll.Instance.Ros;
        ros.Advertise(TOPIC_INFO, "std_msgs/msg/String");
        ros.Subscribe(TOPIC_PEN, "std_msgs/msg/Bool", Topic_Pen);
    }

    private void Topic_Pen(JObject msg)
    {
        SetStift(msg["data"].ToObject<bool>());
    }

    ////////////////////// Algorithmus auf dem Roboter (lobby_text) ///////////////////
    public void AlgorithmusStart()
    {
        if (!isActiveAndEnabled || Emaros_Controll.Instance == null) return;
        Clear();
        Emaros_Controll.Instance.Ros.Publish(TOPIC_INFO, new { data = "start" });
    }

    public void AlgorithmusStop()
    {
        if (Emaros_Controll.Instance == null) return;
        Emaros_Controll.Instance.Ros.Publish(TOPIC_INFO, new { data = "stop" });
    }

    private void Update()
    {
        if (lineToggle != null) lineToggle.SetIsOnWithoutNotify(PenActive);

        Twin_Controll twin = Twin_Controll.Instance;
        if (twin == null) return;

        if (Keyboard.current != null)
        {
            if (Keyboard.current[linealKey].wasPressedThisFrame) Lineal();
            if (Keyboard.current[turtleKey].wasPressedThisFrame) SetStift(!PenActive);
        }

        if (PunktA.gameObject.activeSelf && !PunktB.gameObject.activeSelf) LinealZeichnen(RohPosition(twin));
        if (PenActive) DrawLine(RohPosition(twin));
    }

    private Vector3 RohPosition(Twin_Controll twin)
    {
        Vera_Controll vera = Vera_Controll.Instance;
        if (!twin.Tracking || vera == null || !vera.SetupFertig) return twin.transform.position;
        return twin.Ursprung() + vera.RobotPositionRoh;
    }

    ////////////////////// Lineal ///////////////////
    public void Lineal()
    {
        Twin_Controll twin = Twin_Controll.Instance;
        if (!isActiveAndEnabled || twin == null) return;
        Vector3 pos = RohPosition(twin);
        pos.y = PunktA.position.y;

        if (!PunktA.gameObject.activeSelf || PunktB.gameObject.activeSelf)
        {
            PunktA.position = pos;
            PunktA.gameObject.SetActive(true);
            PunktB.gameObject.SetActive(false);
        }
        else
        {
            PunktB.position = pos;
            PunktB.gameObject.SetActive(true);
        }
        lineal.gameObject.SetActive(true);
        linealText.gameObject.SetActive(true);
        LinealZeichnen(pos);

        linealFertig = PunktB.gameObject.activeSelf;
        if (linealFertig)
        {
            linealA = Vera_Controll.UnityZuPixel(PunktA.position - twin.Ursprung());
            linealB = Vera_Controll.UnityZuPixel(PunktB.position - twin.Ursprung());
            linealCm = Vector3.Distance(PunktA.position, PunktB.position) * Vera_Controll.PIXEL_PRO_EINHEIT * Vera_Controll.Instance.MmProPixel / 10f;
        }
    }

    public void LinealSpeichern()
    {
        Vera_Controll vera = Vera_Controll.Instance;
        if (vera == null) return;
        if (!linealFertig)
        {
            vera.Log("Lineal: erst beide Punkte setzen");
            return;
        }

        TMP_InputField[] felder = { eingabeProjiziert, eingabeTatsächlich, eingabeALinks, eingabeAOben, eingabeBLinks, eingabeBOben };
        List<string> gemessen = new List<string>();
        foreach (TMP_InputField feld in felder)
        {
            string text = "";
            if (feld != null) text = feld.text.Trim().Replace(',', '.');
            if (text != "" && !float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            {
                vera.Log("Lineal: ungültiger Wert '" + text + "'");
                return;
            }
            gemessen.Add(text);
        }

        float cmProPixel = vera.MmProPixel / 10f;
        List<string> werte = new List<string>
        {
            DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Zahl(linealA.x), Zahl(linealA.y), Zahl(linealB.x), Zahl(linealB.y),
            Zahl(linealA.x * cmProPixel), Zahl(linealA.y * cmProPixel), Zahl(linealB.x * cmProPixel), Zahl(linealB.y * cmProPixel),
            Zahl(linealCm)
        };
        werte.AddRange(gemessen);

        string pfad = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "lineal_messungen.csv");
        if (!File.Exists(pfad))
            File.WriteAllText(pfad, "zeit,a_x_px,a_y_px,b_x_px,b_y_px,a_links_cm,a_oben_cm,b_links_cm,b_oben_cm,lineal_cm,"
                + "gemessen_projiziert_cm,gemessen_tatsaechlich_cm,gemessen_a_links_cm,gemessen_a_oben_cm,gemessen_b_links_cm,gemessen_b_oben_cm\n");
        File.AppendAllText(pfad, string.Join(",", werte) + "\n");
        vera.Log("Lineal gespeichert: " + Zahl(linealCm) + " cm -> " + pfad);
        foreach (TMP_InputField feld in felder)
            if (feld != null) feld.SetTextWithoutNotify("");
    }

    private string Zahl(float wert)
    {
        return wert.ToString("0.###", CultureInfo.InvariantCulture);
    }

    public void ClearLineal()
    {
        linealFertig = false;
        PunktA.gameObject.SetActive(false);
        PunktB.gameObject.SetActive(false);
        lineal.gameObject.SetActive(false);
        linealText.gameObject.SetActive(false);
    }

    private void LinealZeichnen(Vector3 ende)
    {
        Vector3 start = PunktA.position;
        ende.y = start.y;
        lineal.positionCount = 2;
        lineal.SetPosition(0, start);
        lineal.SetPosition(1, ende);

        Vector3 richtung = ende - start;
        if (richtung.sqrMagnitude > 0.000001f)
        {
            Quaternion drehung = Quaternion.LookRotation(richtung);
            PunktA.rotation = drehung;
            PunktB.rotation = drehung;
        }

        float mm = richtung.magnitude * Vera_Controll.PIXEL_PRO_EINHEIT * Vera_Controll.Instance.MmProPixel;
        lineal.material.mainTextureScale = new Vector2(mm / 10f, 1f);

        Vector3 mitte = (start + ende) / 2f;
        mitte.y = linealText.transform.position.y;
        linealText.transform.position = mitte;
        linealText.text = (mm / 10f).ToString("0.0") + " cm";
    }

    ////////////////////// Spur ///////////////////
    public void SetPen()
    {
        if (!isActiveAndEnabled || PenActive) return;
        currentLine = Instantiate(line, line.transform.parent);
        currentLine.positionCount = 0;
        currentLine.gameObject.SetActive(true);
        lines.Add(currentLine);
        PenActive = true;
    }

    public void LiftPen()
    {
        PenActive = false;
    }

    public void TogglePen()
    {
        PenActive = !PenActive;
    }

    public void Clear()
    {
        foreach (LineRenderer line in lines) Destroy(line.gameObject);
        lines.Clear();
        if (PenActive)
        {
            PenActive = false;
            SetPen();
        }
    }

    public void SetStift(bool unten)
    {
        if (unten) SetPen();
        else LiftPen();
    }

    private void DrawLine(Vector3 pos)
    {
        pos.y = line.transform.position.y;
        int anzahl = currentLine.positionCount;
        if (anzahl > 0 && Vector3.Distance(currentLine.GetPosition(anzahl - 1), pos) < abstand) return;
        currentLine.positionCount = anzahl + 1;
        currentLine.SetPosition(anzahl, pos);
    }
}
