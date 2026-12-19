import os
import cv2, numpy as np, cv2.aruco as aruco
from pypylon import pylon
import settings, tools

"""
Kalibrierskript. Beim Start wird zwischen zwei Verfahren gewählt:

'k' intrinsisch Kamera (Kamera + Objektiv)
    1. Schachbrett nehmen
    2. Skript starten und alle paar Sekunden Foto aufnehmen lassen (automatisch alle ~10 sek)
        -> für die Fotos das Schachbrett in möglichst verschiedensten Blickwinkeln halten
    3. nach ausreichend Aufnahmen (~10-15 Stück) mit 's' speichern, mit 'Esc' abbrechen

'b' intrinsisch Beamer (Verzeichnung der Projektion), setzt 'k' voraus
    1. Fläche freiräumen, mit 'enter' bestätigen -> ChArUco-Board wird projiziert und vermessen, daraus Kameramodell (extrinsics) und Verzeichnung
    2. Roboter in die Mitte der Projektion stellen, mit 'enter' bestätigen -> Maßstab wird bestimmt
    3. Verzeichnungsfeld wird projiziert, und wenn gewünscht abgespeichert
    NOTE es gibt nur die Bodenebene (z=0), damit sind echte Intrinsics nicht bestimmbar. Ermittelt wird ein Verzeichnungsmodell,
    mit dem der Fehler versucht wird zu minimieren

Beide Verfahren schreiben in dieselbe Datei (intrinsics.npz), vorhandene Werte
bleiben dabei erhalten. Die Maße für settings.py werden zusätzlich ausgegeben.
"""
DATEI = os.path.join(os.path.dirname(os.path.abspath(__file__)), "intrinsics.npz") # Pfad zur intrinsics Datei
CHECKERBOARD = (6, 9) # innere Ecken des Brettes
cv2.namedWindow("Screen", cv2.WND_PROP_FULLSCREEN)
cv2.moveWindow('Screen', 6000, 0)
cv2.pollKey()
cv2.setWindowProperty('Screen', cv2.WND_PROP_FULLSCREEN, cv2.WINDOW_FULLSCREEN)


def capture():
    if camera.IsGrabbing():
        grabResult = camera.RetrieveResult(5000, pylon.TimeoutHandling_ThrowException)
        if not grabResult.GrabSucceeded():
            grabResult.Release()
            return
        frame = grabResult.Array
        grabResult.Release()
        return frame

def speichern(**werte):
    """
    Ergänzt intrinsics.npz um die übergebenen Werte. Was schon in der Datei steht, bleibt erhalten.

    **werte sind dabei die zu speichernden Werte in einem dict verpackt
    """
    alt = {}
    if os.path.exists(DATEI):
        with np.load(DATEI) as data: #schließt Datei automatisch wieder
            for name in data.files:
                alt[name] = data[name]
    alt.update(werte) # neuen Werte werden mit vorhanden Einträgen zusammengeführt
    np.savez(DATEI, **alt)
    print(f"in {DATEI} gespeichert: {', '.join(werte)}")

