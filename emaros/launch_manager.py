#!/usr/bin/env python3
"""
launch_manager.py ist ein Skript, welches das Starten und Stoppen von Ros-Nodes Managen soll
installation:
    1. Stelle sicher, dass RosBridge auf dem Roboter installiert ist (sudo apt install ros-jazzy-rosbridge-suite)
    2. Platziere in beliebigem Odner auf dem Roboter z.b dem ros workspace
    3. Prüfe, ob die Pfade von emaros-launch-manager.service und run_launch_manager korrekt sind

Dieses Skript dient als Kommunikationspartner zu Unity und reagiert auf dessen Nachrichten
Ablauf:
    1. Startet zu beginn die in BASE_PROCESSES definierten Prozesse, darunter Rosbridge
    - Rosbridge dient zur Kommunikation zwischen Unity und Ros2 über json
    2. Ping: sendet alle 0,5 s auf /to_unity/ping_unity "ready", solange Unity sich nicht gemeldet hat, danach den Status ("city: active").
       Unity sendet alle 500 ms die aktive Szene auf /from_unity/ping_emaros (Lebenszeichen + Szenenwahl).
       Bleibt /from_unity/ping_emaros 3 s still -> Roboter anhalten, wieder "ready" senden.
    3. Startet je nach Szene aus /from_unity/ping_emaros die Nodes aus MODES
    4. Logs: eigene Meldungen und Fehlerzeilen aller gestarteten Prozesse gehen auf /to_unity/log
       (zusätzlich weiterhin auf stdout -> journalctl)
    Namenskonvention: alle Topics zwischen Unity und Roboter beginnen mit /to_unity/ oder /from_unity/


manuel starten: python3 launch_manager.py
"""

import json
import os
import signal
import socket
import subprocess
import threading
import time

import rclpy
from rclpy.callback_groups import MutuallyExclusiveCallbackGroup
from rclpy.executors import MultiThreadedExecutor
from rclpy.node import Node
from rclpy.signals import SignalHandlerOptions
from std_msgs.msg import String
from geometry_msgs.msg import Twist


#########################################################################
# KONFIGURATION: wird von dem EMAROs-Entwickler konfiguriert
#########################################################################

TOPIC_LOG = "/to_unity/log"
TOPIC_PING_UNITY = "/to_unity/ping_unity"
TOPIC_PING_EMAROS = "/from_unity/ping_emaros"

ROSBRIDGE_PORT = 9090
DISCOVERY_PORT = 42069
DISCOVERY_PERIOD = 1.0

# Laufen immer, unabhängig von der Szene
BASE_PROCESSES = [
    ["ros2", "launch", "rosbridge_server", "rosbridge_websocket_launch.xml", f"port:={ROSBRIDGE_PORT}"], #RosBridge Server, Notwendig für die Kommunikation mit Unity
    ["ros2", "launch", "emaros_bringup", "emaros_bringup.launch.py", "unity:=true"],     # Changeable
    ["ros2", "run", "unity_algorithms", "ping_echo"],
]

# Modus = Szene in Unity ("City_Scene" -> "city"). Pro Szene die Nodes definieren, die gestartet werden sollen. Unbekannte Szenen -> "failed".
MODES = {
    "main_menu": [
        ["ros2", "run", "unity_algorithms", "lobby_text"],
    ],
    "city": [
        ["ros2", "run", "unity_algorithms", "city_tour"],
    ],
    "pong": [
        ["ros2", "run", "unity_algorithms", "pong_paddle"],
    ],
}

# Ausgabezeilen der Prozesse, die eines dieser Wörter enthalten, werden an Unity weitergeleitet
LOG_KEYWORDS = ("ERROR", "FATAL", "WARN", "Error", "Exception", "Traceback")

HEARTBEAT_TIMEOUT = 3.0   # Sekunden ohne Ping von Unity -> anhalten
PING_PERIOD = 0.5          # "ready" bzw. Status an Unity
SHUTDOWN_GRACE = 5.0       # Sekunden auf sauberes Beenden warten, dann SIGKILL


############################ Prozessbehandlung ###########################################

def stop(procs):
    for p in procs:
        try:
            os.killpg(p.pid, signal.SIGINT)
        except ProcessLookupError:
            pass   # bereits beendet
    deadline = time.time() + SHUTDOWN_GRACE
    for p in procs:
        try:
            p.wait(timeout=max(0.0, deadline - time.time()))
        except subprocess.TimeoutExpired:
            os.killpg(p.pid, signal.SIGKILL)
            p.wait()


############################ Launch-Manager ###########################################

