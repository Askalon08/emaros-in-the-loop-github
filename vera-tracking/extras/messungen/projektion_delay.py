import cv2, bisect
import numpy as np
import cv2.aruco as aruco
import extras.settings as settings, extras.tools as tools
from aruco_auto import Aruco_Tracker, WHITESCREEN

TEST_ID = 10        # ID des Testmarkers
TEST_SIZE = 75      # größe des Testmarkers
THRESHOLD = 2       # px/Frame, um wackeln zu ignorieren
ROS_VEL = 0.5       # Referenzwert mm/ms = m/s 


def main():
    tracker = Aruco_Tracker()
    tracker.setup()
    tracker.init_screen(debug=True)
    frametime = 1000 / tracker.FPS # ms pro frame
    marker = cv2.cvtColor(aruco.generateImageMarker(tracker.dictionary, TEST_ID, TEST_SIZE), cv2.COLOR_GRAY2BGR)
    vorher = None
    velocity = []
    jitter = []
    delay = []
    try:
        while True:
            if cv2.pollKey() == 27:
                break
            tracker.capture()
            tracker.debug_screen = tracker.frame
            corners, ids, _ = tracker.detector.detectMarkers(tracker.frame)
            tracker.screen = WHITESCREEN.copy()

            # marker Erkennung
            gefunden = {}
            if ids is not None:
                for corner, id in zip(corners, ids.flatten()):
                    gefunden[id] = corner[0]
            if tracker.aruco_id in gefunden:
                roboter_boden = tracker.modell.bild_zu_welt(gefunden[tracker.aruco_id], settings.ROBOT_HEIGHT).mean(axis=0)
                roboter_marker = tracker.modell.welt_zu_beamer(roboter_boden, settings.ROBOT_HEIGHT)[0]

                # marker Projektion + extras
                versatz = roboter_boden + [0, 300]
                x, y = int(versatz[0] - TEST_SIZE/2), int(versatz[1] - TEST_SIZE/2)
                if 0 <= x <= settings.WIDTH-TEST_SIZE and 0 <= y <= settings.HEIGHT-TEST_SIZE:
                    tracker.screen[y:y+TEST_SIZE, x:x+TEST_SIZE] = marker
                # cv2.line(tracker.screen, (int(roboter_boden[0]), 0), (int(roboter_boden[0]), settings.HEIGHT), (0, 255, 0), 1) # horizontale Achse auf Bodenhöhe
                # cv2.line(tracker.screen, (0, int(roboter_boden[1])), (settings.WIDTH, int(roboter_boden[1])), (0, 0, 255), 1)  # vertikale Achse auf Bodenhöhe
                # cv2.line(tracker.screen, (int(roboter_marker[0]), 0), (int(roboter_marker[0]), settings.HEIGHT), (0, 255, 0), 1) # horizontale Achse auf Roboterhöhe
                # cv2.line(tracker.screen, (0, int(roboter_marker[1])), (settings.WIDTH, int(roboter_marker[1])), (0, 255, 0), 1) # vertikale Achse auf Roboterhöhe

                # velocity Berechnung
                if vorher is None:
                    strecke = np.zeros(2)
                else:
                    strecke = roboter_boden - vorher
                vorher = roboter_boden.copy()
                velocity.append(strecke)
                if len(velocity) > 20:
                    velocity.pop(0)
                velocity_mean = np.mean(velocity, axis=0) # px pro frame

                # delay berechnung 
                if TEST_ID in gefunden:
                    test_boden = tracker.modell.bild_zu_welt(gefunden[TEST_ID], 0.0).mean(axis=0)
                    cv2.line(tracker.screen, (int(roboter_boden[0]), int(roboter_boden[1] + 300)), (int(test_boden[0]), int(roboter_boden[1] + 300)), (0, 0, 255), 1) # abstand Vektor
                    abstand = test_boden - versatz # Abstand in px
                    if np.linalg.norm(velocity_mean) < THRESHOLD:
                        jitter.append(abstand)
                    else:
                        versatz = np.mean(jitter, axis=0)
                        korrigiert = abstand - versatz
                        delay_ms = (-(korrigiert[0] / velocity_mean[0]) * frametime) # delay in ms
                        print(delay_ms)
                        bisect.insort(delay, delay_ms) # delay in ms
                        if len(delay) > 100:
                            np.round(delay, 2)
                            for i in range(-1,1):
                                (delay.pop(i) for j in range(5))

            tracker.update()
    finally:
        print(f"delay:{np.median(delay)} ms")
        tracker.camera.StopGrabbing()
        tracker.camera.Close()
        cv2.destroyAllWindows()


if __name__ == '__main__':
    main()