try:
    camera = tools.setup_camera()
    dictionary = aruco.getPredefinedDictionary(aruco.DICT_4X4_50)
    parameters = aruco.DetectorParameters()
    parameters.polygonalApproxAccuracyRate = 0.05
    parameters.cornerRefinementMethod = aruco.CORNER_REFINE_SUBPIX
    detector = aruco.ArucoDetector(dictionary, parameters)
    FPS = camera.ResultingFrameRate.Value

    print("press key for method: 'k'=intrinsisch Kamera; 'b'=intrinsisch Beamer")
    m = 0
    while True:
        k = cv2.waitKey(1)
        if k == 107:
            print("intrinsische Kalibrierung der Kamera, 'enter' zum Bestätigen, 'esc' zum beenden")
            m = k
        elif k == 98:
            print("intrinsische Kalibrierung des Beamers, 'enter' zum Bestätigen, 'esc' zum beenden")
            m = k
        if k == 13 and m != 0:
            break
        if k == 27:
            exit()
    if m == 107:
        screen = np.zeros((settings.HEIGHT, settings.WIDTH), np.uint8)
        cv2.imshow("Screen", screen)
        object_template = np.zeros((CHECKERBOARD[0] * CHECKERBOARD[1], 3),dtype=np.float32)
        object_template[:, :2] = np.mgrid[0 : CHECKERBOARD[0], 0 : CHECKERBOARD[1]].T.reshape(-1, 2)
        object_points, image_points = [], []
        frame = 0
        images = []
        while camera.IsGrabbing():
            image = capture()
            frame += 1
            cv2.imshow('Image', image)
            image_size = (image.shape[1], image.shape[0])
            if frame // FPS >= 10:
                frame = 0
                found, corners = cv2.findChessboardCorners(image, CHECKERBOARD, (cv2.CALIB_CB_ADAPTIVE_THRESH | cv2.CALIB_CB_FAST_CHECK | cv2.CALIB_CB_NORMALIZE_IMAGE))
                if found:
                    print(f"DEBUG: Chessboard {len(images)} erkannt")
                    refined = cv2.cornerSubPix(image, corners, (11, 11), (-1, -1), (cv2.TERM_CRITERIA_EPS | cv2.TERM_CRITERIA_MAX_ITER, 30, 0.001)) 
                    #NOTE the image-size conversion. NumPy reports (height, width), but OpenCV’s calibration API expects (width, height). The implementation rejects a mixed-resolution set instead of silently calibrating with inconsistent data.
                    object_points.append(object_template.copy())
                    image_points.append(refined)
                    cv2.drawChessboardCorners(image, CHECKERBOARD, corners, found)
                    cv2.putText(image, f"Image: {len(object_points)}", (20,40), cv2.FONT_HERSHEY_SIMPLEX, 1, (0,0,255), 2)
                    images.append(image)
                else:
                    print("DEBUG: Chessboard nicht erkannt")
            k = cv2.pollKey() 
            if k == 27:
                break

        (rms_error, camera_matrix, distortion, rotation_vectors, translation_vectors,) = cv2.calibrateCamera(object_points, image_points, image_size, None, None,)

        squared_error = 0.0
        point_count = 0
        for object_set, observed, rotation, translation in zip(object_points, image_points, rotation_vectors, translation_vectors,):
            projected, _ = cv2.projectPoints(object_set, rotation, translation, camera_matrix, distortion,)
            observed_xy = observed.reshape(-1, 2).astype(np.float64)
            projected_xy = projected.reshape(-1, 2).astype(np.float64)
            squared_error += float(np.square(observed_xy - projected_xy).sum())
            point_count += len(object_set)

        fehler = float(np.sqrt(squared_error / point_count))
        print(f"Reprojection error: {fehler}, unter 0,5 ist gut") #Reprojektionfehler
        if fehler > 1.0:
            print(f"ERROR: Fehler ({fehler} > 1) zu groß, intrinsics sollten nicht gespeichert werden")

        print(f"drücken Sie 'esc' zum abbrechen und 's' zum speichern")
        i = 0
        while True:
            k = cv2.waitKey(500)
            if k == 27:
                break
            image = images[i].copy()
            cv2.imshow('Image', image)
            i += 1
            if i == len(images) - 1:
                i = 0
            if k==115: # 115 = s
                speichern(camera_matrix=camera_matrix, distortion=distortion, image_size=np.array(image_size), reproduktionsfehler=np.array(fehler))

    ################################## intrinsische Kalibrierung Beamer ##################
    elif m == 98:
        ##################### Schritt 1: Board vermessen, Kameramodell aufbauen ###########################
        print("Projektionsfläche freiräumen, anschließend enter drücken")
        beamer = tools.beamer_korrektur(aufnahmen=50)  # Frames pro Board, über die gemittelt wird
        cv2.imshow("Screen", beamer.screen)
        while True:
            k = cv2.pollKey()
            if k == 13:
                break
            if k == 27:
                exit()
        ######### adaptive thresh
        param_tuner = tools.param_tuner(beamer.board_dict, used_ids=beamer.ids, tests=10)
        while not param_tuner.fertig():
            if cv2.pollKey() == 27:
                exit()
            param_tuner.calc_frame(capture())
        parameters.adaptiveThreshConstant = param_tuner.set_adaptive_thresh()
        detector.setDetectorParameters(parameters)
        beamer.board_detector.setDetectorParameters(parameters)
        ######## Board Erkennung
        while not beamer.fertig():
            if cv2.pollKey() == 27:
                exit()
            frame = capture()
            if frame is None:
                continue
            beamer.calc_frame(frame)
        ######## Vera_model aufbau
        modell = tools.vera_modell(beamer.objekt_pts, beamer.bild_pts, DATEI, Beamer=False)
        print(f"Reprojektionsfehler : {modell.fehler:.2f} px")
        if modell.fehler > 2:
            print("WARNUNG: Fehler über 2 px")

        ##################### Schritt 2: Verzeichnung anpassen ###########################
        # gesucht wird Richtung welt -> beamer, also wo muss gezeichnet werden, damit das Licht an der gewünschten Stelle landet
        # zum Ausgleichen wird ein Polynom 3.Grades in x und y richtung benutzt.
        # Die Koeffizienten werden durch eine lineare Ausgleichsrechnung, also durch np.linalg.lstsq bestimmt
        beamer_polynom_x, beamer_polynom_y = beamer.polynom(modell)

        ##################### Schritt 3: Maßstab mit dem Roboter #########################
        print("Roboter in die Mitte der Projektion stellen, anschließend enter drücken")
        screen = np.ones((settings.HEIGHT, settings.WIDTH, 3), np.uint8) * 255
        cv2.putText(screen, "Roboter in die Mitte der Projektion stellen", (650, 160), cv2.FONT_HERSHEY_SIMPLEX, 1, (0,0,0), 2)
        cv2.imshow("Screen", screen)
        while True:
            k = cv2.pollKey()
            if k == 13:
                break
            if k == 27:
                exit()
        identifier = tools.aruco_identifier(frames=int(FPS * 2))
        while not identifier.fertig():
            if cv2.pollKey() == 27:
                exit()
            corners, ids, _ = detector.detectMarkers(capture())
            if ids is not None:
                identifier.add_marker(corners, ids)
        aruco_id = identifier.roboter_id()
        mm_per_px = modell.set_scale(identifier.get_median(aruco_id))

        print(f"Roboter-Marker hat die ID {aruco_id}")
        print(f"Kamera-Nadir        : {modell.camera_pos[0]:.0f} / {modell.camera_pos[1]:.0f} px")
        print(f"MM_PER_PX           : berechnet {mm_per_px:.4f}   gemessen {settings.MM_PER_PX:.4f}")
        if abs(mm_per_px / settings.MM_PER_PX - 1) > 0.05:
            print("WARNUNG: MM_PER_PX weicht über 5% von den Maßen ab")
        print(f"Kamerahöhe [mm]    : berechnet {abs(modell.camera_pos[2]) * mm_per_px:.0f}   gemessen {settings.CAMERA_HEIGHT}")
        print(f"Projektionsbreite   : berechnet {mm_per_px * settings.WIDTH:.0f}   gemessen {settings.PROJ_WIDTH_MIDDLE}")
        print(f"Projektionshöhe    : berechnet {mm_per_px * settings.HEIGHT:.0f}   gemessen {settings.PROJ_HEIGHT_MIDDLE}")

        ##################### Schritt 4: Abweichung anzeigen #############################
        beamer_pts = np.array(beamer.beamer_pts, dtype=np.float64) # wohin wurden die Objekte projiziert
        welt_pts = np.array(beamer.welt_pts, dtype=np.float64) # wo sind die Objekte gelandet
        print()
        print("Schritt 4: gemessene Verzeichnung (20-fach vergrößert), 's' zum speichern, 'esc' zum Beenden")
        print("Wenn Pfeilrichtungen gleichmäßig verteilt sind, konnte Verzeichnung gut bestimmt werden. Abspeichern empfohlen")
        print("Wenn Pfeile sehr chaotisch in alle Richtungen zeigen, ist das Messrauschen. Neukalibrierung empfohlen")
        screen = np.ones((settings.HEIGHT, settings.WIDTH, 3), np.uint8) * 255
        for punkt, ziel in zip(beamer_pts, welt_pts):
            richtung = (ziel - punkt) * 20
            cv2.arrowedLine(screen, (int(punkt[0]), int(punkt[1])), (int(punkt[0] + richtung[0]), int(punkt[1] + richtung[1])), (0, 0, 255), 2)
            cv2.circle(screen, (int(punkt[0]), int(punkt[1])), 2, (0, 0, 0), -1)

        ######## DEBUG: Bild der Beamerverzeichnung ########
        bild_ordner = os.path.join(os.path.dirname(os.path.abspath(__file__)), "messungen", "daten")
        os.makedirs(bild_ordner, exist_ok=True)
        bild_pfad = os.path.join(bild_ordner, "beamer_verzeichnung.png")
        cv2.imwrite(bild_pfad, screen)
        print(f"Bild der Verzeichnung gespeichert in {bild_pfad}")
        ####################################################

        cv2.imshow("Screen", screen)
        while True:
            k = cv2.pollKey()
            if k == 27:
                exit()
            elif k == 115:
                speichern(beamer_polynom_x=beamer_polynom_x, beamer_polynom_y=beamer_polynom_y,)

finally:
    tools.shutdown_camera(camera)
    cv2.destroyAllWindows()