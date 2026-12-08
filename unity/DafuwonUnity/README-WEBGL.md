# Unity WebGL（網頁版）打包說明

玩家直接用瀏覽器打開 Render 的網址就能玩，不用下載任何東西。遊戲檔案和連線伺服器放在同一個網址，所以遊戲會自動連到同一個網址（`https` → `wss`），玩家不用填伺服器。

## 這一版相對桌面版改了什麼
| 項目 | 原因 | 改法 |
|---|---|---|
| 連線 | 瀏覽器不能用 .NET 的 WebSocket | `NetClient.cs` 在 WebGL 改走瀏覽器自己的 WebSocket（`Assets/Plugins/WebGL/WebBridge.jslib` + `WebBridge.cs`），桌面版維持原樣 |
| 3D 角色、頭像 | 瀏覽器沒有檔案系統，不能讀 `File` | `PieceCatalog.cs` 改用網址下載，每位角色**第一次用到時才下載**（約 3.7MB），下載完成前先顯示 2D 圖，完成後自動換成 3D |
| 中文字 | 瀏覽器沒有系統字型 | 內附精簡版思源黑體繁中 `Resources/Fonts/CJK.otf`（約 3.5MB，SIL OFL 授權，含常用繁體與簡體字） |
| 輸入文字 | Unity 輸入框在網頁版不支援中文輸入法 | 點到文字輸入框時改跳出瀏覽器的輸入視窗（可用注音、拼音等輸入法）；數字欄位不受影響 |
| 儲存 | 網頁版要手動存檔 | 暱稱、識別碼寫入後會呼叫 `PlayerPrefs.Save()` |
| 打包 | IL2CPP 會把 JSON 用到的類別砍掉 | `Assets/link.xml` 保留它們 |

## 最快的方法：一鍵打包
用 Unity 開啟專案後，選單 **大富翁 → 打包網頁版（WebGL）→ server/public**，會自動完成下面所有設定並把結果放進 `server/public/`。想了解細節、或要手動打包，看下面。

## 打包步驟（手動）
適用 Unity 6 與 2021.3 LTS 以上。Unity 6 的「Build Settings」叫 **Build Profiles**，平台名稱叫 **Web**；其餘設定位置相同。另外 Unity 6 的 **Active Input Handling 必須設成 Both**（程式使用舊版 Input）。
1. Unity Hub 裡為該版本安裝 **WebGL Build Support** 模組。
2. 把這個資料夾的 `Assets/` 內容（`Scripts`、`Resources`、`Plugins`、`WebGLTemplates`、`link.xml`）複製進你的 Unity 專案，有重複的檔案直接覆蓋。
3. 3D 角色：放到 `Assets/StreamingAssets/3D/<角色資料夾>/`，每個資料夾只要留「跑步」的 `.glb`（檔名含 `run` 或 `running`）和 `.png`，**`*_rigged.glb` 刪掉**（12 位合計約 46MB）。
4. **File → Build Settings → WebGL → Switch Platform**。
5. **Player Settings**：
   - Resolution and Presentation → **WebGL Template：Dafuwon**
   - Other Settings → **Managed Stripping Level：Low**（或 Minimal）
   - Publishing Settings → **Compression Format：Gzip**；**Decompression Fallback：關閉**（伺服器已經會送正確的壓縮標頭）
   - Publishing Settings → Initial Memory Size：**256**（MB）
6. **Build**，輸出到一個空資料夾，例如 `WebBuild`。裡面會有 `index.html`、`Build/`、`StreamingAssets/`。
7. 把 `WebBuild` 裡面**所有東西**複製到 repo 的 `server/public/`（`index.html` 要直接在 `server/public/index.html`）。
8. 本機測試：
   ```bash
   cd server
   npm install
   npm start
   ```
   用瀏覽器開 <http://localhost:3000>，看到載入條 → 連線畫面 → 建房間，就沒問題。
9. 推上 GitHub，Render 會自動重新部署（見最上層 README）。

## 已知限制
- 支援桌面版 Chrome、Edge、Firefox、Safari。Unity 6 對手機瀏覽器有初步支援，但這個遊戲的操作（右鍵拖曳、滾輪、鍵盤）是為電腦設計的，手機上無法正常玩。
- 第一次載入要下載遊戲本體（約 15～30MB），之後瀏覽器會快取。
- 切到別的分頁時瀏覽器會暫停畫面，連線仍會持續收訊息；離開太久（超過 20 秒）伺服器會讓 AI 代打。
- 鍵盤：`Q`/`E` 轉視角、`WASD` 平移、`R` 重置、`F` 跟隨；這些和桌面版相同。
