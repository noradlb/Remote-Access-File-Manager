# Security Policy

## Reporting a vulnerability

Please do **not** open a public issue for security problems.
Report privately via GitHub Security Advisories (Security → Report a vulnerability)
or email the maintainer listed on the GitHub profile.

Include:
- affected version / commit,
- reproduction steps,
- impact assessment.

## Supported versions

Only the latest release receives security fixes.

## Hardening checklist for operators

- Regenerate the certificate and token (`build.ps1 -RegenerateSecrets`) before real use.
- Keep `server.ini`, `server.pfx`, and `server.log` private.
- Never copy `server.ini` / `server.pfx` to managed machines.
- Prefer VPN over exposing the listen port to the internet.
- Restrict inbound firewall rules to agent IPs.
- Leave `ExecEnabled` unset unless you need remote execution.
- Set `AllowSystemPaths=false` if you only need the shared folder.