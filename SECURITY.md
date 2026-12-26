# Security

## What this tool does, and what that means

XamlContrast **reads** XAML and C# files as text and writes a report. The audit does not load
assemblies, instantiate XAML, execute anything from the project it scans, or read credentials.
There is no server and no daemon.

It makes **one outgoing network request by default**: after an audit that reaches a verdict, the
anonymous usage statistics — counts and ratio ranges only, nothing from the project's files, sent to
`https://stats.cornhsu.com/v1/xamlcontrast` — see *Anonymous usage statistics* below, including how to
turn it off (`DO_NOT_TRACK=1` is enough). Its only persistent state beyond the files you ask it to write
is the marker file that records the statistics notice was shown on a machine.

The other request is the experimental `--push` mode, and only when you invoke it: it does not
audit; it reads the `XAMLCONTRAST_TOKEN` environment variable and sends an existing report file,
in one request, to the server you name — see *`--push`* below.

That narrows the realistic threat surface to one thing: **it parses input it does not
trust.** People run it in CI, on pull requests, on branches pushed by strangers. A crafted
`.xaml` file is attacker-controlled input reaching an XML parser that runs with the
permissions of your CI job.

### XML external entities

Blocked, together with every other DTD. Every XML file the tool reads — the XAML it audits, palette
dictionaries, and the files it only opens to look at the root element — goes through one reader with
DTD processing prohibited and no resolver, opened from a file stream rather than a path. A file with a
`<!DOCTYPE>` is not parsed at all, so neither external entities nor internal ones (the "billion laughs"
shape) are expanded:

```
!! parse failed: Evil.xaml: For security reasons DTD is prohibited in this XML document. To enable DTD processing set the DtdProcessing property on XmlReaderSettings to Parse and pass the settings into XmlReader.Create method.
```

Before 2.5 the audited XAML was loaded with `XDocument.Load(path)`, whose default parses the DTD: an
external entity was refused because the resolver is null, but an internal entity was expanded — a file
could substitute its own background colour through one, or grow a few hundred bytes into gigabytes. The
path was also read as a URI, so `A%41.xaml` was read from `AA.xaml`.

Note that the refusal is **loud** — the file is named, and it is counted in
`summary.parseErrors`. That matters as much as the block itself: a scan that silently
skipped a file would report health it hadn't verified.

If you find a way to make the parser resolve an external entity, read a file outside the
scanned root, or hang on a crafted input, that is a vulnerability. Please report it.

### Which files are read

The scan walks the folder you name and nothing else. It does not follow symbolic links or Windows
junctions, and it does not read a file that is a symbolic link (since 2.5; before that the walk
followed them, so a link committed to a scanned branch could pull files from outside the folder into
the report, and a link pointing back up made the walk loop). `bin`, `obj` and folders whose name starts
with `.` are skipped.

The config file can name palette files outside that folder (`palette.darkFile`, `lightFile`,
`csharpFile`): a path relative to the root, `../`, or an absolute path on the same machine. A network
or device path there is a config error, exit 2, since 2.5: any value that starts with a slash or
backslash followed by another slash, backslash or `?` (`\\server\share`, `//server/share`, `\\?\…`,
`\\.\…`, `\??\…`), on every OS, checked before anything touches the file system; the path the
value resolves to against the root is checked again. The config travels with the branch being
scanned, and merely checking that such a file exists makes the CI machine connect to that host, on
Windows offering its credentials. Device forms of a local disk (`\\?\C:\…`) are refused too — write
`C:/…` instead.

Each of those files must also be the kind of file its key is for: `csharpFile` a `.cs` file,
`darkFile` and `lightFile` a `.xaml` or `.axaml` file (any case). Any other extension is a config
error, exit 2, checked on the resolved path before anything touches the file system. Because the
config can point outside the scanned folder (monorepos share a palette that way), without this a
pull request could make the CI run report whether any file on the machine exists — `.git/config`,
an SSH key, a `.env` — and, with a custom `palette.csharpPattern`, leak a few bits of its content
through the run's exit code, message and duration.

### Network paths: what is refused and what is not

