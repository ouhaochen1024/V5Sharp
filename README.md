# V5Sharp —— Windows 通用多开器（32 / 64 位）

一个用 C# 写的 Windows 多开工具。界面的交互习惯参考了早期的 V5 多开器，
注入引擎与界面都是从零实现的：给每个实例一套独立的内核对象命名空间，
让"只允许一个实例"的程序可以同时跑多个。

- 单文件宿主（`V5多开器Pro.exe`），内嵌字体，拷走即用，无需安装运行时
- 支持 64 位与 32 位目标，自动识别、自动选择注入路线
- 覆盖五类常见的单实例限制：命名对象、进程级"杀掉旧实例"、文件锁、
  注册表标记、进程枚举
- 多开窗口管理：启动后按网格自动排列窗口、自定义标题、窗口不透明度、
  逐窗口音量（失焦自动降音量 / 只保留一个声音）、顺序启动、布局方案、排列预览
- 窗口选项：固定宽高比、高 DPI 清晰显示、跳过阴阳师登录动画、伪装模式（图标）、
  锁定窗口大小/位置、省资源模式（非前台降优先级）、记录启动时间、复位快捷键
- 账号独立环境：每个实例独立数据目录（Roaming / Local / LocalLow / 文档 / TEMP），
  由注入模块在文件层重定向，首次创建可继承现有登录配置，支持额外环境变量与账号目录管理
- 阴阳师专区：一键定位阴阳师桌面版目录并配置多开推荐项（跳过登录动画 / 16:9 / 高DPI /
  自动排列 / 自动音量 / 顺序启动 / 标题模板）；「账号与数据」页集中管理独立账号环境与
  游戏 `Documents` 配置隔离
- 系统托盘：点最小化按钮直接收进托盘；首次点关闭按钮询问是否最小化到托盘，可勾选记住选择
  （不勾选则每次关闭都会询问）；托盘图标双击恢复主界面，右键菜单可显示主界面或退出
- 附带命令行版本，便于脚本化与自测

---

## 工作原理

Windows 上大多数"只能开一个"的程序，靠的是**同名的内核对象**：互斥体、事件、
信号量、内存节、命名管道……第二个实例创建同名对象时拿到 `STATUS_OBJECT_NAME_EXISTS`，
于是认为"已经有一个我在运行"。

本工具在目标进程启动的瞬间注入一个小模块，把 `ntdll` 里创建/打开这些对象的函数
全部 hook 住，在真正进入内核之前，把对象名后面加上组号后缀：

```
实例 A: CreateMutex("App_SingleInstance") → CreateMutex("App_SingleInstanceGroup_100001")
实例 B: CreateMutex("App_SingleInstance") → CreateMutex("App_SingleInstanceGroup_100002")
        两个实例都得到"创建成功、且不冲突"的结果
```

组号通过环境变量 `ProcessGroup` 传给目标进程，子进程默认继承，因此
"启动器 → 主程序 → 它的子进程"整条链共用同一个命名空间，不需要额外配置。

被 hook 的函数（同一份源码同时编出 x86 / x64 两个 payload）：

```
NtCreateMutant / NtOpenMutant          NtCreateEvent  / NtOpenEvent
NtCreateSemaphore / NtOpenSemaphore    NtCreateSection / NtOpenSection
NtCreateTimer / NtOpenTimer            NtCreateNamedPipeFile
NtCreateFile / NtOpenFile              NtCreateKey   / NtOpenKey / NtOpenKeyEx
NtOpenProcess                          NtQuerySystemInformation
```

命名对象之外的那几个，用在后面几节说的"文件锁 / 注册表 / 进程级限制"上，默认不介入。
开启「账号独立环境」后，同一个模块还会用 `NtQueryAttributesFile / NtQueryFullAttributesFile /
NtDeleteFile` 与上面两个文件入口一起做用户目录重定向（见"账号独立环境"一节）。

---

## 目录结构

```
V5Sharp/
├─ src/V5Sharp.Core/        注入引擎（纯 C#）
│   ├─ Launcher.cs          创建进程 + 选 payload + 注入 + 恢复线程
│   ├─ Injector.cs          远程 LoadLibrary（x64 直接注入 / x86 换算 32 位地址）
│   ├─ PeExports.cs         读 SysWOW64\kernel32.dll 的 LoadLibraryW RVA
│   ├─ PeInfo.cs            判断目标 exe 的位数
│   ├─ InstanceManager.cs   组号/序号分配、批量启动（含顺序启动）、状态刷新、批量结束
│   ├─ ProcessLink.cs       Job 对象：父进程退出时带走整棵进程树
│   ├─ AppConfig.cs         ini 配置读写
│   ├─ WindowLayout.cs      窗口布局设置、布局方案（预设）与 JSON 持久化
│   ├─ WindowPlanner.cs     网格布局计算、标题模板展开（纯函数）
│   ├─ WindowManager.cs     外部窗口枚举与控制：排列/标题/不透明度/置前/显示器
│   ├─ WindowArranger.cs    等候窗口就绪 → 网格排列 → 跳过未响应 → 激活首个
│   ├─ AudioMixer.cs        WASAPI 按进程读写信道音量
│   ├─ AudioPolicy.cs       音量策略：自动音量 / 只保留一个声音
│   ├─ EcoPolicy.cs         省资源模式：非前台实例降为 BelowNormal 优先级
│   ├─ LoginAnimation.cs    跳过登录动画：clientconfig 的 launchVideoState 改写/备份/恢复
│   ├─ Hotkey.cs            全局快捷键文本解析/规范化（Ctrl+Alt+R 等）
│   ├─ OnmyojiZone.cs       阴阳师专区：游戏目录识别、安装信息/登录动画状态、推荐配置、设置存储
│   ├─ AccountEnvironment.cs 账号独立环境：槽位目录、首次继承、游戏数据隔离、额外环境变量、目录管理
│   └─ Win32.cs             P/Invoke 声明
├─ src/V5Sharp.App/         WinForms 宿主（自绘的浅色界面）
│   ├─ MainForm.cs          主窗口
│   ├─ OnmyojiDialog.cs     「阴阳师专区」对话框（定位游戏 / 推荐配置 / 登录动画）
│   ├─ LayoutDialog.cs      「窗口布局」对话框（网格/预览/外观/音量/布局方案管理）
│   ├─ WindowOptionsDialog.cs 「窗口选项」对话框（比例/DPI/登录动画/伪装/锁定/省资源/快捷键）
│   ├─ AccountDialog.cs     「账号独立环境」对话框（隔离范围/继承/账号目录管理）
│   ├─ Glass/               自绘控件、主题、字体加载
│   └─ Fonts/               内嵌的 MiSans 三个字重
├─ tools/V5Sharp.Cli/       命令行入口（launch / arrange / layout / windows / volume / focus / yys / selftest）
├─ native/V5Hook/           注入模块（x86/x64 同一份源码，无 CRT 依赖）
│   ├─ v5hook.c             各 API 的 hook、名字改写、hook 日志
│   ├─ hook.c               系统调用桩 inline hook（不依赖反汇编引擎）
│   └─ filter.c             系统对象白名单（通配符匹配）
├─ native/V5Inject32/       32 位目标专用注入辅助进程
├─ build/build-native.ps1   用 MSVC 构建 payload 与辅助进程
├─ tests/                   测试目标与对照实验（见文末）
└─ dist/                    构建产物
```

