# Changelog

All notable changes to this project will be documented in this file.
Format: [Keep a Changelog](https://keepachangelog.com/) / [SemVer](https://semver.org/).

## 2.8.0 — 2026-12-28

### Upgrading
- **`--screen` coverage can go up, and a run that was exit 3 can now be exit 0 or 1.** Controls with no
  text and no colour measurement no longer count against coverage (below). The static entry is unchanged:
  the same project gives the same pairs, findings and exit code as 2.7.0. Nothing to rewrite.

### Fixed
- **The screen entry no longer counts a control with no text and no colour measurement against
  coverage** (a colour swatch, a slider, an image-only button). There was nothing there to grade, yet
  each one counted as a miss, so a screen of pictures fell under the coverage floor and the run was
  exit 3 on its own. Such controls are now left out of coverage and counted out loud
  (`left out of coverage: N control(s) …`, and a line in the HTML report's coverage card). "No text" is
  believed only in a recording that measured text at all; a control the scenario list requires, or one
  another theme of the same screen measured a colour for, stays in coverage as before.

## 2.7.0 — 2026-12-28

### Fixed
- **A screen recording whose `fontWeight` is written `700.0` or `7e2` no longer crashes the run.** The
  shared format's `integer` accepts any whole JSON number, and the schema check let those through, but the
  reader then called `GetInt32`, which throws on them — an unhandled exception outside the exit-code
  contract instead of a reading. They are now read as 700; a fractional weight is still an input error.

### Added
- **The screen entry skips the contrast of a control measured as disabled** (shared screen format
  rule 1.12: a control may carry `"enabled": false`). WCAG 1.4.3 and 1.4.11 set no minimum for an
  inactive control, the same reason the static entry exempts `IsEnabled=False` triggers. A skipped pair
  still counts as graded (coverage does not drop) and is always counted out loud —
  `disabled: N pair(s) skipped -- …` whenever N is above 0, and `skipped-disabled` in the HTML report.
  When one control is merged across themes, it is skipped only if **every** recording of it says
  `false`, including a recording whose colour could not be read; a missing `enabled` means enabled,
  the strict side. `enabled` that is not a boolean is an input error, exit 2. An exporter that never
  writes the field gets exactly the results it got before.
- **`--html <file>` works with `--screen`.** A single-file report of the measured run, one section per
  recording (platform, language, theme, scenario, control state, scale): every graded pair with its
  foreground and background swatches, ratio, threshold and that recording's verdict (`fail`, `warn`,
  `ok`, `exempt`, `skipped-disabled`), noted when the pair's verdict comes from another theme, and every
  control that could not be graded with its reason and sample box. Same escaping, same
  Content-Security-Policy and same output contract as the static report (a file that cannot be written
  is exit 2; the exit code is otherwise unchanged); `--lang zh-Hant` translates it. `--json`, `--sarif`,
  `--md` and both baseline modes are still a usage error with `--screen`: their shape is frozen and the
  measured result does not fit it.
- **`combination.platform` accepts `"linux"`** (shared screen format rule 1.12).

### Security
- **The Action checks `working-directory` for links before it enters it, not after.** In 2.6.0 the audit step
  set `working-directory:`, so the runner had already changed into that folder — through the link, and on
  Windows to a network share it pointed at, offering the machine's credentials — before the step's script
  refused it. The step now starts in the workspace, walks the path, and only then changes into it. A
  `working-directory` that does not exist is now an error annotation and exit 2 from the gate step, like a
  link, instead of the runner failing the step. Nothing changes for a working directory without a link.

## 2.6.0 — 2026-12-26

### Upgrading
- **A palette file named in the config file must have the extension its key is for.** `palette.csharpFile`
  takes a `.cs` file and `palette.darkFile` / `palette.lightFile` a `.xaml` or `.axaml` file (any case);
  anything else is a config error, exit 2, checked on the resolved path before anything touches the file
  system. This tightens validation, which the 1.0 freeze reserves for a major; it ships in 2.x as a
  security fix. The config travels with the branch being scanned and may name a file outside the root
  (monorepos share a palette that way, and still can), so without it a pull request could make a CI run
  report whether any file on the machine exists — `.git/config`, an SSH key, a `.env` — and, with a custom
  `palette.csharpPattern`, leak a few bits of its content through the exit code and message. No
  documented example and none of the maintainer's projects names another extension; a config that does
  now fails with a message naming the allowed ones.
- **Four more paths that go through a symbolic link or junction are refused, exit 2.** They were
  planned for 3.0, since refusing them turns a passing setup into exit 2; they ship now as a security
  fix, for the same reason as the palette extensions above: the branch being scanned can commit the
  link, and the run then reads or writes wherever it points (on Windows a link to a network share also makes the CI machine
  connect to it, offering its credentials). The four:
  - a `--baseline` file that is, or sits in a folder that is, a link (`--baseline goes through …`; the
    file is also read only up to the length the file system reports, as the config file already was);
  - a root that leaves the working directory through a link on the way (`root: ../src/App` with `src`
    a link — the check used to look only at the part under the working directory);
  - an output path that leaves it the same way (`--json ../reports/x.json` with `reports` a link);
  - in the Action, a `working-directory` that goes through a link inside the checkout (an `::error`
    annotation; the audit does not run and the gate step fails with exit 2, since the CLI starts in the
    link's target and cannot see it).

  A link above the folder the path shares with the working directory is the machine's, not the
  branch's, and is still followed (a checkout that sits under a link, macOS's `/tmp`). If one of these
  now fails, give the real path. None of the documented examples and none of the maintainer's
  workflows has this shape.

### Security
- **Links are checked before a path is touched, not after.** The scan root was checked with
  `Directory.Exists` before the check that refuses a root reached through a symbolic link or junction,
  an output path (`--json`, `--sarif`, `--md`, `--html`, `--write-baseline`) asked about the file itself
  before the folders above it, and the probe that decides whether a theme file has a dark/light
  counterpart (`Dark/Colors.xaml` → `Light/Colors.xaml`) called `File.Exists` on a path the walk never
  enumerated. Each of those resolves the path through any link on the way, so a link to a network share
  made the CI machine connect to it — on Windows offering its credentials — before, or without, the
  refusal. The checks now walk from the outside in and stop at the first link; a counterpart reached
  through a link counts as absent, as the walk does not see it either. The answer for a path with no
  link on it is unchanged.
- **A .NET MAUI `BasedOn` chain is followed at most 64 styles deep**, as the WPF chain already was
  (`StyleIndex.MaxBasedOnDepth`). Every style walked its whole chain, so a chain of N styles cost N² steps;
  past the cap the rest counts as a base outside the project, the same answer as a base that cannot be
  found.

## 2.5.0 — 2026-12-26

### Upgrading
- **A style with more than 1024 trigger states (times the content layers in its template) is no longer
  graded state by state.** Each element that uses it is recorded once as a new unresolved reason,
  `too-many-states` (an open set, so consumers already accept it; the usage statistics send it as
  `other`), and none of its states is graded. Grading every state of every use is E×T results for a style
  with T triggers used by E elements, which a hostile branch can make quadratic in its size. The bound
  comes from the corpus: the 25 public projects peak at 33 (MahApps' `MultiSelectionComboBox`, 11 states ×
  3 layers), so no real project reaches it. No exit code was added — the elements count in the coverage
  denominator, so a project made of such styles falls below the coverage floor and exits 3.
- **The same unresolved site is recorded once per element and style, not once per state.** When a
  style's triggers change something other than the colour the tool could not read (the hover state only
  sets `Opacity`, say), every state hit the same unreadable foreground or background and the element was
  recorded as unresolved once per state — T identical sites. It is now one, as the non-text check already
  did. **Unresolved counts go down and coverage goes up** on projects with such styles; a baseline
  written with `--fail-on-new-unresolved` reports the difference as paid off, which is the duplicates
  disappearing, not a fix. Rewrite the baseline with `--write-baseline` after checking the diff.
  Measured on the 25-project corpus: 12 projects change, unresolved 19,089 → 12,315 in total (MaterialDesign
  5,884 → 2,489, HandyControl 3,079 → 1,744), coverage up in each (HandyControl 6.3% → 13.7%); **not one pair,
  fail or warn changes**, and no project reaches `too-many-states`. Of the local snapshots only QuillNest
  moves (unresolved 103 → 87).
- **A project whose XAML mostly cannot be parsed now exits 3 instead of passing.** A file that fails
  to parse is in neither side of the coverage ratio (it has no pairs and no unresolved sites), so the
  coverage floor could not see it: 20 of 21 files unreadable still printed `coverage 100.0%` and
  `exit 0: all pairs meet AA`. When fewer than `--min-coverage` percent (default 50) of the XAML files
  this run walks could be parsed, the run now stops at exit 3 and says how many could not; it is the
  fourth trust check, after the coverage floor and before both baseline modes, so `--write-baseline`
  does not freeze such a run either. `--min-coverage 0` turns it off together with the coverage floor.
  The threshold and the wording follow XamlKeys' gate, so the four tools agree. Files excluded by
  `--exclude`/`--only` and files of another XAML dialect are not counted.
  Effect on the validation projects: the frozen summaries of the 25-project corpus and the three local
  snapshots record at most one parse error (HandyControl, 1 of 477 files), so none of them can reach the
  floor and no exit code there changes.
- **`--rules` refuses every audit flag, as the README always said.** Only the outputs and the target were
  refused; `--fail-on`, `--min-coverage`, `--strict-palette`, `--fail-on-new-unresolved`, `--show-ok`,
  `--show-unresolved`, `--expect-fingerprint`, `--expectations`, `--server`/`--commit`/`--branch` and a
  bare `--` were quietly ignored and the run exited 0 with a catalogue that did not reflect them. They
  are now exit 2, like the list `--push` already refused. `--rules` takes `--config` and `--lang`.
- **A config file whose whole content is JSON `null` is exit 2** in every entry. It was read as "no
  settings" and the run went ahead with the defaults, while a `null` section was already an error.
- **`--screen`: a scenario list must have `scenarioFormatVersion` 1 and `requiredControls`**, as the
  shared scenario schema (`schemas/scenario.schema.json`) has required since it was published. A list
  missing either, or with another version, is exit 2; before, a list without `requiredControls` was
  accepted with a note on the first line and the version was not read at all. `"requiredControls": []`
  is still accepted (it names none on purpose, and the note still says so). A `controls` entry that only
  has another tool's fields is not an error. The four tools made the same change.
- **`--screen` coverage counts controls, and a control is covered only if every recording that has it
  was graded.** The graded side counted merged pairs and the not-graded side counted once per recording,
  so the ratio moved with the number of themes rather than with what was read. A second, fully readable
  theme lowered it (the shared sample in two themes: 33.3% and exit 3, now 50.0% and exit 1, the same as
  one theme); a second theme that could not be read at all left it unchanged (a fully read light theme
  plus an all-`readFailed` dark one: 50.0% and exit 1, now 0.0% and exit 3). The pairs from the themes
  that were read are still graded and gated. The not-graded breakdown counts controls per reason.
- **The scan no longer follows symbolic links or junctions, and does not read a file that is a link**
  (security). A link committed to a scanned branch could point outside the folder you named, and the
  files behind it were audited and named in the report; a link pointing back up made the walk loop until
  the path was too long (exit 2). A project that deliberately links shared XAML in from elsewhere now
  audits only what is really under its root: audit the shared folder in its own run, or point the
  root at a folder that contains both. Nothing changes for a tree without links.
- **The Action installs the tool from an empty folder under `$RUNNER_TEMP`** (security). `dotnet tool install` reads
  `nuget.config` from the current folder upward, and the Action ran it in the workspace — on a pull
  request, the branch being audited, which could name its own package source. It now sees only the
  machine's and the user's NuGet sources. A workflow that relied on a `nuget.config` in the repository
  to install the tool from a private feed must add that feed to the user-level config in an earlier
  step instead (see the README). No input changed.
- **A palette file on a network or device path is a config error, exit 2** (security): `palette.darkFile`,
  `lightFile` and `csharpFile` refuse any value that starts with a slash or backslash followed by another
  one or by `?` — `\\server\share\…`, `//server/share/…`, and the `\\?\`, `\\.\` and `\??\` forms, including
  device forms of a local disk such as `\\?\C:\…` (write `C:/…`) — in every mode and on every OS, and
  check the resolved path again before touching the file system. The config travels with the branch being scanned, and checking that
  such a file exists made the CI machine connect to that host — on Windows, offering its credentials.
  Paths relative to the root, `../` and local absolute paths are accepted as before.

### Security
- **Console output escapes more than line breaks.** A line that starts with scanned text — the fail rows
  start with the file path — could begin with `::` (a GitHub Actions workflow command; a legal file name
  on Linux), `##vso[` works anywhere on an Azure Pipelines line, and bidirectional overrides and
  zero-width characters were printed as they are, reordering what the log shows or hiding a command
  from a filter. A leading `::` and every `##` are now split, and invisible format characters are
  written as `\uXXXX`. The Markdown report writes the same characters as `\uXXXX` inside its code spans.
  Console and Markdown are presentation; nothing frozen changes.
- **No XML file is read with DTD processing.** The audited XAML and several indexes were loaded with
  `XDocument.Load(path)`, which parses the DTD: external entities were refused (no resolver), but
  internal entities were expanded, so a scanned file could substitute values through one or inflate
  itself. Every XML read now goes through one reader with `DtdProcessing.Prohibit`; a file with a
  `<!DOCTYPE>` is a parse error, named and counted in `summary.parseErrors` like any other. XAML has no
  use for a DTD. SECURITY.md said this was already the case; its sample output is now the real one.
- The release workflow passes the version, the NuGet key and other step outputs to its scripts through
  `env:` rather than expanding them inside `run:`, and its demo gate checks the same report counts as
  CI (3 fail, 1 disabled-state exemption, 1 suppressed), not only the exit code. CI's Action job checks
  the first call's report before the second call replaces it, and runs with a workspace `nuget.config`
  that would break the install if the Action still read it.
- **A file whose name contains `%xx` is read from itself.** The path was handed to the XML reader as a
  URI, so `A%41.xaml` was read from `AA.xaml` — that file was audited twice and the other one never.
- **A crafted file in the scanned branch can no longer hang the run, exhaust memory or redirect what it
  reads and writes** (security scan of 2026-12-25). The branch being audited is untrusted input, and
  several parts of the tool did quadratic or worse work on it: unanchored regular expressions over
  `TargetType`, Avalonia pseudo-classes, ThemeDictionaries, unclosed palette tags and comments, the
  ignore comment and converter C#; Avalonia `^` lists that multiplied per nesting level; and style,
  template, BasedOn and MAUI visual-state walks that redid the same work per element. Those are now
  linear or memoised, with the same answers (the replaced regular expressions are checked against the
  old ones on random input). Where a bound was needed it errs towards "not known", never towards a
  guess: an element nested more than 256 levels deep makes its file a parse error, a selector that
  expands to more than 256 subjects is unreadable, a BasedOn chain longer than 64 is treated like a base
  outside the project, and a `Convert` with more than 64 `return`s or too much to evaluate is not read as
  fixed colours. As a last line, every regular expression has a 10-second limit, and
  `palette.csharpPattern` 1 second per line; hitting either is exit 2 with a message, not a CI timeout.
  The scan root, the files named in `palette.*`, a `xamlcontrast.config.json` found next to the root
  (not one passed with `--config`) and the output paths of `--json`/`--sarif`/`--md`/`--html`/baseline
  are refused when they are, or go through, a symbolic link or junction (exit 2), and palette files are
  read only up to the size the file system reports. Output escaping is wider: a console line that starts
  with any Unicode whitespace before `::` is split like one that starts with a space; the HTML report
  writes supplementary-plane format characters and Hangul fillers as `\uXXXX`; scanned text in SARIF
  messages escapes `[`, `]` and `\` (so it cannot form a link) and writes invisible characters as
  `\uXXXX`; and the Action's annotations spell bidirectional and zero-width characters out instead of
  printing them. The three local snapshots, the README and screen samples are unchanged; no flag, exit
  code row, JSON field or baseline key changed.

### Fixed
- **`--screen` with a config that cannot be used exits 2 instead of crashing.** The handler caught three
  exception types the config loader never throws, so a missing `--config` file, a JSON error or an
  unknown property — from `--config` or from `xamlcontrast.config.json` in the current folder — ended in
  an unhandled exception outside the 0–3 contract.
- **`--screen` recognises the same file under another spelling** (`a.json` and `./a.json`, or a relative
  and an absolute path): it compared the argument text, accepted the pair, counted the recording's gaps
  twice and could turn exit 1 into exit 3. It is now "given the same file twice", exit 2.
- `--help` lists `--lang` among the flags `--screen` takes, and `--rules`' exit-code section names every
  exit-3 case (it left out the degraded palette under `--strict-palette`).
- `--screen` says which file it could not read — the screen data, the expected fingerprint or the
  scenario list — instead of "could not read the screen data" for all three, and its exit-3 reasons
  are translated under `--lang zh-Hant` like the static entry's.

- **The Markdown report says NOT TRUSTWORTHY for exit 3**, not FAIL — the same distinction the HTML
  report already makes. Exit 3 means the result cannot be trusted (zero pairs, coverage or parsed XAML
  below the floor, a degraded palette under `--strict-palette`), not that a pair failed. The Markdown
  layout is presentation, not a frozen interface.

### Documentation
- **`--rules` and `--screen` read `xamlcontrast.config.json` from the current folder** when `--config` is
  not given. They always have; the README, `--help` and the code comment said they printed or used the
  defaults. The behaviour is unchanged and now documented in all three places.
- The README's path-filter section says that `--exclude` means something different in XamlKeys and
  XamlFit (they do not read the excluded files at all), with a link to the four-tool comparison.
- `docs/report.schema.json`: the descriptions of `auditedDialect`, `nonWpfFiles` and the `avalonia-selector`
  reason named 1.12 and 1.13, versions that were never released (that work shipped as 2.0), and
  `auditedDialect` did not list `.NET MAUI` (2.2). Descriptions only; no field, type or value changed.

## 2.4.0 — 2026-12-23

### Upgrading
- **A control with its own template that shows only its header (`<ContentPresenter ContentSource="Header"/>`,
  or `Content="{TemplateBinding Header}"`) no longer treats its body content as covering the header.** On a
  TabItem or Expander the body is drawn elsewhere, so a body that paints its own backdrop says nothing about where
  the header text sits. Since 2.3 such a header was reported as unresolved (`template-painted`); it is now graded
  against the template layer it actually sits on. The narrowing applies only when **every** content slot of the
  template is known to show the header — a template that also shows the content, or whose slot cannot be read,
  keeps the 2.3 answer. Two keyed templates that differ only in what they show count as disagreeing and are not
  guessed.
- Measured: the 25-project corpus and the three local snapshots match finding for finding (the shape does not
  occur in them). Projects that have it may see a `template-painted` entry turn into a graded pair; with
  `--fail-on-new-unresolved` that is one gone unresolved entry and possibly one new fail or warn.
- CLI flags, JSON fields, Action inputs and `schemaVersion` are unchanged; `Baseline.KeyVersion` stays 2.

*簡單說：分頁、展開區的模板如果只放標題，分頁內容畫在別的地方，跟標題底下是什麼無關。之前內容自己畫了底，
就把標題也判成「不知道」；現在照標題真正疊的那一層算。*

## 2.3.0 — 2026-12-23

### Upgrading
- **A control with its own template, whose content paints its own backdrop, no longer borrows the
  ancestor's backdrop for the control's own text colour.** Since 1.13 the template's layer is (rightly)
  not used there — the text sits on the content's layer — but the tool then fell through to the
  ancestor, whose colour is entirely covered by the template at run time, and graded against it. That
  pair is now unresolved (`template-painted`). A template that paints nothing still falls through to
  the ancestor, as before.
- Measured: the 25-project corpus moves by one site (Flow Launcher `HotkeyControl.xaml:8` changes reason
  from `no-ancestor-background` to `template-painted`; no pair, fail or warn changes), and the three
  local snapshots match finding for finding. If you use `--fail-on-new-unresolved`, such a site shows up
  as one new and one gone unresolved entry; elsewhere a fail or warn graded against the ancestor may
  turn into an unresolved site and be reported as paid off.
- CLI flags, JSON fields, Action inputs and `schemaVersion` are unchanged; `Baseline.KeyVersion` stays 2.

*簡單說：按鈕自己帶模板、而裡面的內容又自己畫了底時，字到底疊在模板那一層還是內容那一層，靜態看不出來。
以前工具改拿外層（祖先）的底去算，而那一層執行時被模板整個蓋住，算出來的比值是編的。現在記成「不知道」。*

## 2.2.0 — 2026-12-23

### Upgrading
- **.NET MAUI files are audited now.** Until this release they were found, named and skipped
  (`summary.nonWpfFiles`), so a MAUI project resolved `0 pairs` and exited 3. A project whose XAML
  is mostly MAUI — or one that sets `"dialect": "maui"` — now gets pairs, findings and an exit code
  from those files, **so a CI run that used to stop at exit 3 can now go red with exit 1.**
  A mixed repo only switches when MAUI files outnumber the WPF and Avalonia ones (ties stay WPF).
- **WPF and WinUI/UWP output is unchanged, and so is Avalonia's apart from the fix below**: the 23-project
  corpus and the three local snapshots match finding for finding (the two projects added for that fix are
  the only ones that move). CLI flags, JSON fields, Action inputs and `schemaVersion`
  are unchanged; `Baseline.KeyVersion` stays 2.

### Added
- **.NET MAUI** (each rule checked against the dotnet/maui source):
  - `{AppThemeBinding}` resolves per theme — dark is `Dark`, else `Default`; light is `Light`,
    else `Default`. A side with neither is the platform default and is unresolved; it is never
    filled with the other theme's value.
  - `TextColor`／`BackgroundColor` are the text and backdrop. A non-empty `Background` brush beats
    `BackgroundColor` (on the element or in its style); a page's `BackgroundImageSource` beats
    `BackgroundColor` and makes the backdrop a picture (unresolved).
  - A visual state's `Normal` colour is the base appearance and beats the element's own value —
    except the `Normal` state an implicit style declares itself, which MAUI ranks below a local
    value (dotnet/maui#18103).
  - An app that sets `UserAppTheme` to one literal theme in code is graded in that theme only.
  - Styles are scoped per `Application`, so in a repo of many sample apps one app's page style
    does not leak into another's pages. That covers named styles, implicit styles and keyed
    templates (an app's own definition first, then the shared files outside every app), and the
    "is this style used by any element" question: another app's `Entry` does not make this app's
    implicit `Entry` style count as used. Checked on dotnet/maui-samples (118 apps): each app run on
    its own gives the same findings and unresolved sites as its slice of the whole-repo run, except
    one app whose colour lives in a sibling package folder, which only the whole-repo run can see.
  - Platform defaults are never filled in.
- Config: `"dialect"` accepts `"maui"`.

*簡單說：MAUI 的檔以前只點名、不稽核；現在照 MAUI 自己的規則評（AppThemeBinding、Background 的優先序、
視覺狀態 Normal、寫死的 UserAppTheme、每個 App 各自一個樣式範圍：具名樣式、隱含樣式、具名模板、「有沒有元素用到它」都先找自己的 App，再找共用區）。WPF、WinUI、Avalonia 的結果一個字都沒動。
純 MAUI 專案以前是 exit 3，現在可能變成 exit 1。*

### Fixed
- **Avalonia: `x:Key="{x:Static ThemeVariant.Dark}"` theme dictionaries were dropped — a dark-theme
  failure could pass with exit 0.** Avalonia's `<ResourceDictionary.ThemeDictionaries>` may key its
  dictionaries by string (`x:Key="Dark"`) or by the `ThemeVariant` static (`{x:Static ThemeVariant.Dark}`,
  optionally namespace-prefixed). Only the string form was recognised, so with the static form neither half
  matched, the colours of both themes fell out of the palette, and the run quietly became a single-theme one.
  A minimal project (dark text 1.23:1) reported `ok` and exit 0; with string keys the same project reports
  `dark-fails` and exit 1. Both forms now give the same answer. `Dark`／`Light`／`Default` are recognised;
  a custom variant (`{x:Static pages:ThemePage.Pink}`) is still not graded, like `HighContrast`.
  - Corpus: the existing Avalonia projects all use string keys (88 files), so none of them could see this.
    Two apps that use the static form were added (LittleBigMouse, Everywhere; .axaml／.xaml only, pinned).
    LittleBigMouse: palette 1 → 11 keys in dark／light pairs, pairs 0 → 18, coverage 0% → 20.7%,
    `unknown-palette-key` 54 → 30. Everywhere: palette 26 single-theme keys → 52 paired, pairs 0 → 3.
    Two of the new ratios were checked by hand against the colours in the source (7.86／2.03 and,
    through a translucent card, 5.70／5.85). The other 23 projects are unchanged.

*簡單說：Avalonia 的主題字典有兩種寫鍵的方式，只認得其中一種；另一種（`{x:Static ThemeVariant.Dark}`）
深色那一份會整個不見，深色主題不合格也照樣過關。現在兩種都認得。*

## 2.1.1 — 2026-12-17

### Fixed
- **`version` 那個輸入的說明還停在 1.x**（只動說明，行為一個位元都沒改）。
  它寫著「omit for the latest **1.x** … pin an exact version such as **1.0.0**」，
  而安裝那一行裝的是 `[2.*,3.0.0)` —— 2.0 的時候兩份 README 都改對了，就這一行沒改。
  那段文字會顯示在 GitHub Actions 的 UI 上，讀的人會以為這個 action 還跟著 1.x。
  ⚠ **當時沒有任何東西在守它**（`ActionContractTests` 查過，0 筆）。
  現在 `TheFloatingMajorIsTheLatestReleasesMajor` 多釘三件事，而且 major 一律從
  **安裝那一行的版本範圍**算出來，不是手寫的：說明的「latest N.x」、說明的「such as N.0.0」、
  兩份 README 的「latest N.x」／「最新的 N.x」。所以 3.0 的時候這一條會連同
  `InstallPassesTheVersionOrTheFloatingMajor` 一起提醒。
  ⚠ 三個變異都驗過：說明改回 1.x（也就是這一版的原貌）、說明只改對一半
  （前半 2.x、範例留 1.0.0）、兩份 README 各自改回 1.x —— 每一種都紅。

## 2.1.0 — 2026-12-17

### Fixed
- **A XAML file whose root element carries a prefix was classified by the wrong namespace.**
  `DialectScope.DialectOfFile` read only the root element's own namespace, so
  `<controls:SamplePage xmlns="https://github.com/avaloniaui" xmlns:controls="using:…">`
  matched none of the foreign-dialect markers and was classified WPF. It now falls back to the
  **declared default namespace** — that is what says which framework the file's unprefixed
  elements belong to.
  ⚠ **The `.axaml` rule already caught every case in the corpus**, so the blast radius here is
  small: of 3,173 `.xaml` files across 23 corpus projects, 421 declare a non-WPF default
  namespace and only **2** carry a prefixed root (both in Avalonia's own ControlCatalog). The
  sibling tools have no extension rule, so the same bug bit them much harder.
- **Removed `Dialect.NotOurs(XElement)`, which had no callers.** Its own file warns against
  leaving an uncalled path behind, because the next reader assumes the gate lives there — and
  this one carried the same bug. Two `<see cref="Dialect.NotOurs(…)"/>` references pointed at
  overloads deleted in 1.12. The gate is, and always was, `DialectScope.DialectOfFile`.

### Upgrading
- **A project can gain `unresolved` entries, and gaining them is the fix working.** A file
  misclassified as WPF inside an Avalonia-audited project went into `Others` — meaning **the
  whole file was excluded from the audit**. Once classified correctly it is audited, and
  whatever it cannot resolve is now reported. Measured on Avalonia's own repo:
  `unresolved` 974 → 975 (one `unknown-palette-key` at `ButtonsPage.xaml:63`), and
  `nonWpfFileList` 10 → 8. **No findings changed, in either direction.**
  ⚠ The intuition that a fix should make numbers go *down* is wrong here. The file was silent
  because it was skipped, not because it was clean.

## 2.0.0 — 2026-12-15

**Why this is a major release.** Freeze surface 9 says that by default `*.xaml` under the root is
what gets audited, and that **changing what is audited by default is 2.0**. This release changes it
in both directions: `.axaml` is audited now, and in a repository whose majority dialect is not WPF
the WPF files are named instead of audited. Surface 9 does list `.axaml` among the minor-level
additions — but as an *opt-in* extension, and here it is unconditional. The two precedents in this
repository for widening the audit, `nonText.uiComponents` and `converters.constantBrushes`, both
shipped **off by default** precisely in order to stay inside 1.x. This one is on by default, so it
does not. Everything else in this release would have been a minor.

`schemaVersion` stays **6** and `Baseline.KeyVersion` stays **2**: a major is permitted to break
them, not required to, and nothing here breaks either (see "Unchanged on purpose").

### Upgrading
- **Action users: change `@v1` to `@v2`.** `v1` stops at the last 1.x and is not moved again;
  `action.yml` with an empty `version` now installs `"[2.*,3.0.0)"`. Staying on `@v1` keeps you on
  1.11.1 forever — it does not break, it just stops receiving fixes.
- **One dialect is audited per run, and the number of files decides which.** A repository that is
  mostly Avalonia now has its WPF files **named and not audited**, and vice versa. A tie goes to
  WPF. `--config`'s new `dialect` property (`"wpf"` | `"avalonia"`) overrides the count — set it
  if your repository is mixed and you care which half is audited.

  ⚠ **This is the direction that can hide a real problem**, so it is the reason the release is a
  major rather than the ⚠ on a minor. Measured on the corpus: **v2rayN** ships both front-ends, the
  Avalonia half wins the count, and its WPF half went from 477 unresolved sites to 3 with the
  palette dropping from 155 keys to 0. That project still exits 3 (`pairs: 0` before and after), so
  no green light was manufactured there — but a mixed repository whose WPF half *does* resolve
  pairs would lose those findings while coverage stays above the floor. Nothing in the corpus has
  that shape; `DialectTests` is what covers it.
- **Avalonia is audited, not just named — so an Avalonia repository gains findings it never had.**
  1.12 found those files and skipped them. Measured: SukiUI went from 0 pairs and exit 3 to 95
  pairs, and ILSpy (which has migrated to Avalonia) from exit 3 to exit 0 with 16 pairs.
  Write a baseline before you turn this on in CI, or your first run arrives with the whole history
  at once.
- **If you keep MAUI or Xamarin.Forms XAML in a repo you audit with this tool, your pair count
  drops and your coverage changes.** Those two are still named and not audited. Regenerate your
  baseline with `--write-baseline`; no key's spelling changed, those pairs simply no longer exist.
- **The inline-template fix can add pairs, so `--baseline` users may see new entries.** Measured:
  zero change across the 23 corpus projects and the 3 local snapshots, so most projects will see
  nothing at all. Where it does fire, the element was previously reported as
  `no-ancestor-background` (unresolved), so a baseline can show a NEW finding **and** a paid-off
  unresolved entry for the same element — that is the same pair becoming answerable, not two
  changes. Look at each one before rewriting the baseline.
- **A mixed project loses the findings that came from its non-WPF `.xaml` files**, which is a
  separate mechanism from the dialect count above: it is the content judgement 1.12 added for a
  file whose extension is `.xaml` but whose root namespace is not WPF or WinUI/UWP.

  ⚠ **The "measured cost: zero" this entry used to claim was measured against a corpus that could
  not see the change.** `verify-corpus.ps1`'s sparse checkout still fetched `*.xaml` only, so the
  clones held no `.axaml` at all; the pattern list had been out of step since 1.12. After it was
  fixed, three corpus entries moved (ILSpy, v2rayN, HandyControl — all three verified by hand).
  For this mechanism specifically — a `.xaml` file with a non-WPF root namespace — the corpus still
  has **no instance**, so the cost really is unmeasured rather than zero, and "the corpus did not
  move" is exactly the signal that misled a 1.8 change into shipping dead code. `DialectTests`
  covers it directly: three dialects named and not audited, WPF still audited, WinUI still audited
  (it shares WPF's default namespace, so misclassifying it would make whole files vanish from the
  audit — the one real risk in this rule, and it errs toward falsely reporting health), and a mixed
  project auditing the WPF half while naming the rest.

### Added
- **The screen entry reads `controls[id].textContrast` from the scenario list** (upstream
  [cornhsu-xaml-audit#19](https://github.com/HSU-YU-MING/cornhsu-xaml-audit/pull/19) defined the
  field; this release is what makes it do anything here). `required` (the default) grades against
  the text thresholds; `non-text` uses the fixed 3:1 of WCAG 1.4.11 and does **not** follow
  `--config` thresholds; `exempt-inactive`, `exempt-decorative` and `exempt-logotype` set no
  threshold at all.

  The entry needs the field because it only ever sees **pixels and a control id**: it cannot tell an
  icon font from text, cannot see a disabled-state trigger, and cannot see a suppression comment, so
  none of the three exemptions the static entry honours can be expressed here. Measured by
  `verify-baselines.ps1` on two real apps, the disabled-state trigger alone exempts 37 and 20 pairs;
  through this entry every one of them would be a hard fail.

  Three parts of the behaviour are deliberate:
  - **A missing file, a missing control and a missing field all mean `required`.** Missing any layer
    never relaxes the gate.
  - **A value this version does not know is exit 2**, not "treated as unset". Silently dropping an
    exemption a reviewer approved leaves the gate firing with no way to turn it off, and a gate like
    that gets switched off. The message lists what this version does know.
  - **Exempt pairs are still counted as graded and still printed** (`policy:` line, and a `policy
    <slug>` note on the row). PR review is the only thing enforcing this field, so an exemption
    nobody sees is an exemption nobody reviews. The three exempt values are kept apart for the same
    reason: they call for the same action but carry different credibility.

  A control that the list declares a policy for and the recording does not contain gets an `info:`
  line -- not an error, since one list covers several recordings, but an unused exemption is an
  exemption nobody will notice is stale.

  **The static entry is untouched** (23 corpus projects and 3 local snapshots identical, counts and
  object fingerprints both), and **the frozen console samples did not move either** -- upstream's
  shared sample declares `"required"`, the default, so the new line never prints there. That is not
  an upstream mistake: a shared sample should not demonstrate one tool's new field at a non-default
  value. So neither the samples nor the corpus prove this path runs; six mutations do (unknown value
  accepted, `non-text` following config, the policy branch disabled, exempt given 3:1, two
  default-to-lenient mutations), plus one on the CLI wiring that only `CliExitDecisionTests` catches.
- **`prototype/ContrastOracle`: the static colour resolution now has a real WPF window behind it.**
  This tool's only Fail-level verdict is `fail` (not enough contrast), and it rests on two things:
  the WCAG arithmetic, which `WcagTests` pins against known values, and **"which two colours does
  this element actually end up with"** — the style chain, implicit styles, `BasedOn`, triggers,
  inheritance and template layers. That second half is what the tool really does, and until now
  nothing but its own unit tests stood behind it: tests of the tool's own logic.

  The oracle writes each fixture to a throwaway project, runs the real `Auditor`, then loads the
  **same XAML into a real WPF window**, reads the painted pixels and compares. 21 cases, one graded
  pair each (so no `x:Name` plumbing is needed): literal attributes, inheritance, ancestor
  backgrounds, implicit styles, local-beats-style, `BasedOn` and overrides, brush resources,
  an inactive trigger, sibling panels, `Transparent` pass-through, named colours, `#RGB` shorthand,
  `Opacity` groups, translucent foreground and background, template layers, templates referenced
  by `x:Key` (one that paints and one that does not), style setters, and window-scope *not* being
  Application scope. It exits non-zero on any mismatch.

  **It paid for itself on the first run**, finding the inline-template bug under Fixed below. It is
  not in `XamlContrast.slnx` (Windows-only, throwaway), same as XamlFit's `LayoutOracle` and
  XamlA11y's `UiaOracle`.

  ⚠ The measured side can be wrong too, and when it is, the failure looks like a blind spot. Two of
  its own rules were written the hard way: an **expected** gap must be declared per case, so a path
  that silently degrades to "don't know" counts as a failure rather than printing the same line as a
  real gap; and glyph pixels must be composited back over the background before comparing, because
  `RenderTargetBitmap` stores them premultiplied and **not** at full alpha.

  *簡單說：拿真的 WPF 視窗畫出來的像素當真值，逐案比對靜態解析出來的那一對顏色。21 案，*
  *第一次跑就抓到一個會給假綠燈的 bug。*
