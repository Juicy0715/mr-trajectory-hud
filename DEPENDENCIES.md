# 依赖清单

本仓库只包含团队自有源码。以下第三方依赖请按官方渠道获取，不要从不明来源下载 DLL。

## Python 中枢（python/）
```bash
pip install -r requirements.txt
```
- numpy / opencv-python / ultralytics / pynput / pywin32
- YOLOv8n 权重 `yolov8n.pt`：ultralytics 首次运行自动下载，或从
  https://github.com/ultralytics/assets/releases 获取后放到 `python/` 目录。
- 运行环境 Windows（win32gui 抓 Meta Casting 投屏窗口）；NVIDIA GPU 可选。

## CAN 车速采集（can/）
- 硬件：周立功 ZLG USBCAN-4E-U（设备类型号 31）
- ZLG 官方 SDK：从周立功（zlg.cn）下载 ZLGCAN 开发包，取 `zlgcan.lib` 与
  kerneldlls 运行时 DLL 放到工程输出目录；`zlgcan.h` 已随源码提供（厂商头文件）。
- Visual Studio 2022，x64，链接 ws2_32.lib 与 zlgcan.lib。

## 雷达-相机点云投影（lidar-camera/）
- 硬件：速腾聚创 RoboSense Helios 16P（16 线机械式激光雷达，代码中 `LidarType::RSHELIOS_16P`，
  MSOP 端口 6699、DIFOP 端口 7788）
- RoboSense 官方驱动 rs_driver：从 https://github.com/RoboSense-LiDAR/rs_driver 获取，
  按其文档编译后把头文件与库配置进工程（`robosense::lidar` 命名空间即来自该驱动）。
- OpenCV 与 Eigen：推荐 vcpkg 安装
  ```powershell
  vcpkg install opencv:x64-windows eigen3:x64-windows
  ```
  或从 opencv.org / eigen.tuxfamily.org 下载后在工程里配置包含目录与库目录。
- nlohmann/json：单头文件，从 https://github.com/nlohmann/json/releases
  下载 `json.hpp` 放到 `lidar-camera/` 目录。
- 激光雷达默认 IPv4 见 `lidar-camera/information.txt`，按现场设备修改。
- Visual Studio 2022，Release x64。

## Unity 头显端（unity/）
- Unity 2022.3.58f1（见 unity/ProjectSettings/ProjectVersion.txt）
- 包依赖见 unity/Packages/manifest.json：Meta XR SDK All 201.0.0、XR Oculus 4.5.4、
  TextMeshPro 3.0.7 等，Unity 打开工程自动还原；TextMesh Pro 资源首次打开时按提示导入。
- 构建目标 Android，装到 Quest 3；与上位机同局域网。
