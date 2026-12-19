#!/usr/bin/env python3
import math
import time

import rclpy
from rclpy.node import Node
from rclpy.signals import SignalHandlerOptions
from geometry_msgs.msg import Point, Pose2D, Twist
from std_msgs.msg import String

Y_MIN = 0.15        # m, Spielfeldgrenzen für den Roboter
Y_MAX = 0.95
Y_MITTE = 0.55
K_PONG = 2.0
BALL_TIMEOUT = 0.5  # s ohne Ballposition -> zur Mitte

MAX_LINEAR = 0.15         # m/s
MAX_ANGULAR = 2.0         # rad/s
K_ANGULAR = 3.0
DREH_RICHTUNG = -1.0      # theta im Uhrzeigersinn, ROS angular.z gegen den Uhrzeigersinn


def winkel_normieren(winkel):
    return math.atan2(math.sin(winkel), math.cos(winkel))


class PongPaddle(Node):
    def __init__(self):
        super().__init__("pong_paddle")
        self.pose = None
        self.aktiv = False
        self.ball_y = Y_MITTE
        self.ball_zeit = 0.0
        self.cmd_pub = self.create_publisher(Twist, "/cmd_vel", 10)
        self.create_subscription(Pose2D, "/from_unity/robot_pose", self.on_pose, 10)
        self.create_subscription(Point, "/pong/ball", self.on_ball, 10)
        self.create_subscription(String, "/pong/info", self.on_info, 10)
        self.create_timer(0.05, self.schritt)

    def on_pose(self, msg):
        self.pose = msg

    def on_ball(self, msg):
        self.ball_y = msg.y
        self.ball_zeit = time.monotonic()

    def on_info(self, msg):
        if msg.data == "start":
            self.get_logger().info("start")
            self.aktiv = True
        elif msg.data in ("reset", "end", "complete"):
            self.get_logger().info(msg.data)
            self.aktiv = False
            self.fahren(0.0, 0.0)

    def fahren(self, linear, angular):
        twist = Twist()
        twist.linear.x = max(-MAX_LINEAR, min(MAX_LINEAR, linear))
        twist.angular.z = max(-MAX_ANGULAR, min(MAX_ANGULAR, angular))
        self.cmd_pub.publish(twist)

    def schritt(self):
        if not self.aktiv or self.pose is None:
            return
        ziel = Y_MITTE
        if time.monotonic() - self.ball_zeit < BALL_TIMEOUT:
            ziel = min(Y_MAX, max(Y_MIN, self.ball_y))

        ausrichtung = 0.0
        if math.cos(self.pose.theta) < 0.0:
            ausrichtung = math.pi
        fehler = winkel_normieren(ausrichtung - self.pose.theta)

        vorne_y = -math.cos(self.pose.theta)
        linear = K_PONG * (ziel - self.pose.y) * vorne_y
        self.fahren(linear, DREH_RICHTUNG * K_ANGULAR * fehler)


def main():
    rclpy.init(signal_handler_options=SignalHandlerOptions.NO)
    node = PongPaddle()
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