- **The rule catalogue speaks Chinese**: `xamlcontrast --rules --lang zh-Hant`. All of it — the
  thresholds, the three sections, the frameworks prose and the exit codes.

  The slugs stay English, and so do `[fix]`/`[hard]`, the option names, the framework names and
  `XC0001`: those are the **outward names** that `--json`, SARIF, baseline keys and CI scripts match
  on, and the columns are aligned around them, which double-width Chinese would break.

  English and Chinese sit side by side in the same `Lang.T` call rather than going through `Zh`, the
  table the report translation uses. That table exists because most of a report's sentences print only
  when some counter is non-zero, so finding them means scanning the source; a catalogue prints all of
  itself on every run. Side by side also lets each language wrap its own way — Chinese is
  double-width, so wrapping it at the English line breaks leaves every line half a sentence.

  The gate is the other way round from the report's: a line that comes out **identical in both
  languages** must be one of the aligned columns, so adding English prose without Chinese fails the
  build. All four tools' catalogues are now bilingual.
- **Avalonia is audited, not just named.** 1.12 found Avalonia files, named them and skipped them;
  1.13 reads them. Measured on SukiUI (219 files): 1.12 resolved **0 colour pairs and exited 3** —
  the palette could not read a single key, because every one of its theme dictionaries is `.axaml`.
  **What that cell was missing was never a colour table; it was that the palette never opened the
  dictionary.** The roadmap entry that called built-in palettes "the cheapest one left" was wrong,
  and measuring it is what showed that.

  **One dialect is audited per run, and the report says which** (`summary.auditedDialect`, and a
  console line on non-WPF runs). The dialect with more files wins; a tie goes to WPF, which preserves
  1.12's answer for every existing project. Files in the other dialect are still listed one by one,
  so "not audited" never reads as "audited and fine". A mixed project can declare it: `"dialect"`
  in the config file, `"wpf"` or `"avalonia"`.

  The decision is computed **once for the whole project** (`DialectScope`) and handed to every index,
  so the palette, the named-`Style` index, the converter index and the theme-library index all see
  the same set of files. Deciding per file would let them disagree about what the project is — the
  kind of mismatch nothing would ever go red for.

  **Avalonia's selector styles are read** (`<Style Selector="…">`: `^` nesting, `Classes`,
  `ControlTheme`), and the bar there is **honesty, not reach**. The false alarm that drove it:
  SukiUI's `TextBox.axaml:96` has `Foreground="White"` inside `<Button Classes="Rounded Flat">`,
  and `Button.axaml:330`'s `<Style Selector="^.Flat">` paints that button with the accent colour.
  Without reading selector styles the button looks like it has no background, the white text is
  matched against the **grandparent**, and the tool reports a confident `light-fails` 1.03:1.
  Both ratios check out by hand — **the arithmetic was right; the backdrop was invented.**
  Where the painted value cannot be determined (selectors disagree, the selector cannot be read, it
  paints inside a template, or the `ControlTheme` is reached by name rather than by type) the pair
  is reported unresolved and **the walk stops** — it is never attributed to an ancestor.
  Pseudo-classes (`:pointerover`) are deliberately not unknowns: 1124 of 2066 surveyed selectors
  carry one, and treating states as unknowns would make nearly every control unresolved, which is
  how a gate that always fires gets switched off.

  **Upgrading.** An Avalonia project's numbers change completely, and some of them go **down**:
  SukiUI goes from 201 pairs / 32 fails / exit 1 to **95 pairs / exit 3**, with **no new finding of
  any kind** — the difference is withdrawn claims, not discovered ones (the same shape as 1.11's
  `bound-content`). Spot-checked by hand: `CardsView.axaml:88`'s `TextBlock` sits directly inside
  `<suki:GlassCard>`, so the old answer's "background = the window's `{SukiStrongBackground}`" was
  simply false. Low coverage on an Avalonia **control library** is the expected shape, not a
  regression — the WPF control libraries in the corpus resolve 3.9% (MahApps) and 1.8% (QuickLook).
  Avalonia's built-in Fluent and Simple palettes are **not** bundled yet, so keys only those themes
  define read as `unknown-palette-key`.

  **WPF output is unchanged, byte for byte**, and that was the hard condition on this version rather
  than an afterthought: 20 projects (17 corpus + 3 snapshots) are identical finding by finding,
  WinUI Gallery included. Three corpus entries' numbers did move, all three verified and all three
  because `*.axaml` is now checked out: **ILSpy has migrated to Avalonia** (1.12 saw 22 of its 477
  files and resolved nothing, exit 3; now 57 files, 16 pairs, exit 0), **v2rayN** ships both
  front-ends so the Avalonia half wins the count and the WPF half is named, and **HandyControl**
  moved only `files` (332 → 477, its in-repo Avalonia port becoming visible) with every pair and
  fail identical.
- **New unresolved reason `avalonia-selector`** (open set, freeze face 3; consumers that do not know
  it send `other`). `/template/` ambiguity deliberately reuses the **existing** `template-painted`
  instead of a second new name: 60 of SukiUI's 109 ambiguous positions are `GlassCard`, whose every
  variant paints `/template/ Border.GlassCardBorderPartCard`, and folding those into a new reason
  would make a blind spot that has had a name since 1.6 look like something this version introduced.
- **New config property `dialect`** (`"wpf"` | `"avalonia"`, freeze face 5) and **new JSON field
  `summary.auditedDialect`** (freeze face 3; `schemaVersion` stays 6, since 1.x only adds).
  Without that field an Avalonia project's report and a WPF project's report look identical.
- **Six Avalonia projects join the corpus** (`baselines/corpus/`), pinned to the same commits
  XamlKeys uses: the framework itself, Avalonia.Samples, SukiUI, Semi.Avalonia, FluentAvalonia and
  Ursa. The 17 existing entries prove **nothing** about this path, and "the corpus did not move" is
  exactly the signal that let a dead code path ship in 1.8. `verify-corpus.ps1` now sparse-checks
  out both extensions, and it re-sets that pattern on every run — written inside the clone-init
  guard it would never reach an existing clone, and the new entries would have passed by scanning
  nothing.

  ⚠ **That pattern list had been out of step since 1.12**, which added `*.axaml` to `AuditPatterns`
  while the corpus still checked out `*.xaml` only — so the clones held no `.axaml` at all and the
  corpus reported “identical, finding by finding” for a change it structurally could not see. Adding
  the pattern is what surfaced ILSpy’s migration. Same signal as the dead code path that shipped in
  1.8, so the signal cannot be used to tell the two apart: **when what the tool reads changes, the
  corpus patterns change with it, and the run afterwards has to show a difference.**
- **Avalonia’s built-in Fluent and Simple palettes are deliberately NOT bundled**, the same way MahApps
  has no table. This reverses the roadmap entry that called them “the cheapest one left” — the second
  time measurement overturned that entry in this version. Checked key by key, the built-in themes’ 1206
  `x:Key`s against what six corpus projects cannot resolve: SukiUI **0 of 25**, Ursa **0 of 21**,
  FluentAvalonia 1 of 23, Semi.Avalonia 1 of 2, Avalonia.Samples 0 of 0, and Avalonia’s own repo 15 of
  21. **Two keys across all five third-party projects** — SukiUI’s 25 are its demo’s own illustration
  keys (`CamAluH`, `SkAxle`, `FnBlurDisc`), which no table of Avalonia’s would hold.

  And the one key that blocks the most positions, `SystemControlHighlightAccentBrush` (107), resolves to
  `{DynamicResource SystemAccentColor}` — which the theme files never define, because the operating
  system supplies the user’s accent colour. By this tool’s existing rule it would land in the `runtime`
  bucket with no value, so **those 107 positions stay unresolved with the table in place**. Net of
  accent-derived keys, roughly 20 positions would resolve, nearly all inside the framework’s own
  repository. What limits an Avalonia project is `ControlTheme` and template structure, not the palette.
  `AvaloniaBuiltInPalettesAreNotBundledOnPurpose` pins the behaviour, so adding a table later goes red.
- **`--rules` now says which frameworks it reads**, in the same place it says what it checks:
  `WPF, WinUI/UWP, Avalonia` under *reads*, `.NET MAUI, Xamarin.Forms` under *found, named, not
  audited*. It also states the one-dialect-per-run rule, what Avalonia support does and does not
  reach, and that **.NET MAUI** needs `AppThemeBinding` first — a different mechanism from
  `ThemeDictionaries` — before dark and light mean anything there.
- **`--rules`: print what this tool checks, without auditing anything.** The last of the four tools'
  CLI differences; all four can now be asked what they look for in one line.

  It needs no project root — someone typing it does not yet know what to scan — and it rejects every
  audit input (`--json`, `--baseline`, a project root…) rather than ignoring them, because a silently
  ignored `--json` leaves you believing a report was written.

  Three sections, deliberately not merged into one table: **category** (is this pair's contrast
  enough), **symmetry** (would switching theme fix it — printed with the warning that it is *not*
  evidence of intent, the defect fixed in 2026-07-30), and **unresolved** (the pairs the tool did
  **not** grade). The third one gets the same room as the other two rather than a footnote, and each
  of its 12 reasons is marked `[fix]` (resolvable in the project) or `[hard]` (where static analysis
  stops) — the total on its own does not tell you whether anything can be done about it.

  With `--config`, it prints that file's thresholds. If they differ from the defaults it **drops the
  WCAG 1.4.3 reference** and says so: a report from raised or lowered thresholds is not an AA result,
  and the lowered case is the dangerous one — it would otherwise carry AA's name while being looser
  than AA.

  13 tests, including one that walks every enum value so a new reason without a description fails the
  build, and one that asserts the criterion is not printed next to a changed threshold.
- **`--exclude <fragment>`, `--only <file|folder>` and `--config <path>`: path filtering and a config
  from elsewhere.** The last three CLI differences between the four tools in the set — XamlKeys and
  XamlA11y already had path filters, all three of the others already had `--config`. Both filters are
  repeatable and can be combined; `"exclude": []` in the config does the same as the flag (the two are
  unioned — the command line is the intent of this run, neither side overrides the other). `--only` is
  deliberately **not** a config key: "only look here this time" is a momentary intent, and in a config
  file it becomes a permanent shrinking of the audit that the report does not show.

  **They filter what is audited, not what is read.** Palette detection, the named-style index and the
  converter index still scan the whole project, so excluding `Themes/` does not make the colours it
  defines unresolvable (verified by running it). Filtering the other way round would quietly collapse
  coverage while the user thought they had merely skipped a folder — worse than not having the flag.

  Two behaviours that are not obvious and are now pinned by tests: a named style is graded **where it
  is defined**, so excluding a shared styles folder stops those styles being audited even though the
  screens using them still are (`summary.files` shows it); and filtering everything away is **exit 3**,
  not a pass. An `--only` that matches no XAML file is **exit 2** — a typo must never become a green
  run with zero findings. A `--config` path that does not exist is `exit 2` too, not a silent fall back
  to defaults, and error messages about a broken config name the file actually read rather than the
  default file name.

  None of this breaks the 1.x freeze: three added flags and one added optional config key, with every
  existing default unchanged.
- **`--lang en|zh-Hant`: the console report, the Markdown summary and the HTML report in Traditional
  Chinese.** The fourth tool to get it, same shape as XamlKeys and XamlFit. `--json`, `--sarif`,
  `--msbuild` and every usage error stay English: those are read by programs, and a consumer should not
  have to know which language the person running the tool picked — the three machine-readable writers
  do not even take a language parameter, and a test asserts their signatures so that "aligning" them
  later goes red first. A language id this version does not have is a usage error (exit 2), never a
  silent fall back to English.

  Not translated, on purpose: verdict and reason slugs (`both-low`, `light-fails`,
  `no-ancestor-background`, `fail` / `warn` / `ok` / `decorative`) are identifiers that the JSON report
  carries too; the fixed-width table of failing pairs keeps its English column names (`fg=`, `bg=`,
  `dark=`, `light=`, `need`), because they are field names and CJK is double width — translating them
  breaks the alignment. The palette-detection description and the coverage hint **are** translated at
  render time, while `summary.paletteDetail` in the JSON keeps the English it always had.

  The guard is the point: most of a report's prose only prints when some counter is non-zero (parse
  errors, non-WPF files, a degraded palette, a baseline, non-default thresholds), so running the demo
  once prints almost none of it and a missing translation cannot be spotted by eye. `ChineseTests`
  therefore **sweeps the source**: every literal that goes through `Lang.Note` / `Lang.Message`, every
  palette description the detector composes, and every invalid-ignore warning is extracted, its holes
  replaced with `@`, and looked up in the table. It earned its keep immediately — it caught the
  Markdown "Not evaluated" breakdown, which had stayed English, and three table entries whose leading
  indentation was wrong. One more test runs the demo in both languages, because a sweep of the source
  cannot see a CLI that forgets to pass the language on.

  **On Windows the CLI sets its own output encoding.** Picking a language other than English makes it set
  `Console.OutputEncoding` to UTF-8 without a BOM (failures are swallowed: output that looks ugly must never
  change an exit code). Without it Windows uses the OEM code page -- 437 on GitHub's runners -- and the whole
  Chinese report came out as `?`: the **translation was fine, it was lost on the way out**, which reads exactly
  like a translation that was never done. Caught by the CI windows job, not locally, because this machine's
  console happens to print Chinese. ⚠ Redirecting does not help: measured at `chcp 437` into a pipe and into a
  file, both gave `0x3F` -- on Windows .NET encodes even redirected output with the **console** code page.
  The English path is untouched, so the frozen demo output is byte-for-byte the same; the em dash and ✅ in the
  English report are still mangled on such a console, which has been true since 1.0 and is not bundled in here.

  *簡單說：多一個 `--lang zh-Hant`，主控台、Markdown 與 HTML 講中文；JSON／SARIF／MSBuild 與用法錯誤一律英文，
  判定代號與等寬表格的欄名不翻。漏翻靠掃原始碼的測試擋，不靠人看。*
  *Windows 的主控台還要自己設 UTF-8，不然中文整片變問號；重導向也救不了。*
- All seven shared samples from XamlAudit are now vendored and checked for drift, and a test reads the
  expected verdict for each one out of `expectations.json`'s own `text-contrast` column instead of taking
  it from a comment. (`samples/screens/` holds eight files, but one of them **is** `expectations.json` --
  the answer card, not a sample.) Five were missing — `pass`, `violation`, `missing` and the two `operation-*` ones —
  on the grounds that nothing would run them. That stopped being true when this entry was written: all
  five have text and none has a `colourMeasurement`, so what they exercise is the answer this tool most
  has to hold on to — text whose colour was never measured is **not** a pass. A per-sample Fact asserts
  its own expectations; this test asserts the shared table's, so when upstream changes the table or a
  sample, it goes red instead of the gap sitting there quietly.
- **A second entry: grade what the app actually drew.** `--screen <file>` (repeatable, one file per
  theme) reads a screen recording in the shared screen format — a JSON export another tool writes
  while the app is running, carrying each control's **composited** foreground and background — and
  grades it through the same thresholds, the same `Grader` ladder and the same exit-code contract as
  the static entry. `--expect-fingerprint <file>` and `--expectations <file>` are both required with it. This tool still never starts
  your app and never takes a screenshot; it only reads the export.

  This is the other half of the 1.10/1.11 report (ZeroCel's WPF front end, 2026-11-25): 757 pairs all
  passing, while the running app showed black on purple at 2.66:1. Static analysis reads the colour a
  style *declares*; this entry reads the colour that reached the screen.

  *簡單說：多一個入口，讀別人量到的「螢幕上真的畫出來的顏色」來評對比，門檻、分級與退出碼跟原本的入口共用。*
- **`--expectations <file>`: the version-controlled scenario list, required with `--screen`.**
  Reads `scenario`, `requiredControls` and `requiredRules.XamlContrast` from the shared format
  (upstream sample: `samples/screens/expectations.json`).

  **Why it is not optional, and why the coverage floor is not enough.** The recording comes from the
  exporter, and the exporter also decides how many controls to put in it. Measured on 2026-12-09 with
  the shared sample `colours-measured.json`: drop `hero` (a control that could not be measured) and
  **coverage goes up**, 50.0% to 66.7%, exit 1 on the real failure it still found. A shorter recording
  can look *better* by that metric, so the coverage floor is structurally incapable of catching one.
  The fingerprint cannot either: it records the commit, the exporter and the hashes of the input
  files, not how many controls were handed over.

  - A recording missing a required control is **exit 3**, and every missing id is named.
    ⚠ This does **not** contradict "a failed capture is counted toward coverage, not an exit 3 of its
    own": that rule is about one text run whose colour could not be read (every real screen has some,
    so it is a proportion); this is about a control the version-controlled list names being absent
    from the recording entirely. Relax both and a recording carrying one control gets
    "coverage 100%, exit 0".
  - A list whose `scenario` does not match the recording is **exit 2**: the files are readable, they
    were just paired wrong. So is a list that asks `requiredRules.XamlContrast` for a rule this
    version does not have. Other tools' columns are ignored, so one table really can be shared.
  - A list with no `requiredControls` at all is accepted (upstream has no schema for this file and
    does not declare the field required), but **the first line of the report says so**. Deliberately
    not exit 3 -- same reason the coverage floor is a proportion: a gate that fires every day gets
    switched off.
  - The `controls` policy object is deliberately **not** read. It currently defines only XamlFit
    fields (`ellipsisAllowed`, `singleLine`); there is no field for "this text is decorative, low
    contrast is allowed". Inventing a contrast policy out of another tool's fields would be worse
    than not reading it, so that waits for the upstream format.

  `--screen` is unreleased, so requiring a new companion flag for it is not a breaking change.
  Only the console output changed (one new first line), gated by `scripts/verify-screen-sample.ps1`.
  The static entry is untouched: 17 corpus projects and 3 app snapshots are identical.

  *簡單說：量測入口現在要讀一份版本控制裡的清單，說明這個畫面該有哪些控制項 —— 少交一個就是 exit 3，
  因為覆蓋率那道門抓不到（砍掉量不到的控制項，覆蓋率反而上升）。*
- **Six named reasons for "not graded", each with a counter, all printed**: `background-not-uniform`,
  `runs-disagree`, `colour-read-failed`, `no-colour-measurement`, `uncomposited-colours`,
  `threshold-needs-font-size` (an **open set** — consumers must ignore values they do not know).
  Two of them are the ones worth arguing about:
  - `uncomposited-colours`: the format's older `foreground`/`background` pair is **deliberately not
    graded**. Those fields accept eight-digit values with alpha, and nothing in the format says whether
    a value was composited — compositing twice and not compositing at all both produce a plausible,
    wrong ratio. Grading only `colourMeasurement`, which carries `composited: true`, is the whole point.
  - `threshold-needs-font-size`: when the font size was not measured, the pair is graded only if the
    large-text and normal-text thresholds agree on whether it clears the active gate. Under the default
    gate that still grades 2.81:1; the 3.0–4.5 band is where guessing either way is wrong.
- **Public: `Grader.Rank(worst, need, failFactor)`.** The category ladder, extracted so the static entry
  and the measured entry cannot drift into two audit standards. Behaviour unchanged.

