# SBB Prompt Studio 2.0.9

为《幻兽帕鲁》Simple Building Blueprints（SBB）制作蓝图的 Windows 桌面工具。用参考图或建筑模板生成结构，预览并修改构件，再把 PWB9D 蓝图码导入游戏。

[下载最新版](https://github.com/question666/SBBPromptStudio/releases/latest) · [反馈问题](https://github.com/question666/SBBPromptStudio/issues)

![21 款模板图库](gallery.png)

## 快速开始

1. 下载并解压 SBBPromptStudio-2.0.9-win-x64.zip，运行 SBBPromptStudio.exe。
2. 点击「选模板」，在「首层设施与家具」中勾选所需项目。调整尺寸后会自动重排，空间不足的项目会跳过。
3. 检查尺寸、入口和楼梯，点击「生成并复制蓝图码」。在游戏内打开 SBB，粘贴导入，用虚影预览检查位置和支撑。
4. 也可直接写入本机 SBB 蓝图库。建议先备份 `%LOCALAPPDATA%\SimpleBuildingBlueprints`，入库后重启游戏读取。

桌面端可独立运行。游戏内导入和放置需要另行安装 [Simple Building Blueprints](https://steamcommunity.com/sharedfiles/filedetails/?id=3768908799)。

## 2.0.9 设施模板

首层可选三类流水线、优质作业台、监控台、低温保鲜饲料箱、金属采矿场、野莓园、书架、长椅和盆栽。随 Windows 包提供八套蓝图码，潮汐船厂、云脊茶园、月蚀天文台和熔炉峡谷包含全部 11 项。预设码未添加终端，请在已有据点内使用。新版已移除提示词生成入口，保留模板编辑和参考图生成。

## 建筑与编辑

- 图库包含 21 款模板，可按用途筛选和搜索。新八案采用 12×12 分层高度图，默认关闭自动楼梯。
- 基地规划显示终端覆盖范围，并预排作业、制球、武器流水线及床位、温泉。设施占地为估算，放置前请在游戏内核对净空。
- 可选联动模组 [Instant Terminal Build](https://github.com/question666/InstantTerminalBuild) 支持 SBB 终端自动完工。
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

v2.0.9 通过离线生成、蓝图码回读和网格测试。预览为几何示意。三角件吸附、楼梯通行、地形支撑和大型蓝图的实际建造结果需在游戏中确认。反馈时请附版本、模板参数和复现步骤。

作者 MuMu。本项目为社区工具，与游戏及 SBB 模组独立发布。

