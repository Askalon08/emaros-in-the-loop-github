import numpy as np
import extras.settings as settings
import cv2
import cv2.aruco as aruco
from pypylon import pylon

def setup_camera(exposure_time=settings.EXPOSURE_TIME_STABLE, gain=settings.GAIN_STABLE, pixel_format=settings.PIXELFORMAT):
    """
    Basler-Kamera öffnen, mit den Werten aus settings.py einstellen und das
    Grabbing starten. Gibt die Kamerainstanz zurück.

    exposure_time: settings.EXPOSURE_TIME_STABLE | settings.EXPOSURE_TIME_FAST\n
    gain: settings.GAIN_STABLE | settings.GAIN_FAST
    """
    camera = pylon.InstantCamera(pylon.TlFactory.GetInstance().CreateFirstDevice())
    camera.Open()
    camera.PixelFormat.Value = pixel_format
    camera.Height.Value = settings.HEIGHT
    camera.Width.Value = settings.WIDTH
    camera.OffsetX.Value = settings.OFFSETX
    camera.OffsetY.Value = settings.OFFSETY
    camera.ExposureTime.SetValue(exposure_time)
    camera.Gain.Value = gain
    camera.StartGrabbing(pylon.GrabStrategy_LatestImageOnly)
    return camera

def shutdown_camera(camera):
    camera.StopGrabbing()
    camera.OffsetX.Value = 0
    camera.OffsetY.Value = 0
    camera.Height.Value = camera.Height.GetMax()
    camera.Width.Value = camera.Width.GetMax()
    camera.Close()

def setup_detector(dictionary= aruco.DICT_4X4_50):
    dict = aruco.getPredefinedDictionary(dictionary)
    parameters = aruco.DetectorParameters()
    parameters.polygonalApproxAccuracyRate = 0.05
    parameters.cornerRefinementMethod = aruco.CORNER_REFINE_SUBPIX
    detector = aruco.ArucoDetector(dict, parameters)
    detector.setDetectorParameters(parameters)
    return dict, parameters, detector

def polynom_terme(pts, grad=3):
    """Terme eines Polynoms in x und y, Grad 3 als Standard, Grad 4 (und 5) optional"""
    pts = np.asarray(pts, dtype=np.float64).reshape(-1, 2)
    x, y = pts[:, 0] / settings.WIDTH, pts[:, 1] / settings.HEIGHT #x,y normalisieren
    terme = [np.ones(len(x)), x, y,  x*x, x*y, y*y,  x*x*x, x*x*y, x*y*y, y*y*y]
    if grad >= 4:
        terme += [x**4, x**3*y, x*x*y*y, x*y**3, y**4]
    if grad >= 5: # TEMP Grad 5
        terme += [x**5, x**4*y, x**3*y*y, x*x*y**3, x*y**4, y**5]
    return np.column_stack(terme)

