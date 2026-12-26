using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

public class TCPLineReceiver : MonoBehaviour
{
    [Header("TCP Settings")]
    public int port = 50001;

    [Header("Line Settings")]
    public LineRenderer lineRenderer;

    [Header("Calibration")]
    [Tooltip("水平偏移量，用于修正轨迹起点偏左或偏右的问题（单位：米）")]
    public float x_offset = 0f;

    [Tooltip("胸前高度偏移：相对于眼镜（主相机）向下的距离（单位：米）。0.4 即往下 40 厘米。")]
    public float chestDownOffset = 0.4f;

    // ✨ 用于接收 Python 算出的动态俯仰角补偿
    [Header("Auto Pitch Correction")]
    [Tooltip("自动计算出的俯仰角修正值（度）。代码运行时会自动更新，不要手动修改。")]
    public float pitchOffsetAngle = 0f;

    [Header("Simulation")]
    [Tooltip("钉地模式下，线向后退的恒定速度（米/秒）。此值会根据 CAN 车速实时自动更新")]
    public float backwardSpeed = 0.0f;

    // ✨ 闪烁/呼吸控制面板
    [Header("Blink / Flash Settings")]
    [Tooltip("是否开启闪烁模式？开启后轨迹线会周期性出现和消失。")]
    public bool enableBlinking = true;
    [Tooltip("闪烁的一个完整周期时长（单位：秒）。1.0 代表每秒循环一次。")]
    public float blinkInterval = 1.0f;
    [Tooltip("在一个周期内，线段保持显示此时长（单位：秒）。0.5 代表亮半秒、暗半秒。")]
    public float showDuration = 0.5f;

    TcpListener listener;
    Thread receiveThread;

    Vector3[] receivedPoints;
    bool hasNewData = false;

    // 网络指令触发器
    bool shouldClear = false;
    bool shouldResetRotation = false;
    bool shouldToggleNail = false;

    private readonly object lockObject = new object();

    // 状态锁定变量
    private Quaternion lockedWorldRotation;
    private bool isRotationLocked = false;

    // 钉地核心变量
    private bool isNailedToGround = false;
    private Vector3 nailedWorldPosition;

    // 闪烁计时器
    private float currentBlinkTimer = 0f;

    void Start()
    {
        if (lineRenderer != null) lineRenderer.useWorldSpace = false;

        // ✨ 修复1：监听 Quest 3 手柄长按 Meta 键复位事件。一旦在头显内复位，自动解锁旧角度重新对齐当前正前方
        if (OVRManager.display != null)
        {
            OVRManager.display.RecenteredPose += OnHeadsetRecentered;
        }

        StartServer();
    }

    // 头显手柄复位回调
    private void OnHeadsetRecentered()
    {
        lock (lockObject)
        {
            shouldResetRotation = true;
            hasNewData = true;
        }
    }

    void StartServer()
    {
        try
        {
            listener = new TcpListener(IPAddress.Any, port);
            listener.Start();
            receiveThread = new Thread(ReceiveData) { IsBackground = true };
            receiveThread.Start();
            UnityEngine.Debug.Log("TCP 轨迹服务器已启动，端口: " + port);
        }
        catch (Exception e)
        {
            UnityEngine.Debug.Log("TCP 启动错误: " + e.Message);
        }
    }

