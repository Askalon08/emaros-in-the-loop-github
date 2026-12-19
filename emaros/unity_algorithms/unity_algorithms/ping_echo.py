#!/usr/bin/env python3
import rclpy
from rclpy.node import Node
from rclpy.signals import SignalHandlerOptions
from std_msgs.msg import String


class PingEcho(Node):
    def __init__(self):
        super().__init__("ping_echo")
        self.pub = self.create_publisher(String, "/to_unity/echo", 10)
        self.create_subscription(String, "/from_unity/echo", self.on_echo, 10)

    def on_echo(self, msg):
        self.pub.publish(msg)


def main():
    rclpy.init(signal_handler_options=SignalHandlerOptions.NO)
    node = PingEcho()
    try:
        rclpy.spin(node)
    except KeyboardInterrupt:
        pass
    finally:
        node.destroy_node()
        rclpy.shutdown()


if __name__ == "__main__":
    main()
