import cv2, time, csv, os
from pypylon import pylon
import cv2.aruco as aruco
import numpy as np
import extras.tools as tools

HEIGHT, WIDTH = 1080, 1920 # 720, 1280 #
KAMERA_HEIGHT, KAMERA_WIDTH = 100, 100 # 1080, 1920 #
WHITESCREEN = np.ones((HEIGHT, WIDTH), np.uint8) * 255

TEST_ID = 10
SIZE = 40 #80 #
PAUSE = 500
NS_TO_MS = 1000000
ROI_SIZE = 100

OFF_X = 972 # 72 #
OFF_Y = 836 # 360 #
EXPOSURE = 1370 # 5000 #
GAIN = 25 # 21 #

ABGLEICHE = 50
MODUS = "Beamer60_Kamera650Hz" # Name der Testreihe

def uhr_messung():
    usb = []
    versätze = []
    for i in range(ABGLEICHE):
        vor = time.perf_counter_ns()
        camera.TimestampLatch.Execute()
        nach = time.perf_counter_ns()
        usb.append(nach - vor)
        versätze.append(camera.TimestampLatchValue.Value - (vor + nach) // 2)
    usb = np.array(usb)
    versätze = np.array(versätze)
    return versätze[np.argmin(usb)], usb, versätze

try:
    camera = pylon.InstantCamera(pylon.TlFactory.GetInstance().CreateFirstDevice())
    camera.Open()
    camera.PixelFormat.Value = "Mono8"
    camera.OffsetX.Value = 0
    camera.OffsetY.Value = 0
    camera.Height.Value = KAMERA_HEIGHT
    camera.Width.Value = KAMERA_WIDTH
    camera.OffsetX.Value = OFF_X
    camera.OffsetY.Value = OFF_Y
    camera.ExposureTime.SetValue(EXPOSURE)
    camera.Gain.Value = GAIN
    camera.StartGrabbing(pylon.GrabStrategy_LatestImageOnly)
    dictionary = aruco.getPredefinedDictionary(aruco.DICT_4X4_50)
    parameters = aruco.DetectorParameters()
    parameters.polygonalApproxAccuracyRate = 0.05
    parameters.adaptiveThreshConstant = 18
    parameters.cornerRefinementMethod = aruco.CORNER_REFINE_NONE # keine Pixelverfeinerung nötig
    parameters.adaptiveThreshWinSizeMin = 13 # verhindert das mehrfache analysieren des Bildes
    parameters.adaptiveThreshWinSizeMax = 13
    parameters.minMarkerPerimeterRate = 1.0 # verwirft kleine Konturen direkt, da Marker sovieso das Bild ausfüllt
    detector = aruco.ArucoDetector(dictionary, parameters)
    such_parameter = aruco.DetectorParameters()
    such_parameter.adaptiveThreshConstant = 16
    such_detector = aruco.ArucoDetector(dictionary, such_parameter)

    print("Delay measurement sequential")
    print(f"Framerate is: {camera.ResultingFrameRate.Value}")

    versatz, usb, versätze = uhr_messung()
    print(f"Latch-Befehl (USB hin und zurück): Median {np.median(usb) / 1000:.0f} us, min {usb.min() / 1000:.0f} us, max {usb.max() / 1000:.0f} us")
    print(f"Versatz Kamera-Uhr zu PC-Uhr: {versatz / 1e9:.6f} s, Streuung {np.std(versätze) / 1000:.0f} us")

    x, y = WIDTH//2 - SIZE//2, HEIGHT//2 - SIZE//2
    marker_screen = WHITESCREEN.copy()
    marker_screen[y:y+SIZE, x:x+SIZE] = aruco.generateImageMarker(dictionary, TEST_ID, SIZE)

    ordner = os.path.join(os.path.dirname(os.path.abspath(__file__)), "daten")
    os.makedirs(ordner, exist_ok=True)
    pfad = os.path.join(ordner, time.strftime(f"delay_{MODUS}_%Y%m%d_%H%M%S.csv"))
    datei = open(pfad, "w", newline="")
    log = csv.writer(datei)
    datei.write(f"# testreihe={MODUS}; fps={camera.ResultingFrameRate.Value:.2f}; adaptiveThresh={parameters.adaptiveThreshConstant} exposure={EXPOSURE}; gain={GAIN}; roi_size={ROI_SIZE}; kamera={KAMERA_WIDTH}x{KAMERA_HEIGHT}; offset X,Y={OFF_X}, {OFF_Y}; "
               f"usb_median_us={np.median(usb) / 1000:.0f}; usb_min_us={usb.min() / 1000:.0f}; usb_max_us={usb.max() / 1000:.0f}; versatz_streuung_us={np.std(versätze) / 1000:.0f}\n")
    log.writerow(["zeit_s", "grab_ms", "detect_ms", "kamera_ms", "beamer_ms", "delay_ms"])

    cv2.namedWindow("Screen", cv2.WND_PROP_FULLSCREEN)
    cv2.moveWindow('Screen', 6000, 0)
    cv2.waitKey(PAUSE)
    cv2.setWindowProperty('Screen', cv2.WND_PROP_FULLSCREEN, cv2.WINDOW_FULLSCREEN)
    cv2.imshow("Screen", WHITESCREEN)
    cv2.waitKey(PAUSE)

    cv2.imshow("Screen", marker_screen)
    cv2.waitKey(PAUSE)
    roi_x, roi_y = None, None
    while roi_x is None:
        grabResult = camera.RetrieveResult(5000, pylon.TimeoutHandling_ThrowException)
        if grabResult.GrabSucceeded():
            frame = grabResult.Array
            grabResult.Release()
            corners, ids, _ = such_detector.detectMarkers(frame)
            if ids is not None and TEST_ID in ids.flatten():
                mitte = corners[list(ids.flatten()).index(TEST_ID)][0].mean(axis=0)
                roi_x = int(max(mitte[0] - ROI_SIZE // 2, 0))
                roi_y = int(max(mitte[1] - ROI_SIZE // 2, 0))
        else:
            grabResult.Release()
        if cv2.waitKey(1) == 27:
            raise SystemExit("Abgebrochen")
    print(f"Marker gefunden bei ({mitte[0]:.0f}, {mitte[1]:.0f}), Tracking-Fenster {ROI_SIZE}x{ROI_SIZE} ab ({roi_x}, {roi_y})")
    cv2.imshow("Screen", WHITESCREEN)
    cv2.waitKey(PAUSE)

    delay = []
    beamer_delay = [] # delay des Beamers, vom Anzeigen in Python bis zum Belichtungsbeginn.
    kamera_delay = [] # delay der Kamera, von Belichtungsbeginn bis Ankunft in Python. also Belichtung, Auslesen und USB
    grab_delay = [] # delay, die python auf das nächste Bild gewartet hat (Störfaktor)
    detect_delay = [] # delay, die python gebraucht hat um den ArUco Marker zu erkennen (Störfaktor)
    start = time.perf_counter_ns()
    marked = False

    while camera.IsGrabbing() and len(delay) < 100:
        if not marked:
            cv2.imshow("Screen", marker_screen)
            if cv2.pollKey() == 27:
                break
            delay_start = time.perf_counter_ns()
            marked = True
        cv2.waitKey(1)
        grab_start = time.perf_counter_ns()
        grabResult = camera.RetrieveResult(5000, pylon.TimeoutHandling_ThrowException)
        ankunft = time.perf_counter_ns()
        grab_ms = (ankunft - grab_start) / NS_TO_MS
        if not grabResult.GrabSucceeded():
            grabResult.Release()
            continue
        belichtung = grabResult.TimeStamp - versatz
        frame = grabResult.Array[roi_y:roi_y + ROI_SIZE, roi_x:roi_x + ROI_SIZE]
        grabResult.Release()
        grab_delay.append(grab_ms)
        kamera_ms = (ankunft - belichtung) / NS_TO_MS
        kamera_delay.append(kamera_ms)

        detect_start = time.perf_counter_ns()
        corners, ids, _ = detector.detectMarkers(frame)
        detect_ms = (time.perf_counter_ns() - detect_start) / NS_TO_MS
        detect_delay.append(detect_ms)

        beamer_ms = ""
        delay_ms = ""
        if ids is not None and TEST_ID in ids.flatten():
            delay_ms = (time.perf_counter_ns() - delay_start) / NS_TO_MS
            beamer_ms = (belichtung - delay_start) / NS_TO_MS
            delay.append(delay_ms)
            beamer_delay.append(beamer_ms)
            print(f"Gesamtdelay {delay_ms:5.2f} ms; Beamer: {beamer_ms:5.2f} ms + Kamera: {kamera_ms:5.2f} ms + Erkennung: {detect_ms:5.2f} ms")
            cv2.imshow("Screen", WHITESCREEN)
            if cv2.waitKey(PAUSE) == 27:
                break
            marked = False

        if beamer_ms != "":
            beamer_ms = f"{beamer_ms:.3f}"
            delay_ms = f"{delay_ms:.3f}"
        log.writerow([f"{(time.perf_counter_ns() - start) / 1e9:.4f}", f"{grab_ms:.3f}", f"{detect_ms:.3f}", f"{kamera_ms:.3f}", beamer_ms, delay_ms])

    versatz_ende, _, _ = uhr_messung()
    dauer_s = (time.perf_counter_ns() - start) / 1e9
    drift_us = (versatz_ende - versatz) / 1000
    print(f"Uhrendrift: {drift_us:.0f} us in {dauer_s:.0f} s")
finally:
    print(f"Median über {len(delay)} Messungen: gesamt {np.median(delay):.2f} ms = Beamer {np.median(beamer_delay):.2f} ms "
          f"+ Kamera {np.median(kamera_delay):.2f} ms + Erkennung {np.median(detect_delay):.2f} ms")
    datei.close()
    print(f"Messdaten gespeichert in {pfad}")
    tools.shutdown_camera(camera)
    cv2.destroyAllWindows()
