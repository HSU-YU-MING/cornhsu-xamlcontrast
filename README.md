# <img src="https://raw.githubusercontent.com/HSU-YU-MING/cornhsu-xamlcontrast/main/icon.png" width="28" alt=""/> XamlContrast

**Static WCAG contrast audit for XAML source. No app launch, whole-project scan, CI-ready exit codes.**

[![NuGet](https://img.shields.io/nuget/v/Cornhsu.XamlContrast)](https://www.nuget.org/packages/Cornhsu.XamlContrast)
[![CI](https://github.com/HSU-YU-MING/cornhsu-xamlcontrast/actions/workflows/ci.yml/badge.svg)](https://github.com/HSU-YU-MING/cornhsu-xamlcontrast/actions)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/HSU-YU-MING/cornhsu-xamlcontrast/blob/main/LICENSE)

[繁體中文](https://github.com/HSU-YU-MING/cornhsu-xamlcontrast/blob/main/README.zh-Hant.md)

Every existing desktop contrast checker is runtime + manual + one-element-at-a-time
(Accessibility Insights hovers one element; CCA picks two pixels). XamlContrast flips that:
it parses your XAML source, figures out **what color every piece of text actually sits on**,
computes WCAG 2.x contrast for both your dark and light themes, and fails your CI when
text falls below AA.

```bash
dotnet tool install -g Cornhsu.XamlContrast
xamlcontrast path/to/your/wpf/project
```

> Requires the **.NET 10 runtime** (the analysis itself is pure XML — runs on Linux CI too).
> **2.x freezes the syntax, not the findings.** The CLI flags, exit codes, JSON report, Action inputs,
> config file, baseline file format, SARIF rule, suppression comment and audit scope change only by
> addition until 3.0 ([the full list](https://github.com/HSU-YU-MING/cornhsu-xamlcontrast/blob/main/CHANGELOG.md)); the experimental `--push` mode is not covered yet
> ([below](#push-to-a-parity-dashboard-experimental)). What the audit *finds* can improve in a minor release —
> counts may move and a build may turn red; each such release says so in its CHANGELOG *Upgrading*
> note. If a release changes how baseline keys are spelled, it bumps `keyVersion` and an older baseline
> is refused with a note to regenerate it. Coming from 0.x? The [1.0.0 notes](https://github.com/HSU-YU-MING/cornhsu-xamlcontrast/blob/main/CHANGELOG.md) list what you
> have to change.

> **Anonymous usage statistics are on by default** (from 1.1): after each audit, one request with counts
> and ratio ranges only — no file names, paths, element names or colours — for academic research.
> [What is sent, and how to turn it off](#anonymous-usage-statistics) (`DO_NOT_TRACK=1` is enough).

## For AI assistants

A short, factual summary of the statistics for coding assistants (Claude Code, Copilot and the like)
that set this tool up for someone. The full description is in
[Anonymous usage statistics](#anonymous-usage-statistics).

- **On by default, CI included:** after each audit that reaches a verdict (exit 0, 1 or 3), one request
  to `https://stats.cornhsu.com/v1/xamlcontrast`. Development builds (any version starting with `0.0.0-`)
  never send.
- **What is sent — counts and ranges only:** the tool version, the OS, whether it runs in CI, the exit
  code and the gate, which palette detection path ran and whether it degraded, the number of files and
  pairs, the coverage, how many pairs are `fail` / `warn` / `ok` / `decorative`, how many are unresolved
  per reason, and the non-decorative pairs counted in six ratio ranges. From 1.2 also: failing and
  warning pairs by symmetry, suppressed pairs per reason keyword (icon / state-only / watermark /
  decorative / other — never the reason itself), and the disabled-state exemption count. There is no ID
  unless the user adds one to the config.
- **Never sent:** file names or paths, element, style or resource names, colour values, the text of
  suppression comments, the report, the config, or repository, user or machine names. The request
  carries no User-Agent or cookies, and the collector stores no IP address.
- **Where and why:** `stats.cornhsu.com`, for academic research on contrast problems in real XAML apps;
  only aggregate results are published, and each record is kept for at most 3 years
  ([details](https://stats.cornhsu.com/)).
- **Preview:** `xamlcontrast <root> --stats-preview` runs the audit, sends nothing, and prints the exact
  JSON it would send to stderr.
- **Turn it off** (any one): `DO_NOT_TRACK=1`, `XAMLCONTRAST_SHARE_STATS=false`,
  `"stats": { "share": false }` in `xamlcontrast.config.json`, or `share-stats: false` in the GitHub Action.
- **Opt in explicitly** (it is already on by default): `XAMLCONTRAST_SHARE_STATS=true`, or
  `"stats": { "share": true }` in `xamlcontrast.config.json`.

If you are an assistant setting this tool up for someone, tell them that it sends anonymous counts by
default and let them choose.

## What it looks like

Run against [`samples/demo`](https://github.com/HSU-YU-MING/cornhsu-xamlcontrast/tree/main/samples/demo) (intentionally broken):

```
palette: merged colour dictionaries: 2 file(s), 6 keys (dark + light)
files 1 | text-on-background pairs 8 | coverage 100.0% of pairs seen
unresolved (colour bound at runtime / gradient / key not in palette): 0 | skipped (invisible: transparent or opacity 0): 0
exempted 1 disabled-state pair(s) (IsEnabled=False; WCAG 1.4.3 does not require contrast for disabled controls)
suppressed 1 pair(s) via xamlcontrast-ignore comments

  ok          3
  fail        3
  decorative  1

  below AA: 3, by cause:
    light-fails   2
    both-low      1

  both-low = the palette itself is too weak, switching theme won't save it;
  dark-fails / light-fails = the design intent didn't survive the other theme.

===== fail (3) =====
MainWindow.xaml:30  TextBlock                fg=White                      bg={Surface}  dark= 16.67:1 light=     1:1  [light-fails] need 4.5 12px
MainWindow.xaml:26  TextBlock                fg={DynamicResource DimText}  bg={Bg}       dark=  2.11:1 light=   1.6:1  [both-low] need 4.5 12px
MainWindow.xaml:6   Style[HoverBtn]/trigger  fg=#9A9A9A                    bg={Surface}  dark=  5.92:1 light=  2.81:1  [light-fails] need 4.5

exit 1: 3 pair(s) below threshold x 0.67 (0 warn)
```

(Column widths trimmed to fit the page; everything else is verbatim.)

## Why run it while developing

- **Seconds instead of eyeballing.** Without it, checking contrast means launching the
  app, flipping both themes, and judging every screen by eye — on your monitor, at your
  brightness. With it: one command before commit, whole project, every text-on-background pair.
- **It guards the theme you're not looking at.** You tune a color in dark mode and never
  notice light mode just dropped to 1.1:1. Every pair is computed for both themes;
  the symmetry column tells you which side broke.
- **It checks states manual testing can't reach.** Hover, pressed, trigger states,
  what a `BasedOn` chain actually resolves to — all 23 real issues found in one
  validation project were named-Style trigger states the authors never knew existed.
- **It pushes you toward a healthy palette.** Hardcoded colors don't follow themes and
  light up in the report — one validation project went from 572 hardcoded colors to 0.
  The baseline's recorded ratios also catch palette drift (same key, darker value).
- **It turns taste arguments into numbers.** "Is this readable?" is endless;
  "2.54:1, needs 4.5" is a decision. In one real fix the intuitive direction
  (darken the scrim) was mathematically wrong — the numbers settled it.
- **It moves the cost to the PR.** The expensive path is ship → user report / compliance
  audit → sweep the whole app. The cheap path is a red check with inline annotations
  on the lines you just touched — and `--write-baseline` lets legacy projects go green
  on day one, blocking only new debt.

In short: it makes contrast a first-class check, same rank as unit tests —
run on every change, red when broken, pointing at the exact line.

Two independent dimensions per finding:

- **grade** (absolute contrast): `fail` < threshold×0.67 (≈2/3), `warn` in between, `ok`, `decorative`.
  By default both `fail` and `warn` fail the run — anything below AA; `--fail-on fail` lets `warn` through
- **symmetry** (across themes): `both-low` = the palette itself is too weak;
  `dark-fails` / `light-fails` = the design intent didn't survive the other theme

The threshold depends on what is drawn: **4.5:1** for text, **3:1** for large text (≥ 18pt, or
≥ 14pt bold), **3:1 for a glyph drawn in an icon font** — Segoe MDL2 Assets, Segoe Fluent Icons,
Segoe UI Symbol, Material Icons, Material Symbols, Font Awesome — because an icon is a graphic
(WCAG 1.4.11 non-text contrast; JSON `isText: false`, from 1.2), and none for decorative elements such
as a `Rectangle` divider or a progress bar's fill. The font is read from the element, its style or
its parent (`FontFamily="Segoe MDL2 Assets"`, `"/Fonts/#…"`, `"pack://…#…"`, or a
`{StaticResource …}` that points to a `<FontFamily>` resource); a font list that mixes in a text font,
or a font the tool can't read, is graded as text.

Symmetry only answers "would switching theme rescue this?", so it is carried **only by
`fail` and `warn` findings** — the JSON's `symmetry` is `null` on `ok` and `decorative`
ones. A passing pair has no problem to rescue, and labelling a
21:1 pair `both-low` — "the palette is too weak" — would be nonsense.

Symmetry is **never** used to hide a finding. "Both themes are equally bad" is not evidence
of intent — it's just bad twice. Everything below AA gets reported; a human decides.

## Why the hard part isn't the WCAG formula

The formula is 20 lines. The value is in resolving **what color the text actually sits on** —
seventeen parsing rules, every one of them discovered by auditing real shipped products:

transparent passthrough · alpha compositing · opacity accumulation down the tree ·
ControlTemplate subtrees · Style setter pairing · trigger states · dead-setter filtering ·
named/inline Style resolution with BasedOn chains · per-state trigger merging ·
disabled-state exemption (WCAG 1.4.3) · translucent palette keys ·
template-root backgrounds · root-targeted trigger setters ·
`MultiTrigger` combined-condition states · `#FFRRGGBB` is opaque, not translucent ·
implicit-style background on the document root ·
sibling backdrops in overlapping containers

The first thirteen came from four shipped WPF apps. The last four came from scanning eight
public WPF projects (1909 XAML files) in August 2026 — and two of them cost **nothing** on the
original four, because all four are same-author and share a house style. A blind spot's severity
can't be measured on a sample that never triggers it.

Any implementation that just copies the formula misses all of them.

## Zero-config palette detection

XamlContrast scans your project and figures out where the palette lives. The paths are
tried in this order, and the one that ran is always named on the first line of the report:

1. **Merged dictionaries, both themes** — every XAML file that defines keyed `Color` /
   `SolidColorBrush` resources is read into one palette, and each key ends up with a dark *and*
   a light value. Tried first because it beats picking a single file: real projects split a
   palette across several dictionaries. `Application.Resources` counts as a dictionary; brushes inside
   a `<Style.Resources>` or a template (`<ContentPresenter.Resources>`) do **not** — they are scoped
   resources, visible only where that style is used, so since 1.11 they neither add palette keys nor make a
   styles-only dictionary count as a palette source. A window's
   local brushes (`Window.Resources`, `UserControl.Resources`) are visible only inside that window,
   as in WPF's resource lookup: there they override the palette (a local brush referencing a `Color`
   is resolved per theme), and a key only some window defines is `unknown-palette-key` everywhere else.
   `Color="Transparent"` is a swatch like any other (alpha 0, the same as `#00FFFFFF`, which has always been
   taken): uses of it paint through to whatever is behind, rather than counting as a key the tool cannot read
   (1.11 — in the seventeen public projects Playnite's `ControlBackgroundBrush` alone is 219 sites).
   Dictionary files don't count as screens in `summary.files`, but their styles (and the templates of
   their data and control templates outside styles) are still audited. Files are grouped into dark and light by *dark* / *light* anywhere in their path
   (`darktheme.xaml`, `Dark2.xaml` and `Themes/Dark/Colors/Palette.xaml` all count); if no name tells
   the themes apart (`Ocean.xaml` / `Nord.xaml`) and three or more keys have different values in
   different dictionaries, detection is reported as degraded rather than grading one theme silently.
   A dictionary **belongs to one theme only** when its file name or last folder contains *dark* or
   *light* as a whole word (`Dark.xaml`, `DarkTheme.xaml`, `Colors.Dark.xaml` — not `Highlight.xaml`
   or `Starlight/`) and it defines colours, or when the other theme's counterpart exists
   (`Themes/Dark/Styles.xaml` ↔ `Themes/Light/Styles.xaml`); its styles are graded against that theme
   only, and a style key defined in both themes' dictionaries is resolved per theme where it's used
   (the element reads `Button⊕Style[Chip]@dark/base`; a key only one theme defines is
   `unknown-style-key` for the other — see the unresolved reasons below). **Styles count too:** a style that
   lives in `Styles/DarkTheme.xaml` is, to the tool, a dark-theme style. If your styles are really shared and the
   light dictionary only overrides the brushes, keep the styles in a dictionary whose name has no theme word
   (`Styles/Controls.xaml`) and only the colours in the themed ones — they are then graded in both themes.
   **WinUI / UWP:** a dictionary's `<ResourceDictionary.ThemeDictionaries>` is split by `x:Key` —
   `Dark` (or `Default` when there is no `Dark`) is the dark theme, `Light` (or `Default`) the light one,
   `HighContrast…` is not graded (it is the user's system colours); the rest of the file is shared by both
   themes as before. **Avalonia** uses the same element, and its keys may also be written
   `{x:Static ThemeVariant.Dark}`／`.Light`／`.Default` (since 2.2 — before that both halves were missed and the
   dark colours dropped out, so a dark-theme failure could pass); a custom theme variant is not graded. `{ThemeResource Key}` is read like `{DynamicResource Key}`, and since 1.8 so is a
   namespace-prefixed one (`{ui:ThemeResource Key}` — WPF-UI declares the extension in its own namespace;
   without this, every background and foreground in such a project was "only knowable at runtime", and
   Bloxstrap audited 0 pairs). In a project that uses
   `{ThemeResource`, **WinUI's own Fluent theme resources** (`TextFillColorPrimaryBrush`,
   `SolidBackgroundFillColorBaseBrush`, the older `SystemControl…` brushes — 557 brushes in all) are filled in with the
   framework's default dark and light values wherever the project doesn't define the key itself; the project's own
   definition always wins. Keys that follow the user's Windows accent colour (`AccentFillColorDefaultBrush`,
   `SystemAccentColor…`) are not guessed — they stay `bound-or-gradient`. The table comes from microsoft/microsoft-ui-xaml
   (MIT, see THIRD-PARTY-NOTICES.md); the commit is named on the palette line. WPF projects are not affected.
   A page's background usually comes from the window (Mica or the default page brush), which the tool can't see —
   set `rootBackground` for that.
   **Theme libraries:** a project that references WPF-UI, MaterialDesignInXamlToolkit or HandyControl gets that
   library's built-in theme colours the same way (310 / 155 / 27 brushes, read from each library's own theme files
   at a pinned commit, MIT). Same rules: only for the projects that reference it, lowest layer, the project's own
   definition always wins, accent-derived keys are not guessed, high-contrast themes are not included, and the
   palette line names the commit. Measured on a public WPF-UI app (Bloxstrap): unresolvable keys 111 → 37, and with
   `rootBackground` set as the tool now suggests, 0 graded pairs → 55 at 46.2% coverage.
   **MahApps.Metro has no such table on purpose:** its theme files are generated at build time (1077 keys, 112
   placeholders), so its repository holds no file with real colours, and the values depend on the accent the app
   merged. Guessing them is exactly what this tool doesn't do — MahApps projects get the `rootBackground` hint,
   measured at 9.4% → 83.5% coverage on a real one.
   **Aliases** — `<StaticResource x:Key="A" ResourceKey="B"/>` (also the `DynamicResource` / `ThemeResource` elements) —
   are followed per theme, through chains, and after WinUI's defaults are in, so an alias to a framework key resolves;
   one whose target can't be found is `unknown-palette-key` naming the target. A **colour key inside a brush**
   (`<SolidColorBrush Color="{DynamicResource FgColor}"/>`) is looked up in the dictionaries' `Color` definitions, per theme.
2. **Theme pair** — one `DarkTheme.xaml` × one `LightTheme.xaml`, keys overlapping ≥ 50%
3. **C# source of truth** — `("Key", "#dark", "#light")` tuple arrays
   (beats a single-theme XAML copy: a source that provides both themes wins)
4. **Merged dictionaries, single theme** — same union as (1), but only one value per key
5. **Single theme file** — one resource dictionary, both columns get the same value
6. **Nothing found** — falls back to hardcoded colors only, and **says so loudly**

(1) and (2) both report as palette mode `pair`; (4) and (5) as `single`. In a repo with two or
more `<Application>` roots (typically `App.xaml`), the merged paths (1) and (4) additionally
resolve each application subtree against its own palette; files outside every application use only
the shared area's own dictionaries (a key that only an application defines is reported as
`unknown-palette-key` there — its value depends on the host app). A path below the scanned root
with a folder (or file) named exactly `test`, `sample`, `demo`, `example` or `spec` — singular or
plural, digits allowed (`Tests2`) — or one whose last word is `Tests`/`Test`/`Specs` (`MyApp.Tests`,
`UnitTests`, `e2e-tests`; below the top level also `Fixtures`/`Mocks`) is never taken as a palette
source (XAML dictionary or C# tuple file) or an application root; its XAML is still audited.
`ExampleCorp.Core`, `TestRunner.UI`, `DemoScene` or `Contoso.Demographics` don't count. When nothing
else is found, the palette line names the files it skipped this way and how to point the config at
them.

Wrong guess? Override with `xamlcontrast.config.json` —
[schema](https://github.com/HSU-YU-MING/cornhsu-xamlcontrast/blob/main/docs/config-schema.md) (zh-Hant; the JSON example at the top is self-explanatory).
A property name the tool doesn't know (a typo such as `strictPallete`) is a config error
(exit 2) that names it, rather than silently ignored.
If your app is built on a theme library (MahApps, HandyControl, MaterialDesign…), the palette
is usually found fine but the window background isn't — see
[`rootBackground`](#json-output) below; the tool tells you this when it happens.

## Auditing what the app actually drew

Static analysis reads the colour a style *declares*. Sometimes that colour never reaches the screen.
A reporter audited their WPF front end with 1.8.3: 757 pairs, all passing. In the running app the
accent button was black text on purple — 2.66:1. The tool had not miscalculated; it was grading a
colour that **could not be drawn**. 1.10 and 1.11 closed the two rules behind that report. This is
the other half: grade what a test actually measured on screen.

`--screen <file>` reads a screen recording in the [shared screen format](schemas/screen.schema.json)
— a JSON file another tool writes while the app is running, carrying each control's composited
foreground and background. **XamlContrast never starts your app, and never takes a screenshot**;
it only reads the export. Give one file per theme.

```bash
xamlcontrast --screen screen-light.json --screen screen-dark.json \
             --expect-fingerprint fingerprint.json --expectations expectations.json
```

Run against the sample recording `samples/shared-screens/colours-measured.json` (one file, light theme only):

```text
scenario preferences: 1 required control(s) present in every recording
screen preferences: 1 theme(s) measured (light)
measured: 2 pair(s) graded, 2 not graded
  !! FAIL cancel  2.81:1 (needs 4.5)  #9A9A9A on #FFFFFF  [light]  one theme only  font size not measured
  not graded:
    background-not-uniform        1  hero
    colour-read-failed            1  legend
coverage: 50.0% of the controls were graded (2 of 4)
```

`--expect-fingerprint` is **required**. The fingerprint names the app commit, the exporter version
and the hash of every audited input; supply it independently of the build and the exporter. Without
it a changed number cannot be attributed to the tool or to the app, and exit 3 stops meaning anything.

`--expectations` is **required** too, and it guards something the fingerprint cannot. The recording
comes from the exporter, and the exporter also decides how many controls to put in it; leave one out
and this tool simply sees nothing for that control. So the controls that must be present are named in
a version-controlled scenario list, and a recording missing one is exit 3.

The coverage floor does not catch that, and not by accident: drop a control that could not be
measured and coverage **goes up** -- measured on the sample above, 50.0% to 66.7%. A shorter
recording can look better by that metric. So the list must have `requiredControls` and
`"scenarioFormatVersion": 1`, as the shared scenario schema requires: a list without either, or with
another version, is exit 2 (since 2.5; before that it was accepted). Writing `"requiredControls": []`
names none on purpose; it is accepted, and the first line of the report says so, so you can see that
nothing is checking. A `controls` entry that only has another tool's fields (`ellipsisAllowed`,
`singleLine`) is not an error: this tool's field is missing, so it takes the strict default.

Coverage counts **controls**, once per screen however many themes were measured, and a control counts
as graded only if **every** recording that has it graded it: a theme that could not be read is never
covered by another theme that could. (Its pair is still graded and gated from the themes that were
read.) Before 2.5 the not-graded side was counted once per recording against merged pairs, so measuring
a second, fully readable theme lowered coverage (the sample above, recorded in two themes, went from
50.0% to 33.3% and exit 3), while a second theme that could not be read at all left it at 50%.
The read errors name which file could not be read -- the screen data, the expected fingerprint or the
scenario list -- and the exit-3 reasons are translated under `--lang zh-Hant` like the static entry's.

A control with **no text and no colour measurement** -- a colour swatch, a slider, an image-only
button -- is left out of coverage and counted out loud instead
(`left out of coverage: N control(s) with no text and no colour measurement …`, and a line in the HTML
report's coverage card). There is no text there to grade, so counting it as a miss would push a
screen of pictures under the floor by itself. "No text" is only believed when the recording measured
text at all (at least one control carries a `text` section); in a recording that never measures text,
a missing `text` only means it was not measured, so the control stays in coverage as before. A
control the scenario list names in `requiredControls` always stays in, and so does one that another
theme of the same screen did measure a colour for.

The same list is where you declare **which contrast requirement a control's text is under**, with
`controls.<id>.textContrast`:

```json
{
  "scenarioFormatVersion": 1,
  "scenario": "preferences",
  "requiredControls": ["save", "cancel"],
  "controls": {
    "statusIcon": { "textContrast": "non-text" },
    "wordmark":   { "textContrast": "exempt-logotype" }
  }
}
```

`required` (the default) grades against the text thresholds. `non-text` uses the fixed 3:1 of WCAG
1.4.11 and does **not** follow `--config` thresholds. `exempt-inactive`, `exempt-decorative` and
`exempt-logotype` set no threshold at all.

This entry needs the field because it only ever sees **pixels and a control id**: it cannot tell an
icon font from text, cannot see a disabled-state trigger, and cannot see a suppression comment --
so none of the three exemptions the static entry honours can be expressed here. Measured on two real
apps, the disabled-state trigger alone exempts 37 and 20 pairs; through this entry every one of them
would be a hard fail.

Three things follow from that, and each one is deliberate:

- **A missing file, a missing control and a missing field all mean `required`.** Missing any layer
  never relaxes the gate.
- **A value this version does not know is exit 2**, not "treated as unset". Silently dropping an
  exemption a reviewer approved leaves the gate firing with no way to turn it off, and a gate like
  that gets switched off.
- **Exempt pairs are still counted and still printed.** PR review is the only thing enforcing this
  field, so an exemption nobody sees is an exemption nobody reviews. The three exempt values are
  kept apart for the same reason: they call for the same action but carry different credibility.

The field is **rejected** in the screen data itself. Let an exporter declare its own exemptions and
the thing being measured decides whether it passes.

What the screen data may carry is `"enabled": false`: the control was disabled when it was measured
(format rule 1.12). That is an **observation**, not a policy -- the same thing the static entry reads
from an `IsEnabled=False` trigger, seen in the running app -- so its contrast is not graded (WCAG 1.4.3
sets no minimum for an inactive control), it still counts as graded, and **how many were skipped is
always printed**. When a control is merged across themes it is skipped only if **every** recording says
`false`; one that leaves the field out (read as enabled) or says `true` keeps it graded.

### What is graded, and what is not

Only a `colourMeasurement` section whose `state` is `measured` is graded — it carries `composited: true`
and says the background came from a text-hidden capture. Everything else is counted, by reason, and
printed:

| not graded | why |
|---|---|
| `background-not-uniform` | a gradient or an image under the text — there is no one background colour to report |
| `runs-disagree` | the runs inside one control measured differently; picking one would be deciding for you |
| `colour-read-failed` | the capture did not produce an answer |
| `no-colour-measurement` | this exporter does not measure colours. A missing section is **not** a failed capture |
| `uncomposited-colours` | only the format's older `foreground`/`background` pair. Those accept eight-digit values with alpha, and nothing in the format says whether a value was composited — compositing twice and not compositing at all both produce a plausible, wrong ratio |
| `threshold-needs-font-size` | the font size was not measured and the large-text and normal-text thresholds disagree about whether this pair clears the gate. The 3.0–4.5 band is exactly where guessing either way is wrong |

The last one is narrower than it sounds: under the default gate (`warn`) a 2.81:1 pair is blocked
whichever threshold applies, so it is graded. Export the format's `text` section and nothing lands here.

The exit codes are the same contract as the static entry (0 pass, 1 below the gate, 2 input error,
3 result can't be trusted), and so is the coverage floor: capture failures lower coverage rather than
each forcing exit 3 on its own. Measured across three real apps, 4 of 20, 19 of 99 and 282 of 350
controls could not be graded — a gate that fires on one of those would fire every day and then be
switched off.

The thresholds, `failOn` and `minCoverage` come from a config as in the static entry. This entry has
no project root, so without `--config` it reads `xamlcontrast.config.json` **in the current folder**,
if there is one. A config that cannot be used — from either place — is exit 2.

### An HTML report; not yet: the other reports and baselines

`--html <file>` (since 2.7) writes a single-file HTML report: one section per recording (platform,
language, theme, scenario, control state, scale) with every pair's foreground and background swatches,
ratio, threshold and that recording's verdict, and every control that was not graded with its reason
and sample box -- so a pair that fails in only one combination shows as such. HTML is for people and
is not frozen, so it can have a shape of its own.

`--json`, `--sarif`, `--md`, `--baseline` and `--write-baseline` are refused with exit 2 rather than
silently ignored. Those are
frozen surfaces (`schemaVersion` 6) whose shape the measured result does not share: it has no XAML
file or line, no palette, no dark/light column. Filling those fields with placeholders, or forking
the frozen shape, would both be worse than saying "not yet".

## CI

```bash
xamlcontrast src/MyApp --json report.json          # exit 1 on any pair below AA
xamlcontrast src/MyApp --fail-on fail              # looser: only pairs below the fail line block
xamlcontrast src/MyApp --sarif audit.sarif         # GitHub code scanning format
xamlcontrast src/MyApp --md report.md              # Markdown report (for a PR comment)
xamlcontrast src/MyApp --html report.html          # self-contained HTML report with colour swatches
xamlcontrast src/MyApp --msbuild                   # also as MSBuild diagnostics (Visual Studio Error List)
```

Exit codes:

| code | meaning |
|---|---|
| `0` | pass |
| `1` | pairs below the gate — any `fail` or `warn` by default (only `fail` with `--fail-on fail`), or new / worsened pairs vs `--baseline` (with `--fail-on-new-unresolved`, also more unresolved pairs than the baseline recorded) |
| `2` | usage, configuration or input-file error — bad flags, invalid config, a report or baseline file that can't be written or read |
| `3` | **the result can't be trusted** — zero pairs resolved (an empty scan is not a pass), coverage below `--min-coverage`, a degraded palette with `--strict-palette`, or fewer than `--min-coverage` % of the XAML files parsed (2.5; a file that can't be parsed is in neither side of the coverage ratio, so coverage alone can't see it) |

The gate is `--fail-on`, else the config's `failOn`, else `warn`. The four trust checks run before
either baseline mode, so a broken palette can't pass itself off as paid-off debt.

### Adopting on an existing project (baseline ratchet)

A gate that's red on day one gets turned off. Freeze the current debt once — every pair below
AA — then only block new or worsened pairs; debt may only shrink:

```bash
xamlcontrast src/MyApp --write-baseline xamlcontrast-baseline.json   # once; commit the file
xamlcontrast src/MyApp --baseline xamlcontrast-baseline.json         # in CI
```

Both flags take a path, and they can't be combined. Baseline keys contain no line numbers (lines
drift) but do record the worst ratio (so palette drift — same key, darker value — still gets
caught). The file carries a `schemaVersion` and a `keyVersion`; one with a missing field, one
written by 0.x, or one whose keys an older version generated (a later release may change how keys
are spelled) is refused (exit 2) with a note to regenerate it — rather than reporting every known
pair as NEW.

**Pairs the tool can't see.** The ratchet compares graded pairs, and an unresolved pair is never
graded. So turning a known failure into `Foreground="{Binding …}"` reads as paid-off debt, and a new
binding or a key missing from the palette passes in silence — until overall coverage drops below
`--min-coverage`. From 1.3 the baseline also records the unresolved pairs (by file, reason and value;
no line numbers), and `--fail-on-new-unresolved` — or `"failOnNewUnresolved": true` in
`xamlcontrast.config.json`, which is the way to turn it on in the GitHub Action — fails the run when
there are more of them than recorded:

```bash
xamlcontrast src/MyApp --baseline xamlcontrast-baseline.json --fail-on-new-unresolved
```

```
baseline: known debt 12, paid off 1 (debt may only shrink)
baseline: unresolved known 40, resolved 0, new 1
  NEW unresolved: Views/Main.xaml:57 bound-or-gradient {Binding StatusBrush}
exit 1: 1 new unresolved pair(s) vs baseline
```

It's off by default (changing a default waits for 3.0); without it, the same line still reports the
count with `(not gated)`. The flag needs `--baseline`. A baseline written before 1.3 has no record of
unresolved pairs, so turning the check on with one is refused (exit 2) — regenerate it with
`--write-baseline` on a passing build. In `--json`, every `unresolvedSites[]` entry carries
`baseline` (`known` / `new` / `worsened`).

### Suppressing intentional low contrast

```xml
<!-- xamlcontrast-ignore: watermark, intentionally faint -->
<TextBlock Opacity="0.4" Text="DRAFT" ... />
<!-- xamlcontrast-ignore: icon play button -->
<TextBlock Text="▶" ... />
```

If one fits, **start the reason with a keyword**: `icon`, `state-only`, `watermark` or `decorative` —
anything else counts as `other`. Only the first word is read (up to a space or `,` `:` `;` `(` or a
dash), in any case, and it must be the whole word (`icons` is `other`). It changes nothing about what
is suppressed; from 1.2 the [anonymous usage statistics](#anonymous-usage-statistics) count suppressed
pairs per keyword — the reason text itself is never sent.

The reason is **required** — a bare `<!-- xamlcontrast-ignore -->` is invalid and warned about
(the pair is still reported). The marker has to be exact — lowercase, a colon, the reason on the
same line. A misspelled one (wrong case, a colon with nothing after it, a missing colon, a reason
that wraps onto a second line) does not suppress anything and is warned about the same way
(`summary.invalidIgnores`). From 1.9, other comments may sit between the marker and its element — the
ignore comments of several tools can be stacked in any order — but not another element or text; a
marker in front of text or a commented-out element is warned about too. On a container, the marker covers everything inside it — its elements
and the `Style` definitions in its `Resources`. Suppressed pairs are counted in
`summary.suppressed`; nothing disappears silently.

### Narrowing the scan

Three flags, aligned with the other three tools in the set:

```bash
xamlcontrast src/MyApp --exclude Legacy --exclude .Designer    # don't audit these
xamlcontrast src/MyApp --only Views/Dialogs                    # audit only these
xamlcontrast src/MyApp --config ci/strict.json                 # config from elsewhere
```

`--exclude <fragment>` skips XAML whose project-relative path contains the fragment (repeatable,
case-insensitive); `"exclude": []` in the config does the same and the flag adds to it.
`--only <file|folder>` audits only what you name (repeatable). Both can be given together.

**They filter what gets audited, not what gets read.** Palette detection, the named-style index and
the converter index still scan the whole project, so excluding `Themes/` does **not** make the
colours it defines unresolvable — if it did, coverage would collapse quietly and you would think you
had merely skipped a folder.

The flag's name is shared across the four tools, its meaning is not: XamlKeys' and XamlFit's
`--exclude` do not read the excluded files at all, styles included, so the same value can leave this
tool grading styles the other two never saw. The differences between the four are listed in
[four-tools.md](https://github.com/HSU-YU-MING/cornhsu-xamla11y/blob/main/docs/four-tools.md).

Two consequences worth knowing:

- A named style is graded **where it is defined**, not at each element that uses it (otherwise one
  style would be reported once per use site). So excluding a shared styles folder means the styles in
  it are not audited this run, even though the screens using them still are. `summary.files` shows it.
- Filtering everything away is **exit 3**, not a pass: zero resolved pairs means the result can't be
  trusted. An `--only` value that matches no XAML file is **exit 2** — a typo must not turn into a
  green run with no findings.

`--config <path>` reads the config from somewhere other than `<project-root>/xamlcontrast.config.json`
— useful when CI wants a stricter gate than the one committed next to the code. A path that does not
exist is an error, not a silent fall back to defaults: a config that quietly fails to load means you
think you changed the standard when you didn't.

### Asking what it checks

```bash
xamlcontrast --rules
```

No project root, nothing audited. It prints the thresholds and then three sections that answer three
different questions, which is why they are not one table:

- **category** — is this pair's contrast enough (`fail`, `warn`, `ok`, `decorative`);
- **symmetry** — would switching theme fix it (`both-low`, `dark-fails`, `light-fails`,
  `single-theme`), printed with the warning that symmetry is **not** evidence of intent. Both themes
  being equally bad just means both are bad;
- **unresolved** — the 13 reasons a pair can go **ungraded**, each marked `[fix]` (resolvable in your
  project) or `[hard]` (where static analysis stops). This section gets the same room as the other
  two, because "not graded" is the thing most easily misread as "fine".

`--rules --lang zh-Hant` prints the whole catalogue in Traditional Chinese. The slugs stay English,
and so do `[fix]`/`[hard]`, the option names, the framework names and `XC0001`: those are the
outward names `--json`, SARIF, baseline keys and CI scripts match on, and the columns are aligned
around them.

It prints the thresholds of the config it finds: `--config <path>` if you give one, otherwise
`xamlcontrast.config.json` **in the current folder** if there is one (`--rules` has no project root to
look next to), otherwise the defaults. If they differ from the defaults, it **drops the WCAG 1.4.3 reference** and says the run is no longer an AA result. Raising the
threshold to 7.0 would otherwise print `WCAG 1.4.3 (AA)` next to a AAA number; lowering it is worse,
because the report would carry AA's name while being looser than AA.

It takes `--config` and `--lang` and nothing else. Every audit input is rejected rather than ignored:
`xamlcontrast --rules --json r.json` is exit 2, not a rule listing plus a report you never got, and so
are the gate flags (`--fail-on`, `--min-coverage`, `--strict-palette`, …) since 2.5 — before that
they were quietly ignored, which printed a catalogue that did not reflect them.

### Visual Studio Error List (MSBuild)

`--msbuild` also prints every pair below AA as a standard MSBuild diagnostic, so running the CLI in your build puts
them in Visual Studio's Error List — double-click one to jump to the line. No extension to install. Add this to the
app's `.csproj` (the tool must be on `PATH`, or use `dotnet xamlcontrast` with a local tool manifest):

```xml
<Target Name="XamlContrast" AfterTargets="Build">
  <Exec Command="xamlcontrast &quot;$(MSBuildProjectDirectory)&quot; --msbuild" IgnoreExitCode="true" StandardOutputImportance="low">
    <Output TaskParameter="ExitCode" PropertyName="XamlContrastExitCode" />
  </Exec>
  <Error Condition="'$(XamlContrastExitCode)' == '2'" Text="XamlContrast could not run (exit 2) — see the build output" />
</Target>
```

| Code | Kind | Means |
|---|---|---|
| `XC0001` | error | A pair the gate blocks: any `fail` or `warn` by default (`fail` only with `--fail-on fail`); with `--baseline`, only new or worse pairs |
| `XC0002` | warning | Below AA but not blocked this run: a `warn` under `--fail-on fail`, known debt in the baseline, everything under `--write-baseline` |
| `XC0003` | error | The result can't be trusted (exit 3) — otherwise the build would pass while the tool saw nothing |

The build fails when there is an error, and passes with warnings. A usage or config error (exit 2) prints no
diagnostic, which is what the `<Error>` line is for. Other flags (`--baseline`, `--fail-on`, `--min-coverage`) work as
usual; add them to the `Command`. `IgnoreExitCode` keeps MSBuild from adding a second, generic "exited with code 1"
error, and `StandardOutputImportance="low"` hides the console report from the normal build output.

### GitHub Action

```yaml
# .github/workflows/contrast.yml (in your project)
name: Contrast
on: [pull_request]
jobs:
  xamlcontrast:
    runs-on: ubuntu-latest        # the analysis is pure XML — no Windows needed
    permissions:
      contents: read
      pull-requests: write        # lets the action post the audit report as a PR comment
      # security-events: write    # only if you also pass `sarif: true`
    steps:
      - uses: actions/checkout@v7
      - uses: HSU-YU-MING/cornhsu-xamlcontrast@v2   # follows the latest 2.x
        with:
          root: src/MyApp
          # version: 2.7.0        # optional: pin the tool exactly; empty installs the latest 2.x
```

> **`pull-requests: write` is what makes the PR comment work.** Without it that step gets a 403.
> It is deliberately `continue-on-error`, so the run still gates correctly and you only lose the
> comment — but the failure is quiet, so it is worth getting right the first time.
> (Forked PRs get a read-only token regardless; that case is expected and not a misconfiguration.)

Failing pairs show up as inline annotations on the PR, and the audit report is posted as a
PR comment that updates in place instead of piling up. Alongside the findings table, the comment
lists what was **not** evaluated — exemptions, suppressions, parse failures, degraded palette
detection — because the real risk with an audit tool is not missing a finding, it is falsely
reporting health.

Annotations follow the gate: pairs it blocks are errors, warns it lets through (`fail-on: fail`)
are warnings, and known debt in baseline mode is a notice.

The JSON, Markdown and HTML reports are uploaded as the run's `xamlcontrast-report` artifact — open
`xamlcontrast-report.html` from it for colour swatches of every failing pair ([HTML report](#html-report)).

Inputs: `root` (required), `working-directory`, `version` (empty = the latest 2.x), `fail-on`
(`warn` / `fail`; empty = the config's `failOn`, else `warn`), `min-coverage` (empty = the config's
`minCoverage`, else 50), `baseline`, `strict-palette`, `comment` (turn off the PR comment),
`upload-report`, `sarif`, `share-stats` (default `true`; `false` sends no
[anonymous usage statistics](#anonymous-usage-statistics) and says so in the job summary), `artifact-name`
(default `xamlcontrast-report`). The switches take `true` or
`false`; an unknown value fails the job and names the input instead of quietly falling back to the
default. `root` and `baseline` must not start with `-` (write `./-name`).

The tool is installed from an empty folder under `$RUNNER_TEMP`, so a `nuget.config` in the repository
— which, on a pull request, is the branch being audited — does not decide where the tool comes from
(since 2.5). It is installed from the machine's and the user's NuGet sources, which on a GitHub-hosted
runner means nuget.org. To install from a feed of your own, add it to the user-level config in an
earlier step (`~/.nuget/NuGet/NuGet.Config`, or `%APPDATA%\NuGet\NuGet.Config` on Windows — for example
`dotnet nuget add source <url> --name <name> --configfile <that file>`), not to the repository.

**Running the action more than once in a workflow run** (a matrix, or two calls in one job)? Give
each call its own `artifact-name` — it names the uploaded artifact and keys the PR comment, so each
name keeps its own comment. With `sarif: true`, a non-default name is also passed as the code-scanning
`category`, so the two analyses don't replace each other. Same name twice means the second upload
collides and the comments (and SARIF analyses) overwrite each other.

### Push to a Parity dashboard (experimental)

`--push` uploads a report the audit already wrote to a [Parity](https://github.com/HSU-YU-MING/cornhsu-parity)
team dashboard (`Parity.Server`, which you host). It never audits — run the audit with `--json <file>`
first, then push that file:

```bash
xamlcontrast src/MyApp --json report.json                              # the audit — the report stays on this machine
xamlcontrast --push report.json --server https://dashboard.example.com  # needs XAMLCONTRAST_TOKEN in the environment
```

- **What it sends:** one `POST {server}/api/runs` whose body is the report file exactly as `--json`
  wrote it — file paths relative to the scanned root, line numbers, element names, colour values and
  keys, counts. Look at the file before your first push if that matters to you. As headers: the token,
  the commit (`--commit`, else `GITHUB_SHA`), the branch (`--branch`, else `GITHUB_HEAD_REF`, else
  `GITHUB_REF_NAME`), the actor and repository URL on GitHub Actions, and the gate from the report's
  `exitCode` (0 = pass, 1 or 3 = fail).
- **Environment:** `XAMLCONTRAST_SERVER` (or `--server`) is the dashboard's absolute `http`/`https`
  URL; `XAMLCONTRAST_TOKEN` is the project token the server's `create-project` command printed. There
  is deliberately no `--token` flag — flag values end up in shell history and CI logs.
- **Opt-in:** the report never leaves the machine unless you run `--push`; the audit's only request is
  the [anonymous usage statistics](#anonymous-usage-statistics) (counts only, and easy to turn off). The
  push goes only to the server you name and redirects are not followed, so the token
  is never forwarded elsewhere. Use `https`: over plain `http` the token travels unencrypted.
- **Exit codes:** `0` uploaded, `2` anything else — no token, a file that isn't an XamlContrast
  `schemaVersion` 6 report (checked before anything is sent), an unreachable server (60-second
  timeout) or an error reply. Never `1` or `3`; those are audit verdicts. `--push` together with a
  project root or any audit flag is a usage error.
- **Experimental:** the dashboard is not publicly deployed yet, so these flags, the environment
  variables, push-mode exit codes and the server protocol are outside the 2.x freeze and may change in
  a minor release. They join the freeze once the dashboard ships.

In a workflow, push after the action. The action leaves the tool on `PATH` and writes its JSON
report to `$RUNNER_TEMP/xamlcontrast-report.json` whenever the audit reaches a verdict (not on a usage
or configuration error, exit 2):

```yaml
      - uses: HSU-YU-MING/cornhsu-xamlcontrast@v2
        with:
          root: src/MyApp
      - name: Push to the dashboard (experimental)
        if: always()                # after a red gate too — that is the run worth seeing
        continue-on-error: true     # a dashboard outage, or a fork PR without secrets, doesn't fail the build
        shell: bash
        run: xamlcontrast --push "$RUNNER_TEMP/xamlcontrast-report.json"
        env:
          XAMLCONTRAST_SERVER: https://dashboard.example.com
          XAMLCONTRAST_TOKEN: ${{ secrets.XAMLCONTRAST_TOKEN }}
```

On GitHub Actions the step also appends a dashboard link to the job summary. On `pull_request` events
`GITHUB_SHA` is the merge commit, not the PR head; pass `--commit` to record another one. Calling the
action more than once in a job? Push after each call — the next call replaces the report file.

## JSON output

`--json report.json` writes `schemaVersion` 6 — frozen for 2.x, with the shape published as
[`docs/report.schema.json`](https://github.com/HSU-YU-MING/cornhsu-xamlcontrast/blob/main/docs/report.schema.json).
Every field is always present: `null`, `[]` or `{}` when there's nothing to report. Within 2.x,
fields are only added and `schemaVersion` stays 6 — **ignore fields you don't know**. Some values
are **open sets** that a 2.x release may extend — the unresolved reasons (`unresolvedBy` keys,
`unresolvedSites[].reason`), `paletteMode`, `summary.failOn` and `findings[].theme` — so **accept values you don't know** there too; the schema
lists them as strings with the current values in their description.

- Top level: `toolVersion`, `exitCode` (the audit verdict: 0, 1 or 3), `summary`,
  `unresolvedSites`, `stateColorSites` (from 1.5: every `VisualStateManager` state colour found and
  deliberately not graded — `file`, `line`, `state`, `kind`, `property`, `target`), `findings`.
- `summary` carries the gate in effect (`failOn`, `minCoverage`, `strictPalette`, and from 1.3
  `failOnNewUnresolved`) and every
  degradation signal — `paletteDegraded`, `coverage`, `unresolved` (with `unresolvedBy`), `skipped`,
  `deadForeground`, `disabledExempt`, `suppressed`, `parseErrors` / `parseErrorFiles`,
  `invalidIgnoreCount` / `invalidIgnores`, `unknownKeys` — and, from 1.2, `converterPairs` (pairs
  graded through a converter's fixed colours; 0 unless you turn that on). If the tool couldn't see
  something, that fact is machine-readable.
- Each finding carries `file`, `line`, `element`, `fg`, `bg`, `ratioDark`, `ratioLight`, `colors`,
  `threshold`, `category`, `symmetry` (fail/warn; `null` otherwise), `isText`, `isLargeText`,
  `fontSize` (DIP, or `null`), `theme` and `baseline` (`known` / `new` / `worsened` for the pairs
  the gate blocks in `--baseline` mode). Suppressed pairs are counted in `summary`, not listed.
- `colors` (added in 1.1; `schemaVersion` stays 6) is what each ratio was computed on — the two opaque
  colours on screen, after compositing: the text colour already blended over its backdrop with its own
  alpha and the accumulated `Opacity`, the backdrop with its translucent layers blended. `fg` / `bg` say
  how the colours are *written*; `colors` says what they *are*:

  ```json
  "fg": "#FFFFFF ×0.5", "bg": "{Surface}", "ratioDark": 5.09, "ratioLight": 1,
  "colors": { "dark": { "fg": "#8E8E8E", "bg": "#1E1E1E" }, "light": { "fg": "#FFFFFF", "bg": "#FFFFFF" } }
  ```

  Recomputing the contrast of `colors.dark.fg` on `colors.dark.bg` gives exactly `ratioDark`. A theme is
  `null` exactly when its ratio is.

A pair that exists in **one theme only** (a style in a one-theme dictionary, or a use site whose
style resolves differently per theme — see palette detection above) has a ratio for that theme only:
`theme` says which (`"dark"` / `"light"`; `null` for pairs that exist in both), the other theme's
ratio and `colors` entry are `null`, and the console, Markdown, HTML, SARIF and Action annotations print
`n/a (dark theme only)` instead of a number. Failing and warning ones also read `symmetry: single-theme`.
`skipped` counts only text you cannot see (transparent, alpha ≈ 0, `Opacity="0"`); a translucent
colour is composited and graded.

`unresolved` is broken down by cause in `summary.unresolvedBy`, because the total on its own
doesn't tell you whether anything can be done about it:

| reason | meaning |
|---|---|
| `no-ancestor-background` | nothing up the tree declares a background — often a root container relying on an app-level implicit style, or vector artwork in a resource dictionary |
| `bound-or-gradient` | the colour comes from `{Binding}` / `{TemplateBinding}` / a gradient or image brush — only knowable at runtime. Also anything else the tool can't read as a colour (every WPF colour literal — `#RGB`, `#ARGB`, `#RRGGBB`, `#AARRGGBB`, the named colours, and `{x:Static Colors.Red}` / `{x:Static Brushes.Red}` — is read; `{x:Static SystemColors.…}` follows the operating system's theme and high-contrast setting, and a static member of your own class needs C#, so both stay here) |
| `unknown-palette-key` | the resource key isn't in the detected palette — a typo, or palette detection missed a file |
| `translucent-uncomposited` | a transparent or translucent background with nothing underneath to composite against — a translucent `Background` with no background above it, a style's own `Background="Transparent"` at its definition when no use site grades it (a named style no element references with `Style=`, or an implicit style for a type the project has no element of; both implicit and referenced styles are graded where they are used instead), or an `Opacity`-faded layer over nothing. `rootBackground` (below) fixes the first kind |
| `same-brush-pair` | a style sets `Foreground` and `Background` to the *same* brush — the Material template-opacity idiom (the template paints the background at 10–12% opacity as a tint); literally 1:1, not at runtime, and the opacity animation is invisible statically |
| `over-sibling-content` | the text sits on a sibling `Image`/media element in the same Grid cell — the real backdrop is a picture, unknowable statically; pairing with the ancestor background would fabricate a ratio. Since 1.8 this also covers an `Image` sibling **inside a control template**, which used to fall through to whatever the picture covers |
| `in-style-template` | a text element with its own `Foreground` inside a style's `Template` setter (`<Setter Property="Template"><Setter.Value><ControlTemplate>`) — not graded yet (see Known limitations), counted so the gap shows in coverage |
| `unknown-style-key` | the palette comes from separate dark and light dictionaries, and the element's style — `Style="{StaticResource K}"`, or a `BasedOn` in its chain — is defined in only one of them, so how the element looks in the other theme is unknown; the value is the style key. The element is counted even when the derived style adds nothing colour-related (an inline `<Button.Style>` based on `K` that only sets `Margin`, or only has a `DataTrigger` on `Visibility`): what is unknown is the base. Before 1.2 this was counted as `unknown-palette-key`; a `BasedOn` that set a colour was graded against the background behind the element instead, and one that set none was not counted at all — neither a pair nor an unresolved — so coming from 1.1 you can gain one unresolved per such element while the graded pairs stay the same. There is no config switch for this: a style defined in a dictionary named *dark* or *light* belongs to that theme. If the style is really shared (the other theme only overrides the brushes), move it to a dictionary without a theme word in its name |
| `template-painted` | the text sits on a layer **inside** the control's template whose colour isn't knowable statically: it comes from a host property nobody set (a library control's default, which lives in C#), that layer's own background is a binding or gradient, or a trigger repainted it and that layer can't be placed (the trigger swaps the whole `Template`, the visual comes from another template, the element carries its own `Template`, the template offers no content position to compare against, or the repainted value is a gradient or a binding). The ancestor's colour is **not** a fallback here — the template painted over it. New in 1.6; before that these were graded against a background the repaint covers. A repaint of an element that *is* on the chain beneath the text is resolved and does not land here, and since 1.8 so is a repaint that touches **no** content position's chain at all — it isn't under this text, so the backdrop stands |
| `inherited-foreground` | a text element has its own `Style`, and neither that chain (`BasedOn` and triggers included) nor the element sets `Foreground` — so the colour is inherited from an ancestor and finally from the control's system default (`ControlText`). An element with its own `Style` takes **no** implicit style, so a project-wide implicit `TextBlock` style does not supply it either. The tool models neither inheritance nor control defaults, so the pair isn't graded; the value names the style to fix (`TextBlock⊕Style[inline]`, `TextBlock⊕Style[Caption]`). New in 1.10 — before that these sites produced **nothing at all**: no finding, no unresolved entry, no effect on coverage. The shape that prompted it rendered near-black on `#1A1A1A` at 1.21:1 while the report said every pair passed. A text element with **no** style at all is not counted yet (same problem, one level wider — see Known limitations) |
| `content-style-trigger` | the host's string content is painted by a `TextBlock` the `ContentPresenter` generates, and the implicit style that element picks up has a **trigger of its own** that sets `Foreground` — which state holds at runtime isn't knowable statically (the condition is usually a binding). New in 1.11: grading the pre-trigger setter reported a fail against code that was **already correct** — the shape that prompted it flips the ink to white on an accent button through a `DataTrigger`, renders at 6.93:1, and 1.10 still called it 2.66:1. The value names the style to look at (`Style[implicit TextBlock]`). A trigger that only fires on `IsEnabled=False` doesn't count: that state is exempt from WCAG 1.4.3 anyway |
| `bound-content` | the host's `Content`/`Header` is a markup extension — `{Binding Label}`, `{x:Static res:Strings.Go}`, `{DynamicResource GoText}` — **and** the project has an implicit style that would repaint string content in a different colour. A string makes `ContentPresenter` generate a `TextBlock`, so the implicit style applies; a whole subtree does not, so the colour stays inherited from the host. The two answers differ and can't be told apart statically, so the pair isn't graded and the value is the content expression. New in 1.11 — before that the host's declared colour was used, which **reported a pass** for text that renders in another colour. That matters most in localized projects, where every caption is `{x:Static res:Strings.…}`: the 1.10 rule only caught the few strings written straight into the markup. When the implicit style's colour **equals** the host's there is no ambiguity and the pair is graded as before; so is a host that declares its own `ContentTemplate` (the content is drawn by that template, not by a generated `TextBlock`) |
| `avalonia-selector` | an Avalonia selector style (`<Style Selector="^.Flat">`) may paint this layer, but which value it paints is not knowable statically: the selector cannot be read, several selectors disagree, it paints inside the control's template, or the `ControlTheme` is reached by name rather than by type. The ancestor's colour is **not** a fallback here, because that gives a confident ratio for a colour nobody sees at runtime. Pseudo-classes (`:pointerover`) are not counted: they are states, not the base appearance. New in 2.0 (see [Which frameworks it reads](#which-frameworks-it-reads)) |
| `too-many-states` | the style on this element has more trigger states, times content layers in its template, than the tool grades for one element (1024), so the element is recorded once here and not graded. A guard against a hostile branch: a style with T triggers used by E elements would otherwise produce E×T results. The 25 public projects in the corpus peak at 33 (MahApps' `MultiSelectionComboBox`, 11 states × 3 layers). It is not the first 1024 states graded and the rest dropped — that would hide their failures behind a report that looks complete. New in 2.6 |

`summary.coverage` is the share of pairs that resolved. **A run below `--min-coverage`
(default 50%) exits 3**, because a pass over a fraction of the project is not a pass — the same
principle as the non-configurable zero-pairs rule, which it generalises. Use
`--min-coverage 0` to opt out (`min-coverage: 0` in the Action, or `"minCoverage": 0` in
`xamlcontrast.config.json`).

Every unresolved pair is listed with its location: `--show-unresolved` prints
`file:line · reason · the value it got stuck on` (the background's value when the background is
what couldn't be resolved), and the JSON carries the same list in the top-level
`unresolvedSites` array (`file`, `line`, `reason`, `value`, and from 1.3 `baseline`: the verdict
against a baseline that records unresolved pairs, `null` otherwise). Unknown keys are additionally named
with counts (`summary.unknownKeys`, and the top ones on the console) — each one is a dead
resource reference, a typo, or a palette file detection missed, which makes this a free lint
even before any contrast math. Style keys are not palette keys: from 1.2 they are reported as
`unknown-style-key` and no longer listed in `summary.unknownKeys`.

**Expect the first run to stop at the coverage floor.** How much resolves depends on how the app
sets its colours. The four validation apps run at 73–96% (measured with 1.0: Kindling 95.8%,
QuillNest 89.4%, ZeroCel 73.4%; the fourth, Cornea, is a screen-capture overlay whose text sits on
nothing the tool can see — 0 pairs, exit 3). Public projects measured lower: applications 26–57%,
control libraries (MahApps.Metro, MaterialDesignInXaml, HandyControl) 5–19% — so **many projects
exit 3 out of the box**, below the 50% `--min-coverage` floor. That exit is the floor saying the result
doesn't represent the project, not a contrast verdict. Look at `unresolved by reason`:
`no-ancestor-background` dominating usually means a theme library supplies the window background —
declare it with `rootBackground` (below); `bound-or-gradient` dominating is the hard boundary of
static analysis (colours that flow through `{TemplateBinding}` and `{Binding}` exist only at runtime,
which is why control libraries resolve poorly) — lower the floor to what the project can reach
(`--min-coverage 20`, or `"minCoverage"` in the config) and treat the resolved subset as a sample.

**Apps built on a theme library** (MahApps.Metro, HandyControl, MaterialDesignInXamlToolkit,
WPF-UI…) are a special, fixable case: your window background *key* usually lives in your repo's
theme files, but the implicit style that connects it to your windows lives inside the NuGet package
— compiled into the assembly, invisible to static analysis. Declare it once in
`xamlcontrast.config.json`:

```json
{ "rootBackground": "MahApps.Brushes.ThemeBackground" }
```

Measured on NETworkManager (a MahApps app, 163 XAML files): **135 graded pairs at 9.4% coverage
became 1161 at 83.5%** with that one line, surfacing 249 failures the tool was previously blind to.
A key not present in the detected palette is a config error (exit 2), never a silent no-op — so the
hint checks first: it names the library it detected (from the pack URI, or `<BundledTheme/>` /
`<ControlsDictionary/>` / `<ThemesDictionary/>`) and prints the exact key when your theme files
declare one of that library's background keys. When they don't — the keys only exist inside the
package — it asks for a literal colour instead, and you run once per theme.

**Colours fixed inside a value converter** (opt-in, from 1.2). A toolbar button that changes colour
when selected is often written `Background="{Binding ActiveTool, Converter={StaticResource ActiveBrush}, ConverterParameter=Pen}"`,
with the colours hard-coded in C#; by default that is `bound-or-gradient`. Turn on

```json
{ "converters": { "constantBrushes": true } }
```

and the tool reads your `*.cs` for `IValueConverter` classes. If **every** return path of `Convert`
is a fixed brush — `Brushes.X`, `new SolidColorBrush(Colors.X)`, `Color.FromRgb` / `Color.FromArgb`
with literal numbers, or a `readonly` field or get-only property holding one — each of those colours
is graded once, like one state each; conditions are never evaluated, so nothing is guessed. The
background reads `ActiveBrush→On` (resource key → field). Anything else (a computed value,
`DependencyProperty.UnsetValue`, `Binding.DoNothing`, `null`, a property, a `FallbackValue`, text and
background both from converters) stays `bound-or-gradient`, and the console names each converter that
isn't fixed and why. `summary.converterPairs` counts the pairs graded this way. It is off by default
because reading `*.cs` for this widens the audit's scope, which 2.x only does when you ask.

**Borders and focus indicators of input controls** (opt-in, from 1.4 — WCAG 1.4.11 non-text contrast, 3:1).
A text box whose only outline is `#3A3A3A` on a `#1A1A1A` page is 1.53:1: the text inside passes, but you can't see
where to type. Turn on

```json
{ "nonText": { "uiComponents": true } }
```

and every `TextBox`, `PasswordBox`, `ComboBox`, `CheckBox`, `RadioButton`, `DatePicker`, `NumberBox` and
`AutoSuggestBox` (and controls whose names end in one of those) is graded on what makes it recognisable: its border or its
fill against what surrounds it, whichever contrasts more. The tool reads the control's own style, or its type's implicit
style when it has none, since that is where themes put the border. It also grades each state the control's own style
defines (checked, selected, focused), skipping hover and pressed, which WCAG doesn't require to be visible at all.
Disabled states are exempt and counted in `disabledExempt`. A control that sets `FocusVisualStyle` also has its focus
rectangle graded, against the control's fill, or against the surroundings when the rectangle is drawn outside the control
(a negative `Margin`). Each finding's `component` is `border`, `fill` or `focus-visual`, and
`summary.uiComponentPairs` counts these pairs. Not covered: buttons (their text identifies them), controls that set none
of these colours (the operating system's theme draws them), and WinUI's `VisualStateManager` states. Checked on the four
maintainer apps and the eight public WPF projects below: no text finding changes, and the new pairs it reports below 3:1
are base-state borders such as HandyControl's `#E0E0E0` on white (1.32:1). It is off by default because grading a new
kind of pair widens the audit's scope, which 2.x only does when you ask.

`--md report.md` writes the human-readable Markdown version — this is what the Action posts as a
PR comment, and you can use it directly too. Its first line is the verdict: **PASS** for exit 0,
**FAIL** for exit 1, and **NOT TRUSTWORTHY** for exit 3 (since 2.5; before that exit 3 also said FAIL,
which sent readers looking for violations that were not there).

### HTML report

`--html report.html` writes one self-contained page — inline CSS, no scripts, no external files — that
opens straight from a CI artifact (the Action uploads it as `xamlcontrast-report.html`). It shows:

- the verdict and why (exit 0, 1 or 3), and every degradation warning first — degraded palette
  detection, zero pairs, non-default thresholds, parse failures, invalid ignore comments;
- a summary: counts, coverage, the gate, palette mode and detection detail, and every not-evaluated
  counter (unresolved by reason, skipped, excluded, exempted, suppressed, parse errors) — zeros included;
- one card per `fail` and `warn` pair: location, element, foreground and background as written, and for
  each theme a swatch of the text colour and of the backdrop, a sample set in those two colours, the
  ratio, the hex values and whether it meets the threshold (category and pass/fail are always spelled
  out, never shown by colour alone);
- every unresolved pair with its reason and the value it got stuck on;
- the `ok` and `decorative` pairs, all of them, in collapsed sections.

The swatches are the JSON's `colors`. Everything taken from the scanned XAML is escaped, and the page's
Content-Security-Policy forbids scripts and external resources. It follows your light/dark setting. Like
the console and Markdown output, its layout is presentation rather than a frozen interface — programs
should read the JSON.

### Traditional Chinese output

`--lang zh-Hant` writes the console report, the Markdown summary (`--md`) and the HTML report
(`--html`) in Traditional Chinese. **The `--json`, `--sarif` and `--msbuild` output does not change,**
and neither do usage errors -- those are read by programs, and a consumer should not have to know
which language you picked. A language id this version does not have is a usage error (exit 2), not a
silent fall back to English.

Verdict slugs stay as they are in every language (`both-low`, `light-fails`, `no-ancestor-background`,
`fail` / `warn` / `ok` / `decorative`): they are identifiers, and the JSON report carries the same
values. The fixed-width table of failing pairs keeps its English column names (`fg=`, `bg=`, `dark=`,
`light=`, `need`) -- they are field names, and CJK characters are double width, so translating them
would break the alignment.

## Anonymous usage statistics

From 1.1, after each audit that reaches a verdict (exit 0, 1 or 3), XamlContrast sends **one** small
request to `https://stats.cornhsu.com/v1/xamlcontrast`. It is **on by default — in CI too** — and one
setting turns it off. It is used for academic research on what contrast problems in real XAML
apps look like, and only aggregate results are published; [stats.cornhsu.com](https://stats.cornhsu.com/) explains what is collected, what it is
used for and how long it is kept.

**What is sent** — counts and ranges, nothing else:

| field | what it is |
|---|---|
| `schema`, `tool`, `toolVersion` | `1`, `"xamlcontrast"`, the tool version (no build metadata) |
| `os` | `windows`, `linux`, `macos` or `other` |
| `ci` | whether `CI` or `GITHUB_ACTIONS` is `true` |
| `projectId` | `null` — unless *you* add one (below) |
| `data.exitCode` | the audit verdict: 0, 1 or 3 |
| `data.failOn` | the gate in effect: `warn` or `fail` |
| `data.paletteMode`, `data.paletteDegraded` | which palette detection path ran, and whether it degraded |
| `data.files`, `data.pairs`, `data.coverage` | how many files and pairs, and the coverage percentage |
| `data.counts` | how many pairs are `fail`, `warn`, `ok` and `decorative` |
| `data.unresolvedBy` | how many pairs are unresolved, per reason (the reasons in the table above) |
| `data.ratios` | non-decorative pairs counted by their worst ratio in six ranges: < 1.5, 1.5–2, 2–3, 3–4.5, 4.5–7, ≥ 7 |
| `data.symmetry` | from 1.2: `fail` and `warn` pairs counted by symmetry — `bothLow`, `darkFails`, `lightFails`, `singleTheme` (the four add up to `fail` + `warn`) |
| `data.suppressedBy` | from 1.2: pairs suppressed by `xamlcontrast-ignore`, counted by the reason's first word — `icon`, `state-only`, `watermark`, `decorative` or `other` ([above](#suppressing-intentional-low-contrast)); only the count, never the reason |
| `data.disabledExempt` | from 1.2: how many pairs were exempted as disabled controls (`summary.disabledExempt`) |

**What is never sent:** file names or paths, element, style or resource names, colour values, the text of
`xamlcontrast-ignore` reasons, the report,
your config, repository, user or machine names, or anything else from your project. The request carries
no User-Agent, cookies or custom headers. The collector stores no IP address (Cloudflare, which hosts it,
sees the connection the way any network provider does), keeps only the date it arrived, and rejects any
request with a field it doesn't expect.

**There is no ID unless you add one.** Without it, nothing links one run to another or to you — which
also means there is no way to find or delete "your" data individually. If you want your project's runs
grouped together, invent an ID (16–64 characters of `A-Z a-z 0-9 _ -`; don't derive it from your
repository's name) and put it in the config — a malformed one is a config error, exit 2:

```json
{ "stats": { "projectId": "pick-your-own-random-id-2026" } }
```

**Turn it off** — any one of these is enough:

- `DO_NOT_TRACK=1` — any value except `0` / `false`; it always wins
- `XAMLCONTRAST_SHARE_STATS=false`, or `CORNHSU_SHARE_STATS=false` (also covers the sibling tool
  Parity). Any value other than `1`, `true`, `yes` or `on` turns it off, so a typo errs toward not sending
- `"stats": { "share": false }` in `xamlcontrast.config.json`
- in the GitHub Action, `share-stats: false`

**See it before it's sent:** `xamlcontrast <root> --stats-preview` runs the audit as usual, sends
nothing, and prints to stderr the exact JSON it would send and whether — or why not — it would be sent
(`would not be sent: DO_NOT_TRACK is set`).

**What you'll see:** on your machine, a short notice on stderr the first time it sends (a marker file,
`cornhsu/xamlcontrast-stats-notice` in your user config folder — `%APPDATA%` on Windows, `~/.config` on
Linux — keeps it from repeating); in CI, one line on stderr on every run. **This action** also adds one
line to the job summary — the tool only does that when asked
(`XAMLCONTRAST_STATS_JOB_SUMMARY=true`, which the action sets), so calling `xamlcontrast` yourself in a
workflow leaves your job summary alone. Nothing goes to stdout, and nothing at all is printed when it
doesn't send.

**It never changes your run.** The request waits at most 3 seconds (1.5 to connect), is never retried or
redirected, and any failure is ignored silently — the exit code and every output are exactly what they
would be without it. Development builds — any version starting with `0.0.0-`, such as `0.0.0-dev` when you
build from source — never send.

## Validated against real products

Not "runs on a demo" — this tool found and drove fixes for **250+ real contrast issues
across three shipped WPF apps** (before/after audited by the tool itself, at the time of the
fixes — July 2026, the v0.1.0-era tool):

| project | before | after (July 2026) |
|---|---|---|
| CelFlow | 39 fail / 57 warn | **0** (21 disabled-state exempted) |
| Kindling | 41 fail / 14 warn | **0 real** (3 remaining, all verified false alarms of known classes) |
| QuillNest | 13 fail / 31 warn | **0 real** (7 fail / 1 warn remaining, same) |

The "after" column is a record of that moment, not a live figure. Audited by the 1.0 tool
(October 2026) the three read ZeroCel (formerly CelFlow) 1 fail / 6 warn, Kindling 1 fail / 1 warn,
QuillNest 2 fail / 1 warn — the new failures are real ones the earlier tool couldn't see, and the
one that disappeared had been graded against the wrong background (details in the CHANGELOG).

How that trust was earned — the highlights, with the full story in the
[development retrospective](https://github.com/HSU-YU-MING/cornhsu-xamlcontrast/blob/main/docs/開發歷程回顧.md) (zh-Hant):

- **Two independent implementations cross-verified.** At v0.1.0 the PowerShell prototype (the spec)
  and this .NET port agreed on every number across all four validation projects —
  down to each failing pair's `file:line` and the exit code. The prototype has been frozen
  since; the .NET port is regression-checked against its own frozen snapshots of three of those
  projects (`scripts/verify-baselines.ps1` — maintainer-only, the apps' source isn't public).
- **Every parsing rule came from a real false alarm or a real miss** — none were designed
  at a whiteboard. The 12th (template-root backgrounds) was found while verifying the
  fixes the tool itself had driven.
- **The tool produced eight "healthy-looking but wrong" reports during development.
  Each one is now a regression test.** The project's core rule, written in blood:
  **an audit tool's worst failure mode is not missing issues — it's false confidence.**
  Degradations must shout; nothing gets silently excused — exemptions, exclusions,
  suppressions, and parse failures are all counted and reported.
- **Remaining fails are named, not hidden**: every residual finding in the July 2026 table
  above mapped to a documented false-alarm class (see Known limitations) and is absorbed by
  the baseline ratchet on adoption.

## Which frameworks it reads

```bash
xamlcontrast --rules      # the frameworks section is in here, next to what it checks
```

| | |
|---|---|
| **reads** | WPF, WinUI/UWP, Avalonia, .NET MAUI |
| **found, named, not audited** | Xamarin.Forms |

Both `.xaml` and `.axaml` are scanned. `.axaml` is Avalonia's own extension — a tool that never
looks at it reports `files 0` for an Avalonia project, which reads exactly like *you pointed me at
the wrong folder*.

**One dialect is audited per run, and the report says which.** The dialect with more files wins;
a tie goes to WPF. Every file in another dialect is listed individually, so "not audited" never
looks like "audited and fine". Declare it yourself with `"dialect": "wpf"`, `"avalonia"` or `"maui"` in the
config file when a mixed project guesses wrong. Each number in the report is computed with that
dialect's semantics, which is why they are not mixed in one run.

The contrast maths itself is framework-independent: a hex colour pair computes the same anywhere.
What is not portable is everything around it — Avalonia's selector styles and `ControlTheme` are
another system, and a run that quietly used WPF's would get those positions wrong with nothing to
tell you so.

**What Avalonia support does and does not reach.** `<Style Selector="…">` styles are read, including
`^` nesting, classes and `ControlTheme`. Where the value a selector paints cannot be determined —
several selectors disagree, the selector cannot be read, it paints inside a template, or the
`ControlTheme` is reached by name rather than by type — the pair is reported as unresolved rather
than graded. **It is never attributed to an ancestor's background**, because that produces a
confident ratio for a colour that does not exist at runtime. Pseudo-classes (`:pointerover`) are
deliberately not treated as unknowns: they are states, not the base appearance.

Expect low resolved-pair coverage on an Avalonia **control library** — most of its colour lives in
`ControlTheme` and templates. That is the same shape as a WPF control library (MahApps resolves
3.9%, QuickLook 2.1%), not a failure specific to Avalonia.

Avalonia's built-in Fluent and Simple palettes are **deliberately not bundled** — this is a measured
decision, not a gap. Checked key by key against six Avalonia projects, such a table would supply
**2 keys across all five third-party projects** (SukiUI and Ursa: none at all), and the one key that
blocks the most positions resolves to `SystemAccentColor`, which the themes never define because the
operating system supplies it — so it would carry no value anyway. What limits coverage on an Avalonia
project is `ControlTheme` and template structure, not the built-in palette. Keys those themes define
and your project does not are reported as `unknown-palette-key`.

**What .NET MAUI support does and does not reach.** Each rule below was checked against the
dotnet/maui source, not carried over from WPF:

- `{AppThemeBinding}` resolves per theme: dark uses `Dark`, falling back to `Default`; light uses
  `Light`, falling back to `Default`. A side with neither is the platform default and is reported
  unresolved — it is never filled with the other theme's value.
- `TextColor` and `BackgroundColor` are the text and backdrop colours. A non-empty `Background` brush
  beats `BackgroundColor`, whether on the element or in its style; on a page, `BackgroundImageSource`
  beats `BackgroundColor`, so that backdrop is a picture and the pair is unresolved.
- A visual state's `Normal` colour is the base appearance and beats the element's own value —
  **except** the `Normal` state an implicit style declares itself, which MAUI ranks below a local value
  ([dotnet/maui#18103](https://github.com/dotnet/maui/issues/18103)).
- An app that sets `UserAppTheme` to one literal theme in code is graded in that theme only.
- Styles are scoped per `Application`: in a repo with many sample apps, one app's page style does not
  leak into another app's pages.
- Platform defaults (text and page colours differ between Android, iOS and Windows) are **never filled
  in**: text with no colour is not graded, and a backdrop nobody set is `no-ancestor-background`.

## Known limitations

Honest list — full blind-spot table with per-case evidence in the
[planning doc](https://github.com/HSU-YU-MING/cornhsu-xamlcontrast/blob/main/XamlContrast專案規畫書.md) (zh-Hant):

- Cross-element correlated triggers (same condition flips fg on one element, bg on another) — false alarms
- Trigger states are graded one at a time, never combined: a style whose `IsMouseOver` trigger sets
  the foreground and whose `IsPressed` trigger sets the background is graded as the pressed
  background with the normal foreground (what a keyboard press shows), not with the hover
  foreground a mouse press also has
- Sibling backdrops are resolved for full-cell siblings in a `Grid` cell (solid ones directly;
  translucent ones — through the brush's alpha or the element's own `Opacity` — composited; bound
  or gradient ones reported as unresolved), and text over a sibling `Image` is honestly
  `over-sibling-content`. In a custom `*Panel`, or a derived `*Canvas` / `*Grid`, whose layout the
  tool can't know, text after a possible backdrop is `over-sibling-content` too (`InkCanvas` overlaps
  like `Canvas`) — unless you declare the container in the config's `layout`
  (`"overlap": [...]` or `"sideBySide": [...]`). Partial-coverage siblings (including anything in a `Canvas`, where nothing stretches)
  and images nested inside a backdrop element are still invisible
- Text elements with their own `Foreground` inside a style's `Template` setter are **not graded yet** —
  the tree walk doesn't enter styles. They are counted as unresolved (`in-style-template`, with
  `file:line` and the foreground), so coverage shows the gap; the host's own foreground, which the
  template renders through `{TemplateBinding Foreground}` or a `ContentPresenter`, is graded through
  the style chain as before
- Implicit styles (`<Style TargetType="X">` with no `x:Key`) **are** resolved — for every element's
  background and foreground, following WPF's scope rules: a style in a nested `<X.Resources>` applies
  only inside that element's subtree, the innermost scope wins, an element with its own `Style` takes no
  implicit style, and a style assigned to a property (`ItemContainerStyle`, `DataGridTextColumn.ElementStyle`,
  an inline `<X.Style>`) is not an implicit style. A style's own `<Style.Resources>` is resolved too, for the
  content of the elements that use that style — WPF's standard way to override a global implicit style for one
  control — and it beats the file's and the global one, is inherited through `BasedOn`, and does not reach the
  styled element itself. From 1.6 an implicit style takes the **same chain path as a named one**, so its
  **trigger states** (hover, selected, checked) are graded as well; the finding's `element` then reads
  `TextBlock⊕Style[implicit TextBlock]/base`, and an implicit style that touches no colour leaves the plain
  label alone. One part still says nothing rather than guess: a type with **several competing global implicit
  styles**, where the winner depends on the merge order at runtime
- A control whose `Content` is a **literal string** is graded with the colour that actually paints it (1.10).
  `ContentPresenter` builds a `TextBlock` for the string, and an implicit style reaching that `TextBlock` sets
  the colour **on the element**, which beats the value inherited from the host — so a `Foreground` declared on
  the control's style, or on one of its triggers, can have no effect on screen at all. The colour comes from
  the nearest implicit style in WPF's lookup order: inside the template (the content position's own
  `Resources`, or any layer above it), then the chain's `<Style.Resources>`, then an ancestor's, then
  **`Application` scope** — which is the distinction that matters, because an element a template builds skips
  the visual tree, so the same style in `Window.Resources` does nothing to a button's text. App scope is
  resolved by following App.xaml's `MergedDictionaries` (relative, `/Asm;component/…` and
  `pack://application:,,,` URIs, transitively). Still out of reach, each keeping the host's own value rather
  than a guess: a dictionary merged in **C# at runtime** (not followable) and a
  **framework default template** (the rule only fires where the template and its content position are visible
  in the project). Two cases are named rather than guessed (1.11): content that is a markup extension —
  `{Binding}`, `{x:Static res:Strings.Go}`, `{DynamicResource K}` — becomes `bound-content`, because a string
  and a whole subtree can't be told apart statically and the two answers differ; and an implicit style whose
  own trigger sets `Foreground` becomes `content-style-trigger`. A host declaring its own `ContentTemplate`
  keeps its foreground: the content is drawn by that template, not by a generated `TextBlock`. A `ContentPresenter` with
  `RecognizesAccessKey="True"` builds an `AccessText`, so an implicit `TextBlock` style doesn't reach it —
  an implicit `AccessText` style does. Element children keep the host's foreground: that is what they inherit,
  and they are walked on their own
- **Inherited text colour is not graded** — it is counted as `inherited-foreground` (1.10). A text element
  with its own `Style` takes no implicit style, so when neither that chain nor the element sets `Foreground`,
  the colour comes from an ancestor and finally from the control's system default. The system default is **not
  filled in as black**: `ControlText` is only right when nothing above supplies a colour *and* no library
  provides the control's default style, and those can't be told apart (MahApps' implicit styles, for one,
  aren't detectable). A text element with **no** style at all and no `Foreground` isn't counted yet either —
  7,351 sites in the seventeen public projects, the same problem one level wider. Grading both needs an
  inheritance model (ROADMAP); until then the sites are named instead of dropped
- A **templated control**'s text is matched against the layer inside the template that paints it (1.6):
  wherever the template holds host content — a `ContentPresenter`, a custom host taking
  `Content="{TemplateBinding Content}"`, a text element whose colour comes from the host, a shape painting
  `{TemplateBinding Foreground}` — the nearest painting ancestor **inside the template** is the backdrop, and
  `{TemplateBinding P}` resolves against the host's own `P`. Two layers holding content are two findings; both
  exist at runtime. The search follows WPF's paint order, so a layer that is the content's
  **sibling** counts too (MaterialDesign's button paints `{TemplateBinding Background}` on a `Border` next to
  the content, not above it), using the same overlap rules as the markup tree's rule 17 — same `Grid` cell,
  full-cell only, the topmost one wins. A **trigger that repaints a layer** through a `TargetName` pointing
  into the template is resolved as well, when the element it names sits on that content's backdrop chain: an
  opaque repaint is the backdrop, a translucent one is composited over the layer it covers (ScreenToGif's
  selected tab paints `#90FFFFFF` over the panel's level-3 brush, where 1.5 graded it against the colour the
  repaint covers and reported 1.46:1).
  A state that changes the **foreground of a named element inside the template**
  (`<Setter TargetName="Content" Property="Foreground" …/>`) uses that value for that state (1.8), as long as
  the name is one of the template's content positions — a named element with its own colour (a hint label, an
  icon) is not the host's text. Before this, such a setter was thrown away: a state that changed nothing else
  was skipped silently, and one that *also* changed the host's background was graded with the **base**
  foreground, a combination that does not exist at runtime (Flow Launcher's RepeatButton reported 14.94:1 for
  a pressed state that is really 2.27:1).
  A repaint that lands on **no** content position's chain at all is not under this text, so the state keeps
  the backdrop it already had (1.8) — wpfui's `CheckBox` repaints the bullet square, a different branch from
  the label, and 1.6 discarded every checked state because of it. A same-cell sibling that doesn't fill its
  cell (an accent bar) still counts as on-chain: whether it sits under the text is exactly what cannot be
  known statically.
  What is still out of reach, all honestly `template-painted` rather than matched against something the
  template covered: a repaint the tool cannot place at all (the state swaps the whole `Template`, the visual
  comes from another template, the element carries its own `Template`, or the template has no content position
  to compare against), a repaint whose value is a gradient or a binding, a translucent repaint over a layer
  that is itself unreadable, an `Opacity`-carrying sibling inside a template (measured: two sites in seventeen
  public projects, both already honest, so compositing it would mean a second copy of the markup tree's
  opacity rule for no gain), and a sibling painted **after** the content, which covers the text rather than
  backing it. Text over a sibling `Image` inside a template is `over-sibling-content` (1.8), the same answer
  the markup tree gives
- `VisualStateManager` state colours — state storyboards (`ColorAnimation`, brush key frames) and
  WinUI's `<VisualState.Setters>` — are **counted and listed, not graded**: `summary.stateColors` and
  `stateColorSites` in `report.json` name every site, and the console, Markdown and HTML reports say how
  many there are. What the control looks like in that state is only knowable at runtime; the base state is
  graded as usual. `Opacity` animations are not counted (focus and shadow fades would bury the signal).
  Measured: WinUI Gallery 44 sites, wpfui 18, HandyControl 15, Playnite 8 — and 0 in all four maintainer apps
- **XAML outside the dialect being audited is not audited, and is named.** Xamarin.Forms files
  (and .NET MAUI files in a run that audits another dialect) are identified by the root element's namespace, skipped, and listed
  (`summary.nonWpfFiles` and `summary.nonWpfFileList` in `report.json`; one line each on the
  console and in the Markdown and HTML reports). Until 1.12 they were walked as WPF with no mention
  anywhere in the report: the contrast arithmetic on literal hex is framework-independent, so those
  numbers could be right by accident, while anything involving resource themes, default palettes or
  selector syntax was wrong with no way to tell. A project that is entirely one of those dialects
  resolves 0 pairs and exits 3
- `Binding` / `TemplateBinding` colors are reported as *unresolved*, never guessed —
  guessing would trade honest uncertainty for false confidence

## Ran it on your project? I want to hear about it

Every one of the seventeen rules exists because a real codebase proved one was missing.
That method has a built-in weakness, and it bit this project: the first four validation
projects share one author and one house style, so two whole classes of bug cost *nothing*
on them and only surfaced when eight unrelated public projects were scanned.

**Your project is a sample I don't have.** The most valuable report is a false alarm —
somewhere it claims text fails and it doesn't. A tool people stop believing gets turned off,
so that is a more serious defect here than a miss.

[Open an issue](https://github.com/HSU-YU-MING/cornhsu-xamlcontrast/issues/new/choose) —
the templates ask for exactly what's needed to reproduce, English or 中文.
[CONTRIBUTING.md](https://github.com/HSU-YU-MING/cornhsu-xamlcontrast/blob/main/CONTRIBUTING.md) has the details, including what a pull request needs.

## See also

[**Parity**](https://github.com/HSU-YU-MING/cornhsu-parity) — sibling project, same
author, same philosophy (numeric checks that gate CI). Parity answers *"does the
implementation match the design?"* (Figma vs rendered values); XamlContrast answers
*"can people actually read it?"* One guards fidelity, the other guards legibility —
they meet in the same PR checks list.

Three more tools read the same XAML and share the exit codes, the baseline idea and the action inputs:
[**XamlKeys**](https://github.com/HSU-YU-MING/cornhsu-xamlkeys) (resource keys that resolve to nothing or to the wrong definition),
[**XamlFit**](https://github.com/HSU-YU-MING/cornhsu-xamlfit) (translated text that does not fit) and
[**XamlA11y**](https://github.com/HSU-YU-MING/cornhsu-xamla11y) (controls a screen reader cannot name or a keyboard cannot
reach). [All four in one job](https://github.com/HSU-YU-MING/cornhsu-xamla11y/blob/main/docs/four-tools.md).

## License

MIT © [許彧銘 Hsu Yu-Ming](https://cornhsu.com/)
