# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.13.0]

### Fixed

- Azure requests no longer time out after 30 seconds. An Azure deployment that
  has sat idle can hold the first request for about two minutes before the
  model starts (gpt-6-luna took 111 seconds for a one-word reply), so Azure
  now waits 180 seconds. Set `committy.azure.timeoutseconds` to change it;
  `committy --info` shows the value in effect.

## [1.12.0]

### Added

- Ways to skip committy for a commit:
  - `git -c committy.skip=true commit` skips the hook for that one commit; a
    `-c` setting never persists. `committy install-hook --alias [name]` also
    sets a global git alias for it (`git cq` by default). Setting
    `committy.skip` with `git config` turns the hook off until it is unset,
    and `committy --info` shows it.
  - `committy skip` skips the next commit in the repository (per worktree);
    `--cancel` undoes it and `--status` shows it.
  - Pressing Esc or `s` while the hook is generating skips the suggestion and
    opens the editor at once (Linux and macOS terminals).
- A skipped commit gets one comment line saying why, so a missing suggestion
  is never a mystery.

## [1.11.0]

### Added

- `committy config --no-titles-only` turns titles-only mode back off, and the
  interactive `committy config` now asks whether titles-only should be the
  default.

### Changed

- The prompt now says what counts as a breaking change, so suggestions add
  `!` only when users, scripts, or dependent code must change (a removed CLI
  flag, config key, or library API, a changed default or format), not for a
  renamed public method inside an application, a refactor, or a bug fix.
- Tests run on xunit v3 (`xunit.v3.mtp-v2` 4.0) under Microsoft Testing
  Platform; `global.json` selects it for `dotnet test`. Coverage now comes from
  `dotnet test --coverage` (Microsoft.Testing.Extensions.CodeCoverage) instead
  of coverlet.
- `committy --version` and the first line of `committy --info` show a
  7-character commit hash (`1.11.0+3186e64`) instead of the full 40
  characters.
- `install-hook` and `repair-hooks` report errors (a missing path, not a git
  repository, a hook committy did not write) on stderr like every other
  command, instead of on stdout. The exit code is still 1.
- Provider errors read "provider request failed: ..." instead of "Failed to
  generate commit message suggestions: ...", in both `committy` and the git
  hook's comment.
- `committy config` no longer writes built-in defaults (such as the
  `gpt-4.1-mini` deployment, the 300 second timeout or 2048 max tokens) when
  you press Enter on a setting that is not set, and a future change to the
  default reaches you. Each prompt shows the value stored in the scope being
  written and, when another scope's value or an environment variable is the
  one that applies, that too: `[unset; true from global applies]`,
  `[unset; 1 from $COMMITTY_TITLES_ONLY applies]`, `[unset; default 300]`, or
  `[gpt-4o; gpt-5 from local applies here]`. Settings whose value did not
  change are not rewritten, and the summary lists only what was written.
- `committy config` asks again when the timeout or a max tokens setting is not
  a whole number greater than 0, instead of saving a value that was then
  silently ignored.
- Azure max tokens can be cleared from `committy config` by answering `-`,
  which restores the default.
- The "Equivalent manual commands" that `committy config` prints quote values
  containing spaces, so they paste correctly.
- `repair-hooks` now repairs stale committy hooks in a custom
  `core.hooksPath` directory instead of skipping every repo that sets it.
  Hooks committy did not write are still left alone. The report marks these
  repos `[custom core.hooksPath: <dir>]`, since that directory may be tracked
  and shared with other contributors.

### Fixed

- `committy --info` lists all three built-in Azure token budgets, including
  800 for a large change, and the root command's `--model` and `--endpoint`
  help mention the openai provider.
- On Windows, committy writes UTF-8 to the console, so `✓`, `—` and
  non-ASCII characters in generated messages no longer print as `?`. The
  console's code page is restored on exit. Piped or redirected output
  (`committy | clip`) still uses the console's code page, because that is
  how clip and PowerShell decode it; use `committy --clipboard` or a UTF-8
  console for `—`, `✓` and emoji (see README, Troubleshooting).