class LaunchManager(Node):

    def __init__(self):
        super().__init__("launch_manager")

        # --- Log an Unity (zuerst, damit start() es schon benutzen kann)
        self.log_pub = self.create_publisher(String, TOPIC_LOG, 10)

        # --- Basis-Prozesse (werden einmal gestartet, kein automatischer Neustart)
        self.base = [self.start(cmd) for cmd in BASE_PROCESSES]
        self.create_timer(0.5, self.check_processes)

        # --- Szene
        # Eigene Callback-Gruppe: ein Szenenwechsel blockiert einige Sekunden,
        # Ping und Watchdog laufen in der Zeit parallel weiter.
        self.mode, self.status, self.reason = "none", "active", ""
        self.wanted_mode = "none"    # zuletzt von Unity gemeldete Szene
        self.procs = []
        self.create_timer(0.1, self.check_mode, callback_group=MutuallyExclusiveCallbackGroup())

        # --- Ping: "ready" bzw. Status an Unity; Watchdog auf die Pings von Unity
        self.cmd_pub = self.create_publisher(Twist, "/cmd_vel", 10)
        self.ping_pub = self.create_publisher(String, TOPIC_PING_UNITY, 10)
        self.create_subscription(String, TOPIC_PING_EMAROS, self.on_ping, 10)
        self.unity_ready = False
        self.last_ping = None        # None = kein Unity verbunden
        self.create_timer(PING_PERIOD, self.send_ping)
        self.create_timer(0.1, self.watchdog_tick)

        self.discovery = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self.discovery.setsockopt(socket.SOL_SOCKET, socket.SO_BROADCAST, 1)
        self.discovery_msg = json.dumps({"name": socket.gethostname(), "port": ROSBRIDGE_PORT}).encode()
        self.create_timer(DISCOVERY_PERIOD, self.send_discovery)

        self.log("launch_manager bereit. Modi: " + ", ".join(MODES))

    def send_discovery(self):
        try:
            self.discovery.sendto(self.discovery_msg, ("255.255.255.255", DISCOVERY_PORT))
        except OSError:
            pass

    # -----------------------------------------------------------------
    # Prozesse + Log
    # -----------------------------------------------------------------

    def log(self, text):
        self.get_logger().info(text)               # journalctl
        self.log_pub.publish(String(data=text))    # Unity

    # eigene Prozessgruppe, damit stop() auch die Kindprozesse von ros2 launch/run erreicht.
    # Die Ausgabe des Prozesses wird von einem eigenen Thread gelesen und weitergeleitet.
    def start(self, cmd):
        p = subprocess.Popen(cmd, start_new_session=True,
                             stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        threading.Thread(target=self.forward_output, args=(p,), daemon=True).start()
        return p

    def forward_output(self, p):
        for line in p.stdout:                      # endet, wenn der Prozess beendet ist
            line = line.rstrip()
            print(line, flush=True)                # bleibt im journalctl
            if any(word in line for word in LOG_KEYWORDS):
                self.log_pub.publish(String(data=line))

    def check_processes(self):
        # returncode ist None, bis das Ende einmal erkannt wurde -> jede Meldung nur einmal
        for p in self.base:
            if p.returncode is None and p.poll() is not None:
                self.log(f"Basis-Prozess beendet (Code {p.returncode}): {' '.join(p.args)}")

        if self.status == "active":   # während eines Szenenwechsels werden Nodes absichtlich gestoppt
            for p in self.procs:
                if p.returncode is None and p.poll() is not None:
                    self.log(f"Node beendet (Code {p.returncode}): {' '.join(p.args)}")
                    self.set_state(self.mode, "failed", "Node beendet")

    # -----------------------------------------------------------------
    # Ping (Ready-Handshake + Heartbeat-Watchdog)
    # -----------------------------------------------------------------

    # Solange Unity sich nicht gemeldet hat "ready", danach der Status ("<modus>: <status> (<grund>)")
    def send_ping(self, stamp=""):
        if not self.unity_ready:
            self.ping_pub.publish(String(data="ready"))
            return
        data = f"{self.mode}: {self.status}"
        if self.reason:
            data += f" ({self.reason})"
        if stamp:
            data += f"|{stamp}"
        self.ping_pub.publish(String(data=data))

    # Jeder Ping von Unity ist Lebenszeichen und enthält die aktive Szene, gewechselt wird in check_mode
    # "<szene> <zeitstempel>": der Zeitstempel geht sofort zurück, damit Unity die Laufzeit messen kann
    def on_ping(self, msg: String):
        if not self.unity_ready:
            self.log("Unity verbunden.")
        self.unity_ready = True
        self.last_ping = time.monotonic()
        parts = msg.data.split(" ", 1)
        self.wanted_mode = parts[0]
        if len(parts) > 1:
            self.send_ping(parts[1])

    def watchdog_tick(self):
        if self.last_ping is None:
            return
        if time.monotonic() - self.last_ping > HEARTBEAT_TIMEOUT:
            self.log("Watchdog: keine Pings von Unity -- stoppe.")
            self.cmd_pub.publish(Twist())     # alles null
            self.last_ping = None
            self.unity_ready = False          # wieder "ready" senden, bis Unity neu verbunden ist

    # -----------------------------------------------------------------
    # Szene / Modus
    # -----------------------------------------------------------------

    # Nur bei einer neuen Szene, ein fehlgeschlagener Modus wird erst beim nächsten Szenenwechsel neu versucht
    def check_mode(self):
        mode = self.wanted_mode
        if mode == self.mode:
            return

        self.log(f"Szene '{mode}' -> wechsle Modus")
        self.set_state(mode, "starting")
        stop(self.procs)
        self.procs = []

        if mode not in MODES:
            self.log(f"Keine Nodes fuer Szene '{mode}' definiert")
            self.set_state(mode, "failed", "keine Nodes fuer diese Szene definiert")
            return

        self.procs = [self.start(cmd) for cmd in MODES[mode]]
        self.set_state(mode, "active")

    def set_state(self, mode, status, reason=""):
        self.mode, self.status, self.reason = mode, status, reason
        self.send_ping()

    # -----------------------------------------------------------------

    def destroy_node(self):
        self.get_logger().info("Beende alle Prozesse ...")
        self.cmd_pub.publish(Twist())
        stop(self.procs)
        stop(self.base)
        super().destroy_node()


def main():
    # Mit SignalHandlerOptions.NO landet SIGINT als KeyboardInterrupt im try-block, und in destroy_node() kann eine eigenes shutdown initialisiert werden
    rclpy.init(signal_handler_options=SignalHandlerOptions.NO)
    node = LaunchManager()
    try:
        rclpy.spin(node, executor=MultiThreadedExecutor())
    except KeyboardInterrupt:
        pass
    finally:
        node.destroy_node()
        rclpy.shutdown()


if __name__ == "__main__":
    main()
