\# Remote File Manager



\*\*مدير الملفات البعيد\*\* — a secure, self-contained Windows remote file manager with a modern dark RTL interface, an embedded agent builder, safe read-only preview, and a TLS 1.2 binary protocol.



> \*\*العربية:\*\* النسخة العربية الكاملة من التوثيق متوفرة في \[`README\_AR.md`](README\_AR.md).



\---



\## Screenshots



| | |

|---|---|

| !\[Files management](docs/screenshot.png) | !\[Safe preview](docs/screenshot-preview.png) |

| Files management | Safe read-only preview |

| !\[Embedded Builder](docs/screenshot-builder.png) | !\[Listen settings](docs/screenshot-listen.png) |

| Embedded Builder | Listen address / port settings |



\---



\## Overview



Remote File Manager is a two-part Windows application:



\- \*\*`FileManagerServer.exe`\*\* — the administrator's dark WinForms control panel. It listens for agents, manages remote files, generates ready-to-deploy agent packages, and can run remote commands on authorized machines.

\- \*\*`FileManagerAgent.exe`\*\* — a headless agent that runs on a managed machine. It opens the TLS connection to the server and performs file operations inside a configured shared folder (plus optional quick system paths).



Key design points:



\- \*\*No third-party runtime\*\* — the entire dark UI (buttons, cards, inputs, file list, dialogs, progress bar, window chrome) is custom-drawn inside this project. No UI DLLs, no NuGet packages, no helper executables, no `%TEMP%` artifacts.

\- \*\*TLS 1.2 only\*\* (`SslStream`), with \*\*SHA-256 certificate pinning\*\* on the agent and a \*\*256-bit shared token\*\* compared in constant time.

\- \*\*Strict path sandboxing\*\* — the agent refuses `..`, absolute paths, reserved Windows names, and reparse points (junctions/symlinks); every quick path is its own root.

\- \*\*Built with the .NET Framework C# compiler (`csc.exe`)\*\* — no Visual Studio needed; `build.ps1` compiles everything.

\- Repository name: `Remote-Access-File-Manager`.



\---



\## Architecture



```text

┌──────────────────────────────────────────────────────────┐

│                    FileManagerServer.exe                 │

│  Files tab  •  Builder tab  •  Terminal tab              │

│  ServerEngine (TcpListener + SslStream, TLS 1.2)         │

│  ClientSession (one per connected agent)                 │

│  AgentBuilder (generates ready-to-deploy agent packages) │

└───────────────┬──────────────────────────────────────────┘

&#x20;               │  TLS 1.2  •  binary framing  •  TCP 4545

&#x20;               │  auth(token) + certificate pin (SHA-256)

&#x20;  ┌────────────┴────────────┐

&#x20;  ▼                         ▼

┌──────────────────┐   ┌──────────────────┐

│ FileManagerAgent │   │ FileManagerAgent │

│  (managed PC #1) │   │  (managed PC #2) │

│  SharedFolder    │   │  SharedFolder    │

│  + quick paths   │   │  + quick paths   │

└──────────────────┘   └──────────────────┘

```



\- The protocol is \*\*strictly request/response per connection\*\*; each `ClientSession` serializes requests with an I/O lock.

\- The server supports multiple agents simultaneously (\*\*200 max connected\*\*, \*\*64 max pending TLS handshakes\*\*).

\- The server pings connected agents every \*\*15 seconds\*\*; the agent reconnects after \*\*5 seconds\*\* (configurable).



\---



\## Features



\### File management

\- Browse folders, \*\*upload\*\*, \*\*download\*\*, \*\*new folder\*\*, \*\*rename\*\*, \*\*delete\*\* (file or whole folder after explicit confirmation).

\- Up to \*\*20,000 entries\*\* per folder listing; larger folders are truncated with a notice.

\- Uploads and downloads are \*\*atomic\*\*: data is written to a temporary file and only swapped into place after completion.

\- Multiple connected agents, switchable at any time from the side panel.



\### Quick system paths

\- A \*\*Quick Paths\*\* card lists system locations on the selected agent: Shared Folder, Desktop, Documents, Downloads, Temp, User Profile, AppData, Windows, Program Files, Program Files (x86), and fixed drives (`C:\\`, …).

\- Each quick path is an \*\*independent sandbox root\*\*: operations work inside it, but the root itself cannot be deleted or renamed and `..` cannot escape it.

\- Enabled by default; set `AllowSystemPaths=false` in `agent.ini` to restrict the agent to the shared folder only.



\### Safe preview (read-only)

A dark preview dialog displays the selected file \*\*without executing it, opening an external application, or writing anything to disk\*\*:



| Kind | Extensions | Limit | Rendering |

|---|---|---|---|

