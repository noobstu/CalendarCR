# Repository Guidelines

## Project Structure

CalendarCR is a Windows desktop weekly calendar built with C#, WPF, and .NET 10.

- `README.md` introduces the project. Add setup and usage instructions here as the project grows.
- `AGENTS.md` contains contributor guidance.
- `PRODUCT.md` describes the desktop calendar and acceptance checks by phase.
- `START.md` contains prompt examples for the user. Run only the task the user requests.
- `.gitattributes` sets `* text=auto` so Git detects text files and normalizes line endings to LF in the repository.

- `src/CalendarCR/` contains the WPF application. Start with `App.xaml` and `MainWindow.xaml`.
- `tests/CalendarCR.Tests/` contains the console test suite. Keep the entry point and directory layout in `README.md` current.

## Desktop Development

- 先读 `PRODUCT.md`，用中文向初学者简述本轮计划。只做用户指定的阶段。讨论需求时先不写代码，明确要求实现时继续开发并验证。
- 首版使用 C#、.NET 10 和 WPF，交付独立的 Windows 窗口。日常使用应能双击 `CalendarCR.exe` 离线启动，无需浏览器或本地服务器。
- 将时间计算、界面和本地存储分开。首版用 `System.Text.Json` 将日程保存在当前用户的本地应用数据目录中。读取出错时保留原文件并提示用户。用独立的测试目录，避免改动个人日程。
- 周历应一屏显示所选时段。缩放后检查首尾刻度、时间块比例和点击位置。显示偏好保存在 `display.json`，调整时段不得改写 `calendar.json`。
- 在 `README.md` 中记录实际生成的程序路径、运行时依赖、数据位置和备份方法。验证启动、缩放、完全退出和重新打开后的数据。明确列出通过、失败或未验证的项目。
- 默认一个主 agent 工作。每轮结束时说明怎么试用.
- 每轮对话同步更新md文件

## Development and Verification Commands

Run these commands from the repository root.

- `dotnet build .\src\CalendarCR -c Release` compiles the desktop app.
- `dotnet run --project .\tests\CalendarCR.Tests -c Release` runs checks in a temporary directory.

- `git status --short` lists modified and untracked files.
- `git diff` shows unstaged edits to tracked files.
- `git diff --cached` shows the staged changes, including newly staged files.
- `git diff --cached --check` flags whitespace errors and conflict markers in staged changes.

## Style and Naming

Use one `#` title per Markdown file and `##` headings for major sections. Indent nested bullets with two spaces. Wrap commands, paths, and filenames in backticks. Use repository-relative paths in examples.

No language-specific style, formatter, or linter is configured. Follow the chosen language's standard formatting and naming conventions when introducing code.

## Testing Guidelines

Preview edited Markdown and verify links and command examples. No automated test framework or coverage threshold exists. When adding tests, name each case for the behavior it verifies and document how to run the suite from a fresh checkout.

## Commits and Pull Requests

Recent commits use short subjects such as `V0.1`. Prefer short, imperative subjects such as `Fit the selected hours into the week view`.

Keep each pull request focused. Explain the change and its purpose, list the checks you ran, and link any related issue. Include a screenshot when a visual change would be easier to review alongside the diff.