- `committy config` shows current values from the scope it writes to. Before,
  `committy config --local` offered the global values and pressing Enter
  copied them into the repository, where they shadowed later global changes;
  plain `committy config` inside a repository did the reverse, copying local
  overrides into the global config.
- `repair-hooks --scan` no longer stops at the first repo whose hook it cannot
  read or write. That repo is reported as an error, the sweep continues, and
  the command exits 1 when any repo failed (it used to exit 0).
- File names with non-ASCII characters (such as `café.txt`) reach the model
  as written, not as octal escapes (`caf\303\251.txt`).
- The staged diff ignores `diff.srcPrefix` and `diff.dstPrefix` (git 2.45+),
  which changed the `a/` and `b/` prefixes committy reads file names from.
- The README now lists ICU as a Linux requirement. Release binaries have
  always needed it, and stop at startup on images without it (slim
  containers, minimal servers). Install the distro's ICU package, or set
  `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` to run without it.
- When the provider takes longer than the HTTP timeout, `committy` now prints
  an error naming the timeout (and, for the openai provider, the
  `committy.openai.timeoutseconds` setting) and exits 1. It used to exit 130
  with no output, as if Ctrl+C had been pressed. The git hook adds the same
  text as a comment.

## [1.10.0]

### Changed

- Release binaries are now Native AOT compiled: about 15 MB instead of about
  80 MB, with no first-run unpacking, so committy starts several times faster.
  Most noticeable on quick runs such as `--version`, `--info`, or the hook
  with nothing staged.
- Linux release binaries need glibc 2.35 or newer (Ubuntu 22.04, Debian 12,
  RHEL 9, or later).
- Building from source needs the platform's C toolchain (see the README).
- When the model returns an empty response, committy no longer substitutes
  "feat: implement changes", which the git hook pre-filled as a real message
  that could be committed by accident. The hook now adds a comment saying the
  model returned no message, and `committy` reports it as an error. A
  reasoning model that spends its whole token budget thinking is the usual
  cause; the message suggests raising its max tokens setting.
- Titles-only mode shows the titles the model returned, up to five, without
  numbering, bullets or code fences, and no longer pads a short list with
  placeholder titles.

### Fixed

- `committy repair-hooks --scan` no longer follows directory symlinks, so a
  link pointing back up the tree can't make it find the same repositories
  over and over.

## [1.9.0]

### Added

- `committy install-hook --force` (`-f`) replaces an existing
  `prepare-commit-msg` hook that committy didn't write, backing up the old one
  first.

### Changed

- `committy install-hook` no longer overwrites a `prepare-commit-msg` hook
  that committy didn't write. It leaves the hook in place and exits with an
  error that names the file; pass `--force` to replace it. Older committy
  hooks are still upgraded without asking.
- Committy only treats a hook as its own if the hook is exactly a version it
  installed. Hooks now carry a `# committy-hook-sha256:` line that proves they
  haven't been edited; older hooks must match one of the texts earlier
  releases shipped. A hook you wrote or edited, even one that calls
  committy, is no longer replaced by `install-hook` or `repair-hooks`.
- `install-hook` and `repair-hooks` now always back up a hook before
  replacing it, as `prepare-commit-msg.bak`, or as
  `prepare-commit-msg-saved_<timestamp>.bak` if a different backup is already
  there. `repair-hooks --backup` is no longer needed and is ignored.
- Requires git 2.28 or newer. On older git, committy now says "Your git is
  too old" instead of failing with a misleading error. A corrupt git config
  file is now reported as an error instead of being read as "nothing set".
- `committy install-hook --global` now installs into your existing
  `init.templateDir` if one is set, instead of pointing it at
  `~/.git-templates`. `~/.git-templates` is only created and configured when
  `init.templateDir` is unset. `repair-hooks --global` now exits non-zero if
  the template can't be updated.