| Text | `txt, log, md, csv, json, xml, ini, cfg, yaml, html, css, js, ts, py, cs, c, cpp, java, sql, sh, bat, cmd, ps1, vbs, reg…` and unknown extensions sniffed as text | first \*\*512 KB\*\* (truncation notice) | Read-only `RichTextBox`, monospaced, automatic UTF-8 / UTF-16 / ANSI detection. Binary files are rejected. |

| Image | `png, jpg, jpeg, gif, bmp, ico, tif, tiff` | \*\*16 MB\*\*, max 12,000 px dimension, 24 MP area | Decoded in memory with \*\*Actual Size / Fit\*\* toggle (or double-click). |

| PDF | `pdf` | \*\*32 MB\*\* | Pages rendered to bitmaps in memory via \*\*Windows.Data.Pdf\*\* (WinRT), with \*\*Previous / Next\*\* and a page counter. Requires Windows 10+. |



\- Other file types show \*"No safe preview available for this type"\* and their bytes are never sent.

\- Preview content is never written to `server.log` or `agent.log`.



\### Open locally (on the server machine)

\- \*\*«فتح محليًا» / Open Locally\*\* downloads the selected file into

&#x20; `%TEMP%\\RemoteFileManager\\LocalOpen\\<guid>\\<filename>` on the \*\*server machine\*\* and opens it with the default associated application there.

\- Nothing is executed on the managed machine.

\- Risky extensions (`exe, com, bat, cmd, scr, pif, msi, ps1, vbs, js, wsf, hta, lnk, reg, cpl, jar, docm, xlsm, pptm, …`) trigger an extra confirmation dialog.

\- Old staging folders (>1 day) are cleaned up automatically.



\### Run file on the remote machine

\- \*\*«تشغيل الملف» / Run File\*\* (right-click menu) executes the selected file \*\*on the managed machine\*\* through the agent's `exec` capability, after a confirmation dialog that shows the exact shell and command.

\- Command mapping by extension:

&#x20; - `.ps1` → `powershell` → `\& "<path>"`

&#x20; - `.bat`, `.cmd`, `.exe`, `.com` → `cmd` → `"<path>"`

&#x20; - `.py` → `cmd` → `python "<path>"`

&#x20; - `.js` → `cmd` → `node "<path>"`

&#x20; - `.vbs` → `cmd` → `cscript //nologo "<path>"`

&#x20; - anything else → `cmd` → `"<path>"`

\- Runs with a 30-second timeout; the exit code, timeout/truncation flags, and output are shown in a result dialog.



\### Remote terminal (Terminal tab)

\- A dark terminal page with a coloured output area (`Cascadia Code` when installed, otherwise `Consolas`), a command input, a shell selector (\*\*PowerShell / CMD\*\*), and a \*\*5–600 s\*\* timeout control.

\- Checks `exec\_capability` on the agent before enabling input. If execution is disabled, it shows a hint to add `ExecEnabled=true` to `agent.ini`.

\- Displays exit code, timeout warning, and output-truncation warning. The welcome banner warns that dangerous commands are blocked automatically by the agent's `ExecutionPolicy`.

\- Output is bounded: command length \*\*8,192 chars\*\*, output \*\*8 MB\*\*, timeout \*\*≤ 600 s\*\* (default 30 s).



\### Execution policy (on the agent)

\- `src/Agent/ExecutionPolicy.cs` implements a conservative block-list of destructive/abusive commands before they reach the shell (e.g. recursive deletes of system roots, formatting/disk-partition commands, shutdown/restart of the OS, user-account tampering, service manipulation, firewall disable, and similar patterns). Blocked commands return a clear `RemoteException` message and never start a process.

\- `src/Agent/RemoteExecutor.cs` runs the allowed command via `powershell` or `cmd`, enforces the timeout, captures stdout/stderr with a hard byte cap (8 MB), and reports `\[exitCode, timedOut, truncated, output]`.

\- Execution is \*\*opt-in\*\*: it only works when `ExecEnabled=true` is present in `agent.ini`. The Terminal tab and the "Run File" action are disabled otherwise.



\### Embedded Builder

\- Generates a complete, pre-configured agent package:

&#x20; ```text

&#x20; Agent\_<host>\_<port>\_<yyyyMMdd\_HHmmss>\\

&#x20;     FileManagerAgent.exe

&#x20;     agent.ini          (Host, Port, Token, CertSha256, SharedFolder, DisplayName)

&#x20;     agent.bat

&#x20;     agent.vbs

&#x20;     README.txt

&#x20; Agent\_<host>\_<port>\_<yyyyMMdd\_HHmmss>.zip   (optional)

&#x20; ```

\- Fields: server host/IP (plus local-IP chips), port, optional display name, shared folder, output folder, ZIP toggle.

