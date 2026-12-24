# WinSweep AI Cleaner

[![Latest release](https://img.shields.io/github/v/release/yashiscool123/WinSweep?label=release)](https://github.com/yashiscool123/WinSweep/releases/latest)
[![Build main](https://github.com/yashiscool123/WinSweep/actions/workflows/build-main.yml/badge.svg?branch=main)](https://github.com/yashiscool123/WinSweep/actions/workflows/build-main.yml)
[![SHA256SUMS.txt](https://img.shields.io/badge/checksums-SHA256SUMS.txt-blue)](https://github.com/yashiscool123/WinSweep/releases/latest/download/SHA256SUMS.txt)

WinSweep is a Windows desktop app that finds reclaimable space and removes it on request. It is built with .NET 11 WinForms and keeps memory and CPU use low.

It scans local disks and reports:

- AI app caches, logs, crash reports, local history and downloaded models.
- Windows temporary files, deep-clean items (legacy Internet cache, SetupAPI logs, Prefetch, font cache, Defender scan history, recent-file shortcuts, jump lists, Recycle Bin), update downloads, delivery optimization cache, log files, memory dumps, `Windows.old` and upgrade leftovers.
- Older duplicate third-party driver packages. Only packages with the same original INF and a lower version than the newest copy are reported.
- App logs, caches and temporary files from many common apps.
- Older software installers when a newer version of the same product is installed.
- Uninstalled app leftovers: only folders and registry keys named for known apps in the bundled `leftover-rules.tsv` knowledge base whose owner app is not installed. Shared vendor folders, updaters, runtimes, drivers, Windows components and unknown names are never reported. All leftover items are opt-in and need review.
- Browser caches from a bundled browser database (`browser-rules.tsv`) for Chrome, Edge, Brave, Vivaldi, Opera, Firefox, Chromium, Yandex, Arc, Comet, Whale, Thorium, Waterfox, LibreWolf, Floorp, Zen, Pale Moon, Basilisk, SeaMonkey and other Chromium and Gecko browsers.
- Unwanted Windows Registry entries: stale MuiCache names, stale App Paths, orphaned uninstall entries, opt-in MRU and usage history keys, stale program paths, stale startup items and app leftovers. Every change requires a `.reg` backup first.
- Scheduler: opt-in background cleanup of the pre-marked entries when the PC is idle or on a schedule. Keep WinSweep in the tray, start it at sign-in, and add the optional `WinSweepScheduler` Windows service to clean while the app is closed.

## Run

The prebuilt app is in `dist\WinSweep.exe` (self-contained, single file). Start it and click **Scan now**. Choose disks at the top if you do not want to scan all local disks. `dist\WinSweep.exe` and the installer are signed with a self-signed certificate (`CN=WinSweep Self-Signed Code Signing`). Windows does not trust this certificate, so SmartScreen shows a warning on first run. Set `WINSWEEP_SIGN_CERT` and `WINSWEEP_CERT_PASSWORD` to sign with a trusted certificate.

Other release files in `dist`:

- `WinSweep-Portable-1.5.0.zip`: extract the folder and run the signed `WinSweep.exe`. No install is needed. Keep the `rules` folder beside the exe.
- `WinSweep-Setup-1.5.0.exe`: per-user installer (no administrator rights needed). It installs to `%LOCALAPPDATA%\Programs\WinSweep` and adds Start Menu and optional desktop shortcuts. Uninstalling keeps your rules, backups and logs in `%LOCALAPPDATA%\WinSweep`.
- `SHA256SUMS.txt`: SHA-256 checksums of `WinSweep.exe`, the portable ZIP and the installer. Every build rewrites this file.

The portable and installed builds both keep rules, backups and logs in `%LOCALAPPDATA%\WinSweep`.

## Scheduler and Windows service

The **Scheduler** page is off by default. Turn on **Enable scheduled cleanup** and choose a trigger:

- **When idle**: clean after the PC has been idle for the chosen number of minutes.
- **On a schedule**: clean every chosen number of minutes.
- **Either**: clean on the interval, or when the PC is idle.

An idle run waits at least the repeat interval after the previous run. The first scheduled run starts one interval after you turn the scheduler on. **Run on battery power** is off by default. The scheduler settings are saved in `%LOCALAPPDATA%\WinSweep\scheduler.json`.

Each run scans local disks, then cleans only the pre-marked entries: Safe rules that are on by default. Sign-in, license and key entries, history, app leftovers, old drivers, installers, DISM and other off-by-default items are never cleaned. Registry entries are backed up to a `.reg` file first. In standard mode, items that need administrator rights are skipped.

**Background and tray**: turn on **Keep WinSweep in the tray when I close the window** (it turns on with the scheduler by default). Closing the window hides it to the notification area (system tray). The tray icon menu has **Open WinSweep**, **Run clean now**, **Scheduler settings** and **Exit WinSweep**. A balloon shows the result of each run. **Start WinSweep in the tray when I sign in** adds a per-user sign-in entry (HKCU Run). `WinSweep.exe --background` starts hidden in the tray.

**Windows service**: **Use the Windows service** installs the `WinSweepScheduler` service as LocalSystem and starts it with Windows. Windows asks for administrator permission (UAC) to install or remove it. The service reads the scheduler settings for the account that installed it and cleans while WinSweep is closed. It cleans file and folder items only (never the user's registry hive) and uses the repeat interval, because a Windows service cannot see idle time. The tray app does not run its own timer while the service is running. The service status, pointer and log are in `C:\ProgramData\WinSweep` (`service.json`, `service.log`).

## Website, updates and About

New in 1.2.0: Vercel website at <https://winsweep.vercel.app> with download page and privacy policy, startup update check and auto-update, version shown in every main view and the window title, and an About page with YS credits and the exclusive copyright license. Version 1.2.1 was the auto-update test release. Version 1.2.2 deletes the downloaded installer after a successful update and restart. Version 1.2.3 was the update helper cleanup test release. Version 1.3.0 adds browser cache cleaning, the uninstalled-app leftover knowledge base and more registry rules. Version 1.3.1 fixes two leftover false positives: Apowersoft vendor data is protected, and a portable SFVIP Player shortcut now marks its registry key as in use. Version 1.3.2 stops reporting Icaros keys as leftovers when a codec pack such as K-Lite is installed. Version 1.4.0 adds the Scheduler page: opt-in background cleanup when the PC is idle or on a schedule, tray mode, start at sign-in and the optional Windows service. Version 1.5.0 adds separate rules database updates from the website (a downloaded rules update restarts the app), saves the user's cleaning check boxes, and adds the local-only WinSweep_RulesDB_Updater tool (not part of the app release).

- Website: <https://winsweep.vercel.app> (Vercel project `winsweep`, source in `website/`). It has the download page, the privacy policy at `/privacy`, the app update feed at `/api/update` (static fallback at `/update.json`), the rules database manifest at `/api/rules`, the rules files under `/rules-db/files/`, and the approval-only rules publish endpoint at `/api/rules-publish`.
- The website tells about the app, lists the download files (installer, portable ZIP, checksums), and shows the latest version from the update feed. The feed reads the latest stable GitHub release and returns the version, installer link, portable link, checksums link and installer SHA-256.
- The app checks `https://winsweep.vercel.app/api/update` at startup. The version is always shown in the window title, the sidebar footer, the landing badge and the About page.
- Auto-update is on by default for the installed app (`%LOCALAPPDATA%\Programs\WinSweep`). When a newer version is found, WinSweep downloads `WinSweep-Setup-<version>.exe` to `%LOCALAPPDATA%\WinSweep\Updates`, checks its SHA-256 against the feed, runs the installer silently, deletes the downloaded installer from `%LOCALAPPDATA%\WinSweep\Updates` and restarts the app. The **About** page has **Check for updates**, **Install update** and the **Install updates automatically** checkbox. The choice is saved in `%LOCALAPPDATA%\WinSweep\settings.json`.
- The portable build checks for updates and offers the website link when a newer version is found. It does not install the per-user app by itself.
- **Separate rules database updates:** WinSweep checks `https://winsweep.vercel.app/api/rules` at startup and from the **Check for rules updates** button on the Rule database page. This is separate from app version updates. When a newer rules version is found, WinSweep downloads the six rule files from `/rules-db/files/`, verifies each SHA-256 and the safety policy, copies the old rules to `Backups\rules-<timestamp>`, installs the new files, records the version in `%LOCALAPPDATA%\WinSweep\rules-version.json` and restarts the app so the new rules are in effect. Automatic rules updates are on by default; turn off **Update rules automatically** on the Rule database page to check by hand. The hosted rules database starts at version `1.0.0`, the same as the bundled rules.
- The About page credits the developer, YS, and links to the GitHub profile <https://www.github.com/yashiscool123> and the project <https://github.com/yashiscool123/WinSweep>. It also shows the exclusive copyright license for YS.
- Privacy: the app has no telemetry or analytics. The update check sends no personal data. Read the full policy at <https://winsweep.vercel.app/privacy>.
- License: **Exclusive Copyright License — Copyright © 2026 YS (https://www.github.com/yashiscool123). All rights reserved.** WinSweep AI Cleaner, its source code, rule database, releases and website are the exclusive property of YS. No part may be copied, modified, distributed or sold without written permission from YS. See `LICENSE`.

1. Review the items. Use the search box, the All/Safe/Review filter, and the bulk buttons (Recommended, All, None, Flagged).
2. Click **Clean selected**.
3. Read the confirmation and click **Clean now**.

The first run copies the bundled rules to `%LOCALAPPDATA%\WinSweep\Rules`. Backups and logs go to `%LOCALAPPDATA%\WinSweep\Backups`. The app log is `%LOCALAPPDATA%\WinSweep\Logs\app.log`.

## Memory and CPU use (measured on this PC)

Test PC: Windows 11, 12 logical cores, 4 local disks (211 items, 22.28 GB), published single-file build.

> The memory and timing rows below were measured with the earlier 211-item rule set. With the current rule database, the read-only scan probe on this PC finds 226 items and 27.61 GB in about 15 s (the result depends on what is on the disks); the UI memory check was not repeated.

| Phase | CPU | Working set | Private bytes |
| --- | --- | --- | --- |
| Idle at landing page | 0.0% (0.00 CPU-s in 3 s) | 2–18 MB | 14.8 MB |
| Full scan, peak | ~0.8 of one core (~6% of all cores) | 93.6 MB | 58.9 MB |
| Idle after scan (results shown) | 0.0% | 7–11 MB | 25.4 MB |

- Full scans: 5.9 s and 6.8 s in the UI earlier. The read-only scan probe took 6.2–6.5 s (23.8 s before parallel scanning, same PC and 211 items).
- Scan CPU time: about 4.6 CPU-seconds for a full scan. The Gradle cache walk dropped from 19.4 s to 4.5 s in the full scan (13.7 s to 5.0 s in an isolated test).
- Parallel work: big folder trees are split into subtrees and scanned by up to 8 worker threads. AI cache, history and driver package sizes are measured in parallel. File and folder cleanup items are deleted by up to 8 workers while the registry backup is still written first and registry, driver and DISM items stay on one thread. On a synthetic 12,000-file, 120-folder cleanup, time dropped from 5.5–6.0 s to 1.32 s.
- Disk type detection: WinSweep reads the Windows storage seek-penalty property for each volume root (no administrator rights needed). On a solid-state disk or an unknown disk type, scans and file cleanup keep the parallel worker counts above. On a spinning hard disk (HDD), folder scans, AI cache/history measuring, driver package measuring and file cleanup use 1 worker at a time. This avoids disk head movement between parallel readers. On the test PC, detection reports `C:` and `D:` as SSD and `E:` and `F:` as HDD.
- Drive coverage: WinSweep lists all ready fixed local disks and checks them all by default. It refreshes the disk list before each scan, keeps the check state of known disks, checks newly connected disks, and shows a warning if a selected disk is not available. A scan examines every checked disk and skips unchecked disks. Extra checked disks get the per-drive root leftovers (Windows.old, upgrade leftovers, Windows temp, update and driver logs, minidumps, memory dump, Recycle Bin) and installers in `Downloads` and `Installers`. Registry, driver package and DISM scans run only when the Windows system disk is checked.
- Parallel scan works best on SSDs. On a slow HDD, the scan may gain less because of disk head movement.
- Windows trims or grows these numbers over time. The first scan after a long idle can be slower because the disk cache is cold.

Practical reductions in this build:

- The folder walker does not build a full path string for every folder when no claimed-folder check or depth limit applies. It reads the last-write time only for age-gated rules.
- AI app matching builds keyword patterns once per scan.
- The Backups and Rules pages load on first use. The results panel is created after the first scan.
- After startup, after a scan or cleanup, and after a page loads for the first time, WinSweep waits 1.2 s and trims memory on a background thread. It runs an aggressive compacting garbage collection (`GCCollectionMode.Aggressive` with large-object-heap compaction) to decommit the scan heap, then calls `EmptyWorkingSet`. The trim takes 18–20 ms and does not run on the UI thread.
- An earlier measurement with a compressed single-file bundle had private memory near 99 MB after a scan: the results view, report and item lists keep only about 1.3 MB of live managed memory. The larger parts were the committed garbage-collector heap left by the scan (~32 MB, with only ~1.4 MB live after collection) and the compressed single-file bundle (~55 MB at idle). The uncompressed build measured ~15 MB idle and ~25 MB private bytes after a scan.
- The published `WinSweep.exe` is not compressed (`EnableCompressionInSingleFile=false`). Compressed single-file bundles decompress assemblies into private memory, which raised private memory to about 99 MB after a scan in an earlier test. Measured on this build: the uncompressed exe is 109.0 MB, the portable ZIP is 44.5 MB and the Inno Setup installer is 35.3 MB. Both ZIP and installer compress the exe well. With a compressed exe the installer grew to 45.1 MB because Inno Setup could not compress the data much more.
- Extra worker thread stacks stay alive for a short time after a scan. Private bytes can read ~34 MB right after repeated scans and fall to ~17 MB when those threads retire. A UI Automation client attached to the window adds native memory (about 25 MB in the check below).
- UI checks: during scan completion and trim, UI-thread message pings had a maximum latency of 51.6 ms, and 1 of about 200 pings took more than 20 ms. Earlier checks measured page switches at 14–72 ms and result scrolling paint at 1.4–7.9 ms per step.
- Accessibility: the results grid exposes only the rows that are visible in the viewport (about 15 rows) and their cells in the UI Automation tree, with the item name as the row name. The built-in grid tree exposed every row and cell (about 4,000 elements for 650 items). On a 650-item synthetic report, reading the grid descendants dropped from about 1 s to 22–52 ms, and a UIA search by item name dropped from 4,008 ms (no match) to 12 ms. GridPattern and TablePattern still give direct access to every row and cell, and the tree follows scrolling and search filters.

## Administrator rights

WinSweep starts in standard mode (`asInvoker`). The amber banner and the sidebar footer offer **Restart as administrator** (Windows UAC).

- In standard mode, items that need administrator rights are not selected by **Recommended**. You can still select them, but the app shows a notice and does not clean them until you restart as administrator.
- System files, Windows Update leftovers, driver packages, DISM cleanup and all-user (HKLM) registry keys need administrator rights.

## Safety rules

- **File deletion is permanent.** Files do not go to the Recycle Bin. Locked or in-use files are skipped.
- **Age gates protect new files.** Rules such as Windows temp, app temp and logs skip files newer than the rule's `MinAgeHours`.
- **Default selection is conservative.** Only Safe rules with `DefaultOn=true` are selected. History, models, drivers, installers and DISM are opt-in.
- **Your check boxes are saved.** WinSweep saves the disk check boxes and the scan result check boxes you change (single items, category groups and the bulk buttons) in `%LOCALAPPDATA%\WinSweep\cleaning-selection.json`. Saved check boxes come back after an app restart and on the next scan; items you did not change use the rule default. In standard mode, items that need administrator rights stay unchecked until you run WinSweep as administrator.
- **Sign-in, license and key data is opt-in.** Saved passwords, cookies, browser sign-in keys, site storage, browsing history, SSH/GPG keys, Windows credentials and Crypto keys, AI CLI auth tokens, JetBrains license files, Adobe licensing data and Windows activation tokens are in the `Sign-in, License & Keys` category. Every rule in this category is `Caution`, `DefaultOn=false`, and is never selected by default. **Recommended** and **Flagged** do not select these items. To scan and delete them, the user must tick them by hand or use **All**. The default-selection check is enforced in code for this category, not only in the rule file. SSH keys, Windows credentials and Crypto keys can still be needed by other apps and encrypted files; remove them only when you plan to sign in or activate again.
- **Registry backup first.** Before any selected registry item is changed, WinSweep exports every selected key and its subkeys to one `.reg` file in `Backups`. If a key cannot be backed up, WinSweep does not change it. Keys are removed only after the backup succeeds.
- **Restore a registry backup:** open the **Backups & logs** page, click **Open backup folder**, double-click the `.reg` file, and confirm the import. The file is a standard Registry Editor version 5 export and can also be imported with `reg import`.
- **Drivers:** WinSweep calls `pnputil /delete-driver oemNN.inf` without `/force` or `/uninstall`, so packages in use are not forced out. Only older duplicate copies of the same original INF are offered.
- **DISM is opt-in.** The component cleanup rule runs `DISM /Online /Cleanup-Image /StartComponentCleanup` and claims no byte count.
- **Cleanup logs.** Every cleanup writes a JSON manifest to `Backups`. It lists each item, bytes freed, files deleted, skipped files and errors.
- **Uninstalled app leftovers need review and use a safe knowledge base.** Leftover rules are `Review` or `Caution` with `DefaultOn=false`. The scanner reports a folder or registry key only when its exact name is a `Candidate` in `leftover-rules.tsv`, its `Protect` entry is absent, the app in `Owner` is not installed, the name is not generic, and the folder overlaps no `Sign-in, License & Keys` rule. Unknown names are never reported. The scanner also refuses to run a leftover rule that is selected by default. This removes most false positives from shared vendor folders, updaters, runtimes, drivers and components. Check each item before you select it.
- **Kept out on purpose.** WinSweep does not remove Windows Installer cache files (`%WINDIR%\Installer\*.msi` and `*.msp`), shared DLL registration, service keys, startup approval keys, file associations or live Windows Search and event-log databases. Cleaner apps list some of these, but Microsoft marks them as needed for repair, uninstall or system stability.

## Rule database

The rule database is a set of flat text files. The app loads rules on every scan. Use **Rule database** in the app to view the rules, open the rules folder, or click **Restore defaults** to overwrite your edited files with the bundled rules.

The Rule database page shows the installed rules version and has **Check for rules updates** and **Update rules automatically**. A downloaded update is checked against the rule safety policy (no default-on sign-in/license/key rules, no cookies/history/site data in the browser database, leftover rules off by default), backed up, installed and followed by an automatic app restart. The feed is `https://winsweep.vercel.app/api/rules`; the manifest lists all six files with their SHA-256 checksums and links under `/rules-db/files/`.

> **After an app update:** WinSweep copies bundled rule files into `%LOCALAPPDATA%\WinSweep\Rules` only when a file is missing. It does not overwrite your existing copies. To get new or changed bundled rules after an update, open **Rule database** and click **Restore defaults**, or copy the files from the bundled `rules` folder.

Rules are TSV (tab-separated values) with a header row; lines starting with `#` and blank lines are ignored. A malformed row is skipped with a warning; the rest still load. The loader automatically compacts rules in memory on every load: duplicate rule ids, duplicate alias rows and repeated `;` targets are dropped. The release build also compacts the bundled files on disk (no comments, blank lines or duplicates).

### `cleanup-rules.tsv`

| Column | Meaning |
| --- | --- |
| `Id` | Unique rule id. |
| `Category` | Group shown in results. Known categories group together. |
| `Name` | Item name shown to the user. |
| `Type` | `Directory`, `Files`, `AiCache`, `AiHistory`, `Drivers`, `Installers`, `Dism` or `Leftovers`. |
| `Target` | `;`-separated paths. Supports `*` and `?` wildcards per segment and `%ENV%` variables. |
| `Risk` | `Safe`, `Review` or `Caution`. |
| `DefaultOn` | `true` or `false`. Selected after a scan only when the rule is `Safe`, `DefaultOn=true`, and the category is not `Sign-in, License & Keys`. |
| `MinAgeHours` | Skip files modified more recently than this many hours. `0` = no limit. |
| `DeleteRoot` | `true` removes the target folder itself; `false` removes only its contents. |
| `MaxDepth` | Folder depth limit for directory rules. `0` = no limit. |
| `Description` | Tooltip text. |

Rule order matters: earlier rules claim folders, and later rules skip folders already claimed. That prevents double counting and prevents a broad rule from removing a folder kept by an earlier rule. `AiCache`, `AiHistory`, `Drivers`, `Installers`, `Dism` and `Leftovers` are scanner actions and ignore `Target` paths.

Deep-clean additions based on CCleaner, BleachBit, PrivaZer, Wise Disk Cleaner, Glary Utilities and Windows Disk Cleanup targets: legacy Internet cache (`INetCache`, IE icon cache, system profile `INetCache`), Downloaded Program Files, Prefetch `.pf` files (7-day age gate), font cache, Windows Defender scan history (not quarantine or definitions), SetupAPI logs (7-day age gate), old `SoftwareDistribution.old`/`.bak` and `$NtUninstallKB*` folders, Recent `.lnk` shortcuts, automatic and custom jump lists, Recycle Bin, elevated diagnostics logs, OneDrive logs, update `DataStore\Logs`, and NVIDIA `NV_Cache` in Local and ProgramData. Targets from the PrivaZer cleaning guides add the File Explorer icon cache (`iconcache_*.db`), the Cryptnet URL cache (certificate and CRL cache in LocalLow, plus the system profile copy), live kernel reports (`%WINDIR%\LiveKernelReports`, opt-in) and the Windows Timeline activity history database (`ConnectedDevicesPlatform`, opt-in), plus opt-in registry rules for Open/Save dialog window size (`CIDSizeMRU`), Open/Save first folder (`FirstFolder`) and File Explorer folder view memory (`BagMRU`). PrivaZer has no public source code; these targets come from its published documentation.

Bundled safe rules cover WebView2 caches in WebView2 app folders (Edge, Teams, OneDrive, Olk, CCleaner, Sift and others); Electron partition and service-worker caches; Microsoft Copilot caches; Microsoft Office caches and web add-in cache (`Wef`); Spotify Store caches; Steam web-view caches; Zoom emoji cache; JDownloader temp/update files; Notepad++ logs; AnyDesk cache; AI CLI logs and caches; generic `*-updater` pending files and installers (24 h age gate); generic app `.log` files (24 h age gate); and app crash folders. Browser caches come from the dedicated database below. History, developer caches and sign-in data remain opt-in.

### `browser-rules.tsv`

Columns: `Id`, `Browser`, `Category`, `Name`, `Type`, `Target`, `Risk`, `DefaultOn`, `MinAgeHours`, `DeleteRoot`, `MaxDepth`, `Description`. This database has one row per browser cache group. Every row is `Safe`, `DefaultOn=true` and `Browser Cleaning`. It only targets web cache, code cache, GPU and shader caches, media cache, service-worker script and cache storage, crash reports, old CRX caches and Gecko `cache2`/`startupCache`/`jumpListCache` folders. It never targets cookies, passwords, history, bookmarks, local storage or site data.

Coverage: Google Chrome and its Beta, Dev and Canary channels; Microsoft Edge and its Beta, Dev, Canary and SxS channels; Brave and its Beta and Nightly channels; Vivaldi; Chromium; Yandex Browser; Opera, Opera GX and other Opera editions; Arc; Perplexity Comet; Naver Whale; Thorium; Slimjet; SRWare Iron; Comodo Dragon; CocCoc; Mozilla Firefox; Waterfox; LibreWolf; Floorp; Zen Browser; Pale Moon; Basilisk; SeaMonkey. Each row lists the profile folders (`*`) and the shared browser-root cache folders.

**`Sign-in, License & Keys` rules:** Browser account files (`Local State`, `Login Data`, `Login Data For Account`, `Cookies`, `Web Data`, `Extension Cookies`), Chromium and Firefox browsing history, Chromium `Local Storage`/`Session Storage`/`IndexedDB`, Firefox `logins.json`/`key4.db`/`cert9.db`/`cookies.sqlite`/`formhistory.sqlite`/`places.sqlite`/`storage`, AI CLI auth files (`auth.json`, `mcp-auth.json`), `%USERPROFILE%\.ssh`, `%APPDATA%\gnupg`, Windows Credentials/Vault/Protect/Crypto folders, JetBrains `.key` files, Adobe `SLStore`/`AdobeGCClient`, and Windows activation `tokens.dat`. All are `Caution`, `DefaultOn=false`. They appear in scan results only when selected by hand or with **All**. Rules in this category are never selected by **Recommended** or **Flagged**, even if the rule risk or `DefaultOn` value is edited.

### `registry-rules.tsv`

Columns: `Id`, `Category`, `Name`, `Type`, `Path`, `Risk`, `DefaultOn`, `ProtectedValues`, `Description`.

- `Type`: `Key` (key and all subkeys), `Values` (all values except `ProtectedValues`, comma-separated), `StaleAppPaths`, `OrphanUninstall`, `StaleMuiCache`, `OrphanSoftware`, `StalePathValues`, `StaleExeKeys` or `StaleRun`.
- `Path`: hive plus subkey, for example `HKCU\Software\...` or `HKLM\SOFTWARE\...`. Only `HKCU`/`HKLM` (64-bit view) are supported.
- `OrphanUninstall` never touches MSI entries. `StaleMuiCache` only removes names whose executable no longer exists. It handles both modern `.FriendlyAppName` values and legacy `MUICache` values whose name is an executable path.
- All stale-path scanners (`StaleAppPaths`, `StaleMuiCache`, `OrphanUninstall`, `StalePathValues`, `StaleExeKeys`, `StaleRun`) report a missing path only when it is an absolute path on a ready fixed local disk and the file or folder is gone. Paths on removable drives, network shares, unmounted drives or with unresolved `%VAR%` values are never reported, because they may be unavailable rather than abandoned.
- `StalePathValues` checks value names that are program paths (for example FeatureUsage `AppSwitched`, `AppBadgeUpdated` and Compatibility Assistant `Store`). `StaleExeKeys` checks child keys with `ExecutablePath` or `MatchedExeFullPath` values (`NotifyIconSettings`, `GameConfigStore\Children`). `StaleRun` checks Run and RunOnce values whose executable path is missing; relative commands such as `rundll32.exe` are skipped.
- `OrphanSoftware` lists direct child keys of `Path` (for example `HKCU\Software`) only when the key name is a `Candidate` in `leftover-rules.tsv`, is not `Protect`, and its owner app is not installed. Unknown keys are never reported. It is used by `orphan-software-hkcu`, `orphan-software-hklm` and `orphan-software-hklm32` in the `Uninstalled App Leftovers` category. All are `Caution`, `DefaultOn=false`, and the registry backup is written before removal.
- Added opt-in stale and privacy rules: stale program launch names (`AppSwitched`, `AppBadgeUpdated`), stale Compatibility Assistant entries, stale notification-area icon settings, stale game bar program keys, stale Run/RunOnce entries (HKCU, HKLM and 32-bit), legacy Internet Explorer `TypedURLs` and `TypedURLsTime`, `StreamMRU`, Paint and WordPad recent lists, Office 16 Word/Excel/PowerPoint File MRU and Place MRU keys, and shell `MuiCache`. All are `Review`, `DefaultOn=false` and use the normal `.reg` backup.
- Added opt-in history rules: `legacy-muicache`, `user-assist` (UserAssist usage history), `last-visited-legacy`, `map-network-drive-mru`, `rdp-default-mru` and `rdp-servers` (Remote Desktop history and user hints; passwords are not stored there).
- Added opt-in privacy rules from the PrivaZer cleaning guides: `open-save-window-position` (`ComDlg32\CIDSizeMRU`), `open-save-first-folder` (`ComDlg32\FirstFolder`), `shellbags` (`Shell\BagMRU`) and `shellbags-no-roam` (`ShellNoRoam\BagMRU`). All are `Review`, `DefaultOn=false`, and use the normal registry backup.
- A registry rule is selected by default only when it is `Safe` and `DefaultOn=true`; the bundled safe default is `muicache-stale`.

**`Uninstalled App Leftovers` path rules:** `uninstalled-app-data` scans direct child folders of `%APPDATA%`, `%LOCALAPPDATA%` and `%LOCALAPPDATA%\Programs` (`Review`, off by default). `uninstalled-app-data-programdata` scans `%PROGRAMDATA%` and `uninstalled-program-files` scans `%PROGRAMFILES%` and `%PROGRAMFILES(X86)%` (`Caution`, off by default, need administrator rights). The scanner only reports folders whose exact name is a `Candidate` in `leftover-rules.tsv`, is not `Protect`, is not generic, and is not matched to any installed app (uninstall entries, publishers, install folders, icons, App Paths, Store package names and Start Menu shortcuts). Unknown folders are left alone. It never labels the whole AppData or Program Files root. Each leftover item shows the folder size and is removed with its folder contents when selected.

### `leftover-rules.tsv`

Columns: `Id`, `Name`, `Scope` (`Any`, `Folder`, `Registry`), `Action` (`Protect` or `Candidate`), `Owner`, `Description`. The knowledge base has about 380 rows: a broad protect list (Windows and shell folders, shared components, runtimes, developer tool folders, hardware and printer vendors, security vendors, updater and codec components) and a list of known app folder and registry names with their owner product. A candidate is reported only when its owner is not installed. User-data and credential folders (mail and chat apps, browser profiles, notes and tasks, OBS Studio, password managers, VPN and FTP keys, Steam) are `Protect`, not `Candidate`, so the leftover scan never reports them. Add your own known leftover folder or key as a `Candidate` with its `Owner`, or add a `Protect` row to hide a name.

### `installer-aliases.tsv`

Columns: `FileAlias` (a word or prefix in an installer file name) and `InstalledName` (the name shown in Installed Apps). Aliases help match installers whose file names differ from the product name.

### `ai-keywords.txt`

One directory-name keyword per line. Any folder under `%APPDATA%`, `%LOCALAPPDATA%` or `%LOCALAPPDATA%\Packages` whose name contains a keyword is checked for caches, logs and history. Add a keyword line to cover a new AI app. Bundled keywords include Antigravity and Freebuff. AI cache discovery also finds `DawnCache`, `DawnWebGPUCache`, `GPUPersistentCache` and `compile-cache`.

## Build and test

Requirements: Windows 11 and the .NET 11 SDK.

```powershell
dotnet build WinSweep.sln -c Release --nologo
dotnet run --project tests/WinSweep.SelfTest/WinSweep.SelfTest.csproj -c Release --nologo
```

The self-test runner checks rule loading and compaction, browser database safety, leftover protect/candidate policy, disk worker limits, drive selection and coverage, installer matching, uninstalled-app leftover matching and cleanup, legacy MuiCache and orphan software key scanning, stale path/executable/startup registry scanning, path scan and cleanup, driver output parsing, registry scanning, registry backup and restore through `reg import`, and the backup-failure gate. It uses temporary files and a temporary `HKCU\Software` key and removes them after the checks.

To check scan results without the UI (read-only, no files or registry keys changed):

```powershell
tests\WinSweep.SelfTest\bin\Release\net11.0-windows\WinSweep.SelfTest.exe --scan
```

To build the app, portable ZIP and installer together, run one script:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-release.ps1
```

This is the standard build for every change and release. The script builds Release, runs the self-tests, publishes the self-contained single-file app, compacts the published rule files, signs `dist\WinSweep.exe`, builds the portable ZIP and the installer from that signed exe, signs the installer, and writes `dist\WinSweep.exe` with `dist\rules`, `dist\WinSweep-Portable-<version>.zip`, `dist\WinSweep-Setup-<version>.exe`, and `dist\SHA256SUMS.txt` (SHA-256 checksums of the three release files, written after both signing steps). It needs the .NET 11 SDK and Inno Setup 6. It always uses the same publish flags: `-c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false -p:DebugType=none`. Keep the `rules` folder beside `WinSweep.exe`.

The version comes from `src\WinSweep.App\WinSweep.App.csproj` and must match `AppPaths.VersionLabel`. See `AGENTS.md` for the full build and release rules.

On every push to `main`, GitHub Actions runs the same script (`.github/workflows/build-main.yml`) on `windows-latest` and uploads `dist\WinSweep.exe`, `dist\rules`, the portable ZIP, the installer and `dist\SHA256SUMS.txt` as the `WinSweep-dist` artifact. The workflow uses the `WINSWEEP_SIGN_CERT_BASE64` repository secret for a trusted certificate. When that secret is not set, it makes a local self-signed certificate.

The website deploys from `main` with `.github/workflows/deploy-website.yml`. A push that changes `website/**` or the workflow file, or a manual **Deploy website** run, pulls the Vercel project and deploys `website/` to production at <https://winsweep.vercel.app>. Add a repository secret named `VERCEL_TOKEN` with a Vercel account token. The workflow already contains the public Vercel team and project IDs; optional secrets `VERCEL_ORG_ID` and `VERCEL_PROJECT_ID` override them.

Signing: `scripts\sign.ps1` signs `dist\WinSweep.exe` and the installer with the same certificate, using `signtool.exe` if it is installed, or PowerShell `Set-AuthenticodeSignature` (no timestamp) if not. By default it uses the local self-signed certificate `signing\winsweep-codesign.pfx` (password `winsweep-local`), made by `scripts\new-codesign-cert.ps1`. Put a trusted `.pfx` path in `WINSWEEP_SIGN_CERT` and its password in `WINSWEEP_CERT_PASSWORD` to sign with a trusted certificate. A missing certificate stops the build.

## Project layout

- `src/WinSweep.Core` — scanning, cleaning, registry backup, rule loader, models, updates (app updates and rules database updates).
- `src/WinSweep.App` — WinForms UI, theme, dialogs, views, About page, update coordinator, icon and manifest.
- `tests/WinSweep.SelfTest` — core self-test runner and read-only scan probe.
- `rules` — bundled flat-file rule database.
- `installer` — Inno Setup 6 installer script.
- `scripts` — release build script (`build-release.ps1`), signing script (`sign.ps1`) and local certificate script (`new-codesign-cert.ps1`).
- `signing` — local self-signed code-signing certificate `winsweep-codesign.pfx` (not for public releases).
- `dist` — release files: direct-run app, portable ZIP, installer and SHA-256 checksum file.
- `website` — Vercel website: homepage, privacy policy, app update feed and static fallback manifest, hosted rules database (`rules-db/`) and the rules feed/publish endpoints (`api/rules.js`, `api/rules-publish.js`). Deployed from `main` by `.github/workflows/deploy-website.yml`.
- `tools\WinSweep_RulesDB_Updater` — local-only rules learning tool (not in the solution, not in the app release; gitignored). It is published locally to `dist-rules-updater\WinSweep_RulesDB_Updater.exe`.

## Local rules database updater (WinSweep_RulesDB_Updater)

`WinSweep_RulesDB_Updater` is a separate WinForms app that stays on this PC. It is not part of the WinSweep installer, portable ZIP or GitHub release. Publish it locally with:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\WinSweep_RulesDB_Updater\publish-local.ps1
```

The tool:

- Fetches the current hosted rules database from `/api/rules` (or a cached copy when offline).
- Searches and scrapes open-source cleaner rule sets: Winapp2.ini, BleachBit cleaner XML files, GitHub repositories with winapp2/CCleaner-style INI files, and public pages with Windows cleanup paths.
- Turns only safe cache, temp, log and crash paths into candidates. Cookies, history, sign-in data, site storage, wildcard cache patterns and system folders are rejected. Registry keys become Caution, off-by-default rules. Leftover names need the same app name and go in as review candidates.
- Reads WinSweep cleanup manifests (`%LOCALAPPDATA%\WinSweep\Backups` plus any folders you add in the tool, for example manifests copied from other devices). A rule cleaned two or more times with no errors or skipped files proves it safe and promotes a Safe, off-by-default cache rule to on by default. Rules confirmed by two independent source families also prove safe; forks of the same list do not count twice.
- Stages a new rules database (`%LOCALAPPDATA%\WinSweep_RulesDB_Updater\stage`, version bumped, compacted and checked by the WinSweep safety policy).
- Uploads nothing until you click **Approve and upload staged rules** and confirm. The upload goes to `/api/rules-publish` with a publish token. The endpoint checks the rules and commits the files and a new manifest to the website repository; the normal website deploy then publishes them.

The publish endpoint needs Vercel environment variables `WINSWEEP_RULES_PUBLISH_TOKEN` (the token you enter in the tool) and `GITHUB_RULES_TOKEN` (a GitHub token with contents write access). The deploy workflow sets them from the repository secrets `WINSWEEP_RULES_PUBLISH_TOKEN` and `WINSWEEP_RULES_GITHUB_TOKEN` when present. The tool keeps its settings, cache, stage and log in `%LOCALAPPDATA%\WinSweep_RulesDB_Updater`.
- `LICENSE` — exclusive copyright license for YS.
- `AGENTS.md` — rules for coding agents, including the fixed build contract.