---

## 构建

需要 .NET 8 SDK，以及 Visual Studio Build Tools（C++ 生成工具，用来编译原生 payload）。

```powershell
cd V5Sharp

# 1) 先编原生 payload → dist\payload\V5Hook32.dll / V5Hook64.dll / V5Inject32.exe
powershell -ExecutionPolicy Bypass -File build\build-native.ps1

# 2) 再编 C# 宿主（会把 payload 复制到输出目录）
dotnet build src\V5Sharp.App -c Release
# 产物：dist\app\V5多开器Pro.exe
```

命令行版本：

```powershell
dotnet build tools\V5Sharp.Cli -c Release
tools\V5Sharp.Cli\bin\Release\net8.0-windows\V5Sharp.Cli.exe launch --exe "D:\App\App.exe" --count 3
```

### 打包发布（免安装版）

```powershell
powershell -ExecutionPolicy Bypass -File build\publish.ps1
# → dist\release\V5Sharp-<版本>-win-x64.zip
```

产物是**自带运行时**的：`V5多开器Pro.exe` 用 `PublishSingleFile + SelfContained`
打成单文件，内含 .NET 8 运行时和 MiSans 字体，用户机器上不需要装 .NET，解压双击即可。
包内结构：

```
V5Sharp\
├─ V5多开器Pro.exe     自包含单文件（约 160 MB）
├─ payload\            注入模块，必须和 exe 放在一起
│   ├─ V5Hook32.dll
│   ├─ V5Hook64.dll
│   └─ V5Inject32.exe
├─ README.md
└─ v5sharp.ini         默认配置，首次运行会写回这里
```