**Refused (exit 2):** a network or device path in the config file's `palette.darkFile`, `palette.lightFile` or `palette.csharpFile` (see above). Such a value is refused if it starts with a slash or backslash
followed by another slash, backslash or `?` (`\\server\share`, `//server/share`, `\\?\…`, `\\.\…`,
`\??\…`), on every OS, before anything touches the file system. On CI that file is part of the pull
request, and merely opening such a path makes a Windows runner connect to that host and offer its
credentials.

**Not refused:** a path you give on the command line or as an Action input — the folder to scan,
`--config`, `--baseline`, `--screen`, `--expect-fingerprint`, `--expectations`, `--push`, and the
report outputs (`--json`, `--sarif`, `--md`, `--html`, `--write-baseline`). Those come from whoever runs the tool, not from the branch being scanned: a pull request that
can change them can already change the workflow itself. Scanning a project on a network share is a
normal thing to do, so refusing them would only get in the way. If your workflow builds one of these
paths from something an outside contributor controls (a branch name, a pull request title), check it
there.

**Warned about, refused in 3.0.** Four ways a committed link can still redirect a run in 2.x print a
warning (the exit code does not change): a `--baseline` file that is, or sits in a folder that is, a
link; a root or an output path that leaves the working directory (`../src/App`, `--json
../reports/x.json`) through a link on the way; and an Action `working-directory` that goes through a
link inside the checkout. 3.0 will refuse them with exit 2. If you see one of these warnings, give the
real path.

### File writes

`--json`, `--sarif`, `--md`, `--html` and `--write-baseline` write exactly where you point them.
Nothing in the scanned project can influence those paths. If you find a way for scanned
content to redirect or inject into an output file, that is a vulnerability — SARIF and
Markdown reports get consumed by other tools and rendered into PR comments, so content
that escapes its encoding there is worth reporting.

Text from the scanned project that reaches the console (and so a CI log) has its control characters,
line breaks and invisible format characters — bidirectional overrides, zero-width characters — written
as `\uXXXX`, `##` split so it cannot form an Azure Pipelines `##vso[…]` command, and a leading `::`
split so it cannot form a GitHub Actions workflow command (since 2.5; before that only control
characters and line breaks were escaped). The Markdown report shows the same invisible characters as
`\uXXXX` inside its code spans. Scanned content that starts a CI command, or is displayed reordered,
is a vulnerability.

The HTML report is opened in a browser straight from a CI artifact, so it gets the same care: every
piece of text from the scanned project is escaped (control and bidirectional-override characters are
shown as `\uXXXX`), none of it is placed in an attribute, the only inline styles are validated
`#RRGGBB` colours, and a Content-Security-Policy forbids scripts and every external resource. Content
from a scanned project that runs script, loads anything, or changes the page's structure is a
vulnerability.

### Anonymous usage statistics

- One `POST https://stats.cornhsu.com/v1/xamlcontrast` per audit that reaches a verdict (exit 0, 1 or 3);
  none for `--push`, `--help`, `--version` or exit 2. The body is a small JSON document of counts and
  ranges — the tool version, OS, whether it runs in CI, the verdict and gate, the palette mode, file and
  pair counts, coverage, counts per category and per unresolved reason, the worst ratios in six
  ranges, and (from 1.2) failing and warning pairs per symmetry class, suppressed pairs per reason
  keyword (`icon`, `state-only`, `watermark`, `decorative`, `other` — never the reason itself) and the
  disabled-state exemption count — plus a project ID only if you put one in the config.
  `--stats-preview` prints the exact body.
- Never sent: file names or paths, element, style or resource names, colour values, the text of
  suppression comments, report contents, credentials, environment variables, or repository, user or
  machine names. No User-Agent, cookies or custom headers.
- Off with any one of `DO_NOT_TRACK=1`, `XAMLCONTRAST_SHARE_STATS=false`, `CORNHSU_SHARE_STATS=false`,
  `"stats": { "share": false }` in the config, or `share-stats: false` in the Action. Builds from source
  and other development builds (any version starting with `0.0.0-`) never send.
