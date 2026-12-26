# MR_Trajectory_HUD — MR 智能车轨迹 HUD 系统（团队项目整合版）

把 RoboSense Helios 16P 激光雷达、摄像头、CAN 总线和 Quest 3 头显串起来的一套实车 MR（混合现实）系统：
车辆周围目标的三维位置、规划轨迹线和实时车速，被实时渲染进驾驶员的头显画面。

> 本仓库为团队项目的整合整理版，源自团队仓库 [ASH99119/Mr-python-](https://github.com/ASH99119/Mr-python-)，
> 由参与成员 Juice 整合碎片化版本、清理第三方依赖与缓存后上传。原仓库的多个版本目录
> （原代码 / 重构后代码优化 / 重构后模块化后）在此合并为单一结构，历史版本保留在 `archive/`。

## 系统架构

```
┌──────────────┐  CAN 车速   ┌───────────────────────────────┐  TCP 50001 轨迹线  ┌──────────────┐
│ 整车 CAN 总线 │ ─────────▶ │ Python 中枢 (python/)          │ ─────────────────▶ │ Unity /      │
│ ZLG USBCAN   │  UDP 50009 │ · 五次多项式轨迹规划            │  TCP 50002 车速    │ Quest 3 头显  │
│ (can/, C++)  │            │ · YOLO 视觉识别 + 俯仰角纠偏    │  UDP 5005  目标3D  │ MR 渲染       │
└──────────────┘            │ · 多进程调度三路任务            │                    └──────────────┘
┌──────────────┐  点云投影   │                               │
│ 激光雷达+相机 │ ─────────▶ │                               │
│ (lidar-camera│  命名管道/  └───────────────────────────────┘
│  /, C++)     │  UDP 5006
└──────────────┘
```

## 模块

### `python/` — 中枢调度（最新模块化版）
- `main.py`：多进程主程序。进程1 截取头显投屏、YOLO 定位目标并计算俯仰角纠偏；
  进程2 键盘监听、五次多项式轨迹规划（80 点）并下发 Unity 画线、回传车速；
  进程3 摄像头 YOLO 找车、与 C++ 交换坐标后发送三维预警框数据。
- `config.py`：全部 IP/端口/车道线默认参数集中配置（头显 IP 改这里）。
- `network_core.py`：轨迹规划器与实时深度接收。
- `vision_core.py`：窗口抓图、红点检测、距离读取等视觉工具。

### `can/` — CAN 车速采集（C++）
基于 ZLG USBCAN-4E-U（设备类型 31）读取整车 CAN 车速，经 UDP 50009 推送给 Python 中枢。
依赖 ZLG 官方 SDK（`zlgcan.h` / `zlgcan.lib` 及 kerneldlls 运行时 DLL），需从周立功官网获取后放入工程。

### `lidar-camera/` — 雷达-相机点云投影（C++）
速腾聚创 RoboSense Helios 16P（16 线）激光雷达点云与相机画面融合投影，算出目标三维中心点供 Unity 显示。
依赖 OpenCV、Eigen、nlohmann/json（`json.hpp`），按各自官网安装后配置工程包含路径。

### `unity/` — Quest 3 头显端（Unity 2022.3.58f1 / Meta XR SDK 201.0.0）
MR 渲染端，主场景 `Assets/test2.unity`，四个接收脚本各管一路数据：
- `Line.cs`（TCPLineReceiver，TCP 50001）：接收 Python 下发的 80 点轨迹，LineRenderer 渲染轨迹线，
  支持 HUD 跟随与钉地两种模式、航向重校准与清屏命令。
- `Speed.cs`（TCPSpeedReceiver，TCP 50002）：接收实时车速并显示。
- `LiDARSimpleTracker.cs`（UDP 5005）：接收目标三维坐标，渲染预警框/标记。
- `Quest3CameraTCP.cs`（TCP 50000）：头显相机画面回传上位机，供投屏纠偏。
用 Unity Hub 打开 `unity/` 文件夹，按 `Packages/manifest.json` 自动还原包依赖，
构建 Android APK 后装到 Quest 3；头显与上位机同局域网，IP 在 `python/config.py` 配置。

### `archive/legacy-python/` — 历史版本
整合前的原始脚本（Cast.py / Combine_Tcp2.py / Udp_quest.py），保留备查，新开发请用 `python/`。

## 运行（Python 中枢）

```bash
pip install -r requirements.txt
# 另需下载 YOLOv8n 权重 yolov8n.pt 放到 python/ 目录（ultralytics 首次运行会自动下载）
# 修改 python/config.py 中的 QUEST_IP 为头显实际 IP
python python/main.py
```

环境：Windows（用到 win32gui/win32file 与 Meta Casting 投屏窗口）、Python 3.10+、NVIDIA GPU 可选（YOLO 半精度推理）。

## 依赖与说明
第三方依赖（ZLG SDK、OpenCV、Eigen、nlohmann/json、yolov8n.pt）未随仓库分发，
获取方式与放置位置见 [DEPENDENCIES.md](DEPENDENCIES.md)。
