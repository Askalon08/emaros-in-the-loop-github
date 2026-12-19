#!/usr/bin/env python3
import math

import rclpy
from rclpy.node import Node
from rclpy.signals import SignalHandlerOptions
from geometry_msgs.msg import Pose2D, Twist
from std_msgs.msg import Bool, String

TEXT = "EMAROS"
START_X = 0.30      # m, linke obere Ecke des ersten Buchstabens
START_Y = 0.42
HOEHE = 0.25        # m, Buchstabenhöhe
ABSTAND = 0.9       # Buchstabenbreite inkl. Lücke, in Buchstabenhöhen

MAX_LINEAR = 0.15         # m/s
MAX_ANGULAR = 2.0         # rad/s
K_LINEAR = 1.0
K_ANGULAR = 3.0
ZIEL_TOLERANZ = 0.02      # m
WINKEL_FAHREN = 0.35      # rad, erst ab dieser Ausrichtung zum Ziel vorwärts fahren
DREH_RICHTUNG = -1.0      # theta im Uhrzeigersinn, ROS angular.z gegen den Uhrzeigersinn

# Striche pro Buchstabe, Einheit = Buchstabenhöhe, (0, 0) = oben links, y nach unten
SCHRIFT = {
    "E": [[(0.6, 0), (0, 0), (0, 1), (0.6, 1)], [(0, 0.5), (0.45, 0.5)]],
    "M": [[(0, 1), (0, 0), (0.3, 0.5), (0.6, 0), (0.6, 1)]],
    "A": [[(0, 1), (0.3, 0), (0.6, 1)], [(0.15, 0.5), (0.45, 0.5)]],
    "R": [[(0, 1), (0, 0), (0.45, 0), (0.6, 0.15), (0.6, 0.35), (0.45, 0.5), (0, 0.5)], [(0.25, 0.5), (0.6, 1)]],
    "O": [[(0.15, 0), (0.45, 0), (0.6, 0.2), (0.6, 0.8), (0.45, 1), (0.15, 1), (0, 0.8), (0, 0.2), (0.15, 0)]],
    "S": [[(0.6, 0.1), (0.45, 0), (0.15, 0), (0, 0.15), (0, 0.35), (0.15, 0.5), (0.45, 0.5), (0.6, 0.65),
           (0.6, 0.85), (0.45, 1), (0.15, 1), (0, 0.9)]],
}


def winkel_normieren(winkel):
    return math.atan2(math.sin(winkel), math.cos(winkel))


def wegpunkte():
    punkte = []
    for i, zeichen in enumerate(TEXT):
        links = START_X + i * ABSTAND * HOEHE
        for strich in SCHRIFT.get(zeichen, []):
            for j, (x, y) in enumerate(strich):
                punkte.append((links + x * HOEHE, START_Y + y * HOEHE, j > 0))
    return punkte


class LobbyText(Node):
    def __init__(self):
        super().__init__("lobby_text")
        self.pose = None
        self.aktiv = False
        self.punkte = wegpunkte()
        self.index = 0
        self.stift = None
        self.cmd_pub = self.create_publisher(Twist, "/cmd_vel", 10)
        self.pen_pub = self.create_publisher(Bool, "/main_menu/pen", 10)
        self.create_subscription(Pose2D, "/from_unity/robot_pose", self.on_pose, 10)
        self.create_subscription(String, "/main_menu/info", self.on_info, 10)
        self.create_timer(0.05, self.schritt)

    def on_pose(self, msg):
        self.pose = msg

    def on_info(self, msg):
        if msg.data == "start":
            self.get_logger().info("start")
            self.aktiv = True
            self.index = 0
            self.stift = None
        elif msg.data == "stop":
            self.get_logger().info("stop")
            self.anhalten()

    def anhalten(self):
        self.aktiv = False
        self.fahren(0.0, 0.0)
        self.stift_setzen(False)

    def stift_setzen(self, unten):
        if unten != self.stift:
            self.stift = unten
            self.pen_pub.publish(Bool(data=unten))

    def fahren(self, linear, angular):
        twist = Twist()
        twist.linear.x = max(-MAX_LINEAR, min(MAX_LINEAR, linear))
        twist.angular.z = max(-MAX_ANGULAR, min(MAX_ANGULAR, angular))
        self.cmd_pub.publish(twist)

    # Fährt Richtung (x, y): erst drehen, dann fahren. True, sobald das Ziel erreicht ist
    def fahre_zu(self, x, y):
        dx = x - self.pose.x
        dy = y - self.pose.y
        abstand = math.hypot(dx, dy)
        if abstand < ZIEL_TOLERANZ:
            self.fahren(0.0, 0.0)
            return True
        fehler = winkel_normieren(math.atan2(dx, -dy) - self.pose.theta)
        linear = 0.0
        if abs(fehler) < WINKEL_FAHREN:
            linear = K_LINEAR * abstand
        self.fahren(linear, DREH_RICHTUNG * K_ANGULAR * fehler)
        return False

    def schritt(self):
        if not self.aktiv or self.pose is None:
            return
        if self.index >= len(self.punkte):
            self.get_logger().info("Text fertig")
            self.anhalten()
            return
        x, y, unten = self.punkte[self.index]
        self.stift_setzen(unten)
        if self.fahre_zu(x, y):
            self.index += 1


def main():
    rclpy.init(signal_handler_options=SignalHandlerOptions.NO)
    node = LobbyText()
    try:
        rclpy.spin(node)
    except KeyboardInterrupt:
        pass
    finally:
        node.fahren(0.0, 0.0)
        node.destroy_node()
        rclpy.shutdown()


if __name__ == "__main__":
    main()
