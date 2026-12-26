using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using TMPro;
using UnityEngine;

public class TCPSpeedReceiver : MonoBehaviour
{
    [Header("TCP Settings")]
    public int port = 50002;

    [Header("UI Settings")]
    public TextMeshProUGUI speedText; // 你的 Speed TextMeshPro 组件

    //UI 外层的 Canvas 或 GameObject，用于整体控制隐藏、显示和世界空间位置移动
    [Header("Position & Visibility Settings")]
    public GameObject speedCanvasObject;
    public float heightOffset = 1.0f; // 悬浮在轨迹上方的高度

    TcpListener listener;
    Thread receiveThread;

    string displayString = "";
    bool hasNewData = false;
    private readonly object lockObject = new object(); // 🔒 线程锁

    //静态变量，方便轨迹脚本（TCPLineReceiver）通知它“显示”、“隐藏”或“移动”
    private static bool isVisible = true;
    private static Vector3 targetWorldPosition = Vector3.zero;

    void Start()
    {
        StartServer();

        // 容错：如果你在 Inspector 窗口里漏了拖拽 speedCanvasObject，默认使用当前挂载的物体
        if (speedCanvasObject == null)
        {
            speedCanvasObject = this.gameObject;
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

            Debug.Log("TCP 速度服务器已启动，端口: " + port);
        }
        catch (Exception e)
        {
            Debug.Log("TCP 启动错误: " + e.Message);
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

                byte[] buffer = new byte[1024];
                int length = stream.Read(buffer, 0, buffer.Length);

                if (length > 0)
                {
                    string data = Encoding.UTF8.GetString(buffer, 0, length);

                    //直接把 Python 发来的整个字符串（含单位）存下来
                    lock (lockObject)
                    {
                        displayString = data;
                        hasNewData = true;
                    }
                }
                client.Close();
            }
            catch (Exception e)
            {
                Debug.LogWarning("速度接收异常: " + e.Message);
            }
        }
    }

    void Update()
    {
        // 1. 处理显示与隐藏的状态切换
        if (speedCanvasObject != null)
        {
            if (speedCanvasObject.activeSelf != isVisible)
            {
                speedCanvasObject.SetActive(isVisible);
            }
        }

        // 2. 如果当前需要显示，并且有了轨迹的终点位置，就跟随移动且固定视觉大小
        if (isVisible && targetWorldPosition != Vector3.zero && speedCanvasObject != null)
        {
            // 设置世界坐标（轨迹终点位置 + 向上偏移量）
            speedCanvasObject.transform.position = targetWorldPosition + new Vector3(0, heightOffset, 0);

            if (Camera.main != null)
            {
                Transform camTransform = Camera.main.transform;

                //始终让面板正对 VR 眼镜，防止侧面看字变扁
                speedCanvasObject.transform.LookAt(speedCanvasObject.transform.position + camTransform.forward);

                //消除近大远小，固定画面大小
                //计算速度面板到眼镜的物理距离
                float distance = Vector3.Distance(speedCanvasObject.transform.position, camTransform.position);

                // 基础缩放系数（微调这个值，0.002 代表在 1 米远时你想要的 UI 缩放大小）
                float baseScale = 0.002f;

                // 根据距离等比例放大/缩小，确保在视线里绝对大小恒定
                float currentScale = distance * baseScale;
                speedCanvasObject.transform.localScale = new Vector3(currentScale, currentScale, currentScale);
            }
        }

        //线程锁：主线程安全刷新文字 UI
        if (hasNewData)
        {
            lock (lockObject)
            {
                if (speedText != null)
                {
                    speedText.text = displayString;
                }
                hasNewData = false;
            }
        }
    }

    //供外部轨迹脚本（TCPLineReceiver）直接调用的公共静态方法
    public static void SetFollowPosition(Vector3 endPoint)
    {
        targetWorldPosition = endPoint;
    }
    public static void SetVisibility(bool visible)
    {
        isVisible = visible;
    }

    void OnApplicationQuit()
    {
        if (listener != null) listener.Stop();
    }
}