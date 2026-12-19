using System.Collections.Generic;
using UnityEngine;
using TMPro;
using UnityEngine.UI;

// ruft Funktionen der GameSettings Klasse auf und macht sie für UI-Elemente nutzbar
// UI-Callbacks des Einstellungsmenüs, schreiben direkt in GameSettings
//
// NOTE:    um neue Einstellungen zu erstellen: 
//      
//  neue Set-Methode + neues [SerializeField] + neue Zeile in der Start() Methode
//      -> alles nach bisherigem Schema
public class Setting_Menu : MonoBehaviour
{
    // private aber im Editor sichtbar
    [Header("VERA Settings")]
    [SerializeField] private TMP_Dropdown displayIndexDropdown;
    [SerializeField] private TMP_Dropdown beamerResolutionDropdown;
    [SerializeField] private TMP_InputField pythonPathFeld;
    [SerializeField] private TMP_InputField pythonScriptPathFeld;
    [SerializeField] private TMP_InputField processNoiseFeld;
    [SerializeField] private TMP_InputField sensorNoiseFeld;
    [SerializeField] private TMP_InputField framesFeld;
    [SerializeField] private TMP_InputField robotHeightFeld;
    [SerializeField] private TMP_InputField markerWidthFeld;

    [Header("EMAROs Settings")]
    [SerializeField] private TMP_InputField robotIpFeld;
    [SerializeField] private TMP_InputField rosbridgePortFeld;
    [SerializeField] private TMP_Dropdown roboterDropdown;
    [SerializeField] private Toggle autoConnectToggle;

    // privat
    private List<string[]> roboter = new();

    private void Start()// einmaliger Aufruf, um die bisher gespeicherten Einstellungen anzuzeigen. 
    {   // Dafür müssen die [SerializeField] im Editor zugewiesen werden, ansonnsten wird entsprechende Einstellung übersprungen
        if (displayIndexDropdown != null) displayIndexDropdown.SetValueWithoutNotify(GameSettings.DisplayIndex);
        if (beamerResolutionDropdown != null) beamerResolutionDropdown.SetValueWithoutNotify(GameSettings.BeamerResolution);
        if (pythonPathFeld != null) pythonPathFeld.SetTextWithoutNotify(GameSettings.PythonPath);
        if (pythonScriptPathFeld != null) pythonScriptPathFeld.SetTextWithoutNotify(GameSettings.PythonScriptPath);
        if (processNoiseFeld != null) processNoiseFeld.SetTextWithoutNotify(GameSettings.GetVeraParameter("process_noise"));
        if (sensorNoiseFeld != null) sensorNoiseFeld.SetTextWithoutNotify(GameSettings.GetVeraParameter("sensor_noise"));
        if (framesFeld != null) framesFeld.SetTextWithoutNotify(GameSettings.GetVeraParameter("frames"));
        if (robotHeightFeld != null) robotHeightFeld.SetTextWithoutNotify(GameSettings.GetVeraParameter("robot_height"));
        if (markerWidthFeld != null) markerWidthFeld.SetTextWithoutNotify(GameSettings.GetVeraParameter("marker_width"));
        if (robotIpFeld != null) robotIpFeld.SetTextWithoutNotify(GameSettings.RobotIp);
        if (rosbridgePortFeld != null) rosbridgePortFeld.SetTextWithoutNotify(GameSettings.RosbridgePort.ToString());
        if (autoConnectToggle != null) autoConnectToggle.SetIsOnWithoutNotify(GameSettings.AutoConnectEmaros);    }

    //####################    VERA   ######################################
    public void SetDisplayIndex(int index)
    {
        GameSettings.DisplayIndex = index;
    }
    public void SetBeamerResolution(int index)   // Dropdown 0 = full HD, 1 = QHD, 2 = 4K
    {
        GameSettings.BeamerResolution = index;
    }
    public void SetPythonPath(string pfad)
    {
        GameSettings.PythonPath = pfad.Trim('"');
    }
    public void SetPythonScriptPath(string pfad)
    {
        GameSettings.PythonScriptPath = pfad.Trim('"');
    }
    // Startparameter für aruco_unity (InputFields), leer lassen = Standardwert im Skript
    public void SetProcessNoise(string wert) { GameSettings.SetVeraParameter("process_noise", wert); }
    public void SetSensorNoise(string wert)  { GameSettings.SetVeraParameter("sensor_noise", wert); }
    public void SetFrames(string wert)       { GameSettings.SetVeraParameter("frames", wert); }
    public void SetRobotHeight(string wert)  { GameSettings.SetVeraParameter("robot_height", wert); }
    public void SetMarkerWidth(string wert)  { GameSettings.SetVeraParameter("marker_width", wert); }


    //######################   EMAROs   ###################################
    public void SetRobotIp(string ip)
    {
        GameSettings.RobotIp = ip;
    }
    public void SetRosbridgePort(string port)   // InputField liefert Text
    {
        if (int.TryParse(port, out int wert))
            GameSettings.RosbridgePort = wert;
    }
    public void SetAutoConnectEmaros(bool an)   // Toggle
    {
        GameSettings.AutoConnectEmaros = an;
    }
    public async void ScanRoboter()
    {
        roboterDropdown.ClearOptions();
        roboterDropdown.AddOptions(new List<string> { "suche ..." });

        roboter = await Emaros_Controll.Instance.Scan(3f);

        List<string> einträge = new List<string> { roboter.Count + " Roboter gefunden" };
        foreach (string[] r in roboter)
            einträge.Add(r[0] + " (" + r[1] + ":" + r[2] + ")"); // name, ip, port
        roboterDropdown.ClearOptions();
        roboterDropdown.AddOptions(einträge);
    }
    public void SetRoboter(int index)
    {
        if (index == 0) return;
        GameSettings.RobotIp = roboter[index - 1][1];
        GameSettings.RosbridgePort = int.Parse(roboter[index - 1][2]);
        Start();
    }
}
