# AGENTS.md — WinSweep AI Cleaner

Instructions for coding agents (Freebuff, Claude Code, Codex, Gemini CLI, Cursor, Copilot and
others) working in this repository. The structure follows the sibling projects in
`F:\New OpenCode Project` (Sift, DeBloatTV, cleanyourtv): short hard rules first, then a code map,
a fixed build contract and a verification checklist.

## 1. What this project is

WinSweep AI Cleaner is a low-footprint Windows desktop cleaner. It scans local disks, shows what
can be removed, and removes only the items the user selects. It is not a mockup: every action must
map to a real scan or cleanup operation.

| Part | Path | Purpose |
| --- | --- | --- |
| Core library | `src/WinSweep.Core` | Scanners, rule loader, cleanup engine, registry backup, models, path utilities |
| Desktop app | `src/WinSweep.App` | .NET 11 WinForms UI, theme, custom controls, dialogs, views, icon, manifest |
| Self-tests | `tests/WinSweep.SelfTest` | Core checks and the read-only `--scan` probe |
| Rules | `rules` | Bundled TSV/TXT rule database |
| Installer | `installer\winsweep.iss` | Inno Setup 6 script |
| Release build | `scripts\build-release.ps1` | The one build entry point |
| Website | `website` | Vercel site at `https://winsweep.vercel.app`: homepage, privacy policy and update feed |
| License | `LICENSE` | Exclusive copyright license for YS |
| Outputs | `dist` | Direct-run app, portable ZIP and installer |

Stack: C#, .NET 11 (`net11.0-windows`), WinForms, `LangVersion=latest`, nullable enabled. Do not
add third-party packages unless the user asks. Keep memory and CPU use low.

## 2. Non-negotiable rules

- **Registry backup first.** Before any registry key or value is changed, export every selected
  key and its subkeys to one `.reg` file in `Backups`. If a key cannot be backed up, do not change
  it. Never remove a registry item without a verified backup.
- **Sign-in, License & Keys is opt-in only.** Every rule in this category is `Caution`,
  `DefaultOn=false`, and is never selected by default, by **Recommended** or by **Flagged**. This
  is enforced in code, not only in the rule files. Do not weaken it.
- **Conservative default selection.** Only rules that are `Safe`, `DefaultOn=true`, and not in
  `Sign-in, License & Keys` are selected after a scan. History, models, drivers, installers, DISM,
  leftovers and registry history stay opt-in.
- **User check boxes are saved.** Disk check boxes and scan result check boxes (single item,
  category group, Recommended/All/None/Flagged) are stored in
  `%LOCALAPPDATA%\WinSweep\cleaning-selection.json` by `CleaningSelectionStore`. Saved choices apply
  on the next scan and after an app restart; items without a saved choice use the rule default.
  Saving a choice never changes a rule default, the rule files or the scheduler selection. In
  standard mode, items that need administrator rights stay unchecked until the app runs as
  administrator; a saved admin-mode choice is kept for that mode.
- **File deletion is permanent.** Files do not go to the Recycle Bin. Locked or in-use files are
  skipped. Keep age gates working (`MinAgeHours`).
- **Running mode.** The app starts in standard mode (`asInvoker`). Administrator-only items are
  never cleaned until the user restarts the app as administrator. Do not silently elevate.
- **Keep the kept-out list.** Do not add Windows Installer cache files, shared DLL registration,
  service keys, startup approval keys, file associations or live Windows Search and event-log
  databases.
- **Leftovers need review.** Uninstalled-app leftover rules are `Review`/`Caution`,
  `DefaultOn=false`. The scanner must refuse a leftover rule that is selected by default.
- **Local cleanup, no telemetry.** No telemetry or analytics. All app data stays in
  `%LOCALAPPDATA%\WinSweep`. The only network calls are the update check to
  `https://winsweep.vercel.app/api/update`, the rules database check to
  `https://winsweep.vercel.app/api/rules`, the rules file download from
  `https://winsweep.vercel.app/rules-db/files/` and the installer download from the official GitHub
  release. None of them send personal data. The local-only `WinSweep_RulesDB_Updater` uploads rules
  to `https://winsweep.vercel.app/api/rules-publish` only when the user approves the upload and
  confirms in the tool. See `website/privacy.html`.
