# F1 經理 Unity WebGL 原型

這是 Eric 的 F1 經理遊戲 Unity 版第一個原型，目標是接近 Threads 上那支
Blender + Unity F1 影片的感覺：低角度追車鏡頭、看台與維修區、速度／檔位 HUD。
玩法是經理模式：你不開車，你在維修牆指揮 Ferrari 的兩位車手。

## 現在有什麼

- Unity 6000.0.23f1 專案，內建渲染管線 + uGUI，依賴最少（不用 URP / Cinemachine / TextMeshPro）
- 程序生成的鈴鹿風賽道：主直線、第一彎、S 彎、路緣石、緩衝區、草地
- 看台（程序人群貼圖）、維修區大樓、防護網、廣告牌、起跑燈、輪胎牆、樹木、遠山、霧效與陰影
- 22 台車（11 隊 × 2），2026 風格塗裝顏色；主角車有較細的程序建模
  （車鼻、前後翼、Halo、側箱、懸吊、頭盔、後視鏡、雨燈），輪胎會轉
- 經理 HUD：計時塔、名次／圈數、檔位／時速、小地圖、車隊無線電
- 指令按鈕：進攻／平衡／保胎／進站／換位／不要競爭／鏡頭切換（追車／轉播／車載）
- 追車鏡頭 FOV 隨速度變大，帶一點震動，營造速度感

車手代碼是原型暫定名單，可在 `Assets/Scripts/RaceManager.cs` 的
`TeamNames` / `DriverCodes` / `TeamColors` 直接改。

## 在 Unity Hub 開啟

1. 安裝 Unity Hub，登入你自己的 Unity 帳號，啟用免費的 Unity Personal 授權
   （個人／小型組織過去 12 個月收入加募資低於 20 萬美元可免費使用）。
2. 在 Hub 安裝 Unity 6000.0.23f1，並勾選 **WebGL Build Support** 模組。
3. Hub → Add → 選這個資料夾（`f1-manager-unity-prototype`）。
4. 開啟專案後打開 `Assets/Scenes/Main.unity`，按 Play 即可。
   如果場景有問題，用選單 **F1 Manager → Create Main Scene** 重新產生。

## 打包 WebGL

- 本機：選單 **F1 Manager → Build WebGL**，輸出到 `build/WebGL/`。
- CI：把專案推到 GitHub 後，`.github/workflows/build-webgl.yml`
  會用 game-ci/unity-builder 打包，成品在 Actions 的 artifact 下載。

### GitHub Actions 授權設定（Eric 自己做，不要把密碼傳到聊天）

Unity Personal 授權需要一次性手動啟用，CI 需要三個 GitHub secrets：

1. 在自己電腦的 Unity Hub 登入並啟用 Personal 授權，取得 `.ulf` 授權檔
   （Windows：`C:\ProgramData\Unity\Unity_lic.ulf`；
   Mac：`/Library/Application Support/Unity/Unity_lic.ulf`；
   Linux：`~/.local/share/unity3d/Unity/Unity_lic.ulf`）。
2. 到 GitHub repo → Settings → Secrets and variables → Actions，新增：
   - `UNITY_LICENSE`：`.ulf` 檔的完整內容
   - `UNITY_EMAIL`：你的 Unity 帳號 email
   - `UNITY_PASSWORD`：你的 Unity 帳號密碼
3. 密碼只填在 GitHub secrets 裡，**不要**貼到聊天或任何檔案。

## 放到網路上，用 iPhone Safari 打開

WebGL 打包結果是一個資料夾（含 `index.html` 和 `Build/`），需要用 https 託管：

- **Netlify**：把 `build/WebGL` 資料夾拖到 Netlify Drop，或連 GitHub repo 自動部署。
  Unity 的 `.wasm` / `.data` 檔案需要正確的 Content-Encoding，
  若載入失敗，在 Netlify 加 `netlify.toml` 設定 Brotli 檔案的 header，
  或在 Unity 把 Compression Format 改成 Gzip 並啟用 Decompression Fallback（本專案已啟用 fallback）。
- **GitHub Pages**：把打包結果推到 `gh-pages` 分支即可；
  GitHub Pages 不支援自訂 header，建議用 Gzip + Decompression Fallback。

iPhone 上用 Safari 打開網址，橫向拿手機玩。第一次載入會比較久，之後有快取會快一點。

## 已知限制（老實說）

- **尚未在 Unity Editor 裡編譯驗證**：製作這份原型時，環境裡沒有 Unity Editor、
  沒有 GPU、沒有授權，只做了靜態檢查（語法括號、JSON/YAML 解析、檔案清單）。
  第一次在 Hub 開啟時若有編譯錯誤，把錯誤訊息貼回來修。
- **iPhone 效能未實測**：Unity WebGL 在行動裝置上可能效能／記憶體不足，
  原型已刻意做輕（一條賽道、程序貼圖、低多邊形），但流暢度要以你的 iPhone 實測為準。
- **賽車是程序建模佔位**：還不是影片裡那種 Blender 高細節車模，
  質感會有差距，這是下一步最值得投資的地方。
- 賽道是鈴鹿「風格」的程序曲線，不是測量級的真實賽道幾何。
- 沒有音效、沒有存檔、比賽是 12 圈原型，沒有排位賽流程。
- UI 用 Unity 內建字型，WebGL 上中文若出現缺字（豆腐字），下一步需加入中文字型資產（例如 Noto Sans TC 的子集）或改用 TextMeshPro。

## 下一步：換上 Blender 高細節車模

1. 在 Blender 建模或取得合法授權的 F1 車模，匯出 FBX/GLB，
   車頭朝 +Z、原點在車身中心地面、單位公尺（長約 5.6m）。
2. 放進 `Assets/Models/`，在 `CarFactory.CreateCar` 裡改成 Instantiate 該 prefab，
   保留四個輪胎 pivot 命名，塗裝用材質球切換 11 隊顏色。
3. 主角車用高模、其他 21 台用 LOD 低模，保住 iPhone 幀率。
4. 之後再加：URP + 後製（動態模糊、景深、泛光）、真實賽道貼圖、
   引擎聲、排位賽與賽季存檔。

## 專案結構

```
Assets/
  Scenes/Main.unity          只有一個 Bootstrap 物件，其餘全部程序生成
  Scripts/RaceManager.cs     啟動、比賽模擬、鏡頭、經理 HUD
  Scripts/TrackBuilder.cs    賽道與場景程序生成
  Scripts/CarFactory.cs      程序 F1 車模
  Editor/BuildScript.cs      建場景與 WebGL 打包（CI 入口）
Packages/manifest.json       只依賴 uGUI 與內建模組
ProjectSettings/             Unity 版本與 Build Settings
.github/workflows/           GameCI WebGL 打包
```
