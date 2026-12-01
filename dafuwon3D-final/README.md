# 世界大富翁 3D（Unity 客戶端 + 連線伺服器）— 含 WebGL 網頁版

```
dafuwon3D/
├─ server/                 ← 連線伺服器（Node.js + ws），部署到 Render 的就是這個資料夾
│   ├─ server.js engine.js ai.js map.js   遊戲規則、AI、地圖（與 2D v28 版同一套）
│   ├─ img/                2D 棋子圖（Unity 沒放 3D 角色時的備用頭像）
│   ├─ public/             ← Unity WebGL 網頁版的 Build 輸出放這裡（含 StreamingAssets/3D 角色）
│   └─ package.json
├─ unity/DafuwonUnity/     ← Unity 客戶端的程式（Assets/Scripts、Assets/Resources/mapdata.json）
├─ render.yaml             ← Render 的自動設定（可選）
└─ README.md
```

Unity 客戶端（v10）和伺服器（v28）透過 WebSocket 溝通。伺服器負責規則與狀態，同時把 `server/public/` 裡的 **Unity WebGL 網頁版**當成網站提供：玩家用瀏覽器打開 Render 的網址就能玩，遊戲會自動連到同一個網址。
（`public/` 還沒放入 WebGL 輸出時，打開網址只會看到一行狀態文字，這是正常的。）

**怎麼做出網頁版：看 `unity/DafuwonUnity/README-WEBGL.md`。**

---

## 一、上傳到 GitHub

1. 到 <https://github.com/new> 建立一個新的 repository（例如叫 `dafuwon3D`，Public 或 Private 都可以，**不要**勾選 Add a README）。
2. 解壓縮 `dafuwon3D.zip`，把**裡面的所有東西**（`server`、`unity`、`render.yaml`、`README.md`、`.gitignore`）放上去，二選一：
   - **網頁拖曳**：在新 repo 頁面點 *uploading an existing file*，把這些檔案與資料夾拖進去，按 *Commit changes*。（網頁一次最多 100 個檔案，若提示超過，分兩批上傳，或改用下面的指令。）
   - **指令**（電腦要裝 git）：
     ```bash
     cd dafuwon3D
     git init
     git add .
     git commit -m "dafuwon 3D"
     git branch -M main
     git remote add origin https://github.com/你的帳號/dafuwon3D.git
     git push -u origin main
     ```
3. 確認 GitHub 上看得到 `server/server.js`、`server/package.json`、`render.yaml`。

## 二、部署到 Render

### 方法 A：手動建立（最直覺）
1. 登入 <https://render.com>（可用 GitHub 帳號登入），按 **New → Web Service**。
2. 選 **Build and deploy from a Git repository**，授權並選擇剛剛的 `dafuwon3D` repo。
3. 填設定：

   | 欄位 | 填這個 |
   |---|---|
   | Name | 隨便取，例如 `dafuwon-3d`（網址會是 `https://dafuwon-3d.onrender.com`；名字被用掉會自動加字尾，以畫面顯示的為準） |
   | Region | Singapore（離台灣最近） |
   | Branch | `main` |
   | **Root Directory** | `server` |
   | Runtime | Node |
   | Build Command | `npm install` |
   | Start Command | `npm start` |
   | Instance Type | Free（先試用）或 Starter |

4. 按 **Create Web Service**，等 Logs 出現 `世界大富翁 3D 連線伺服器：port ...` 與 *Your service is live* 就成功了。
5. 用瀏覽器打開 `https://你的網址.onrender.com/healthz`，看到 `{"ok":true,...}` 代表伺服器正常。

### 方法 B：Blueprint（用 render.yaml 自動設定）
Render 後台 **New → Blueprint**，選這個 repo，它會讀取 `render.yaml` 自動建立同樣的服務。

## 三、Unity 怎麼連線
### 網頁版（建議）
直接用瀏覽器開 `https://你的網址.onrender.com`，不用填任何伺服器；把這個網址傳給朋友即可。

### 桌面版 Unity 程式
遊戲連線畫面的「伺服器」欄位填：

```
wss://你的網址.onrender.com
```

注意是 **`wss://`**（有 s）、**不要**加埠號 `:3000`、結尾不用斜線。把這個網址和房間號碼給朋友，大家都用 Unity 版連同一個網址就能一起玩。

## 四、免費方案要知道的事
- **休眠**：Free 服務 15 分鐘沒有任何連線就會休眠，下次連線要等約 30～60 秒喚醒。第一次連線若逾時，先用瀏覽器打開 `/healthz` 等它醒來，再重新連線。遊戲進行中因為有心跳（每 25 秒），不會休眠。
- **房間存在記憶體裡**：服務重啟（休眠後喚醒、重新部署、Render 維護）後，所有房間與進行中的遊戲都會消失。`autoDeploy` 開著時，每次 push 到 GitHub 都會重啟，朋友在玩的時候先不要 push。
- 想要不休眠、不被打斷：Instance Type 改成 Starter（付費）。
- 不需要資料庫、不需要設定環境變數；Render 會自動提供 `PORT`，程式已經支援。

## 五、改了地圖要同步 Unity
改 `server/map.js`（新增地圖、改格子或地名）之後，到 `unity/DafuwonUnity` 執行一次：

```bash
node Tools/exportmap.js ../../server/map.js Assets/Resources/mapdata.json
```

再把新的 `mapdata.json` 放回 Unity 專案、重新 build。目前包含的 `mapdata.json` 已與 `server/map.js` 一致（已驗證）。

## 六、本機測試（可選）
```bash
cd server
npm install
npm start          # 預設 http://localhost:3000
```
Unity 伺服器欄位填 `ws://localhost:3000`。

## Unity 專案怎麼用
詳見 `unity/DafuwonUnity/README.md`（把 Scripts 與 Resources 放進你的 Unity 專案、3D 角色模型放 `Assets/StreamingAssets/3D/`）。

## 七、把 WebGL 網頁版放上 GitHub 的注意事項
- `server/public/` 要包含 `index.html`、`Build/`、`StreamingAssets/`（約 60～80MB）。GitHub **網頁拖曳**單檔上限 25MB、一次最多 100 個檔案，Build 裡的 `.wasm.gz` 可能超過，建議改用 **GitHub Desktop** 或 `git push`（單檔上限 100MB）。
- 打包時請選 **Gzip** 壓縮（見 `README-WEBGL.md`），伺服器會自動加上 `Content-Encoding`。
- 每次更新遊戲：重新 Build → 覆蓋 `server/public/` → commit & push → Render 自動重新部署（進行中的遊戲會中斷）。
- 角色模型每位約 3.7MB，玩家第一次看到某位角色時才下載；免費方案頻寬足夠，但人很多時可以考慮升級。
