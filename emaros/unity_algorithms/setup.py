from setuptools import find_packages, setup

package_name = "unity_algorithms"

setup(
    name=package_name,
    version="0.1.0",
    packages=find_packages(exclude=["test"]),
    data_files=[
        ("share/ament_index/resource_index/packages", ["resource/" + package_name]),
        ("share/" + package_name, ["package.xml"]),
    ],
    install_requires=["setuptools"],
    zip_safe=True,
    maintainer="Ahmet",
    maintainer_email="user@example.com",
    description="Beispielalgorithmen für die Unity-Szenen (Lobby, City, Pong)",
    license="Proprietary",
    entry_points={
        "console_scripts": [
            "lobby_text = unity_algorithms.lobby_text:main",
            "city_tour = unity_algorithms.city_tour:main",
            "pong_paddle = unity_algorithms.pong_paddle:main",
            "ping_echo = unity_algorithms.ping_echo:main",
        ],
    },
)
