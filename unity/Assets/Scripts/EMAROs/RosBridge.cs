using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

// unity rosbridge-Client: Definiert eine Schnittstelle Zwischen Unity und Ros2 über einen Json webserver (gehostet auf dem Roboter)
// Die implementierten Funktionen sind mach Rosbridge-Protokoll definiert und können von Unityskripten aufgerufen werden, mehr dazu unten in rosbridge-Befehle.
// weitere Funktionen können nach dem selben Protokoll hinzugefügt werden:
// https://github.com/RobotWebTools/rosbridge_suite/blob/ros2/ROSBRIDGE_PROTOCOL.md

public class RosBridge : MonoBehaviour
{
    public event Action Connected;
    public event Action Disconnected;
    public event Action<string> LogMessage;
    private ClientWebSocket websock;
    private SemaphoreSlim sendLock = new(1, 1);   // Semaphore, da WebSocket nur ein senden gleichzeitig erlaubt
    private Dictionary<string, Action<JObject>> subscriptions = new(); // Liste aller Subscriptions
    private Dictionary<string, Action<JObject>> serviceAntworten = new();
    private readonly ConcurrentQueue<(string text, double zeit)> empfangen = new();
    private static readonly Stopwatch uhr = Stopwatch.StartNew();

    public double Empfangszeit { get; private set; }

    public static double Zeit()
    {
        return uhr.Elapsed.TotalMilliseconds;
    }

    // OnDisable: wird von Unity aufgerufen, wenn die Komponente deaktiviert oder zerstört wird, im Normalfall sollte die Verbindung nicht abgebrochen werden
    private void OnDisable()
    {
        // Abort() beendet die Verbindung und bricht aktuelle Aufgaben ab
        if (websock != null) websock.Abort();
    }

    public bool IsConnected() { return websock != null && websock.State == WebSocketState.Open; }
    public bool Aktiv() { return websock != null; }
    public void Disconnect()
    {
        if (websock != null) websock.Abort();
    }

    /// <summary>
    /// "main"-Loop, welche die Verbindung mit dem Websocket behandelt
    /// async void: die Methode wird bei "await" pausiert, damit das Unity Mainthread nicht blockiert
    /// empfangene Nachrichten werden automatisch behandelt
    /// </summary>
    /// <param name="host"> die IP-Adresse des Websocket-Servers (ist im Normalfall die IP des Roboters), wird aus den Settings entnommen </param>
    /// <param name="port"> der Port auf dem der Websocket-Server läuft (Normalerweise 9090, wird auf dem Roboter festgelegt),  wird aus den Settings entnommen</param>
    public async void Connect(string host, int port)
    {
        if (websock != null)
        {
            return;   // verbindet bereits oder ist schon verbunden
        }

        websock = new ClientWebSocket();
        Uri uri = new("ws://" + host + ":" + port);

        try
        {
            Log("Verbinde mit " + uri + " ...");
            await websock.ConnectAsync(uri, CancellationToken.None);
        }
        catch (Exception e)
        {
            Log("Verbindung fehlgeschlagen: " + e.Message);
            websock.Dispose();
            websock = null;
            if (Disconnected != null) Disconnected();
            return;
        }

        Log("Verbunden");
        if (Connected != null ) Connected();

        string fehler = await Task.Run(ReceiveLoop);   // Empfang auf einem Nebenthread, danach geht es hier im Main-Thread weiter
        if (fehler != null) Log("Fehler beim Empfangen: " + fehler);

        while (empfangen.TryDequeue(out _)) { }
        if (websock != null) websock.Dispose();
        websock = null;
        Log("Verbindung beendet.");
        if (Disconnected != null) Disconnected();
    }