- Committy now targets .NET 11. The release binaries are still
  self-contained, so no .NET install is needed to run them; building from
  source requires the .NET 11 SDK (pinned in `global.json`).
- Higher minimum CPU. .NET 11 raises the x64 baseline to x86-64-v2 on Linux,
  macOS, and Windows, so x64 builds need a CPU with SSE4.2 and POPCNT
  (roughly Intel Nehalem or AMD Bulldozer, 2008-2011, and newer). Windows
  Arm64 builds need a CPU with LSE atomics. On older CPUs committy exits at
  startup with "The current CPU is missing one or more of the baseline
  instruction sets." Stay on 1.8.0 if that affects you.
- Faster startup, mostly noticeable on Windows. Committy now reads all of
  its `committy.*` settings with a single `git config` call instead of one
  call per setting, and no longer runs a separate git check before reading
  the staged diff. A commit now starts 2 git processes, where an Azure
  OpenAI setup used to start more than a dozen.
- Dropped the CliWrap dependency. Committy now runs git and `az` with .NET
  11's built-in `Process.RunAndCaptureTextAsync`, so there is one fewer
  package to ship and keep up to date.
- Dropped the JetBrains.Annotations and Microsoft.Extensions.Http
  dependencies (the latter brought dependency injection, logging and options
  packages along to build one HTTP client). Updated System.CommandLine to 3.0
  and JDMallen.Toolbox.AI to 4.8.

### Fixed

- `committy config` setting up Azure sign-in in a repository whose own git
  config names another provider now says so, instead of failing with "Object
  reference not set to an instance of an object".
