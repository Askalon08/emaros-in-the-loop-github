using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

// Basisklasse für die Spiellogik eines Levels. Es wird Vererbung genutzt, damit man allgemeine Funktionen wie resetlevel, endlevel oder sowas wie Level complete hier definieren kann und je nach level unterschiedlich implementieren.
// Pro Level eine eigene Klasse ableiten, z.B "City_Controll : Game_Controll" und auf ein GameObject im Level legen.
// Das Menü spricht das level dann über Game_Controll.Instance an, und braucht keine Referenz an alle level im Spiel.
// Für neue Befehle: hier als virtual/abstract Methode definieren, im Main_Menu aufrufen und im Level implementieren(überschreiben)

// abstract in Unity: die Klasse kann nicht auf ein GameObject gelegt werden, nur davon erbende (nicht bastrakt) Klassen können das
public abstract class Game_Controll : MonoBehaviour
{
    public static Game_Controll Instance { get; private set; }   // muss beim laden eines Levels gesetzt werden

    private const string TOPIC_INFO = "info";
    private const string TYPE_STRING = "std_msgs/msg/String";

    private readonly List<string> abonniert = new();

    // protected virtual: ableitene Klassen dürfen die Methode erweitern (override), müssen aber mit base.Awake() auch diese Funktion aufrufen
    protected virtual void Awake()
    {
        Instance = this;
    }

    protected virtual void Start()
    {
        DefaultSettings();
        if (Emaros_Controll.Instance == null) return;
        RosBridge ros = Emaros_Controll.Instance.Ros;
        ros.Connected += Anmelden;
        if (ros.IsConnected()) Anmelden();
    }

    private void Anmelden()
    {
        Advertise(TOPIC_INFO, TYPE_STRING);
        TopicsAnmelden();
    }

    public virtual void DefaultSettings()
    {
    }

    protected virtual void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (Emaros_Controll.Instance == null) return;
        RosBridge ros = Emaros_Controll.Instance.Ros;
        ros.Connected -= Anmelden;
        foreach (string topic in abonniert) ros.Unsubscribe(topic);
    }

    // Wird vom Menü kurz vor dem Entladen aufgerufen. Standard: Roboter anhalten.
    public virtual void EndLevel()
    {
        if (Emaros_Controll.Instance != null && Emaros_Controll.Instance.IsReady)
            Emaros_Controll.Instance.Drive(0f, 0f);
    }

    // Menü-Button "Start": startet das Spiel im Level. Standard: nichts, Level ohne Startphase müssen nichts überschreiben.
    public virtual void StartLevel()
    {
    }

    // Funktion, um Level abschließen zu können
    public virtual void LevelComplete(){
        Debug.Log("Level Completed");
        Info("complete");
    }

    public void Info(string text)
    {
        Publish(TOPIC_INFO, new { data = text });
    }

    // Unity-Weltposition -> Koordinaten von /from_unity/robot_pose (m, Ursprung oben links, y nach unten)
    public Vector2 RoboterKoordinaten(Vector3 welt)
    {
        if (Twin_Controll.Instance != null) welt -= Twin_Controll.Instance.Ursprung();
        float mmProPixel = 1f;
        if (Vera_Controll.Instance != null) mmProPixel = Vera_Controll.Instance.MmProPixel;
        return Vera_Controll.UnityZuPixel(welt) * mmProPixel / 1000f;
    }

    // Menü-Button "Level neu starten", um wieder auf den Ausgangszustand zu kommen
    // abstract: jedes Level muss die implementierung selbst umsetzen
    public abstract void ResetLevel();

    protected virtual void TopicsAnmelden()
    {
    }

    public string Topic(string name)
    {
        return "/" + gameObject.scene.name.Replace("_Scene", "").ToLower() + "/" + name;
    }

    protected void Advertise(string name, string type)
    {
        if (Emaros_Controll.Instance != null) Emaros_Controll.Instance.Ros.Advertise(Topic(name), type);
    }

    public void Publish(string name, object msg)
    {
        if (Emaros_Controll.Instance != null) Emaros_Controll.Instance.Ros.Publish(Topic(name), msg);
    }

    protected void Subscribe(string name, string type, Action<JObject> callback)
    {
        if (Emaros_Controll.Instance == null) return;
        string topic = Topic(name);
        if (!abonniert.Contains(topic)) abonniert.Add(topic);
        Emaros_Controll.Instance.Ros.Subscribe(topic, type, callback);
    }
}
