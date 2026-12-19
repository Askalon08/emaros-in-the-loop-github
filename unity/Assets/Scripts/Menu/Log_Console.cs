using System.Collections.Generic;
using TMPro;
using UnityEngine;

// simpler Logger, um Nachrichten aus anderen Komponenten in Unity anzeigen zu können
// zeigt Logmessages wie in einer Konsole an, muss auf einem entsprechendem UI Element gelegt werden

[RequireComponent(typeof(TextMeshProUGUI))]
public class Log_Console : MonoBehaviour
{
    [SerializeField] private int maxLines = 50;
    
    // ineffizient aber ausreichend, messages werden in queue geladen und in richtiger Reihenfolge nach oben ausgegeben  
    private Queue<string> lines = new Queue<string>();
    public void Add(string line)
    {
        lines.Enqueue(line);
        if (lines.Count > maxLines) lines.Dequeue();
        GetComponent<TextMeshProUGUI>().text = string.Join("\n", lines);
    }
}
