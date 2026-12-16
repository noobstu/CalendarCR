# Repository Guidelines

## Project Structure

CalendarCR is in its initial setup.

- `README.md` introduces the project. Add setup and usage instructions here as the project grows.
- `AGENTS.md` contains contributor guidance.
- `PRODUCT.md` describes the desktop calendar and acceptance checks by phase.
- `START.md` contains prompt examples for the user. Run only the task the user requests.
- `.gitattributes` sets `* text=auto` so Git detects text files and normalizes line endings to LF in the repository.

There are no source, test, or asset directories yet. When adding the first implementation, document its directory layout and entry point in `README.md`.

## Desktop Development

- 先读 `PRODUCT.md`，用中文向初学者简述本轮计划。只做用户指定的阶段。讨论需求时先不写代码，明确要求实现时继续开发并验证。
- 首版使用 C#、.NET 10 和 WPF，交付独立的 Windows 窗口。日常使用应能双击 `CalendarCR.exe` 离线启动，无需浏览器或本地服务器。
- 将时间计算、界面和本地存储分开。首版用 `System.Text.Json` 将日程保存在当前用户的本地应用数据目录中。读取出错时保留原文件并提示用户。用独立的测试目录，避免改动个人日程。
- 在 `README.md` 中记录实际生成的程序路径、运行时依赖、数据位置和备份方法。验证启动、缩放、完全退出和重新打开后的数据。明确列出通过、失败或未验证的项目。
- 默认一个主 agent 工作。每轮结束时说明怎么试用，指出一处值得阅读的代码，并给一个五分钟的小练习。

## Development and Verification Commands

No build, local server, or test commands are configured. Run these checks from the repository root before committing.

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

The only commit is `Initial commit`, so no message convention is established. Prefer short, imperative subjects such as `Document local setup for CalendarCR`.

Keep each pull request focused. Explain the change and its purpose, list the checks you ran, and link any related issue. Include a screenshot when a visual change would be easier to review alongside the diff.
