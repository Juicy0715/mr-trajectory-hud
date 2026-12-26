using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

public class LiDARSimpleTracker : MonoBehaviour
{
    public static LiDARSimpleTracker Instance; // ✨ 新增：方便 Line.cs 按 R 键时同步调用重置

    [Header("网络端口")]
    public int port = 5005;

    [Header("目标绑定")]
    [Tooltip("代表前方车辆/目标的 3D 物体（例如 Sphere 小球）")]
    public Transform vehicleMarker;

    [Tooltip("VR 中心相机（主相机），用于确定初始化时的眼睛原点")]
    public Transform vrCamera;

    [Header("姿态与高度校准")]
    [Tooltip("胸口/视角高度偏移（单位：米）。0 = 以眼睛正前方为基准，0.4 = 往下 40cm")]
    public float chestDownOffset = 0.0f;

    [Tooltip("水平 X 轴校准偏移量（单位：米）")]
    public float x_offset = 0.0f;

    [Header("原点锁定 (关键功能)")]
    [Tooltip("勾选后：小球会固定在校准那一刻的正前方；取消勾选：小球永远实时跟随眼睛正前方")]
    public bool lockToWorldOrigin = true;

    private UdpClient udpClient;
    private Thread receiveThread;
    private Vector3 latestPoint;
    private bool hasNewData = false;
    private readonly object lockObject = new object();

    // 固定的世界参考原点
    private Vector3 originPosition;
    private Quaternion originRotation;
    private bool isOriginSet = false;

    [System.Serializable]
    public class PointData
    {
        public float x;
        public float y;
        public float z;
    }

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        if (vrCamera == null && Camera.main != null)
        {
            vrCamera = Camera.main.transform;
        }

        // ✨ 修复：监听 Quest 3 手柄长按 Meta 键复位事件，一旦手柄复位，自动重新对齐正前方！
        if (OVRManager.display != null)
        {
            OVRManager.display.RecenteredPose += ResetOrigin;
        }

        receiveThread = new Thread(ReceiveUDP) { IsBackground = true };
        receiveThread.Start();
    }

    /// <summary>
    /// 重置/重新校准基准原点（将当前眼睛所在位置和水平正前方设为原点）
    /// </summary>
    public void ResetOrigin()
    {
        if (vrCamera == null && Camera.main != null) vrCamera = Camera.main.transform;

        if (vrCamera != null)
        {
            Vector3 camPos = vrCamera.position;
            originPosition = new Vector3(camPos.x, camPos.y - chestDownOffset, camPos.z);

            // ✨ 修复：使用水平面投影提取头显正前方，彻底杜绝欧拉角翻转偏航
            Vector3 flatForward = Vector3.ProjectOnPlane(vrCamera.forward, Vector3.up).normalized;
            if (flatForward.sqrMagnitude > 0.001f)
            {
                originRotation = Quaternion.LookRotation(flatForward, Vector3.up);
            }
            else
            {
                originRotation = Quaternion.Euler(0f, vrCamera.eulerAngles.y, 0f);
            }

            isOriginSet = true;
            Debug.Log("已重置激光雷达基准原点为当前眼睛正前方！");
        }
    }

    private void ReceiveUDP()
    {
        udpClient = new UdpClient(port);
        IPEndPoint endPoint = new IPEndPoint(IPAddress.Any, 0);

        while (true)
        {
            try
            {
                byte[] data = udpClient.Receive(ref endPoint);
                string json = Encoding.UTF8.GetString(data);
                PointData p = JsonUtility.FromJson<PointData>(json);

                lock (lockObject)
                {
                    latestPoint = new Vector3(p.x, p.y, p.z);
                    hasNewData = true;
                }
            }
            catch { }
        }
    }

    void Update()
    {
        // 等收到第一帧雷达数据且相机就绪时再初始化原点，避免第1帧头显未就绪锁死在 0 度
        if (!isOriginSet && vrCamera != null && Time.time > 1.0f)
        {
            ResetOrigin();
        }

        if (hasNewData)
        {
            lock (lockObject)
            {
                if (vehicleMarker != null && vrCamera != null)
                {
                    if (!isOriginSet) ResetOrigin();

                    Vector3 basePos;
                    Quaternion baseRot;

                    if (lockToWorldOrigin)
                    {
                        basePos = originPosition;
                        baseRot = originRotation;
                    }
                    else
                    {
                        Vector3 camPos = vrCamera.position;
                        basePos = new Vector3(camPos.x, camPos.y - chestDownOffset, camPos.z);
                        Vector3 flatForward = Vector3.ProjectOnPlane(vrCamera.forward, Vector3.up).normalized;
                        baseRot = Quaternion.LookRotation(flatForward, Vector3.up);
                    }

                    
                    Vector3 localOffset = new Vector3(
                        latestPoint.x + x_offset,
                        latestPoint.z,
                        latestPoint.y
                    );

                    // 计算绝对世界空间位置
                    vehicleMarker.position = basePos + (baseRot * localOffset);
                }
                hasNewData = false;
            }
        }
    }

    void OnApplicationQuit()
    {
        if (OVRManager.display != null) OVRManager.display.RecenteredPose -= ResetOrigin;
        if (receiveThread != null && receiveThread.IsAlive) receiveThread.Abort();
        if (udpClient != null) udpClient.Close();
    }
}