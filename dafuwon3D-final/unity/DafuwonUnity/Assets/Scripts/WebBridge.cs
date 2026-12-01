using System.Runtime.InteropServices;

namespace Dafuwon
{
    // WebGL 版專用：呼叫 Assets/Plugins/WebGL/WebBridge.jslib 裡的函式。其他平台這個類別是空的。
    public static class WebBridge
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] public static extern void WsConnect(string url);
        [DllImport("__Internal")] public static extern int WsOpen();
        [DllImport("__Internal")] public static extern void WsSend(string msg);
        [DllImport("__Internal")] public static extern void WsClose();
        [DllImport("__Internal")] public static extern string WsPoll();
        [DllImport("__Internal")] public static extern string WebPrompt(string msg, string def);
        [DllImport("__Internal")] public static extern string WebOrigin();
        public const bool IsWeb = true;
#else
        public const bool IsWeb = false;
#endif
    }
}