\- Validates the host (rejects schemes like `http://`, spaces, paths, `host:port` unless a valid IPv6 literal), port (1–65535), display name, and shared folder.

\- Injects the \*\*current server token and certificate fingerprint\*\* automatically; the agent executable is copied from the embedded resource unchanged.

\- Shows the package path and ZIP path afterwards, with \*\*Open Folder\*\* and \*\*Copy Path\*\* buttons.



\### Listen address / port settings

\- \*\*«إعدادات الاستماع» / Listen Settings\*\* in the Builder's connection info card lets you change the listen IP and port at runtime.

\- On \*\*Apply\*\*, the server:

&#x20; - stops the current listener and closes connected agents,

&#x20; - rebinds to the new endpoint,

&#x20; - \*\*rolls back\*\* to the previous endpoint if binding fails,

&#x20; - persists `ListenAddress` and `Port` to `server.ini` while preserving all other lines (token, certificate password, comments) via a temporary file + `File.Replace`.

\- Optional \*\*Sync Builder port\*\* checkbox updates the Builder's port field automatically.

\- \*\*Public IPv4 handling:\*\* if you type your router's public IPv4 (e.g. `13.60.79.20`), `ListenAddressPolicy` detects it is not assigned to a local NIC, binds the server to `0.0.0.0:<port>` instead, and writes the public IP into the Builder's \*\*Host\*\* field with a reminder to forward the TCP port on the router. Private, CGNAT, link-local, TEST-NET and multicast ranges are rejected with a clear message.



\### Dark RTL interface

\- Frameless window with circular window controls, drag from the title area, double-click to maximize, edge-resize via `WM\_NCHITTEST`, DWM rounded corners on Windows 11, and a drop shadow.

\- Three gradient tabs: \*\*إدارة الملفات / Files\*\*, \*\*Builder\*\*, \*\*Terminal\*\*.

\- Custom `FileListView` (header row, coloured file-type icons, alternating rows, hover/selection, slim custom scrollbar, keyboard navigation: `Up/Down/Home/End/PageUp/PageDown/Enter`).

\- Owner-drawn `AgentListBox` with online dot and endpoint subtitle.

\- Themed dialogs: `PromptDialog` (new folder / rename), `DarkMessageDialog` (info, error, confirm delete, confirm local open), `ListenSettingsDialog`, `FilePreviewDialog` — all Arabic RTL.

\- File-type icons are drawn at runtime from embedded \*\*Fluent System Icons\*\* fonts (Regular + Filled); 13 file kinds (Folder, Text, Document, PDF, Image, Video, Audio, Archive, Code, Spreadsheet, Presentation, Application, Generic).



\---



\## Scope \& safety



\*\*What it does:\*\* file management inside an explicitly configured folder (plus optional quick system paths), safe read-only preview, local download-and-open on the server machine, remote command execution via the Terminal and "Run File" (opt-in via `ExecEnabled` and filtered by `ExecutionPolicy`), and generation of ready-to-deploy agent packages.



\*\*What it does not do:\*\*

\- No screen/camera/microphone capture, no keylogging.

\- No persistence: the agent does not install a service, add startup entries, or modify system policy.

\- No privilege escalation (`asInvoker` manifest for both executables), no process hiding, no antivirus evasion.

\- No access outside the configured roots; junctions/symlinks and traversal are rejected.

\- No `%TEMP%` helper executables or background child processes.



Use it only on machines and networks you own or are explicitly authorized to manage.



\---



\## Requirements



\- \*\*Windows:\*\* Windows 7 SP1, 8/8.1, 10, 11 (and corresponding Windows Server from 2008 R2 SP1).

\- \*\*.NET Framework 4.5+\*\* (4.8 recommended; preinstalled on Windows 10/11).

\- \*\*TLS 1.2\*\* enabled in the OS (default with .NET 4.5+ on supported systems).

\- \*\*PDF preview:\*\* Windows 10 or newer with the `Windows.Data.Pdf` WinRT component. If the server is built without WinRT metadata, PDF preview shows a clear \*"not available on this system"\* message instead.

\- Architecture: \*\*AnyCPU\*\* (32/64-bit).

\- No third-party libraries or DLLs.



\---



\## Quick start (same machine)



1\. Run `FileManagerServer.exe` from `dist\\`. The dark UI appears and the server starts listening on `0.0.0.0:4545`.

2\. Run the agent via `agent.bat`, `agent.vbs`, or `FileManagerAgent.exe` directly. Its default `agent.ini` points to `127.0.0.1:4545`, so it connects immediately.

3\. The device appears in the \*\*Connected devices\*\* list, is auto-selected, and the shared folder contents are shown.

4\. Default shared folder: `%USERPROFILE%\\RemoteFileManagerShared` (created automatically on first agent run).



\---



\## Using the server UI



\### Files tab