`payload\` 之所以不塞进 exe：32 位目标要靠 `V5Inject32.exe` 以调试方式创建进程、
再用 `LoadLibrary` 加载 `V5Hook32.dll`，两者都必须以真实文件存在；单文件把内容解到临时目录后，
注入路径和目标进程的位数、权限都对不上。宿主 exe 本身已经是单文件，够了。

脚本刻意没开 `EnableCompressionInSingleFile`：外层已经是 zip，内层再压一遍只会让每次启动
多一次"80 MB 解压到内存"，而下载体积几乎不变（实测两种设置 zip 都是 74 MB）。

### 自动发版

`.github/workflows/release.yml` 监听 `v*` 标签：GitHub Actions 在 `windows-latest` 上
编译原生 payload、打包、上传产物，并用 `gh release create` 建 Release 挂上 zip。
版本号从 tag 推导（`v1.1.0` → `1.1.0`），所以发版只需要：

```powershell
git tag v1.1.0
git push origin v1.1.0
```

发版说明（Release 正文）放在 `.github/release-notes/<tag>.md`，文件名必须和标签一致，
例如 `v1.1.0.md` 对应 `v1.1.0`。没有这个文件时退回 GitHub 自动生成的变更列表。
已经发出去的 Release 也可以随时到 Release 页面点铅笔图标改，改的是服务端那份，
和仓库里的文件不会自动同步。


---

## 使用

1. 运行 `dist\app\V5多开器Pro.exe`。目标程序需要管理员权限时，本工具也要以管理员身份运行；
2. 选择或拖入目标 exe，确认"工作目录"，设置实例数，点"启动全部"；
   （玩阴阳师桌面版时可直接点第一行「阴阳师专区…」，让专区自动定位游戏并一键配置推荐项，见下文）
3. 列表里能看到每个实例的 PID / 组号 / 状态，可以"追加一个"或"结束全部"；
   双击某个实例把它的窗口提到最前，右键打开它的改名日志目录；
4. 点「窗口布局…」可设置网格排列、标题模板、不透明度、音量策略、布局方案，
   以及右上角的「启动后自动排列」开关；打开后每次"启动全部"都会等窗口就绪并按网格摆好；
5. 点「窗口选项…」可设置固定比例、高 DPI、跳过登录动画、伪装图标、锁定大小/位置、
   省资源、记录启动时间和复位快捷键（详见"窗口选项"一节）；
6. 账号独立环境（隔离范围、账号根目录、游戏 Documents 数据隔离、账号目录列表）在
   「阴阳师专区… → 账号与数据」页里设置；每个实例对应 `account-01`、`account-02`……
   （详见"账号独立环境"一节）；
7. 勾选"记录改名日志"时，每个实例的改名记录写到 `Log\instance_<组号>.log`。

配置保存在 exe 同目录的 `v5sharp.ini`（窗口布局、账号环境、专区记忆分别存在同目录的
`v5sharp.layout.json`、`v5sharp.account.json`、`v5sharp.onmyoji.json`，点「保存」/一键配置时生成）：

```ini
[V5Sharp]
ExePath=                      ; 目标程序
Arguments=                    ; 启动参数
WorkDir=                      ; 工作目录，留空用 exe 所在目录
HideNames=                    ; 受保护进程名，多个用分号分隔
Count=2                       ; 实例数
WriteHookLog=1                ; 是否记录改名日志
StrongMode=0                  ; 加强模式（放宽文件独占）
StrongSuffixes=               ; 加强模式追加的文件后缀，留空用默认 *.lock;*.pid;*.mutex
GlobalHide=0                  ; 全局隐藏
RegFilter=                    ; 注册表隔离关键词，多个用分号分隔
PanelsOpen=0                  ; 是否展开右侧「运行实例 / 运行日志」，0 = 只显示配置区
TopMost=0                     ; 窗口是否置顶（标题栏右上角的图钉按钮）
CloseAction=ask               ; 点关闭按钮：ask=每次询问，tray=最小化到托盘，exit=直接退出
```

### 工作目录很关键

很多程序的可执行文件放在 `bin\` 子目录里，但资源是按**程序根目录**的相对路径找的。
工作目录填错，进程通常会启动后秒退（工具在几秒后回访时会在日志里提示）。

选 exe 时本工具会自动判断：若 exe 在 `bin\` 下，且上级目录存在 `res` / `resources` / `data`
这类资源目录，或者同级有 `launch` / `start` / `client` 之类的可执行文件，
就把工作目录自动设为上级目录，否则用 exe 所在目录。

### 多开窗口布局与音量（参考平安志桌面多开）

参考平安志"桌面多开"的做法：多开的每个窗口都要摆得整齐、分得清、听得到该听的声音。
这些设置单独保存在 exe 同目录的 `v5sharp.layout.json`（与 `v5sharp.ini` 互不影响）：

```jsonc
{
  "autoArrange": true,            // 启动全部后自动排列（「窗口布局」对话框右上角的开关）
  "columns": 2,                   // 网格列数，0 = 自动（2 个窗口 2 列，3~4 个 2 列，5~9 个 3 列）
  "gap": 8,                       // 窗口间距（像素）
  "margin": 10,                   // 屏幕边距（像素）
  "monitorIndex": 0,              // 目标显示器（按系统枚举顺序；0 通常是主屏）
  "titleTemplate": "{name} {index:00}",  // 标题模板；留空则不改窗口标题
  "opacity": 85,                  // 窗口不透明度 20-100（100 = 不处理）
  "volume": 60,                   // 每个窗口的音量 0-100（100 = 不碰系统音量）
  "backgroundVolume": 5,          // 自动音量开启时，非焦点窗口的音量百分比
  "autoVolume": true,             // 自动音量
  "keepOneSound": false,          // 只保留一个声音（优先于自动音量）
  "sequentialLaunch": true,       // 顺序启动：等上一个窗口就绪再启动下一个
  "fixedRatio": "16:9",           // 固定宽高比（"16:9" / "16:10" / "4:3" 或自定义 "W:H"；留空不限制）
  "highDpi": false,               // 高 DPI 清晰显示：目标进程加 HIGHDPIAWARE 兼容层
  "skipLoginAnimation": false,    // 跳过登录动画：启动前把阴阳师 clientconfig 的 launchVideoState 设为 true
  "disguise": false,              // 伪装模式：替换实例窗口图标（任务栏 / Alt-Tab）
  "disguiseIcon": "",             // 伪装图标文件（.ico/.exe/.dll）；留空 = 系统默认文件夹图标
  "lockWindowSize": false,        // 锁定窗口大小：被缩放时自动还原
  "lockPosition": false,          // 锁定位置：被移动时自动还原
  "ecoMode": false,               // 省资源模式：非前台实例降为 BelowNormal 优先级
  "recordLaunchTime": false,      // 记录启动时间：运行日志写入精确启动时间
  "resetHotkey": "Ctrl+Alt+R",    // 复位快捷键（重新排列窗口）；留空禁用
  "presets": [ /* 布局方案：保存一组网格参数 + 外观/音量策略 */ ]
}
```

- **自动排列**：点「启动全部」后先等各实例的主窗口出现并响应，再按所选显示器的
  工作区切网格，摆好每个窗口；只把"可见外框"对齐到格子（自动补偿 Win10/11 窗口
  四周那圈透明缩放边），格子之间不留缝。未就绪/未响应的窗口先跳过，之后 60 秒内在后台
  继续观察：一旦窗口就绪就自动重新排列全部窗口（游戏加载慢时也适用）；也可以随时点
  实例列表右下角的「重新排列」。排列完成后把第一个窗口提到最前。
  单个窗口大小会按当前屏幕工作区算上限（宽 ≤ 工作区 50%、高 ≤ 工作区 55%），格子比上限大时
  窗口居中摆放，所以 1 个窗口或少量窗口不会被网格撑满整屏（如 2560×1440 下单窗口 16:9 为 1280×720）。
- **标题模板**：`{name}` = 程序名，`{index}` = 启动序号（`{index:00}` → `01`）。
  例如 `{name} {index:00}` 会把窗口标题改成"阴阳师 01""阴阳师 02"。
- **不透明度**：20–100；用分层窗口（`WS_EX_LAYERED`）实现，独占全屏程序可能无效。
- **音量策略**：按进程调节系统音频会话音量，不影响其它程序。
  - 默认只用统一音量（`volume`），为 100 时完全不碰系统音量；
  - `autoVolume`：当前激活的实例保持原音量，其余实例降到 `backgroundVolume`%；
  - `keepOneSound`：只有当前激活的实例有声，其余静音（优先于自动音量）；
  - 焦点切到别的程序时，沿用最近一次激活的实例；实例刚启动、音频会话还没建立时，
    会在之后的每秒轮询里自动补上。
- **顺序启动**：勾选后等上一个实例的窗口就绪（最长 30 秒，进程提前退出则跳过等待）
  再启动下一个，避免多个实例同时初始化抢资源。
- **布局方案**：对话框里可把当前设置保存成命名方案（最多 20 个），支持上移 / 下移 /
  重命名 / 复制 / 应用 / 删除；首次运行自带「自动网格 / 左右平分 / 四宫格」三个方案。
- **排列预览**：布局对话框里按当前列数、间距、留白与固定比例实时画出窗口块，
  改参数立刻能看到效果。
- 界面上的「保存并立即排列」会在保存后直接对运行中的实例排一次。

---

### 阴阳师专区（定位游戏 + 推荐配置 + 账号与数据）

主界面左卡片第一行是「阴阳师专区…」，右侧显示定位摘要（已定位路径 / 未定位）。专区对话框分两页
（顶部胶囊标签切换），面向阴阳师桌面版把常用设置收在一处；配置本身仍写在 `v5sharp.ini` /
`v5sharp.layout.json` / `v5sharp.account.json`，专区只多存一个 `v5sharp.onmyoji.json` 记住最近定位到的游戏目录。

**推荐配置页**

- **游戏目录**：自动识别按「当前填写 > 安装注册表（`HKCU\Software\YysMuMu Game\InstallPath`）>
  常见目录 > 有界磁盘浅扫描（限时 1.5 秒 / 1500 个目录）」顺序查找，也可点「自动查找」或
  「选择目录…」手动指定。目录里要有 `Launch.exe` 或 `bin\onmyoji.exe`（两者都有时用 `Launch.exe`
  启动、受保护进程填 `onmyoji.exe`）。对话框会列出 `Launch.exe / bin\onmyoji.exe / clientconfig`
  的检测结果与 `clientconfig` 当前的登录动画状态。
- **多开推荐配置（勾选后一键配置）**：默认勾选 跳过登录动画、固定 16:9、高 DPI、自动排列、
  自动音量（失焦 5%）、顺序启动、标题「阴阳师 01…」；省资源、记录启动时间默认不勾。
  配置时同时把程序路径 / 工作目录 / 受保护进程写回主界面，并生成/更新「阴阳师多开」布局方案；
  勾选「跳过登录动画」时会在配置前立即应用一遍（含已有账号槽位里的配置）。
  账号相关设置不在这份清单里，由「账号与数据」页单独管理。
- **登录动画**：实时显示 `clientconfig` 的 `launchVideoState` 状态，可「立即跳过登录动画」
  或「恢复原状」（首次改写前自动备份，详见下一节「窗口选项」）。

**账号与数据页**

- **独立账号环境**：总开关「启用独立账号环境」+「隔离游戏数据（阴阳师 Documents）」开关；
  点「详细设置…」打开原来的「账号独立环境」对话框（隔离范围、账号根目录、首次继承、额外环境变量）。
  全新配置下两个开关默认打开；关闭总开关时游戏数据隔离会一并关掉，打开游戏数据隔离会自动启用总开关。
- **已有账号目录**：列出各槽位目录，可刷新、打开根目录、清除所选账号（下次启动重建）。
- **游戏数据隔离（阴阳师 Documents）**：阴阳师桌面版把登录记录、角色配置写在游戏目录 `Documents` 下。
  开启后每个账号槽位拥有自己的 `GameData`：
  - 注入模块在文件层把 `<游戏目录>\Documents\clientconfig`、`cloudconfig`、`videoconfig`、
    `featherconfig`、`logoconfig`、`userdata` 重定向到 `account-NN\GameData\...`（由 `V5AcctExtra`
    下发映射），游戏写配置只会写进自己的账号目录；
  - `res`、`movie`、`cloudfilesys3` 等大资源目录不受影响，仍然共用游戏目录里的那一份；
  - 账号槽位第一次创建时把现有游戏配置复制进来（写 `.seeded` 后不再复制），之后各账号互不覆盖；
  - 开启后「跳过登录动画」会同时改写主配置与已有槽位里的 `clientconfig`（否则游戏读的是各自槽位那份）。

> 专区只是按阴阳师推荐值打包配置窗口/启动设置并集中管理账号环境，之后仍可在「窗口布局…」
> 「窗口选项…」里单独调整；主界面不再单独摆放账号入口。

---

### 窗口选项（比例 / 跳过登录动画 / 伪装 / 锁定 / 省资源 / 快捷键）

点主界面「窗口选项…」打开设置，配置与布局一起存在 `v5sharp.layout.json`（字段见上一节）：

- **固定宽高比**（16:9 / 16:10 / 4:3，可点按钮切换）：排列时每个窗口在格子里按比例取最大尺寸并居中
  （例如 2 列 10 px 留白、16:9 时窗口为 1266×712 居中在格子里），不会拉伸变形。
- **高 DPI 清晰显示**：给目标进程的环境加 `__COMPAT_LAYER=HIGHDPIAWARE`（系统兼容层，不写注册表），
  让目标按高 DPI 清晰渲染；需要目标自身支持。
- **跳过登录动画**（阴阳师桌面版）：启动前把游戏公共配置 `Documents\clientconfig`（十六进制编码的
  JSON）里的 `launchVideoState` 设为 `true`（true = 不播放登录动画，false = 播放）。
  - 第一次改写前把原文件备份为 `clientconfig.v5sharp-orig`；对话框里的「恢复登录动画设置」按备份还原
    （没有备份时把 `launchVideoState` 设回 false）。
  - 配置正被运行中的游戏占用（独占打开失败）时不改写，日志/对话框里明确提示"关闭已打开的游戏后下次启动生效"。
  - 找不到 `clientconfig`（不是阴阳师或工作目录不对）时安静跳过并在日志说明；普通 JSON 格式也兼容。
  - 只改这一个布尔开关，不碰账号、区服等其他字段。
- **省资源模式**：每秒按当前焦点调整实例进程优先级——非前台实例降为 `BelowNormal`，前台实例（以及
  切回前台后）恢复 `Normal`；焦点不在任何实例时沿用最近激活的实例。关闭开关后会把已下调的优先级
  恢复为 `Normal`。**只改优先级**，不修改画质/帧率等游戏内配置。
- **记录启动时间**：每个实例启动时把精确到毫秒的时间写进运行日志
  （`实例 #1 启动时间：2026-12-29 19:40:07.624`）。
