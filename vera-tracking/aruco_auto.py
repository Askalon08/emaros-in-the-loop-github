import cv2, os
from pypylon import pylon
from extras.KalmanFilter import Kalman2D
import cv2.aruco as aruco
import numpy as np
import extras.settings as settings, extras.tools as tools

PATH = os.path.join(os.path.dirname(__file__), "extras/intrinsics.npz")
WHITESCREEN = np.ones((settings.HEIGHT, settings.WIDTH, 3), np.uint8) * 255
POLYNOM_GRAD = 4

class Aruco_Tracker:
    def __init__(self):
        self.camera = tools.setup_camera()
        self.FPS = self.camera.ResultingFrameRate.Value
        self.dictionary, self.parameters, self.detector = tools.setup_detector(dictionary=aruco.DICT_4X4_50)
        self.kalman = [Kalman2D(0.001,10,960,540) for _ in range(4)]
        self.modell = None
        self.screen = WHITESCREEN.copy()
        self.debug_screen = None
        self.frame = []
        self.punkte = []

    def init_screen(self, debug=False):
        cv2.namedWindow("Screen", cv2.WND_PROP_FULLSCREEN)
        cv2.pollKey()
        cv2.moveWindow('Screen', 6000, 0)
        cv2.pollKey()
        cv2.setWindowProperty('Screen', cv2.WND_PROP_FULLSCREEN, cv2.WINDOW_FULLSCREEN)
        cv2.pollKey()
        cv2.imshow("Screen", self.screen)
        cv2.pollKey()
        if debug == True:
            cv2.namedWindow("Debug", cv2.WINDOW_NORMAL)
            self.debug_screen = WHITESCREEN.copy()
            cv2.imshow('Debug', self.debug_screen)
            cv2.pollKey()
        cv2.pollKey()


    def track(self):
        roiSize = 100 
        self.screen = WHITESCREEN.copy()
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

        if self.debug_screen is not None:
            self.debug_screen = roi
        corners, ids, _ = self.detector.detectMarkers(roi)
        self.punkte.clear()
    
        # marker detected
        if ids is not None:
            for marker_corners, marker_id in zip(corners, ids.flatten()):
                if marker_id == self.aruco_id:

                    corners_reshaped = marker_corners[0] + [x1,y1]
                    boden_roh = self.modell.bild_zu_welt(corners_reshaped, settings.ROBOT_HEIGHT)   # Weltkoordinaten des Markers (Kamera-parllaxe korrigiert)

                    boden = self.modell.welt_zu_beamer(boden_roh, 0.0)                              # Beamerkoordinaten (+ Korrekturpolynom) für Bodenpunkt
                    oben = self.modell.welt_zu_beamer(boden_roh, settings.ROBOT_HEIGHT)             # Beamerkoordinaten (+ Korrekturpolynom) für Markerhöhe

                    # Kalman
                    #corners_proj = self.modell.bild_zu_beamer(corners_reshaped, settings.ROBOT_HEIGHT)
                    #corners_smooth = np.array([self.kalman[i].get_filtered_value(corners_proj[i][0], corners_proj[i][1]) for i in range(4)], dtype=np.float32)
                    #corners_next = np.array([self.kalman[i].predict_next(frames=8) for i in range(4)], dtype=np.float32)
                    
                    cv2.circle(self.screen, tuple(np.round(boden.mean(axis=0)).astype(int)), 0, (0,0,255), 2) # rot auf höhe des Bodens
                    cv2.circle(self.screen, tuple(np.round(oben.mean(axis=0)).astype(int)), 0, (0,255,0), 2) # grün auf höhe des Markers
                    
                    #cv2.circle(self.screen, tuple(np.round(corners_smooth.mean(axis=0)).astype(int)), 1, (0,0,255), 3)
                    # cv2.polylines(self.screen, [corners_smooth.astype(np.int32).reshape(-1,1,2)], True, (0,0,255), 1)
                    #cv2.circle(self.screen, tuple(np.round(corners_next.mean(axis=0)).astype(int)), 3, (0,255,0), 3)
                    # cv2.line(self.screen, (settings.WIDTH//2, 0), (settings.WIDTH//2, settings.HEIGHT), (0, 0, 255), 1)
                    # cv2.line(self.screen, (0, settings.HEIGHT//2), (settings.WIDTH, settings.HEIGHT//2), (0, 0, 255), 1)
                    # cv2.polylines(self.screen, [corners_next.astype(np.int32).reshape(-1,1,2)], True, (0,255,0), 1)
                    self.punkte.append(corners_reshaped.mean(axis=0))
                # else:
                #     print(f"DEBUG: Falschen Marker erkannt mit ID {marker_id}")

    # screen update
    def update(self):
        cv2.imshow("Screen", self.screen) # Projektionsfläche
        if self.debug_screen is not None:
            cv2.imshow('Debug', self.debug_screen) # Kameraansicht
        return cv2.waitKey(1)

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
        self.init_screen()
        cv2.putText(self.screen, "Projektionsfläche freiräumen", (650, 160) , cv2.FONT_HERSHEY_SIMPLEX, 1, (0,0,0), 2)
        print("Projektionsfläche freiräumen")
        cv2.imshow("Screen", self.screen)
        cv2.waitKey(1000)
        beamer = tools.beamer_korrektur()
        cv2.imshow("Screen", beamer.screen)
        cv2.waitKey(500)
        ################################# Phase 1: adaptive Threshold
        param_tuner = tools.param_tuner(beamer.board_dict, used_ids=beamer.ids, tests=10)
        while not param_tuner.fertig():
            if cv2.pollKey() == 27:
                exit()
            self.capture()
            param_tuner.calc_frame(self.frame)
        self.parameters.adaptiveThreshConstant = param_tuner.set_adaptive_thresh()
        self.detector.setDetectorParameters(self.parameters)
        beamer.board_detector.setDetectorParameters(self.parameters)
        ################################# Phase 2: Board vermessen
        while not beamer.fertig():
            if cv2.pollKey() == 27:
                exit()
            self.capture()
            if beamer.calc_frame(self.frame):
                cv2.imshow("Screen", beamer.screen)
                cv2.waitKey(500)
        ################################ Phase 3: Modell Generierung
        self.modell = tools.vera_modell(beamer.objekt_pts, beamer.bild_pts, PATH ,Beamer=False)
        if self.modell.fehler > 3:
            print(f"WARNUNG: Reprojektionsfehler = {self.modell.fehler:.2f} > 3 Pixel")
        ################################ Phase 4: Beamerkorrektur
        beamer_polynom_x, beamer_polynom_y = beamer.polynom(self.modell, POLYNOM_GRAD)
        self.modell.beamer_polynom_x = beamer_polynom_x
        self.modell.beamer_polynom_y = beamer_polynom_y

        ################################ Phase 5: Roboter erkennen
        self.screen = WHITESCREEN.copy()
        cv2.putText(self.screen, "Roboter in die Mitte der Projektion stellen", (650, 160) , cv2.FONT_HERSHEY_SIMPLEX, 1, (0,0,0), 2)
        cv2.imshow("Screen", self.screen)
        print("Roboter in die Mitte der Projektion stellen")
        cv2.waitKey(5000)
        identifier = tools.aruco_identifier(frames=int(self.FPS * 2))
        while not identifier.fertig():
            if cv2.pollKey() == 27:
                exit()
            self.capture()
            corners, ids, _ = self.detector.detectMarkers(self.frame)
            if ids is not None:
                identifier.add_marker(corners, ids)
        self.aruco_id = identifier.roboter_id()
        print(f"Roboter Aruco ID ist: {self.aruco_id}")
        self.mm_per_px = self.modell.set_scale(identifier.get_median(self.aruco_id))
        if (abs(self.mm_per_px / settings.MM_PER_PX - 1) > 0.05):
            print(f"WARNING: Differenz zwischen berechneter und gemessener Pixelgröße {self.mm_per_px - settings.MM_PER_PX}. Maße sollten überprüft werden")

        self.screen = WHITESCREEN.copy()
        self.camera.ExposureTime.SetValue(settings.EXPOSURE_TIME_FAST)
        self.camera.Gain.Value = settings.GAIN_FAST
        self.FPS = self.camera.ResultingFrameRate.Value
        cv2.destroyAllWindows()
        cv2.waitKey(50)

    def pause(self):
        while cv2.pollKey() != 98:
            pass

def main(args=None):
    try:
        arucoTracker = Aruco_Tracker()
        arucoTracker.setup() # interner loop
        arucoTracker.init_screen()
        while True: # main loop
            arucoTracker.capture()
            arucoTracker.track()
            k = arucoTracker.update()
            if  k == 27:
                break
            elif k == 98:
                arucoTracker.pause()
    finally:
        tools.shutdown_camera(arucoTracker.camera)
        cv2.destroyAllWindows()

if __name__ == '__main__':
    main()
