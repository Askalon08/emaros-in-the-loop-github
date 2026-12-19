using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

[RequireComponent(typeof(Emaros_Controll))]
public class System_Test : MonoBehaviour
{
    private Emaros_Controll emaros;
    private string pfad;
    private readonly List<string> spalten = new();

    private void Start()
    {
        if (Emaros_Controll.Instance == null || Emaros_Controll.Instance.gameObject != gameObject) return;
        emaros = Emaros_Controll.Instance;
        emaros.SystemEmpfangen += OnSystem;
        emaros.Ros.Connected += NeueDatei;
    }

    private void OnDestroy()
    {
        if (emaros == null) return;
        emaros.SystemEmpfangen -= OnSystem;
        emaros.Ros.Connected -= NeueDatei;
    }

    private void NeueDatei()
    {
        pfad = null;
    }

    private void OnSystem(string text)
    {
        JObject json = null;
        try
        {
            json = JObject.Parse(text);
        }
        catch (Exception)
        {
        }

        if (pfad == null)
        {
            spalten.Clear();
            if (json != null)
                foreach (JProperty eintrag in json.Properties()) spalten.Add(eintrag.Name);

            List<string> kopf = new List<string> { "zeit" };
            if (spalten.Count == 0) kopf.Add("system");
            foreach (string name in spalten) kopf.Add(Feld(name));
            kopf.Add("anzahl_nodes");
            kopf.Add("anzahl_topics");
            kopf.Add("nodes");
            kopf.Add("topics");

            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            pfad = Path.Combine(home, "system_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".csv");
            File.WriteAllText(pfad, string.Join(",", kopf) + "\n");
            emaros.Log("System-Log: " + pfad);
        }

        List<string> werte = new List<string> { DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") };
        if (spalten.Count == 0) werte.Add(Feld(text));
        foreach (string name in spalten)
        {
            string wert = "";
            if (json != null && json[name] != null) wert = json[name].ToString();
            werte.Add(Feld(wert));
        }
        werte.Add(emaros.Nodes.Length.ToString());
        werte.Add(emaros.Topics.Length.ToString());
        werte.Add(Feld(string.Join(";", emaros.Nodes)));
        werte.Add(Feld(string.Join(";", emaros.Topics)));
        File.AppendAllText(pfad, string.Join(",", werte) + "\n");
    }

    private string Feld(string text)
    {
        return text.Replace(",", ";").Replace("\n", " ");
    }
}