- **锁定窗口大小 / 锁定位置**：排列记住每个窗口的目标矩形；之后每秒检查，窗口被缩放/移动时
  用 `SetWindowPos`（不抢焦点）自动还原并写日志"锁定窗口：实例 #N 被移动/缩放，已还原到 …"。
  最小化/最大化的窗口不处理，避免和窗口状态切换打架。
- **伪装模式**：通过 `WM_SETICON` 把实例窗口的小/大图标换成普通程序图标（任务栏与 Alt-Tab 生效），
  可在对话框里选 `.ico / .exe / .dll` 文件，留空用系统自带的文件夹图标；不修改窗口标题
  （标题由布局里的标题模板控制）。
- **排列复位快捷键**：默认 `Ctrl+Alt+R`（全局生效，用 `RegisterHotKey` 注册）。按下后立即把运行中的
  实例重新按当前布局排列（含标题/比例/伪装等）。对话框里点击快捷键按钮后直接按下新组合键即可重设
  （需包含 Ctrl / Alt / Win 之一，支持字母、数字、F1–F12），也可以清除禁用。若组合键已被其他程序
  （例如同时开着的平安志）占用，会在日志里提示注册失败并给出改用其他组合键的提示。

> 本工具是通用多开器：截图里属于游戏账号/会员体系的功能（「省资源画质」要改游戏画质配置、
> 「直接启动」「账号绑定」「参与方案」「网易会员」）没有实现；「识别屏幕编号」「拖动预览改位置」
> 也暂未做，排列仍按网格自动计算。

---

### 账号独立环境（每个账号一份数据目录）

参考平安志的"账号独立环境"：同一个程序多开时，不同账号的登录态、配置、缓存要分开存。
入口在「阴阳师专区… → 账号与数据」页：打开「启用独立账号环境」开关，点「详细设置…」可改隔离范围、
根目录、首次继承与额外环境变量；配置保存在 exe 同目录的 `v5sharp.account.json`：

```jsonc
{
  "enabled": true,                       // 「账号与数据」页的「启用独立账号环境」开关
  "rootDir": "",                         // 账号根目录；留空 = %LOCALAPPDATA%\V5Sharp\accounts
  "redirectRoaming": true,               // 隔离 %APPDATA%
  "redirectLocal": true,                 // 隔离 %LOCALAPPDATA%
  "redirectLocalLow": true,              // 隔离 %USERPROFILE%\AppData\LocalLow（Unity 存档常在这里）
  "redirectDocuments": false,            // 隔离「我的文档」
  "redirectUserProfile": false,          // 隔离整个 %USERPROFILE%（最彻底，但可能影响依赖用户目录的组件）
  "redirectTemp": true,                  // 独立 TEMP / TMP
  "seedOnCreate": false,                 // 账号目录首次创建时从真实用户目录复制一份已有数据
  "seedRoaming": "Netease",              // 要继承的 Roaming 子目录（; 分隔，* = 整个目录）
  "seedLocal": "Netease",                // 要继承的 Local 子目录
  "extraEnv": "CUSTOM_MPAY_DATA_PATH={roaming}\\Netease\\Mpay",  // 额外环境变量，; 或换行分隔
  "isolateGameData": false,              // 隔离游戏 Documents 下的账号配置（阴阳师：映射到 account-NN\GameData）
  "seedGameData": true                   // 游戏数据隔离首次创建时继承现有 clientconfig / userdata 等
}
```

