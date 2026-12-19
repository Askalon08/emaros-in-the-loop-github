import json, sys, os
from pypylon import pylon
from extras.KalmanFilter import Kalman2D
import cv2.aruco as aruco
import numpy as np
import extras.settings as settings, extras.tools as tools
PATH = os.path.join(os.path.dirname(__file__), "extras/intrinsics.npz")

"""
spezialisierte Version von aruco_auto.py für Unity
Kommunikation läuft über stdout/stdin, pro Nachricht eine Zeile

Kommunikationsprotokoll:
Python -> Unity (stdout):
    init                                            Kamera initialisiert, wartet auf "ready"
    roboter                                         Board ist vermessen, Unity soll weiß anzeigen, Roboter hinstellen, wartet auf "ready"
    fps <wert>                                      FPS der aktuellen Kamera
    mm_per_px <wert>                                Größe eines Pixels auf dem Boden in mm, wird in dem Setup berechnet
    setup                                           Setup fertig, bis hierhin waren alle Daten einmalig

    {"boden": [x, y],           vorhergesagte Bodenposition (Weltebene, ohne Beamer-Verzerrung)
    "boden_roh": [x, y]         echte Bodenposition (Weltebene, ohne Beamer-Verzerrung)
    "beamer": [x, y],           Beamerpixel oben auf dem Marker (um den Roboter mit dem Beamer zu treffen), vorhergesagt
    "beamer_roh": [x, y],       wie beamer, aber aus der aktuellen Messung ohne Kalman-Vorhersage
    "yaw": grad}                Oberseite des Markers: 0° = oben, 90° = rechts, etc.
    alles andere                Log (auch einmalige Werte wie aruco_id), wird in Unity angezeigt

Unity -> Python (stdin):
    ready           1. nach "init": das Board (hintergründe/kalibriermuster.png) wird angezeigt und die Fläche ist frei, Setup darf starten
                    2. nach "roboter": weißes Bild wird angezeigt und der Roboter steht im Feld

Startparameter (optional, aus den Unity-Settings), überschreiben die Standardwerte in PARAMETER:
    python aruco_unity.py process_noise=0.001 sensor_noise=10 frames=8 robot_height=106 marker_width=72
"""
# TODO Settings aus Unity übernehmen können, z.b Roboterhöhe in Settings.py übertragen...

PARAMETER = {
    "process_noise": 0.001,                         # Kalman
    "sensor_noise": 10.0,                           # Kalman
    "frames": 8,                                    # Kalman: so viele Kamera-Frames wird vorausgesagt
    "robot_height": float(settings.ROBOT_HEIGHT),   # mm, Höhe des Markers über dem Boden
    "marker_width": float(settings.MARKER_WIDTH),   # mm, Breite des Markers (schwarzer Rand)
}
for arg in sys.argv[1:]:
    name, wert = arg.split("=", 1)
    PARAMETER[name] = type(PARAMETER[name])(wert)   # gleicher Typ wie der Standardwert

