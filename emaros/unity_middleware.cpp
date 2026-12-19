#include "rclcpp/rclcpp.hpp"
#include "geometry_msgs/msg/twist.hpp"
#include "std_msgs/msg/float32_multi_array.hpp"
#include <algorithm>

class UnityMiddleware : public rclcpp::Node
{
public:
	UnityMiddleware()
	: Node("unity_middleware")
	{
		twist_pub_ = this->create_publisher<geometry_msgs::msg::Twist>("/cmd_vel_unity", 10);
		cmd_sub_ = this->create_subscription<geometry_msgs::msg::Twist>(
		    "/cmd_vel", 10, std::bind(&UnityMiddleware::cmd_callback, this, std::placeholders::_1));
		limits_sub_ = this->create_subscription<std_msgs::msg::Float32MultiArray>(
		    "/from_unity/drive_limits", 10, std::bind(&UnityMiddleware::limits_callback, this, std::placeholders::_1));
	}

private:
	void cmd_callback(const geometry_msgs::msg::Twist::SharedPtr msg)
	{
		last_cmd_ = *msg;
		publish();
	}

	void limits_callback(const std_msgs::msg::Float32MultiArray::SharedPtr msg)
	{
		if (msg->data.size() < 3) return;
		max_forward_ = std::max((double)msg->data[0], 0.0);
		max_backward_ = std::max((double)msg->data[1], 0.0);
		max_angular_ = std::max((double)msg->data[2], 0.0);
		has_limits_ = true;
		publish();
	}

	void publish()
	{
		auto twist = geometry_msgs::msg::Twist();
		twist.linear.x = last_cmd_.linear.x;
		twist.angular.z = last_cmd_.angular.z;
		if (has_limits_) {
			twist.linear.x = std::clamp(twist.linear.x, -max_backward_, max_forward_);
			twist.angular.z = std::clamp(twist.angular.z, -max_angular_, max_angular_);
		}
		twist_pub_->publish(twist);
	}

	rclcpp::Publisher<geometry_msgs::msg::Twist>::SharedPtr twist_pub_;
	rclcpp::Subscription<geometry_msgs::msg::Twist>::SharedPtr cmd_sub_;
	rclcpp::Subscription<std_msgs::msg::Float32MultiArray>::SharedPtr limits_sub_;

	geometry_msgs::msg::Twist last_cmd_;
	bool has_limits_ = false;
	double max_forward_ = 0.0;
	double max_backward_ = 0.0;
	double max_angular_ = 0.0;
};

int main(int argc, char *argv[])
{
	rclcpp::init(argc, argv);
	rclcpp::spin(std::make_shared<UnityMiddleware>());
	rclcpp::shutdown();
	return 0;
}
