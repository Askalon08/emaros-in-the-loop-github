using UnityEngine;

// Skript für die Einstellungen, Werte werden von Unity in playerprefs gespeichert und bleiben persistent erhalten
// neu: Einstellung nach demselben Muster anlegen und im Editor mit dem entsprechendem Ui-Element über Game_Settings aufrufen
public static class GameSettings
{

//####################   EMAROs  ###################################
    // IP des EMAROs im WLAN, muss extern herausgefunden werden
    public static string RobotIp
    {
        get => PlayerPrefs.GetString("RobotIp", "192.168.1.50");
        set
        {
            PlayerPrefs.SetString("RobotIp", value.Trim());
            PlayerPrefs.Save();
        }
    }

    // Port von rosbridge, muss zu ROSBRIDGE_PORT im launch_manager(auf dem Roboter) passen
    public static int RosbridgePort
    {
        get => PlayerPrefs.GetInt("RosbridgePort", 9090);
        set
        {
            PlayerPrefs.SetInt("RosbridgePort", value);
            PlayerPrefs.Save();
        }
    }

    public static bool AutoConnectEmaros
    {
        get => PlayerPrefs.GetInt("AutoConnectEmaros", 0) == 1;
        set
        {
            int wert = 0;
            if (value) wert = 1;
            PlayerPrefs.SetInt("AutoConnectEmaros", wert);
            PlayerPrefs.Save();
        }
    }

//####################   Vera  ###################################

    // Index des Beamers, auf dem OS
    public static int DisplayIndex
    {
        get => PlayerPrefs.GetInt("DisplayIndex", 1);
        set
        {
            PlayerPrefs.SetInt("DisplayIndex", Mathf.Max(0, value));
            PlayerPrefs.Save();
        }
    }
    public static readonly Vector2Int[] BeamerResolutions = { new(1920, 1080), new(2560, 1440), new(3840, 2160) };

    public static int BeamerResolution
    {
        get => PlayerPrefs.GetInt("BeamerResolution", 0);
        set
        {
            PlayerPrefs.SetInt("BeamerResolution", Mathf.Clamp(value, 0, BeamerResolutions.Length - 1));
            PlayerPrefs.Save();
        }
    }

    public static bool BeamerKorrektur
    {
        get => PlayerPrefs.GetInt("BeamerKorrektur", 0) == 1;
        set
        {
            int wert = 0;
            if (value) wert = 1;
            PlayerPrefs.SetInt("BeamerKorrektur", wert);
            PlayerPrefs.Save();
        }
    }

    public static void ActivateDisplays()
    {
        for (int i = 1; i < Display.displays.Length; i++) Display.displays[i].Activate();
        if (DisplayIndex >= Display.displays.Length) return;
        Vector2Int auflösung = BeamerResolutions[BeamerResolution];
        Display.displays[DisplayIndex].Activate();
        Display.displays[DisplayIndex].SetRenderingResolution(auflösung.x, auflösung.y);
    }

    // Pfad zu der Venv
    public static string PythonPath
    {
        get => PlayerPrefs.GetString("PythonPath", "");
        set
        {
            PlayerPrefs.SetString("PythonPath", value);
            PlayerPrefs.Save();
        }
    }

    // Pfad zu dem Aruco-Skript
    public static string PythonScriptPath
    {
        get => PlayerPrefs.GetString("PythonScriptPath", "");
        set
        {
            PlayerPrefs.SetString("PythonScriptPath", value);
            PlayerPrefs.Save();
        }
    }

    // Startparameter für aruco_unity. Namen wie im PARAMETER-Dict des Python-Skripts, Wert als Text, leer = Standardwert im Skript.
    // Neuer Parameter: Namen hier eintragen, im Python-Dict ergänzen, im Setting_Menu eine Set-Methode anlegen.
    public static readonly string[] VeraParameter = { "process_noise", "sensor_noise", "frames", "robot_height", "marker_width" };

    public static string GetVeraParameter(string name)
    {
        return PlayerPrefs.GetString("Vera_" + name, "");
    }

    public static void SetVeraParameter(string name, string wert)
    {
        PlayerPrefs.SetString("Vera_" + name, wert.Trim().Replace(',', '.'));
        PlayerPrefs.Save();
    }
}
