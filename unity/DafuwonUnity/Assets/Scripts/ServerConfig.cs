using System.IO;
using UnityEngine;

namespace Dafuwon
{
    // 官方伺服器的預設網址。
    // 玩家下載遊戲後打開就自動連這個網址，不用自己填；想連別的伺服器（自架）才需要在遊戲裡改。
    public static class ServerConfig
    {
        // 找不到 server.txt 時用的備用網址（發佈前請改成你自己的 Render 網址）
        public const string Fallback = "wss://dafuwon-3d.onrender.com";

        // 讀 StreamingAssets/server.txt 的第一行有效內容：改檔案就能換伺服器，不用重新打包
        public static string Official()
        {
#if !(UNITY_WEBGL && !UNITY_EDITOR)
            try
            {
                string p = Path.Combine(Application.streamingAssetsPath, "server.txt");
                if (File.Exists(p))
                    foreach (var line in File.ReadAllLines(p))
                    {
                        var t = line.Trim();
                        if (t.Length > 0 && !t.StartsWith("#")) return Normalize(t);
                    }
            }
            catch { }
#endif
            return Fallback;
        }

        // 容許使用者貼 https://...、少打 wss://、結尾多斜線
        public static string Normalize(string url)
        {
            url = (url ?? "").Trim().TrimEnd('/');
            if (url.Length == 0) return url;
            if (url.StartsWith("https://")) url = "wss://" + url.Substring(8);
            else if (url.StartsWith("http://")) url = "ws://" + url.Substring(7);
            else if (!url.StartsWith("ws://") && !url.StartsWith("wss://"))
                url = (url.StartsWith("localhost") || url.StartsWith("127.") || url.StartsWith("192.168.") ? "ws://" : "wss://") + url;
            return url;
        }

        public static string HttpOf(string wsUrl)
        {
            return (wsUrl ?? "").Replace("wss://", "https://").Replace("ws://", "http://").TrimEnd('/');
        }
    }
}
