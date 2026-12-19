# EMAROs-in-the-Loop

Mixed-Reality-Umgebung für Robot-in-the-Loop-Simulationen, entstanden als Bachelorarbeit in der AG Technische Informatik der Universität Osnabrück.

Ein echter Roboter (EMAROs) fährt auf einer Fläche, auf die ein Beamer eine Unity-Szene projiziert. Eine Kamera erfasst seine Position, Unity bewegt damit einen digitalen Zwilling und berechnet die Physik. Stößt der Zwilling gegen ein virtuelles Objekt, wird auch der echte Roboter gebremst.

**Demo-Video:** https://www.youtube.com/watch?v=v6k-DDVj2F0

## Schnellstart: Demo ohne Hardware

1. Unter [Releases](../../releases) die ZIP-Datei für Windows oder Linux herunterladen und entpacken.
2. `EMAROs-in-the-Loop.exe` starten, unter Linux `EMAROs-in-the-Loop.x86_64`.
3. Im Menü auf `Demo` klicken und `City`, `Pong` oder `Maze` wählen. Bei Pong startet `Start Level` das Spiel.

| Taste | Funktion |
|---|---|
| `W` / `S` | vorwärts / rückwärts fahren |
| `A` / `D` | nach links / rechts drehen |
| Pfeil links / rechts | 3D-Kamera drehen |

In der Demo wird der Roboter simuliert. Kamera, Beamer, Python und ROS 2 werden nicht benötigt. Physik und Rückkopplung sind dieselben wie mit dem echten Roboter. Unten rechts ist das Bild zu sehen, das sonst der Beamer projiziert.

Das Programm ist nicht signiert, deshalb kann Windows beim ersten Start eine Warnung anzeigen.

Die Demo läuft auch im Unity-Editor: den Ordner `unity/` mit Unity 6000.3.24f1 öffnen, die Szene `Main_Menu` starten und auf `Demo` klicken. Im Projekt sind die Store-Assets durch einfache Platzhalter ersetzt (siehe [unten](#platzhalter-statt-store-assets)).

![Demo-Modus in der City-Szene](docs/demo.jpg)

## Einblicke

![Szenen der Anwendung, links die projizierte Ansicht, rechts die 3D-Ansicht](docs/szenen.jpg)

![Hauptmenü mit den Panels für VERA und EMAROs](docs/hauptmenü.jpg)

## Aufbau

| Ordner | Inhalt | Technik |
|---|---|---|
| [`unity/`](unity) | Simulation, digitaler Zwilling, Menü und Level | Unity 6 (6000.3.24f1, URP), C# |
| [`vera-tracking/`](vera-tracking) | Kalibrierung von Kamera und Beamer, Tracking des Roboters | Python, OpenCV (ArUco), pypylon |
| [`emaros/`](emaros) | Programme auf dem Roboter | ROS 2 Jazzy, Python, C++ |

### Zusammenspiel

- **VERA-Tracking und Unity:** Unity startet `aruco_unity.py` als Prozess und tauscht mit ihm Nachrichten über stdin/stdout aus. Das Protokoll steht am Anfang der Datei.
- **Unity und EMAROs:** Die Verbindung läuft über Rosbridge (WebSocket). `launch_manager.py` startet auf dem Roboter zur aktiven Szene die passenden Nodes.
- **Rückkopplung:** Unity sendet die erlaubten Geschwindigkeiten an den Roboter. `unity_middleware` begrenzt damit die Fahrbefehle, bevor sie die Motorsteuerung erreichen.

### Wichtige Dateien

- `unity/Assets/Scripts/VERA/Vera_Controll.cs`: Schnittstelle zum Tracking
- `unity/Assets/Scripts/EMAROs/Emaros_Controll.cs`, `RosBridge.cs`: Schnittstelle zum Roboter
- `unity/Assets/Scripts/EMAROs/Twin_*.cs`: digitaler Zwilling mit Bewegung, Kollision und Radar
- `unity/Assets/Scripts/Unity/Game_Controll.cs`: Basisklasse für neue Level
- `unity/Assets/Scripts/Demo/Demo_Modus.cs`: simulierter Roboter für die Demo
- `vera-tracking/extras/tools.py`: Kalibrierung, Kameramodell und Beamerkorrektur

## Einrichtung mit Hardware

Für den vollen Betrieb werden das VERA-Setup (Basler-Kamera und Beamer) und ein EMAROs benötigt.

**Unity**

1. Den Ordner `unity/` mit Unity 6000.3.24f1 öffnen. Weitere Importe sind nicht nötig.

**VERA-Tracking**

1. `pip install numpy opencv-contrib-python pypylon`
2. Die Maße des Aufbaus in `vera-tracking/extras/settings.py` anpassen.
3. Die Pfade zu Python und `aruco_unity.py` in den Einstellungen der Anwendung eintragen.

**EMAROs**

1. Rosbridge installieren: `sudo apt install ros-jazzy-rosbridge-suite`
2. `unity_algorithms` in den ROS-2-Workspace kopieren und mit `colcon build` bauen.
3. `unity_middleware.cpp` in ein C++-Paket des Roboters aufnehmen und `/cmd_vel` der Motorsteuerung auf `/cmd_vel_unity` umleiten.
4. Die Pfade in `run_launch_manager.sh` und `emaros-launch-manager.service` anpassen.

## Platzhalter statt Store-Assets

Die Anwendung unter Releases verwendet Assets aus dem Unity Asset Store. Sie stehen unter der [Standard Unity Asset Store EULA](https://unity.com/legal/as-terms) und dürfen nur eingebettet in einer fertigen Anwendung weitergegeben werden, nicht als einzelne Dateien.

Im Unity-Projekt dieses Repositories sind sie deshalb durch einfache Platzhalter ersetzt. Gebäude, Bäume, Bälle und Labyrinthwände sind Quader, Kugeln und Zylinder in der Größe der Originale, die Materialien sind einfarbig und der Himmel ist der Standardhimmel von Unity. Physik und Spiellogik bleiben gleich. Die Platzhalter liegen in `unity/Assets/Platzhalter`.

| Asset | Anbieter | Verwendung |
|---|---|---|
| [SimplePoly City - Low Poly Assets](https://assetstore.unity.com/packages/3d/environments/simplepoly-city-low-poly-assets-58899) | VenCreations | Stadt |
| [Maze Generator](https://assetstore.unity.com/packages/tools/level-design/maze-generator-procedural-3d-toolkit-394188) | imM4TT | Labyrinth |
| [Ball Pack](https://assetstore.unity.com/packages/3d/props/ball-pack-446) | YounGen Tech | Pong-Bälle |
| [Farland Skies - Low Poly](https://assetstore.unity.com/packages/2d/textures-materials/sky/farland-skies-low-poly-64604) | Borodar | Himmel |
| [Simple UI Elements](https://assetstore.unity.com/packages/2d/gui/icons/simple-ui-elements-53276) | MadFireOn | Benutzeroberfläche |
| Yughues Free Metal, Pavement und Architectural Materials | Nobiax / Yughues | Materialien |

## Nicht enthalten

Das VERA-Framework und der EMAROs stammen aus der AG Technische Informatik. Die Standard-Nodes des Roboters, zum Beispiel die Motorsteuerung, und ältere Tracking-Skripte sind nicht Teil dieses Repositories.

## Lizenz

Der Code dient als Referenz. Es ist keine Open-Source-Lizenz vergeben.