class beamer_korrektur:
    def __init__(self, layouts=((33, 19, 60),), aufnahmen=20):
        self.layouts = layouts
        self.aufnahmen = aufnahmen
        self.board_dict = aruco.getPredefinedDictionary(aruco.DICT_5X5_1000)
        self.beamer_pts = []
        self.objekt_pts = []
        self.bild_pts = []
        self.welt_pts = []
        self.board_nr = 0
        self.board_laden()

    def board_laden(self):
        spalten, zeilen, feld = self.layouts[self.board_nr]
        board = aruco.CharucoBoard((spalten, zeilen), float(feld), float(feld) * 0.75, self.board_dict)
        charuco_parameter = aruco.CharucoParameters()
        charuco_parameter.minMarkers = 1
        self.board_detector = aruco.CharucoDetector(board, charuco_parameter)
        self.ids = board.getIds().flatten().tolist()
        breite, höhe = spalten * feld, zeilen * feld
        links, oben = (settings.WIDTH - breite) // 2, (settings.HEIGHT - höhe) // 2
        self.soll = board.getChessboardCorners()[:, :2] + np.array([links, oben], dtype=np.float32)

        bild = board.generateImage((breite, höhe), marginSize=0, borderBits=1)
        self.screen = np.ones((settings.HEIGHT, settings.WIDTH, 3), np.uint8) * 255
        x1, y1 = max(0, links), max(0, oben)
        x2, y2 = min(settings.WIDTH, links + breite), min(settings.HEIGHT, oben + höhe)
        bild_x1, bild_y1 = max(0, -links), max(0, -oben)
        bild_x2, bild_y2 = bild_x1 + (x2 - x1), bild_y1 + (y2 - y1)
        self.screen[y1:y2, x1:x2] = cv2.cvtColor(bild[bild_y1:bild_y2, bild_x1:bild_x2], cv2.COLOR_GRAY2BGR)
        self.gesammelt = {}
        self.treffer = 0

    def calc_frame(self, frame):
        ecken, ids, _, _ = self.board_detector.detectBoard(frame)
        if ids is None:
            return False
        self.treffer += 1
        for punkt, id in zip(ecken.reshape(-1, 2), ids.flatten()):
            self.gesammelt.setdefault(int(id), []).append(punkt)
        if self.treffer < self.aufnahmen:
            return False

        for id, punkte in self.gesammelt.items():
            self.bild_pts.append(np.median(punkte, axis=0).astype(np.float32))
            self.beamer_pts.append(self.soll[id])
            self.objekt_pts.append([self.soll[id][0], self.soll[id][1], 0.0])
        spalten, zeilen, _ = self.layouts[self.board_nr]
        anteil = len(self.gesammelt) / (len(self.soll) - 4) * 100 # 4 Punkte können aus "technischen" Gründen nie erkannt werdenS
        print(f"Board {spalten}x{zeilen}: {anteil:.1f} % der Ecken erkannt")
        if anteil < 90:
            print(f"WARNUNG: erkannte Ecken = {anteil:.1f} % < 90 %, Kalibrierung könnte ungenau sein")
        self.board_nr += 1
        if self.fertig():
            return False
        self.board_laden()
        return True

    def fertig(self):
        return self.board_nr >= len(self.layouts)

    def polynom(self, modell, grad=3):
        self.welt_pts = modell.bild_zu_welt(self.bild_pts, 0.0)
        terme = polynom_terme(self.welt_pts, grad)
        beamer_pts = np.array(self.beamer_pts, dtype=np.float64)
        beamer_polynom_x = np.linalg.lstsq(terme, beamer_pts[:, 0], rcond=None)[0]
        beamer_polynom_y = np.linalg.lstsq(terme, beamer_pts[:, 1], rcond=None)[0]
        return beamer_polynom_x, beamer_polynom_y

