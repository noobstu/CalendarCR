# Repository Guidelines

## Project Structure

CalendarCR is in its initial setup. The root contains three files.

- `README.md` introduces the project. Add setup and usage instructions here as the project grows.
- `AGENTS.md` contains contributor guidance.
- `.gitattributes` sets `* text=auto` so Git detects text files and normalizes line endings to LF in the repository.

There are no source, test, or asset directories yet. When adding the first implementation, document its directory layout and entry point in `README.md`.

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
