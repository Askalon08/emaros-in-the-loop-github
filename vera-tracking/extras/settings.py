"""
Diese Datei enthält wichtige Constanten, die für genaues Tracking im VERA-Framework benötigt werden
    -Kamera & Bildeinstellungen können und sollten möglichst mit der Kamerasoftware "Pylon Viewer" ermittelt werden
    -Roboter und vor allem Setup Maße sollten immer wieder mal nachgemessen werden, um Projektionsfehler so gering wie möglich zu halten
"""
##### Kamera & Bild Einstellungen #####
EXPOSURE_TIME_STABLE, GAIN_STABLE = 16500, 4
EXPOSURE_TIME_FAST, GAIN_FAST = 5000, 21
WIDTH, HEIGHT = 1920, 1080 # reduktion der Auflösung auf Full-HD, spart performanz sowohl im skript als auch in der Kamera; Kamera FPS kann in der
OFFSETX, OFFSETY = 72, 360 # wie das bild der Kamera verschoben werden muss, damit die projizierte Fläche ganz im Bild ist, über Kamerasoftware pylonview einfach ermittelbar
PIXELFORMAT = "Mono8" #"BayerRG8" #"BGR8" #
"""
Mono8: Kamera nimmt graustufen Bilder auf:          +Geschwindigkeit +Bandbreite +keine Graukonvertierung -Farben
Bayer_RG8: Kamera nimmt Farbbilder kompackt auf:    +Geschwindigkeit +Bandbreite +Farben
BGR8: Kamera nimmt Farbbilder auf:                  -Geschwindigkeit -Bandbreite +Farben
"""
BEAMER_DELAY = 33.3 # in ms; https://www.viewsonic.com/de/products/projectors/V52HD -> Eingangslatenz: 33.3ms
BEAMER_FPS = 60 # 60Hz @ 1080p also ca 16.666 ms
#######################################

###### Roboter & Setup Maße in mm ######
ROBOT_HEIGHT, ROBOT_DIAMETER = 113, 115.9 #100.5, 115.9 #12, 115.9  #NOTE ROBOT_HEIGT = 0 setzten, um das Skript auf höhe der Projektionsfläche zu kalibrieren
MARKER_WIDTH =  72 # die größe des Aruco-Markers(gemessen am schwarzen Rand)
#Roboterbreite in Pixel ca. 80 Pixel 
BEAMER_HEIGHT = 2260                                # gemessene Höhe bis zur Linse
BEAMER_TO_CAMERA_X, BEAMER_TO_CAMERA_Y = 100, -600 #85, -575 #  gemessener Abstand zwischen Kamera und Beamer, je ob Beamer->Kamera oder Kamera->Beamer müssten Vorzeichen verändert werden 
CAMERA_HEIGHT = 2030                                # gemessene Höhe der Kamera
PROJ_WIDTH_UPPER, PROJ_WIDTH_LOWER, PROJ_WIDTH_MIDDLE = 1975, 1980, 1979    # gemessene Länge der Projektion am oberen und unteren Rand und in der Mitte. NOTE diese Werte werden sich mit der Zeit am ehersten verändern
PROJ_HEIGHT_LEFT, PROJ_HEIGHT_RIGHT, PROJ_HEIGHT_MIDDLE = 1112, 1122, 1119  # gemessene Höhe der Projektion am linken und rechten Rand und in der Mitte.  NOTE diese Werte werden sich mit der Zeit am ehersten verändern   
#########################################
MM_PER_PX = (((PROJ_WIDTH_UPPER + PROJ_WIDTH_LOWER + PROJ_WIDTH_MIDDLE) / 3 / WIDTH) + ((PROJ_HEIGHT_RIGHT + PROJ_HEIGHT_LEFT + PROJ_HEIGHT_MIDDLE) / 3 / HEIGHT)) / 2 # Durchschnitt aus allen Längen, am besten in Kalibrierung.py messen