- 每个实例按启动序号使用独立槽位：`<根目录>\account-01`、`account-02`……，目录下有
  `Roaming / Local / LocalLow / Documents / Profile / Temp`（按勾选项创建）。
- **两层隔离**：
  1. 环境变量层：`APPDATA`、`LOCALAPPDATA`、`TEMP`、`TMP`（勾选后还有 `USERPROFILE`）指向账号目录；
  2. 文件层：注入模块 hook 了 `NtCreateFile / NtOpenFile / NtQueryAttributesFile /
     NtQueryFullAttributesFile / NtDeleteFile`，把指向真实用户目录（`C:\Users\<你>\AppData\Roaming`、
     `Local`、`LocalLow`、`Documents`、整个用户目录）的绝对路径改写到账号目录下的同名子目录。
     所以即使用系统 API（`SHGetKnownFolderPath`、.NET 的 `Environment.GetFolderPath`）拿到的是真实路径，
     实际读写也会落进各自的账号目录——这点已用测试目标验证：进程看到 `C:\Users\x\AppData\Roaming`，
     写出的文件却出现在 `account-01\Roaming\...`，真实用户目录不产生文件。
- **首次继承**：勾选"首次创建时继承现有数据"并填好子目录后，账号目录第一次创建时会把真实
  `%APPDATA%\<子目录>`、`%LOCALAPPDATA%\<子目录>` 复制进来（不覆盖已有文件，完成写 `.seeded` 标记，
  之后不再复制）。例如 Roaming 与 Local 都填 `Netease` 即可继承现有的记住账号/登录配置。
- **额外环境变量**：`KEY=VALUE`，多项用 `;` 或换行分隔。可用占位符：
  `{root}` 账号目录、`{slot}` 序号、`{slot00}` 补零序号、`{roaming}` `{local}` `{localLow}` `{temp}`
  `{documents}` `{profile}`、`{realRoaming}` `{realLocal}` `{realLocalLow}` `{realUserProfile}`、`{group}` 组号。
- **游戏数据隔离（阴阳师 Documents）**：勾选「游戏数据（阴阳师 Documents）」（或由「阴阳师专区」
  的「独立账号数据」开启）后，还会把游戏工作目录下 `Documents` 里的账号配置映射到各槽位
  `account-NN\GameData`（`clientconfig / cloudconfig / videoconfig / featherconfig / logoconfig / userdata`），
  首次创建时从现有配置继承（写 `.seeded` 标记）。`V5AcctExtra` 环境变量把「源绝对路径=>槽位内路径」列表
  交给注入模块，以额外前缀映射的方式先于用户目录前缀匹配；`res` / `movie` 等大资源目录不映射、继续共用。
  已经在账号槽位目录里的路径不会再次改写，账号根放在 `%LOCALAPPDATA%` 下也不会递归嵌套。
- **启动器型目标自动注入子进程**：像阴阳师这样由 32 位 `Launch.exe` 拉起 64 位 `bin\onmyoji.exe` 的程序，
  入口进程退出后客户端本身不会继承 hook。宿主会持续监视实例的 Job / 进程树，发现子进程就按位数注入
  `V5Hook32.dll` / `V5Hook64.dll`，让文件层重定向、命名对象隔离作用到真正的客户端进程；
  `DeviceCheck.exe`、`UniCrashReporter.exe` 等启动器辅助程序不注入，避免影响其自身环境检查。
- **账号目录管理**：对话框底部列出根目录下已有的 `account-*` 目录（路径、是否继承过、时间），
  可刷新、打开根目录、清除选中账号（删除整个账号目录，下次启动重新创建）。
- 账号环境准备失败（目录建不出来等）会让该实例启动失败并写进日志，不会悄悄回退到公共目录；
  程序数据若写在自身安装目录（便携式程序），此功能不覆盖，需要该程序支持把数据放到用户目录。
- 注入模块对绝对路径（`\??\C:\...` / `C:\...`）直接改写；相对路径（如 `CreateFileW("Documents\\x")`）
  会按进程当前目录展开成绝对路径后再匹配。前缀匹配要求目录边界，避免 `C:\Users\osc` 误配
  `C:\Users\oscar`；多个前缀按"更具体优先"匹配（游戏配置映射先于整个用户目录）。

---

## 五类单实例限制与对策

不同程序卡住第二个实例的方式不一样，工具里对应五个开关。先看清楚对方用哪一种，再开对应的那个。

### ① 命名内核对象 —— 默认开启，无需设置

就是"工作原理"那节说的：改名即可，没有任何副作用。
绝大多数程序（Electron、Qt、.NET、Unity 打包的都算）都属于这一类。

### ② 启动器"先杀掉旧实例"

有些程序拆分成了两层：一个启动器负责版本检查/更新，然后杀掉已有主程序再拉起新的。
这类限制是**进程级**的，改对象名完全无效——必须拦住"杀进程"这个动作。

| 开关 | 拦在哪 | 对方看到什么 | 适合 |
|---|---|---|---|
| **受保护进程** | `NtOpenProcess`：对方索要 `PROCESS_TERMINATE` 权限时直接返回拒绝 | 能看到别人，但杀不掉 | 启动器"先杀旧实例再启动" |
| **全局隐藏** | `NtQuerySystemInformation`：把命中名单的进程从列表里摘掉 | 根本看不到别人 | 程序"看到已有实例就自己退出" |

两个可以同时开，互不冲突。

- 受保护进程默认就够用，副作用最小（只影响那一次 open）；
- 全局隐藏会改进程列表的链表结构，代码里做了三重保险：首次调用先做结构自检、
  每个指针和长度都做边界校验、并且**绝不隐藏自己的子进程**（否则启动器会看不见
  自己刚拉起的程序）。

> 摘链表时有个必须写对的细节：前驱节点的 `NextEntryOffset` 要**累加**两段距离
> （`(cur - prev) + next`），而不是直接覆盖成 `next`。覆盖会让链表跳到错误位置，
> 调用方一遍历就 `0xC0000005`。

