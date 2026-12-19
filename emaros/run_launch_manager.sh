#!/usr/bin/env bash
# Dieses Skript dient als Mittelmann zwischen dem Service und dem lanch_manager Skript, da das Service allein Probleme mit dem sourcen des Workspaces für Python aufwies
# Nutzung: 
#   1: Auf dem Roboter in ein beliebigen Ort platzieren
#   2: Verzeichnispfade anpassen und sicherstellen, dass auch die Pfade von emaros-launch-manager.service und launch_manager.py korrekt sind
#   3: im Terminal(im gleichen Ordner wie run_launch_manager.sh): chmod +x run_launch_manager.sh
#
# Tools: systemctl status emaros-launch-manager.service # prüft ob das Service wirklich läuft

set -e

############ je nach Umgebung anpassen ##################
WORKSPACE="/home/user/ros2_ws"                               # Workspace von Ros2, also der Ordner in dem die Ros2-Klassen liegen, die man benutzen möchte 
SCRIPT="/home/user/ros2_ws/launch_manager.py"                # Pfad zu dem Ort wo launch_manager.py abgelegt wurde
#########################################################

source "/opt/ros/jazzy/setup.bash"
if [ -f "${WORKSPACE}/install/setup.bash" ]; then
    source "${WORKSPACE}/install/setup.bash"
fi

# falls die Ausagebn des Pythonskriptes ausgelesen werden sollen z.b zum Debuggen
export PYTHONUNBUFFERED=1 
# in einer anderen shell z.b durch ssh, um ausgaben wie print() mitzuverfolgen: journalctl -u emaros-launch-manager.service -f

exec python3 "${SCRIPT}"