class Aruco_Tracker:
    def __init__(self):
        self.camera = tools.setup_camera()
        self.FPS = self.camera.ResultingFrameRate.Value
        self.dictionary, self.parameters, self.detector = tools.setup_detector(dictionary=aruco.DICT_4X4_50)
        self.kalman = Kalman2D(PARAMETER["process_noise"], PARAMETER["sensor_noise"], 960, 540)
        self.modell = None
        self.frame = []
        self.punkte = []

    def track(self):
        roiSize = 100

        # define region of interest
        if self.punkte:
            x_min, y_min = np.min(self.punkte, axis=0)
            x_max, y_max = np.max(self.punkte, axis=0)
            y1 = int(max(y_min - roiSize, 0))
            y2 = int(min(y_max + roiSize, settings.HEIGHT))
            x1 = int(max(x_min - roiSize, 0))
            x2 = int(min(x_max + roiSize, settings.WIDTH))
            roi = self.frame[y1:y2, x1:x2]
        else :
            y1, x1 = 0, 0
            roi = self.frame
        corners, ids, _ = self.detector.detectMarkers(roi)
        self.punkte.clear()

        if ids is not None: # marker detected
            for marker_corners, marker_id in zip(corners, ids.flatten()):
                if marker_id == self.aruco_id:
                    corners_reshaped = marker_corners[0] + [x1,y1]
                    welt_ecken = self.modell.bild_zu_welt(corners_reshaped, PARAMETER["robot_height"])
                    boden = welt_ecken.mean(axis=0) # Koordinaten auf Z=0
                    self.kalman.get_filtered_value(boden[0], boden[1])
                    boden_next = self.kalman.predict_next(frames=PARAMETER["frames"])
                    beamer_next = self.modell.welt_zu_beamer(boden_next, PARAMETER["robot_height"])[0] # Beamerpixel oben auf dem Marker
                    beamer_roh = self.modell.welt_zu_beamer(boden, PARAMETER["robot_height"])[0]

                    oben = (welt_ecken[0] + welt_ecken[1]) - (welt_ecken[2] + welt_ecken[3])
                    yaw = np.degrees(np.arctan2(oben[0], -oben[1])) % 360

                    print(json.dumps({"boden": [float(v) for v in boden_next],
                                      "boden_roh": [float(v) for v in boden],
                                      "beamer": beamer_next.tolist(),
                                      "beamer_roh": beamer_roh.tolist(),
                                      "yaw": float(yaw)}), flush=True)
                    self.punkte.append(corners_reshaped.mean(axis=0))

    # Camera update
    def capture(self):
        if self.camera.IsGrabbing():
            grabResult = self.camera.RetrieveResult(5000, pylon.TimeoutHandling_ThrowException)
            if not grabResult.GrabSucceeded():
                grabResult.Release()
                return
            self.frame = grabResult.Array
            grabResult.Release()
        else:
            print("Camera is not Grabbing")

    def setup(self):
        beamer = tools.beamer_korrektur() # muss zum Bild passen, das Unity zeigt (hintergründe/kalibriermuster.png)
        sys.stdin.readline() # wartet auf "ready": Unity zeigt das Board und die Fläche ist frei
        print(f"Starte adaptive Threshold ermittlung")
        ################################# Phase 1: adaptive Threshold
        param_tuner = tools.param_tuner(beamer.board_dict, used_ids=beamer.ids, tests=10)
        while not param_tuner.fertig():
            self.capture()
            param_tuner.calc_frame(self.frame)
        self.parameters.adaptiveThreshConstant = param_tuner.set_adaptive_thresh()
        self.detector.setDetectorParameters(self.parameters)
        beamer.board_detector.setDetectorParameters(self.parameters)
        print(f"Starte Board Messung")
        ################################# Phase 2: Board vermessen
        while not beamer.fertig():
            self.capture()
            beamer.calc_frame(self.frame)
        ################################ Phase 3: Modell Generierung
        self.modell = tools.vera_modell(beamer.objekt_pts, beamer.bild_pts, PATH, Beamer=False)
        if self.modell.fehler > 3:
            print(f"WARNUNG: Reprojektionsfehler = {self.modell.fehler:.2f} > 3 Pixel")
        ################################ Phase 4: Beamerkorrektur
        beamer_polynom_x, beamer_polynom_y = beamer.polynom(self.modell)
        self.modell.beamer_polynom_x = beamer_polynom_x
        self.modell.beamer_polynom_y = beamer_polynom_y
        with np.load(PATH) as datei:
            daten = dict(datei)
        daten["beamer_polynom_x"] = beamer_polynom_x
        daten["beamer_polynom_y"] = beamer_polynom_y
        np.savez(PATH, **daten)
        ################################ Phase 5: Roboter erkennen
        print("roboter", flush=True)
        sys.stdin.readline() # wartet auf "ready": Unity zeigt weiß und der Roboter steht im Feld
        identifier = tools.aruco_identifier(frames=int(self.FPS * 5))
        while not identifier.fertig():
            self.capture()
            corners, ids, _ = self.detector.detectMarkers(self.frame)
            if ids is not None:
                identifier.add_marker(corners, ids)
        self.aruco_id = identifier.roboter_id()
        print(f"Roboter Aruco ID ist: {self.aruco_id}")
        self.mm_per_px = self.modell.set_scale(identifier.get_median(self.aruco_id), PARAMETER["marker_width"], PARAMETER["robot_height"])
        #print(f"MM_PER_PX berechnet: {self.mm_per_px:.2f}, gemessen: {settings.MM_PER_PX:.2f}") #DEBUG
        if (abs(self.mm_per_px / settings.MM_PER_PX - 1) > 0.05):
            print(f"WARNING: Differenz zwischen berechneter und gemessener Pixelgröße {self.mm_per_px - settings.MM_PER_PX}. Maße sollten überprüft werden")
        print(f"Kamerahöhe berechnet: {(abs(self.modell.camera_pos[2]) * self.mm_per_px):.2f} mm, gemessen {settings.CAMERA_HEIGHT} mm") #DEBUG
        # print(f"Projektionsgröße berechnet: Breite {(self.mm_per_px * settings.WIDTH):.2f}mm, Höhe {(self.mm_per_px * settings.HEIGHT):.2f}mm, gemessen: Breite {settings.PROJ_WIDTH_MIDDLE}mm, Höhe {settings.PROJ_HEIGHT_MIDDLE}") #DEBUG
        self.camera.ExposureTime.SetValue(settings.EXPOSURE_TIME_FAST)
        self.camera.Gain.Value = settings.GAIN_FAST
        self.FPS = self.camera.ResultingFrameRate.Value
        print(f"fps {self.FPS}", flush=True)
        print(f"mm_per_px {self.mm_per_px}", flush=True) #wichitg
        print("setup", flush=True)

def main(args=None):
    arucoTracker = None
    try:
        print(f"Parameter: {PARAMETER}")
        arucoTracker = Aruco_Tracker()
        print("init", flush=True)
        arucoTracker.setup() # interner loop
        while True: # main loop
            arucoTracker.capture()
            arucoTracker.track()
    finally:
        if arucoTracker is not None:
            tools.shutdown_camera(arucoTracker.camera)

if __name__ == '__main__':
    main()
