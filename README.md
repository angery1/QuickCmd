# QuickCmd

QuickCmd 是一个 Windows 便携启动器。输入程序名、命令或路径即可运行，也可以给常用命令命名、分类、置顶。关闭窗口后菜单进程退出，Windows 自带的 **Win + R** 保持原样。

[下载 Windows 便携版](https://github.com/angery1/QuickCmd/releases/latest) · [操作说明](assets/Guide.txt) · [性能实测](docs/performance.md) · [自动测试](https://github.com/angery1/QuickCmd/actions/workflows/windows.yml)

![QuickCmd 菜单，包含预置的 iPad 恢复命令和三个用法示例](docs/quickcmd.png)

发行包仅预置「恢复 iPad USB 连接」。图中其余三项用于演示。

## 开始使用

1. 在 Releases 中下载 `QuickCmd-1.2.0-windows.zip`，将整个文件夹解压到自己可写的本地目录。建议使用 Windows 11 x64 和 .NET Framework 4.8 或更高版本。
2. 双击 `QuickCmd.exe`，或用 **Win + R** 输入可执行文件的完整路径。无需常驻进程、全局快捷键、额外服务或修改 PATH。
3. 在顶部输入 `calc`、`cmd`、`notepad`、`%TEMP%`、`shell:Downloads` 或 `ms-settings:display` 后按 **Enter**。也可以按 **Ctrl + O** 浏览文件。成功提交启动请求后，直接运行窗口会关闭。
4. 想保留这行输入时，点击「＋ 新建」，填写名称并保存。保存不会执行。下次输入关键词，按 **↓** 选中快捷命令，再按 **Enter**。也可以直接点击该行右侧的播放按钮。
5. 星标可置顶。按 **F2** 改名或编辑。右键可以复制、移动或删除记录。删除记录会保留目标文件。

## 窗口和输入

- 窗口默认在鼠标所在屏幕的左下角打开。拖动顶部空白处移动，拖动边缘或角落调整宽高。默认高度跟随清单，最多显示约五行，其余可以滚动查看。
- 用右下角 **− / +**、**Ctrl + 滚轮** 或 **Ctrl + 加减号** 在 80% 至 150% 之间整体缩放。点百分比或按 **Ctrl + 0** 恢复默认大小及位置。红色关闭，黄色最小化，绿色切换放大和默认大小。
- 退出时将改动过的尺寸和比例保存在程序目录下的 `window.json`。QuickCmd 不另存临时运行历史，也不读取或修改 Windows 的运行历史。
- 直接运行会把目标和参数交给 Windows Shell。一旦输入文字，默认回车执行这一行，即使它和某条收藏部分匹配。按 **↓** 选择收藏，回到第一项后再按 **↑** 可返回直接输入。使用 **Ctrl + Shift + Enter** 申请以管理员身份运行输入的程序，先核对预览。
- 带空格的程序路径请用双引号包住，参数放在外面，例如 `"C:\Program Files\Demo App\demo.exe" --help`。请只运行自己信任的内容。直接运行采用当前用户目录作为工作目录。需要 CMD 内置指令时，明确写出 `cmd /k dir`。应用、文件关联和协议可用性取决于本机配置。

## 保存运行方式

| 运行方式 | 示例 |
| --- | --- |
| 直接运行 | `notepad`、`control printers` 或 `cmd /k ipconfig`，整行保存 |
| 程序或文件 | 浏览选取 `.exe`、`.lnk`、文档、`.cmd`、`.bat` 或 `.ps1` 等 |
| 文件夹 | `%USERPROFILE%\Downloads` |
| 网址 | `https://github.com/angery1/QuickCmd` |
| CMD 命令 | `ipconfig /all`，勾选「保留窗口」查看输出 |
| PowerShell 命令 | `Get-Date`，使用 Windows PowerShell，不加载个人配置 |
| Python 脚本 | 选择 `.py` 文件，需在 PATH 中安装可用的 Python 3 |

「程序或文件」和「Python」模式将路径与参数分开填写，带空格的参数用英文双引号包裹。保存为文件或文件夹的相对路径从 QuickCmd 所在文件夹解析。用 **Ctrl + N** 新建，**Ctrl + K** 搜索，**Ctrl + Enter** 保存编辑。按 **Esc** 先清空搜索，再按一次关闭菜单。这些快捷键只在程序内有效。

## iPad 与华硕多屏中心

该预置项适用于已安装 GlideX 且系统中有 `GlideXService` 的电脑。插好数据线、解锁 iPad，确认没有投屏或文件传输，再运行该项。脚本先询问是否继续。按 **N** 取消，按 **Y** 将请求管理员权限以重启此服务。**重启会中断正在进行的多屏连接。** 完成后请到「多屏中心 → 延伸」核实 USB 标识。若无需这项功能，可直接删除该记录。

只检查服务及本机连接时，在解压目录下运行 `.\GlideX-USB.cmd --check`。返回值 `0` 表示观察到该进程连接到本机的 27015 端口，`2` 表示未观察到连接，`3` 表示未确认服务正常运行。端口检查无法确认某台 iPad 的实际投屏状态。

## 数据和权限

- `commands.json` 是明文清单，保存时会保留上一版 `commands.bak.json`。不要在命令中保存密码或密钥。备份时请复制整个文件夹，另存外部脚本。
- **升级时先退出程序并备份。** 只替换程序和需要更新的配套文件，保留自己的清单。新包中的 `commands.json` 是示例。两份清单都不要提交到公开仓库。
- 清单在其他窗口被修改后，当前窗口会阻止覆盖。退出编辑，按 **Ctrl + R** 重新载入。若需恢复备份，关闭程序，另存当前文件，再将备份复制为 `commands.json`。
- 菜单不会自行添加启动项、重映射按键、修改系统关联或安装驱动。新保存的快捷命令默认开启运行前确认，关闭管理员选项。管理员命令会强制预览。只运行自己信任的命令、清单和脚本，它们可以实际修改系统。退出菜单不会终止已启动的其他程序。
- 移除时退出程序，备份需要的文件后移除该文件夹即可。

## 构建与验证

在 Windows x64 上使用 .NET Framework 4.8 自带的 C# 编译器，运行以下 PowerShell 命令。构建无需 NuGet 或联网。完整测试需要可从 PATH 调用的 Python 3。

```powershell
.\Build.ps1
.\Test.ps1
.\Test.ps1 -SkipBuild -Benchmark 1,100,250,1000
```

生成的菜单位于 `artifacts\QuickCmd`。测试使用隔离清单和临时文件，覆盖命令执行、备份、并发保存、损坏清单、界面布局和长列表滚动。管理员请求只验证执行计划，GlideX 只运行 `--check`。不会自动批准提权、重启服务或连接外部设备。
