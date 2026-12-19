#!/usr/bin/env python3
import math
import rclpy
from rclpy.node import Node
from rclpy.signals import SignalHandlerOptions
from geometry_msgs.msg import Polygon, Pose2D, Twist
from std_msgs.msg import String

MAX_LINEAR = 0.15         # m/s
MAX_ANGULAR = 2.0         # rad/s
K_LINEAR = 1.0
K_ANGULAR = 3.0
ZIEL_TOLERANZ = 0.02      # m
WINKEL_FAHREN = 0.35      # rad, erst ab dieser Ausrichtung zum Ziel vorwärts fahren
DREH_RICHTUNG = -1.0      # theta im Uhrzeigersinn, ROS angular.z gegen den Uhrzeigersinn


def winkel_normieren(winkel):
    return math.atan2(math.sin(winkel), math.cos(winkel))


class CityTour(Node):
    def __init__(self):
        super().__init__("city_tour")
        self.pose = None
        self.aktiv = False
        self.punkte = []
        self.index = 0
        self.cmd_pub = self.create_publisher(Twist, "/cmd_vel", 10)
        self.create_subscription(Pose2D, "/from_unity/robot_pose", self.on_pose, 10)
        self.create_subscription(Polygon, "/city/waypoints", self.on_waypoints, 10)
        self.create_subscription(String, "/city/info", self.on_info, 10)
        self.create_timer(0.05, self.schritt)

    def on_pose(self, msg):
        self.pose = msg

    def on_waypoints(self, msg):
        self.punkte = [(p.x, p.y) for p in msg.points]

    def on_info(self, msg):
        if msg.data == "start":
            self.get_logger().info("start")
            self.aktiv = True
            self.index = 0
        elif msg.data in ("reset", "end"):
            self.get_logger().info(msg.data)
            self.aktiv = False
            self.fahren(0.0, 0.0)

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
        if not self.aktiv or self.pose is None or not self.punkte:
            return
        self.index %= len(self.punkte)
        x, y = self.punkte[self.index]
        if self.fahre_zu(x, y):
            self.index += 1


def main():
    rclpy.init(signal_handler_options=SignalHandlerOptions.NO)
    node = CityTour()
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
