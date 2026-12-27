# MR_Trajectory_HUD — MR 智能车轨迹 HUD 系统

把 RoboSense Helios 16P 激光雷达、摄像头、CAN 总线和 Quest 3 头显串起来的一套实车 MR（混合现实）系统：
规划轨迹线和实时车速被实时渲染进驾驶员的头显画面；两次 YOLO 识别（头显投屏 + 车载相机）
配合激光雷达深度，持续校准轨迹线的俯仰与高度，让轨迹线尽量贴合真实地面。


## 系统架构

```mermaid
flowchart LR
    CAN["整车 CAN 总线<br/>ZLG USBCAN-4E-U<br/>(can/, C++)"]
    LIDAR["RoboSense Helios 16P + 相机<br/>点云投影融合<br/>(lidar-camera/, C++)"]
    subgraph PY["Python 中枢 (python/)"]
        P1["进程1 投屏抓图<br/>YOLO 定位 + 俯仰角纠偏"]
        P2["进程2 键盘调参<br/>五次多项式轨迹规划 80 点"]
        P3["进程3 摄像头 YOLO 找车<br/>贴地校准坐标计算"]
    end
    subgraph UNITY["Unity / Quest 3 头显 (unity/) MR 渲染"]
        U1["Line.cs 轨迹线渲染<br/>HUD 跟随 / 钉地"]
        U2["Speed.cs 车速显示"]
        U3["LiDARSimpleTracker.cs<br/>贴地校准参考点"]
        U4["Quest3CameraTCP.cs<br/>相机画面回传"]
    end
    CAN -- "UDP 50009 车速" --> P2
    LIDAR -- "UDP 5006 深度" --> P3
    P1 -- "UDP 50007 俯仰角" --> P2
    P2 -- "TCP 50001 轨迹线" --> U1
    P2 -- "TCP 50002 车速" --> U2
    P3 -- "UDP 5005 校准参考点3D坐标" --> U3
    U4 -- "TCP 50000 相机画面" --> P1
```

## 模块

### `python/` — 中枢调度（最新模块化版）
- `main.py`：多进程主程序。进程1 截取头显投屏、YOLO 定位目标并计算俯仰角纠偏；
  进程2 键盘监听、五次多项式轨迹规划（80 点）并下发 Unity 画线、回传车速；
  进程3 摄像头 YOLO 找车、结合雷达深度算出参考点三维坐标，校准轨迹线俯仰高度使其贴地。
- `config.py`：全部 IP/端口/车道线默认参数集中配置（头显 IP 改这里）。
- `network_core.py`：轨迹规划器与实时深度接收。
- `vision_core.py`：窗口抓图、红点检测、距离读取等视觉工具。

### `can/` — CAN 车速采集（C++）
基于 ZLG USBCAN-4E-U（设备类型 31）读取整车 CAN 车速，经 UDP 50009 推送给 Python 中枢。
依赖 ZLG 官方 SDK（`zlgcan.h` / `zlgcan.lib` 及 kerneldlls 运行时 DLL），需从周立功官网获取后放入工程。

### `lidar-camera/` — 雷达-相机点云投影（C++）
速腾聚创 RoboSense Helios 16P（16 线）激光雷达点云与相机画面融合投影，算出参考目标三维坐标，供轨迹线贴地校准。
依赖 OpenCV、Eigen、nlohmann/json（`json.hpp`），按各自官网安装后配置工程包含路径。

### `unity/` — Quest 3 头显端（Unity 2022.3.58f1 / Meta XR SDK 201.0.0）
MR 渲染端，主场景 `Assets/test2.unity`，四个接收脚本各管一路数据：
- `Line.cs`（TCPLineReceiver，TCP 50001）：接收 Python 下发的 80 点轨迹，LineRenderer 渲染轨迹线，
  支持 HUD 跟随与钉地两种模式、航向重校准与清屏命令。
- `Speed.cs`（TCPSpeedReceiver，TCP 50002）：接收实时车速并显示。
- `LiDARSimpleTracker.cs`（UDP 5005）：接收校准参考点三维坐标，辅助轨迹线贴地对齐。
- `Quest3CameraTCP.cs`（TCP 50000）：头显相机画面回传上位机，供投屏纠偏。
用 Unity Hub 打开 `unity/` 文件夹，按 `Packages/manifest.json` 自动还原包依赖，
构建 Android APK 后装到 Quest 3；也可直接下载打包好的 APK：
[Releases v1.0](https://github.com/Juicy0715/mr-trajectory-hud/releases/tag/v1.0)（Radar_ALL.apk）。
头显与上位机同局域网，IP 在 `python/config.py` 配置。

### `archive/legacy-python/` — 历史版本
整合前的原始脚本（Cast.py / Combine_Tcp2.py / Udp_quest.py），保留备查，新开发请用 `python/`。

## 运行顺序（全系统）

四端同局域网，按以下顺序启动：

0. **准备**：PC 与 Quest 3 连同一 WiFi/热点，头显 IP 填入 `python/config.py` 的
   `QUEST_IP_AR`；激光雷达网线接 PC（雷达 192.168.1.102，PC 网卡设同网段）；
   CAN 盒子 USB 接 PC、另一头接整车 CAN（500k）。
1. **Unity 头显端**：Unity 打开 `unity/` 构建 APK 装到 Quest 3 运行主场景
   `Assets/test2.unity`（四个脚本开始监听 50001/50002/5005/50000）；
   PC 上打开 Meta Quest 投屏窗口供 Python 抓图纠偏。
2. **CAN 车速**：VS 打开 `can/123can.sln` Release x64 运行，车速经 UDP 50009 发 Python；
   未接实车可跳过，车速键盘手动输入。
3. **雷达-相机**：VS 打开 `lidar-camera/PointCloudProjector.sln` 运行，点云融合后
   深度数据广播 UDP 5006 给 Python。
4. **Python 中枢**（最后启动）：

```bash
pip install -r requirements.txt
# YOLOv8n 权重 yolov8n.pt 放到 python/（ultralytics 首次运行会自动下载）
python python/main.py
```

验证：头显先看到轨迹线 → 键盘调参线跟随变化 → 车速数字跳动 → YOLO 校准生效后轨迹线贴合地面。

环境：Windows（win32gui/win32file 抓 Meta Casting 投屏窗口）、Python 3.10+、NVIDIA GPU 可选。

## 依赖与说明
第三方依赖（ZLG SDK、OpenCV、Eigen、nlohmann/json、yolov8n.pt）未随仓库分发，
获取方式与放置位置见 [DEPENDENCIES.md](DEPENDENCIES.md)。
