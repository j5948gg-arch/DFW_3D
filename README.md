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
1. 用 **Unity Hub** 安裝 Unity **2021.3 LTS 以上**，並勾選 **WebGL Build Support** 模組。
2. Unity Hub → **Add → Add project from disk** → 選 `unity/DafuwonUnity`（第一次開會下載套件，要幾分鐘）。
   已經有自己的 Unity 專案的話，把 `unity/DafuwonUnity/Assets/` 裡的內容（含 `Editor/`、`Plugins/`、`WebGLTemplates/`、`Resources/`、`Scripts/`、`link.xml`）複製進去覆蓋。
3. （可選）3D 角色模型放 `Assets/StreamingAssets/3D/<資料夾>/`，只留跑步的 `.glb` 和 `.png`。**沒放也能玩**，棋子會用 2D 圖。模型授權請自行確認。
4. Unity 選單 **大富翁 → 打包網頁版（WebGL）→ server/public**，按「開始」。第一次要 5～15 分鐘。
   它會自動建立場景、套用 WebGL 設定（Gzip 壓縮、模板、精簡程式碼），並把結果放進 `server/public/`。
5. （可選）本機試玩：
   ```bash
   cd server
   npm install
   npm start        # 開 http://localhost:3000
   ```
6. `git add .`、`git commit`、`git push` → Render 自動重新部署 → 網址 `/` 變成 3D 版。

> 如果選單沒出現：Unity 的 Console 有紅色編譯錯誤，把訊息貼給我。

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