### ③ 文件锁（加强模式）

这类程序不看命名对象，而是独占打开"自身 exe"或某个 `*.lock` / `*.pid` 文件：

```c
HANDLE h = CreateFile(self, GENERIC_READ | GENERIC_WRITE,
                      /* share */ 0,          // 独占
                      NULL, OPEN_EXISTING, ...);
if (h == INVALID_HANDLE_VALUE && GetLastError() == ERROR_SHARING_VIOLATION)
    -> "已经有一个实例在跑"
```

运行中的 exe 映像本身就占着这张文件，所以第二个实例必然失败。

**加强模式**在 `NtCreateFile` / `NtOpenFile` 这一层，把"独占"主动放宽成"共享读写删"。
注意是**主动**放宽，不是失败后重试——共享模式是双向协商的，A 以 `share=0` 打开之后，
B 就算把 share 开到最大也一样被拒，所以只有每个实例一开始就用宽松的 share 才有效。

| | 关闭加强模式 | 打开加强模式 |
|---|---|---|
| 独占打开自身 exe | 第二个实例 `SHARING_VIOLATION` | 成功 |
| 独占打开程序目录里的 `lock.dat` | 第二个实例失败 | 成功 |
| `%TEMP%` | 所有实例共用 | 每个实例独立目录 |

句柄仍然指向**真实文件**，读写内容、文件偏移、mmap 语义都不变，只是不再因为"别人开着"就拒绝自己。

生效范围严格受限，只碰三种：本进程自身的 exe、命中后缀名单的文件（默认
`*.lock;*.pid;*.mutex`）、程序目录（exe 所在目录）内的文件。系统目录、`\Device\`、
`\SystemRoot\`、相对路径一律不动，读打开（share != 0）也不动。

默认关闭。目标真的要靠独占写同一个存档来防冲突时，这个保护在加强模式下会失效——
这正是它的目的，但要自己权衡。

### ④ 注册表标记

还有一类把"是否已有实例"记在注册表里，比如 `HKCU\Software\<厂商>\<产品>\Instance`。
填**路径片段**（大小写不敏感的子串，多个用 `;` 分隔）后，命中的那段路径后面追加组号，
每个实例就拥有一棵独立的配置子树：

```
HKCU\Software\MyApp            （原始，别人也能看到）
HKCU\Software\MyAppGroup_555454  （本实例专用）
```

填片段而不是完整路径，是因为注册表 API 大量使用"根句柄 + 相对路径"的形式，
片段匹配对绝对路径和相对路径都有效。**留空 = 完全不碰注册表**（默认）。

注意隔离后程序会认为这是一份全新配置，可能要求重新登录或重建设置。

### ⑤ 进程枚举

少数程序自己遍历进程列表数"有几个同名进程"。这种用**全局隐藏**处理；
如果它只是"看到别人就杀掉"，用**受保护进程**更轻。

---

## 两种注入路线（64 位支持的关键）

| 目标 | 做法 |
|---|---|
| **64 位** | `CreateProcess(CREATE_SUSPENDED)` → 远程 `LoadLibraryW(V5Hook64.dll)` → `ResumeThread`。全程在 C# 里完成 |
| **32 位** | 交给 `V5Inject32.exe`：以调试方式创建目标 → 停在 32 位初始断点（加载器就绪、入口点未执行）→ 把入口点前 5 字节改成跳转桩 `push <dll路径>; call LoadLibraryW; 还原入口点; jmp 入口点` → 恢复主线程 |

**32 位为什么不能照搬 64 位那套**：WOW64 进程在"刚创建、还没跑起来"的阶段，
32 位 PEB 的 `Ldr` 还是 0——既没有 32 位模块链表，也没有任何可用的 32 位代码地址；
而 64 位调试器只能看到 64 位侧的断点。就算停在 32 位初始断点，此时主线程仍持有
加载器锁，远程 `LoadLibrary` 会一直阻塞到 `main` 之后才完成，单实例检查早就跑完了。
入口点跳转桩是唯一能做到"零竞态"的接法。

---

## 命令行

```powershell
# 起 3 个实例
V5Sharp.Cli.exe launch --exe "D:\App\App.exe" --count 3

# 启动器型程序：保护主程序进程，并放宽文件独占
V5Sharp.Cli.exe launch --exe "D:\App\Launcher.exe" --workdir "D:\App" --protect "App.exe" --strong --count 2

# 注册表型检测
V5Sharp.Cli.exe launch --exe "D:\App\App.exe" --reg "MyApp"

# 顺序启动（等上一个窗口就绪再起下一个）
V5Sharp.Cli.exe launch --exe "D:\App\App.exe" --count 3 --sequential

# 账号独立环境：每个实例独立数据目录，首次继承现有 Netease 配置
V5Sharp.Cli.exe launch --exe "D:\App\App.exe" --count 3 --account --account-root "D:\Accounts" ^
  --account-docs --account-seed-roaming "Netease" --account-seed-local "Netease" ^
  --account-env "CUSTOM_MPAY_DATA_PATH={roaming}\Netease\Mpay"

# 查看 / 预演账号环境（env 不带 --slot 时列出根目录下已有账号目录）
V5Sharp.Cli.exe env --root "D:\Accounts" --slot 1 --docs --extra-env "TAG={slot00}"

# 跳过登录动画：改写 / 恢复 clientconfig 的 launchVideoState（只适用于阴阳师桌面版）
V5Sharp.Cli.exe login-anim --workdir "D:\Onmyoji"
V5Sharp.Cli.exe login-anim --workdir "D:\Onmyoji" --restore

# 阴阳师专区：识别游戏目录（不给 --dir 时自动查找）并查看安装信息与登录动画状态
V5Sharp.Cli.exe yys --dir "D:\Onmyoji"
V5Sharp.Cli.exe yys

# 启动时带高 DPI 兼容层、跳过登录动画、记录启动时间
V5Sharp.Cli.exe launch --exe "D:\Onmyoji\Launch.exe" --workdir "D:\Onmyoji" --count 2 ^
  --high-dpi --skip-login-animation --record-start-time

# 账号独立环境 + 隔离游戏 Documents 里的账号配置（阴阳师专区同款）
V5Sharp.Cli.exe launch --exe "D:\Onmyoji\Launch.exe" --workdir "D:\Onmyoji" --count 2 ^
  --account --account-root "D:\Accounts" --account-game-data --sequential

# 结束
V5Sharp.Cli.exe kill --pid 1234,5678

# 把运行中的窗口按 2 列、间距 8、留白 10 排好，改标题、固定 16:9、伪装图标
V5Sharp.Cli.exe arrange --pid 4208,1920 --cols 2 --gap 8 --margin 10 --title "{name} {index:00}" --ratio 16:9 --disguise --wait 5000

