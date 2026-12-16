# CalendarCR

CalendarCR 是一款计划在 Windows 上运行的个人周历，用来安排空闲时间、记录实际投入，并按目标回顾进度。

## 如何开始

阶段 01 已实现单次日程周历。打开 `artifacts\CalendarCR\`，双击 **CalendarCR.exe**。保留同目录的 DLL 和两个 JSON 配置文件。程序可离线运行，无需浏览器、终端或服务。

用左右箭头切周，用「回到本周」返回。绿色圆圈标记今天，滚轮可查看全天。点击空白处会按 15 分钟预填开始时间，也可点「新增日程」并手动输入具体分钟。点击时间块可编辑或删除，悬停查看完整标题和时间。相邻日程可保存，结束时间最晚为当天 23:59。

- [产品计划](PRODUCT.md) 列出了六个阶段和各自的验收步骤。
- [协作约定](AGENTS.md) 说明了开发、测试和交付方式。
- [开工手册](START.md) 提供了分阶段开发的提示词。

## 桌面版方案

首版面向 Windows，使用 C#、.NET 10 和 WPF。界面在独立窗口中运行，日历可离线使用。开发时需要 .NET 10 SDK，可用 `dotnet --list-sdks` 检查。本机首版可依赖 .NET 10 桌面运行时，可用 `dotnet --list-runtimes` 检查是否有 `Microsoft.WindowsDesktop.App 10.x`。

## 项目结构与运行过程

源代码在 `src/CalendarCR/`。扩展名为 `.xaml` 的文件描述窗口和控件，对应的 `.xaml.cs` 文件用 C# 处理操作。

1. `App.xaml` 是 WPF 启动入口，指定打开 `MainWindow.xaml`。
2. `MainWindow.xaml.cs` 读取日程，找到本周一，画出七列和时间轴。
3. `ScheduleBlock.xaml.cs` 用开始分钟数计算时间块的顶部位置，用持续分钟数计算高度。每小时占 88 个 WPF 布局单位。
4. `EditorWindow.xaml.cs` 接收输入。`Schedule.cs` 计算结束时间，检查时长和重叠。
5. `CalendarStore.cs` 用 `System.Text.Json` 把新列表写入临时文件，替换成功后才更新内存中的列表。

## 日程数据与备份

第一次保存后，在文件资源管理器地址栏输入 `%LOCALAPPDATA%\CalendarCR` 即可找到 `calendar.json`。退出程序后，把它复制到其他目录备份。恢复时先退出并另存当前文件，再把备份放回原位。读取失败时程序会提示并暂停编辑。更新程序、清理构建目录不会清除日程。

## 开发与测试

在仓库根目录使用 PowerShell，每次按需要运行一行。重新发布前先退出发布版。

```powershell
# 编译
dotnet build .\src\CalendarCR -c Release
# 从源码运行，默认使用个人日程
dotnet run --project .\src\CalendarCR
# 在独立临时目录测试时间规则、增删改和读写失败保护
dotnet run --project .\tests\CalendarCR.Tests -c Release
# 生成可双击的程序
dotnet publish .\src\CalendarCR -c Release --no-self-contained -o .\artifacts\CalendarCR
```

若要隔离手动测试，可在当前 PowerShell 窗口中先执行 `$env:CALENDARCR_TEST_DIR = Join-Path $PWD 'artifacts\manual-test'`，再运行程序。关闭该 PowerShell 窗口后，从资源管理器双击仍使用个人目录。

### 阶段 01 验证记录

- 已通过本机窗口检查，包括启动、空白处新增、相邻时间块比例、切周、退出重开、缩窄与最大化、滚动、冲突提示和修改。
- 19 项自动化检查通过，包括删除一项保留另一项、文件损坏和写入失败保护。没有失败项。
- 未手动确认删除弹窗，也未在其他电脑或断网环境测试。窗口测试使用独立目录。

