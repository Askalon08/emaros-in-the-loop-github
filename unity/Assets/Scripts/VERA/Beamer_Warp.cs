using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Camera))]
public class Beamer_Warp : MonoBehaviour
{
    private const float BREITE = 1920f;
    private const float HOEHE = 1080f;
    private const int SPALTEN = 64;
    private const int ZEILEN = 36;
    private const int LAYER = 31;

    [SerializeField] private Material material;
    [SerializeField] private Toggle korrekturToggle;

    private Camera kamera;
    private Camera warpKamera;
    private RenderTexture textur;
    private Mesh mesh;
    private double[] polynomX;
    private double[] polynomY;
    private bool warSetup;
    private bool geladen;
    private bool aktiv;

    private void Awake()
    {
        kamera = GetComponent<Camera>();
        if (material == null) material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));

        GameObject warp = new GameObject("Beamer Warp Kamera");
        warp.transform.SetParent(transform);
        warp.transform.SetPositionAndRotation(new Vector3(0f, -1000f, 0f), Quaternion.identity);
        warpKamera = warp.AddComponent<Camera>();
        warpKamera.orthographic = true;
        warpKamera.orthographicSize = 0.5f;
        warpKamera.aspect = BREITE / HOEHE;
        warpKamera.nearClipPlane = 0.1f;
        warpKamera.farClipPlane = 2f;
        warpKamera.clearFlags = CameraClearFlags.SolidColor;
        warpKamera.backgroundColor = Color.black;
        warpKamera.cullingMask = 1 << LAYER;
        warpKamera.enabled = false;
    }

    public void SetKorrektur(bool an)
    {
        GameSettings.BeamerKorrektur = an;
    }

    private void LateUpdate()
    {
        if (korrekturToggle != null) korrekturToggle.SetIsOnWithoutNotify(GameSettings.BeamerKorrektur);

        Vera_Controll vera = Vera_Controll.Instance;
        bool setup = vera != null && vera.SetupFertig && !Demo_Modus.Aktiv;
        if (setup && !warSetup) geladen = Laden(vera);
        warSetup = setup;

        Umschalten(setup && geladen && GameSettings.BeamerKorrektur);
        if (aktiv) Graphics.DrawMesh(mesh, Matrix4x4.Translate(warpKamera.transform.position + Vector3.forward), material, LAYER, warpKamera);
    }

    private void OnDisable()
    {
        Umschalten(false);
    }

    private void Umschalten(bool an)
    {
        if (an == aktiv) return;
        aktiv = an;
        if (an)
        {
            if (textur == null)
            {
                Vector2Int auflösung = GameSettings.BeamerResolutions[GameSettings.BeamerResolution];
                textur = new RenderTexture(auflösung.x, auflösung.y, 24);
            }
            material.mainTexture = textur;
            warpKamera.targetDisplay = kamera.targetDisplay;
            warpKamera.depth = kamera.depth + 1f;
            kamera.targetTexture = textur;
        }
        else
        {
            kamera.targetTexture = null;
        }
        warpKamera.enabled = an;
    }

    private bool Laden(Vera_Controll vera)
    {
        try
        {
            string pfad = Path.Combine(Path.GetDirectoryName(GameSettings.PythonScriptPath), "extras", "intrinsics.npz");
            using (ZipArchive zip = new ZipArchive(File.OpenRead(pfad), ZipArchiveMode.Read))
            {
                polynomX = LeseNpy(zip, "beamer_polynom_x.npy");
                polynomY = LeseNpy(zip, "beamer_polynom_y.npy");
            }
        }
        catch (Exception e)
        {
            vera.Log("Beamerkorrektur nicht geladen: " + e.Message);
            return false;
        }
        if (mesh != null) Destroy(mesh);
        mesh = GitterErstellen();
        vera.Log("Beamerkorrektur geladen");
        return true;
    }

    private double[] LeseNpy(ZipArchive zip, string name)
    {
        ZipArchiveEntry eintrag = zip.GetEntry(name);
        if (eintrag == null) throw new Exception(name + " fehlt in der intrinsics.npz");
        MemoryStream speicher = new MemoryStream();
        using (Stream stream = eintrag.Open()) stream.CopyTo(speicher);
        byte[] daten = speicher.ToArray();

        int kopfLänge = BitConverter.ToUInt16(daten, 8);
        int start = 10;
        if (daten[6] >= 2)
        {
            kopfLänge = BitConverter.ToInt32(daten, 8);
            start = 12;
        }
        string kopf = Encoding.ASCII.GetString(daten, start, kopfLänge);
        if (!kopf.Contains("<f8")) throw new Exception(name + " ist nicht float64");

        int offset = start + kopfLänge;
        double[] werte = new double[(daten.Length - offset) / 8];
        for (int i = 0; i < werte.Length; i++) werte[i] = BitConverter.ToDouble(daten, offset + i * 8);
        if (werte.Length != 10) throw new Exception(name + " hat " + werte.Length + " statt 10 Werte");
        return werte;
    }

    private Vector2 Polynom(float weltX, float weltY)
    {
        double x = weltX / BREITE;
        double y = weltY / HOEHE;
        double[] terme = { 1, x, y, x * x, x * y, y * y, x * x * x, x * x * y, x * y * y, y * y * y };
        double beamerX = 0;
        double beamerY = 0;
        for (int i = 0; i < terme.Length; i++)
        {
            beamerX += terme[i] * polynomX[i];
            beamerY += terme[i] * polynomY[i];
        }
        return new Vector2((float)beamerX, (float)beamerY);
    }

    private Mesh GitterErstellen()
    {
        Vector3[] punkte = new Vector3[(SPALTEN + 1) * (ZEILEN + 1)];
        Vector2[] uv = new Vector2[punkte.Length];
        for (int j = 0; j <= ZEILEN; j++)
        {
            for (int i = 0; i <= SPALTEN; i++)
            {
                int k = j * (SPALTEN + 1) + i;
                float u = i / (float)SPALTEN;
                float v = j / (float)ZEILEN;
                Vector2 beamer = Polynom(u * BREITE, (1f - v) * HOEHE);
                punkte[k] = new Vector3((beamer.x / BREITE - 0.5f) * BREITE / HOEHE, 0.5f - beamer.y / HOEHE, 0f);
                uv[k] = new Vector2(u, v);
            }
        }

        int[] dreiecke = new int[SPALTEN * ZEILEN * 6];
        int n = 0;
        for (int j = 0; j < ZEILEN; j++)
        {
            for (int i = 0; i < SPALTEN; i++)
            {
                int a = j * (SPALTEN + 1) + i;
                int c = a + SPALTEN + 1;
                dreiecke[n++] = a;
                dreiecke[n++] = c;
                dreiecke[n++] = a + 1;
                dreiecke[n++] = c;
                dreiecke[n++] = c + 1;
                dreiecke[n++] = a + 1;
            }
        }

        Mesh gitter = new Mesh();
        gitter.vertices = punkte;
        gitter.uv = uv;
        gitter.triangles = dreiecke;
        gitter.RecalculateBounds();
        return gitter;
    }
}