    // Läuft auf einem Nebenthread: liest nur, stempelt die Ankunftszeit und legt die Nachricht in die Warteschlange.
    // Keine Unity-Funktionen hier, ausgewertet wird in Update() im Main-Thread
    private async Task<string> ReceiveLoop()
    {
        byte[] buffer = new byte[16 * 1024];
        MemoryStream message = new();   // großer "Puffer", falls in Zukunft größere Nachrichten verschickt werden sollen, zb. Lidar, Kamerastream etc.

        try
        {
            while (IsConnected())
            {
                WebSocketReceiveResult result = await websock.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);
                if (result.MessageType == WebSocketMessageType.Close) break;

                message.Write(buffer, 0, result.Count); // puffern der Nachrcht
                if (result.EndOfMessage)
                {
                    empfangen.Enqueue((Encoding.UTF8.GetString(message.ToArray()), Zeit()));
                    message.SetLength(0);
                }
            }
        }
        catch (Exception e)
        {
            return e.Message;
        }
        return null;
    }

    private void Update()
    {
        while (empfangen.TryDequeue(out (string text, double zeit) nachricht))
        {
            Empfangszeit = nachricht.zeit;
            Verarbeiten(nachricht.text);
        }
    }

    // Empfängt und behandelt Nachrichten von dem Websocket (Roboter)
    private void Verarbeiten(string text)
    {
        try // sollte eine Nachricht einen Fehler werfen, bleibt Verbindung weiterhin bestehen
        {
            JObject json = JObject.Parse(text);
            string operation = json["op"].ToString();

            if (operation == "publish")
            {
                string topic = json["topic"].ToString();
                if (subscriptions.ContainsKey(topic))
                {
                    JObject msg = (JObject)json["msg"];   // (JObject): Typumwandlung in ein JSON-Objekt
                    subscriptions[topic](msg);         // gespeicherten Callback aufrufen
                }
            }
            else if (operation == "service_response")
            {
                string id = json["id"].ToString();
                if (serviceAntworten.ContainsKey(id)) serviceAntworten[id]((JObject)json["values"]);
            }
            else if (operation == "status")
            {
                Log("rosbridge " + json["level"] + ": " + json["msg"]);
            }
        }
        catch (Exception e)
        {
            Log("Fehlerhafte Nachricht: " + e.Message);
        }
    }


    //#################################################################################
    // rosbridge-Befehle (wird verwendet von Emaros_Controll.cs)
    //#################################################################################
    // es Folgen von dieser Schnittstelle festgelegte Funktionen, weitere Funktionen können nach dem Rosbridge-Protokoll hinzugefügt werden
    // "new { op = name, ... }" erzeugt ein Objekt, welches dann in Send() zu JSON umgewandelt wird, um schließlich verschickt werden zu können
    // z.B new { op = "advertise", topic = "/motor_controll" }  ->  {"op":"advertise","topic":"/motor_controll"}

    /// <summary> Sendet den Befehlt, eine neue Topic zu erstellen bzw. diesen Client als Pubblisher für ein vorhandenen Topic zu registrieren </summary>
    /// <param name="topic"> Der Name des Topics </param>
    /// <param name="type"> Der Datentyp der Nachrichten (muss dem Ros2-Standard entsprechen)</param>
    public void Advertise(string topic, string type)
    {
        Send(new { op = "advertise", topic = topic, type = type });
    }

    /// <summary> Veröffentlicht eine eigene Nachricht in dem Topic </summary>
    /// <param name="topic"></param>
    /// <param name="msg">
    /// msg muss die selbe Struktur wie die ROS-Nachricht besitzen z.b:
    /// new{ data = "hallo" } für (std_msgs/msg/String), oder: 
    /// new{ linear = new { x = 0.3 }, angular = new { z = 0.1 } } für (geometry_msgs/msg/Twist)
    /// </param>
    public void Publish(string topic, object msg)
    {
        Send(new { op = "publish", topic = topic, msg = msg });
    }

    /// <summary> aboniert ein Topic und löst eine art Event aus, immer dann wenn auf das Topic gepublisht wird </summary>
    /// <param name="topic"> Name des Topics, welches aboniert werden soll </param>
    /// <param name="type"> Der Nanchrichtentyp des Topics </param>
    /// <param name="callback"> Operation die bei jeder Nachricht aufgerunfen werden soll </param>
    public void Subscribe(string topic, string type, Action<JObject> callback)
    {
        subscriptions[topic] = callback;
        Send(new { op = "subscribe", topic = topic, type = type });
    }

    public void Unsubscribe(string topic)
    {
        subscriptions.Remove(topic);
        Send(new { op = "unsubscribe", topic = topic });
    }

    public void CallService(string service, string type, Action<JObject> callback)
    {
        serviceAntworten[service] = callback;
        Send(new { op = "call_service", id = service, service = service, type = type });
    }

    private async void Send(object payload)
    {
        if (!IsConnected()) return;

        string json = JsonConvert.SerializeObject(payload);
        ArraySegment<byte> bytes = new(Encoding.UTF8.GetBytes(json));

        await sendLock.WaitAsync();   // Semaphore, sorgt dafür, dass immer nur eine Nachricht auf einmal gesendet wird
        try
        {
            await websock.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
        }
        catch (Exception e)
        {
            Log("Senden fehlgeschlagen: " + e.Message);
        }
        finally
        {
            sendLock.Release();
        }
    }

    // TODO immer wenn eine Nachricht geloggt und ein event ausgelöst wird, soll diese Nachricht in dem Spiel amzeigt werden 
    private void Log(string text)
    {
        if (LogMessage != null) LogMessage(text);
    }
}