\- \*\*Double-click\*\* a folder (or select + `Enter`) to enter it. \*\*Up\*\* goes to the parent; \*\*Refresh\*\* reloads.

\- \*\*Upload files\*\* opens a multi-file picker; files are uploaded to the current remote folder.

\- \*\*Download\*\* saves the selected file locally (atomic replace).

\- \*\*Open Locally\*\* downloads to the server's temp folder and opens with the default app (confirmation for risky extensions).

\- \*\*Preview\*\* opens the safe read-only preview dialog.

\- \*\*New Folder\*\*, \*\*Rename\*\*, \*\*Delete\*\* use dark RTL dialogs; deleting a folder deletes its entire contents after confirmation.

\- Right-click menu: Preview, Run File, Download, Open Locally, Rename, Delete.

\- The status bar shows progress (percentage, transferred/total, file index) and errors.



\### Quick paths

\- The \*\*Quick Paths\*\* card lists the agent's available locations. The active path is highlighted with a cyan/blue gradient; the full path appears as a tooltip.

\- The path bar at the top shows the \*\*full actual path\*\* (e.g. `C:\\Users\\MONSTERMC\\Desktop` or `C:\\Users\\MONSTERMC\\AppData\\Local\\Temp`).

\- To restrict the agent to the shared folder, set `AllowSystemPaths=false` in `agent.ini` and restart the agent (or build a new package).



\### Preview

\- Select a file (not a folder) and click \*\*Preview\*\* (or use the context menu).

\- Text: auto-detects UTF-8 (with or without BOM), UTF-16 LE/BE (BOM), and ANSI; rejects binary content; Arabic text is rendered right-to-left automatically.

\- Image: shows dimensions and a size in the info bar; the toggle button switches between \*\*Fit\*\* and \*\*Actual Size\*\* (also via double-click).

\- PDF: pages are rendered in the background (`Task.Run` + `BeginInvoke`) using a bounded max dimension (1600 px); \*\*Previous / Next\*\* navigate pages.

\- All limits (512 KB text / 16 MB image / 32 MB PDF) are enforced on the agent; exceeding them shows a clear message suggesting downloading instead.



\### Open locally

1\. Select a non-folder item and click \*\*Open Locally\*\*.

2\. The server downloads it to `%TEMP%\\RemoteFileManager\\LocalOpen\\<guid>\\<filename>`.

3\. It opens with `Process.Start` (`UseShellExecute=true`) on the \*\*server machine only\*\*.

4\. Risky extensions show a confirmation dialog first.

5\. Old staging folders (>1 day) are deleted on the next use.



\### Run file (on the remote machine)

\- Right-click a file and choose \*\*Run File\*\*.

\- A confirmation dialog shows the shell and exact command that will run on the managed machine.

\- The result dialog shows exit code, timeout/truncation flags, and output (first 2,000 chars).



\### Terminal tab

\- Select an agent on the Files tab, then open the \*\*Terminal\*\* tab.

\- The toolbar shows the connected agent, shell selector (PowerShell / CMD), timeout (5–600 s), and a Clear button.

\- The capability check runs once; if execution is disabled on the agent, a hint tells you to add `ExecEnabled=true` to `agent.ini`.

\- Output lines are coloured: prompt (cyan), output (light), errors (red), success (green), notices (amber).

\- Commands run on the agent with the configured timeout; exit code, timeout, and truncation are displayed.



\### Builder tab

1\. Enter the \*\*server host/IP\*\* (or click a local-IP chip) and \*\*port\*\* (default 4545).

2\. Optionally set a \*\*display name\*\*, \*\*shared folder\*\*, and \*\*output folder\*\*; toggle \*\*Create ZIP\*\*.

3\. Click \*\*Create Agent Package\*\*. The result card shows the package folder and ZIP path; \*\*Open Folder\*\* and \*\*Copy Path\*\* become enabled.

4\. An invalid host (e.g. `http://bad`) shows an inline red error and creates no files.

5\. If the port differs from the server's current listen port, an amber warning is shown.



\### Listen settings

1\. In Builder, click \*\*Listen Settings\*\* in the connection info card.

2\. Enter the \*\*listen IP\*\* (or pick a chip) and \*\*port\*\* (1–65535).

3\. Keep \*\*Sync Builder port\*\* checked to update the Builder port field.

4\. Click \*\*Apply \& Restart\*\*:

&#x20;  - Connected agents are disconnected (they will retry on the old port; build a new agent package with the new port).

&#x20;  - On failure, an inline red error appears and the server rolls back to the previous endpoint if possible.



\### Using a public IP (behind a router / NAT)

A program cannot bind directly to the router's public IP because it is not assigned to a local NIC. The correct workflow:

1\. In \*\*Listen Settings\*\*, enter the public IP (e.g. `13.60.79.20`) and the desired port (e.g. `30009`), then \*\*Apply \& Restart\*\*. The server binds to `0.0.0.0:30009`, sets the Builder Host to `13.60.79.20`, and syncs the Builder port to `30009`.

2\. On the \*\*router\*\*, add a \*\*TCP port-forwarding\*\* rule for port `30009` to the server's local IP.

3\. On the \*\*server\*\*, allow inbound TCP `30009` in Windows Firewall.

4\. Build an agent package and verify `Host=13.60.79.20` and `Port=30009`.



Notes:

\- If your ISP uses \*\*CGNAT\*\* (WAN address `100.64.x.x`–`100.127.x.x`), port forwarding may not work; use a VPN (WireGuard / Tailscale / ZeroTier) or a tunnel.

\- With a dynamic public IP, use DDNS or VPN, or rebuild the package when the IP changes.

\- On a VPS with a real public IP assigned to a NIC, the server binds directly without remapping.



\---



\## Deploying to remote machines



1\. On the server machine, run `build.ps1 -RegenerateSecrets` once to generate your own certificate and shared token.

2\. Allow inbound TCP `4545` (or your chosen port) on the server, ideally restricted to agent IPs:

&#x20;  ```powershell

&#x20;  New-NetFirewallRule -DisplayName "Remote File Manager" -Direction Inbound -Protocol TCP -LocalPort 4545 -Action Allow -RemoteAddress 192.168.1.0/24

&#x20;  ```

3\. Use \*\*Builder\*\* to generate a package with the correct host/port, then copy it to the managed machine.

4\. Run `agent.bat` or `agent.vbs` (or `FileManagerAgent.exe`).

5\. The device appears in the Connected devices list.



\*\*Network recommendations:\*\* prefer VPN over exposing the port to the internet; if using a VPN-only listen address, set it in Listen Settings or `server.ini`. Do not share `server.ini`, `server.pfx`, `server.log`, or agent packages with unauthorized parties.



\---



\## Configuration



\### `server.ini`



| Key | Description | Default |

|---|---|---|

| `ListenAddress` | Listen IP (IPv4/IPv6). Editable from Listen Settings or manually. | `0.0.0.0` |

| `Port` | TCP listen port. Editable from Listen Settings or manually. | `4545` |

| `CertificateFile` | Path to the `.pfx` certificate (relative to the server folder or absolute). | `server.pfx` |

| `CertificatePassword` | Password for the PFX file. | auto-generated |

| `Token` | Shared authentication token (64 hex chars = 256 bits). | auto-generated |



Changes made from the UI are written back to this file while preserving all other lines and comments.



\### `agent.ini`



| Key | Description | Default |

|---|---|---|

| `Host` | Server IP or DNS name. | `127.0.0.1` |

| `Port` | Server port. | `4545` |

| `Token` | Same token as `server.ini`. | auto-generated |

| `CertSha256` | SHA-256 fingerprint of the server certificate (64 hex chars). | auto-generated |

| `SharedFolder` | The only folder the server may manage. Environment variables like `%USERPROFILE%` are supported. | `%USERPROFILE%\\RemoteFileManagerShared` |

| `DisplayName` | Name shown in the devices list. Empty = `machine\\user`. | empty |

| `ReconnectSeconds` | Seconds to wait before reconnecting (1–3600). | `5` |

| `AllowSystemPaths` | Enable quick system paths (Desktop, Temp, drives…). `false` restricts the agent to `SharedFolder` only. | `true` |

| `ExecEnabled` | Enables remote command execution (`exec` / `exec\_capability`). Required for the Terminal tab and Run File. | disabled unless set |



The agent refuses to delete or rename the `SharedFolder` root and blocks any path that escapes it.



\---



\## Protocol summary



\- \*\*Transport:\*\* TCP + TLS 1.2 (`SslStream`), default port \*\*4545\*\*.

\- \*\*Framing:\*\* `\[int32 bodyLength]\[body]`, all integers \*\*big-endian\*\*.

\- \*\*Strings:\*\* UTF-8 with an `int32` byte-length prefix.

\- \*\*Frame kinds:\*\* `Request = 1`, `Response = 2`, `Chunk = 3`, `End = 4`.

\- \*\*Frame body:\*\* `byte kind`, `int64 id`, then:

&#x20; - Request: `string command`, `string\[] args`

&#x20; - Response: `byte ok`, `string error`, `string\[] args`

&#x20; - Chunk: `int32 count`, `byte\[count]` data

&#x20; - End: nothing

\- \*\*Handshake:\*\* TLS → agent sends `auth` request with `\[token, displayName]` → server replies ok/error.

\- \*\*Commands:\*\* `ping`, `locations`, `list`, `mkdir`, `rename`, `delete`, `download`, `upload\_start` (followed by `Chunk` frames and an `End` frame), `preview`, `exec\_capability`, `exec`.