- At most 3 seconds (1.5 to connect), no retries, no redirects; a failure is ignored silently and never
  changes the exit code or any output. Notices go to stderr (and, on GitHub Actions, one line in the job
  summary); the marker file is `cornhsu/xamlcontrast-stats-notice` in the user config folder.

If you find a way for anything from the scanned project to reach the statistics request, for the
request to go anywhere but the collector (or the `CORNHSU_STATS_URL` you set), or for it to be sent
when one of the switches above says not to, that is a vulnerability.

### `--push` (experimental)

- It contacts only the server you name — `--server`, else `XAMLCONTRAST_SERVER` — with one
  `POST {server}/api/runs`. Redirects are not followed, so the token is never forwarded to another
  host.
- The token comes from `XAMLCONTRAST_TOKEN` only (there is no flag, so it never lands in shell
  history or a CI log), travels only in the `Authorization` header, and is never printed.
- The body is the report file unchanged; nothing else from the machine is read or sent.
- The server's reply is untrusted input: whatever of it reaches the console or the GitHub job summary
  is escaped like scanned content, so it cannot start a workflow command.
- Over plain `http` the token travels unencrypted — use `https` for anything but a local server.

If you find a way for `--push` to send the token or the report anywhere other than the server you
named, or for a server reply to inject a workflow command, that is a vulnerability.

### What is *not* a security issue

A wrong contrast verdict — a false alarm or a miss — is a correctness bug, not a
vulnerability, however badly it behaves. Please use the
[issue templates](https://github.com/HSU-YU-MING/cornhsu-xamlcontrast/issues/new/choose)
for those; they are the reports this project most wants, and they belong in the open.

## Reporting a vulnerability

Use GitHub's private reporting: **Security → Report a vulnerability** on this repository.
That opens a channel only you and the maintainer can see.

Please don't open a public issue for a vulnerability. Everything else in this project is
discussed in the open, but a working exploit against a tool people run in CI deserves a
fix released before it is described publicly.

This is a single-maintainer project, so expect a human response in days rather than hours.
Tell me what you found, how to reproduce it, and what it lets an attacker do; if you have a
suggested fix, even better. I will credit you in the release notes unless you'd rather I
didn't.

## Supported versions

| Version | Supported |
|---|---|
| The latest `2.x` release | ✅ |
| `1.x` and anything older | ❌ |

Fixes land on the newest release only — there are no patch branches for older versions, and no
further 1.x releases. Upgrading to the newest `2.x` is always the fix.

What a 2.x upgrade keeps and what it may change (the declaration and the 2.x rules are in the
CHANGELOG's 1.0.0 entry, carried forward by 2.0.0):

- **Frozen syntax** — CLI flags and exit codes, the JSON report's fields, the Action inputs, the config
  file, the baseline file format, the SARIF rule, the suppression comment and the hard audit-scope
  rules change only by addition until 3.0. The experimental `--push` mode is not covered until the
  dashboard it talks to is publicly deployed.
- **Audit semantics may change in a minor release** — more pairs found, different counts, a build that
  turns red. Each such release says so in the *Upgrading* note at the top of its CHANGELOG entry.
- **Baselines** — if a release changes how baseline keys are spelled, it bumps `keyVersion`: an older
  baseline is then refused (exit 2) with a note to regenerate it, rather than reporting every known pair
  as new.

Coming from 1.x, work through the 2.0.0 entry's **Upgrading** list first; coming from 0.x, the 1.0.0
entry's **Upgrading from 0.6.1** list before that.

If you reference the Action as `@v2`, you receive new 2.x releases automatically — and only 2.x: with
`version` left empty it installs the newest 2.x tool, never 3.0. Pin `version:` to an exact release to
upgrade on your own schedule.

## Supply chain

- Published to NuGet via **OIDC Trusted Publishing** — no long-lived API key exists in this
  repository or in GitHub secrets, so there is no publishing credential to steal.
- Builds are deterministic, with SourceLink and symbol packages, so the published binary
  can be traced back to the commit that produced it.
- The version number is derived from the git tag at release time; see
  [RELEASING.md](RELEASING.md).
- Dependencies are watched by Dependabot. The tool itself has no runtime package
  dependencies — the analysis is plain XML parsing on the .NET base class library.
