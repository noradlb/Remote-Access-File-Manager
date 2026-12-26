<div align="center">

# Remote File Manager

**A secure, self-contained Windows remote file manager** — dark RTL UI, embedded agent builder, safe read-only preview, and a TLS 1.2 binary protocol.

[![Release](https://img.shields.io/github/v/release/noradlb/Remote-Access-File-Manager?label=release)](https://github.com/noradlb/Remote-Access-File-Manager/releases)
[![License](https://img.shields.io/github/license/noradlb/Remote-Access-File-Manager)](LICENSE)
[![Platform](https://img.shields.io/badge/platform-Windows%207%20--%2011-0078D6?logo=windows)](https://github.com/noradlb/Remote-Access-File-Manager/releases)
[![.NET](https://img.shields.io/badge/.NET%20Framework-4.5%2B-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Tests](https://img.shields.io/badge/tests-99%20protocol%20%2B%2044%20GUI-brightgreen)](tests/)

**Arabic documentation:** [README_AR.md](README_AR.md)

</div>

---

## Table of contents

- [Screenshots](#screenshots)
- [Overview](#overview)
- [Architecture](#architecture)
- [Features](#features)
- [Quick start](#quick-start)
- [Download](#download)
- [Configuration](#configuration)
- [Protocol](#protocol-summary)
- [Security](#security-model)
- [Building from source](#building-from-source)
- [Testing](#testing)
- [Troubleshooting](#troubleshooting)
- [License](#license)

---

## Screenshots

| Files management | Safe read-only preview |
|---|---|
| ![Files management](docs/screenshot.png) | ![Safe preview](docs/screenshot-preview.png) |

| Embedded Builder | Listen address / port settings |
|---|---|
| ![Embedded Builder](docs/screenshot-builder.png) | ![Listen settings](docs/screenshot-listen.png) |

---

## Overview

Remote File Manager is a two-part Windows application:

- **`FileManagerServer.exe`** — the administrator's dark WinForms control panel. It listens for agents, manages remote files, generates ready-to-deploy agent packages, and can run remote commands on authorized machines.
- **`FileManagerAgent.exe`** — a headless agent that runs on a managed machine. It opens the TLS connection to the server and performs file operations inside a configured shared folder (plus optional quick system paths).

**Key design points**

- **No third-party runtime** — the entire dark UI (buttons, cards, inputs, file list, dialogs, progress bar, window chrome) is custom-drawn in this project. No UI DLLs, no NuGet packages, no helper executables, no `%TEMP%` artifacts.
- **TLS 1.2 only** (`SslStream`), with **SHA-256 certificate pinning** on the agent and a **256-bit shared token** compared in constant time.
- **Strict path sandboxing** — the agent refuses `..`, absolute paths, reserved Windows names, and reparse points (junctions/symlinks); every quick path is its own root.
- **Built with the .NET Framework C# compiler (`csc.exe`)** — no Visual Studio required; `build.ps1` compiles everything.

---

## Architecture

```text
+----------------------------------------------------------+
|                    FileManagerServer.exe                 |
|  Files tab  |  Builder tab  |  Terminal tab              |
|  ServerEngine (TcpListener + SslStream, TLS 1.2)         |
|  ClientSession (one per connected agent)                 |
|  AgentBuilder (generates ready-to-deploy agent packages) |
+--------------+-------------------------------------------+
               |  TLS 1.2  |  binary framing  |  TCP 4545
               |  auth(token) + certificate pin (SHA-256)
   +-----------+-----------+
   v                       v
+------------------+   +------------------+
| FileManagerAgent |   | FileManagerAgent |
|  (managed PC #1) |   |  (managed PC #2) |
|  SharedFolder    |   |  SharedFolder    |
|  + quick paths   |   |  + quick paths   |
+------------------+   +------------------+
```

- The protocol is **strictly request/response per connection**; each `ClientSession` serializes requests with an I/O lock.
- The server supports multiple agents simultaneously (**200 max connected**, **64 max pending TLS handshakes**).
- The server pings connected agents every **15 seconds**; the agent reconnects after **5 seconds** (configurable).

---

## Features

### File management

- Browse folders, upload, download, new folder, rename, delete (file or whole folder after explicit confirmation).
- Up to **20,000 entries** per folder listing; larger folders are truncated with a notice.
- Uploads and downloads are **atomic**: data is written to a temporary file and only swapped into place after completion.
- Multiple connected agents, switchable at any time from the side panel.

### Quick system paths

- A **Quick Paths** card lists system locations on the selected agent: Shared Folder, Desktop, Documents, Downloads, Temp, User Profile, AppData, Windows, Program Files, Program Files (x86), and fixed drives (`C:\`, ...).
- Each quick path is an **independent sandbox root**: operations work inside it, but the root itself cannot be deleted or renamed and `..` cannot escape it.
- Enabled by default; set `AllowSystemPaths=false` in `agent.ini` to restrict the agent to the shared folder only.

### Safe preview (read-only)

A dark preview dialog displays the selected file **without executing it, opening an external application, or writing anything to disk**:

| Kind | Extensions | Limit | Rendering |
|---|---|---|---|
| Text | `txt, log, md, csv, json, xml, ini, cfg, yaml, html, css, js, ts, py, cs, c, cpp, java, sql, sh, bat, cmd, ps1, vbs, reg...` + text-sniffed | **512 KB** (truncation notice) | Read-only `RichTextBox`, monospaced, UTF-8 / UTF-16 / ANSI auto-detect. Binary rejected. |
| Image | `png, jpg, jpeg, gif, bmp, ico, tif, tiff` | **16 MB**, max 12,000 px, 24 MP | Decoded in memory; Actual Size / Fit toggle. |
| PDF | `pdf` | **32 MB** | Pages rendered in memory via `Windows.Data.Pdf` (WinRT), Previous / Next, page counter. Windows 10+. |

- Other file types show **"No safe preview available for this type"** and their bytes are never sent.
- Preview content is never written to `server.log` or `agent.log`.

### Open locally (on the server machine)

- The **Open Locally** action downloads the selected file into `%TEMP%\RemoteFileManager\LocalOpen\<guid>\<filename>` on the **server machine** and opens it with the default associated application there.
- Nothing is executed on the managed machine.
- Risky extensions (`exe, com, bat, cmd, scr, pif, msi, ps1, vbs, js, wsf, hta, lnk, reg, cpl, jar, docm, xlsm, pptm, ...`) trigger an extra confirmation dialog.
- Old staging folders (> 1 day) are cleaned up automatically.

### Run file on the remote machine

- The **Run File** context-menu action executes the selected file **on the managed machine** through the agent's `exec` capability, after a confirmation dialog showing the exact shell and command.
- Extension mapping: `.ps1` → PowerShell; `.bat/.cmd/.exe/.com` → cmd; `.py` → `python`; `.js` → `node`; `.vbs` → `cscript`; otherwise → cmd.
- 30-second timeout; exit code, timeout/truncation flags, and output shown in a result dialog.

### Remote terminal (Terminal tab)

- Dark terminal page with coloured output (`Cascadia Code` if installed, else `Consolas`), command input, shell selector (**PowerShell / CMD**), timeout (5–600 s), and a Clear button.
- Checks `exec_capability` before enabling input; if disabled, suggests adding `ExecEnabled=true` to `agent.ini`.
- Output bounded: command **8,192 chars**, output **8 MB**, timeout **≤ 600 s** (default 30 s).

### Execution policy (agent side)

- `src/Agent/ExecutionPolicy.cs` blocks destructive commands before they reach the shell (recursive system-root deletes, disk formatting, shutdown/restart, account tampering, service manipulation, firewall disable, ...).
- `src/Agent/RemoteExecutor.cs` runs allowed commands via `powershell` or `cmd`, enforces the timeout, captures stdout/stderr with an 8 MB cap, and reports `[exitCode, timedOut, truncated, output]`.
- Execution is **opt-in**: only works when `ExecEnabled=true` is in `agent.ini`.

### Embedded Builder

- Generates a complete, pre-configured agent package:
  ```text
  Agent_<host>_<port>_<yyyyMMdd_HHmmss>\
      FileManagerAgent.exe
      agent.ini          (Host, Port, Token, CertSha256, SharedFolder, DisplayName)
      agent.bat
      agent.vbs
      README.txt
  Agent_<host>_<port>_<yyyyMMdd_HHmmss>.zip   (optional)
  ```
- Fields: host/IP (plus local-IP chips), port, optional display name, shared folder, output folder, ZIP toggle.
- Validates host (rejects `http://`, spaces, paths, `host:port` unless valid IPv6), port (1–65535), display name, shared folder.
- Injects the **current server token and certificate fingerprint** automatically; the agent executable is copied unchanged from the embedded resource.
- Shows package path and ZIP path with **Open Folder** and **Copy Path** buttons.

### Listen address / port settings

- **Listen Settings** in Builder's connection info card changes the listen IP and port at runtime.
- On Apply, the server:
  - stops the current listener and closes connected agents,
  - rebinds to the new endpoint,
  - **rolls back** to the previous endpoint if binding fails,
  - persists `ListenAddress` and `Port` to `server.ini` while preserving all other lines via temp file + `File.Replace`.
- Optional **Sync Builder port** checkbox updates the Builder port field.
- **Public IPv4 handling:** typing a public IPv4 not assigned to a local NIC binds the server to `0.0.0.0:<port>` and writes the public IP into Builder's Host field with a port-forwarding reminder. Private, CGNAT, link-local, TEST-NET, and multicast ranges are rejected with a clear message.

### Dark RTL interface

- Frameless window, circular window controls, drag from title, double-click maximize, edge-resize via `WM_NCHITTEST`, DWM rounded corners on Windows 11, drop shadow.
- Three gradient tabs: **Files**, **Builder**, **Terminal**.
- Custom `FileListView` (header, coloured file-type icons, alternating rows, hover/selection, slim scrollbar, keyboard nav: `Up/Down/Home/End/PageUp/PageDown/Enter`).
- Owner-drawn `AgentListBox` with online dot and endpoint subtitle.
- Themed dialogs: `PromptDialog`, `DarkMessageDialog`, `ListenSettingsDialog`, `FilePreviewDialog` — all Arabic RTL.
- 13 file-type icons drawn at runtime from embedded **Fluent System Icons** fonts.

---

## Quick start

1. Download the latest release from the [Releases page](https://github.com/noradlb/Remote-Access-File-Manager/releases).
2. Extract `RemoteFileManager-dist.zip`.
3. Run **`FileManagerServer.exe`** — the dark UI appears and the server listens on `0.0.0.0:4545`.
4. Run **`agent.bat`** or **`agent.vbs`** (or `FileManagerAgent.exe`) — default `agent.ini` points to `127.0.0.1:4545`, so it connects immediately.
5. The device appears in **Connected devices**, is auto-selected, and the shared folder contents are shown.
6. Default shared folder: `%USERPROFILE%\RemoteFileManagerShared` (created automatically on first agent run).

> **Security first:** run `build.ps1 -RegenerateSecrets` (or rebuild from source) before real use. Keep `server.ini`, `server.pfx`, and `server.log` private; never copy them to managed machines.

---

## Download

| Asset | Description |
|---|---|
| `RemoteFileManager-dist.zip` | Server + agent + default `server.ini` / `agent.ini` + `server.pfx` + launchers |
| Source code (zip / tar.gz) | Full repository source |

Verify downloads with the published SHA-256 checksum in the release notes.

---

## Configuration

### `server.ini`

| Key | Description | Default |
|---|---|---|
| `ListenAddress` | Listen IP (IPv4/IPv6) | `0.0.0.0` |
| `Port` | TCP listen port | `4545` |
| `CertificateFile` | `.pfx` path (relative or absolute) | `server.pfx` |
| `CertificatePassword` | PFX password | auto-generated |
| `Token` | Shared authentication token (64 hex chars) | auto-generated |

### `agent.ini`

| Key | Description | Default |
|---|---|---|
| `Host` | Server IP or DNS name | `127.0.0.1` |
| `Port` | Server port | `4545` |
| `Token` | Same token as `server.ini` | auto-generated |
| `CertSha256` | SHA-256 fingerprint of server cert | auto-generated |
| `SharedFolder` | The only folder the server may manage (`%USERPROFILE%` supported) | `%USERPROFILE%\RemoteFileManagerShared` |
| `DisplayName` | Name in devices list | empty |
| `ReconnectSeconds` | Reconnect delay (1–3600) | `5` |
| `AllowSystemPaths` | Enable quick paths | `true` |
| `ExecEnabled` | Enable remote execution (`exec` / `exec_capability`) | disabled unless set |

---

## Protocol summary

- **Transport:** TCP + TLS 1.2 (`SslStream`), default port **4545**.
- **Framing:** `[int32 bodyLength][body]`, big-endian; strings UTF-8 with `int32` length prefix.
- **Frame kinds:** `Request=1`, `Response=2`, `Chunk=3`, `End=4`.
- **Handshake:** TLS → `auth` request `[token, displayName]` → ok/error.
- **Commands:** `ping`, `locations`, `list`, `mkdir`, `rename`, `delete`, `download`, `upload_start` (+ `Chunk` frames + `End`), `preview`, `exec_capability`, `exec`.

**Limits:** frame 32 MB · chunk 1 MB · string 1 MB · args 250,000 · list entries 20,000 · exec 8,192 chars / 8 MB / ≤ 600 s · preview 512 KB text / 16 MB image / 32 MB PDF.

---

## Security model

- TLS 1.2, RSA-3072 SHA-256 self-signed certificate (10 years).
- Agent verifies SHA-256 fingerprint before sending the token.
- Server compares token in constant time.
- Path validation rejects `..`, absolute paths, reserved names (`CON`, `PRN`, `AUX`, `NUL`, `COM1`–`COM9`, `LPT1`–`LPT9`), and reparse points.
- Quick paths are agent-provided only; each is an independent root.
- Atomic transfers; max 200 agents / 64 pending handshakes; `asInvoker` manifests.
- Execution policy blocks dangerous commands; execution is opt-in.

See [SECURITY.md](SECURITY.md) for reporting vulnerabilities.

---

## Building from source

Requirements: Windows, `csc.exe` (.NET Framework 4.x), PowerShell 5.1, `assets/` folder.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
powershell -ExecutionPolicy Bypass -File .\build.ps1 -RegenerateSecrets
powershell -ExecutionPolicy Bypass -File .\build.ps1 -SkipPackage
```

The script compiles the agent first, embeds it into the server as a resource, generates a self-signed certificate and token, writes `server.ini`/`agent.ini`, and optionally packs `dist/` into `RemoteFileManager-dist.zip`.

---

## Testing

```powershell
powershell -ExecutionPolicy Bypass -File .\tests\run_tests.ps1
powershell -ExecutionPolicy Bypass -File .\tests\run_tests.ps1 -SkipGui
```

- **99 protocol / security / builder / policy checks**
- **44 GUI smoke checks** (needs an interactive desktop; PDF preview needs Windows 10+)

---

## Troubleshooting

| Symptom | What to check |
|---|---|
| Agent does not appear | `agent.log` / `server.log`, `Host`/`Port`, firewall |
| `Authentication failed` | `Token` mismatch — rebuild package in Builder |
| `certificate fingerprint mismatch` | `CertSha256` mismatch — rebuild package |
| Connections drop after listen change | Expected; redistribute a package with the new port |
| PDF preview unavailable | Windows 10+ and WinRT metadata at build time |
| Terminal input disabled | Add `ExecEnabled=true` to `agent.ini` |
| Command blocked by policy | Matched `ExecutionPolicy.cs` |

Logs rotate at 2 MB (one `.old` file).

---

## License

This project is licensed under the **MIT License** — see [LICENSE](LICENSE).

Bundled **Fluent UI System Icons** are © Microsoft, MIT License; see [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

---

<div align="center">
<sub>Use only on machines and networks you own or are explicitly authorized to manage.</sub>
</div>