\*\*Limits (`ProtocolConstants`):\*\*



| Limit | Value |

|---|---|

| Max frame | 32 MB |

| Max chunk | 1 MB |

| Chunk size | 64 KB |

| Max string | 1 MB |

| Max args | 250,000 |

| Max list entries | 20,000 |

| Exec command | 8,192 chars |

| Exec output | 8 MB |

| Exec timeout | ≤ 600 s (default 30 s) |

| Preview text | 512 KB |

| Preview image | 16 MB |

| Preview PDF | 32 MB |

| Preview request cap | 32 MB |



\*\*Quick locations\*\* (IDs reported by `locations`): `shared`, `desktop`, `documents`, `downloads`, `temp`, `userprofile`, `appdata`, `windows`, `programfiles`, `programfilesx86`, and `drive:<letter>`.



\---



\## Security model



\- \*\*Transport:\*\* TLS 1.2 with an RSA-3072, SHA-256 self-signed certificate valid for 10 years.

\- \*\*Server authentication:\*\* the agent verifies the SHA-256 certificate fingerprint before sending the token; it does not trust other certificates.

\- \*\*Agent authentication:\*\* the server compares the shared token in constant time (SHA-256 hashing + fixed-time XOR comparison).

\- \*\*Path validation:\*\* every path segment is checked; `..`, absolute paths, and reserved Windows names (`CON`, `PRN`, `AUX`, `NUL`, `COM1`–`COM9`, `LPT1`–`LPT9`) are rejected. Existing path components are checked for reparse points (junctions/symlinks), and the final path must remain inside the root.

\- \*\*Quick paths:\*\* a fixed list provided by the agent only; the server cannot request an arbitrary path; each quick path is an independent root; the feature can be disabled entirely.

\- \*\*Atomic transfers:\*\* uploads write to a temp file in the target folder and replace the destination only after completion; downloads write to a temp file next to the destination and replace it via `File.Replace` (or move if new).

\- \*\*Service limits:\*\* max 200 connected agents, 64 pending handshakes, TLS handshake timeout 15 s, idle timeouts 60 s, UI ping every 15 s.

\- \*\*Least privilege:\*\* both executables run with `asInvoker` (no elevation).

\- \*\*Builder:\*\* validates host/port; writes only inside the chosen output root; never modifies the agent executable.

\- \*\*Listen settings:\*\* validates IP/port, writes `server.ini` via a temp file, and rolls back the listener on bind failure when possible.

\- \*\*Remote execution policy:\*\* `ExecutionPolicy.cs` blocks dangerous commands before spawning a shell; `RemoteExecutor.cs` enforces timeouts and output caps. Execution is opt-in (`ExecEnabled=true`).

\- \*\*No external runtime:\*\* no UI DLLs, no helper executables, no temp files created by the server.



\*\*Key rotation:\*\* `build.ps1 -RegenerateSecrets` generates a new certificate and token and rewrites `server.ini`, `agent.ini`, and `server.pfx`. After rotation, rebuild agent packages with Builder (or redistribute `agent.ini`) — otherwise authentication will fail, by design.



\*\*Stopping the agent:\*\* there is intentionally no remote stop. Use Task Manager to end `FileManagerAgent.exe`, or:

```bat

taskkill /IM FileManagerAgent.exe /F

```



\---



\## Project structure



