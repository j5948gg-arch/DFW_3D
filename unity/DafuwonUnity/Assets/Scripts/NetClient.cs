using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Dafuwon
{
    // 用 .NET 內建的 ClientWebSocket 連到 server.js（PC／Mac／Android／iOS 可用；WebGL 不支援）。
    // 背景執行緒收到的訊息先放進佇列，在 Update() 裡（主執行緒）才通知外部，避免在別的執行緒碰 Unity 物件。
    public class NetClient : MonoBehaviour
    {
        public event Action<string> OnMessage;
        public event Action OnOpen;
        public event Action<string> OnClose;   // 參數：原因（可能為空）

        readonly ConcurrentQueue<string> inbox = new ConcurrentQueue<string>();
        readonly SemaphoreSlim sendLock = new SemaphoreSlim(1, 1);
        ClientWebSocket ws;
        CancellationTokenSource cts;

        const string EV_OPEN = "\u0001open";
        const string EV_CLOSE = "\u0001close";
        const string EV_ERR = "\u0001err:";

        public bool Connected { get { return ws != null && ws.State == WebSocketState.Open; } }

        public void Connect(string url)
        {
            Disconnect();
            cts = new CancellationTokenSource();
            ws = new ClientWebSocket();
            var _ = RunAsync(ws, url, cts.Token);
        }

        public void Disconnect()
        {
            if (cts != null) { try { cts.Cancel(); } catch { } cts = null; }
            if (ws != null) { try { ws.Abort(); ws.Dispose(); } catch { } ws = null; }
        }

        async Task RunAsync(ClientWebSocket sock, string url, CancellationToken ct)
        {
            string reason = "";
            try
            {
                await sock.ConnectAsync(new Uri(url), ct);
                inbox.Enqueue(EV_OPEN);
                var buf = new byte[16384];
                var ms = new MemoryStream();   // 先收齊整則訊息的位元組再解碼，避免中文字被切在兩段中間
                while (sock.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    var res = await sock.ReceiveAsync(new ArraySegment<byte>(buf), ct);
                    if (res.MessageType == WebSocketMessageType.Close) break;
                    ms.Write(buf, 0, res.Count);
                    if (res.EndOfMessage)
                    {
                        inbox.Enqueue(Encoding.UTF8.GetString(ms.ToArray()));
                        ms.SetLength(0);
                    }
                }
            }
            catch (Exception e)
            {
                if (!ct.IsCancellationRequested) reason = e.Message;
            }
            finally
            {
                if (!ct.IsCancellationRequested) inbox.Enqueue(EV_CLOSE + reason);
            }
        }

        public async void Send(string json)
        {
            var sock = ws;
            if (sock == null || sock.State != WebSocketState.Open) return;
            var bytes = Encoding.UTF8.GetBytes(json);
            await sendLock.WaitAsync();   // ClientWebSocket 同一時間只能有一個 SendAsync
            try
            {
                await sock.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Send failed: " + e.Message);
            }
            finally
            {
                sendLock.Release();
            }
        }

        void Update()
        {
            string m;
            int guard = 0;
            while (guard++ < 64 && inbox.TryDequeue(out m))
            {
                if (m == EV_OPEN) { if (OnOpen != null) OnOpen(); }
                else if (m.StartsWith(EV_CLOSE)) { if (OnClose != null) OnClose(m.Substring(EV_CLOSE.Length)); }
                else if (m.StartsWith(EV_ERR)) { Debug.LogWarning(m.Substring(EV_ERR.Length)); }
                else if (OnMessage != null) OnMessage(m);
            }
        }

        void OnDestroy() { Disconnect(); }
    }
}