- **Rules database updates are separate and always restart the app.** A downloaded rules update
  must pass `RuleDatabasePolicy.Validate`, back up the old rules to `Backups\rules-*`, replace all
  six files and restart WinSweep so the new rules are loaded. Never apply a rules update that
  fails checksum or policy checks. Browser database rules stay Safe, DefaultOn=true and cache-only;
  sign-in/license/key rules stay Caution and off by default; leftover rules stay off by default.
- **The scheduler and Windows service are opt-in.** `SchedulerSettings.Enabled` is `false` by
  default and `UseWindowsService` is `false` by default. A scheduled run cleans only pre-marked
  entries: `DefaultSelected`, `Risk == Safe`, never `Sign-in, License & Keys`, never leftovers,
  AI history or DISM, and never items that need admin in standard mode. This is enforced in
  `SchedulerPolicy.SelectItems`, not only in the UI. The Windows service runs as LocalSystem,
  cleans file and folder items only (never the user's registry hive) and uses the repeat interval
  (it cannot read idle time from session 0). Do not make the scheduler quiet by widening these
  rules.
- **Say what was verified.** Never report a feature as working when it was only compiled. State
  what was run, what was not run, and why.

## 3. Build and release contract — always compile the same way

Every build that produces artifacts must use the single entry point:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-release.ps1
```

Do not publish with a different `dotnet publish` command or different flags. This is the standard
build for every change and every release. CI runs the same script on every push to `main` and
uploads the `dist` outputs as the `WinSweep-dist` artifact (`.github/workflows/build-main.yml`).

The script always does all of this in order:

1. Reads the version from `src\WinSweep.App\WinSweep.App.csproj` and checks that
   `AppPaths.VersionLabel` matches. Bump both together.
2. Builds the solution: `dotnet build WinSweep.sln -c Release --nologo`.
3. Runs the self-test runner. A failed test stops the build.
4. Publishes the app with these fixed flags:
   `-c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false -p:DebugType=none`
5. Checks the six published rule files and compacts them with `--compact-rules` before they
   go to `dist`.
6. Writes every release output to `dist`:

| Output | What it is |
| --- | --- |
| `dist\WinSweep.exe` + `dist\rules\` | Direct-run app. Keep the `rules` folder beside the exe. The build signs the exe before it builds the portable ZIP and the installer. |
| `dist\WinSweep-Portable-<version>.zip` | Portable ZIP with the signed `WinSweep-Portable-<version>\WinSweep.exe` and `rules\`. Extract and run. No install. |
| `dist\WinSweep-Setup-<version>.exe` | Per-user Inno Setup installer. Installs to `%LOCALAPPDATA%\Programs\WinSweep`, adds Start Menu and optional desktop shortcuts. No administrator rights needed. The installer does not install the optional Windows service; the Scheduler page installs it with a UAC prompt. The build signs the installer with `scripts\sign.ps1`. |
| `dist\SHA256SUMS.txt` | SHA-256 checksums of the three files above. It is rewritten on every build. Check with `Get-FileHash -Algorithm SHA256 <file>` in PowerShell or `sha256sum -c SHA256SUMS.txt` in a shell that has `sha256sum`. |

Rules for builds:

- Requirements: Windows 11, the .NET 11 SDK, and Inno Setup 6 (`ISCC.exe`). The script finds
  `ISCC.exe` in the standard Program Files or `%LOCALAPPDATA%\Programs\Inno Setup 6` paths, or
  takes `-InnoSetupPath`.
- Always produce both the portable ZIP and the installer. Do not ship one without the other.
- Keep `EnableCompressionInSingleFile=false`. The uncompressed single-file exe is about 109 MB,
  but the portable ZIP and Inno Setup already compress it well. This gives a smaller installer
  (about 35 MB instead of about 45 MB) and avoids the higher memory use of a compressed bundle.
  Keep the memory trim on startup, after scan/cleanup and after page loads.
- The release build compacts the published rule files (`RuleCompactor`): comments, blank lines,
  duplicate rows and repeated targets are removed before the files go to `dist`.
- The portable version keeps its settings, rules, backups and logs in
  `%LOCALAPPDATA%\WinSweep`, the same as the installed version.
- Uninstalling the app keeps `%LOCALAPPDATA%\WinSweep` (user rules, backups and logs). Do not add
  an uninstall delete rule for that folder.
- The app exe and the installer are signed on every build with the same certificate.
  `scripts\sign.ps1` uses `WINSWEEP_SIGN_CERT` and `WINSWEEP_CERT_PASSWORD` when set, or the local
  self-signed `signing\winsweep-codesign.pfx` (made by `scripts\new-codesign-cert.ps1`, not
  committed). A missing certificate stops the build. The app exe is signed first, then the
  portable ZIP and the installer use that signed exe. Windows does not trust the self-signed
  certificate, so SmartScreen warns on first run.
- Release staging goes under `build\`. Only final deliverables belong in `dist\`.

## 4. Verification discipline

A change counts as done only after the smallest real check passes.

- Code change: run `scripts\build-release.ps1`. It builds, runs the self-tests and creates all
  three release outputs and `dist\SHA256SUMS.txt`. Report the self-test result and the output files.
- Rule load or scan change: also run the read-only scan probe:
  `tests\WinSweep.SelfTest\bin\Release\net11.0-windows\WinSweep.SelfTest.exe --scan`.
- UI change: start the published app (`dist\WinSweep.exe`) and exercise the changed screen. For a
  UI change that was not viewed, say that it was not viewed.
- UIA change: test against the published app with synthetic data. The results grid exposes only
  visible rows in the UIA tree; keep `GridPattern`/`TablePattern` access to all rows and raise
  `AccessibleEvents.Reorder` when the view changes. See `ResultsView.cs`.
- Never run cleanup on real system or app data during tests. Use small synthetic fixtures.
- Cleanup tests: back up `%LOCALAPPDATA%\WinSweep\Rules\cleanup-rules.tsv` first, append unique
  synthetic rules (`Safe`, `DefaultOn=false`), put fixtures in a unique folder under the user
  profile (not `%TEMP%` and not under `%LOCALAPPDATA%`, because other rules claim those), select
  only the fixture rows, verify the manifest, then restore the rules and delete the fixtures, test
  manifest, temporary scripts and logs you created. Do not delete existing user backups.
- Do not run broad test suites, audits or installers that touch real data unless asked. A silent
  test install must use a temporary `/DIR=` and must be uninstalled afterwards.

## 5. Code map

```text
src\WinSweep.Core\
  Cleaning\CleanEngine.cs       file/driver/DISM cleanup, parallel file workers
  Cleaning\BackupStore.cs       cleanup manifest JSON in Backups
  Cleaning\RegistryBackup.cs    .reg export before registry changes, restore and failure gate
  Models\CleanModels.cs         scan report, items, categories, risk levels
  Models\RuleModels.cs          rule models and bundled rule file names
  Rules\GlobExpander.cs         wildcard and %ENV% target expansion
  Rules\RuleLoader.cs           TSV rule loading, in-memory dedupe and duplicate-id checks
  Rules\RuleCompactor.cs        automatic rule database compaction
  Rules\LeftoverKnowledge.cs    leftover protect/candidate lookup
  Scanning\ScanEngine.cs        scan orchestration and report build
  Scanning\PathScanner.cs       directory/file rules, claimed-folder handling
  Scanning\AiDiscoveryScanner.cs AI cache/history discovery
  Scanning\LeftoverScanner.cs   knowledge-base driven uninstalled-app folder leftovers
  Scanning\DriverScanner.cs     older duplicate driver packages
  Scanning\InstallerScanner.cs  older installers when a newer version exists
  Scanning\RegistryScanner.cs   stale/orphan registry entries
  Scheduling\SchedulerSettings.cs  scheduler settings store, due policy, pre-marked item selection
  Scheduling\SchedulerRunner.cs    one scheduled scan and cleanup of the pre-marked items
  Scheduling\ServiceScheduler.cs   Windows service pointer/state stores and one service tick
  Scheduling\WindowsService.cs    WinSweepScheduler install/remove/query, service host and loop
  Scheduling\SystemState.cs       idle time (GetLastInputInfo) and battery status
  Utilities\AppPaths.cs         data paths, rules copy, version label, app log, service user profile override
  Utilities\AutoStart.cs        per-user sign-in entry for the tray app (HKCU Run)
  Utilities\DiskUtil.cs         fixed-disk list, SSD/HDD detection

src\WinSweep.Core\
  Updates\UpdateService.cs      update feed parse, version compare, checksum, installer download
  Updates\RulesUpdateService.cs rules feed manifest, safety policy, download/verify/backup/apply, rules version store
  Utilities\CleaningSelectionStore.cs saved disk and scan-result check boxes (cleaning-selection.json)

src\WinSweep.App\
  Program.cs                    startup, UI setup, bundled rule copy, error handling
  MainForm.cs                   window, sidebar, page hosting, admin banner, startup update check
  UpdateCoordinator.cs          update state, auto-update setting, verified installer run
  RulesUpdateCoordinator.cs     separate rules check, apply, auto setting, restart after a rules update
  SchedulerCoordinator.cs       scheduler settings, timer, tray runs, service install/remove helpers
  ServiceMode.cs                --service host and elevated --service-install/--service-remove helpers
  Views\HeroPanel.cs            landing page and disks
  Views\SchedulerView.cs        scheduler page: trigger, interval, idle, tray, service and Run now
  Views\AboutView.cs            version, update controls, links, credits and copyright license
  Views\ResultsView.cs          results grid, filters, search, selection, cleanup actions, UIA peers
  Views\BackupsView.cs          backup folder and app log
  Views\RulesView.cs            rule database page and "Restore defaults"
  Dialogs\ConfirmDialog.cs      "Confirm cleanup"
  Dialogs\ResultDialog.cs       "Cleanup summary"
  Controls\UiControls.cs        custom-painted controls and ModernButton
  Theme\*.cs                    palette, fonts, icons, DPI scaling
  Assets\app.ico, app-256.png   app icon

rules\cleanup-rules.tsv        file/folder/AI/driver/installer/DISM/leftover cleanup rules
rules\browser-rules.tsv        browser cleaning database (Chromium and Gecko browsers)
rules\registry-rules.tsv       registry cleanup rules
rules\leftover-rules.tsv       uninstalled-app leftover knowledge base (protect and candidate names)
rules\installer-aliases.tsv    installer file alias to installed app name
rules\ai-keywords.txt          AI app folder name keywords

tests\WinSweep.SelfTest\       200+ Core checks and the read-only --scan probe

installer\winsweep.iss         Inno Setup 6 installer script
scripts\build-release.ps1      fixed build + self-test + publish + sign app + portable ZIP + installer + sign installer + SHA256SUMS.txt
scripts\sign.ps1               signs files with signtool.exe or PowerShell Set-AuthenticodeSignature
scripts\new-codesign-cert.ps1  makes the local self-signed signing certificate
.github\workflows\build-main.yml  CI: runs build-release.ps1 on main and uploads dist artifacts
.github\workflows\deploy-website.yml  CI: deploys website/ to Vercel production from main (needs VERCEL_TOKEN secret)
website\index.html            homepage: features, download, about, credits, copyright
website\privacy.html          privacy policy
website\api\update.js         Vercel update feed (latest GitHub release manifest, static fallback)
website\api\rules.js          Vercel rules database feed (manifest of the hosted rules files)
website\api\rules-publish.js  approval-only rules publish endpoint: validates rules and commits files + manifest to the website repo
website\rules-db\             hosted rules database: manifest.json and files\ (six rule files, SHA-256 checked)
website\update.json           static fallback manifest
website\app.js, styles.css    site script and theme
LICENSE                       exclusive copyright license for YS
```

## 6. Rule database rules

- Rules are loaded on every scan. The app copies a bundled rule file to
  `%LOCALAPPDATA%\WinSweep\Rules` only when that file is missing, so existing user edits survive
  updates. **Restore defaults** overwrites them with the bundled files.
- `cleanup-rules.tsv` columns: `Id`, `Category`, `Name`, `Type`, `Target`, `Risk`, `DefaultOn`,
  `MinAgeHours`, `DeleteRoot`, `MaxDepth`, `Description`. Rule order matters: earlier rules claim
  folders and later rules skip claimed folders.
- `browser-rules.tsv` adds a `Browser` column to the cleanup-rule columns. Every row is
  `Safe`, `DefaultOn=true` and `Browser Cleaning`; it may only target caches, shader caches,
  service-worker script caches, crash reports and old updater files. Never put cookies, history,
  passwords, bookmarks or site data in this file.
- `registry-rules.tsv` columns: `Id`, `Category`, `Name`, `Type`, `Path`, `Risk`, `DefaultOn`,
  `ProtectedValues`, `Description`. Only `HKCU` and `HKLM` (64-bit view) are supported. Types:
  `Key`, `Values`, `StaleAppPaths`, `OrphanUninstall`, `StaleMuiCache`, `OrphanSoftware`,
  `StalePathValues`, `StaleExeKeys`, `StaleRun`. Stale-path scanners only report paths on a ready
  fixed local disk, never paths on removable, network or unmounted drives.
- `leftover-rules.tsv` columns: `Id`, `Name`, `Scope` (`Any`, `Folder`, `Registry`), `Action`
  (`Protect` or `Candidate`), `Owner`, `Description`. Unknown names are never reported. A
  candidate is reported only when its name is not protected, the app in `Owner` is not installed,
  and the folder overlaps no `Sign-in, License & Keys` rule. Keep the protect list broad and add
  new known apps as candidates instead of loosening the scanner. Keep folders that hold user data
  or credentials (mail, chat, notes, browser profiles, password managers, stream keys, VPN and FTP
  keys, game user data) as `Protect`, not `Candidate`.
- The loader compacts rules in memory on every load (duplicate rows ids and repeated targets are
  dropped). The release build also compacts the bundled files on disk.
- A new rule must keep existing ids stable, use a unique id, and keep `DefaultOn=false` for
  `Review`, `Caution`, history, sign-in/license, leftover and elevated items.
- When rules change, update `README.md` and check that `dist\rules` is refreshed by the build.
- When adding a new scanner type or rule format, add a self-test check for it.

## 7. UI, accessibility and resource rules

- Follow the existing dark theme and `Palette` scaling. Use existing custom controls
  (`ModernButton`, cards, dialogs) instead of adding new UI frameworks.
- Keep custom-painted controls accessible: expose names, values and states through UI Automation
  where users and tests need them.
- `ResultsView` exposes only displayed rows and their cells in the UIA tree. Do not expose all rows
  as UIA children or name-search time will grow with row count. Keep `GridPattern` and
  `TablePattern` working for direct row/cell access.
- Bulk buttons are `Recommended`, `All`, `None`, `Flagged`. `Recommended` must never select
  `Sign-in, License & Keys` items.
- Memory: do not keep large scan objects alive after cleanup; keep the background memory trim on
  startup, after scan/cleanup and after a page loads. Keep single-file compression disabled so
  assemblies are memory-mapped from the bundle and app memory stays low.
- Keep scanning and file cleanup parallel on SSD/unknown disks and single-worker on HDDs.

## 8. Documentation and repository rules

- `README.md` is the user-facing document. Keep it accurate when behavior, rules or build outputs
  change.
- Record measured numbers only when you measured them. Do not copy stale numbers into new claims.
- Commit or push only when the user asks. Work on the `main` branch only. Do not commit
  `build\` staging files. `dist` holds the release deliverables the user asked for. `.gitignore`
  keeps `bin`, `obj`, `build`, `dist` and `signing` (the local `.pfx`) out of Git.
- Do not delete or change existing user backups, rules or app data outside a controlled test.

## 9. Rules database updates and local updater

- Rules and app versions update separately. `rules-version.json` in `%LOCALAPPDATA%\WinSweep`
  holds the installed rules version; the bundled version is `RulesUpdateService.BundledRulesVersion`
  and the hosted manifest is `website\rules-db\manifest.json` (start at `1.0.0`). Bump the hosted
  manifest only through the publish endpoint or the updater tool; the app rejects an unknown,
  missing or duplicate file, a bad SHA-256, a link to another host, or a manifest that fails
  `RuleDatabasePolicy`.
- After a successful rules update the app copies old rules to `Backups\rules-<timestamp>`, installs
  the files, writes `rules-version.json` and always restarts itself. The restart sends no prompt.
- The Rule database page has **Check for rules updates** and **Update rules automatically**
  (`UpdateSettings.AutoUpdateRules`, on by default). The startup check runs before the app update
  check; the scheduler does not run while a rules update is in progress.
- `WinSweep_RulesDB_Updater` is a local-only WinForms tool in `tools\WinSweep_RulesDB_Updater`
  (gitignored, not in `WinSweep.sln` or any app release) and is published locally to
  `dist-rules-updater\WinSweep_RulesDB_Updater.exe` with `tools\WinSweep_RulesDB_Updater\publish-local.ps1`.
  It searches Winapp2.ini, BleachBit cleaners, GitHub rule-set repositories and public pages,
  learns safe candidates through `CandidatePolicy`, reads cleanup manifests to prove rules safe,
  promotes Safe off-by-default cache rules after two clean runs with no errors/skips, stages a
  versioned database and uploads only after the user clicks **Approve and upload** and confirms.
  - `website/api/rules-publish.js` needs Vercel env `WINSWEEP_RULES_PUBLISH_TOKEN` and
    `GITHUB_RULES_TOKEN`. The deploy workflow sets them from repository secrets
    `WINSWEEP_RULES_PUBLISH_TOKEN` and `WINSWEEP_RULES_GITHUB_TOKEN`. The endpoint validates the
    six files, rejects non-newer versions, and commits them + `manifest.json` to `main` with the
    GitHub Git Data API; the normal website deploy then serves the new rules.
  - Self-test for the local tool: `WinSweep_RulesDB_Updater.exe --self-test`. Headless staging:
    `WinSweep_RulesDB_Updater.exe --scan [--manifests <folder>] [--base-rules <folder>] [--stage <folder>]`.
    `--scan` never uploads.
- Do not put `tools\` or `dist-rules-updater\` back into Git or the app release. Do not upload
  staged rules without the user's approval.

## 10. Known limits (v1.5.0)

- Tested in standard mode with synthetic fixtures and UIA checks. Admin mode is not covered by
  automated UI tests; test it by hand when admin-mode code changes.
- The app exe and the installer are signed with a local self-signed certificate, so Windows does
  not trust them and SmartScreen warns on first run until a trusted certificate is set.
- The installer is per-user (`PrivilegesRequired=lowest`) and installs under
  `%LOCALAPPDATA%\Programs\WinSweep`; it does not install a service or machine-wide registry keys.
  The optional `WinSweepScheduler` service is installed or removed from the Scheduler page through
  an elevated helper (UAC), runs as LocalSystem, starts with Windows, cleans file and folder items
  only for the user who installed it, and uses the repeat interval only (a session 0 service cannot
  read console idle time). It reads scheduler settings from that user's
  `%LOCALAPPDATA%\WinSweep\scheduler.json` through the pointer in
  `%ProgramData%\WinSweep\service.json` and logs to `%ProgramData%\WinSweep\service.log`.
- Scheduled cleanup runs the same rules as a scan and cleans only the pre-marked entries (Safe,
  on by default). Off-by-default items, Sign-in/License/Keys, leftovers, history, old drivers,
  installers and DISM are never cleaned by the scheduler.
- The tray app checks for idle time and battery status every 15 seconds while it runs. Closing the
  window keeps it in the tray when the scheduler or the tray option is on; the tray menu exits.
  `--background` starts the app hidden in the tray.
- Portable and installed builds both use `%LOCALAPPDATA%\WinSweep` for rules, backups and logs.
- Version `1.5.0` lives in `WinSweep.App.csproj` (`Version`), `FileVersion` and
  `AppPaths.VersionLabel`; the release script rejects a mismatch.
- Website deploys run on pushes to `main` that change `website/**` and on manual dispatch
  (`.github/workflows/deploy-website.yml`). The workflow runs `vercel pull --environment=production`
  and `vercel deploy --prod` in `website/`. Vercel builds the site on deploy. It needs the
  `VERCEL_TOKEN` repository secret; the public `VERCEL_ORG_ID` and `VERCEL_PROJECT_ID` defaults
  are in the workflow.
- The website update feed reads the latest stable GitHub release. `website/api/update.js`
  returns the version, asset links and installer SHA-256; update `website/update.json` fallback
  and the download file names on the homepage when the version changes.
- Auto-update runs only for the installed app (`%LOCALAPPDATA%\Programs\WinSweep`). It downloads
  `WinSweep-Setup-<version>.exe` to `%LOCALAPPDATA%\WinSweep\Updates`, verifies the SHA-256 from
  the feed, runs the installer silently (`/VERYSILENT /SUPPRESSMSGBOXES /NORESTART
  /CLOSEAPPLICATIONS`), deletes the downloaded installer from `%LOCALAPPDATA%\WinSweep\Updates`
  and restarts the app. The helper deletes the installer after the installer exits, and the
  restarted app also removes leftover installers on startup. The portable build checks for updates and opens
  the website instead. The auto-update toggle is stored in
  `%LOCALAPPDATA%\WinSweep\settings.json`.
- Version is always shown in the window title, the sidebar footer, the landing badge and the
  About page.
- Credits and copyright: developer YS, `https://www.github.com/yashiscool123`, project
  `https://github.com/yashiscool123/WinSweep`. The exclusive copyright license for YS appears in
  the About page, the website, `website/privacy.html` and `LICENSE`.
