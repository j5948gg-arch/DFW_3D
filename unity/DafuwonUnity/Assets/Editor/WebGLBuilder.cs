#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Dafuwon.EditorTools
{
    // 一鍵打包網頁版：Unity 選單「大富翁 → 打包網頁版（WebGL）→ server/public」
    // 會自動：建立場景（只有一個 GameController）、套用 WebGL 設定、打包、把結果放進 repo 的 server/public/。
    public static class WebGLBuilder
    {
        const string ScenePath = "Assets/Scenes/Main.unity";

        [MenuItem("大富翁/打包網頁版（WebGL）→ server/public")]
        public static void BuildToServerPublic()
        {
            // 專案在 <repo>/unity/DafuwonUnity，所以 Assets 往上三層就是 repo 根目錄
            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../server/public"));
            if (!Directory.Exists(Path.GetDirectoryName(outDir)))
            {
                outDir = EditorUtility.OpenFolderPanel("找不到 server 資料夾，請選擇輸出位置（通常是 repo 的 server/public）", "", "");
                if (string.IsNullOrEmpty(outDir)) return;
            }
            Directory.CreateDirectory(outDir);

            if (!EditorUtility.DisplayDialog("打包網頁版",
                "會把結果放進：\n" + outDir + "\n\n裡面舊的 Build、StreamingAssets、index.html 會被取代。\n第一次打包要 5～15 分鐘，請不要關閉 Unity。",
                "開始", "取消")) return;

            if (FixInputHandling())
            {
                if (EditorUtility.DisplayDialog("需要重新啟動 Unity",
                    "已把 Active Input Handling 改成「Both」（程式需要舊版 Input）。\n這項設定要重新啟動 Unity 才會生效。\n\n按「重新啟動」後，再執行一次打包選單即可。",
                    "重新啟動", "稍後自己重啟"))
                    EditorApplication.OpenProject(Directory.GetCurrentDirectory());
                return;
            }

            try
            {
                EnsureScene();
                ApplySettings();

                string tmp = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/DafuwonWebBuild"));
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);

                var opts = new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = tmp,
                    target = BuildTarget.WebGL,
                    options = BuildOptions.None
                };
                BuildReport report = BuildPipeline.BuildPlayer(opts);
                if (report.summary.result != BuildResult.Succeeded)
                {
                    EditorUtility.DisplayDialog("打包失敗", "結果：" + report.summary.result + "\n請看 Console 的紅字訊息。", "好");
                    return;
                }

                // 清掉舊的輸出（保留 .gitkeep），再把新的放進去
                foreach (var name in new[] { "Build", "StreamingAssets", "TemplateData" })
                {
                    string d = Path.Combine(outDir, name);
                    if (Directory.Exists(d)) Directory.Delete(d, true);
                }
                string idx = Path.Combine(outDir, "index.html");
                if (File.Exists(idx)) File.Delete(idx);
                CopyDir(tmp, outDir);

                EditorUtility.DisplayDialog("打包完成",
                    "已放進：\n" + outDir + "\n\n接下來：commit 並 push 到 GitHub，Render 會自動重新部署。\n（想先在本機試玩：到 server 資料夾執行 npm install、npm start，開 http://localhost:3000）", "好");
                EditorUtility.RevealInFinder(Path.Combine(outDir, "index.html"));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog("打包時發生錯誤", e.Message, "好");
            }
        }

        static void EnsureScene()
        {
            Directory.CreateDirectory("Assets/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("Game");
            go.AddComponent<GameController>();   // 其餘（攝影機、介面、棋盤）由 GameController 自動建立
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        static void ApplySettings()
        {
            PlayerSettings.WebGL.template = "PROJECT:Dafuwon";                       // Assets/WebGLTemplates/Dafuwon
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;    // 伺服器會自動加 Content-Encoding
            PlayerSettings.WebGL.decompressionFallback = false;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Low);
            PlayerSettings.runInBackground = true;
            PlayerSettings.defaultWebScreenWidth = 1280;
            PlayerSettings.defaultWebScreenHeight = 720;
            PlayerSettings.productName = "世界大富翁";
        }

        // 程式使用舊的 UnityEngine.Input。Unity 6 新專案預設只開「新 Input System」，會在執行時出錯，
        // 所以要改成 Both（2）。這項設定要重新啟動 Unity 才會生效。回傳 true = 剛剛改了、需要重啟。
        static bool FixInputHandling()
        {
            try
            {
                var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
                if (assets == null || assets.Length == 0) return false;
                var so = new SerializedObject(assets[0]);
                var p = so.FindProperty("activeInputHandler");
                if (p == null || p.intValue != 1) return false;   // 0 = 舊版、2 = 兩者都開：不用改
                p.intValue = 2;
                so.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
                return true;
            }
            catch { return false; }
        }

        static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            foreach (var d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
        }
    }
}
#endif