class param_tuner:
    """
    ermittelt die optimalen Parameter (aktuell nur adative Threshold) für Aruco-Erkennung
    """
    def __init__(self, dictionary, used_ids=(), thresh_range=range(8,36), tests=10):
        self.aruco_ids = set(used_ids)
        self.thresh_range = np.array(thresh_range)
        self.tests = tests
        self.unbekannte_ids = 1
        self.toleranz = 0.2
        self.zähler = np.zeros((3, len(self.thresh_range))) # Proben, Treffer, Nieten
        self.best_thresh = None
        self.i = 0
        self.parameters = aruco.DetectorParameters()
        self.parameters.polygonalApproxAccuracyRate = 0.05
        self.parameters.cornerRefinementMethod = aruco.CORNER_REFINE_SUBPIX
        self.detector = aruco.ArucoDetector(dictionary, self.parameters)
        #self.detector.detectMarkers(np.full((64,64), 200, np.uint8)) # setup Zeit für Detector

    def calc_frame(self, frame):
        if frame is None:
            return
        k = self.i % len(self.thresh_range)
        self.i += 1
        self.parameters.adaptiveThreshConstant = int(self.thresh_range[k])
        self.detector.setDetectorParameters(self.parameters)
        _, ids, _ = self.detector.detectMarkers(frame)
        if ids is None:
            gefunden = set()
        else:
            gefunden = {int(i) for i in ids.flatten()}
        self.zähler[:,k] += (1, len(gefunden & self.aruco_ids), max(0, len(gefunden - self.aruco_ids) - self.unbekannte_ids))

    def fertig(self):
        return self.zähler[0].min() >= self.tests

    def set_adaptive_thresh(self):
        proben = np.maximum(self.zähler[0], 1)
        score = self.zähler[1] / (proben * max(len(self.aruco_ids), 1)) - 0.5 * self.zähler[2] / proben
        gut = score >= score.max() - self.toleranz
        änderungen = np.diff(np.r_[0, gut.astype(int), 0])
        start = np.flatnonzero(änderungen == 1)
        ende = np.flatnonzero(änderungen == -1)
        länge = ende - start
        beste = länge.argmax()
        self.best_thresh = int(self.thresh_range[start[beste] + länge[beste] // 2])
        print(f"Paramtuner: adaptiveThreshConstant = {self.best_thresh}")
        return self.best_thresh

class aruco_identifier:
    """
    Sammelt erkannte Marker über mehrere Frames und wertet sie aus.\n
    frames: Anzahl der Frames, über die gesammelt werden sollen\n
    markers: id -> Liste der Eckenarrays (4,2), ein Eintrag pro Frame
    """
    def __init__(self, frames=500):
        self.markers = {}
        self.frames = frames
        self.zähler = 0

    def add_marker(self, corners, marker_ids):
        self.zähler += 1
        if marker_ids is None:
            return
        for ecken, id in zip(corners, marker_ids.flatten()):
            self.markers.setdefault(int(id), []).append(ecken[0])

    def fertig(self):
        return self.zähler >= self.frames

    def get_median(self, id):
        return np.median(self.markers[id], axis=0).astype(np.float32)

    def roboter_id(self):
        if not self.markers:
            raise ValueError("Kein Robotermarker erkannt, steht der Roboter auf der Projektionsfläche?")
        return max(self.markers, key=lambda id: len(self.markers[id]))

class vera_modell:
    """
    object_pts: wo befindet sich das Objekt in der Realen Welt, also in der Weltebene (beim projizieren hat man konkrete Koordinaten)
    bild_pts: wo befindet sich das Objektes in dem Kamerabild
    datei: Pfad zu der intrinsics.npz, zwinged erforderlich
    flags: Flags für die Opencv-Methode solvePNP(), für Flags Opencv docs überprüfen 
    Beamer: boolean, ob die Verzeichnung des Beamers korrigiert werden soll. Bei True werden die Werte aus intrinsics.npz benötigt, falls nicht vorhanden Beamerkalibrierung durchführen 

    Modell des kompletten Aufbaus. Hält Intrinsics, Kamerapose und die Lage des Beamers und rechnet den ganzen Weg durch:
        Kamerabild -> Weltebene -> Beamerpixel
                        bzw.
          bild_zu_welt() -> welt_zu_beamer()
                     oder direkt 
                  bild_zu_beamer()
    
    Weltebene sind die Realworld-koordinaten, also in dem Fall die Projektionsfläche. Dadurch bekommt man Konkrete Grenzen und Koordinatensystem, die Fläche ist genau dass, wo Licht vom Beamer drauffällt.
    Kamerabild sind die Pixelkoordinaten aus Sicht der Kamera, die aus Vogelperspektive auf die Weltebene guckt.   
    Beamerpixel sind die Koordinaten des Beamers, also die ursprünglichen Koordinaten der Weltebene.
    
    Punkte in unterschiedlichen höhe-Ebenen erreicht man über den Parameter höhe_mm. Die Projektionsfläche hat die höhe z=0, der Roboter hat die Höhe z=settings.ROBOT_HEIGHT 

    Es werden zwei Ansätze umgesetzt, um die Beamerpixel zu bestimmen:
        1. Parallaxe - Die eigentliche Projektionbestimmung. Ein Punkt auf höhe_mm liegt vom Nadir aus gesehen weiter außen als sein Fußpunkt am Boden(höhe 0).
        2. Verzeichnung - zusätzliche Korrektur, um den intrinsischen fehler des Beamers zu minimieren (auf Höhe 0 gemessen).

    Die benötigten Werte kommen aus intrinsics.npz und werden in Kalibrierung.py ermittelt.
    """
    def __init__(self, object_pts, bild_pts, path, flags=cv2.SOLVEPNP_IPPE, Beamer=True):
        data = np.load(path)
        if not {"camera_matrix", "distortion"} <= set(data.files):
            raise KeyError(f"{path} unvollständig, es fehlen: die Kamera intrinsics ('i' in kalibirierung.py)")
        self.camera_matrix = data["camera_matrix"]
        self.distortion = data["distortion"]
        self.mm_per_px = settings.MM_PER_PX # Referenzwert bis set_scale gerufen wird
        object_pts = np.asarray(object_pts, dtype=np.float32)
        undistorted = self.undistort(bild_pts)
        _, rot_vec, trans_vec = cv2.solvePnP(object_pts, undistorted, self.camera_matrix, None, flags=flags)
        rot_vec, trans_vec = cv2.solvePnPRefineLM(object_pts, undistorted, self.camera_matrix, None, rot_vec, trans_vec)
        self.rot_mat, _ = cv2.Rodrigues(rot_vec)
        self.trans_vec = trans_vec.reshape(3)
        self.camera_pos = -self.rot_mat.T @ self.trans_vec

        proj, _ = cv2.projectPoints(object_pts, rot_vec, trans_vec, self.camera_matrix, None)
        self.fehler = np.linalg.norm(proj.reshape(-1, 2) - undistorted, axis=1).mean()

        if Beamer == True:
            if not {"beamer_polynom_x", "beamer_polynom_y"} <= set(data.files):
                raise KeyError(f"{path} unvollständig, es fehlen: die Beamer intrinsics ('b' in kalibirierung.py)")
            beamer_polynom_x, beamer_polynom_y = data["beamer_polynom_x"], data["beamer_polynom_y"]
        else: #neutrale Werte: das Polynom gibt den Punkt unveraendert zurueck
            beamer_polynom_x = np.array([0, settings.WIDTH, 0, 0, 0, 0, 0, 0, 0, 0], dtype=np.float64)
            beamer_polynom_y = np.array([0, 0, settings.HEIGHT, 0, 0, 0, 0, 0, 0, 0], dtype=np.float64)
        # Lage des Beamers, reltiv zur Kamera
        self.beamer_höhe = float(settings.BEAMER_HEIGHT)
        self.beamer_zu_kamera = np.array([settings.BEAMER_TO_CAMERA_X, settings.BEAMER_TO_CAMERA_Y], dtype=np.float64)
        # Beamerverzeichnung
        self.beamer_polynom_x = np.asarray(beamer_polynom_x, dtype=np.float64)
        self.beamer_polynom_y = np.asarray(beamer_polynom_y, dtype=np.float64)

    def undistort(self, pts):
        """Linsenverzeichnung aus bildpunkten entfernen."""
        pts = np.asarray(pts, dtype=np.float32).reshape(-1, 1, 2)
        return cv2.undistortPoints(pts, self.camera_matrix, self.distortion, P=self.camera_matrix).reshape(-1, 2)

    def set_scale(self, marker_pts, marker_mm=settings.MARKER_WIDTH, höhe_mm=settings.ROBOT_HEIGHT):
        """mm_per_px aus einem Marker bekannter Kantenlänge bestimmen."""
        halb = marker_mm / 2.0
        obj = np.array([[-halb,halb,0], [halb,halb,0], [halb,-halb,0], [-halb,-halb,0]], dtype=np.float32)
        _, _, trans_vec = cv2.solvePnP(obj, self.undistort(marker_pts), self.camera_matrix, None, flags=cv2.SOLVEPNP_IPPE_SQUARE)
        abstand_mm = abs(float(self.rot_mat[:,2] @ trans_vec.reshape(3)))
        self.mm_per_px = (abstand_mm + höhe_mm) / abs(self.camera_pos[2])
        return self.mm_per_px

    ############################## Projektionen ##############################
    def bild_zu_welt(self, pts, höhe_mm=0.0):
        """
        Bildpunkte -> Weltpunkte (auf Ebene der gegebenen Höhe) 
        Die Homographie beschreibt die um höhe_mm entlang der z-Achse verschobene Ebene,
        das Vorzeichen kommt aus der Lage der Kamera über der Fläche.
        """
        höhe = (höhe_mm / self.mm_per_px) * np.sign(self.camera_pos[2])
        homographie = self.camera_matrix @ np.column_stack([self.rot_mat[:,0], self.rot_mat[:,1], höhe * self.rot_mat[:,2] + self.trans_vec])
        undistorted = self.undistort(pts).reshape(-1, 1, 2)
        return cv2.perspectiveTransform(undistorted, np.linalg.inv(homographie)).reshape(-1, 2)

    def welt_zu_beamer(self, pts, höhe_mm=0.0):
        """
        Weltpunkte auf der gegebener Höhe -> Beamerpixel
        an denen gezeichnet werden muss, damit das Licht oben auf dem Marker landet.
        """
        pts = np.asarray(pts, dtype=np.float64).reshape(-1, 2)
        nadir = self.camera_pos[:2] + self.beamer_zu_kamera / self.mm_per_px
        k = self.beamer_höhe / (self.beamer_höhe - höhe_mm)
        ziel = nadir + (pts - nadir) * k
        grad = {10: 3, 15: 4, 21: 5}[len(self.beamer_polynom_x)] # Grad aus der Anzahl der Terme, 21 = TEMP Grad 5
        terme = polynom_terme(ziel, grad)
        x = terme @ self.beamer_polynom_x
        y = terme @ self.beamer_polynom_y
        return np.column_stack((x, y))

    def bild_zu_beamer(self, pts, höhe_mm=0.0):
        """Kompletter Weg: Kamerabild -> Weltpunkte -> Beamerpixel."""
        return self.welt_zu_beamer(self.bild_zu_welt(pts, höhe_mm), höhe_mm)