- When generation fails in the git hook, the note it adds to the commit
  message no longer repeats itself ("failed to generate AI suggestions
  (Failed to generate commit message suggestions: ...)"). Every command now
  exits with 130 when stopped with Ctrl+C.
- An unknown provider name (for example `--provider antropic` or a typo in
  `committy.provider`) is now reported as "Unknown provider" with the accepted
  values (`azure`, `anthropic`, `openai`), instead of silently falling back to
  Azure and complaining about a missing endpoint. `committy --info` shows it
  too, and the `committy config` menu asks again on an invalid choice.
- Staged diffs are read in git's plain format whatever your diff settings.
  `diff.noprefix`, `diff.mnemonicPrefix`, `diff.external`, `color.diff` and
  `diff.relative` no longer break the file list, send color codes or another
  tool's output to the model, or hide files outside the current directory.
- Git output is now always read as UTF-8, rather than in the console's code
  page, so non-ASCII text in a staged diff (accented letters, CJK, emoji)
  reaches the model intact. This mainly affected Windows. If git isn't
  installed or isn't on `PATH`, committy now says so plainly.
- Running committy with an empty redirected stdin (from a GUI client, a CI
  step, or `< /dev/null`) now falls back to the staged diff, as the `--no-git`
  help describes, instead of failing with "No patch data available".

## [1.8.0]

### Changed

- Commit message bodies are sized to the change. The prompt now says whether a
  change is small, medium, or large and lists every staged file with its line
  counts; large changes get a summary paragraph plus specific bullets (config
  keys and values, flags, files, dependency and version changes) instead of a
  two-sentence summary. The title+body token budget for large changes is 800
  (was 500); `committy.azure.maxtokens` / `committy.openai.maxtokens` still
  override it.
- Large diffs are condensed before they are sent. Lock and generated files
  (`pnpm-lock.yaml`, `package-lock.json`, `Cargo.lock`, `go.sum`, `*.min.js`,
  `*.pdf`, ...) and binary patches become one-line notes, three or more
  look-alike sibling files (e.g. translated `.resx` files) are shown once, and
  long diffs are truncated to 12,000 characters per file and 120,000 in total,
  so a big lock file no longer pushes the request past the model's limits.

## [1.7.0]

### Added

- **Keyless Azure OpenAI sign-in without the Azure CLI.** Set
  `committy.azure.auth` to `azureidentity`
  (`committy config --azure-auth azureidentity`) to sign in through a
  browser. `committy config` signs in once; the tokens stay in an encrypted
  cache in the system keyring, so commit hooks run without prompting.
- `committy.azure.credential` (`--credential`) picks the sign-in:
  `interactivebrowser` (default), `devicecode`, `default`
  (`DefaultAzureCredential`), `azurecli` or `azd`.
- For a browser or device code sign-in, `committy config` offers the signed-in
  `az`'s tenant when none is saved (personal Microsoft accounts need one).
- A commit hook never opens a browser: with no usable sign-in it adds a
  comment saying to run `committy config`.
- `committy --info` shows the credential, tenant, scope, and whether a sign-in
  is saved.
- `committy config` prompts accept a value wrapped in quotes (e.g. a pasted
  `"<tenant id>"`); one matching pair of surrounding quotes is removed. API
  keys are still taken exactly as typed.

### Changed

- Requires `JDMallen.Toolbox.AI` 4.6.0 and adds `JDMallen.Toolbox.AI.Azure`
  4.6.0.

## [1.6.0]

### Added

- **Keyless Azure OpenAI sign-in (Microsoft Entra ID).** Set
  `committy.azure.auth` to `azurecli` (`committy config --azure-auth azurecli`)
  and committy sends an Entra ID bearer token from the signed-in Azure CLI
  instead of an API key. Optional `committy.azure.tenant` (`--tenant`),
  `committy.azure.scope`, and `committy.azure.azpath` (for git hooks started
  from a desktop app whose `PATH` lacks `az`). `apikey` stays the default.
- `--azure-auth` and `--tenant` on the root command, to override the auth
  method or tenant for one run.
- `committy config` with `azurecli` skips the API key step and instead shows
  the `az` it found and the signed-in account (read-only `az account show`),
  or the `az login` command to run.
- `committy --info` shows the auth method, and for `azurecli` the tenant,
  scope, `az` location, and sign-in command.

### Changed

- Requires `JDMallen.Toolbox.AI` 4.5.0.

### Fixed

- A multi-line error from the commit hook is now commented out on every line,
  so no part of it can end up in the commit message.

## [1.5.0]

### Added

- **Token usage.** When the provider reports usage, the hook ends the commit
  message with a comment such as
  `# Committy: 1,234 tokens (1,200 in, 34 out)`, placed above the diff when
  committing with `--verbose`. Every run (hook or manual) is added to lifetime
  totals in `usage.json` in the local app data directory.
- **`committy --info`.** Shows the configuration in effect for the current
  directory, so a repository's local git config is reflected, along with the
  source of each setting (flag, `git config --local`/`--global`/`--system`,
  environment variable, or default), whether the API key is set (never its
  value), and the lifetime token total and average per run.

### Changed

- Requires `JDMallen.Toolbox.AI` 4.4.0: completions go through
  `GetCompletionAsync` instead of the deprecated `CompleteAsync`, and usage is
  kept with its `TokenUsageLog`, shared with shelly.

## [1.4.0]

Fixes Azure OpenAI reasoning deployments (o-series, gpt-5 and later, e.g.
gpt-6-luna), which rejected every request.

### Added

- **`committy.azure.reasoningmodel`.** Set it to `true` for a reasoning
  deployment: `temperature`, which those models reject, is then not sent, and
  the generation budget defaults to `2048` instead of the built-in 100/500,
  because the hidden reasoning is spent from the same budget. `committy config`
  asks for it (y/n).
- **`committy.azure.maxtokens`.** Optional generation budget for Azure, for a
  reasoning deployment or not. Unset keeps the defaults above.

### Changed

- **`committy config` no longer asks for or stores the API key in git
  config.** Keys live in environment variables (`AZURE_OPENAI_API_KEY`,
  `ANTHROPIC_API_KEY_COMMITTY`, `OPENAI_API_KEY_COMMITTY`). The command now
  ends by saying whether that variable is set, without showing its value. On
  Windows it offers to save the key as a user environment variable (input
  masked, written after the git config); `config --api-key` saves it there
  without asking. On Linux and macOS it prints the line for your shell's
  startup file, from `$SHELL`, and edits nothing. A key already in git config
  from an earlier version is still read as a fallback, which also keeps
  commits from desktop apps working; `committy config` points it out and
  suggests removing it only if you commit from terminals alone. On Linux it
  also shows the `~/.config/environment.d/committy.conf` line that gives
  desktop-session apps the key.
- **git config now wins over environment variables for every setting except
  API keys.** The order is CLI flag, git config, environment variable, default,
  so a stale `AZURE_OPENAI_DEPLOYMENT`, `ANTHROPIC_MODEL`, `OPENAI_MODEL`,
  `OPENAI_BASE_URL`, `AZURE_OPENAI_ENDPOINT_HOST`, `COMMITTY_PROVIDER` or
  `COMMITTY_TITLES_ONLY` export no longer overrides `committy config`. Those
  variables still apply when the git config key is unset. API keys keep CLI
  flag, environment variable, git config, so a key can stay out of
  `~/.gitconfig`.
- **`COMMITTY_TITLES_ONLY` and `committy.titlesonly` no longer combine.**
  Previously either one being true turned titles-only on; now an explicit
  `committy.titlesonly false` wins over the variable. `--titles-only` still
  forces it on.
- **JDMallen.Toolbox.AI 3.1.0 -> 4.2.1.** Azure requests now send
  `max_completion_tokens` instead of the deprecated `max_tokens`, which
  reasoning models refuse, and no longer send `top_p`, `frequency_penalty` or
  `presence_penalty` (the service defaults). Non-reasoning deployments behave
  as before.

### Internal

No behavioral change for users; recorded so the diff between 1.3.0 and 1.4.0
reads cleanly.

- **Projects and solution renamed with a `JDMallen.` prefix**, matching the
  other JDMallen repos: `JDMallen.Committy.slnx`,
  `src/JDMallen.Committy/JDMallen.Committy.csproj` and
  `test/JDMallen.Committy.Tests/JDMallen.Committy.Tests.csproj`. The binary is
  still `committy` (`<AssemblyName>` is unchanged), and so is the
  `committy/<version>` User-Agent built from it. `scripts/publish.sh` points
  at the new project path.
- **`.editorconfig` added,** and the solution reformatted to it: tabs, 80-column
  wrapping, and ALL_UPPER constants. Rider keeps enum members PascalCase
  (`resharper_csharp_naming_rule.enum_member`). CA1711 is off for tests, where
  xUnit's `[CollectionDefinition]` markers are named `*Collection`.
- **Public constants renamed to ALL_UPPER,** e.g.
  `CommittyConfigResolver.DefaultDeployment` -> `DEFAULT_DEPLOYMENT`,
  `ProviderKey` -> `PROVIDER_KEY`, and
  `CommittyConfig.DefaultTimeoutSeconds` -> `DEFAULT_TIMEOUT_SECONDS`. The
  git config keys and environment variable names they hold are unchanged.
- **`CommittyConfigResolver` is now a static class;** every member already was.
- **Resolver lookups are injectable.** A `ResolveAsync` overload takes the
  environment-variable and git config readers, so the precedence tests run
  without touching the real environment or `~/.gitconfig`.
- **New tests:** the Azure request body (`AzureProviderTests`), resolution
  order (`CommittyConfigResolverTests`) and the API-key step of
  `committy config` (`ApiKeySetupTests`).

## [1.3.0]

Adds a third provider: any endpoint speaking the OpenAI
`/v1/chat/completions` API, which covers openai.com and — the motivating case —
models you host yourself via llama.cpp, llama-swap, Ollama, vLLM, or LM Studio.
The Azure and Anthropic paths are unchanged.

### Added

- **`openai` provider (alias `local`).** Select it with
  `committy config --provider openai`, `--provider openai` on a single run, or
  `COMMITTY_PROVIDER=openai`. It needs a base URL and a model name; `--endpoint`
  doubles as the base URL and `--model` as the model, so no new flags were added.
  New git config keys: `committy.openai.baseurl`, `committy.openai.model`,
  `committy.openai.apikey`, `committy.openai.timeoutseconds`, and
  `committy.openai.maxtokens`; new environment overrides: `OPENAI_BASE_URL`,
  `OPENAI_MODEL`, and `OPENAI_API_KEY_COMMITTY`.
- **Optional API key.** Unlike the other providers, a missing key is valid rather
  than a misconfiguration — self-hosted runners generally accept anonymous
  requests, and no `Authorization` header is sent when none is set.
- **Reasoning-model support.** Thinking blocks are stripped before parsing,
  whether the server splits them into `reasoning_content` or inlines them as
  `<think>…</think>`.
- **`committy config` prompts for the OpenAI fields** and offers the provider as
  choice 3 in the interactive picker.

### Changed

- **The HTTP timeout is now per-provider,** and the transport is built after the
  config resolves rather than once at startup. Azure and Anthropic keep the
  previous 30 seconds; `openai` defaults to 300, because a self-hosted model may
  spend minutes loading weights before its first token.
- **The token budget is now overridable.** `CommitMessagePrompt.Build` takes an
  optional budget, and the `openai` provider defaults it to 2048 in place of the
  built-in 100 (titles) and 500 (title + body). A reasoning model spends most of
  its output on a thinking block that is then discarded, so the 100-token titles
  budget would leave nothing behind.
- **`JDMallen.Toolbox.AI`** upgraded from 3.0.0 to **3.1.0**, which supplies the
  underlying `OpenAICompatibleChatClient`.
- **`publish.sh` moved to `scripts/publish.sh`,** next to the engine it sources,
  which is also where the vendored `publish-dotnet.sh` header documents the
  wrapper as living. Build it with `./scripts/publish.sh`; arguments are
  unchanged. The wrapper resolves `repo_root` one directory up and still `cd`s
  there, so relative paths (`src/Committy/Committy.csproj`, `dist/`) mean the
  same thing regardless of where you invoke it from.

### Internal

No behavioral change for users; recorded so the diff between 1.2.0 and 1.3.0
reads cleanly.

- **The `HookRepairOutcome` switch in `HookRepairer` is now exhaustive.**
  `AlreadyCurrent` and `NoHook` are listed explicitly as no-ops, and an
  unrecognized outcome throws `ArgumentOutOfRangeException` instead of falling
  through silently — so adding a case to the enum surfaces as a failure rather
  than a skipped repo.
- **`CommittyConfigResolver.ResolveAsync` is now static.** It held no state;
  `Program.ResolveConfigAsync` calls it directly instead of constructing a
  resolver per invocation.
- **Guard clauses inverted** in `CommittyService.ReadPatchFromStdinAsync` (the
  stdin-missing throw comes first) and in the masked-password reader in
  `Program.cs` (control characters `continue` early). Same behavior, less
  nesting; `HookRepairer.DiscoverRepos` returns a collection expression in place
  of `.ToList()`.
- **`Directory.Build.props` and `Committy.slnx` reindented** with spaces and
  spaced self-closing tags, matching what the IDE emits; `CHANGELOG.md` joins
  the solution's Solution Items folder.
- **Test tidy.** The OpenAI provider test constants are `BASE_URL` and `MODEL`,
  and a few long expressions wrap one argument per line.

## [1.2.0]

### Added

- **`--git-dir <dir>` option for `committy repair-hooks`** (repeatable). Targets a
  headless repository directly—a separate git directory with no in-tree `.git`,
  such as a `~/.cfg` dotfiles repo driven by `git --git-dir=~/.cfg
  --work-tree=~`—which `--scan` intentionally skips during a recursive sweep.
  `committy install-hook` already accepted such a directory as its `repo`
  argument; the description now calls that out explicitly.

### Fixed

- **`committy install-hook` ignored a repository's `core.hooksPath`.** It always
  wrote the `prepare-commit-msg` trampoline to `<gitdir>/hooks`, so in a
  repository configured with a custom hooks directory (e.g. a repo-tracked
  `.githooks` folder) the hook was installed somewhere git never looks and
  silently never ran—even though `committy repair-hooks` already handled this
  case correctly. Installation now resolves the hooks directory the same way
  git does (respecting `core.hooksPath`) and prints a note when that directory
  differs from the default, since a custom hooks path may be tracked by git and
  shared with other contributors.

## [1.1.0]

A feature release. It rearchitects committy's chat generation onto the
**`JDMallen.Toolbox.AI`** package, adds an **Anthropic (Claude)** provider
alongside Azure OpenAI, and moves hook installation and credential storage out of
standalone shell scripts and into the binary itself via new `config`,
`install-hook`, and `repair-hooks` subcommands. It also adds a titles-only mode.
The CLI contract is backward compatible—the existing flags (`--api-key`,
`--endpoint`, `--deployment`, `--no-git`, `--clipboard`) and `AZURE_OPENAI_*`
environment variables still work, and everything new is additive—so this is a
minor bump despite the internal provider rearchitecture and the removal of the
`Azure.AI.OpenAI` / `OpenAI` SDKs and the hand-rolled HTTP service layer.

Note: the `install-git-hook.sh` / `install-git-hook.ps1` scripts are gone (use
`committy install-hook`), and hooks installed by 1.0.0 should be refreshed with
`committy repair-hooks` to pick up the new binary-owned trampoline.

### Added

- **Anthropic (Claude) provider.** committy can now target Anthropic in addition
  to Azure OpenAI, selected by the `committy.provider` git config (or the
  `COMMITTY_PROVIDER` environment variable, or `--provider`/`-p`). Anthropic
  credentials and model come from `ANTHROPIC_API_KEY_COMMITTY` / `ANTHROPIC_MODEL` (or
  `--api-key` / `--model`), defaulting to `claude-haiku-4-5-20251001`.
- **`committy config` subcommand.** Persists the provider and credentials to git
  config—global by default, or `--local` for the current repository—prompting
  interactively for any values not supplied as flags, masking secrets, and
  printing the equivalent manual `git config` commands. committy reads these at
  commit time.
- **`committy install-hook` subcommand.** Installs the `prepare-commit-msg`
  trampoline hook locally or globally (`--global`). The binary owns the hook text,
  so installation works from any directory as long as `committy` is on `PATH`;
  this replaces the old `install-git-hook.sh` / `install-git-hook.ps1` scripts.
- **`committy repair-hooks` subcommand.** Replaces stale committy-managed hooks
  with the current trampoline: the current repository by default, `--scan <dir>`
  to sweep a tree recursively (repeatable), and `--global` to re-stamp the global
  template, with `--dry-run` and `--backup`. Only committy-managed hooks are
  touched; foreign hooks are reported and left alone.
- **`committy prepare-commit-msg` subcommand.** The git hook entry point is now a
  first-class subcommand. It no-ops on an empty staged diff, validates the
  resolved config, composes suggestions into the commit message file, and never
  returns a non-zero exit code—a hook failure must not block a commit.
- **Titles-only mode.** `--titles-only` / `-t` (or the `committy.titlesonly` git
  config / `COMMITTY_TITLES_ONLY` environment variable) generates five title-only
  suggestions instead of a single title-plus-body message.
- **Layered configuration.** A `CommittyConfigResolver` resolves every setting
  with the precedence CLI flag → environment variable → git config → built-in
  default, with keys living under the `committy.*` git config section.
- **`global.json`** pinning the .NET SDK and a **`nuget.config`** pinning
  `nuget.org` as the sole package source, for reproducible builds.
- **CI/release automation.** A GitHub Actions release workflow
  (`.github/workflows/release.yml`) that builds the per-RID archives, generates
  `SHA256SUMS.txt`, tags the pushed commit with the raw semver (no `v` prefix),
  and creates a GitHub release whose notes are this version's `CHANGELOG.md`
  section (extracted with an `awk` script).
- **`LICENSE`** file.
- Expanded **README**, and new unit tests covering the commit-message pipeline,
  config resolution, and the hook installer and repairer.

### Changed

- **Chat generation rearchitected onto `JDMallen.Toolbox.AI` (3.0.0).** The
  hand-rolled Azure service (`AzureOpenAIService`) and HTTP plumbing (`Http`,
  `HttpService`, `IHttpService`) are replaced by a `ChatCompletionClientFactory`
  that maps committy's config onto Toolbox.AI clients (`AzureOpenAIChatClient` /
  `AnthropicChatClient`). All completions now share a single
  `IHttpClientFactory`-backed `HttpClient` (30s timeout).