```text

Remote-Access-File-Manager/

├── assets/

│   ├── logo.png, logo-48.png, app.ico

│   └── fonts/

│       ├── FluentSystemIcons-Regular.ttf

│       ├── FluentSystemIcons-Filled.ttf

│       ├── FluentSystemIcons-Filled.json     (glyph codepoint map)

│       └── LICENSE-FluentSystemIcons.txt

├── dist/                                     Build output (server, agent, cert, INI, launchers)

├── docs/

│   ├── screenshot.png

│   ├── screenshot-builder.png

│   ├── screenshot-listen.png

│   └── screenshot-preview.png

├── src/

│   ├── Shared/

│   │   └── Protocol.cs                       Constants, Frame, FrameCodec, SecurityUtil, IniFile

│   ├── Agent/

│   │   ├── AgentConfig.cs                    Agent configuration and path roots

│   │   ├── ExecutionPolicy.cs                Block-list of dangerous commands before execution

│   │   ├── RemoteExecutor.cs                 Runs allowed commands, timeout, output cap

│   │   ├── RemoteFileSystem.cs               File operations and path validation

│   │   └── Program.cs                        Connection loop and request handler

│   └── Server/

│       ├── AgentBuilder.cs                   Package generation, validation, ZIP

│       ├── ClientSession.cs                  Per-agent request/response, upload, download, preview, exec

│       ├── CustomControls.cs                 DarkButton, DarkCardPanel, DarkTextBox, DarkCheckBox,

│       │                                     SlimProgressBar, WindowControlBox, GradientStrip

│       ├── DarkMenuRenderer.cs               Themed context-menu renderer

│       ├── DarkMessageDialog.cs              Themed message / confirmation dialog

│       ├── FileListView.cs                   Custom file list control

│       ├── FilePreviewDialog.cs              Safe read-only preview (text / image / PDF)

│       ├── IconFactory.cs                    Runtime Fluent icon rendering and file-kind icons

│       ├── ListenAddressPolicy.cs            Listen IP policy and public-IP mapping

│       ├── ListenSettingsDialog.cs           Listen address/port dialog

│       ├── NativeMethods.cs                  Win32 P/Invoke (drag, rounded corners) + UiChrome

│       ├── PdfPreviewDocument.cs             WinRT PDF rendering (Windows 10+)

│       ├── PreviewSupport.cs                 Classification, text/image decoding, limits

│       ├── Program.cs                        Server entry point

│       ├── PromptDialog.cs                   Dark text input dialog

│       ├── ServerConfig.cs                   server.ini, certificate loading, endpoint persistence

│       ├── ServerEngine.cs                   Listener, TLS, auth, sessions, listener restart/rollback

│       ├── ServerForm.cs                     Chrome, tabs, status bar, window controls

│       ├── ServerForm.Builder.cs             Builder tab

│       ├── ServerForm.Files.cs               Files tab (agents, quick paths, toolbar, context menu)

│       ├── ServerForm.Terminal.cs            Terminal tab (remote exec)

│       ├── ServerLog.cs                      Rotating log file (2 MB, .old)

│       ├── UiControls.cs                     DarkPathBar, AgentListBox

│       ├── UiDialogs.cs                      UiDialogs facade

│       └── UiTheme.cs                        Dark palette and factory helpers

├── tests/

│   ├── TestHarness.cs                        99 protocol / security / builder / policy tests

│   ├── gui\_smoke.ps1                         44 GUI checks

│   ├── gui\_helpers.ps1                       Win32 GUI automation helpers

│   └── run\_tests.ps1                         Compiles and runs the harness + GUI smoke

├── tools/

│   └── AssetGenerator.cs                     Generates logo.png, logo-48.png, app.ico

├── app.manifest                              asInvoker, supportedOS Vista..Win11

├── build.ps1                                 Builds agent + server, generates secrets, packages zip

├── README.md                                 (this file)

└── README\_AR.md                              Full Arabic documentation

```



\---



\## Building from source



Requirements: Windows with `csc.exe` (.NET Framework 4.x), PowerShell 5.1, and the `assets/` folder (fonts + logo + icon). No NuGet packages or DLLs.



```powershell

powershell -ExecutionPolicy Bypass -File .\\build.ps1

\# Regenerate certificate and token:

powershell -ExecutionPolicy Bypass -File .\\build.ps1 -RegenerateSecrets

\# Build executables only (no ZIP package):

powershell -ExecutionPolicy Bypass -File .\\build.ps1 -SkipPackage

```



What the script does:

1\. Compiles `FileManagerAgent.exe` from `src/Shared` + `src/Agent`.

2\. Compiles `FileManagerServer.exe` from `src/Shared` + `src/Server`, embedding:

&#x20;  - `FluentSystemIcons-Regular.ttf`

&#x20;  - `FluentSystemIcons-Filled.ttf`

&#x20;  - `logo.png`

&#x20;  - `FileManagerAgent.exe` (as a resource, used by Builder)

3\. Detects `Windows.winmd` under `Windows Kits\\10\\UnionMetadata` and `System.Runtime.WindowsRuntime.dll`; if found, adds `/define:RFM\_WINRT\_PDF` and WinRT references to the server build for PDF preview. Otherwise builds the fallback mode (PDF preview shows a clear "not supported on this system" message).

4\. Generates (unless existing or `-RegenerateSecrets`):

&#x20;  - a self-signed RSA-3072 / SHA-256 certificate valid for 10 years, exported as `server.pfx` and removed from the certificate store,

&#x20;  - a random 32-byte `Token` (64 hex chars) and 24-byte `CertificatePassword`,

&#x20;  - `server.ini`, `agent.ini`, `agent.bat`, `agent.vbs`.

5\. Copies `README\_AR.md`, the Fluent icon license (`THIRD-PARTY-NOTICES.txt`), and screenshots from `docs/` into `dist/`.

6\. Packs `dist/` into `RemoteFileManager-dist.zip` (unless `-SkipPackage`).