    void ReceiveData()
    {
        while (true)
        {
            try
            {
                TcpClient client = listener.AcceptTcpClient();
                NetworkStream stream = client.GetStream();

                List<byte> allData = new List<byte>();
                byte[] buffer = new byte[2048];
                int bytesRead;

                while ((bytesRead = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    for (int i = 0; i < bytesRead; i++) allData.Add(buffer[i]);
                }

                if (allData.Count > 0)
                {
                    string data = Encoding.UTF8.GetString(allData.ToArray()).Trim().ToUpper();

                    // 1. 实时解析 CAN 车速指令 
                    if (data.StartsWith("SPEED:"))
                    {
                        string speedNumStr = data.Replace("SPEED:", "").Trim();
                        if (float.TryParse(speedNumStr, out float speedKmh))
                        {
                            lock (lockObject)
                            {
                                backwardSpeed = speedKmh / 3.6f;
                            }
                        }
                        client.Close();
                        continue;
                    }

                    // 2. 解析 Python 传来的俯仰角校准指令 
                    // 接收格式: CORRECT_PITCH:-0.15:3.0
                    if (data.StartsWith("CORRECT_PITCH:"))
                    {
                        string[] parts = data.Replace("CORRECT_PITCH:", "").Split(':');
                        if (parts.Length == 2 &&
                            float.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float realDy) &&
                            float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float currentZ))
                        {
                            lock (lockObject)
                            {
                                // 核心算法：通过反正切函数 Atan2(高度差, 深度) 算出弧度，并转成角度
                                pitchOffsetAngle = Mathf.Atan2(realDy, currentZ) * Mathf.Rad2Deg;
                            }
                        }
                        client.Close();
                        continue;
                    }

                    // 3. 清空画面指令
                    if (data.Contains("CLEAR"))
                    {
                        lock (lockObject)
                        {
                            shouldClear = true;
                            hasNewData = true;
                        }
                        client.Close();
                        continue;
                    }

                    // 4. 校准前方指令 (键盘按 R 键)
                    if (data.Contains("RESET"))
                    {
                        lock (lockObject)
                        {
                            shouldResetRotation = true;
                            hasNewData = true;
                        }
                        client.Close();
                        continue;
                    }

                    // 5. 钉地切换指令 (键盘按空格键)
                    if (data.Contains("TOGGLE_NAIL"))
                    {
                        lock (lockObject)
                        {
                            shouldToggleNail = true;
                            hasNewData = true;
                        }
                        client.Close();
                        continue;
                    }

                    // 6. 常规轨迹点数组解析
                    string[] lines = data.Split(new char[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                    Vector3[] points = new Vector3[lines.Length];
                    int count = 0;

                    foreach (string line in lines)
                    {
                        string[] xyz = line.Split(',');
                        if (xyz.Length == 3)
                        {
                            if (float.TryParse(xyz[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x) &&
                                float.TryParse(xyz[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y) &&
                                float.TryParse(xyz[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z))
                            {
                                // ✨ 强制保证纵向距离 z 为正数，确保始终朝向正前方延伸
                                points[count] = new Vector3(x, y, Mathf.Abs(z));
                                count++;
                            }
                        }
                    }

                    if (count > 0)
                    {
                        lock (lockObject)
                        {
                            receivedPoints = new Vector3[count];
                            Array.Copy(points, receivedPoints, count);
                            shouldClear = false;
                            hasNewData = true;
                        }
                    }
                }
                client.Close();
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("接收数据异常: " + e.Message);
            }
        }
    }

    void Update()
    {
        if (hasNewData)
        {
            lock (lockObject)
            {
                if (shouldToggleNail)
                {
                    isNailedToGround = !isNailedToGround;

                    if (isNailedToGround && Camera.main != null)
                    {
                        Vector3 camPos = Camera.main.transform.position;
                        nailedWorldPosition = new Vector3(camPos.x, camPos.y - chestDownOffset, camPos.z);
                    }
                    shouldToggleNail = false;
                }

                if (shouldResetRotation)
                {
                    isRotationLocked = false;

                    // ✨ 修复2：当收到 RESET 或手柄复位时，同步重置激光雷达脚本 (LiDARSimpleTracker) 的基准原点！
                    if (LiDARSimpleTracker.Instance != null)
                    {
                        LiDARSimpleTracker.Instance.ResetOrigin();
                    }

                    shouldResetRotation = false;
                }

                if (shouldClear)
                {
                    if (lineRenderer != null)
                    {
                        lineRenderer.positionCount = 0;
                        lineRenderer.enabled = false;
                    }
                    TCPSpeedReceiver.SetVisibility(false);

                    shouldClear = false;
                    receivedPoints = null;
                    isNailedToGround = false;
                    currentBlinkTimer = 0f;
                    hasNewData = false;
                    return;
                }
                hasNewData = false;
            }
        }

        // 渲染核心
        if (lineRenderer != null && receivedPoints != null && receivedPoints.Length > 0)
        {
            bool isVisibleThisFrame = true;
            if (enableBlinking)
            {
                currentBlinkTimer += Time.deltaTime;
                if (currentBlinkTimer >= blinkInterval)
                {
                    currentBlinkTimer -= blinkInterval;
                }
                isVisibleThisFrame = (currentBlinkTimer <= showDuration);
            }

            lineRenderer.enabled = isVisibleThisFrame;

            if (Camera.main != null)
            {
                Transform cameraTransform = Camera.main.transform;
                Vector3 camPos = cameraTransform.position;
                Vector3 camEuler = cameraTransform.eulerAngles;

                // ✨ 修复3：用水平面投影向量提取头显正前方，彻底解决低头/抬头或复位时的 180° 翻转问题
                if (!isRotationLocked)
                {
                    Vector3 flatForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
                    if (flatForward.sqrMagnitude > 0.001f)
                    {
                        lockedWorldRotation = Quaternion.LookRotation(flatForward, Vector3.up);
                    }
                    else
                    {
                        lockedWorldRotation = Quaternion.Euler(0f, camEuler.y, 0f);
                    }

                    // 重置方向时，如果处于钉地模式，同步把钉地起点拉回当前头显正下方
                    nailedWorldPosition = new Vector3(camPos.x, camPos.y - chestDownOffset, camPos.z);
                    isRotationLocked = true;
                }

                Vector3 currentWorldPosition;
                if (isNailedToGround)
                {
                    float moveDistanceThisFrame = backwardSpeed * Time.deltaTime;
                    nailedWorldPosition -= lockedWorldRotation * Vector3.forward * moveDistanceThisFrame;
                    currentWorldPosition = nailedWorldPosition;
                }
                else
                {
                    currentWorldPosition = new Vector3(camPos.x, camPos.y - chestDownOffset, camPos.z);
                }

                // 将算好的俯仰角 pitchOffsetAngle 叠加到轨迹线的 X 轴旋转上
                Quaternion currentWorldRotation = lockedWorldRotation * Quaternion.Euler(pitchOffsetAngle, 0f, 0f);

                Matrix4x4 followMatrix = Matrix4x4.TRS(currentWorldPosition, currentWorldRotation, Vector3.one);
                Matrix4x4 currentLocalToWorldMatrix = lineRenderer.transform.localToWorldMatrix;
                Matrix4x4 worldToLocalMatrix = currentLocalToWorldMatrix.inverse;

                Vector3[] dynamicLocalPoints = new Vector3[receivedPoints.Length];
                for (int i = 0; i < receivedPoints.Length; i++)
                {
                    Vector3 worldPt = followMatrix.MultiplyPoint3x4(receivedPoints[i]);
                    Vector3 localPt = worldToLocalMatrix.MultiplyPoint3x4(worldPt);
                    localPt.x += x_offset;
                    dynamicLocalPoints[i] = localPt;
                }

                lineRenderer.positionCount = dynamicLocalPoints.Length;
                lineRenderer.SetPositions(dynamicLocalPoints);

                Vector3 worldEndPoint = followMatrix.MultiplyPoint3x4(receivedPoints[receivedPoints.Length - 1]);
                Vector3 localEndPoint = worldToLocalMatrix.MultiplyPoint3x4(worldEndPoint);
                localEndPoint.x += x_offset;

                TCPSpeedReceiver.SetFollowPosition(currentLocalToWorldMatrix.MultiplyPoint3x4(localEndPoint));
                TCPSpeedReceiver.SetVisibility(isVisibleThisFrame);
            }
        }
        else
        {
            if (lineRenderer != null) lineRenderer.enabled = false;
        }
    }

    void OnApplicationQuit()
    {
        if (OVRManager.display != null)
        {
            OVRManager.display.RecenteredPose -= OnHeadsetRecentered;
        }
        if (listener != null) listener.Stop();
    }
}