# 诊断：移动某窗口可见外框（用来验证锁定/复位快捷键）
V5Sharp.Cli.exe move --pid 4208 --x 100 --y 100 --w 800 --h 450

# 查看某进程的主窗口（标题 / 可见位置 / 是否分层 / 是否未响应）；--all 列出全部顶层窗口
V5Sharp.Cli.exe windows --pid 4208

# 查看 / 设置某进程的系统音量（0..1）；--list 列出默认播放设备上的全部音频会话
V5Sharp.Cli.exe volume --pid 4208 --level 0.6
V5Sharp.Cli.exe volume --list

# 纯逻辑自检（网格/比例/标题模板/快捷键/登录动画配置/音量策略/账号环境/方案持久化）
V5Sharp.Cli.exe selftest
```

| 参数 / 命令 | 说明 |
|---|---|
| `--exe` | 目标程序（必填） |
| `--args` | 启动参数（值可以以 `--` 开头，如 `--args "--windowed --sound"`） |
| `--workdir` | 工作目录，默认 exe 所在目录 |
| `--protect` / `--hide` | 受保护进程名，多个用分号分隔 |
| `--strong` | 加强模式 |
| `--strong-sfx` | 加强模式的额外文件后缀 |
| `--global-hide` | 全局隐藏 |
| `--reg` | 注册表隔离关键词 |
| `--count` | 实例数，默认 2 |
| `--sequential` / `--gap` | 顺序启动；非顺序启动时相邻实例的间隔（毫秒，默认 600） |
| `--account` / `--account-root` | 启用账号独立环境；账号根目录（留空用默认） |
| `--account-docs` / `--account-profile` | 额外隔离「我的文档」/ 整个用户目录（默认隔离 Roaming、Local、LocalLow、TEMP） |
| `--account-no-temp` / `--account-no-roaming` / `--account-no-local` / `--account-no-locallow` | 关掉对应默认隔离项 |
| `--account-seed-roaming` / `--account-seed-local` | 首次创建时继承的子目录（`;` 分隔，`*` = 全部；填了即开启继承） |
| `--account-game-data` | 额外隔离游戏工作目录 `Documents` 下的账号配置（`clientconfig` / `userdata` 等 → `account-NN\GameData`） |
| `--account-env` | 额外环境变量 `KEY=VALUE;...`，支持 `{root}` `{slot}` `{roaming}` 等占位符 |
| `--high-dpi` / `--skip-login-animation` / `--record-start-time` | 高 DPI 兼容层；启动前关闭阴阳师登录动画；记录精确启动时间 |
| `--no-log` | 不写改名日志 |
| `--wait` | 启动后等待指定秒数再退出（方便观察） |
| `arrange` | `--pid`（逗号分隔）`--cols` `--gap` `--margin` `--monitor` `--title` `--opacity` `--ratio 16:9` `--disguise [--icon 路径]` `--wait`（毫秒） |
| `layout` | `--count` `--cols` `--gap` `--margin` `--monitor`；`--workarea x,y,w,h` 可离线验证网格切分 |
| `windows` | `--pid`（逗号分隔）`--all`；输出含图标句柄与进程优先级 |
| `volume` | `--pid` `--level 0..1` `--list` |
| `focus` | `--pid` 把该进程主窗口提到最前 |
| `move` | `--pid` `--x` `--y` `--w` `--h` 移动窗口可见外框（诊断用） |
| `login-anim` | `--workdir 游戏目录 [--restore]`：改写/恢复 clientconfig 的 `launchVideoState`，输出 changed/already/busy 等状态 |
| `yys` | `[--dir 游戏目录或 Launch.exe]`：识别阴阳师目录（省略 `--dir` 时自动查找）并输出安装信息与登录动画状态 |
| `env` | `--root`（不带 `--slot` 列出已有账号目录）；`--slot N` 预演第 N 个账号的环境变量与目录（加 `--docs` / `--profile` / `--extra-env` / `--game-data --workdir 游戏目录`） |

---

## 界面

自绘的浅色界面，没有任何第三方 UI 库：卡片、胶囊按钮、开关、日志面板都是
`OnPaint` 画的，外框是带折射描边的半透明玻璃质感。

字体用的是小米 **MiSans**（免费商用，<https://hyperos.mi.com/font>）。
三个字重 `Regular / Medium / Bold` 放在 `src/V5Sharp.App/Fonts/`，以
`EmbeddedResource` 编进程序集，用户机器不需要安装：

- `FontLoader.cs` 同时调用 `AddFontMemResourceEx`（GDI 侧，`TextBox` 等原生控件走这里）
  与 `PrivateFontCollection.AddMemoryFont`（GDI+ 侧，自绘控件走 `Graphics.DrawString`）；
- 由内嵌字体创建 `Font` 必须用 `FontFamily` 对象：按族名字符串 `new Font("MiSans", …)`
  走的是 GDI+ 的"已安装字体"查找，内嵌字体不在其中，会静默退成 Microsoft Sans Serif；
- 字体内存块在进程生命周期内不释放（字体表被长期引用），任何一步失败都安静退回
  微软雅黑 / Segoe UI；
- 用的是 **OTF（CFF 轮廓）**：GDI 的 ClearType 不作用于 CFF，中文走灰度抗锯齿。
  这是刻意选择的观感——同一套界面换成 TTF 走 ClearType 后，小字号中文会出现彩色噪点、
  观感更糊（已实测对比）；
- 代价是体积：`V5多开器Pro.dll` 从约 60 KB 变成约 19 MB。若要瘦身，把 `Fonts/` 改成
  `Content` 拷到输出目录、`FontLoader` 改用 `AddFontFile` 即可。

MiSans 授权：免费商用、可随软件分发，但不得单独售卖字体文件、不得修改字形后再发布。
来源与版本记录在 `src/V5Sharp.App/Fonts/README.txt`。

---

## 兼容性说明

- 被改名的对象若在系统白名单里（RPC 端点、会话事件、输入法共享内存、`\KernelObjects\*`、
  `*.dll` 等）会**跳过**，否则会把系统或加载器改坏；
- `NtOpen*` 改名后如果返回失败，会**自动用原名重试一次**，避免打开"别人创建的对象"时误伤；
- 若某个 API 的第一条指令不是标准系统调用桩（例如被安全软件做了热补丁跳转），
  该 API 会被跳过，不影响其它 hook 生效；
- 只在"创建 / 打开对象"这一层做隔离，不修改目标文件、不改校验和。

## 已知限制

1. 32 位目标会以"被调试"方式启动一瞬间（注入完成后立即脱离）。若目标对
   `IsDebuggerPresent` 极度敏感、且检查早于入口点，可能被识别；
2. 目标需要管理员权限时，本工具也需要（否则 `OpenProcess` / 注入会失败）；
3. 目标若自带内核态反多开（驱动层校验对象名 / 进程数），用户态 hook 无法绕过；
4. 白名单是经验表，遇到新的系统组件冲突可在 `native/V5Hook/filter.c` 里追加；
5. 界面尺寸按 96 DPI 调过，高 DPI 下部分行高偏紧（「窗口布局」对话框按工作区高度自适应，
   1080p + 150% 缩放下会比较挤）；
6. 窗口排列 / 标题 / 不透明度走标准 Win32 窗口消息：目标以管理员身份运行时本工具也需要管理员，
   被 UIPI 拦截时会跳过并在日志说明；独占全屏程序可能不接受分层不透明度；
7. 音量策略依赖默认播放设备上的音频会话：程序还没出声、没有播放设备、或使用独占声卡时
   对应实例会被跳过（之后自动重试，直到会话出现或被跳过）；
8. 账号独立环境只重定向"用户目录"下的数据（Roaming / Local / LocalLow / 文档 / 用户目录 / TEMP）；
   把数据写在程序安装目录或注册表里的程序不在覆盖范围内（阴阳师游戏目录 `Documents` 下的配置
   由单独的「游戏数据隔离」映射覆盖，见上）；账号目录会随启动档案保留，不再需要时可在
   「账号环境…」对话框里清除，或直接删除根目录下的 `account-NN` 文件夹。
9. 跳过登录动画只处理阴阳师桌面版工作目录下的 `Documents\clientconfig`（`launchVideoState`），
   会修改这份公共配置（首次改写前自动备份 `clientconfig.v5sharp-orig`）；游戏正在运行占用配置时
   本次跳过不改写；开启游戏数据隔离时同时处理已有账号槽位的 `GameData\clientconfig`。
   省资源模式只调整进程优先级，不改游戏画质/帧率。
10. 游戏数据隔离只映射 `clientconfig / cloudconfig / videoconfig / featherconfig / logoconfig / userdata`
    这几项配置；`res / movie / cloudfilesys3` 等大资源目录与游戏自带的 `bin\Documents`（日志）
    不在映射范围内。阴阳师专区主要面向桌面版目录结构（`Launch.exe` + `bin\onmyoji.exe` + `Documents`），
    其它游戏若也用游戏目录下 `Documents` 存账号配置同样适用；注册表里的游戏设置未做隔离。
11. 复位快捷键（默认 `Ctrl+Alt+R`）是全局热键：已被其它程序占用时注册失败会在日志提示，
    可在「窗口选项…」里换成别的组合键或清除；同一时间只运行一个多开器界面，后启动的那个
    会因快捷键已被占用而提示注册失败。
12. 伪装模式只替换窗口图标，不改程序文件名、进程名或标题；锁定大小/位置对最小化/最大化窗口不生效。

## 测试工程

```
tests/TestTarget/   模拟"只允许单实例"的最小程序（命名互斥体 + 退出提示）
tests/LockTest/     模拟两类文件锁检测，结果写入 locktest.out
tests/RegTest/      建键写值后枚举 HKCU\Software 下的同名键
tests/WindowTarget/ 带主窗口的 WinForms 目标：--title / --width / --height / --x / --y /
                    --sound（循环播放提示音，生成 WASAPI 音频会话）/ --seconds /
                    --envprobe 报告.json [--envprobe-write] [--probe-docs]（记录进程看到的用户目录，
                    并往已知文件夹写探针文件，验证账号独立环境）/
                    --touch 相对路径（可重复；写入 PID 探针，验证游戏数据目录重定向）