Output: `dist/FileManagerServer.exe`, `dist/FileManagerAgent.exe`, `dist/server.ini`, `dist/agent.ini`, `dist/server.pfx`, `dist/agent.bat`, `dist/agent.vbs`, `dist/README\_AR.md`, `dist/THIRD-PARTY-NOTICES.txt`, `dist/docs/\*`.



\---



\## Testing



```powershell

powershell -ExecutionPolicy Bypass -File .\\tests\\run\_tests.ps1

\# Protocol / builder / policy tests only:

powershell -ExecutionPolicy Bypass -File .\\tests\\run\_tests.ps1 -SkipGui

```



\- `run\_tests.ps1` compiles `TestHarness.exe` with `csc.exe` from `src/Shared` + a subset of `src/Server`, runs the protocol tests, then runs the GUI smoke test unless `-SkipGui` is passed.

\- \*\*Protocol harness (99 checks):\*\* agent connect/auth, listing, mkdir, upload/download (text, multi-chunk binary, zero-byte, atomic overwrite), preview (exact bytes, byte cap, empty, folder/missing/traversal/unknown-location rejection, oversized request), rename (Arabic, case-only, folder, duplicate/invalid rejection), traversal and junction escape protection, delete (recursive/non-recursive/missing), reconnect, quick locations (Temp), wrong token and wrong certificate pin rejection, AgentBuilder tests (package contents, ZIP, validation, IPv6, ports, no writes outside root), `SaveListenEndpoint` preservation, and `ListenAddressPolicy` (public IPv4 mapping, private/reserved rejection).

\- \*\*GUI smoke test (44 checks):\*\* runs a private copy of `dist/` with an isolated shared folder; verifies agent connection and file listing, Quick Paths navigation (Temp and back), safe preview for text/PNG/PDF, Builder fields/chips/invalid-host rejection/successful build and package contents (INI, ZIP, hash), Listen Settings change and listener restart, `server.ini` update with secrets preserved, Builder port sync, second build on the new port, generated agent connection on the new port, and new-folder creation via the prompt dialog.

\- The GUI smoke test needs an interactive desktop; PDF preview requires Windows 10+.



\---



\## Logs \& troubleshooting



| Symptom | What to check |

|---|---|

| Agent does not appear | `agent.log` next to the agent, `server.log` next to the server. Verify `Host`/`Port` and firewall reachability. |

| `Authentication failed` in `server.log` | `Token` mismatch (often after `-RegenerateSecrets`). Rebuild the package in Builder. |

| `certificate fingerprint mismatch` in `agent.log` | `CertSha256` does not match the current `server.pfx`. Rebuild the package. |

| Connections drop after changing listen port | Expected: old agents retry the old port. Rebuild and redistribute an agent package with the new port. |

| «تعذر تغيير الاستماع: ...» | Port in use or address unavailable. Choose another port/address or stop the conflicting program. |

| Builder shows a port mismatch warning | The Builder port differs from the server's current listen port. Use Listen Settings or fix the port. |

| Builder shows «تعذر الإنشاء: اكتب العنوان فقط...» | Enter a host/IP only, without `http://`, port, or path. |

| `ListenAddress must be an IP address` | Use an IP such as `0.0.0.0` or `192.168.1.50`. |

| TLS fails on Windows 7/8 | Install .NET Framework 4.8 and TLS 1.2 updates. |

| Delete/Rename/Download/Open Locally/Preview disabled | Select an item first (Download/Open Locally/Preview require a file, not a folder). |

| «معاينة PDF غير متاحة على هذا النظام» | PDF preview requires Windows 10+ and a server built with WinRT metadata. |

| Image/PDF exceeds preview limit | Limits: image 16 MB (24 MP max), PDF 32 MB, text 512 KB. Download and open locally instead. |

| «لا تتوفر معاينة آمنة لهذا النوع» | Only text, images, and PDF are previewable; binary files are not shown. |

| Only part of a large folder is listed | Max 20,000 entries per folder; split into subfolders. |

| Terminal input disabled | The agent did not report `ExecEnabled`; add `ExecEnabled=true` to `agent.ini` and restart the agent. |

| Command blocked by policy | The command matched a rule in `ExecutionPolicy.cs`; the agent returns a clear rejection message. |



Log files rotate automatically at 2 MB (one `.old` file kept).



\---



\## Icons \& licenses



\- \*\*Fluent UI System Icons\*\* by Microsoft — MIT License. The fonts are embedded in `FileManagerServer.exe`; the license is included as `THIRD-PARTY-NOTICES.txt`.

\- All UI controls (buttons, cards, inputs, file list, dialogs, progress bar) are implemented in this project.

\- The logo and application icon are original to this project.



\---



\## Disclaimer



Use this tool only on devices and networks you own or are explicitly authorized to manage. Running an agent on a machine without the owner's knowledge or authorization may violate local laws. You are responsible for securing the server, configuration, keys, and for complying with applicable regulations.

