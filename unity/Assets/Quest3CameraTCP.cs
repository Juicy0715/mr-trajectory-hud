using System;
using System.Net.Sockets;
using System.Threading;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Meta.XR;


public class QuestCameraTCP : MonoBehaviour
{

    [Header("Passthrough Camera")]
    public PassthroughCameraAccess camera;


    [Header("Python TCP")]
    public string serverIP = "192.168.100.146";

    public int port = 50000;



    TcpClient client;

    NetworkStream stream;


    bool connected = false;



    [Header("发送设置")]
    public int sendFPS = 15;

    float timer;



    void Start()
    {

        Thread t =
        new Thread(
            ConnectServer
        );

        t.Start();

    }



    void ConnectServer()
    {

        try
        {

            Debug.Log(
            "正在连接Python..."
            );


            client =
            new TcpClient();


            client.Connect(
                serverIP,
                port
            );


            stream =
            client.GetStream();


            connected = true;


            Debug.Log(
            "TCP连接成功"
            );


        }
        catch (Exception e)
        {

            Debug.LogError(
            "TCP失败:"
            + e.Message
            );

        }

    }



    void Update()
    {


        if (!connected)
            return;



        timer += Time.deltaTime;


        if (timer < 1f / sendFPS)
            return;


        timer = 0;



        GetCameraFrame();


    }




    void GetCameraFrame()
    {


        if (camera == null)
        {
            Debug.LogError(
            "没有绑定PassthroughCameraAccess"
            );

            return;
        }



        Texture tex =
        camera.GetTexture();



        if (tex == null)
        {

            Debug.Log(
            "等待相机启动"
            );

            return;

        }



        AsyncGPUReadback.Request(
            tex,
            0,
            TextureFormat.RGBA32,
            OnGPUComplete
        );


    }




    void OnGPUComplete(
    AsyncGPUReadbackRequest request)
    {


        if (request.hasError)
        {

            Debug.Log(
            "GPU读取失败"
            );

            return;

        }



        NativeArray<byte> data =
        request.GetData<byte>();


        int width =
        camera.CurrentResolution.x;


        int height =
        camera.CurrentResolution.y;



        Texture2D tex =
        new Texture2D(
            width,
            height,
            TextureFormat.RGBA32,
            false
        );



        tex.LoadRawTextureData(
            data
        );


        tex.Apply();



        // JPEG压缩
        byte[] jpg =
        tex.EncodeToJPG(
            50
        );



        Destroy(tex);



        SendImage(jpg);



    }




    void SendImage(
    byte[] image)
    {

        if (!connected)
            return;


        try
        {


            // 先发送图片长度
            byte[] length =
            BitConverter.GetBytes(
                image.Length
            );


            stream.Write(
                length,
                0,
                4
            );


            // 再发送图片
            stream.Write(
                image,
                0,
                image.Length
            );


        }
        catch (Exception e)
        {

            Debug.LogError(
            "发送失败:"
            + e.Message
            );

            connected = false;

        }


    }





    private void OnApplicationQuit()
    {

        connected = false;


        if (stream != null)
            stream.Close();


        if (client != null)
            client.Close();

    }

}