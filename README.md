# 世界大富翁 3D（連線版）

最多 4 人連線的大富翁，可補 AI，一個人也能玩。伺服器架在 Render，玩家用瀏覽器打開網址就能玩。

```
├─ server/                 連線伺服器（Node.js）＋ 網頁版放置處
│   ├─ server.js engine.js ai.js map.js     遊戲規則、AI、地圖
│   ├─ web2d/              2D 網頁版（備用，部署後立刻能玩）
│   ├─ public/             ← Unity 3D 網頁版（WebGL）的打包結果放這裡
│   └─ img/                棋子圖
├─ unity/DafuwonUnity/     Unity 專案（3D 客戶端）
├─ render.yaml             Render 設定（可選）
└─ README.md
```

## 打開 Render 網址會看到什麼
| `server/public/` 的狀態 | 網址 `/` 顯示 |
|---|---|
| 還沒放入 3D 網頁版（剛上傳時） | **2D 網頁版**，立刻可玩 |
| 放入 Unity 打包的 3D 網頁版 | **3D 網頁版** |

`/2d` 永遠是 2D 版。2D 與 3D 連同一個伺服器，**可以在同一個房間一起玩**。

> 3D 版是 Unity 做的，**必須在有 Unity 的電腦上打包一次**才會產生網頁檔（見第三步），這一步沒辦法靠 GitHub 或 Render 自動完成。

---

## 一、把這份檔案放上 GitHub（取代舊內容）
你的 repo 裡如果有舊的 `server/`、`unity/`，以及 `dafuwon3D-final/` 這種多包一層的資料夾，**要先刪掉再放新的**（網頁拖曳上傳不會自動刪舊檔，舊檔會留著造成混亂）。

最乾淨的做法（電腦要裝 git）：
```bash
git clone https://github.com/你的帳號/你的repo.git
cd 你的repo
git rm -r .                      # 清掉舊內容
# 把這份 zip 解壓縮後「裡面的所有東西」複製進來（README.md、server、unity、render.yaml、.gitignore）
git add .
git commit -m "dafuwon 3D: server + web client"
git push
```
不想用指令：GitHub 網頁進入舊資料夾 → 右上 `⋯` → **Delete directory**，刪完再拖曳上傳新檔。
（建議用 GitHub Desktop 或指令；網頁上傳單檔上限 25MB，之後的 3D 網頁版檔案可能超過。）

## 二、Render
- **已經有 Render 服務**：不用重建。Settings 確認 **Root Directory = `server`**，之後每次 push 會自動重新部署。
- **還沒有**：New → Web Service → 選這個 repo → Root Directory：`server`；Runtime：Node；Build：`npm install`；Start：`npm start`；Instance Type：Free。或 New → Blueprint 讀 `render.yaml`。

部署完成後：
- `https://你的網址.onrender.com/healthz` 顯示 `{"ok":true,...}` → 伺服器正常。
- `https://你的網址.onrender.com/` → 2D 網頁版（或打包後的 3D 版），可直接玩。

## 三、做出 3D 網頁版（一鍵打包）
適用 **Unity 6（6000.x）** 與 Unity 2021.3 LTS 以上。

1. **Unity Hub → Installs**，找到你的 Unity 版本，按右邊齒輪 → **Add modules** → 勾選 **Web Build Support**（Unity 2021 叫 *WebGL Build Support*）→ Install。
2. Hub → **Add → Add project from disk** → 選 `unity/DafuwonUnity`。
   - Hub 會提示專案版本和你安裝的不同（專案記錄的是 6000.0.58f2），在該專案的 **Editor Version** 下拉選你已安裝的 Unity 6，再開啟；跳出升級／變更版本視窗就按 **Continue**。
   - 第一次開啟會下載套件，要幾分鐘；跳出「Enter Safe Mode」選 **Ignore**。
   - 如果專案打不開，改成：用 Hub **New project** 建立一個 3D 專案，把 `unity/DafuwonUnity/Assets/` 裡的內容整個複製進去；再用 Package Manager 的 **Add package by name** 加入 `com.unity.nuget.newtonsoft-json`。
3. （可選）3D 角色模型放 `Assets/StreamingAssets/3D/<資料夾>/`，只留跑步的 `.glb` 和 `.png`。**沒放也能玩**，棋子會用 2D 圖。模型授權請自行確認。
4. Unity 選單 **大富翁 → 打包網頁版（WebGL）→ server/public**，按「開始」。
   - **Unity 6 第一次可能先跳出「需要重新啟動 Unity」**：程式需要舊版的 Input，工具會自動把 *Active Input Handling* 改成 *Both*，按「重新啟動」，Unity 重開後**再執行一次同一個選單**。
   - 第一次打包要 5～15 分鐘。它會自動建立場景、套用 WebGL 設定（Gzip 壓縮、模板、精簡程式碼），並把結果放進 `server/public/`。
5. （可選）本機試玩：
   ```bash
   cd server
   npm install
   npm start        # 開 http://localhost:3000
   ```
6. `git add .`、`git commit`、`git push` → Render 自動重新部署 → 網址 `/` 變成 3D 版。

### 選單沒出現／打包失敗？手動打包（Unity 6）
1. **File → Build Profiles**，左邊平台選 **Web**，按 **Switch Platform**。
2. 場景：**File → New Scene**（Empty）→ **GameObject → Create Empty** → 把 `Assets/Scripts/GameController.cs` 拖到它上面 → 存成 `Assets/Scenes/Main`；回 Build Profiles 按 **Open Scene List → Add Open Scenes**。
3. **Edit → Project Settings → Player**：
   - **Other Settings → Active Input Handling：Both**（Unity 會要求重啟）。
   - **Resolution and Presentation → WebGL Template：Dafuwon**。
   - **Publishing Settings → Compression Format：Gzip**，**Decompression Fallback** 取消勾選。
4. Build Profiles 按 **Build**，輸出資料夾選 `server/public`。

> 兩種方式都沒成功，把 Unity **Console 的紅色訊息**貼給我。

## 四、玩家怎麼玩
1. 打開 Render 網址。
2. 輸入玩家 ID，按**連線**（網頁版自動連到同一個網址，不用填伺服器）。
3. **建立房間**得到 4 位數房號 → 朋友輸入房號加入 → 房主補 AI → 開始。

## 免費方案要知道的事
- 閒置 15 分鐘會休眠，再醒來約 1 分鐘（有人在玩就不會休眠）。第一次打開網址可能要等；遊戲內建「伺服器喚醒中」提示。
- 房間存在記憶體裡，服務重啟（休眠喚醒、重新部署）後所有房間與進行中的遊戲都會消失；push 之前請確認沒人在玩。
- 每月 750 小時免費時數，一個服務全月不休眠大約剛好用完。

## 其他
- 桌面版（.exe）與 Steam：見 `unity/DafuwonUnity/README.md`；官方伺服器網址寫在 `Assets/StreamingAssets/server.txt`。
- 3D 版網頁細節與限制（中文輸入法、手機不支援等）：`unity/DafuwonUnity/README-WEBGL.md`。
- 請自行加入 `LICENSE`。**3D 角色、頭像等素材要有再散布權利才可以放上公開 repo。**