- **CLI restructured into subcommands.** The root command still generates messages
  from a staged diff (read from stdin, or `git diff --cached` directly unless
  `--no-git`, with `--clipboard`/`-c` to copy the first suggestion), but hook and
  credential management now live under dedicated `config`, `install-hook`,
  `repair-hooks`, and `prepare-commit-msg` subcommands instead of standalone shell
  scripts.
- **Publishing refactored to the shared engine.** `publish.sh` is now a thin
  wrapper that sets per-app variables (exe name, runtimes) and sources a vendored,
  shared `scripts/publish-dotnet.sh` engine; the default RID set (`linux-x64`,
  `linux-arm64`, `win-x64`, `win-arm64`, `osx-x64`, `osx-arm64`) is unchanged.
- **Solution migrated to `.slnx`.** The `Committy.sln` MSBuild solution is
  replaced by the XML-format `Committy.slnx`.
- **Single version source of truth in `Directory.Build.props`.** `<Version>` is
  set there (so it applies to every project, app and tests) and read by both
  `publish.sh` and the release workflow; it is bumped to `1.1.0`.

### Removed

- **`Azure.AI.OpenAI` (2.8.0-beta.1) and `OpenAI` (2.8.0) SDK dependencies**,
  replaced by the lightweight Toolbox.AI clients.
