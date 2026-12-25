# SBB Prompt Studio

为《幻兽帕鲁》Simple Building Blueprints（SBB）制作蓝图的 Windows 桌面工具。用中文提示词或建筑模板生成结构，预览并修改构件，再把 PWB9D 蓝图码导入游戏。

[下载 Windows x64 免安装版](https://github.com/question666/SBBPromptStudio/releases/latest) · [反馈问题](https://github.com/question666/SBBPromptStudio/issues)

![八角灯楼、舰艏大厅与蝶翼馆](templates.png)

## 快速开始

1. 下载 Release 中名称以 win-x64.zip 结尾的压缩包，解压后运行 SBBPromptStudio.exe。程序包含 .NET 8 运行时。
2. 选择房屋模板，或输入「9x9 两层石材八角灯楼 带窗」，点击「解析提示词到参数」。
3. 检查尺寸、入口和楼梯，点击「生成并复制蓝图码」。在游戏内打开 SBB，粘贴导入，用虚影预览检查位置和支撑。
4. 也可直接写入本机 SBB 蓝图库。建议先备份 `%LOCALAPPDATA%\SimpleBuildingBlueprints`，入库后重启游戏读取。

桌面端可独立运行。游戏内导入和放置需要另行安装 [Simple Building Blueprints](https://steamcommunity.com/sharedfiles/filedetails/?id=3768908799)。

## 建筑与编辑

- 11 种结构，包括火柴盒、月井回廊庭院、双塔堡、晨光十字殿、现代退台玻璃、门洞连廊海边别墅、环海八庭堡、八角灯楼、舰艏大厅、蝶翼馆和三湾船坞。
- 三角地基、三角楼板、正反三角墙和对角墙可组成斜边。和风套件的三角屋顶采用木材。
- 可按类型、材质、Z 高度和涂色筛选。Ctrl 多选、Shift 连选、Ctrl+A 全选筛选结果。拖动预览框选时会包含被遮挡的构件。Ctrl+Z 和 Ctrl+Y 撤销或重做批量涂色。
- 参考图功能在本地运行。平面图支持手动校正，立面图估算轮廓与配色，环海截图按八庭堡模板拟合。单张图片无法确定进深、内部布局或隐藏结构。

![海堡墙体批量选择](editor.png)

## 从源码构建

在 Windows 上安装 .NET 8 SDK，在项目根目录运行 `build_release.cmd`，单文件程序输出到 `publish_single`。也可以用 PowerShell 构建和测试。

~~~powershell
dotnet build SBBPromptStudioApp.csproj -c Release
$app = ".\bin\Release\net8.0-windows\SBBPromptStudio.exe"
$out = Join-Path $env:TEMP ([guid]::NewGuid().ToString())
& $app --selftest "$out\self" | Out-Host
& $app --gridtest "$out\grid" | Out-Host
& $app --cli-selftest --out-dir "$out\cli" | Out-Host
~~~

## 验证范围

v1.9.0 通过离线生成、蓝图码回读和网格测试。预览为几何示意。三角件吸附、楼梯通行、地形支撑和大型蓝图的实际建造结果需在游戏中确认。反馈时请附版本、模板参数和复现步骤。

作者 MuMu。本项目为社区工具，与游戏及 SBB 模组独立发布。