### Changed
- **The shared screen format moved, so the copies here moved with it** (upstream
  [cornhsu-xaml-audit#19](https://github.com/HSU-YU-MING/cornhsu-xaml-audit/pull/19)).
  `schemas/screen.schema.json` and `samples/shared-screens/expectations.json` are byte-identical
  copies of upstream's, and `scripts/verify-shared-format.sh` (CI runs it) compares them against
  upstream's `main` — so this change was **not optional**: all four consumers went red the moment
  upstream merged. What moved:
  - `text.availableHeight` (optional, new): the real vertical counterpart of `actualWidth` — the
    vertical intersection of every ancestor's bounds. `screenFormatVersion` stays **1** (an optional
    addition only). **No sample carries it**, so nothing this tool reads changed by a single bit.
  - `descriptions` on `requiredWidth` / `actualWidth` / `actualHeight` / `clipped`, which had none.
    ⚠ `actualWidth` and `actualHeight` are a **false pair**: the first is how wide the text can
    actually be seen (ancestor intersection), the second is the height the text itself laid out to —
    so `lineCount` × line height **equals** it, an identity, not two numbers to subtract.
  - `controls[id].textContrast` in the scenario list, and the same key **blocked** in the screen data
    so a recording cannot declare its own exemption. **This tool does not read it yet** — see below.
- **The drift gate now watches a third file**, `schemas/scenario.schema.json` (new upstream, the
  scenario list's own schema, `scenarioFormatVersion` 1). Upstream left that gap open on purpose;
  closing it meant editing all four scripts in the same change as copying the schema, which is this
  one. Proven by mutation: corrupting the local copy makes the gate report exactly one DRIFT.
- **XAML that is not WPF and not WinUI/UWP is no longer audited as if it were WPF — it is named.**
  Avalonia, .NET MAUI and Xamarin.Forms files are identified by the root element's namespace,
  skipped, and listed: `not audited: N file(s) are not WPF or WinUI/UWP` on the console, one
  `path: dialect` line each, plus `summary.nonWpfFiles` and `summary.nonWpfFileList` in the JSON
  report, an entry in the Markdown and HTML reports, and a counter in the HTML summary row.

  Found by running the tool on an Avalonia `MainWindow.xaml` (2026-12-09): it walked the file as
  WPF, reported one fail and exited 1, and **nothing in the report mentioned Avalonia**. The
  contrast arithmetic on literal hex is framework-independent, so that particular number happened
  to be right — but Avalonia's resource themes, default palette and selector syntax are a different
  system, those sites would be wrong, and the user had no way to know the tool had read the wrong
  framework. A project that is entirely one of these dialects used to get a confident exit 1; it now
  resolves 0 pairs and exits 3, which is what "nothing was audited" has always meant here.

  The other three tools in the set already did this — XamlFit's pit 45 is the same bug found the
  same way (WinUI-Gallery counted as WPF, reporting a 99.2% resolution rate where every number was
  wrong). This was the last of the four.

  ⚠ **This narrows the default audit scope, so it is a judgement call about the freeze, not an
  obvious minor.** Surface 9 freezes the *hard* rules of audit scope (the `*.xaml` glob, bin/obj,
  `*.cs` for C# palettes, config read from root) and says changing the built-in scope is 2.0; but
  the freeze declaration also lists *which pairs get found* as explicitly **not** frozen, i.e. a
  minor with an Upgrading note. The glob and the exclusions are untouched — what changed is a
  content judgement about a file the tool still reads, which is audit semantics. Filed as minor on
  that reading. **If the maintainer reads surface 9 the other way, this waits for 2.0.**

  ⚠ **Palette detection is deliberately not behind this door** (a documented blind spot, not an
  oversight): `PaletteDetector` runs before the audit loop, so in a mixed project an Avalonia
  resource dictionary still feeds keys into the WPF palette. A project that is entirely Avalonia is
  unaffected (0 pairs, exit 3). Fixing it is its own change — it moves the palette key count and the
  detection description, and must not be smuggled in here.

  *簡單說：Avalonia／MAUI／Xamarin.Forms 的 XAML 以前被當成 WPF 稽核，而且報告裡一個字都沒提；*
  *現在不稽核、但會點名。整個專案都是那些方言的話，退出碼從「1，有違規」變成「3，什麼都沒稽核，*
  *這個結果不代表通過」。*

### Fixed
- **A `ControlTemplate` reached through `Template="{StaticResource K}"` was treated as painting
  nothing.** This is the same false green as the inline `<Button.Template>` entry below, reached by
  the other spelling — and it is the half that was left out at the time, because the template lives
  in a dictionary rather than in the element's own markup: resolving it needs an
  `x:Key → ControlTemplate` index (`StyleIndex` had only ever looked for a `ControlTemplate` among a
  **Style's** descendants). Both spellings now share one answer, and share the code that produces it —
  the repainted-layer scan and the content-paints-its-own-backdrop gate — because writing either of
  them twice means the same template resolves differently depending on where it is written, with no
  test going red.

  Scope follows named styles exactly: same file first, then the global table, which only takes
  definitions at a dictionary's top level or in `Application.Resources`.

  ⚠ **Several competing definitions of one key, or a key this project cannot see, keep the answer
  they had before** (through to the ancestor) rather than one of the candidates. At run time the
  merge order decides, and that is not knowable statically — the same reasoning that makes competing
  global implicit styles fall back to "no implicit style applies".

  ⚠ Deliberately **not** resolved per theme, and that is measured rather than assumed: of the 47 keys
  the corpus can resolve, **not one** is defined in a file whose name carries `dark` or `light`. The
  layer's own colour is a `{DynamicResource …}` either way, so the theme still decides the colour
  downstream.

  ⚠ **23 corpus projects and 3 local snapshots are identical, finding for finding — nothing moved,
  and this time the reason was chased down rather than assumed.** Of the 120 reference sites, **104
  are self-closing with no literal content at all** (thumbs, scroll viewers, toggle buttons whose
  content is a binding — there is no text there to grade), and the remaining 16 reference templates
  that either paint no layer or paint `{TemplateBinding Background}` / `Transparent`, both of which
  mean "the host set no background, so fall through to the ancestor" — the answer this already gave.
  That the path really executes is shown separately: the oracle's `keyed-template` case was checked
  against a real WPF window, and reverting this resolution makes it report `WRONG`, with three of the
  six new tests going red on the same mutation.

  ⚠ The note this replaces said the corpus had **477** of these, which made this look like the more
  common spelling by five times over. That was a loose count that swept in `ContentTemplate` (190),
  `ItemTemplate` (110) and a dozen other `*Template=` attributes — the very ones `HasOwnTemplate`
  excludes on purpose, since they change how data is presented rather than the control's own visuals.
  Measured properly: **121**, against 99 inline.

  *簡單說：`Template="{StaticResource K}"` 指向的那份模板畫的底，以前整個被忽略、字配到祖先 ——*
  *跟上面行內那一條是同一個假綠燈的另一種寫法。語料一筆都沒動（原因查出來了：那些引用處大多*
  *根本沒有字要評），真正證明它跑得到的是 oracle 拿真的 WPF 視窗對出來的那一案。*
- **An element's own inline `ControlTemplate` was treated as painting nothing, which could
  green-light unreadable text.** `HasOwnTemplate` correctly drops the *Style's* template layers —
  that template is not the one in use — but nothing then looked at the template the element declares
  itself, so the text was paired with an **ancestor** background that the template covers up.

  Found by `prototype/ContrastOracle` (new, below) on its first run, and reproduced end to end: a
  black ancestor, a `<Button.Template>` whose `Border` paints `#FFFFFF`, and white text. On screen
  that is white on white — 1:1, invisible. The tool paired the white text with the black ancestor,
  computed 21:1, reported `ok` and **`exit 0`**. Flow Launcher's `HotkeyControl.xaml` has the same
  shape in the wild.

  Two boundaries, both measured, both pinned by tests:
  - ⚠ **A template that paints nothing still falls through to the ancestor.** That shape is right
    (ScreenToGif's `Editor.xaml` has 163 pairs depending on it), so this cell is pure addition.
  - ⚠ **A content subtree that paints its own background blocks the claim.** Flow Launcher's button
    content is an `ItemsControl` whose item template is
    `<Border Background="{DynamicResource AccentButtonBackground}"><TextBlock/></Border>` — the text
    lands on *that* Border, not on the template's. Without this guard the tool reported a 1.37/1.10
    `fail` for a combination that does not exist on screen — **a false alarm, the one direction this
    tool must not fail in** — while admitting in the same report that it cannot resolve
    `AccentButtonBackground` at all. It now keeps saying it does not know
    (`no-ancestor-background`).

  **23 corpus projects and the 3 local snapshots are identical line by line.** ⚠ That is *not*
  evidence that the path is dead code (the 1.8 lesson): the oracle and four new tests reach it, and
  removing either half of the fix turns tests red — verified by mutation.

  *簡單說：元素自己寫 `<Button.Template>` 的時候，工具以前當那份模板沒畫底、把字配到被它蓋住的*
  *祖先上 —— 白字疊白底被算成 21:1、報 ok、exit 0。這一版去讀那份模板。模板沒畫底時照舊穿透到*
  *祖先，內容自己畫底時維持「不知道」。*
- **`--rules` printed the wrong explanation for `avalonia-selector`.** That reason arrived with the
  Avalonia audit above, but `Rules.Explain` never got an arm for it, so it fell through to the
  catch-all and the catalogue described it as `bound-content` ("the host's content is a markup
  extension"). A sentence that reads perfectly well and is about something else is harder to notice
  than a blank one, so the catch-all now returns an empty string — which the test that every reason
  has an explanation catches at once — and a second assertion requires all the explanations to be
  distinct, which is what would have caught this one.

### Unchanged on purpose
- **No JSON, SARIF, Markdown, HTML or baseline for the measured entry** — passing those flags with
  `--screen` is exit 2, not a silent ignore. Those are frozen surfaces (`schemaVersion` 6) whose shape
  the measured result does not share: no XAML file or line, no palette, no dark/light column. Filling
  them with placeholders, or forking the frozen shape, would both be worse than saying "not yet".
- **`schemaVersion` stays 6, `Baseline.KeyVersion` stays 2.** New JSON fields do not increment it
  (consumers must ignore fields they do not know) and no key's spelling changed. The measured entry
  leaves the static entry's reports, baselines, counts and exit codes untouched, and the three real-app
  snapshots do not move. New flags are additive (surface 1) and the new reasons are an open set.
  ⚠ The dialect change above is the one thing in this release that **can** move a static count — only
  for a project holding non-WPF `.xaml`, and it moved nothing across the 20 regression projects. See
  Upgrading.
- **Capture failures are not a gate of their own.** They lower coverage, and the coverage floor decides.
  Across three real apps 4 of 20, 19 of 99 and 282 of 350 controls could not be graded; a gate that
  fires on one of those fires every day and is then switched off. ⚠ This differs from XamlA11y's
  `recording` entry, where a capture failure alone means the result can't be trusted — there the unit is
  a version-controlled list of expected nodes, here it is every run of text on screen.

## 1.11.1 — 2026-11-25

### Changed

- **With `--baseline`, the Markdown report (the PR comment) counts what is new.** It used to say
  `✅ PASS · 1 fail` when the one failing pair was known debt. Now: `0 new or worse than the baseline, 1 known`,
  each row says `new`, `worsened`, `known` or `not gated`, the new ones come first, and when the job fails
  because of unresolved pairs the verdict says so. Without a baseline nothing changes. Exit codes, JSON, SARIF
  and HTML are untouched.
  *簡單說：接了 baseline 的 PR 留言改數「新的或惡化的」，不再把已知的債寫成「PASS · 1 fail」。*

## 1.11.0 — 2026-11-25

Three more from the same reporter (ZeroCel's WPF front end), after re-auditing with 1.10.0. The 1.10 rule
itself checked out — run against the code from **before** their fix, 1.8.3 found 0 pairs below AA and 1.10.0
found the **8** real ones, and `inherited-foreground` turned up a genuine bug they had not seen (a pinned
timeline cell at 1.45:1 / 1.21:1). What 1.10 got wrong is the two **edges** of that same rule, plus one
misleading palette warning.

### Upgrading

- **In short:** two audit-semantics changes and one palette-scope fix. (1) When the implicit style that paints
  a host's string content has a **trigger** that sets `Foreground`, the pair is no longer graded with the
  pre-trigger colour — it becomes `content-style-trigger`. Findings can move from `fail` to unresolved.
  (2) When the host's `Content` is a **markup extension** (`{Binding}`, `{x:Static res:Strings.Go}`,
  `{DynamicResource K}`) and such an implicit style exists, the pair becomes `bound-content` instead of being
  graded with the host's declared colour — findings can move from `ok` to unresolved. (3) Brushes written
  inside a `<Style.Resources>` or a template are no longer collected as palette keys, while a brush whose
  colour is `Transparent` now **is** one (it was dropped as unreadable). `Baseline.KeyVersion` stays **2**,
  `schemaVersion` stays **6**.
  *簡單說：兩件稽核語意的改動與一件色盤範圍的修正。(1) 畫字串內容的那個隱含樣式有觸發器會設字色時改記
  `content-style-trigger`，原本的 fail 可能變成 unresolved。(2) 宿主的內容是 markup extension 時改記
  `bound-content`，原本的 ok 可能變成 unresolved。(3) `<Style.Resources>` 與模板裡的 brush 不再算色票，
  而 `Color="Transparent"` 的 brush 開始算（原本被當成讀不懂而剔除）。*
- **Measured:** the seventeen public projects are **row-for-row identical** on (1) and (2) — the same reason
  1.10 was flat there: none of them merges an implicit text style into `Application.Resources` *and* uses it
  on content through a template the tool can see. ⚠ That is not evidence the code path is dead (the 1.8
  lesson): both are reproduced end to end with the CLI, and `StringContentTests` pins eight boundaries.
  On (3) one project moves: **NETworkManager `files` 163 → 168**, because five styles-only dictionaries
  (`Resources/Styles/{ComboBox,ContextMenu,NumericUpDown,PasswordBox,TextBox}Styles.xaml`) each held one
  `MahApps.Brushes.*` brush inside a `<Style.Resources>` and so counted as palette sources. Its palette is
  **unchanged** (291 keys) and so is every finding, unresolved site and counter in all seventeen; the three
  local projects (Kindling, QuillNest, Cornea) are unchanged too. The transparent-swatch fix below is the one
  change in this release with a wide blast radius — it is measured in its own entry, and **no `fail` or `warn`
  moved there either**.
- **If you gate on `--baseline`:** rows that move to unresolved come back as *paid off*. They are not fixed —
  the tool stopped claiming to know them. Read them, then rewrite with `--write-baseline`. With
  `failOnNewUnresolved` on, the new reasons add entries to the `unresolved` section.

### Fixed

- **A fix the tool could not read is no longer reported as a fail.** 1.10 told ZeroCel that an implicit style
  on the `ContentPresenter` is the way to repaint string content; they did exactly that, with a `DataTrigger`
  that flips the ink to white over the accent colour (6.93:1 on the screen) — and 1.10 kept reporting the same
  8 failures, because it only read the Setter **before** the triggers. Any trigger on that chain that sets
  `Foreground` now makes the pair `content-style-trigger`: which state holds at runtime is not knowable
  statically, and the condition is usually a binding. A trigger that only fires on `IsEnabled=False` does not
  count — that state is exempt from WCAG 1.4.3, so the base colour is still the answer for the normal state.
  **A gate that cannot read the correct fix is a gate that forces people to write redundant code** (the 1.5
  Kindling lesson, now on the other side of the same rule).
- **`Content="{x:Static res:Strings.Go}"` is no longer graded as if the host's declared colour applied.**
  1.10 only treated a **literal** string as string content, and kept 1.9's answer for everything else. But
  that answer is the host's declared `Foreground`, which is exactly the colour that does **not** reach the
  screen when an implicit style repaints the generated `TextBlock` — so the tool reported a pass (6.93:1) for
  text that renders at 2.66:1. In a localized project this is the common case, not an edge: every caption is
  `{x:Static res:Strings.…}`, so after ZeroCel moved their strings into resource files, 1.10 only caught the
  few written straight into the markup. Guessing "it is probably a string" errs the other way (it would
  overwrite a colour the element really declares), so neither answer is assumed: the pair is counted as
  `bound-content` and the content expression is named. Two boundaries keep it from being noise — when the
  implicit style's colour **equals** the host's there is no ambiguity, and a host that declares its own
  `ContentTemplate` is not affected at all (that template draws the content, so no `TextBlock` is generated).
  - **The same `ContentTemplate` boundary also applies to 1.10's literal-string rule**, where it was missing:
    a `<Button ContentTemplate="…" Content="literal"/>` no longer has its colour replaced.
- **Brushes inside a `<Style.Resources>` or a template are not palette.** They are scoped resources — visible
  only where that style is used — but the palette scanner collected them as theme swatches. A dictionary that
  holds nothing but styles therefore counted as a **palette source**: it inflated the file and key counts that
  decide where the palette comes from, it stopped being counted as an audited file, and when its value was one
  the tool does not take as a swatch the report printed `!! 1 key(s) dropped — a theme defines them with a
  colour value the tool cannot read`, pointing at something that was never a swatch
  (`<SolidColorBrush x:Key="{x:Static SystemColors.ControlBrushKey}" Color="Transparent"/>` inside a
  `ScrollViewer` style). The scanner now masks `<Style>` and template subtrees.
  - ⚠ **A screen's own local brushes are deliberately left alone**, even in a `DataTemplate`: they really do
    override the palette at runtime, and that layer is already file-scoped. Masking them there would push
    MaterialDesign's three per-button `<Button.Resources>` overrides back to the global theme colour — 3 warn
    turning into 3 fail against a colour those buttons never use. Both answers are approximations (the local
    layer is the whole file, not the subtree); narrowing it is a separate change, not this one.
- **A palette brush whose colour is `Transparent` is a swatch, not an unreadable value.** `Color="Transparent"`
  is alpha 0, and `Color="#00FFFFFF"` — the same colour — has always been taken into the palette, so the named
  form was the odd one out: the key was dropped, listed in `!! N key(s) dropped — a theme defines them with a
  colour value the tool cannot read`, and every use of it counted as `unknown-palette-key`, although the tool
  reads it perfectly well and WPF just paints through to whatever is behind. Uses now composite over the layer
  below, exactly as the hex spelling already did.
  - **Measured:** 6 of the 17 public projects define such keys; **no `fail` or `warn` changed in any of the
    seventeen**, and no exit code moved. What moved is how much is resolved and what the unresolved sites
    name. **Playnite** gains 45 graded pairs (62 → 107, all `ok`, coverage 7.2% → 8.8%): its
    `ControlBackgroundBrush` is `Color="Transparent"` in the Desktop default theme and was the project's
    single biggest unknown key at **219 sites** — those menu items are now graded against the popup
    background behind them (12.91:1). **MahApps** goes the other way on paper (coverage 5.5% → 3.9%,
    unresolved 1,525 → 2,207): with the backdrop resolved, the tool reaches each trigger state behind it and
    names the colour that is really unknowable there (`CheckBoxHelper.CheckGlyphForeground*` attached-property
    bindings, `template-painted` 205 → 769). One entry hiding a dozen sites became a dozen entries — more
    honest, and noisier. Elsewhere only the palette key count moves (NETworkManager +69, WPF-UI +14, WinUI
    Gallery +2, Flow Launcher and HandyControl +1 each); the three local projects are unchanged.
  - ⚠ **Coverage can fall**, so a project close to `--min-coverage` (default 50) may land on **exit 3**. That
    is the same honest reading as 1.10's: the newly reached sites really are unknowable.

### Known limitations

- `{x:Static}` content is **named, not resolved**. Resolving it would mean reading the project's
  `*.Designer.cs` / `.resx` to check that the member is a `string`, and reading `*.cs` for anything but the
  C# palette is an opt-in scope widening (frozen face 9, same as `converters.constantBrushes`) — a 2.0 change
  if it were on by default.

## 1.10.0 — 2026-11-25

Two **false negatives** reported from the outside (ZeroCel's WPF front end, audited with 1.8.3): the tool
said 757 of 757 pairs pass, while the real app showed black-on-purple at 2.66:1 on the light theme and
black-on-near-black at 1.21:1 on the dark one. Neither was a miscalculation — both were pairs the tool
graded with a colour that **never reaches the screen**, or dropped without counting.

### Upgrading

- **In short:** two audit-semantics changes, so counts move. (1) A control whose `Content` is a **string**
  no longer gets graded with the `Foreground` the style declares, when an `Application`-scope implicit
  `TextBlock` style overrides it — the pair's `fg` becomes the colour that actually paints. Findings can move
  from `ok` to `fail`. (2) A text element whose own `Style` sets no colour anywhere is counted as
  `inherited-foreground` instead of disappearing silently — **more unresolved, lower coverage, no new
  findings**. `Baseline.KeyVersion` stays **2** and `schemaVersion` stays **6**.
  *簡單說：兩件稽核語意的改動。(1) 宿主的字串內容由 ContentPresenter 產生的 TextBlock 畫，App 層的隱含
  TextBlock 樣式贏過 Style 宣告的字色 —— 原本報 ok 的可能變 fail。(2) 文字元素自己的樣式一個字色都沒設時，
  從「靜默消失」改成記 `inherited-foreground`，unresolved 變多、覆蓋率變低，但不會多出 finding。*
- **Measured, (1) string content:** the seventeen public projects are **row-for-row identical** — none of them
  merges an implicit text style into `Application.Resources` *and* uses it on string content through a template
  the tool can see. The maintainer's own Kindling moves **14 findings out of `ok`: 13 fail + 1 warn**, all real.
  `DarkBtn`'s pressed state sets `Background=PurpleD` **and** `Foreground="White"` — and that white never
  arrives, so the light theme shows `Fg0` `#1B1B1B` on `#534AB7` = **2.49:1**. The file's own comment,
  40 lines further down, documents exactly this WPF rule for `AccentBtn`; `AccentBtn` is correctly fixed
  (through `<Style.Resources>`) and **stays `ok`**.
  The affected rows' baseline keys change, because `fg` is part of the key (`file|element|fg|bg`). With
  `--baseline` they come back as **new** and the old spellings as paid off: look at them (they are findings
  that were passing with the wrong colour), then rewrite with `--write-baseline`.
- **Measured, (2) inherited foreground:** +1,436 unresolved sites over 14 of the 17 public projects
  (MaterialDesign 510, v2rayN 473, MahApps 167, NETworkManager 114, WinUI Gallery 48, HandyControl 43,
  GeekDesk 42, Playnite 12, VisualHFT 10, Flow Launcher 5, MAA 5, Bloxstrap 5, ScreenToGif 1, QuickLook 1),
  QuillNest 12 and Kindling 1. **No finding changed anywhere** — these sites produced nothing before, not even
  a counter. Coverage falls where they are (GeekDesk 9.1% → 4.7%, WinUI Gallery 33% → 28.9%, VisualHFT
  44.6% → 42.3%, MahApps 6.2% → 5.5%, MaterialDesign 6.8% → 6.3%), so a project close to `--min-coverage`
  (default 50) can now land on **exit 3** — that is the honest reading: the tool really cannot see those
  colours. With `failOnNewUnresolved` on, rewrite the baseline's `unresolved` section.

### Fixed

- **A declared `Foreground` that WPF ignores is no longer graded as if it applied.** When a control's
  `Content` is a literal string, `ContentPresenter` builds a `TextBlock` for it, and an implicit style that
  reaches that `TextBlock` sets the colour **on the element** — which beats the value inherited from the host.
  So `<Setter Property="Foreground" Value="White"/>` on the button's style, or on one of its triggers, has no
  effect on the screen, while the tool was reporting the ratio for that white. The colour now comes from the
  nearest implicit style that applies, in WPF's lookup order: the one inside the template (the content
  position's own `Resources`, or any layer above it), then the chain's `<Style.Resources>`, then an ancestor's,
  then `Application`-scope. The host's own value is used only when none of them sets a colour.
  - **`Application` scope is the distinction that matters, not "global".** An element a template builds skips
    the visual tree when it looks for an implicit style, so the same `<Style TargetType="TextBlock">` in
    `Window.Resources` does **nothing** to a button's text. Scope is resolved by following App.xaml's
    `MergedDictionaries` (relative paths, `/Asm;component/…` and `pack://application:,,,` URIs, transitively).
    A dictionary merged in C# at runtime cannot be followed, so it keeps 1.9's answer — the blind spot stays,
    rather than being filled with a guess.
  - **The correct fixes are understood, so already-fixed code stays green.** An implicit style in the
    `ContentPresenter`'s own `Resources` (ZeroCel's fix) or in the style's `<Style.Resources>` (Kindling's, and
    WPF's standard answer) wins, because it is nearer. A gate that cannot read the correct fix is a gate that
    pushes people into writing redundant code.
  - **Boundaries, all of them on purpose:** a `ContentPresenter` with `RecognizesAccessKey="True"` builds an
    `AccessText`, not a `TextBlock` (259 sites in the corpus), so an implicit `TextBlock` style does not reach
    it — and an implicit `AccessText` style does. Element children keep the host's foreground: it is what they
    inherit, and they are walked on their own. `Content="{Binding …}"` keeps 1.9's answer, because "a string"
    and "a whole subtree" cannot be told apart statically and guessing wrong would mean overwriting a colour
    the author did write. Framework default templates are out of scope too: the rule only fires where the
    template, and the content position in it, are visible in the project.
- **Text whose colour is inherited is counted instead of dropped** — new unresolved reason
  `inherited-foreground`. A text element with its own `Style` takes **no** implicit style, so when neither
  that chain (`BasedOn` and triggers included) nor the element sets `Foreground`, the colour comes from an
  ancestor and finally from the control's system default. The tool models neither inheritance nor control
  defaults — but before 1.10 such a pair produced **no finding, no unresolved entry and no effect on
  coverage**. ZeroCel's layer-visibility eye is exactly this: a `TextBlock` inside a `ToggleButton` template
  carrying a `Style` that only sets `Text`, rendered as `ControlText` near-black on `#1A1A1A` = 1.21:1, while
  the report said everything passed. The same shape is in the public corpus (QuickLook's
  `ViewerPanel.xaml:202`, character for character). The site is named as `TextBlock⊕Style[inline]` or
  `TextBlock⊕Style[K]` — what needs fixing is that style, which sets no colour.
  **Not guessed:** the system default is not filled in as black. `SystemColors.ControlText` is only the right
  answer when nothing above supplies a colour *and* no library provides the control's default style — and the
  tool cannot tell those apart (MahApps' implicit styles, for one, are not detectable). Grading these needs an
  inheritance model, which is on the ROADMAP; naming them is what 1.10 does.
  **Not counted** (deliberately, for now): a text element with **no** style at all and no `Foreground` —
  7,351 sites in the corpus, the same inheritance problem one level wider.

## 1.9.1 — 2026-11-24

### Upgrading

- **In short:** only the GitHub Action changed; the tool gives the same results as 1.9.0.
  If your workflow writes `root` in one of the ways below, or your XAML is in a folder whose name
  needs encoding, code scanning alerts move to the right file: expect the ones at the old path to close and new ones
  to open.
  *簡單說：只改 GitHub Action，工具的結果不變。受影響的 workflow，code scanning 的警示會從錯的路徑移到對的檔案。*

### Fixed

- **PR annotations and code scanning locations for more ways of writing `root`** (GitHub Action). The finding's
  path is relative to `root`, and the action puts the repository part in front of it. That part was wrong when
  `root` was an absolute path (`${{ github.workspace }}/src`), contained `..` (`../src` with a
  `working-directory`) or used backslashes (`src\App`), and when `working-directory` was an absolute path: the
  annotation and the code scanning alert then pointed at a file that does not exist, with no error.
- **Paths in the uploaded SARIF are URI-encoded** (GitHub Action): a folder such as `My App` is now
  `My%20App`. The CLI's own `--sarif` file did not change.

## 1.9.0 — 2026-11-24

### Upgrading（只會多壓，不會少壓；baseline 的鍵不動）

- **In short:** a `xamlcontrast-ignore` comment no longer has to be the comment closest to the element.
  **A marker that had no effect until 1.8 can start suppressing**: if you have one with another comment
  between it and its element, the pairs below it move from the findings to `summary.suppressed` — check that
  the comment still means what you intended. Nothing that was suppressed before stops being suppressed.
  A `baseline.json` that recorded such a pair as known debt reports it as paid off.
  A misspelled marker in that position used to be silent and is now listed in `summary.invalidIgnores`
  (a warning; it doesn't change the exit code).
  **`Baseline.KeyVersion` stays 2 and `schemaVersion` stays 6.** The comment's own syntax is unchanged.
  Measured effect: none on the maintainer's three apps and the seventeen public projects (every row identical). On 4,000 random comment
  sequences, 1.8.3 and this version side by side: 0 suppressions lost, 0 warnings lost, 149 newly effective.
  *簡單說：`xamlcontrast-ignore` 不必再是最靠近元素的那一個註解。1.8 以前因為中間夾了別的註解而沒作用的標記，
  現在會開始壓 —— 請看一眼 `summary.suppressed` 有沒有變多。原本有效的不會失效。*

### Fixed

- **Ignore comments of several tools can be stacked on one element, in any order.** Only the comment closest
  to the element was read, so in `<!-- xamlcontrast-ignore: c --><!-- xamla11y-ignore: a --><TextBlock …/>`
  the first one did nothing: `suppressed 0`, exit 1, and no hint why. Unrelated comments — another tool's
  marker, an ordinary note — and processing instructions are now skipped. The search still stops at an
  element or at text content, and a commented-out element (a comment that starts with `<`) counts as an
  element: the marker in front of it was meant for that one and doesn't move on to the next. A marker that
  stops at text or at a commented-out element used to be silent and is now listed in
  `summary.invalidIgnores`.
- **A misspelled or reasonless marker is still reported and still doesn't suppress** when other comments
  follow it, and it isn't skipped in favour of an earlier valid one: with several `xamlcontrast-ignore`
  markers on one element, the closest decides, as before.
  *四件套的 ignore 註解疊在同一個元素上時，順序不再有關係。不相關的註解與處理指令會跳過；隔了元素、
  文字內容、或被註解掉的元素就停，停在文字或被註解掉的元素前面的會警告。寫錯或沒寫理由的標記照樣警告、照樣不壓，
  也不會被當成不相關的跳過去。*

## 1.8.3 — 2026-11-19

- **The action installs the tool into its own folder.** It used `dotnet tool install --global`, which fails
  when the job already installed the tool globally, and on the second call in one job (which the
  `artifact-name` input says is supported). The tool now goes into `$RUNNER_TEMP/xamlcontrast-tool`, cleared
  first, and that folder is put on the `PATH`. Inputs and outputs are unchanged.
- **Windows runners.** The annotations drop the carriage return that `jq` adds on Windows. CI now runs the
  action itself on `ubuntu-latest` and `windows-latest`, twice in one job, against the demo with this
  branch's CLI. Until now CI only ran each step's script with stubs.

## 1.8.2 — 2026-11-19

- **Security: the PR comment is truncated on a whole line.** When the Markdown report is over the comment
  limit, the action cut it with `head -c 60000`, which can end in the middle of a line: the closing backtick
  of a code span is lost, and a link or an @mention from the scanned project in the rest of that line
  renders in the PR comment (it can also split a UTF-8 character). The action now drops the partial last
  line (every line closes its own code spans). Found by an automated security review of the same step in
  XamlFit 0.5.0; a test runs the step on a report whose cut point falls inside a code span. Only reports
  over 60,000 bytes were affected. No change to inputs, the CLI or the report.
  *PR 留言超過上限時截在整行上：`head -c` 會把一行切在 code span 中間，被切開那段裡的連結與 @ 提及在留言裡生效。*

## 1.8.1 — 2026-11-18

- **Docs: `unknown-style-key` also counts a `BasedOn` that sets no colour — since 1.2, now written down.**
  A project pinned to 1.1.0 compared it with 1.8.0 and found 204 more unresolved (`unknown-palette-key 201` →
  `unknown-style-key 406`) with the graded pairs unchanged. Reproduced with both versions installed side by side:
  the extra ones are inline styles (`<Button.Style><Style BasedOn="{StaticResource K}">`) based on a style that only
  the dark dictionary defines, where the inline style itself only sets `Margin` or carries a `DataTrigger` on
  `Visibility`. 1.1 recorded nothing for the light theme of such an element — no pair and no unresolved; 1.2 counts
  it as `unknown-style-key`, as the 1.2.0 Upgrading note says for `BasedOn`. **Not a regression, no behaviour
  change in this entry.** Both READMEs, `docs/config-schema.md` and `docs/公開介面盤點.md` still said a style key
  only one theme defines is `unknown-palette-key` for the other — fixed, with the shape above spelled out, and
  the exit named: there is no config switch; a style that lives in a dictionary named *dark* or *light* belongs
  to that theme, so shared styles go in a dictionary without a theme word in its name. A test pins the shape.
  *一個鎖在 1.1.0 的專案升 1.8.0 多出 204 筆 unresolved、配對數不動：是行內 Style BasedOn 只在深色定義的
  Style、自己只設 Margin 或 Visibility 的 DataTrigger。1.1 對淺色那一側什麼都沒記，1.2 起記 `unknown-style-key` ——
  刻意的，不是回歸。文件裡四處還寫著 `unknown-palette-key`，改掉，並寫明出口：Style 搬到檔名沒有主題字眼的字典。*

## 1.8.0 — 2026-11-16

### Upgrading（覆蓋率會掉，而且掉的是**本來就算錯**的那些；baseline 的鍵不動）

- **In short:** one release, one question — *what colour is this text actually sitting on, in this state?*
  Five answers changed. A state that sets the foreground of a **named element inside a template**
  (`<Setter TargetName="Content" Property="Foreground" …/>`) now uses that value instead of the base one;
  a trigger that repaints a layer the text is provably not sitting on no longer discards the whole state;
  the "is it under the text" test uses that layer's own stack instead of a union; namespace-prefixed
  resource extensions (`{ui:ThemeResource K}`) resolve like the plain ones; and elements that are
  `Visibility="Collapsed"` or a sibling `Image` inside a template are no longer treated as the backdrop.
  **`Baseline.KeyVersion` stays 2 and `schemaVersion` stays 6** — no key changes its spelling, so your
  `baseline.json` keeps working.
  Measured on seventeen public projects and the maintainer's three apps: **the three local apps are
  byte-identical**, eight of the seventeen are identical, and all 57 changed findings are attributed below.
  Three real failures that were previously hidden behind a fabricated pair: Flow Launcher's pressed
  RepeatButton (**2.27:1**, reported as 14.94:1), MaterialDesign's validation-error state (**1.76:1**, ten
  of them, the whole state was skipped), and Playnite's menu text (matched against a collapsed hover
  highlight). Bloxstrap goes from **0 graded pairs and "nothing was audited"** to 18 pairs.
  What moves against you: **coverage drops** wherever a state's real foreground turns out to be a binding or
  a key the palette doesn't have (MaterialDesign 9% → 6.8%, wpfui 9% → 8.8%, HandyControl 19.7% → 19.2%).
  Those pairs used to be reported against the wrong colour. **有用 `--min-coverage` 把關的請先確認。**
  *簡單說：一版，一個問題 —— 這段文字在這個狀態下到底疊在什麼顏色上。五個答案變了：狀態換掉模板裡
  某個具名元素的字色時那個值算數了；觸發器重畫的那一層證明得出來不在字底下時不再丟掉整個狀態；
  「在不在字底下」改用那一層自己那一疊判定；帶命名空間前綴的資源引用解得開；看不見的元素
  （`Visibility="Collapsed"`、模板裡的兄弟 `Image`）不再被當成字的底。
  `Baseline.KeyVersion` 維持 2、`schemaVersion` 維持 6，舊的 `baseline.json` 照用。
  三個本機專案一個位元都沒動，17 個公開專案裡 8 個逐筆一致，57 筆變動全部歸因。*

- **181 筆 unresolved 換了原因**，從 `template-painted` 換成真正卡住它的那個東西（色盤裡沒有的鍵、
  執行期才知道的 Binding）。原因終於指對地方：`template-painted` 使用者無能為力，「這個鍵你沒定義」修得動。

- ⚠ **打開 `--fail-on-new-unresolved`／`failOnNewUnresolved` 的人要重跑 `--write-baseline`**：unresolved 的鍵是
  `file|reason|value`，原因換了就等於一筆新增加一筆消失。fail／warn 的 baseline 不受影響。

### Fixed

- **狀態換掉模板內部某個具名元素的字色 → 那個值就是這個狀態的字色。**
  逐筆驗過的四個形狀：
  - **Flow Launcher**（`CustomControlTemplate.xaml:1639`）：RepeatButton 的按下態把底換成 `NumberBoxColor24B`、
    字色換成 `NumberBoxColor25B`。舊版拿基礎狀態的 `NumberBoxColor26B` 去配，報 14.94:1 **ok**；
    正確的組合是 **2.27:1 fail** —— 一個真的無障礙問題，被編造的配對蓋住了。
  - **WPF-UI**（`SimpleView.xaml:19`）：CardAction 按下態 `CardForeground` → `CardForegroundPressed`，
    14.94/16.67 → 9.49/6.12；ToggleButton 的勾選態與勾選按下態同形狀（其中一筆的 fail 從
    15.58/1.32 變成 1.22/8.13 —— 一樣是 fail，但終於是那個狀態真正的兩個顏色）。
  - **HandyControl**（TabControl）：6 筆 `PrimaryTextBrush on RegionBrush` 的 **ok 消失**。那幾個狀態真正的
    字色是 `PrimaryBrush`（色盤裡沒有）或 `{Binding …TitleElement.Foreground…}`，所以改記 unresolved ——
    舊版那 6 筆 17.04:1 是編的。
  - **MahApps**：`PART_FloatingMessage`／`PART_Button` 的字色換成 `MahApps.Brushes.Accent`。報出 1:1 是
    MahApps **自己的 repo** 色盤退化的老問題（它的主題檔是建置時產生的，Accent 與 Control.Background
    都解析成 `#2D2D30`），同形狀的 finding 這一版之前就已經有一筆。
  - ⚠ 指向「自己帶字色」的元素（模板裡的說明文字、圖示）不算 —— 那不是宿主的文字。
    只有那個名字正好是模板裡**放內容的位置**時才生效。

- **「這個狀態動到的東西在不在字底下」改用這一層自己那一疊判定，不是整份記錄的 union。**
  上面那一格問的是記錄層的問題（整個狀態要不要丟掉），union 是對的；但**逐層**判定時 union 太寬 ——
  WinUI 風格的模板把圖示、勾勾、文字放在同一個 Grid 裡，union 會讓每一層都被判成「可能被動到」。
  收緊之後分得出「在另一個格子」（照舊評）與「同一格但撐不滿那一格」（仍然不評，靜態分不出來）。
  **實測**：MaterialDesign 多出 **10 筆真 fail** —— `Validation.HasError` 同時換 `Graphic` 的 `Fill` 與
  `contentPresenter` 的 `Control.Foreground`，紅色的錯誤字疊在深色卡片上 **1.76:1**。
  舊版因為 `Graphic` 也在 union 裡，整個驗證錯誤態都不評。配對 +10、unresolved −10、覆蓋率微升。

- **`Visibility="Collapsed"`／`"Hidden"` 的元素不是字的底。**
  在這之前工具**完全沒看過 `Visibility`** —— 一個收起來的 `<Border Background="…" Visibility="Collapsed"/>`
  照樣被當成背板（語料裡這種元素有 105 個）。實測兩筆換了原因：Playnite 的選單把收起來的
  hover 高亮（`HoverBrush`）當成選單文字的底，現在誠實記「上面沒有底」；MaaAssistantArknights 有一筆
  收起來的內容元素同理。⚠ 只認寫死的值，`{Binding}` 照舊當成看得見（往嚴格那邊錯）。
  判定放在 `Panels`，標記樹與模板裡那條鏈共用一份。

### Changed

- **觸發器重畫模板內部那一層：重畫的目標不在這段文字底下時，不再丟掉整個狀態。**
  1.6 的做法是「這個狀態重畫了看不到的那一層 → 整組不評」，因為拿被蓋掉的底評分就是編造。但那一刀切得太寬：
  WPF-UI 的 CheckBox 在 `IsChecked` 時重畫的是 `ControlBorderIconPresenter` —— `BulletDecorator.Bullet`
  裡那顆打勾的方塊，跟放文字的 `ContentPresenter` 是**不同的分支**。那次重畫完全不會動到文字的底，而整個
  勾選態卻被丟掉。現在索引會記下「哪些具名元素在某個放內容的位置底下那一疊上」（`ContentChainNames`），
  重畫的目標一個都不在上面時照舊評分。
  ⚠ 只有**名字指得出來**的重畫能這樣放行：整個換掉 `Template`、視覺由另一份模板畫的那兩種沒有可查的目標，
  一律維持不知道；元素自己換掉 `Template` 時 Style 那份模板的分層執行期不存在，也不能拿來比；模板裡一個
  放內容的位置都找不到時更不能比。收的是**所有**內容位置的鏈，收多了只會讓更多狀態維持「不知道」。
  ⚠ **同一格、但撐不滿那一格的兄弟（強調色條）照樣算在鏈上** —— `BackdropChain` 不把它當背板，但觸發器重畫它時
  它在不在字底下靜態分不出來。這一條不是理論上的保守：少了它，MaterialDesign 有 402 筆會被放行，而那些重畫的
  正是文字欄位底下那條有尺寸的底線。
  **實測（17 個公開專案）**：181 筆 unresolved 從 `template-painted` 換成真正的阻塞原因 ——
  WPF-UI 170 筆、MahApps 10 筆（卡在色盤裡沒有的 `MahApps.Brushes.*`）、MaterialDesign 1 筆。
  原因終於指對地方：`template-painted` 使用者無能為力，「這個鍵你沒定義」則是修得動的。

- **帶命名空間前綴的資源引用（`{ui:ThemeResource K}`）跟不帶前綴的一樣解析。**
  WPF-UI 把 `ThemeResource` 宣告在自己的命名空間裡。元素寫法（`<ui:ThemeResource/>`）本來就認前綴，
  markup extension 的那四個正則不認 —— 於是整個專案的底與字色全變成「執行期才知道」。
  **實測**：Bloxstrap 從 **0 組配對、exit 3「什麼都沒稽核到」**變成 18 組配對、覆蓋率 14.4%，
  浮出 6 筆 WinUI 三級文字色在淺色主題下的真 warn（3.31:1）。WPF-UI 的 `bound-or-gradient` 從 304 掉到 31，
  其中 12 筆變成 `unknown-palette-key StripedBackgroundBrush` —— 一個誰都沒定義的鍵，本來藏在
  「執行期才知道」後面。`{x:Static …}` 之類的其他 markup extension 不受影響（剝掉前綴後仍然對不上三個關鍵字）。

- **版面未知的容器在模板裡與在畫面裡給同一個答案。**
  自訂 `*Panel`、衍生命名的 `*Canvas`／`*Grid`：標記樹的規則 17 對它的答案是「可能是背板的兄弟之後的字 →
  `over-sibling-content`」，而模板裡那條路原本只認 `Overlap`、把整個容器跳過、落到祖先 —— 同一段 XAML 寫在
  畫面裡與寫在模板裡會得到不同的答案，而且模板那一邊是編的。17 個公開專案與三個本機專案一個數字都沒變。

- **一疊兄弟整個被放棄時，它們的名字照樣記進鏈。**
  放棄的理由（內容元素、帶 `Opacity` 的兄弟）正是「它可能蓋在字底下、只是算不出來」，所以觸發器重畫它的時候
  更不能當成「跟這段文字無關」而放行。HandyControl 的 Calendar 就是這形狀：`Opacity="0"` 的 Rectangle
  被選取態打開之後才是字真正的底。同樣一個數字都沒變 —— 這是把上面那條新規則的逃生口補起來。

- **模板裡字疊在兄弟 `Image` 上 → `over-sibling-content`。**
  1.6 的做法是「看到內容元素就整層放棄、往外找」，等於拿圖後面那一層的顏色報一個比值，而字其實疊在圖上 ——
  標記樹的規則 17(b) 早就不這樣做了。同一段 XAML 寫在畫面裡與寫在模板裡本來會得到不同的答案，現在一致。
  排在圖後面、又畫了底的兄弟照舊蓋過那張圖（不是看到圖就放棄）。
  **17 個公開專案與三個本機專案一個數字都沒變** —— 它關掉的是一條編造路徑，不是一批新數字。

- **版面未知的容器在模板裡與在畫面裡給同一個答案。**
  自訂 `*Panel`、衍生命名的 `*Canvas`／`*Grid`：標記樹的規則 17 對它的答案是「可能是背板的兄弟之後的字 →
  `over-sibling-content`」，而模板裡那條路原本只認 `Overlap`、把整個容器跳過、落到祖先。
  ⚠ 這正是 `Panels` 被抽出來要防的事 —— 抽了共用的判定，但**呼叫端對 `Unknown` 的處理各寫各的**，一樣會漂開。
  17 個公開專案與三個本機專案一個數字都沒變。

- **一疊兄弟整個被放棄時，它們的名字照樣記進鏈。**
  放棄的理由（內容元素、帶 `Opacity` 的兄弟）正是「它可能蓋在字底下、只是算不出來」，所以上面那條
  「重畫碰不到內容就放行」不能把它當成無關。HandyControl 的 Calendar 就是這形狀：`Opacity="0"` 的
  Rectangle 被選取態打開之後才是字真正的底。同樣一個數字都沒變。

### Measured and deliberately not done

- **帶 `Opacity` 的兄弟仍然不疊合。** 量過了：17 個公開專案裡只有 **2 處**（都在 MaterialDesign），
  而且兩處現在**已經是誠實的** `no-ancestor-background`，不是編造。要把它算出來得在模板那條路上再寫一份
  Opacity 疊合（標記樹那一份在 `Auditor.SiblingBackdrop`，拿不到色盤），為 2 處維護兩份會漂開的判定不划算。
  留在盲區表。

- **「重畫的目標不在這一疊上」只佔 1.5%。** 動工前先量了 2370 筆 `template-painted` 的子類：
  84.8% 是「完全沒有模板分層可查」、13.4% 是定義處（`WalkStyles`）、**只有 36 筆（1.5%）**是原本以為的
  「重畫在別的分支」。真正的大宗是前者，所以這一版做的是它，不是原先 ROADMAP 上寫的那條。
  ⚠ 這段量測救了一次：第一版的判定因為漏抄一個欄位而從未生效，語料顯示「零變化」，差點被當成
  「野外不存在這種形狀」而放棄。

- **VisualStateManager 的狀態顏色照舊只計數、不評分 —— 這一版把前兩個前置條件都補掉了，還是不行。**
  1.8 做的兩件事（具名元素的字色算數、逐層判定改用這一層自己那一疊）正是 VSM 卡住的兩個原因，
  補完之後把 VSM 翻譯成同一個 State 模型再量一次：語料多 **959 筆 unresolved、0 組新配對**，
  Flow Launcher 覆蓋率 29.8% → 14.8%。逐筆看過新增的 unresolved：它們**確實落在真的元素上**
  （`PluginSettingsWindow.xaml:110` 的 ToggleSwitch 之類），不是空轉 —— 卡住的是第三個原因：
  **非顏色的動畫也會換掉字的底**。HandyControl 的 Calendar 用 `DoubleAnimation` 把 `Opacity="0"` 的
  Rectangle 打開，字真正的底是它；不把這種動畫算進去就會拿祖先的底去配白字，算進去（保守記不可知）
  就是上面那 959 筆。**在能說出「哪一層被打開了」之前，VSM 接上去只會讓報告更吵。**
  那些位置本來就在 `stateColors` 裡誠實列著，換成 959 筆 unresolved 只是同一件事報兩次、外加打爛
  `--min-coverage`。

- **「哪一層被狀態打開了」也做過一輪，一樣不划算。** 那是 VSM 缺的第三塊，而且觸發器也用得很兇
  （語料 1715 個 `TargetName` + `Visibility` 的 Setter、831 個 `Opacity`）。實作出來：模板裡記下
  「現在看不見、但狀態可能打開」的候選層，狀態打開它就拿它當底。**量出來是 +0 組配對、+0 筆 finding、
  +111 筆 unresolved。** 中途看起來很漂亮的 +134 組配對／42 筆 finding 是假的 —— 那些狀態打開的是箭頭、
  勾勾之類根本不是底的東西，只是讓同一組配對**又被算了一次**，6 筆「新 fail」逐筆查下去全是既有配對的
  重複計數。加上「只有可能當底的元素才算」這道閘之後，收益歸零。
  **0 筆編造被修掉、0 個新問題被找到**，所以不收。

## 1.6.0 — 2026-11-16

### Upgrading（這一版動到 baseline 的鍵，所有使用者都要重寫一次，而且覆蓋率會下降）

- **In short:** implicit styles are now graded through the same chain path as named styles, so their
  **trigger states** are graded too, and a templated control's text is matched against the layer **inside
  the template** that actually paints it. Both change what goes into a baseline key, so
  **`Baseline.KeyVersion` goes from 1 to 2**: an older `baseline.json` is rejected with a message telling you
  to run `--write-baseline` again. `schemaVersion` stays 6 and no JSON field moves.
  Measured on seventeen public projects and the maintainer's three apps, **no finding was lost or changed
  except where this release deliberately stopped fabricating one** (103 of them — every single one attributed
  below), and 370 existing findings keep their colours and ratios but get a new `element` label.
  What will move for you: more pairs are graded (ScreenToGif 620 → 1032), and **coverage drops** wherever a
  trigger repaints a layer the tool cannot *place* (wpfui 17.4% → 9.0%, Flow Launcher 47.2% → 29.8%,
  MaterialDesign 14% → 9%). Those pairs used to be reported against a background that the repaint covers —
  a confident wrong number. **If you gate on `--min-coverage`, check it before upgrading.**
  *簡單說：隱含樣式改走跟具名 Style 同一條鏈路徑，所以**觸發態**也評得到了；帶模板的控制項，字改成配
  **模板裡真正畫底的那一層**。兩件都會動到 baseline 的鍵，所以 `Baseline.KeyVersion` 從 1 遞增到 2 ——
  舊的 `baseline.json` 會被拒絕並叫你重跑 `--write-baseline`（`schemaVersion` 仍是 6，JSON 欄位一個都沒搬）。
  十七個公開專案＋維護者三個 App 逐筆比對：除了這一版**刻意不再編造**的那 103 筆（下面每一筆都有歸因），
  沒有任何 finding 消失或改變；另有 370 筆顏色與比值完全相同、只有 `element` 標籤變了。
  你會看到的變化：配對變多，而**覆蓋率會下降** —— 凡是觸發器重畫了工具**定不出位置**的那一層，那一組現在記
  unresolved。那些配對過去是拿「被重畫蓋掉的底」算出來的，一個很篤定的錯數字。
  **有用 `--min-coverage` 把關的請先確認。***

- **unresolved 的原因會換**：13 筆（MahApps 3、MaterialDesign 10）從 `template-painted` 改成
  `bound-or-gradient` —— 模板裡那一層解開之後，真正卡住的是字色的 Binding，原因終於指對地方。
  ⚠ 打開 `--fail-on-new-unresolved`／`failOnNewUnresolved` 的使用者請一併重跑 `--write-baseline`：
  baseline 的 unresolved 鍵是 `file|reason|value`，原因換了就等於一筆新增加一筆消失。

- **Implicit styles go through the chain path, so their trigger states are graded.**
  1.5 deliberately read only an implicit style's base setters, because the chain path changes a finding's
  `element` label from `TextBlock` to `TextBlock⊕Style[implicit TextBlock]/base` — that is a baseline key.
  This release pays that cost once and gets hover, selected, checked and the rest. Only implicit styles that
  actually touch colour take the chain path: one that sets nothing but `Margin` and `FontSize` leaves the
  label — and your baseline key — alone. Where the two themes resolve *different* implicit styles (a
  `Dark.xaml` and a `Light.xaml` each declaring one), each side is graded on its own with an `@dark` /
  `@light` label, exactly as a named style already was; where only one side has one, neither side takes the
  chain path — "this theme has no implicit style" means the control's own default, which this tool does not
  model, and borrowing the other theme's colour would be fabrication.

- **A templated control's text is matched against the layer inside the template that paints it.**
  1.5 looked only at the template *root*; when the root painted nothing, the text fell through to the
  **ancestor**. `<hc:Shield Color="#1182c3"/>` is the proof: the root is a bare `Grid`, and the white label
  really sits on two `Border`s (`#555` and `{TemplateBinding Color}`) — against the ancestor's white it read
  1:1. Now every place the template holds host content is matched against its nearest painting ancestor
  **inside the template**: a `ContentPresenter`, a custom host that takes `Content="{TemplateBinding Content}"`
  (MaterialDesign puts the content in a `wpf:Ripple`), a text element whose colour comes from the host, or a
  shape that paints `{TemplateBinding Foreground}`. `{TemplateBinding P}` is resolved against the host's own
  `P` instead of being treated as an unknown colour, and an unset `Background` still pierces to the ancestor
  as it did in 1.5. Two layers that both hold content are two findings — at runtime both exist. Shield now
  reads 7.46:1 on `#555555` and 4.20:1 on `#1182C3`, both real.
  Two boundaries, both measured: this step sits **after** the host's own `Background` (moving it earlier made
  MaterialDesign's nested `<MenuItem Background="…Secondary…">` get matched against the outer menu's Primary —
  an explicit value overridden by an inference), and a layer that is the content's **sibling** rather than its
  ancestor does not count (MaterialDesign's button template paints there; treating it as "no background in the
  template" cost 43 verified findings, including the 1.55:1 and 2.63:1 pairs checked by hand for 1.4).

- **New unresolved reason `template-painted`:** the text sits on a layer inside the template whose colour is
  not knowable statically — it comes from a host property nobody set (a library control's default, which lives
  in C#), the layer's own background is a binding or gradient, or a trigger repainted it. The ancestor's colour
  is **not** a fallback for these: the template painted over it. `unresolvedSites` names every one.
  It is an open set, so a 1.x consumer must already tolerate the new value; `docs/report.schema.json`
  documents it.

### 模板裡畫底的那一層可以是內容的「兄弟」

模板分層只往**祖先**找是不夠的。MaterialDesign 的按鈕模板是另一個形狀 ——
`<Grid><Border Background="{TemplateBinding Background}"/><wpf:Ripple Content="…"/></Grid>`，
畫底的 `Border` 是內容的**兄弟**。當成「模板裡沒有一層畫底」的話，只有「宿主自己的 `Background`」
那一步接得住（1.4 逐筆驗過的 43 筆靠它），而**宿主沒設底時就配到祖先** —— 編出來的數字。

所以這一步照 WPF 的繪製順序走：同一格裡文件順序在前的兄弟先（愈後面的愈上層），再才是容器自己的底。
疊層判定（哪些容器會疊、`Grid` 的格子、撐不撐滿那一格）抽進 `Panels`，**與標記樹的規則 17 共用同一份** ——
抄一份的話同一段 XAML 寫在畫面裡與寫在模板裡會得到不同的答案，而且沒有任何測試會紅。

⚠ 這一格在語料上**一筆數字都沒動**（17 個公開專案＋三個本機專案逐筆一致）：它關掉的是一條編造路徑，
不是一批新數字。12 筆回歸測試釘住每一條界線。

### 觸發器重畫模板內部那一層

`TargetName` 指向模板內部的顏色 Setter 從 1.0 起就是明文盲區：那個 Setter 被丟掉，那個狀態照舊拿
**基礎狀態的底**評分。現在記下重畫了哪一個元素、換成什麼，再看它是不是正好在那段內容底下那一疊上：
不透明的重畫就是這個狀態的底，半透明的**疊在它蓋住的那一層上**。

實測（ScreenToGif 的 `AwareTabItem`，7 處）：選取態把 `ContentBorder` 畫成 `#90FFFFFF`，而它底下的模板根
是 `Transparent`，所以疊到視窗的 Level3 上 → `#FF000000 on #90FFFFFF over {Panel.Background.Level3}`，
**8.23/20.29 的 ok**。1.5 拿被蓋掉的顏色去配，報的是 1.46:1 的假 fail。

同一個 Style 的另外兩個狀態是這條規則的另一半：一個把 `ContentBorder` 換成 `<RadialGradientBrush>`
→ 照舊不知道，但原因**點名那支 brush**；一個換成 `Transparent` → 穿透到祖先，算得出來。

**刻意不做的**（維持誠實的 `template-painted`，不拿被模板蓋住的顏色去配）：重畫的 `TargetName` 不在那一疊上
（可能在別的分支，也可能在那一疊上但撐不滿那一格 —— 靜態分不出來）、重畫的值是漸層或 Binding、
半透明的重畫層而它蓋住的那一層本身讀不懂、`OpacityMask`（它不是一個底色）。

### Fixed — four places that fabricated a ratio, all found by the corpus guard

Each of these also fixes the same fault on the **named**-style path, where it has been producing wrong numbers
quietly since before 1.0. Together they account for every one of the 103 findings this release removes.

- **`Value="false"` was not recognised as the disabled state.** XAML's boolean converter accepts `false` and
  `False` alike; the tool compared the string literally against `"False"`. A lowercase disabled trigger was
  therefore graded as an ordinary state, so the grey text WCAG 1.4.3 explicitly exempts was reported as a real
  failure — ScreenToGif's implicit `ScrollViewer` style (2.14:1) and sixteen sites in MaterialDesign.
  17 findings removed; `disabledExempt` rises accordingly (Kindling 6 → 37).

- **Triggers inside a nested style were treated as the host's states.** Trigger collection walks all of a
  style's descendants, so an `ItemContainerStyle`'s or `DataGridTextColumn.ElementStyle`'s triggers — and those
  inside `<Style.Resources>` — became states of the outer control. ScreenToGif's `ListView` was reported with
  its `ListViewItem`'s hover and selected backgrounds, pairs the `ListView` never has. Those styles are walked
  on their own by the definition-site pass, so nothing goes silent. 23 findings removed.

- **A trigger that repaints a layer the tool cannot see is no longer graded against the old background.**
  A `Setter` with a `TargetName` pointing *inside* the template has always been a documented blind spot
  (rule 13 only resolves the template root) — but the old behaviour was to drop that setter and grade the state
  against the base background anyway. ScreenToGif's `AwareTabItem` repaints `ContentBorder` to `#90FFFFFF` when
  selected; the black label really sits on that light layer, and the tool matched it against the dark theme's
  `Level3` and reported 1.46:1. The same goes for a trigger that swaps the whole `Template` (ScreenToGif's
  `ExtendedMenuItem` has three `Role` templates). Such a state is now `template-painted` **when it gives no
  background of its own** — if it does set one, that value is at least this state's, and the layer above it
  remains the documented blind spot it already was. 63 findings removed; it also prevented 100 newly
  fabricated failures that routing implicit styles through the chain path would otherwise have produced.

- **An element that replaces `Template` no longer inherits the style's template triggers.** `MergeChain` has
  had this rule for `BasedOn` since 1.0 ("the template was replaced"), but not for the element itself. The
  maintainer's Kindling has `<Button Background="Transparent">` with its own one-line template, and it was
  being given `DarkBtn`'s pressed-state white text while the local `Transparent` let the background pierce to
  the window — two "white on the light theme's window, 1.2:1" failures for a state that does not exist.

### Guards

- 31 new regression tests in `TemplateLayerTests`. Two older ones (one from 1.0, one from this release's
  own first half) were rewritten: they pinned "here we don't know", and now the tool does — their real
  guarantee, never grading a state against a background the repaint covers, still holds.
- `scripts/verify-baselines.ps1` now records **which build of the tool froze the snapshot**
  (`tool-commit` / `tool-dirty` in `baselines/<name>.project.txt`), and prints it when the audited project
  is byte-identical but the numbers differ. The object fingerprint alone had a gap: it could say "the
  difference comes from the tool" but not *from which version*. Hit for real while preparing this release —
  Kindling had not changed by a single byte, yet a whole file's line numbers moved by +2; it took a rebuild
  of 1.5.0 to find out that the stored snapshot had been frozen by a pre-1.5.0 build and the shift was
  already correct in 1.5.0. The line now hands you `git log <tool-commit>..HEAD -- src/`.

### Measured

Seventeen pinned public projects (`scripts/verify-corpus.ps1`) plus the maintainer's three apps. Every removed
finding is attributed above; no project lost a finding for any other reason.

| project | pairs | fail | unresolved | coverage |
|---|---|---|---|---|
| ScreenToGif | 620 → 1032 | 62 → 147 | 1637 → 3199 | 27.5% → 24.4% |
| HandyControl | 545 → 736 | 35 → 49 | 2497 → 2997 | 17.9% → 19.7% |
| MaterialDesign | 386 → 385 | 112 → 117 | 2372 → 3873 | 14% → 9% |
| wpfui | 94 → 96 | 16 → 16 | 446 → 969 | 17.4% → 9% |
| MahApps | 84 → 88 | 1 → 1 | 1037 → 1285 | 7.5% → 6.4% |
| Flow Launcher | 101 → 101 | 4 → 4 | 113 → 238 | 47.2% → 29.8% |
| Playnite | 61 → 62 | 5 → 5 | 603 → 748 | 9.2% → 7.7% |
| NETworkManager | 135 → 139 | 76 → 80 | 1299 → 1404 | 9.4% → 9% |
| MAA | 101 → 96 | 13 → 13 | 258 → 258 | 28.1% → 27.1% |
| WinUI Gallery | 111 → 111 | 6 → 6 | 224 → 225 | 33.1% → 33% |
| VisualHFT, TwitchDownloader, GeekDesk, ILSpy, QuickLook, v2rayN, Bloxstrap | unchanged, or one site either way |

The maintainer's own apps: Kindling 222 → 225 pairs, `disabledExempt` 6 → 37, **still 0 fail**; QuillNest
949 → 951 pairs, `deadForeground` 4 → 2 (fewer phantom states to count), fail unchanged; Cornea unchanged.

### Interfaces

No change to the nine frozen faces beyond the two additions the freeze allows in a minor: the open set of
unresolved reasons gains `template-painted`, and `Baseline.KeyVersion` goes to 2. The freeze covers the
baseline file's *format*, not the spelling of its keys — see the 1.0.0 declaration. Anonymous statistics send
`other` for the new reason until the collector's protocol lists it.

## 1.5.0 — 2026-11-16

### Upgrading（這一版有三個改動會動到計數，是 minor 不是 patch）
- **In short:** three audit-semantics improvements — implicit styles are resolved everywhere, a style's own
  `<Style.Resources>` is read, and three theme libraries' built-in colours ship with the tool. No finding is
  lost or changed anywhere we measured (the maintainer's apps and **seventeen** public projects),
  **baseline keys are unchanged** (`keyVersion` stays 1, `schemaVersion` stays 6), and no existing field moves. What does move: more pairs are graded, so a real
  problem that used to be invisible can now turn your build red — on the maintainer's own Kindling that is
  exactly what happened (one `fail`, see below). Projects whose palette is built at runtime may see
  **coverage drop** (Playnite 18.6% → 9.2%): the extra pairs are real, we just can't resolve their colours,
  and that is what the coverage number is for. If you gate on `--min-coverage`, check that first.
  *簡單說：三個稽核語意的改進（隱含樣式每個元素都解析、Style 自己的 Resources 讀得到、三個主題函式庫的
  內建色票內嵌）。沒有任何 finding 消失或改變、baseline 的鍵不動（keyVersion 仍是 1）。
  但配對變多，原本看不見的真問題會讓 build 變紅（維護者自己的 Kindling 就多出一筆 fail）；
  色盤在執行期才組出來的專案覆蓋率可能下降 —— 多出來的配對是真的，只是顏色解不出來，
  那正是覆蓋率這個數字的用途。有用 --min-coverage 把關的請先確認。*

- **Implicit styles are resolved for every element, not just the document root's background.**
  A `<Style TargetType="X">` with no `x:Key` applies to every `X` in scope, and WPF lets its setters
  **beat inherited values** — so this was never a cosmetic gap. Measured on the maintainer's Kindling:
  `AccentBtn` sets `Foreground="White"` on the button, but the project's own implicit `TextBlock` style
  overrides that for the label, which is really `Fg0` — **2.49:1 on the purple button in the light theme**,
  while the tool used to report 21:1 ✓ against an ancestor background. A false pass is the one failure mode
  this tool exists to prevent.
  The scope rules follow WPF rather than "same file": a style in a nested `<X.Resources>` applies only inside
  that element's subtree (an implicit `TextBlock` style inside one `ContentPresenter.Resources` must not
  repaint the rest of the file), the innermost scope wins, an element with its own `Style` takes no implicit
  style at all, and a style assigned to a property (`ItemContainerStyle`, `DataGridTextColumn.ElementStyle`,
  an inline `<X.Style>`) is not an implicit style even though it has no key.
  Where it still says nothing rather than guessing: **trigger states** of an implicit style (grading those
  would change every affected finding's `element` label, i.e. every baseline key — that belongs in one
  coordinated release), a **templated control** whose template paints the background somewhere we can't see
  (`<hc:Shield Color="#1182c3"/>`: the white label is on the blue badge, not on the ancestor), and a type with
  **several competing global implicit styles** (which one wins depends on merge order at runtime — unknowable).
  Measured, 1.4.3 → this release: graded pairs +12% to +59% (Kindling 169 → 222, QuillNest 895 → 949,
  ScreenToGif 498 → 620, wpfui 59 → 94, HandyControl 492 → 545, MaterialDesignInXamlToolkit 293 → 386);
  `fail` moves only where it should (Kindling 0 → 1 real, MaterialDesignInXamlToolkit 73 → 112 — mostly flat
  buttons whose light-blue label sits on a white card, 2.63:1 — Flow.Launcher 3 → 4); MahApps.Metro,
  ScreenToGif, wpfui, WinUI Gallery, Playnite, ILSpy and QuillNest keep exactly the same `fail` and `warn`.
  *隱含樣式現在套到每個元素（之前只補檔案根元素的底）。作用範圍照 WPF 走：巢狀 Resources 只管那個子樹、
  最內層優先、元素有自己的 Style 就不套、指派給屬性的樣式不算隱含樣式。觸發態、模板畫底看不到的控制項、
  以及同型別有多個互相競爭的全域隱含樣式，一律不評也不猜。*

- **Three theme libraries' built-in colours ship with the tool** — WPF-UI, MaterialDesignInXamlToolkit and
  HandyControl (`WpfUiTheme.json` 310 brushes, `MaterialDesignTheme.json` 155 (including the legacy key names), 
  `HandyControlTheme.json` 27 plus 34 colours; each read from that library's own theme files at a pinned commit, all MIT, see
  `THIRD-PARTY-NOTICES.md`). Applied only to projects that reference that library, as the lowest layer.
  **MahApps.Metro deliberately has no table, and that is not an omission:** its theme files are generated at
  build time (`Theme.Template.xaml` and `Theme.Base.Template.xaml`, 1077 keys and 112 `{{placeholders}}`),
  so there is no file in its repository with real colours in it, and the values also depend on which accent
  the app merged (`Light.Blue`, `Light.Red`…). Filling that in would be guessing; MahApps users get the
  `rootBackground` hint instead, which is measured at 9.4% → 83.5% coverage on a real MahApps app.
  *A `v2rayN`-shaped project — one that defines no palette at all — used to get a self-contradicting palette
  line ("no palette found … ; + 124 brushes"); it now says that the whole palette is the library's defaults,
  and `paletteDegraded` stays true because the project's own palette is still unknown.*

  **Measured on real consumers** (three were added to the corpus for exactly this — VisualHFT, TwitchDownloader
  and GeekDesk — because the libraries' own repositories define their keys and so can't show the tables' effect):
  - WPF-UI: Bloxstrap's unresolvable keys 111 → 37, and with `rootBackground` as the hint now suggests,
    0 graded pairs → 55 at 46.2%. QuickLook 49 → 7.
  - MaterialDesign: VisualHFT **33 → 83 graded pairs, coverage 17.7% → 44.6%, unknown keys 50 → 0, and
    44 real failures surfaced** — hard-coded `White` / `LightGray` text on `MaterialDesignPaper`, which is
    #323232 in the dark theme but #F1F1F1 in the light one (1.13:1 and 1.33:1). That only worked once the
    **legacy key names** (`MaterialDesignPaper`, `MaterialDesignBody` — the names before the v5 rename) were
    included: 49 of VisualHFT's 50 unresolvable keys were `MaterialDesignPaper`, so without them the table
    was nearly useless to real apps.
  - HandyControl: TwitchDownloader defines its own keys and GeekDesk barely uses static ones, so neither showed
    anything — the evidence came from **MaaAssistantArknights** (87 XAML files), which uses HandyControl *and*
    MaterialDesign at once: **80 → 101 graded pairs, coverage 22.1% → 28.1%, unresolvable keys 48 → 13.**

  **That same project found a real bug in this feature**, which is why it is now in the corpus: the palette fill
  and the coverage hint each detected the library independently and picked a *different* one — the palette was
  filled with MaterialDesign's 155 brushes while the hint said "you are using HandyControl". Both now read one
  source (`PaletteDetection.Libraries`), the hint names every library the project references, and when two
  libraries are in play only the keys they **agree** on are filled: a key just one of them defines has no
  ambiguity, but a name they both define with different values is decided by merge order at runtime, so the tool
  leaves it unresolved rather than picking one. A report that fills from one library while naming another is the
  same failure as a contradicting palette line — it reads as fact and half of it is made up.
  Each table is applied only when the project actually references that library, as the lowest layer: a key the
  project defines itself always wins, and a key it defines but the tool can't read is not filled in either.
  Keys that follow the user's accent colour stay unresolved — those are decided at runtime and this tool does
  not guess — and high-contrast themes are not included. Projects that use none of them are untouched: these
  key names overlap each other's and WinUI's heavily but the values differ, so one table is never used for
  another's projects (WinUI Gallery, each library's own repo, MahApps: not one number moves). The known cost is
  version drift — the installed package may not be the pinned commit — so the palette line in the report names
  the commit the values came from.

- **The coverage hint now names the theme library you actually use, and the key you actually have.**
  An app built on MahApps.Metro, MaterialDesignInXamlToolkit, WPF-UI or HandyControl can't be audited
  out of the box: the implicit style that paints its windows lives inside the NuGet package, compiled
  into the assembly, so nothing up the tree declares a background and coverage collapses (measured,
  zero-config: NETworkManager 9.4%, QuickLook 1.8%, Bloxstrap and v2rayN 0%). The escape hatch —
  `rootBackground` in `xamlcontrast.config.json` — has always existed, and it is dramatic:
  **NETworkManager goes from 135 graded pairs at 9.4% to 1161 at 83.5% with one line.**
  The hint used to print a MahApps key as the example to everybody, so a WPF-UI or HandyControl user who
  followed it got `exit 2` (a `rootBackground` key the palette doesn't have is a usage error). It now
  detects which library the project merges (pack URI, or `<BundledTheme/>` / `<ControlsDictionary/>` /
  `<ThemesDictionary/>`), names it, and checks whether your own theme files declare one of that library's
  background keys: if they do, it prints that exact line of config; if they don't, it says so and asks for
  a literal colour instead, once per theme. Same lesson as 1.4.2's `ThemeMode` fix, one layer up —
  **a hint pointing the wrong way is worse than no hint**, because people conclude they already tried it.
  Nothing else moves: no counter, no finding, no JSON field (the library name, like `ThemeMode`, never
  reaches `report.json`). The library names and keys are constants in this repo, read from each library's
  own source at the commits pinned in `baselines/corpus/corpus.txt`, so no scanned content is echoed.
  *覆蓋率提示現在會指名你用的那個主題函式庫，並確認「你自己的主題檔裡真的有那個鍵」才叫你去設它 ——
  沒有就改口要你給色碼。原本一律印 MahApps 的鍵，用別的函式庫的人照做會得到 exit 2。
  實測：NETworkManager 加一行 rootBackground，135 組 9.4% → 1161 組 83.5%。*

- **A style's own resources (`<Style.Resources>`) are resolved for the content of the elements that use it.**
  This is WPF's standard answer to "a global implicit `TextBlock` style overrides my button's foreground":
  you override it back inside that style's scope. The tool couldn't see it — its implicit-style scope is a line
  range in a file, while this one is "wherever this style is applied", which crosses files.
  **The gap was found by the tool's own output.** The fix it prompted in a maintainer app (see the implicit-style
  entry) was written exactly this way, and the audit still reported the failure, so that project had to declare the
  colour a second time on the element itself. *A gate that can't read the correct fix is a gate that pushes people
  into writing redundant code* — once this landed, that second declaration was removed again and the project still
  reports `exit 0`.
  Scope follows WPF's lookup direction: a style-scoped style beats the file's and the global one (it is nearer the
  element), it reaches the content but not the styled element itself, and it is inherited through `BasedOn` with the
  derived style's own declaration winning. Measured across 13 public projects: **nothing changes** except
  MaterialDesignInXamlToolkit's unresolved going 2370 → 2372 — two text elements in `Typography.xaml` that the tool
  now *sees* (their foreground comes from a style-scoped style) but whose background it still can't resolve.
  *Style 自己的 `<Style.Resources>` 現在對「用了這個 Style 的元素的內容」生效 —— 那是 WPF 修
  「全域隱含樣式蓋掉按鈕字色」的標準手法。這個洞是工具自己的輸出逼出來的：它看不懂正確的修法，
  等於在逼人寫多餘的程式碼。十三個公開專案只有兩筆 unresolved 變動（看見了、但底色還是解不出來）。*

- **`VisualStateManager` state colours are counted and listed** — `summary.stateColors` and the new
  `stateColorSites` array in `report.json`, a line in the console, Markdown and HTML reports. This was the
  last blind spot with **no counter at all**: state storyboards (`ColorAnimation`, brush key frames) and
  WinUI's `<VisualState.Setters>` paint at runtime, so they are still not graded — but a report that doesn't
  mention them at all reads as "nothing here". Measured: WinUI Gallery 44 sites (41 animations, 3 setters),
  wpfui 18, HandyControl 15, Playnite 8, Flow.Launcher 2, ScreenToGif 1, and **0 in all four maintainer apps** —
  the shape of blind spot that only an outside project can show you.
  It deliberately **does not** enter `pairs`, `unresolved` or `coverage` (that would push every VSM project's
  coverage down and some builds red while adding no information), and `Opacity` animations are not counted
  (focus/shadow fades would bury the signal).
  *VisualStateManager 的狀態顏色有計數器與逐筆位置了（summary.stateColors、stateColorSites）。照舊不評 ——
  只是不再靜默。刻意不進 pairs／unresolved／覆蓋率。*

- **發版流程**(none):GitHub Release 的內容改成在**推上 nuget.org 之前**就抽好,
  抽不到就直接擋下。原本抽取放在最後一步「Create GitHub Release」,抽不到會安靜退回
  一句 `See CHANGELOG.md.` —— 而那一步跑到的時候套件已經不可逆地發出去了,在那裡失敗
  救不回任何東西。現在抽取搬進最前面那個「CHANGELOG 頂端必須等於 tag」的守門:
  唯一真的會中的情況(標題寫了但底下沒有內容)會在什麼都還沒發出去的時候被擋住,
  此時刪 tag 重來還救得回來。抽出來的內容存進 `$RUNNER_TEMP`,發的時候用 `--notes-file`
  讀,全程只抽一次,兩邊不會漂開。

- **守門（none）：公開語料回歸變成腳本，不再是「改完記得手動跑一輪」。**
  `scripts/verify-corpus.ps1` + `baselines/corpus/`：十三個公開專案各**釘住一個 commit**
  （2026-08-10 那輪實查的八個 WPF ＋ WinUI Gallery，再加四個「從 NuGet 裝主題庫、主題檔不在自己 repo 裡」
  的應用程式 —— NETworkManager、QuickLook、v2rayN、Bloxstrap。那一類原本一個樣本都沒有，
  而它正是覆蓋率會崩到個位數、使用者撞上 exit 3 的場景：實測覆蓋率 9.4%／1.8%／0%／0%）、sparse checkout 只取 `*.xaml`，摘要凍住每一筆
  finding 與 unresolved 的位置（純文字、一行一筆，`git diff` 直接看得出哪一筆動了）。
  語料釘死 + 摘要凍結 = 紅燈只有一個可能：工具自己變了。
  1.4 那輪比對做完之後，結果只留在這份 CHANGELOG 的散文裡，下一次改規則沒有任何東西會紅 ——
  這一版的隱含樣式改動就是靠它抓到三個假警報來源（巢狀 Resources 外洩、行內樣式被當成隱含樣式、
  模板畫底看不到時配到祖先）。只有維護者本機跑（要網路與約 52 MB 的 clone），不進 CI。
- **守門（none）：快照回歸從四個專案縮成三個。** 第四格（CelFlow，2026-08-28 改名 ZeroCel）
  的受測專案已經不在維護者的機器上（整個磁碟都找不到），所以那一格與 `baselines/celflow.json`
  一起移除。理由不是「紅燈很煩」，是**永遠紅的守門員等於沒有守門員**：它每次都紅、每次原因都一樣，
  真正的回歸就藏在那行紅字旁邊沒人看（它從 2026-08-26 就是紅的）。快照留在 git 歷史裡；
  那個專案回來的話加回清單、重新凍一份 —— 1.5 的稽核語意跟當年那份快照已經不同。
- **守門（none）：自家專案的快照旁邊記下「這份是對什麼凍的」。**
  `verify-baselines.ps1 -Update` 會寫一份對象指紋（`baselines/<name>.project.txt`：專案路徑、git commit、
  每個稽核輸入檔的 SHA-256 前 16 碼），驗收時重算再比。這支腳本有個結構性弱點 —— 受測的專案活在
  repo 外面、會自己演化，所以紅燈分不出「工具行為變了」還是「被稽核的 App 改了」。實際發生過：
  `celflow.json` 從 2026-08-26 就是紅的，原因是那個 App 自己改了四個 XAML 檔，中間紅了兩個月。
  現在腳本自己說得出「對象沒變 → 差異來自工具」或「對象也變了 → 這些檔案動過」。
  另有 `-UpdateFingerprint`：只補指紋、不動快照，而且**只在數字一致時才寫** ——
  數字不一致時補指紋等於把「對著舊版 App 凍的數字」蓋章成「對著新版驗過」，正是這份指紋要防的謊。

## 1.4.3 — 2026-11-13

**A security fix to 1.4.2's new coverage hint.** Nothing else changed; no finding moves.

### Fixed

- **The coverage hint no longer echoes the project's `ThemeMode` value.** 1.4.2 interpolated it
  straight into the message. That value comes from the **scanned project's XAML**, which is
  untrusted input, and the hint goes to stdout — in CI, that is the build log, where a value
  containing a line break can forge GitHub Actions workflow commands (`::error::`, `::add-mask::`
  and friends). This tool is used to scan other people's projects and code arriving by pull
  request, so that input really is attacker-controlled.

  The hint now names only the values WPF actually supports (`System`, `Light`, `Dark`, `None`)
  and otherwise says "a ThemeMode" without repeating the string — what you need to know is *that*
  you use `ThemeMode`, not what the attribute happened to contain. `ConsoleSafe` is applied on top.

  Only the console hint was affected: `ThemeMode` never reached `report.json`, the HTML report,
  the SARIF output or the PR comment.

## 1.4.2 — 2026-11-13

**Two fixes to what the tool says and writes, none to what it measures.** No interface change;
`report.json` `schemaVersion` and the baseline `keyVersion` are unchanged, and no finding moves.

### Fixed

- **The coverage hint no longer sends WPF's own themed projects looking for a key that does not
  exist.** When a project declares `ThemeMode` on its `Application` or `Window` (the built-in
  Fluent theme, .NET 9+), the brushes that paint its windows live in the framework, not in the
  repository — so the old advice ("declare your window background key from your own theme files")
  named something the project cannot have. The hint now detects `ThemeMode`, says so, and tells
  you to give `rootBackground` a literal colour and run once per theme. It closes with the part
  that matters: inheriting a framework theme is a reasonable choice, it just is not evidence.
  A maintainer project hit exactly this: 5 XAML files, 0 pairs, `exit 3`, and the tool pointed at
  a MahApps key.

- **`--stats-preview` no longer prints the value of your environment variable.** When
  `CORNHSU_SHARE_STATS` or `XAMLCONTRAST_SHARE_STATS` held something other than `1`/`true`/`yes`/`on`,
  the reason embedded that value — and on CI, stderr is the public build log. The reason is now
  `… is set to something other than 1, true, yes or on`, which is just as useful for fixing your
  own configuration. (Parity has always done it this way.)

### Changed

- **The job-summary line is written only when asked.** The tool used to append it whenever
  `GITHUB_STEP_SUMMARY` existed, i.e. in *any* GitHub Actions job — so people calling
  `xamlcontrast` directly in their own workflow got a paragraph about anonymous statistics they
  never asked for. It now requires `XAMLCONTRAST_STATS_JOB_SUMMARY=true`, which **this action
  sets**, so action users see no change. An empty `GITHUB_STEP_SUMMARY` is now treated as unset.

## 1.4.1 — 2026-11-13

**One fix: the scan no longer walks dot-directories.** No interface change; `report.json`
`schemaVersion` and the baseline `keyVersion` are unchanged.

### Fixed

- **Directories whose name starts with `.` are excluded from the scan** (affects every version
  since 1.0.0). `PaletteDetector` only skipped `bin` and `obj`, so a repository that keeps git
  worktrees under `.claude/worktrees/` — or any XAML under `.git/` — had **every file in those
  copies audited a second time**. The symptom is nasty because it is not wrong, only doubled:
  finding counts and baselines grow, and by how much depends on how many worktrees happen to
  exist on that machine, so the same commit gives a different snapshot on a developer's box
  than in CI. Only directory segments are tested, so a dot-prefixed **file name** such as
  `.editorconfig` is unaffected.

  **Measured effect: none, on a normal layout.** None of the maintainer projects keeps XAML
  under a dot-directory, and re-freezing their baselines moved no counter and no exit code
  that this fix is responsible for; that is why it ships as a patch rather than a minor. If
  your repository does have XAML under one, expect those findings to disappear — read the diff
  before you re-freeze your baseline.

### Internal

- The maintainer baselines were re-frozen. Two of the three were written before 1.3.0 and 1.4.0
  and were missing the fields those versions added (`failOnNewUnresolved`, `converterPairs`,
  `uiComponentPairs`, `baseline` on unresolved entries) — the comparison only reads the summary
  counters, the failing `file:line` and the exit code, so the stale format had gone unnoticed.
  Their counters did not move. The third project's snapshot does change (two failures and one
  warning are gone), but that is an accessibility fix made in **that application's** XAML, not
  a change in this tool.
- `scripts/verify-baselines.ps1` still names a fourth project, `celflow`, at a path that no
  longer exists on the maintainer's machine, so that slot has not been compared for some time.
  Left as-is pending a decision on where that project went; the script reports it in red and
  carries on with the rest.

## 1.4.0 — 2026-11-10

### Upgrading
- **In short:** the four maintainer projects give exactly the same snapshot, and no earlier finding is lost or changed in
  the eight public WPF projects or WinUI Gallery. Counts move only where the tool now reads more: `x:Static` colours,
  WinUI theme resources, resource aliases and colour keys inside brushes (details below). The two new features —
  `--msbuild` and `nonText.uiComponents` — change nothing unless you turn them on.
  *簡單說：四個驗證專案快照完全不變，八個公開 WPF 專案與 WinUI Gallery 原本的 finding 一筆都沒少、沒變；
  計數只在工具多讀懂的地方變動。兩個新功能不打開就沒有任何影響。*

- **`{x:Static Colors.Red}` and `{x:Static Brushes.Red}` are read as the named colour they are.** They used to be
  `bound-or-gradient` unresolved sites ("only knowable at runtime"). A project that uses them gets more graded pairs
  and higher coverage, and a pair that is really below AA now shows up as a `fail` / `warn` instead of hiding in
  `unresolved` — with `--baseline` that is a new finding. Nothing else moves: the four maintainer projects give
  exactly the same snapshot. Baseline keys are unchanged (`keyVersion` stays 1).
  *{x:Static Colors.X} 與 {x:Static Brushes.X} 現在讀成對應的具名色;之前是 bound-or-gradient 的未解析。
  用到它們的專案配對變多、覆蓋率變高,真的低於 AA 的會以 fail／warn 出現。四個驗證專案的快照完全不變。*

- **WinUI / UWP: `{ThemeResource Key}` and `<ResourceDictionary.ThemeDictionaries>` are read.** `{ThemeResource Key}`
  used to be `bound-or-gradient`; it is now looked up like `{DynamicResource Key}` — a key the project defines is
  graded, and one it doesn't (WinUI's own `TextFillColorPrimaryBrush`…) becomes `unknown-palette-key`. If you use
  `--fail-on-new-unresolved`, those sites move from one reason to the other, so rewrite the baseline once with
  `--write-baseline`. A file whose `ThemeDictionaries` hold both themes used to be read as one dictionary with
  conflicting keys (only one theme was graded, the other column was made up); it is now a dark/light pair.
  WPF projects are not affected: the four maintainer projects give exactly the same snapshot.
  *WinUI／UWP：讀得懂 {ThemeResource} 與 ThemeDictionaries。用 --fail-on-new-unresolved 的 WinUI 專案請重寫一次 baseline。*
- **WinUI / UWP projects get WinUI's default Fluent theme colours** for theme resources they don't define themselves
  (only projects that use `{ThemeResource`). Expect more graded pairs and, because the palette now has real dark and
  light values, findings on hard-coded colours may change their `symmetry` from `single-theme` to `both-low` (same ratios).
  Keys that follow the user's accent colour stay `bound-or-gradient`.
- **Resource aliases and colour keys inside brushes are followed** (WPF and WinUI). `<StaticResource x:Key="A" ResourceKey="B"/>`
  and `<SolidColorBrush Color="{DynamicResource SomeColor}"/>` used to be `unknown-palette-key`; libraries such as
  MaterialDesignInXamlToolkit define most of their theme this way. Expect more graded pairs — and real fails that
  were hiding behind `unknown-palette-key` (MaterialDesign's own demo: the toolbar item colour on a card is 1.55:1 in
  the dark theme). With `--baseline` those are new findings; with `--fail-on-new-unresolved` rewrite the baseline once.

### Added
- **Non-text contrast for input controls** (opt-in: `{ "nonText": { "uiComponents": true } }`, WCAG 1.4.11, 3:1). The border
  or fill of a `TextBox`, `PasswordBox`, `ComboBox`, `CheckBox`, `RadioButton`, `DatePicker`, `NumberBox` or `AutoSuggestBox`
  (by name suffix) is graded against what surrounds it, whichever contrasts more; the control's own style is read, or its
  type's implicit style. Each state of that style is graded (checked, selected; `focus` for `IsFocused` /
  `IsKeyboardFocused` / `IsKeyboardFocusWithin`), except hover and pressed, which WCAG doesn't require to be visible, and
  disabled, which is exempt (`disabledExempt`). A `FocusVisualStyle` rectangle is graded against the control's fill, or
  the surroundings when drawn outside it. New JSON fields `findings[].component` (`border` / `fill` / `focus-visual`, null
  for text) and `summary.uiComponentPairs`; `schemaVersion` and `keyVersion` are unchanged, and the new pairs' keys can't
  collide with text keys. Off by default: grading a new kind of pair widens the audit's scope (interface freeze, ninth
  surface). Run with it on against the four maintainer apps, the eight public WPF projects and WinUI Gallery: **no text
  finding changes**; new pairs below 3:1 are base-state borders, e.g. Kindling's `#3A3A3A` on `#1A1A1A` (1.53:1) and
  HandyControl's light theme (1.32:1). WinUI's `VisualStateManager` states are not read, so Gallery gets none.
- `--msbuild`: every pair below AA is also printed as an MSBuild diagnostic (`path(line,1): error XC0001: …`), so the
  CLI run from a `.csproj` target puts them in Visual Studio's Error List. `XC0001` error = blocked by the gate (with
  `--baseline`, only new or worse pairs); `XC0002` warning = below AA but not blocked (`--fail-on fail` warns, known
  debt, `--write-baseline`); `XC0003` error = untrustworthy result (exit 3). The README has the `.csproj` snippet;
  checked with a real `dotnet build` of the offline demo: three `XC0001` errors with their file and line, build failed.
- `{ThemeResource Key}` resolves through the palette like `{DynamicResource Key}` — in element attributes, styles
  (`Style="{ThemeResource …}"`), palette dictionaries and icon-font lookups. About 134,000 public XAML files on GitHub
  use `{ThemeResource` (code search, 2026-11-10).
- `<ResourceDictionary.ThemeDictionaries>` in a dictionary or `App.xaml` is split by `x:Key`: `Dark` (or `Default`)
  is the dark theme, `Light` (or `Default`) the light theme, `HighContrast…` is not graded. About 13,000 public XAML
  files have one. A page's own `ThemeDictionaries` (in its local resources) are split the same way and stay local to
  that page; a key only one theme defines there is unresolved in the other theme, never borrowed from it.
  Run against Microsoft's WinUI Gallery (196 XAML files): the palette is now read as a dark/light pair instead of a
  single theme, `bound-or-gradient` drops from 189 to 17 and those sites now name the key they need; most of them
  (172 sites, 34 keys such as `TextFillColorSecondaryBrush`) are WinUI's built-in Fluent theme resources, which a
  project doesn't define — so graded pairs only go from 48 to 49. The other 48 findings are unchanged.
- Resource aliases — `<StaticResource x:Key="A" ResourceKey="B"/>`, and the `DynamicResource` / `ThemeResource` elements —
  in dictionaries (per theme, `ThemeDictionaries` included) and in a page's own resources. Followed through chains and
  after WinUI's defaults are filled in; an alias whose target isn't found is `unknown-palette-key` naming the target.
- A colour key inside a brush (`<SolidColorBrush Color="{DynamicResource FgColor}"/>`) resolves through the dictionaries'
  `Color` definitions, dark and light separately (a single-theme view sees only its own theme's colours).
- Checked against the eight public WPF projects of the 2026-08-10 field check (MahApps.Metro, ScreenToGif, Playnite,
  Flow.Launcher, HandyControl, MaterialDesignInXamlToolkit, wpfui, ILSpy — 2,065 XAML files, 2026-11-10 heads) and
  WinUI Gallery, 1.3.0 against this release: **no earlier finding is lost or changes**. `x:Static` and the WinUI support
  change nothing in the WPF projects; aliases and colour keys add graded pairs — MaterialDesignInXamlToolkit 162 → 293
  (`unknown-palette-key` 355 → 21), wpfui 50 → 59, WinUI Gallery 48 → 111. The four maintainer projects are unchanged.
- WinUI's default theme resources (`WinUiTheme.json`, embedded): 557 brushes and 135 colours with their dark and light
  default values, from `Common_themeresources_any.xaml` and `generic.xaml` in microsoft/microsoft-ui-xaml (MIT —
  `THIRD-PARTY-NOTICES.md`, now packed with the tool). Filled in as the lowest layer for projects that use
  `{ThemeResource`; the project's own definition (and a project key it can't read) always wins; 34 accent-derived keys
  are runtime-only. WinUI Gallery: graded pairs 49 → 59, `unknown-palette-key` 172 → 90; every earlier finding keeps
  its ratio and category.
- `{x:Static Colors.X}` / `{x:Static Brushes.X}` (with an xmlns prefix or `Member=` too) resolve to the WPF named
  colour, in element attributes, styles and palette dictionaries (`<SolidColorBrush Color="{x:Static Colors.Navy}"/>`).
  `Brushes.Transparent` is transparent. Evidence: about 430 public XAML files on GitHub use `x:Static Brushes.` and about
  140 use `x:Static Colors.` (code search, 2026-11-10).

### Not changed, on purpose
- `{x:Static SystemColors.…}` (about 40,000 public XAML files) stays `bound-or-gradient`: the colour follows the operating
  system's theme and high-contrast setting, so it is not knowable from the source. A static member of your own class
  (`{x:Static local:Theme.Accent}`) needs the C# and stays unresolved too. Same reason as before, so the `unresolved`
  keys in a baseline do not change.

## 1.3.0 — 2026-11-09

### Upgrading
- **Nothing changes unless you turn the new check on.** Exit codes, console lines and the baseline
  verdicts for `fail` / `warn` are what 1.2 gives. Two visible differences: a baseline written by
  `--write-baseline` now has an `unresolved` section (1.2.x and older ignore it, so a file written by
  1.3 still works with them), and `--baseline` prints one more line,
  `baseline: unresolved known N, resolved N, new N (not gated)`, when the file has that section.
- To use the new check with a baseline written before 1.3, regenerate it once with `--write-baseline`
  on a passing build — turning the check on with an old file is refused (exit 2) rather than
  reporting every unresolved pair as new.

### Added
- **The baseline ratchet can also guard the pairs the tool can't see.** An unresolved pair (a
  `{Binding}` colour, a gradient, a key missing from the palette…) is never graded, so the ratchet
  never compared it: turning a known failure into `Foreground="{Binding …}"` read as paid-off debt,
  and a new binding passed in silence unless overall coverage fell below `--min-coverage`. The
  baseline now records the unresolved pairs too — keyed by file, reason and value, with a count and no
  line numbers, like the existing entries — and **`--fail-on-new-unresolved`** (config
  **`failOnNewUnresolved`**, the way to turn it on in the GitHub Action) fails the run (exit 1) when
  a key is new or has more sites than recorded. The console names each new site as `file:line`, and
  every site of a key that grew (the key has no line number, so it can't tell which one is new).
  The tool still doesn't guess these colours; it only stops the blind spots from growing unnoticed.
  Off by default — changing a default waits for 2.0.
  - The flag needs `--baseline` (exit 2 without it). Set in the config without `--baseline`, it has no
    effect and stderr says so — the same config also serves `--write-baseline` and plain runs.
  - The three trust checks still come first: a run whose coverage falls below the floor is exit 3,
    not "N new unresolved".
  - **JSON** (schemaVersion stays 6): `summary.failOnNewUnresolved` (the setting in effect) and
    `unresolvedSites[].baseline` (`known` / `new` / `worsened` against a baseline that records
    unresolved pairs, whether or not the check is on; `null` otherwise). `docs/report.schema.json`
    lists both.

## 1.2.1 — 2026-11-06

- **Security: strings from the repo can no longer write Markdown in the PR comment.** The four warnings
  outside the findings table (palette detection degraded, config layout name, parse failure, invalid
  ignore comment) put file paths, XML parser messages and config names into the report as plain text, so
  `[text](url)`, `![image](url)`, `@someone` and `www.` links in a file or layout name took effect in the
  comment the Action posts by default. Anyone who can change those in a pull request could add a fake
  link, an external image or a notification; no code runs and no token is reachable. They are now code
  spans, like the findings table already was. Rendered through GitHub before and after: 5 links, 2 images
  and 2 mentions became 0. The HTML report was not affected. Console, JSON, SARIF and exit codes are unchanged.
  Visible change: those four warnings show their text as code.

## 1.2.0 — 2026-11-02

### Upgrading
- **Counts can move if your palette comes from separate dark and light XAML dictionaries and a style is
  defined in only one of them.** An element whose `Style="{StaticResource K}"` is found in one theme
  only was already unresolved in the other theme; it is now counted as the new reason
  **`unknown-style-key`** instead of `unknown-palette-key`, and `K` is no longer listed in
  `summary.unknownKeys` (those are palette keys: dead references, typos, missed palette files). The same
  shape through `BasedOn` — an inline style, or a shared style, based on a style that only one theme
  defines — used to be graded in the other theme anyway: the chain lost its base, so the text was paired
  with whatever background was behind the element, a combination that doesn't exist in that theme. That
  theme's pairs are now `unknown-style-key` too, so `pairs` and coverage can go down and a `fail` or
  `warn` that was never real disappears. If such a pair is in your baseline, `--baseline` counts it as
  paid off; rewrite the baseline with `--write-baseline` to drop it. Baseline keys are unchanged
  (`keyVersion` stays 1). A base that no theme defines (a library style such as
  `MahApps.Styles.Button`) is skipped as before.
- **Icons drawn in an icon font are graded at 3:1 instead of 4.5:1, so counts move.** A `TextBlock`,
  `Run`, `Button` (or any text element) whose font is a recognised icon font is a graphic, not text:
  WCAG 1.4.11 asks 3:1 of it. Its finding now has `isText: false`, `isLargeText: false` and
  `threshold: 3`; the console tags it `non-text`. An icon between 3:1 and 4.5:1 moves from `warn` (or
  `fail` below 3.01:1) to `ok`; one between 2.01:1 and 3:1 is now `warn` instead of `fail`. Icons are
  **not** made `decorative` — an icon below 3:1 is still reported. If such an icon is in your
  baseline, `--baseline` may count it as paid off. Baseline keys are unchanged (`keyVersion` stays 1).
  The font is read from the element (`FontFamily`, or `TextElement.FontFamily` and the like), its
  style's `FontFamily` setter, or its parent (a `Run` in a `TextBlock`, a `TextBlock` in a `Button`);
  a template's content does not inherit from where the template is defined. Recognised: Segoe MDL2
  Assets, Segoe Fluent Icons, Segoe UI Symbol, Material Icons\*, Material Symbols\*, Font Awesome\* and
  FontAwesome\*, written as the name, `/Fonts/#Name`, `pack://…#Name`, or a `{StaticResource}` /
  `{DynamicResource}` to a `<FontFamily x:Key>` resource. Every font in a fallback list has to be an
  icon font; anything the tool can't read stays text at 4.5:1.
- Nothing changes unless you turn on the new `converters.constantBrushes`. If you do, pairs whose
  colour went through a value converter with fixed colours move from `unresolved` (`bound-or-gradient`)
  to graded pairs — one per colour — so `pairs`, coverage and possibly `fail` / `warn` go up. A baseline
  written before you turned it on lists none of them, so `--baseline` reports any that are below the
  gate as NEW; run `--write-baseline` again after turning it on if you want to take them as known debt.
  Baseline keys of everything else are unchanged (`keyVersion` stays 1).

### Added
- **Anonymous usage statistics send three more counts** (the collector accepts them from 1.2):
  `data.symmetry` — `fail` and `warn` pairs by symmetry, `{ "bothLow", "darkFails", "lightFails",
  "singleTheme" }`, always all four, adding up to `fail` + `warn`; `data.suppressedBy` — pairs
  suppressed by `xamlcontrast-ignore`, by the first word of the reason: `icon`, `state-only`,
  `watermark`, `decorative`, or `other` for anything else (only keys above 0; `{}` when nothing was
  suppressed; adding up to `summary.suppressed`); `data.disabledExempt` — `summary.disabledExempt`.
  The reason text itself is never sent, and nothing else is added. `--stats-preview` shows the new
  fields. `data.unresolvedBy` sends `unknown-style-key` under its own name.
- **Suppression reasons can start with a keyword** — `icon`, `state-only`, `watermark` or `decorative`
  (`<!-- xamlcontrast-ignore: icon play button -->`). The first word is read up to a space or
  `,` `，` `:` `：` `;` `；` `—` `–` `(` `（`, in any case, and must match exactly; anything else is `other`.
  The comment syntax and what it suppresses are unchanged — the keyword only feeds `data.suppressedBy`.
  A suppressed pair counts under the comment that suppressed it: on a container, the container's.
- **Unresolved reason `unknown-style-key`** (the reasons are an open set; `docs/report.schema.json`
  lists it). The demo's ignore comment now starts with `watermark`.
- README *Known limitations*: trigger states are graded one at a time. A style whose `IsMouseOver`
  trigger sets the foreground and whose `IsPressed` trigger sets the background is graded as the
  pressed background with the normal foreground — what a keyboard press shows — not with the hover
  foreground that a mouse press also has. This is unchanged; a test now pins it.
- **Config `converters.constantBrushes`** (default `false`): read the project's `*.cs` for
  `IValueConverter` classes and, when **every** return path of `Convert` is a fixed brush, grade each
  of those colours once wherever a `{Binding …, Converter={StaticResource K}}` supplies a `Background`,
  `Foreground` or `Fill` — on the element, in a style setter, or for the text inside it. Recognised:
  `Brushes.X`, `new SolidColorBrush(Colors.X)`, `new SolidColorBrush(Color.FromRgb(…))` /
  `Color.FromArgb(…)` with literal numbers, and `readonly` fields or get-only properties of the
  converter holding one; conditions (`?:`, `if`/`return`, `switch` expressions) are not evaluated —
  every branch is a candidate. Anything else (a computed value, `DependencyProperty.UnsetValue`,
  `Binding.DoNothing`, `null`, a property, an object initializer, a `partial` class, two classes with
  the same name), a binding with `FallbackValue` / `TargetNullValue`, text and background both from
  converters, or a translucent layer over the converter's colour stays `bound-or-gradient`. Translucent
  and `Transparent` candidates are composited over what is behind them, and `Opacity` applies as usual.
  The colour reads `K→Field` in reports and baseline keys (`ActiveBrush→On`), so darkening it in C#
  shows as worsened, not as a new key. Off by default because reading `*.cs` for this widens the
  audit's scope (frozen surface 9: opt-in only). A `"converters": null` or a non-boolean
  `constantBrushes` is a config error (exit 2).
- **JSON: `summary.converterPairs`** — how many pairs were graded through a converter's fixed colours
  (included in `pairs`; 0 when the option is off). An addition: `schemaVersion` stays 6.
- Console: with the option on, one line with the count and the converters used, and one line per
  converter that is not fixed, naming why (it stays unresolved).

## 1.1.0 — 2026-10-28

> **⚠️ This release sends anonymous usage statistics by default.** After every audit that reaches a
> verdict (exit 0, 1 or 3) the tool sends one request to `https://stats.cornhsu.com/v1/xamlcontrast` with
> counts and ratio ranges only — no file names, paths, element or resource names, colours, report
> contents, or repository, user or machine names, and no ID unless you add one. It is used for academic
> research, and only aggregate results are published; what is sent and why: <https://stats.cornhsu.com/>, and README *Anonymous usage
> statistics*. **To turn it off**, any one of: `DO_NOT_TRACK=1`, `XAMLCONTRAST_SHARE_STATS=false` (or
> `CORNHSU_SHARE_STATS=false`), `"stats": { "share": false }` in `xamlcontrast.config.json`, or
> `share-stats: false` in the Action. `--stats-preview` prints exactly what a run would send and sends
> nothing. It never changes the exit code or any output, and gives up silently after at most 3 seconds.

### Added
- **Anonymous usage statistics** (see the notice above; the protocol is shared with Parity 2.1 and the
  collector). Sent once per audit with a verdict — never for `--push`, `--help`, `--version` or any exit 2
  (usage, config or output-file error). The fields: `schema`, `tool`, `toolVersion`, `os`, `ci`,
  `projectId` (null unless set in the config) and `data` — `exitCode`, `failOn`, `paletteMode`,
  `paletteDegraded`, `files`, `pairs`, `coverage`, `counts`, `unresolvedBy` (per reason; a reason a later
  1.x adds is sent as `other`) and `ratios` (non-decorative pairs by worst ratio in six ranges: < 1.5,
  1.5–2, 2–3, 3–4.5, 4.5–7, ≥ 7). The switches are checked in order and the first that says no wins:
  `DO_NOT_TRACK` (any value but `0` / `false`), `CORNHSU_SHARE_STATS` and `XAMLCONTRAST_SHARE_STATS` (any
  non-empty value but `1` / `true` / `yes` / `on`, so a typo turns it off), the config's `stats.share`,
  and development builds (any version starting with `0.0.0-`: `0.0.0-dev` from source, CI and local test
  packages), which never send. A notice goes to stderr only: in full the first
  time on a machine (then a marker file in the user config folder, `cornhsu/xamlcontrast-stats-notice`,
  stops it), one line on every CI run, plus one line in the GitHub Actions job summary; nothing at all
  when nothing is sent. The request has a 1.5-second connect and 3-second total limit, is never retried
  or redirected, carries no User-Agent, cookies or custom headers, and any failure is ignored.
- **`--stats-preview`**: runs the audit as usual, sends nothing, and prints to stderr the exact JSON the
  run would send and whether — or why not — it would be sent. Exit code and every other output unchanged.
- **Config: `stats`** — `"share": false` turns the statistics off; `"projectId"` is an optional ID of your
  own (16–64 characters of `A-Z a-z 0-9 _ -`) that groups your project's runs. A malformed `projectId`,
  or a `share` that isn't `true` / `false`, is a config error (exit 2) that names the field. Leaving
  `share` out (or `true`) leaves the default.
- **Action input `share-stats`** (default `'true'`): `false` sets `XAMLCONTRAST_SHARE_STATS=false` for the
  tool and writes one line in the job summary. Only `true` / `false`, checked before anything is
  installed. With `true` the action sets nothing, so `DO_NOT_TRACK` or `XAMLCONTRAST_SHARE_STATS` from
  your workflow still reach the tool.
- **`--html <path>`**: a self-contained HTML report — inline CSS, no scripts, no external files, readable
  in light and dark mode. Verdict and why, every degradation warning, a summary with every
  not-evaluated counter (zeros included), one card per `fail` and `warn` pair with swatches of the text
  colour and backdrop, a sample in those colours, the ratio and threshold for each theme, the unresolved
  pairs with reason and value, and the `ok` / `decorative` pairs in collapsed sections. Everything from
  the scanned XAML is escaped and the page's Content-Security-Policy forbids scripts. A file it can't
  write is exit 2, like `--json` and `--md`. Its layout is presentation, not a frozen interface.
  The Action writes it to `$RUNNER_TEMP/xamlcontrast-report.html` and includes it in the uploaded
  report artifact.
- **JSON: `findings[].colors`** — `{ "dark": { "fg": "#RRGGBB", "bg": "#RRGGBB" } | null, "light": … }`, the
  two opaque colours each theme's ratio was computed on (text composited over the backdrop with its
  alpha and the accumulated `Opacity`, translucent backdrop layers composited). Recomputing the
  contrast from them gives exactly `ratioDark` / `ratioLight`, and a theme is `null` exactly when its ratio
  is. An addition: `schemaVersion` stays 6 and `docs/report.schema.json` describes the new field.
- **Experimental: `--push <report.json>`** uploads a report written by `--json` to a
  [Parity](https://github.com/HSU-YU-MING/cornhsu-parity) team dashboard (`Parity.Server`): one
  `POST {server}/api/runs` whose body is the file, unchanged. It never audits — combined with a project
  root or any audit flag it is a usage error (exit 2). The server comes from `--server`, else
  `XAMLCONTRAST_SERVER`; the token from `XAMLCONTRAST_TOKEN` only (deliberately no `--token` flag);
  `--commit` and `--branch` override `GITHUB_SHA` and `GITHUB_HEAD_REF` / `GITHUB_REF_NAME`. The file is
  checked before anything is sent: an XamlContrast `schemaVersion` 6 report, not a Parity `report.json`
  or a newer format. Exit codes in push mode are 0 (uploaded) and 2 (anything else), never 1 or 3. On
  GitHub Actions it appends a dashboard link to the job summary. The README's *Push to a Parity
  dashboard* shows a workflow step to run after the action; the action itself gets no new input.
  **Not covered by the 1.x freeze yet:** until the dashboard is publicly deployed, the push flags, the
  environment variables, push-mode exit codes and the server protocol may change in a minor release.
  `--push` itself changes nothing about the audit, and the report only leaves the machine when you
  push it (the audit's own request is the anonymous usage statistics above, which carry no report data).

## 1.0.0 — 2026-10-23

**1.0 freezes the public interface.** From this release on, the nine surfaces listed under
*Interface freeze* below change only in the ways the 1.x compatibility rules allow; anything else
waits for 2.0. Getting there took the breaking changes that had to happen before a freeze — every one
is listed below with what to do about it — and the release also collects every fix since 0.6.1.
There is no 0.7.0: the breaking changes ship once.

### Upgrading from 0.6.1 — what you have to do

1. **The gate is stricter by default.** Without flags, *any* pair below AA now fails the run (exit 1);
   0.6.1 failed only on pairs below the fail line (threshold × 0.67) and let the rest through as `warn`.
   To keep the 0.6.1 gate, pass `--fail-on fail`, set `"failOn": "fail"` in `xamlcontrast.config.json`,
   or `fail-on: fail` in the Action. `--fail-on` is now a real override in both directions
   (flag > config > default); in 0.6.1 it could only tighten, so `--fail-on fail` was a no-op.
2. **Exit 3 means "this result can't be trusted".** Zero pairs, a degraded palette under
   `--strict-palette`, and coverage below `--min-coverage` used to exit 1 — the same code as "found
   violations", although the fix is different (configuration, not colours). They now exit 3. A CI step
   that treats any non-zero code as failure keeps working; a script that tests for exactly `1` has to
   handle `3` as well.
3. **Regenerate your baseline** with `xamlcontrast <root> --write-baseline <path>`. 1.0 refuses a 0.x
   baseline file (exit 2, and the message says to regenerate it): a baseline now records every pair
   below AA, not only fails, and carries a `schemaVersion`. Read as-is, every existing warn would have
   come back as NEW. `--baseline` and `--write-baseline` now require a path and can't be combined.
4. **Fix config mistakes 0.6.1 ignored.** An unknown property in `xamlcontrast.config.json` (a typo
   such as `strictPallete`) is now a config error (exit 2) that names it; so is
   `thresholds.largeText` greater than `thresholds.normalText`. `$schema` is allowed.
5. **JSON consumers: move to `schemaVersion` 6** (field changes below). The shape is published as
   [`docs/report.schema.json`](docs/report.schema.json).
6. **Action users: switch to `@v1`** (a moving tag that follows the latest 1.x). With `version` left
   empty the Action installs the newest 1.x tool, never 2.0. Its `fail-on` input now defaults to empty
   — the config's `failOn`, else `warn` — and every input value is checked: `fail-on: Warn`,
   `strict-palette: True` or `sarif: yes` used to fall back to the default silently and now fail the
   job (exit 2) naming the input.
7. **Expect different numbers on the same code.** Fixes since 0.6.1 find pairs that were silently
   skipped, report problems that were hidden, and count confident-but-wrong ratios as `unresolved`
   instead — see *Changed* and *Fixed* below. Measured on the four validation projects, 0.6.1 → 1.0:

   | project | pairs | unresolved | coverage | fail | warn | exit |
   |---|---|---|---|---|---|---|
   | Kindling | 168 → 182 | 1 → 8 | 99.4% → 95.8% | 0 → 1 | 1 → 1 | 0 → 1 (a real failure now found; under the new gate its warn fails too) |
   | QuillNest | 842 → 906 | 38 → 107 | 95.7% → 89.4% | 3 → 2 | 1 → 1 | 1 → 1 (one of the three is now `unresolved`) |
   | ZeroCel | 468 → 518 | 206 → 188 | 69.4% → 73.4% | 0 → 1 | 3 → 6 | 0 → 1 (a real failure now found) |
   | Cornea | 0 → 0 | 1 → 2 | — | 0 → 0 | 0 → 0 | 1 → 3 (nothing audited, as before; now reported as untrustworthy) |

   Coverage can read lower than in 0.6.1, and a project close to `--min-coverage` (default 50%; it
   applies in `--baseline` mode too) can go from passing to exit 3 on the coverage floor alone.

### Breaking changes

| # | What changed | 0.6.1 | 1.0 | What to do |
|---|---|---|---|---|
| 1 | Default gate | fail only below threshold × 0.67 | every pair below AA (`failOn` default `warn`) | nothing, or `--fail-on fail` / `"failOn": "fail"` / `fail-on: fail` to keep 0.6.1's gate |
| 2 | `--fail-on` | could only tighten the config (`flag \|\| config`) | overrides the config both ways (flag > config > default) | nothing; `--fail-on fail` now loosens a config `warn` |
| 3 | Untrustworthy result (0 pairs, degraded palette with `--strict-palette`, coverage below the floor) | exit 1 | exit 3 | treat 3 as failure in scripts that test for exactly 1 |
| 4 | Baseline contents | fail pairs only | every pair below AA (fail + warn), sorted by file, element, fg, bg; compared against the pairs the current gate blocks | re-run `--write-baseline` |
| 5 | Baseline format | no version; missing `count`/`worst` read as 0 | `"schemaVersion": 1` required, plus `"keyVersion"` (how the keys were generated; missing = 1); a missing field, a value out of range (`count` below 1, `worst` outside 1–21), a duplicate key (0.6.1: the later one silently won), an unknown version, keys from an older `keyVersion`, or a 0.x file → exit 2 naming the problem | re-run `--write-baseline` |
| 6 | Baseline in `--fail-on warn` mode | every warn blocked, known or not | warns are in the ratchet like fails: only new or worsened ones block | nothing |
| 7 | `--baseline [path]`, `--write-baseline [path]` | path optional (default `xamlcontrast-baseline.json`; the next word was taken as the path); `--write-baseline` silently won over `--baseline` | path required, a value starting with `-` is refused; using both → exit 2 | pass the path explicitly |
| 8 | Unknown config properties | named in a warning, ignored | config error (exit 2); `$schema` allowed | fix or remove the property |
| 9 | `thresholds.largeText > normalText` | accepted | config error (exit 2) | swap the two values |
| 10 | JSON report | `schemaVersion` 5 | `schemaVersion` 6 (below) | update consumers |
| 11 | Action `fail-on` | default `fail`; only `warn` was passed on, so the config's `failOn` never applied | default empty = config's `failOn`, else `warn`; `warn` and `fail` both passed on | set `fail-on: fail` to keep 0.6.1's gate |
| 12 | Action input values | unknown values silently became the default; `root: --version` printed the version and passed without auditing | unknown values fail the job (exit 2) naming the input; a line break in `root`/`working-directory`/`version`/`baseline`/`min-coverage`, or a `root`/`baseline` starting with `-`, is refused; `root` is passed after `--` | fix the value (`./-name` for a path that starts with `-`) |
| 13 | Action `version` empty | latest stable tool, any major | latest 1.x (`--version "[1.*,2.0.0)"`; without the upper bound, `1.*` would install 2.0.0 when no stable 1.x exists) | nothing; pin `version:` for fully reproducible runs |
| 14 | Baseline keys of styles resolved per theme | `TextBlock⊕Style[Tag]/base` | `TextBlock⊕Style[Tag]@dark/base` and `…@light/…` | re-run `--write-baseline` |
| 15 | A translucent background with nothing underneath | `no-ancestor-background` | `translucent-uncomposited` | nothing; scripts counting reasons see the shift |
| 16 | `xamlcontrast-ignore` on a container | suppressed the container's elements, not the `Style` definitions in its `Resources` | covers the `Style` definitions inside it too | nothing; check that the comment means what you intended |

**JSON `schemaVersion` 6** — every field is always present: no value is `null`, an empty list `[]`,
an empty map `{}` (5 omitted some and printed others).

- Top level: `unresolved` → **`unresolvedSites`** (it shared a name with the `summary.unresolved`
  count); new **`toolVersion`** (no build metadata) and **`exitCode`** (the audit verdict 0/1/3; a later
  output-file error still exits 2). Both are `null` when the report is produced through the library.
- `summary`: new **`failOn`**, **`minCoverage`**, **`strictPalette`** (the gate in effect, after
  flag > config > default), **`paletteDegraded`** (palette detection fell back to hard-coded colours
  or couldn't tell the themes apart — what `--strict-palette` blocks; until now only readable from the
  console line) and **`invalidIgnoreCount`** (next to `invalidIgnores`, like
  `parseErrors`/`parseErrorFiles`); **`paletteSource` removed** (it was `none` exactly when
  `paletteMode` is `none`).
- `findings[]`: `largeText` → **`isLargeText`** (it shared a name with `thresholds.largeText`);
  **`fontSize` is a number** (DIP, as written; 5 had a `"12px"` string rounded half-to-even) or
  `null`; new **`theme`** (`"dark"`/`"light"` for a pair that exists in one theme only — a style in a
  one-theme dictionary or resolved per theme — whose other theme's ratio is **`null`**: `ratioDark` and
  `ratioLight` are `number | null`, and the console, Markdown, SARIF and annotations print
  `n/a (dark theme only)` instead of repeating the one theme's ratio; `null` otherwise) and **`baseline`** (`known`/`new`/`worsened` for the pairs the gate
  blocks in `--baseline` mode; `null` otherwise). `symmetry` is `null` for ok/decorative.
- Kept on purpose: `findings[].threshold` (a number, unlike the `thresholds` object — no real
  ambiguity); `fg` as written in the source and `bg` normalised (both are part of the baseline key, and
  `fg` is the text you can grep for; `bg` is resolved from ancestors, styles and compositing and has no
  single source text); no `root` field (a machine-specific absolute path would make the same commit
  produce different reports; every path in the report is already relative to it).

### Interface freeze (1.x compatibility rules)

1.0 separates two things: the **syntax** people write and parse (frozen — breaking it is 2.0), and the
**audit semantics** that decide what the tool finds (improved in minor releases, with a notice).

**Frozen syntax.** Breaking any of these is a 2.0 change:

1. **CLI** — `xamlcontrast <project-root> [options]` and `xamlcontrast [options] -- <project-root>`;
   the flags `--json <path>`, `--sarif <path>`, `--md <path>`, `--fail-on <warn|fail>`,
   `--strict-palette`, `--min-coverage <0-100>`, `--baseline <path>`, `--write-baseline <path>`,
   `--show-ok`, `--show-unresolved`, `--version`, `-h`/`--help`, with their value forms and defaults
   (`--fail-on` default `warn`, `--min-coverage` default 50, flag > config > default).
2. **Exit codes** — `0` pass, `1` pairs below the gate (or new/worsened ones in `--baseline` mode),
   `2` usage, config or input-file error (including an output file that can't be written), `3` the
   result can't be trusted. Order: usage/config/input errors → the three trust checks (before either
   baseline mode) → baseline modes → findings.
3. **JSON report** — `schemaVersion` 6: every field name and type in `docs/report.schema.json`.
   `category`, `symmetry` and `baseline` are **closed sets** (a new member is 2.0). The unresolved
   reasons (`unresolvedBy` keys, `unresolvedSites[].reason`), `paletteMode`, `summary.failOn` and
   `findings[].theme` are **open sets**: 1.x may add a value (a new blind spot, a detection path,
   `--fail-on none`, a high-contrast theme), existing values keep their spelling, and the schema writes
   them as strings with the current values in the description.
4. **Action inputs** — names, defaults and accepted values of `root`, `working-directory`, `version`,
   `fail-on`, `min-coverage`, `baseline`, `strict-palette`, `comment`, `upload-report`, `sarif`,
   `artifact-name`; `@v1` installs only 1.x tools (`[1.*,2.0.0)`). The wording of annotations and of the
   PR comment is presentation, not frozen — and so is the CLI's console and Markdown output: read the
   JSON report when a program needs the results.
5. **Config file** — `xamlcontrast.config.json` at the project root: every property, its type, range
   and default (`thresholds` 4.5 / 3.0 / 0.67, `failOn` `warn`, `minCoverage` 50, `ignore.requireReason`
   `true`, `layout` names without a namespace prefix, …), unknown properties rejected, `$schema`
   allowed (see `docs/config-schema.md`).
6. **Baseline file** — `schemaVersion` 1 and `keyVersion` (missing = 1); `entries[]` of `file`,
   `element`, `fg`, `bg`, `count` (≥ 1) and `worst` (1–21), no duplicate keys; the key is
   `file|element|fg|bg` with no line numbers, `file` relative to the root with `/`. Every 1.x reads
   every baseline its own `keyVersion` writes. **The text inside `element`, `fg` and `bg` is audit
   semantics, not frozen syntax** — element labels (`Name⊕Style[Key]@dark/state`), the composite
   background description (`{Hi} over {Bg}`, `#88000000 over #FFFFFF`), the ` ×0.5` opacity note. A
   minor that changes how they are spelled bumps `keyVersion`, and an older baseline is then refused
   with "regenerate it with --write-baseline" instead of a wall of false NEW entries.
7. **SARIF** — 2.1.0; the `wcag-contrast` rule and its level mapping (`error` = fail, `warning` = warn)
   are frozen, and 1.x may add rules; `uri` is relative to the scanned root. **A SARIF level states
   severity, not the gate**, deliberately: under the default `warn` gate a warn pair fails the run yet
   stays `warning` in code scanning, which has its own severity scale. The Action's inline annotations
   are the ones that follow the gate (`error` for what the gate blocks, `warning` for warns it lets
   through, `notice` for known baseline debt).
8. **Suppression comment** — `<!-- xamlcontrast-ignore: reason -->`: case-sensitive, at the start of
   the comment, reason required (unless `ignore.requireReason: false`) and on the same line; applies to
   the immediately following element and its whole subtree, including `Style` definitions inside it;
   malformed variants never suppress and are listed in `summary.invalidIgnores`.
9. **Audit scope (hard rules, default behaviour)** — by default `*.xaml` under the root are audited;
   `bin` and `obj` directories below the root (any case) are skipped; `*.cs` files are read only to
   find a C# palette; the config is read from `<root>/xamlcontrast.config.json` only. Opt-in scope
   extensions (a `--config` path, extra exclude paths, `.axaml` files) are additions → minor; changing
   what is audited by default is 2.0.

**Audit semantics — not frozen, improved in minor releases** (rule 3 below): which pairs exist and what
they are graded against — the parsing rules, palette detection (including which files count as test
or sample paths: today a folder or file named exactly `test`, `sample`, `demo`, `example` or `spec`,
singular or plural, digits allowed, or whose last word is `Tests`/`Test`/`Specs` — so `MyApp.Tests`,
`UnitTests` and `Tests2` count, `ExampleCorp.Core`, `TestRunner.UI` and `Contoso.Demographics` don't), which dictionaries are palette sources or belong to
one theme, how an unresolved pair is classified, and the text of element labels and composite
backgrounds.

**Evolution rules** (a promise from this release on):

1. Breaking any frozen surface above → **major**.
2. Additions only — a new flag, input, config property, JSON field, SARIF rule, or a value in an open
   set → **minor**. `schemaVersion` does not change for additions; it changes only with a breaking
   change, i.e. a major. **JSON consumers must ignore fields and open-set values they don't know.**
3. Audit-semantics changes — a rule that finds more pairs, a confident ratio that becomes an honest
   `unresolved`, a backdrop resolved differently, a better test-path heuristic — are **minor**, never
   patch, and the CHANGELOG opens with an *Upgrading* note giving the measured effect on the
   validation projects. If baseline keys change, the release bumps `keyVersion` and the note says to
   re-run `--write-baseline`.
4. **Changing a default** (the gate, the thresholds, `minCoverage`, `requireReason`) **is 2.0.** This
   is deliberately stricter than the Parity template it follows, where tolerance defaults may move in a
   minor with a notice: here a default *is* the gate, so it does not change in a minor. An audit-semantics
   improvement (rule 3) can still turn a build red in a minor — its *Upgrading* note says so.
5. Fixes that change no output → **patch**.
6. When an old artifact stops being valid, the tool fails loudly and says what to do — a 0.x baseline,
   an unknown `schemaVersion`, a baseline from an older `keyVersion` — never a silently wrong result.

Forward compatibility is not promised: a config that uses a property added in 1.y is refused by an
older 1.x (exit 2, naming the property).

### Added
- **`--` ends the options**: everything after it is the project root, so a root that starts with `-`
  can be audited (`xamlcontrast --json r.json -- -legacy-ui`). The Action passes its `root` this way.
- **JSON**: `toolVersion`, `exitCode`, `summary.failOn` / `minCoverage` / `strictPalette` /
  `paletteDegraded` / `invalidIgnoreCount`, `findings[].theme` / `baseline`; the shape is published as
  `docs/report.schema.json`.
- **Action**: a `min-coverage` input (empty = the config's `minCoverage`, else 50), and an
  `artifact-name` input (default `xamlcontrast-report`) that names the uploaded artifact and keys the PR
  comment — give each call its own name when the action runs more than once in a workflow run (with
  `sarif: true` a non-default name is also the code-scanning `category`); the same name twice collides on
  upload and the comments overwrite each other. Annotations follow
  the gate: pairs the gate blocks are `error` (with the default gate, warns too), warns it lets through
  are `warning`, and known debt in `--baseline` mode is `notice` — 0.6.1 marked known debt as `error`
  on a green job.
- **Config `layout`** declares how your own containers lay out their children, so rule 17 doesn't have
  to guess: `"layout": { "overlap": ["MyCardHost"], "sideBySide": ["MyToolbar"] }`. A name in
  `overlap` stacks its children in one cell (the earlier siblings can be the text's backdrop); a name in
  `sideBySide` places them apart. Declarations win over the built-in rules; a name in both lists, or a
  name with a namespace prefix (`l:CardGrid` — names are matched without one), is a config error; a
  declared name that matches no element is named on the console and in the Markdown report.

### Changed
- **Text inside a style's `Template` setter is no longer silent.** The tree walk never enters a style, so a
  text element with its own `Foreground` inside `<Setter Property="Template"><Setter.Value><ControlTemplate>`
  was graded nowhere and counted nowhere — coverage read as if it didn't exist. It is now counted as
  unresolved under a new reason, `in-style-template`, with its location and foreground. Grading it is
  audit semantics for a 1.x release; the host's foreground, rendered through `{TemplateBinding Foreground}`
  or a `ContentPresenter`, is graded through the style chain as before. Measured: Kindling +3,
  QuillNest +12, ZeroCel +4 unresolved.
- **A composited background has one spelling** in `bg` and in baseline keys: each layer as `{Key}` or
  `#RRGGBB`/`#AARRGGBB`, joined by ` over `, with no outer braces — `{SelectionHi} over {Bg1}`, `#88000000 over #FFFFFF`.
  0.6.1 mixed the source text with `{Key}` and wrapped the whole thing in another pair of braces
  (`{{DynamicResource SelectionHi} over {Bg1}}`, `{#8000 over #FFFFFF}`). Baselines are rewritten for 1.0 anyway.
- **A translucent background with nothing underneath now reads `translucent-uncomposited`**, the reason
  that describes it, instead of `no-ancestor-background`. The `rootBackground` hint on the coverage-floor
  and zero-pairs exits counts these sites too — a declared root background is what they are missing.
- **A `xamlcontrast-ignore` comment on a container also covers the `Style` definitions in its
  `Resources`.** 0.6.1 suppressed the container's elements but still reported the definition-site
  pairs of styles declared inside it.
- `--help` documents `--fail-on <warn|fail>` and the four exit codes; the exit lines read
  `exit 1: N pair(s) below AA` (no `(--fail-on warn)` suffix) and `exit 3: …`.
- The CLI decides the exit code before writing `--json`/`--sarif`/`--write-baseline`/`--md`, so the
  JSON can carry it; `json written: …` now prints after the `exit …` line.

### Changed — translucent text colours are graded, not skipped
- **A translucent foreground is composited onto its resolved background and graded**, like element
  `Opacity` always was. Until now every translucent text colour (`#AARRGGBB`, a palette brush with
  `Opacity`, a palette key translucent in only one theme) was "skipped" — and skipped pairs are not in
  the coverage denominator, so a 20%-white hint on black (1.66:1) never reached the report while
  coverage read 100%, and a key translucent in one theme hid the *other* theme's real failure too.
  Fully transparent text is still skipped; a translucent colour over a background the tool can't
  resolve is counted as `unresolved`. This reverses a deliberate earlier design; expect more pairs.
- **A style whose foreground and background share a definition but whose background is transparent or
  translucent is graded where it is used**, against the element's real backdrop — the element path
  used to skip same-source pairs, so these pairs were graded nowhere. The definition site, which has
  nothing underneath to composite against, counts the pair as `unresolved`
  (`translucent-uncomposited`) instead of `skipped` **when no use site grades it** — an implicit style
  (no `x:Key`), or a named style no element references with `Style=` (applied from code-behind or
  `ItemContainerStyle`, or unused); as `skipped` it vanished from the report with coverage still at
  100%. A style some element uses is graded there and not counted twice.
- **`skipped` now means only text you cannot see** (transparent, alpha ≈ 0, `Opacity="0"`) —
  whatever the background, so an `Opacity="0"` toast over a bound background is skipped, not
  `unresolved` — and the console/Markdown label says so: `skipped (invisible: transparent or opacity 0)`
  (was `skipped (translucent, invisible)`). The JSON field is unchanged.
- **Element `Opacity` on the background's owner (or above it) fades the background too.** WPF renders
  an element with `Opacity` as one layer and blends the whole layer; the tool used to fade only the
  text, so white text in a 50%-opaque black `Border` on white was reported 5.32:1 (ok) when it is
  3.95:1. When the background sits outside every `Opacity` layer the numbers are unchanged; a faded
  layer over nothing is `translucent-uncomposited`. A translucent state background over a bound one
  is now `bound-or-gradient`, naming the binding (it read `no-ancestor-background`).

### Fixed — findings that silently disappeared or were graded against the wrong colour
- **A screen with one local brush is no longer dropped from the audit.** Merged-dictionary detection
  treated any XAML with a keyed `SolidColorBrush`/`Color` as a palette file and excluded it whole —
  a `UserControl.Resources` brush or an `App.xaml` with `Application.Resources` colours made the
  file vanish (`files` short, no message). Only files whose root is a `ResourceDictionary` are now
  left out of the file count, and even those are still walked (data templates included).
- **A screen's local resources are visible only in that screen**, as in WPF's resource lookup. Inside
  it they override the global value — literal brushes, and brushes referencing a `Color` (resolved per
  theme against the screen's own and the global colours); a brush bound to `{Binding}` reads as
  `bound-or-gradient`, and one referencing a colour that can't be found (a library's
  `MahApps.Colors.Accent`) is `unknown-palette-key` naming that colour. A key only some screen defines
  is `unknown-palette-key` everywhere else. Before, a screen's local literal could override a theme key
  project-wide, an unreadable local value could knock the key out everywhere, one screen's local brush
  answered for another's, and a local reference to a library colour was reported as an unreadable theme
  value.
- **Styles defined in theme dictionaries are audited.** The element path skips a pair whose
  foreground and background come from the same style, expecting the definition-site check to cover
  it — but palette files never got that check, so a 1.2:1 button style in `Themes/Dark.xaml` was in
  no finding and no counter. Palette files now get the style check (they still don't count as screens).
  When the palette comes from separate dark/light XAML dictionaries, a dictionary belongs to one theme
  when its file name or last folder contains *dark* or *light* as a whole word (`Dark.xaml`,
  `DarkTheme.xaml`, `Colors.Dark.xaml` — not `Highlight.xaml` or a `Starlight/` folder) and it defines
  colours, or when the other theme's counterpart exists (`Themes/Dark/Styles.xaml` ↔
  `Themes/Light/Styles.xaml`, `darktheme.xaml` ↔ `lighttheme.xaml`); a styles-only `DarkButton.xaml`
  with no `LightButton.xaml` is shared. Its styles are graded against that theme only (single-theme
  symmetry), and a style key defined in both themes' dictionaries is resolved per theme where it is
  used (`Button⊕Style[Chip]@dark/base`) — pairing a dark style with light values reported failures for
  combinations that never exist at runtime. Such findings carry a ratio for that theme only (the other
  is `null`), and the JSON's `theme` names that theme; a style key only one theme defines is `unknown-palette-key` (naming the
  style) for the other theme. Grouping the *palette* into dark and light still uses the looser 0.6.1
  rule (any part of the path), so `darktheme.xaml`, `Dark2.xaml` or `深色Dark.xaml` still form a pair;
  when file names can't tell the themes apart at all (`Ocean.xaml` / `Nord.xaml`) and three or more
  keys are defined with different values, detection is reported as degraded (`--strict-palette`
  blocks it) instead of silently grading one theme.
- **An `App.xaml` whose root is an `Application` subclass** (`<prism:PrismApplication>`, or
  `<local:App>` with `<Application.Resources>`) is the application, not a screen: its resources are
  global, and it bounds a multi-app scope.
- **Property-element syntax is read.** `<Border.Background>` / `<TextBlock.Foreground>` /
  `<Setter.Value>` were ignored: a gradient background was graded against the ancestor (confident
  wrong `ok`), and a property-element foreground vanished from every counter. Solid brushes are
  resolved (with `Opacity`); gradients, image brushes and resource-plus-opacity count as
  `bound-or-gradient`.
- **`SolidColorBrush Opacity` in the palette is read.** A 20%-white hint brush on black (~1.66:1)
  was graded as opaque white (21:1); it is now a translucent colour, graded as described above
  (1.66:1, fail). Property elements named after a base class (`<Panel.Background>`,
  `<Control.Foreground>`) are read too.
- **A value one theme can't read is no longer filled from the other theme.** In merged dictionaries a
  typo like `#EEEEEEE`, a bound colour or an unreadable `Opacity` on one side made the tool borrow the
  other theme's value and report a fabricated ratio; so did a brush whose `Color` reference exists in
  only one theme. The key is now dropped (uses count as `unknown-palette-key`, marked "dropped:
  unreadable definition" on the console) and named on the palette line (`!! N key(s) dropped — …`).
  A dropped key still counts towards the three-key detection threshold, so dropping one can't push
  detection down to "pick one theme file for both columns"; if *every* key is unreadable, detection is
  reported as failed (degraded — `--strict-palette` blocks it). Hex values with non-hex digits
  (`#GGGGGG`) are rejected too — they used to crash the audit.
- **Commented-out definitions are no longer part of the palette** (XAML `<!-- -->`, and C# tuple lines
  starting with `//`); an old value in a comment used to override the live one.
- **Test projects can't hijack the palette.** C# tuple detection now skips test/sample paths like the
  XAML side does (`[InlineData("Bg", "#..", "#..")]` matched the tuple format and produced 1:1 false
  fails while making detection look healthy), and the path rule now looks at whole folder names — exactly `test`, `sample`, `demo`,
  `example` or `spec` (plural and digits allowed), or a last word `Tests`/`Test`/`Specs` — so `MyApp.Tests`,
  `UnitTests`, `Foo_IntegrationTests`, `MyApp.Specs` and `Tests2` count, while `Contoso.Demographics`,
  `Testimonials.Module`, `ExampleCorp.Core`, `TestRunner.UI`, `DemoScene` and `SampleRate` don't (0.6.1
  excluded those as samples, so a project whose only palette lived there audited 0 pairs). When no palette
  is found, the palette line names the candidate files skipped this way and how to name them in the config
  (it used to say "no ResourceDictionary color keys").
- **`DataTrigger` disabled-state exemption is no longer a substring match.** `{Binding IsEnabledByLicense}`
  or a converter named `IsEnabledConverter` counted as WCAG 1.4.3 "disabled". The binding's path must
  now be exactly `IsEnabled` (or `(IsEnabled)` / `(UIElement.IsEnabled)`), point at the element itself, its templated
  parent or an ancestor, and have no converter; a view-model flag (`{Binding IsEnabled}` without
  `RelativeSource`, or `DataContext.IsEnabled`) is graded normally.
- **A palette key translucent in only one theme** crashed the audit (dark side translucent) or had its
  alpha stripped (light side translucent, 3.91:1 reported as 1.3:1). Each side now carries its own alpha.
- **Rule 17 no longer invents backdrops in a `Canvas`** (nothing stretches there; an empty `Border` is
  0×0) or in side-by-side panels with derived names (`VirtualizingWrapPanel`, `MyDockPanel`); in a
  custom `*Panel`, or a derived `*Canvas` / `*Grid`, whose layout is unknown, text after a possible
  backdrop is `over-sibling-content` instead of a guess, and `InkCanvas` overlaps like `Canvas`.
  **Translucent full-cell siblings** — through the brush's alpha or the element's own `Opacity` — are
  composited, and **bound / gradient ones** are reported as unresolved, instead of letting the text
  fall through to the ancestor's colour; a transparent sibling stays transparent whatever its
  `Opacity`.
- **A trigger state that differs only in the light theme is no longer dropped as a duplicate.** The
  "trigger changed nothing visible" check compared dark values only.
- **Definition-site style checks merge same-condition triggers and follow `BasedOn`**, like the element
  path already did — no more phantom "hover foreground × base background" fails.
- **Nested applications' dictionaries no longer leak into the outer application's scope**, and files
  outside every application no longer borrow an application's palette when the shared area has none
  (an app-only key is `unknown-palette-key` there — its value depends on the host).
- **`FontSize` with a unit is read** the way WPF's converter reads it — `18pt` (= 24 DIP, large text),
  `0.25in`, `1cm`, `12px`. 0.6.1 read plain numbers only, so `FontSize="18pt"` text was held to 4.5:1 as if it had
  no size, and the JSON's `fontSize` was `null`.
- **Short colour literals and the full WPF named-colour table** (`#AAA`, `#8000`, `Navy`, `Teal`, …) are
  resolved instead of being filed under `bound-or-gradient`.
- **`bin`/`obj` exclusion looks only below the scanned root, whole segments, any case** — a project that
  itself lives under a `bin` directory scanned 0 files; `Bin\` build output was scanned on Windows.
- **Config-forced palette files are excluded whatever the root spelling** (relative, forward-slash,
  `sub/..`); previously only an absolute normalised root worked, which the Action never passes.

### Fixed — exit-code contract and guard rails
- `--json`/`--sarif`/`--md` no longer swallow the next flag as a file name (`--json --strict-palette`
  wrote a file called `--strict-palette` and silently disabled the guard). A value starting with `-` is
  a usage error (exit 2); write `./-name` if you really mean such a file.
- `--min-coverage NaN` is rejected (exit 2) — NaN compared false everywhere and switched the floor off.
- A `null` config section, array or array element, an empty element name in `classification`, a NUL in a
  configured path, or an unreadable config file now exits 2 with the field named, instead of an
  unhandled .NET exception outside the 0/1/2 contract.
- A locked/unreadable `*.cs` file no longer crashes the run: it is skipped and listed as a parse error.
- Numbers written into baseline keys (`fg ×0.5`), SARIF messages and config errors use the invariant
  culture; on comma-decimal machines baselines no longer change keys.

### Changed — reporting details
- The baseline's top-level keys are case-insensitive like the entry fields (`Entries` was refused).
- Misspelled `xamlcontrast-ignore` markers (wrong case, empty or missing reason, missing colon, reason on
  a second line) still don't suppress anything, but are now listed in `summary.invalidIgnores`.
- `unresolvedSites[].value` / `--show-unresolved` name the **background** value when the background is what
  couldn't be resolved (it used to repeat the foreground value).
- The exit-1 line prints the fail factor in effect (`below threshold x 0.67`) instead of a hard-coded
  `2/3`; `--help` lists `--version` and `-h, --help`; a usage error prints the
  usage to stderr, with a note when `--baseline`/`--write-baseline` consumed the project root.
- The zero-pairs exit also prints the `rootBackground` hint when it applies.
- Action: the annotation/SARIF path prefix is normalised correctly for `root: .` and `/./` segments.
- Action annotations escape their values as workflow commands require (`%`, CR and LF in the message;
  also `:` and `,` in the `file=` property): a comma in a file name cut the property short, and a line break
  let the rest of the value start a new workflow command. The Markdown report escapes backticks, and its
  code spans use a longer fence when the text contains one.
- `scripts/verify-baselines.ps1` follows the CelFlow → ZeroCel rename and keeps going (with a red line)
  when a validation project is missing, instead of aborting under Windows PowerShell 5.1. Its expected
  exit code follows the 1.0 rules, or the snapshot's own `exitCode` when the snapshot has one.
- Action: the actions it calls (`actions/setup-dotnet`, `actions/upload-artifact`,
  `github/codeql-action/upload-sarif`) are pinned to full commit SHAs instead of moving major tags, so a
  retagged or compromised upstream release can't change what runs in your workflow. Dependabot keeps
  the pins current.
- The tool package no longer ships `System.IO.Hashing.dll`. Nothing used it; it came in through the
  SourceLink build package's dependencies. The package now contains only XamlContrast's own assemblies.

## [0.6.1] - 2026-08-12

### Added
- **The `rootBackground` escape hatch is now offered at the moment people hit the wall.**
  0.6.0 shipped the fix but documented it in the README only — and a theme-library user
  following the README's first command lands on the coverage-floor exit code (NETworkManager
  measured 8.8%) *before* ever reading that far. Nobody goes back to the README after being
  rejected; they conclude the tool doesn't support their project and close it. When the run
  fails the coverage floor **and** `no-ancestor-background` is at least half the unresolved
  pairs, the exit message now carries the config line itself. Deliberately silent when
  `bound-or-gradient` dominates (`rootBackground` cannot help there — pointing at it would
  burn the user's one attempt and bury the real conclusion) and when `rootBackground` is
  already declared (repeating it reads as "your config didn't take effect").

### Fixed
- **README's sample output no longer lies.** The showcase block still showed the pre-0.5
  palette line and was missing the coverage row — the first thing a new user sees did not
  match what they get. Now verbatim from an actual `samples/demo` run.
- **README's palette-detection list was missing the path that fires most often.** It listed
  four shapes; the tool tries six, and merged-dictionary detection (added in 0.5, and what
  `samples/demo` itself hits) was not among them. All six are now documented in tried-order,
  with the mode each reports as.
- **zh-Hant README claimed seventeen parsing rules and listed thirteen** — the four rules
  found in the August public-project sweep were never added to the translated list.
- **The sample output can no longer drift silently.** `scripts/verify-readme-sample.ps1`
  runs `samples/demo` and diffs the result against the fenced block in both READMEs
  (whitespace-normalised, so trimming columns for the page is fine but a changed, missing
  or extra line is red); CI runs it on every push. It had drifted for two releases before
  anyone noticed — the documentation form of the failure mode this whole project exists to
  prevent. `-Update` re-pastes from a live run.
- **The version number now has exactly one source: the git tag.** The CLI csproj still
  hardcoded `0.5.1` after v0.6.0 shipped. Packages published from CI were correct (the
  release workflow overrides the version from the tag), but anything built from source
  reported the stale number — including the `toolVersion` it stamps on JSON reports. The
  field is now `0.0.0-dev`: unmistakably not a release, and nothing to keep in sync.
  (Deleting it outright would fall back to MSBuild's `1.0.0` default — worse, since the
  project deliberately stays on 0.x until its interfaces freeze.) `RELEASING.md` now
  states the rule, because the drift came from someone bumping the field by hand.

## [0.6.0] - 2026-08-10

### Added
- **Every unresolved pair now carries its location.** `--show-unresolved` lists
  `file:line · reason · offending value` for each one, and the JSON gains a top-level
  `unresolved` array (schemaVersion 5). The reason breakdown said *why* coverage was lost but
  not *where* — "57 pairs have no ancestor background" is a diagnosis without an address.
- **Unknown palette keys are named, with counts** (`summary.unknownKeys`, top ones on the
  console). Each is a dead resource reference, a typo, or a palette file detection missed —
  a free lint that may fire more often than the contrast math itself.
- **README sets coverage expectations by project type**: applications resolve well (validation
  apps 89–100%, public apps 26–57%); control libraries are inherently low (5–19%) because
  their colours flow through `{TemplateBinding}`/`{Binding}` — a hard boundary of static
  analysis, not a configuration problem.

### Added
- **`rootBackground` config — the escape hatch for theme-library apps.** Scanning three
  *new* public projects surfaced the largest shape yet: apps built on MahApps/HandyControl/
  MaterialDesign keep their window-background *key* in their own theme files (dark and light
  both), but the implicit style connecting it to their windows lives inside the NuGet
  package — invisible to static analysis, so every view lost its floor
  (NETworkManager: 726 `no-ancestor-background` sites across 100 files; QuickLook: 269).
  The tool must not guess; the user knows. One config line declares it:
  `{ "rootBackground": "MahApps.Brushes.Window.Background" }` — a palette key or a literal
  colour. Measured effect on NETworkManager: coverage **8.8% → 87.2%**, surfacing 284
  genuine light-theme failures (hand-verified: Gray5 `#B9B9B9` on white = 1.96:1, Gray3
  `#9D9D9D` = 2.71:1 — exact to the digit). A key missing from the detected palette is a
  config error (exit 2), never a silent no-op.
- **Rule 17: sibling backdrops in overlapping containers.** In a Grid cell (or Canvas /
  custom `*Panel`), earlier siblings paint beneath later ones. Two halves, closing the
  "sibling backgrounds" blind spot the prototype header has documented from day one:
  *(a)* a full-cell solid sibling (a `Border`/`Rectangle` with no explicit size and stretch
  alignment) **is** the text's real backdrop — previously these pairs were mispaired with an
  ancestor or lost to `no-ancestor-background`; *(b)* a sibling `Image`/media element means
  the backdrop is a picture, statically unknowable — now honestly `over-sibling-content`
  instead of a fabricated ratio against the ancestor (HandyControl's carousel: white text
  over a photo was reported light=1 against `RegionBrush`). Accent bars (`Width="4"`,
  non-stretch alignment) are excluded from backdrop candidacy.

  Re-freezing the validation baselines surfaced something worth recording: **Kindling's
  single long-standing fail — carried in the baselines since v0.1.0 — was a false positive
  of exactly this shape.** The "空" label sits on a sibling `<Border Background="Black"/>`
  (the source comment even says "covers the thumbnail"); grey-on-black is 7.46:1, passing.
  The rule also surfaced one genuinely marginal new warn (missing-asset label, light theme
  4.32:1) and honestly reclassified eight CelFlow canvas overlays as `over-sibling-content`.
- **Application-level resource scoping.** When a repo contains two or more `<Application>`
  roots (ScreenToGif ships a second Translator app; Playnite has Desktop and Fullscreen),
  each App.xaml's directory becomes a scope: files in an app resolve against *its subtree ∪
  the shared area*, and shared files (typically the library itself) against the shared area
  only. Without this, identical key names with different per-app values cross-contaminate —
  Translator's `#FF003399` heading was paired with the *main* app's dark
  `Panel.Background.Level4` and reported **1.2:1 fail** where its own palette gives
  **10.4:1 ok**. Single-app repos take the exact same path as before. Element-level
  `Resources` and merge order remain out of scope — the multi-app cut is where the observed
  false positives actually came from.

  Implementation note, recorded because it is the project's least favourite shape: the first
  build of this feature was **silently inert** — scope directories were normalised to
  backslashes by `GetDirectoryName` while enumerated file paths kept the caller's
  forward-slash root, so `StartsWith` never matched, every file fell into the shared area,
  and every scope quietly received the global palette. No error anywhere; found only by
  probing the three scopes and seeing three identical palettes. Path comparisons now
  normalise via `GetFullPath`, and the regression test runs with a forward-slash root.

### Fixed
- **Same-brush style pairs are unresolved, not failures.** MaterialDesign's navigation items
  set `Foreground` *and* `Background` to `MaterialDesign.Brush.Primary` — deliberately: the
  template paints the background borders at 0.1–0.12 opacity via VisualState animations, so at
  runtime it's full-strength text over a 12% tint, not 1:1. The style-pair audit's premise
  (the Background setter is the backdrop) doesn't hold when the template composites it, and
  the opacity lives in animation storyboards static analysis cannot see — so per the "don't
  guess" rule these pairs are now classified `same-brush-pair` under `unresolved`, naming the
  brush, instead of producing guaranteed-false 1:1 failures. Six such pairs in
  MaterialDesignInXaml (28 → 22 fails); identical-literal pairs (`#333` on `#333`) still fail,
  as those are far more likely genuine.
- **Derived control names now classify by suffix.** The text/decorative element lists matched
  by exact name only, so `MetroProgressBar` (MahApps) missed the `ProgressBar` entry in the
  decorative list and its `Foreground` — the progress fill, not text — was held to 4.5:1.
  Found by hand-verifying sampled findings: MahApps' single reported fail was exactly this.
  Names now fall back to longest-suffix matching against both lists (`MetroProgressBar` →
  `ProgressBar`, `ExtendedTextBlock` → `TextBlock`); exact matches still win.
- **Three false-report mechanisms in the merged palette, caught by hand-verifying findings on
  the public-project scans** (the merged palette shipped earlier in this same release; none of
  this is in any published version):
  1. *Fabricated light column.* Literal-value brushes were treated as theme-neutral, so in a
     `Dark.xaml`/`Light.xaml` literal pair the dark file (sorting first) filled **both** theme
     columns and the light file was ignored entirely — all 456 ScreenToGif findings came out
     with `ratioDark == ratioLight`. QuillNest couldn't catch this: its pair goes through
     `Color` references, which took the correct path; the literal-brush pair shape doesn't
     exist in the four validation projects.
  2. *Neutral files stealing themed values.* Brush maps were filled in file order (the colour
     maps correctly went themed-first — same file, two standards). ScreenToGif's repo contains
     a second app (`Other/Translator`) whose neutral-named light palette sorts before the main
     app's `Dark.xaml`, so the dark column got a white background: `Element.Foreground` on
     `Panel.Background` reported **1.23:1 fail** where the real value is **13.3:1 ok**.
     Brush merging is now themed-first/neutral-fills-holes, and same-key conflicting
     definitions are named in the palette description (the resource-scoping warning the plan
     has required since §4.2) instead of being silently resolved.
  3. *Named colours in palette definitions.* `<Color x:Key="…">White</Color>` (HandyControl's
     dark theme) parsed as nothing — the key's dark value went missing and fell back to the
     light value, pairing dark-on-dark: **1.17:1 fail** where the real value is **13.9:1 ok**.
     Named colours now resolve through the same table the usage side already had.

  Effect on the scans: ScreenToGif fails 254 → 65, HandyControl 248 → 21 — roughly **416
  fabricated failures gone** while coverage held at 19.4%. A tool that floods a first-time
  user with hundreds of confident false fails gets uninstalled, not fixed.

### Changed
- **Palette detection now merges every colour dictionary in the project instead of picking one
  file.** "Pick the file with the most brushes" was a heuristic grown on four validation projects
  that happen to keep their swatches in a single file; it degrades badly everywhere else. Scanning
  eight public WPF projects: HandyControl spreads colours over 8 files with theme-neutral brush
  names in one file referencing theme-specific `<Color>`s in another (and via `DynamicResource`),
  and detection found **no palette at all**; MaterialDesignInXamlToolkit has 154 files carrying
  colour definitions and only 1 was used; MahApps picked `Theme.Template.xaml`, a build-time
  template whose values are `{{placeholders}}`. The new model follows WPF's merged-dictionary
  semantics: colour dictionaries are grouped into dark / light / neutral by path hint, the dark
  and light colour maps are built as neutral-then-override, and every brush key across every
  dictionary resolves against both. A dark-hinted file with no light-hinted counterpart makes the
  neutral files the light theme — HandyControl's shape, where only the dark variant is marked and
  the default `Colors.xaml` carries no `light` in its name. Key conflicts resolve first-wins over
  a fixed (lexicographic) file order, so results are reproducible.

  Coverage across the eight public projects went from **9.6% to 19.2%**, with no project losing
  ground: Playnite +32.7, HandyControl +14.7, wpfui +14.4, MaterialDesign +3.1, MahApps +1.3.
- **The brush and colour parsers no longer assume attribute order or single-line elements.**
  `<SolidColorBrush o:Freeze="True" x:Key="…" …>` (HandyControl) and a `<Color x:Key="…">` whose
  value sits on the next line (MahApps) were both invisible. The parser now matches the element
  and reads attributes out of it. This also recovered 2 keys and 6 real pairs in QuillNest, one
  of the original validation projects — the same defect was costing coverage at home, unnoticed.
- **`DynamicResource` is accepted wherever `StaticResource` was**, and brush→colour references
  now resolve across files (same file first, then project-wide), matching WPF lookup order.
- **Test, sample, demo, example, fixture and mock directories are excluded from palette
  candidacy.** ILSpy's detected "palette" was a decompiler test fixture under
  `ILSpy.BamlDecompiler.Tests.Windows\Cases\`. Those files are still audited; they just no longer
  get to define the project's colours.

### Added
- **A coverage floor: `--min-coverage <0-100>` / `minCoverage`, default 50.** The run now fails
  when fewer than N% of the colour pairs it saw could actually be resolved, and `summary.coverage`
  reports the figure. The zero-pairs guard ("an empty scan is not a pass") was binary, and that
  line turned out not to hold: scanning eight public WPF projects found three that exited **0**
  at 0.2%, 1.7% and 10.2% coverage. HandyControl has 342 XAML files, resolved 7 pairs out of
  2922, and printed `exit 0: all pairs meet AA`. "Barely looked at anything" and "looked at
  everything and it's fine" were indistinguishable in the exit code — the same lie the zero-pairs
  rule exists to prevent, one step up. Sits beside `--strict-palette`, before the mode branches,
  so it applies in `--baseline` mode too. `--min-coverage 0` is the escape hatch; the zero-pairs
  guard stays non-configurable underneath it. The four validation projects run at 89–100% and
  are unaffected.
- **`unresolved` now comes with a reason breakdown**, in the console, the Markdown report and
  `summary.unresolvedBy`: `no-ancestor-background`, `bound-or-gradient`, `unknown-palette-key`,
  `translucent-uncomposited`. A total on its own says how much was missed but not whether
  anything can be done about it — and the split is wildly uneven in practice, so the total
  alone is close to useless for deciding. On ScreenToGif, 1295 of 1373 fell into a single
  bucket; a user staring at "1373" had no way to see that.
- **The document root element now picks up a `Background` from an implicit style**
  (`<Style TargetType="{x:Type Window}">` with no `x:Key`). This is deliberately *only* the
  root element — the "floor" the tree walk lands on — and not general implicit-style
  resolution, which would mean modelling WPF's full resource lookup and would pull inherited
  `Foreground` into every element. Projects that set `Background` directly on their root
  (the four validation projects do, 71–86% of the time) are unaffected; projects that rely on
  an app-level implicit style previously lost every pair in the file.

### Changed
- **`schemaVersion` is now 3** (was 2): `summary.unresolvedBy` added.
- **`schemaVersion` 2 (earlier in this release).** `ok` and `decorative` findings no longer carry a `symmetry`
  field in `--json` output; it is omitted rather than set to a placeholder. Consumers keying
  off `symmetry` should treat absence as "not applicable" — see Fixed below for why.

### Fixed
- **Dotted palette keys (`Panel.Background`) were invisible to palette detection.** The
  definition-side regexes matched keys with `\w+`, which excludes `.`, while the usage-side
  resolver accepts `[\w.]+` — so the tool could see a key being *referenced* but could never
  find where it was *defined*. Dotted keys are the dominant naming convention in the WPF
  ecosystem. Measured on ScreenToGif: its dark theme declares 93 brushes and the detector
  recognised 0 of them, which cascaded into picking an unrelated 3-key DataGrid style file as
  "the palette" and resolving 0 auditable pairs across 120 XAML files.
- **`#FFRRGGBB` was treated as translucent.** An alpha of `FF` is 255 — fully opaque — but
  every 8-digit literal was classified as `Alpha`, and an `Alpha` foreground goes to `skipped`.
  This is the default output format of Blend and the Visual Studio designer, so any project
  whose colours came from a designer rather than by hand had its foregrounds skipped wholesale.
  Measured on ScreenToGif: 79 of its 97 palette values are `#FF`-prefixed. Genuinely
  translucent values (`alpha < FF`) still composite over the resolved background as before.

  Together these two took ScreenToGif from **0 auditable pairs to 406** (53 fail, 24 warn) and
  MahApps.Metro from 17 to 67 — MahApps having previously exited **0** while resolving 4% of
  its pairs. Neither defect could surface on the four validation projects: all four are
  same-author and hand-write short-form `#RRGGBB` with undotted keys (QuillNest 32/32 six-digit,
  CelFlow 47/51), so the designer-generated convention was never once exercised. The four
  snapshots are byte-identical after the fix.
- **`--strict-palette` was silently inert in baseline mode.** The check sat at the very end of
  the exit-code decision, but the `--baseline` and `--write-baseline` branches return before
  reaching it — and `--baseline` is the adoption path the README recommends for existing
  projects, so the guard was dead in its most common pairing. The failure chain is worse than
  a missed flag: move the theme files, palette detection degrades, every palette-keyed pair
  becomes `unresolved`, those pairs vanish from `findings`, and the ratchet reads their absence
  as debt repaid. The run prints `known debt 0, paid off 2` and exits 0 — breaking your theme
  file looks exactly like fixing every contrast problem in the project. The check now sits
  immediately after the zero-pairs guard, before any mode branch, so both "this result is not
  trustworthy" rails apply everywhere. `--write-baseline` now also refuses to freeze a baseline
  computed from a degraded palette.
- **Malformed palette colours are no longer accepted and silently misread.** The palette
  regexes match `#[0-9A-Fa-f]{6,8}`, which also accepts a seven-digit typo like `#FF0000A`;
  `Wcag.Luminance` then reads the first six digits and discards the rest, producing a
  confident, wrong contrast ratio with no warning anywhere. Only 6- and 8-digit values are
  meaningful, so anything else is now kept out of the palette — uses of that key resolve to
  `UnknownKey` and surface through the existing `unresolved` counter instead. Applies to
  XAML `<Color>`/`<SolidColorBrush>` definitions, the C# tuple source, and user-supplied
  `palette.csharpPattern`.
- **Report write failures now exit 2 with a message instead of a stack trace.** `--json
  out/report.json` with no `out/` directory threw an unhandled `DirectoryNotFoundException`,
  printing a .NET stack trace and exiting 127 — a value outside the documented 0/1/2 contract.
  A malformed baseline has produced a friendly message since 0.4.0; the output side now
  matches. Directories are still not created implicitly: quietly inventing a directory for a
  mistyped path is harder to debug than an error.
- **Symmetry is no longer classified for passing pairs.** Every finding was assigned a
  symmetry, so a pristine 21:1 pair (gap < 1.5) came out as `both-low` — a label whose
  documented meaning is "the palette itself is too weak, switching theme won't save it".
  The dimension only answers "would switching theme rescue this?", which is meaningless
  where there is nothing to rescue. Console and Markdown reports print symmetry only for
  `fail`/`warn`, so this was invisible to humans and leaked exclusively into `--json` —
  every downstream consumer read a confident, wrong classification on the majority of rows.
- **`paid off` in the baseline summary now counts occurrences, matching `known debt`.**
  `KnownDebt` sums per-key occurrence counts while `PaidDebt` counted distinct keys, so
  clearing one key that covered 5 occurrences reported "known debt 0, paid off 1". The two
  numbers are printed side by side on one line, in what reads as the same unit; during
  adoption — exactly when visible progress matters most — the ratchet under-reported it.
- **SemiBold no longer qualifies for the WCAG large-text exemption.** The bold check was a
  substring match (`Bold` matches `SemiBold`), so 14pt+ SemiBold(600) text was graded against
  3:1 instead of 4.5:1 — text with a ratio between 3.0 and 4.5 passed when it should have
  failed. WCAG's "bold" means weight ≥ 700; the check is now an anchored whole-word match
  (Bold/ExtraBold/UltraBold/Black/ExtraBlack/UltraBlack/Heavy, or numeric 700–999). This can
  surface new failures in existing projects — they were always failures, just unreported.
- **`MultiTrigger` / `MultiDataTrigger` states are now audited.** They were on the "not part
  of the visual tree" skip list but absent from every trigger-collection site, so combined-
  condition states (hover + selected and the like) were silently unchecked — with no counter
  hinting at the gap. Conditions are AND-ed: a state whose conditions include
  `IsEnabled=False` counts as disabled (WCAG 1.4.3 exemption), same as a plain trigger.
- **Unresolvable foregrounds now count as `unresolved`, not `skipped`.** A foreground bound
  at runtime (`{Binding}`), a gradient, or a key missing from the palette went into the
  `skipped` bucket — whose label reads "translucent, invisible", i.e. *legitimately exempt* —
  hiding half the tool's blind spot inside a bucket that claims there is nothing to see.
  The background side already classified these as `unresolved`; both sides now share one rule:
  can't-resolve → `unresolved`, translucent/invisible → `skipped`.
- **Style pairs with an unresolvable side are now counted.** They were dropped with a bare
  `continue` — absent from findings *and* from every degradation counter, which violates the
  project's own "silent degradation is lying" rule. Report labels updated to match the
  sharpened bucket meanings.

  The frozen PowerShell prototype carries all four defects identically — the .NET port
  inherited them from it — a concrete reminder that two implementations agreeing proves
  consistency, not correctness. It stays frozen regardless (governance decision, M5): it is a
  historical spec, not a verification source, and `prototype/baseline-*.txt` goes on recording
  v0.1.0 behaviour. Verification is C# snapshot regression via `scripts/verify-baselines.ps1`.

## [0.5.1] - 2026-08-08

### Fixed
- The README's GitHub Action example is now a complete, copy-pastable workflow including the
  `permissions:` block. The previous minimal example omitted `pull-requests: write`, so anyone
  copying it would have the PR comment step 403 — and because that step is deliberately
  `continue-on-error` (a forked PR always gets a read-only token, which is expected rather than
  a misconfiguration), the failure is quiet: the gate still works, the comment just never appears.
  Documentation only; no behaviour change.
- The `comment` action input description now states the permission requirement.
- The Chinese README's CI command list was missing `--sarif` and `--md`.

## [0.5.0] - 2026-08-08

### Added
- `--md <path>`: a Markdown audit report, and the GitHub Action now posts it as a **PR comment**
  that updates in place instead of piling up (new `comment` input, on by default). Until now the
  Action only produced inline `::error` annotations, which mark the offending line but give the
  reviewer no overview — no "how many failed in total", no "did palette detection degrade", no
  "how many were exempted or suppressed". The comment leads with the verdict and, crucially, ends
  with everything that was **not** evaluated: an audit tool's real risk is not a missed finding,
  it is falsely reporting health. The sibling project Parity has posted PR comments since 0.2.0;
  this closes that gap.
- Chinese README caught up with the English one (117 → 165 lines). It was missing the sample
  output, the GitHub Action section, and the JSON/Markdown output reference — the other three
  sibling repos keep both languages within ~15% of each other, only this one had halved.

## [0.4.0] - 2026-08-07

### Added
- `working-directory` action input, matching the sibling Parity action. `root` is resolved
  relative to it, and both the inline `::error` annotations and the SARIF paths are prefixed
  accordingly (with `./` and duplicate slashes normalized away, or GitHub fails to match the file).
- `.editorconfig` (single source of truth for formatting) and `.github/dependabot.yml`
  (nuget + github-actions).
- CI gained a `dotnet format` check, a three-OS build/test matrix, and a
  pack → `dotnet tool install` → run smoke test. The matrix matters here because the audience
  is WPF developers, whose machines and CI are overwhelmingly Windows — "Linux also works"
  is a selling point, not a reason to skip the primary platform.

### Changed
- **All eight `action.yml` input descriptions are now English.** The action's own `description`
  was already English, so the Marketplace listing was half-translated: an English summary
  above a list of Chinese parameter docs.

### Fixed
- **Stale version references in the docs.** The README pinning example said `--version 0.2.0`
  and the zh-Hant one said `0.1.0` (two different stale values), while the GitHub Action example
  still pinned `@v0.1.0` — three versions behind. All now say 0.4.0.
- **The parsing-rule count disagreed with itself across four places.** README (en) said thirteen,
  README (zh-Hant) said thirteen in one paragraph and twelve in another, ROADMAP said eleven,
  and Parity's ROADMAP cited twelve. The code has a rule 13; everything now says thirteen.

## [0.3.0] - 2026-07-31

### Added
- `--sarif <path>`: SARIF 2.1.0 output for GitHub code scanning (fail/warn only —
  ok/decorative would be noise in the Security tab; degradation counters remain in
  `--json`'s summary). Action input `sarif: true` uploads it (needs
  `security-events: write`).

## [0.2.0] - 2026-07-31

### Added
- `xamlcontrast.config.json` is now actually loaded (schema: docs/config-schema.md):
  forced palette modes (`pair`/`csharp`/`single`/`none`), threshold and classification
  overrides (non-default thresholds are announced in output and JSON), `failOn`,
  `strictPalette`, `ignore.requireReason`. Invalid config exits 2 with a field-level
  message — a silently ignored config would mean you think you changed the audit
  standard when you didn't. Precedence: CLI flags > config > defaults.
- NuGet package icon (split-theme "A" mark).
- Rule 13: trigger setters with `TargetName` aimed at the **template root** are resolved
  as host visuals (and, per WPF precedence, beat the host's local value fed in via
  `TemplateBinding`). Eliminates all six documented false alarms of this class across
  two validation projects; inner-part `TargetName` remains explicitly out of scope.
  First C#-first rule after the prototype freeze — verification switched to
  C#-snapshot regression (`baselines/*.json`, `verify-baselines.ps1 -Update`).

## [0.1.0] - 2026-07-31

First public release.

### Added
- Whole-project static WCAG 2.x contrast audit for XAML source (eleven parsing rules;
  see README "Why the hard part isn't the WCAG formula")
- Zero-config palette detection: theme pair / C# source of truth / single theme /
  hardcoded-only fallback (loud)
- Dual-theme grading with independent grade × symmetry dimensions
- Disabled-state exemption (WCAG 1.4.3), counted and reported
- `--json` two-layer report (`schemaVersion` 1): findings + summary with every
  degradation counter (`paletteSource`, `unresolved`, `skipped`, `suppressed`,
  `parseErrors`, `disabledExempt`)
- Exit-code contract: fail → 1, zero pairs → 1 (an empty scan is not a pass),
  usage error → 2; `--fail-on warn`, `--strict-palette`
- Baseline ratchet (`--write-baseline` / `--baseline`): freeze known debt, only block
  new or worsened failures; keys are line-number-free and carry the worst ratio
- `<!-- xamlcontrast-ignore: reason -->` suppression comments (reason required,
  suppressed pairs counted)
- Validated against four shipped WPF products; numbers reproduced by two independent
  implementations (PowerShell prototype = spec, .NET port)
- Findings report root-relative, forward-slash file paths (duplicate file names no
  longer collide; baselines are portable across OSes)
- `--baseline` / `--write-baseline` default to `xamlcontrast-baseline.json`;
  a malformed baseline exits 2 with a helpful message instead of a stack trace
- `--version`; JSON carries `schemaVersion`
