using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;

// Main_Menu bleibt immer geladen für Input, Settings und Verbindungen. Die Level werden zusätzlich dazugeladen und auf dem Beamer (GameSettings.DisplayIndex) angezeigt
public class Main_Menu : MonoBehaviour
{
    private static string currentLevel = "";

    [SerializeField] private GameObject veraModell;
    [SerializeField] private TMP_Text fpsDisplay;

    private int fps;
    private float fpsTime;

    // Level das im Hintergrund geladen wird und ggf. blockiert wird bis setup fertig ist
    private AsyncOperation ladeVorgang;

    private void Update()
    {
        fps++;
        fpsTime += Time.unscaledDeltaTime;
        if (fpsTime >= 0.5f)
        {
            if(fpsDisplay != null) fpsDisplay.text = Mathf.RoundToInt(fps / fpsTime) + " FPS";
            fps = 0;
            fpsTime = 0f;
        }
        // allowSceneActivation = true: das Level wird geladen, und direkt aktiviert
        if (ladeVorgang != null && !Vera_Controll.Instance.SetupLäuft)
        {
            ladeVorgang.allowSceneActivation = true;
            ladeVorgang = null;
        }
    }

    public void Quitt()
    {
        // #if UNITY_EDITOR: dieser Teil wird nur im Editor kompiliert. UnityEditor existiert im fertigen Build nicht,
        // ohne die Abfrage schlägt der Build fehl. TODO: entweder einfach stehen lassen oder am ende entfernen
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false; // Debug, nur für den Editor Notwendig
#else
        Application.Quit(); // für den fertigen Build
#endif
    }

    public void LoadLevel(string szene)
    {
        if (ladeVorgang != null) return;
        UnloadLevel();
        currentLevel = szene;

        // LoadSceneMode.Additive: die Szene wird zusätzlich geladen, Main_Menu bleibt bestehen.
        // completed: Unity ruft OnLevelLoaded auf, sobald die Szene fertig geladen ist.
        AsyncOperation op = SceneManager.LoadSceneAsync(szene, LoadSceneMode.Additive);
        op.completed += OnLevelLoaded;

        // allowSceneActivation = false: Szene lädt im Hintergrund wird aber erst aktiviert, wenn Update es erlaubt
        if (Vera_Controll.Instance.SetupLäuft)
        {
            op.allowSceneActivation = false;
            ladeVorgang = op;
            Vera_Controll.Instance.Log("Level wird nach dem Setup gestartet");
        }
    }

    private void OnLevelLoaded(AsyncOperation op)
    {
        Scene level = SceneManager.GetSceneByName(currentLevel);

        // SetActiveScene: neu erzeugte Objekte und Licht/Skybox gehören zum Level, nicht zum Menü
        // Löst activeSceneChanged aus -> Emaros_Controll meldet die Szene an den Roboter
        SceneManager.SetActiveScene(level);
        veraModell.SetActive(false);

        // Display.displays: listet angeschlossene Bildschirme
        // Im Editor: es gibt nur ein Display, man kann aber "Game-View" oben links auf verschieden Displays stellen und so die verschiednen Ansichten prüfen
        if (!Demo_Modus.Aktiv) GameSettings.ActivateDisplays();
    }

    // Beendet das Level, Main_Menu wird automatisch wieder aktive Szene
    public void UnloadLevel()
    {
        if (currentLevel == "") return; // aktive Szene ist schon menü
        if (ladeVorgang != null) return;
        if (Game_Controll.Instance != null)
        {
            Game_Controll.Instance.Info("end");
            Game_Controll.Instance.EndLevel();
        }
        SceneManager.UnloadSceneAsync(currentLevel);
        currentLevel = "";
        veraModell.SetActive(true);
    }

    // verschiedene Methodenaufrufe, für Button-Events

    public void StartLevel()
    {
        if (Game_Controll.Instance == null) return;
        Game_Controll.Instance.Info("start");
        Game_Controll.Instance.StartLevel();
    }

    public void ResetLevel()
    {
        if (Demo_Modus.Instance != null) Demo_Modus.Instance.Zurücksetzen();
        if (Game_Controll.Instance == null) return;
        Game_Controll.Instance.Info("reset");
        Game_Controll.Instance.ResetLevel();
    }

    public void ConnectEmaros()
    {
        Emaros_Controll.Instance.Connect();
    }

    public void BootVera()
    {
        if (Demo_Modus.Instance != null) Demo_Modus.Instance.Beenden();
        if (currentLevel != "")
        {
            Vera_Controll.Instance.Log("boot nur aus dem Menü möglich, erst das Level beenden");
            return;
        }
        Vera_Controll.Instance.BootCamera();
    }
}