- **Hand-rolled service layer**: `AzureOpenAIService`, `IAzureOpenAIService`,
  `Http`, `HttpService`, and `IHttpService`.
- **`install-git-hook.sh`, `install-git-hook.ps1`, and `publish.ps1` scripts**,
  replaced by the `install-hook` / `repair-hooks` subcommands and the shared bash
  publish engine.

## [1.0.0]

Initial release. A CLI that turns a staged git diff into AI-generated commit
message suggestions using Azure OpenAI, usable directly from the terminal or as a
`prepare-commit-msg` git hook.

### Added

- **Diff-to-commit-message CLI.** Reads the staged diff—from stdin, or by calling
  `git diff --cached` directly unless `--no-git` is given—and prints AI-generated
  commit message suggestions; `--clipboard` / `-c` copies the first suggestion to
  the clipboard (via `TextCopy`).
- **Azure OpenAI backend.** Built on the `Azure.AI.OpenAI` / `OpenAI` SDKs behind
  an `AzureOpenAIService`, configured via the `--api-key`, `--endpoint`, and
  `--deployment` flags or the corresponding environment variables.
- **`prepare-commit-msg` git hook.** A `hooks/prepare-commit-msg` script plus
  `install-git-hook.sh` / `install-git-hook.ps1` installers (per-repository or a
  `--global` template) that drop AI suggestions into the commit message buffer.
- **Self-contained distribution.** .NET 10, published as single-file,
  self-contained binaries via `publish.sh` / `publish.ps1`.
- **Unit test suite** (`test/Committy.Tests`, xunit) covering the Azure OpenAI
  service, the committy service, and git interaction.
- A **README** documenting installation, configuration, and usage.