tests/ChildProbe/    模拟启动器拉起的 64 位客户端：延迟后检查 V5Hook 是否已加载，并分别用相对路径、
                    KnownFolder API、环境变量写 Documents / Roaming / Local 探针文件，输出 JSON 报告
tests/AccountIsolationTest/ 账号隔离集成测试（34 项断言）：32/64 位 cmd.exe 充当启动器拉起 ChildProbe，
                    覆盖子进程注入、单/双槽位隔离、KnownFolder 重定向、LOCALAPPDATA 递归防护、
                    不启用账号环境对照组、DeviceCheck.exe 等辅助进程跳过注入
```

账号隔离集成测试运行方式（需要先编译原生 payload 与整个解决方案）：

```powershell
powershell -ExecutionPolicy Bypass -File build\build-native.ps1
dotnet build V5Sharp.sln -c Release
tests\AccountIsolationTest\bin\Release\net8.0-windows\AccountIsolationTest.exe
```

用 CLI 跑一遍就能覆盖主要链路：

```powershell
V5Sharp.Cli.exe launch --exe "tests\TestTarget\bin\Release\net8.0-windows\TestTarget.exe" --count 3
V5Sharp.Cli.exe launch --exe "C:\Windows\SysWOW64\notepad.exe" --count 2 --no-log   # 验证 32 位路径

# 窗口布局 / 标题 / 不透明度 / 音量策略
V5Sharp.Cli.exe selftest      # 140 项纯逻辑断言
V5Sharp.Cli.exe launch --exe "tests\WindowTarget\bin\Release\net8.0-windows\WindowTarget.exe" --args "--title 测试 --sound" --count 2 --no-log
V5Sharp.Cli.exe windows --pid 4208,1920
V5Sharp.Cli.exe arrange --pid 4208,1920 --cols 2 --gap 8 --margin 10 --title "{name} {index:00}" --opacity 85 --wait 5000
V5Sharp.Cli.exe volume --pid 4208 --level 0.3

# 账号独立环境：两个实例的 APPDATA/TEMP 分开、已知文件夹写入被重定向到各自账号目录
V5Sharp.Cli.exe launch --exe "tests\WindowTarget\bin\Release\net8.0-windows\WindowTarget.exe" ^
  --args "--title 账号测试 --seconds 20 --envprobe D:\probes --envprobe-write --probe-docs" ^
  --count 2 --no-log --account --account-root "D:\accounts" --account-docs --account-env "TAG={slot00}"
V5Sharp.Cli.exe env --root "D:\accounts"

# 游戏数据隔离：实例往相对路径 Documents\userdata\x.txt 写入，实际落在各自 account-NN\GameData\userdata\x.txt
V5Sharp.Cli.exe launch --exe "D:\FakeGame\Launch.exe" --workdir "D:\FakeGame" ^
  --args "--title 隔离测试 --seconds 20 --touch Documents\userdata\x.txt" ^
  --count 2 --no-log --account --account-root "D:\accounts" --account-game-data
```

## 授权

本项目的代码可自由使用与修改。第三方字体（MiSans）遵循其自身授权，见
`src/V5Sharp.App/Fonts/README.txt`。
