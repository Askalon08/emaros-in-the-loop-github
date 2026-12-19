using System.Collections.Generic;
using UnityEngine;

// Steuerlogik der City_Scene, liegt auf einem leeren GameObject im Level
// Objekte brauchen Rigidbody + Collider, damit sie sich Physikalisch entsprechend verhalten
// Da City kein klares Ziel hat, werden StartLevel, EndLevel und LevelComplete nicht überschrieben

// City_Controll erbt Instance, StartLevel, EndLevel usw. von der Basisklasse
public class City_Controll : Game_Controll
{
    /// <summary>
    /// Liste an Objekten in der Szene, mit denen der Roboter physisch interaktieren soll
    /// Alle 3D-Objekte sind gültig, solange als Komponente ein Rigidbody hinzugefügt wird
    /// </summary>
    [SerializeField] private Transform[] gruppen;
    [SerializeField] private Transform[] wegpunkte;   // Stadtrundfahrt für city_tour auf dem Roboter, in Fahrreihenfolge

    private const string TOPIC_WEGPUNKTE = "waypoints";
    private const float WEGPUNKTE_INTERVALL = 1f;

    private float wegpunkteTimer;
    private List<Rigidbody> building = new List<Rigidbody>();
    private List<Vector3> startPos = new List<Vector3>();
    private List<Quaternion> startRot = new List<Quaternion>();

    // override: ersetzt die Methode der Basisklasse
    protected override void Awake()
    {
        base.Awake();

        foreach (Transform gruppe in gruppen)
            building.AddRange(gruppe.GetComponentsInChildren<Rigidbody>(true));

        foreach (Rigidbody cube in building)
        {
            startPos.Add(cube.position);
            startRot.Add(cube.rotation);
        }
    }

    protected override void TopicsAnmelden()
    {
        Advertise(TOPIC_WEGPUNKTE, "geometry_msgs/msg/Polygon");
    }

    private void Update()
    {
        wegpunkteTimer += Time.deltaTime;
        if (wegpunkteTimer < WEGPUNKTE_INTERVALL) return;
        wegpunkteTimer = 0f;

        object[] punkte = new object[wegpunkte.Length];
        for (int i = 0; i < wegpunkte.Length; i++)
        {
            Vector2 p = RoboterKoordinaten(wegpunkte[i].position);
            punkte[i] = new { x = p.x, y = p.y, z = 0f };
        }
        Publish(TOPIC_WEGPUNKTE, new { points = punkte });
    }

    public override void DefaultSettings()
    {
        Twin_Controll twin = Twin_Controll.Instance;
        if (twin == null) return;
        twin.SetHitbox(true);
        twin.SetPhysik(true);
    }

    public override void ResetLevel()
    {
        for (int i = 0; i < building.Count; i++)
        {
            building[i].linearVelocity = Vector3.zero;
            building[i].angularVelocity = Vector3.zero;
            building[i].position = startPos[i];
            building[i].rotation = startRot[i];
        }
    }
}
